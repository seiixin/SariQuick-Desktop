#nullable enable
using Microsoft.Data.Sqlite;
using SihyuPOSPayroll.Data;
using SihyuPOSPayroll.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace SihyuPOSPayroll.Services;

public sealed class ReceiptDraftLineInput
{
    public int RowNumber { get; init; }
    public string ExtractedName { get; init; } = string.Empty;
    public int? SelectedInventoryItemId { get; init; }
    public string TargetItemName { get; init; } = string.Empty;
    public string CategoryName { get; init; } = string.Empty;
    public string Unit { get; init; } = "pcs";
    public decimal Quantity { get; init; }
    public decimal UnitCost { get; init; }
    public decimal SellingPrice { get; init; }
    public DateTime? ExpiryDate { get; init; }
}

public sealed class ReceiptPostingRequest
{
    public int StoreId { get; init; } = 1;
    public int? UserId { get; init; }
    public string DraftId { get; init; } = string.Empty;
    public string IdempotencyKey { get; init; } = string.Empty;
    public string ReceiptReference { get; init; } = string.Empty;
    public string ReceiptHash { get; init; } = string.Empty;
    public string Supplier { get; init; } = string.Empty;
    public string ReceiptDate { get; init; } = string.Empty;
    public decimal ReceiptTotal { get; init; }
    public IReadOnlyList<ReceiptDraftLineInput> Lines { get; init; } = Array.Empty<ReceiptDraftLineInput>();
}

public sealed class AuditQuantityChange
{
    public int ItemId { get; init; }
    public string ProductName { get; init; } = string.Empty;
    public string Action { get; init; } = string.Empty;
    public int QuantityBefore { get; init; }
    public int QuantityAdded { get; init; }
    public int QuantityAfter { get; init; }
    public decimal UnitCost { get; init; }
}

public sealed class ReceiptPostingResult
{
    public bool AlreadyPosted { get; init; }
    public int AuditId { get; init; }
    public string DraftId { get; init; } = string.Empty;
    public string ReceiptReference { get; init; } = string.Empty;
    public IReadOnlyList<int> CreatedItemIds { get; init; } = Array.Empty<int>();
    public IReadOnlyList<int> UpdatedItemIds { get; init; } = Array.Empty<int>();
    public IReadOnlyList<AuditQuantityChange> QuantityChanges { get; init; } = Array.Empty<AuditQuantityChange>();
    public string Summary { get; init; } = string.Empty;
    public string CreatedAt { get; init; } = string.Empty;
}

public sealed class AiAuditEntry
{
    public int Id { get; init; }
    public int StoreId { get; init; }
    public string DraftId { get; init; } = string.Empty;
    public string ReceiptReference { get; init; } = string.Empty;
    public string Supplier { get; init; } = string.Empty;
    public decimal ReceiptTotal { get; init; }
    public string CreatedItemIdsJson { get; init; } = "[]";
    public string UpdatedItemIdsJson { get; init; } = "[]";
    public string Status { get; init; } = string.Empty;
    public string Summary { get; init; } = string.Empty;
    public string CreatedAt { get; init; } = string.Empty;
}

/// <summary>
/// Validates, executes, and audits AI receipt-to-inventory postings inside a single
/// atomic SQLite transaction with idempotency protection.
/// </summary>
public sealed class AiReceiptPostingService
{
    private readonly InventoryService _inventoryService;

    public AiReceiptPostingService(InventoryService? inventoryService = null)
    {
        _inventoryService = inventoryService ?? new InventoryService();
    }

    public List<string> Validate(ReceiptPostingRequest request)
    {
        var errors = new List<string>();
        if (request == null)
        {
            errors.Add("Missing receiving draft payload.");
            return errors;
        }

        if (string.IsNullOrWhiteSpace(request.DraftId))
            errors.Add("Draft ID is missing.");
        if (string.IsNullOrWhiteSpace(request.IdempotencyKey))
            errors.Add("Idempotency key is missing.");
        if (request.Lines.Count == 0)
        {
            errors.Add("There are no receipt items to post.");
            return errors;
        }

        var storeItems = _inventoryService.GetItemsByStore(request.StoreId)
            .ToDictionary(i => i.Id);
        var newItemNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var line in request.Lines)
        {
            var label = $"Row {line.RowNumber} ({(string.IsNullOrWhiteSpace(line.TargetItemName) ? line.ExtractedName : line.TargetItemName)})";

            if (line.Quantity <= 0 || line.Quantity != Math.Truncate(line.Quantity))
                errors.Add($"{label}: Quantity must be a whole number greater than 0.");
            if (line.UnitCost < 0)
                errors.Add($"{label}: Unit cost cannot be negative.");

            if (line.SelectedInventoryItemId is int matchedId && matchedId > 0)
            {
                if (!storeItems.ContainsKey(matchedId))
                    errors.Add($"{label}: Selected inventory item #{matchedId} does not belong to store {request.StoreId}.");
            }
            else
            {
                if (string.IsNullOrWhiteSpace(line.TargetItemName))
                    errors.Add($"{label}: Item name is required for new items.");
                if (string.IsNullOrWhiteSpace(line.CategoryName))
                    errors.Add($"{label}: Category is required for new items.");
                if (string.IsNullOrWhiteSpace(line.Unit))
                    errors.Add($"{label}: Unit is required for new items.");
                if (line.SellingPrice <= 0)
                    errors.Add($"{label}: Selling price must be greater than 0 for new items.");

                var cleanKey = $"{line.TargetItemName.Trim()}|{line.Unit.Trim()}";
                if (!string.IsNullOrWhiteSpace(line.TargetItemName) && !newItemNames.Add(cleanKey))
                    errors.Add($"{label}: Duplicate new item '{line.TargetItemName.Trim()}' in the same receipt.");
            }
        }

        return errors;
    }

    public ReceiptPostingResult ApproveAndPost(ReceiptPostingRequest request)
    {
        AuthSchemaInitializer.EnsureSchemaAtStartup();

        var validationErrors = Validate(request);
        if (validationErrors.Count > 0)
            throw new InvalidOperationException(string.Join("\n", validationErrors));

        using var conn = SqliteConnectionFactory.CreateOpenConnection();
        using var tx = conn.BeginTransaction();

        // Claim idempotency key FIRST inside the transaction so retries or concurrent
        // submissions never create duplicate inventory items or double-add stock.
        using (var claimCmd = conn.CreateCommand())
        {
            claimCmd.Transaction = tx;
            claimCmd.CommandText = @"
                INSERT OR IGNORE INTO ai_assistant_audit
                    (store_id, user_id, idempotency_key, draft_id, receipt_reference,
                     receipt_hash, supplier, receipt_date, receipt_total, status)
                VALUES
                    (@storeId, @userId, @idempotencyKey, @draftId, @receiptRef,
                     @receiptHash, @supplier, @receiptDate, @receiptTotal, 'Pending');";
            claimCmd.Parameters.AddWithValue("@storeId", request.StoreId);
            claimCmd.Parameters.AddWithValue("@userId", request.UserId.HasValue ? (object)request.UserId.Value : DBNull.Value);
            claimCmd.Parameters.AddWithValue("@idempotencyKey", request.IdempotencyKey.Trim());
            claimCmd.Parameters.AddWithValue("@draftId", request.DraftId.Trim());
            claimCmd.Parameters.AddWithValue("@receiptRef", request.ReceiptReference ?? string.Empty);
            claimCmd.Parameters.AddWithValue("@receiptHash", request.ReceiptHash ?? string.Empty);
            claimCmd.Parameters.AddWithValue("@supplier", request.Supplier ?? string.Empty);
            claimCmd.Parameters.AddWithValue("@receiptDate", request.ReceiptDate ?? string.Empty);
            claimCmd.Parameters.AddWithValue("@receiptTotal", (double)request.ReceiptTotal);

            if (claimCmd.ExecuteNonQuery() == 0)
            {
                var existing = ReadExistingAudit(conn, tx, request.IdempotencyKey.Trim());
                tx.Rollback();
                return existing;
            }
        }

        int auditId;
        using (var idCmd = conn.CreateCommand())
        {
            idCmd.Transaction = tx;
            idCmd.CommandText = "SELECT last_insert_rowid();";
            auditId = Convert.ToInt32(idCmd.ExecuteScalar());
        }

        // Phase 1: Create new inventory items first (with Quantity = 0)
        var resolvedLineTargets = new List<(ReceiptDraftLineInput Line, int ItemId, bool IsNew)>(request.Lines.Count);
        var createdItemIds = new List<int>();
        var updatedItemIds = new List<int>();

        foreach (var line in request.Lines)
        {
            if (line.SelectedInventoryItemId is int existingId && existingId > 0)
            {
                resolvedLineTargets.Add((line, existingId, false));
                if (!updatedItemIds.Contains(existingId))
                    updatedItemIds.Add(existingId);
            }
            else
            {
                var newItem = new InventoryItem
                {
                    StoreId = request.StoreId,
                    ProductName = line.TargetItemName.Trim(),
                    CategoryName = line.CategoryName.Trim(),
                    Unit = string.IsNullOrWhiteSpace(line.Unit) ? "pcs" : line.Unit.Trim(),
                    Quantity = 0,
                    Cost = line.UnitCost,
                    Price = line.SellingPrice,
                    Supplier = request.Supplier,
                    ExpiryDate = line.ExpiryDate
                };

                int newId = _inventoryService.CreateItemWithinTransaction(conn, tx, newItem, recordInitialMovement: false);
                createdItemIds.Add(newId);
                resolvedLineTargets.Add((line, newId, true));
            }
        }

        // Phase 2: Post stock additions for both newly created and matched items
        var changes = new List<AuditQuantityChange>(resolvedLineTargets.Count);
        var remarks = string.IsNullOrWhiteSpace(request.ReceiptReference)
            ? $"AI Receipt {request.DraftId}"
            : $"AI Receipt {request.DraftId} ({request.ReceiptReference})";

        foreach (var (line, itemId, isNew) in resolvedLineTargets)
        {
            int qtyToAdd = (int)Math.Truncate(line.Quantity);
            var (beforeQty, afterQty, productName) = _inventoryService.AddStockWithinTransaction(
                conn,
                tx,
                itemId,
                request.StoreId,
                qtyToAdd,
                line.UnitCost,
                request.Supplier ?? string.Empty,
                remarks);

            changes.Add(new AuditQuantityChange
            {
                ItemId = itemId,
                ProductName = productName,
                Action = isNew ? "Create New Item" : "Add Stock",
                QuantityBefore = beforeQty,
                QuantityAdded = qtyToAdd,
                QuantityAfter = afterQty,
                UnitCost = line.UnitCost
            });
        }

        var summary = BuildSummaryText(auditId, request.DraftId, request.ReceiptReference ?? string.Empty, createdItemIds, updatedItemIds, changes, alreadyPosted: false);

        using (var updateAuditCmd = conn.CreateCommand())
        {
            updateAuditCmd.Transaction = tx;
            updateAuditCmd.CommandText = @"
                UPDATE ai_assistant_audit
                SET    created_item_ids = @createdIds,
                       updated_item_ids = @updatedIds,
                       quantity_changes = @changes,
                       status           = 'Posted',
                       summary          = @summary
                WHERE  id = @auditId;";
            updateAuditCmd.Parameters.AddWithValue("@createdIds", JsonSerializer.Serialize(createdItemIds));
            updateAuditCmd.Parameters.AddWithValue("@updatedIds", JsonSerializer.Serialize(updatedItemIds));
            updateAuditCmd.Parameters.AddWithValue("@changes", JsonSerializer.Serialize(changes));
            updateAuditCmd.Parameters.AddWithValue("@summary", summary);
            updateAuditCmd.Parameters.AddWithValue("@auditId", auditId);
            updateAuditCmd.ExecuteNonQuery();
        }

        tx.Commit();

        return new ReceiptPostingResult
        {
            AlreadyPosted = false,
            AuditId = auditId,
            DraftId = request.DraftId,
            ReceiptReference = request.ReceiptReference ?? string.Empty,
            CreatedItemIds = createdItemIds,
            UpdatedItemIds = updatedItemIds,
            QuantityChanges = changes,
            Summary = summary,
            CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
        };
    }

    public (string DraftId, string CreatedAt)? FindPostedByReceiptHash(int storeId, string receiptHash)
    {
        if (string.IsNullOrWhiteSpace(receiptHash)) return null;
        AuthSchemaInitializer.EnsureSchemaAtStartup();

        using var conn = SqliteConnectionFactory.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT draft_id, created_at
            FROM   ai_assistant_audit
            WHERE  store_id = @storeId
              AND  receipt_hash = @hash
              AND  status = 'Posted'
            ORDER  BY id DESC
            LIMIT  1;";
        cmd.Parameters.AddWithValue("@storeId", storeId);
        cmd.Parameters.AddWithValue("@hash", receiptHash);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? (reader.GetString(0), reader.GetString(1)) : null;
    }

    public int GetAuditCount(int storeId)
    {
        AuthSchemaInitializer.EnsureSchemaAtStartup();
        using var conn = SqliteConnectionFactory.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM ai_assistant_audit WHERE store_id = @storeId AND status = 'Posted';";
        cmd.Parameters.AddWithValue("@storeId", storeId);
        return Convert.ToInt32(cmd.ExecuteScalar() ?? 0);
    }

    public List<AiAuditEntry> GetRecentAudits(int storeId, int limit = 20)
    {
        AuthSchemaInitializer.EnsureSchemaAtStartup();
        var list = new List<AiAuditEntry>();
        using var conn = SqliteConnectionFactory.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT id, store_id, draft_id, receipt_reference, supplier, receipt_total,
                   created_item_ids, updated_item_ids, status, summary, created_at
            FROM   ai_assistant_audit
            WHERE  store_id = @storeId
            ORDER  BY id DESC
            LIMIT  @limit;";
        cmd.Parameters.AddWithValue("@storeId", storeId);
        cmd.Parameters.AddWithValue("@limit", limit);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new AiAuditEntry
            {
                Id = reader.GetInt32(0),
                StoreId = reader.GetInt32(1),
                DraftId = reader.GetString(2),
                ReceiptReference = reader.GetString(3),
                Supplier = reader.GetString(4),
                ReceiptTotal = Convert.ToDecimal(reader.GetValue(5)),
                CreatedItemIdsJson = reader.GetString(6),
                UpdatedItemIdsJson = reader.GetString(7),
                Status = reader.GetString(8),
                Summary = reader.GetString(9),
                CreatedAt = reader.GetString(10)
            });
        }
        return list;
    }

    private static ReceiptPostingResult ReadExistingAudit(SqliteConnection conn, SqliteTransaction tx, string idempotencyKey)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
            SELECT id, draft_id, receipt_reference, created_item_ids, updated_item_ids,
                   quantity_changes, summary, created_at
            FROM   ai_assistant_audit
            WHERE  idempotency_key = @key
            LIMIT  1;";
        cmd.Parameters.AddWithValue("@key", idempotencyKey);

        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
            throw new InvalidOperationException("Duplicate submission detected, but the existing audit record could not be read.");

        int auditId = reader.GetInt32(0);
        string draftId = reader.GetString(1);
        string receiptRef = reader.GetString(2);
        var createdIds = JsonSerializer.Deserialize<List<int>>(reader.GetString(3)) ?? new();
        var updatedIds = JsonSerializer.Deserialize<List<int>>(reader.GetString(4)) ?? new();
        var changes = JsonSerializer.Deserialize<List<AuditQuantityChange>>(reader.GetString(5)) ?? new();
        string createdAt = reader.GetString(7);

        return new ReceiptPostingResult
        {
            AlreadyPosted = true,
            AuditId = auditId,
            DraftId = draftId,
            ReceiptReference = receiptRef,
            CreatedItemIds = createdIds,
            UpdatedItemIds = updatedIds,
            QuantityChanges = changes,
            Summary = BuildSummaryText(auditId, draftId, receiptRef, createdIds, updatedIds, changes, alreadyPosted: true, postedAt: createdAt),
            CreatedAt = createdAt
        };
    }

    private static string BuildSummaryText(
        int auditId,
        string draftId,
        string receiptReference,
        IReadOnlyList<int> createdItemIds,
        IReadOnlyList<int> updatedItemIds,
        IReadOnlyList<AuditQuantityChange> changes,
        bool alreadyPosted,
        string? postedAt = null)
    {
        var sb = new StringBuilder();
        if (alreadyPosted)
        {
            sb.AppendLine($"Already Posted (Idempotency Guard): Draft {draftId} was already posted{(string.IsNullOrWhiteSpace(postedAt) ? "" : $" at {postedAt}")}. No duplicate stock was added.");
        }
        else
        {
            sb.AppendLine($"Posted to Inventory — Draft {draftId}");
        }

        if (!string.IsNullOrWhiteSpace(receiptReference))
            sb.AppendLine($"Receipt Ref: {receiptReference}");
        sb.AppendLine($"Audit Log ID: #{auditId}");
        sb.AppendLine($"New Items Created: {createdItemIds.Count} | Existing SKUs Restocked: {updatedItemIds.Count} | Total Units Added: {changes.Sum(c => c.QuantityAdded)}");
        sb.AppendLine();
        foreach (var c in changes)
        {
            sb.AppendLine($"• [{c.Action}] #{c.ItemId} {c.ProductName}: {c.QuantityBefore} → {c.QuantityAfter} (+{c.QuantityAdded} @ ₱{c.UnitCost:N2})");
        }
        return sb.ToString().Trim();
    }
}
