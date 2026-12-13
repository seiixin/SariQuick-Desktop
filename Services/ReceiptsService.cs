#nullable enable
using Microsoft.Data.Sqlite;
using SihyuPOSPayroll.Data;
using SihyuPOSPayroll.Models;
using SihyuPOSPayroll.Helpers;
using System;
using System.Collections.Generic;
using System.Data;

namespace SihyuPOSPayroll.Services
{
    /// <summary>
    /// CRUD + sync helpers for the <c>receipts</c> table (SQLite).
    ///
    /// MySQL-specific changes:
    ///   • DATE_FORMAT(issued_at, '%m/%d/%y') → strftime('%m/%d/%y', issued_at)
    ///   • CAST(x AS CHAR) → CAST(x AS TEXT)
    ///   • NOW() → datetime('now')
    ///   • LAST_INSERT_ID() → last_insert_rowid()
    ///   • Bulk INSERT … SELECT not changed — SQLite supports it.
    /// </summary>
    public static class ReceiptsServices
    {
        // —— Read ———————————————————————————————————————————————————————————————

        public static List<ReceiptsModel> GetAllReceipts(string? searchTerm = null, int? limit = null, DateTime? from = null, DateTime? toExclusive = null, bool includeVoided = false)
        {
            var receipts = new List<ReceiptsModel>();
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                using var cmd  = conn.CreateCommand();

                var sql = @"
                    SELECT
                        r.id                                             AS ReceiptId,
                        r.order_id                                       AS OrderId,
                        COALESCE(o.table_number, '')                     AS TableNumber,
                        COALESCE(
                            strftime('%m/%d/%Y %H:%M', r.issued_at),
                            strftime('%m/%d/%Y %H:%M', o.created_at),
                            '—'
                        )                                                AS Date,
                        r.amount_paid                                    AS Amount,
                        COALESCE(o.total_amount, r.amount_paid)           AS OrderTotal,
                        COALESCE(o.payment_method, 'Cash')                AS PaymentMethod,
                        COALESCE(o.cash_received, 0)                      AS CashReceived,
                        COALESCE(o.change_amount, 0)                      AS ChangeAmount,
                        COALESCE(o.payment_remarks, '')                   AS PaymentRemarks,
                        r.status                                          AS Status,
                        r.void_reason                                     AS VoidReason,
                        r.voided_at                                       AS VoidedAt,
                        r.voided_by_user_id                               AS VoidedByUserId,
                        r.refund_amount                                   AS RefundAmount
                    FROM   receipts r
                    LEFT JOIN orders o ON r.order_id = o.id";

                var filters = new List<string>();
                if (!string.IsNullOrWhiteSpace(searchTerm))
                    filters.Add(@"(CAST(r.order_id AS TEXT) LIKE @t
                       OR COALESCE(o.table_number,'') LIKE @t
                       OR strftime('%m/%d/%Y %H:%M', COALESCE(r.issued_at, o.created_at)) LIKE @t)");
                if (from.HasValue)
                    filters.Add("COALESCE(r.issued_at, o.created_at) >= @from");
                if (toExclusive.HasValue)
                    filters.Add("COALESCE(r.issued_at, o.created_at) < @toExclusive");
                if (!includeVoided)
                    filters.Add("COALESCE(r.status, 'Active') = 'Active'");
                if (filters.Count > 0)
                    sql += " WHERE " + string.Join(" AND ", filters);

                sql += " ORDER BY r.issued_at DESC";
                if (limit.HasValue && limit > 0) sql += " LIMIT @limit";

                cmd.CommandText = sql;
                if (!string.IsNullOrWhiteSpace(searchTerm))
                    cmd.Parameters.AddWithValue("@t", $"%{searchTerm}%");
                if (from.HasValue)
                    cmd.Parameters.AddWithValue("@from", from.Value.ToString("yyyy-MM-dd HH:mm:ss"));
                if (toExclusive.HasValue)
                    cmd.Parameters.AddWithValue("@toExclusive", toExclusive.Value.ToString("yyyy-MM-dd HH:mm:ss"));
                if (limit.HasValue && limit > 0)
                    cmd.Parameters.AddWithValue("@limit", limit.Value);

                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    receipts.Add(MapReceipt(reader));
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[ReceiptsService] GetAllReceipts: {ex.Message}");
            }
            return receipts;
        }

        public static ReceiptsModel? GetById(int id)
        {
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                using var cmd  = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT
                        r.id                                  AS ReceiptId,
                        r.order_id                            AS OrderId,
                        COALESCE(o.table_number, '')          AS TableNumber,
                        COALESCE(
                            strftime('%m/%d/%Y %H:%M', r.issued_at),
                            strftime('%m/%d/%Y %H:%M', o.created_at),
                            '—'
                        )                                     AS Date,
                        r.amount_paid                         AS Amount,
                        COALESCE(o.total_amount, r.amount_paid) AS OrderTotal,
                        COALESCE(o.payment_method, 'Cash')      AS PaymentMethod,
                        COALESCE(o.cash_received, 0)            AS CashReceived,
                        COALESCE(o.change_amount, 0)            AS ChangeAmount,
                        COALESCE(o.payment_remarks, '')         AS PaymentRemarks,
                        r.status                               AS Status,
                        r.void_reason                          AS VoidReason,
                        r.voided_at                            AS VoidedAt,
                        r.voided_by_user_id                    AS VoidedByUserId,
                        r.refund_amount                        AS RefundAmount
                    FROM   receipts r
                    LEFT JOIN orders o ON r.order_id = o.id
                    WHERE  r.id = @id
                    LIMIT  1;";
                cmd.Parameters.AddWithValue("@id", id);
                using var reader = cmd.ExecuteReader();
                return reader.Read() ? MapReceipt(reader) : null;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[ReceiptsService] GetById: {ex.Message}");
                return null;
            }
        }

        public static ReceiptsModel? GetByOrderId(int orderId)
        {
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                using var cmd  = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT
                        r.id                                  AS ReceiptId,
                        r.order_id                            AS OrderId,
                        COALESCE(o.table_number, '')          AS TableNumber,
                        COALESCE(
                            strftime('%m/%d/%Y %H:%M', r.issued_at),
                            strftime('%m/%d/%Y %H:%M', o.created_at),
                            '—'
                        )                                     AS Date,
                        r.amount_paid                         AS Amount,
                        COALESCE(o.total_amount, r.amount_paid) AS OrderTotal,
                        COALESCE(o.payment_method, 'Cash')      AS PaymentMethod,
                        COALESCE(o.cash_received, 0)            AS CashReceived,
                        COALESCE(o.change_amount, 0)            AS ChangeAmount,
                        COALESCE(o.payment_remarks, '')         AS PaymentRemarks,
                        r.status                               AS Status,
                        r.void_reason                          AS VoidReason,
                        r.voided_at                            AS VoidedAt,
                        r.voided_by_user_id                    AS VoidedByUserId,
                        r.refund_amount                        AS RefundAmount
                    FROM   receipts r
                    LEFT JOIN orders o ON r.order_id = o.id
                    WHERE  r.order_id = @oid
                    LIMIT  1;";
                cmd.Parameters.AddWithValue("@oid", orderId);
                using var reader = cmd.ExecuteReader();
                return reader.Read() ? MapReceipt(reader) : null;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[ReceiptsService] GetByOrderId: {ex.Message}");
                return null;
            }
        }

        // —— Create —————————————————————————————————————————————————————————————

        public static int Create(ReceiptsModel model)
        {
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                using var cmd  = conn.CreateCommand();
                cmd.CommandText = @"
                    INSERT INTO receipts (order_id, amount_paid, issued_at)
                    VALUES (@orderId, @amount, datetime('now'));
                    SELECT last_insert_rowid();";
                cmd.Parameters.AddWithValue("@orderId", model.OrderId);
                cmd.Parameters.AddWithValue("@amount",  model.Amount);
                return Convert.ToInt32(cmd.ExecuteScalar());
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[ReceiptsService] Create: {ex.Message}");
                return 0;
            }
        }

        // —— Update —————————————————————————————————————————————————————————————

        public static void Update(ReceiptsModel model)
        {
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                using var cmd  = conn.CreateCommand();
                cmd.CommandText = @"
                    UPDATE receipts
                    SET    order_id    = @orderId,
                           amount_paid = @amount
                    WHERE  id = @id;";
                cmd.Parameters.AddWithValue("@orderId", model.OrderId);
                cmd.Parameters.AddWithValue("@amount",  model.Amount);
                cmd.Parameters.AddWithValue("@id",      model.ReceiptId);
                cmd.ExecuteNonQuery();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[ReceiptsService] Update: {ex.Message}");
            }
        }

        // —— Delete —————————————————————————————————————————————————————————————

        public static void Delete(int id)
        {
            if (!Session.IsAdmin)
                throw new UnauthorizedAccessException("Only an administrator can delete receipts.");

            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                using var cmd  = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM receipts WHERE id = @id;";
                cmd.Parameters.AddWithValue("@id", id);
                cmd.ExecuteNonQuery();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[ReceiptsService] Delete: {ex.Message}");
            }
        }

        public static bool CanManageReceipts()
        {
            if (!Session.IsLoggedIn) return false;
            if (Session.IsAdmin) return true;
            return new RoleService().GetModulesForRole(Session.CurrentUserRole)
                .Contains("Receipts", StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Voids a receipt without deleting history, reverses the order's stock,
        /// reverses cash reconciliation, and records the actor and reason.
        /// </summary>
        public static void VoidOrRefund(int receiptId, string reason)
        {
            if (!CanManageReceipts())
                throw new UnauthorizedAccessException("Your role does not have Receipts access.");
            if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 3)
                throw new ArgumentException("A void/refund reason is required.", nameof(reason));

            using var conn = SqliteConnectionFactory.CreateOpenConnection();
            using var tx = conn.BeginTransaction();
            try
            {
                int orderId;
                decimal amount;
                string status;
                string paymentMethod;
                decimal cashReceived;
                decimal changeAmount;
                OrderType orderType;
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = @"
                        SELECT r.order_id, r.amount_paid, COALESCE(r.status,'Active'),
                               COALESCE(o.payment_method,'Cash'), COALESCE(o.cash_received,0),
                               COALESCE(o.change_amount,0), COALESCE(o.order_type,'NotApplicable')
                        FROM receipts r LEFT JOIN orders o ON o.id=r.order_id
                        WHERE r.id=@id LIMIT 1;";
                    cmd.Parameters.AddWithValue("@id", receiptId);
                    using var reader = cmd.ExecuteReader();
                    if (!reader.Read()) throw new InvalidOperationException("Receipt was not found.");
                    orderId = reader.GetInt32(0);
                    amount = Convert.ToDecimal(reader.GetValue(1));
                    status = reader.GetString(2);
                    paymentMethod = reader.GetString(3);
                    cashReceived = Convert.ToDecimal(reader.GetValue(4));
                    changeAmount = Convert.ToDecimal(reader.GetValue(5));
                    Enum.TryParse(reader.GetString(6), true, out orderType);
                }

                if (!string.Equals(status, "Active", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("This receipt has already been voided/refunded.");

                var items = new OrderService().GetOrderItems(orderId);
                new ReversalEngine().ApplyWithinTransaction(conn, tx, items, orderType);

                using (var update = conn.CreateCommand())
                {
                    update.Transaction = tx;
                    update.CommandText = @"
                        UPDATE receipts SET status='Voided', void_reason=@reason,
                            voided_by_user_id=@userId, voided_at=datetime('now'), refund_amount=@amount
                        WHERE id=@id AND COALESCE(status,'Active')='Active';";
                    update.Parameters.AddWithValue("@reason", reason.Trim());
                    update.Parameters.AddWithValue("@userId", Session.CurrentUserId);
                    update.Parameters.AddWithValue("@amount", (double)amount);
                    update.Parameters.AddWithValue("@id", receiptId);
                    if (update.ExecuteNonQuery() != 1)
                        throw new InvalidOperationException("Receipt was already voided/refunded.");
                }

                using (var order = conn.CreateCommand())
                {
                    order.Transaction = tx;
                    order.CommandText = "UPDATE orders SET payment_status='Voided', order_status='Cancelled' WHERE id=@id;";
                    order.Parameters.AddWithValue("@id", orderId);
                    order.ExecuteNonQuery();
                }

                using (var recon = conn.CreateCommand())
                {
                    recon.Transaction = tx;
                    recon.CommandText = @"
                        INSERT INTO cash_reconciliation
                            (order_id, payment_method, sale_amount, cash_received, change_amount, remarks)
                        VALUES (@orderId, @method, @amount, @cash, @change, @remarks);";
                    recon.Parameters.AddWithValue("@orderId", orderId);
                    recon.Parameters.AddWithValue("@method", paymentMethod);
                    recon.Parameters.AddWithValue("@amount", (double)-amount);
                    recon.Parameters.AddWithValue("@cash", (double)(paymentMethod.Equals("Cash", StringComparison.OrdinalIgnoreCase) ? -cashReceived : 0m));
                    recon.Parameters.AddWithValue("@change", (double)(paymentMethod.Equals("Cash", StringComparison.OrdinalIgnoreCase) ? -changeAmount : 0m));
                    recon.Parameters.AddWithValue("@remarks", "Receipt void/refund: " + reason.Trim());
                    recon.ExecuteNonQuery();
                }

                using (var audit = conn.CreateCommand())
                {
                    audit.Transaction = tx;
                    audit.CommandText = @"
                        INSERT INTO audit_logs
                            (user_id, action_type, entity_type, entity_id, old_value, new_value, description)
                        VALUES (@userId, 'VOID_REFUND', 'Receipt', @id, @oldValue, @newValue, @description);";
                    audit.Parameters.AddWithValue("@userId", Session.CurrentUserId);
                    audit.Parameters.AddWithValue("@id", receiptId);
                    audit.Parameters.AddWithValue("@oldValue", "Active");
                    audit.Parameters.AddWithValue("@newValue", "Voided");
                    audit.Parameters.AddWithValue("@description", reason.Trim());
                    audit.ExecuteNonQuery();
                }

                tx.Commit();
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        public static void DeleteByOrderId(int orderId)
        {
            if (!Session.IsAdmin)
                throw new UnauthorizedAccessException("Only an administrator can delete receipts.");

            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                using var cmd  = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM receipts WHERE order_id = @oid;";
                cmd.Parameters.AddWithValue("@oid", orderId);
                cmd.ExecuteNonQuery();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[ReceiptsService] DeleteByOrderId: {ex.Message}");
            }
        }

        // —— Sync helpers ———————————————————————————————————————————————————————

        public static int? EnsureForPaidOrder(int orderId)
        {
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();

                string? paymentStatus = null;
                decimal total = 0m;
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT payment_status, COALESCE(total_amount,0) FROM orders WHERE id=@id;";
                    cmd.Parameters.AddWithValue("@id", orderId);
                    using var r = cmd.ExecuteReader();
                    if (r.Read())
                    {
                        paymentStatus = r.IsDBNull(0) ? null : r.GetString(0);
                        total = Convert.ToDecimal(r.GetValue(1));
                    }
                }

                if (!string.Equals(paymentStatus, "Paid", StringComparison.OrdinalIgnoreCase))
                    return null;

                // Upsert: update amount if receipt exists, insert if not
                using (var check = conn.CreateCommand())
                {
                    check.CommandText = "SELECT id FROM receipts WHERE order_id=@oid LIMIT 1;";
                    check.Parameters.AddWithValue("@oid", orderId);
                    var existing = check.ExecuteScalar();
                    if (existing != null && existing != DBNull.Value)
                    {
                        var rid = Convert.ToInt32(existing);
                        using var upd = conn.CreateCommand();
                        upd.CommandText = "UPDATE receipts SET amount_paid=@amt WHERE id=@rid;";
                        upd.Parameters.AddWithValue("@amt", total);
                        upd.Parameters.AddWithValue("@rid", rid);
                        upd.ExecuteNonQuery();
                        return rid;
                    }
                }

                using (var ins = conn.CreateCommand())
                {
                    ins.CommandText = @"
                        INSERT INTO receipts (order_id, amount_paid, issued_at)
                        VALUES (@oid, @amt, datetime('now'));
                        SELECT last_insert_rowid();";
                    ins.Parameters.AddWithValue("@oid", orderId);
                    ins.Parameters.AddWithValue("@amt", total);
                    return Convert.ToInt32(ins.ExecuteScalar());
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[ReceiptsService] EnsureForPaidOrder: {ex.Message}");
                return null;
            }
        }

        public static void SyncForOrder(int orderId)
        {
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                string? paymentStatus = null;
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT payment_status FROM orders WHERE id=@id;";
                    cmd.Parameters.AddWithValue("@id", orderId);
                    var val = cmd.ExecuteScalar();
                    paymentStatus = val == null || val == DBNull.Value ? null : val.ToString();
                }

                if (string.Equals(paymentStatus, "Paid", StringComparison.OrdinalIgnoreCase))
                    EnsureForPaidOrder(orderId);
                else
                    DeleteByOrderId(orderId);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[ReceiptsService] SyncForOrder: {ex.Message}");
            }
        }

        public static int EnsureAllForPaidOrders()
        {
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                using var cmd  = conn.CreateCommand();
                cmd.CommandText = @"
                    INSERT INTO receipts (order_id, amount_paid, issued_at)
                    SELECT o.id, COALESCE(o.total_amount, 0), datetime('now')
                    FROM   orders o
                    LEFT JOIN receipts r ON r.order_id = o.id
                    WHERE  o.payment_status = 'Paid'
                      AND  r.id IS NULL;";
                return cmd.ExecuteNonQuery();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[ReceiptsService] EnsureAllForPaidOrders: {ex.Message}");
                return 0;
            }
        }

        // —— Receipt details (header + lines) ———————————————————————————————————

        public static ReceiptDetailsModel? GetDetailsByReceiptId(int receiptId)
        {
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();

                ReceiptsModel? header = null;
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        SELECT
                            r.id                                  AS ReceiptId,
                            r.order_id                            AS OrderId,
                            COALESCE(o.table_number, '')          AS TableNumber,
                            COALESCE(
                                strftime('%m/%d/%Y %H:%M', r.issued_at),
                                strftime('%m/%d/%Y %H:%M', o.created_at),
                                '—'
                            )                                     AS Date,
                            r.amount_paid                         AS Amount,
                            COALESCE(o.total_amount, r.amount_paid) AS OrderTotal,
                            COALESCE(o.payment_method, 'Cash')    AS PaymentMethod,
                            COALESCE(o.cash_received, 0)           AS CashReceived,
                            COALESCE(o.change_amount, 0)           AS ChangeAmount,
                            COALESCE(o.payment_remarks, '')        AS PaymentRemarks,
                            r.status                               AS Status,
                            r.void_reason                          AS VoidReason,
                            r.voided_at                            AS VoidedAt,
                            r.voided_by_user_id                    AS VoidedByUserId,
                            r.refund_amount                        AS RefundAmount
                        FROM   receipts r
                        LEFT JOIN orders o ON o.id = r.order_id
                        WHERE  r.id = @rid
                        LIMIT  1;";
                    cmd.Parameters.AddWithValue("@rid", receiptId);
                    using var rh = cmd.ExecuteReader();
                    if (rh.Read()) header = MapReceipt(rh);
                }

                if (header == null) return null;

                var details = new ReceiptDetailsModel { Header = header };

                using (var cmd = conn.CreateCommand())
                {
                    bool isStoreMode = SettingsService.Instance.CurrentMode == SystemMode.StoreMode;

                    cmd.CommandText = isStoreMode
                        ? @"SELECT
                                oi.product_id   AS ProductId,
                                inv.ProductName AS ProductName,
                                oi.quantity     AS Quantity,
                                oi.unit_price   AS UnitPrice,
                                COALESCE(inv.Cost, 0) AS Cost,
                                COALESCE(inv.CategoryName, 'Uncategorized') AS Category
                            FROM   order_items oi
                            INNER JOIN orders o  ON o.id  = oi.order_id
                            LEFT  JOIN inventory_items inv ON inv.Id = oi.product_id
                            WHERE  o.id = @orderId;"
                        : @"SELECT
                                oi.product_id AS ProductId,
                                m.Name        AS ProductName,
                                oi.quantity   AS Quantity,
                                oi.unit_price AS UnitPrice,
                                0 AS Cost,
                                COALESCE(m.Category, 'Uncategorized') AS Category
                            FROM   order_items oi
                            INNER JOIN orders o ON o.id = oi.order_id
                            LEFT  JOIN menu   m ON m.Id = oi.product_id
                            WHERE  o.id = @orderId;";
                    cmd.Parameters.AddWithValue("@orderId", header.OrderId);
                    using var rl = cmd.ExecuteReader();
                    while (rl.Read())
                    {
                        details.Lines.Add(new ReceiptLineModel
                        {
                            ProductId   = rl.GetInt32(rl.GetOrdinal("ProductId")),
                            ProductName = rl.IsDBNull(rl.GetOrdinal("ProductName")) ? null : rl.GetString(rl.GetOrdinal("ProductName")),
                            Quantity    = rl.GetInt32(rl.GetOrdinal("Quantity")),
                            UnitPrice   = Convert.ToDecimal(rl.GetValue(rl.GetOrdinal("UnitPrice"))),
                            Cost        = Convert.ToDecimal(rl.GetValue(rl.GetOrdinal("Cost"))),
                            Category    = rl.IsDBNull(rl.GetOrdinal("Category")) ? "Uncategorized" : rl.GetString(rl.GetOrdinal("Category")),
                        });
                    }
                }

                return details;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[ReceiptsService] GetDetailsByReceiptId: {ex.Message}");
                return null;
            }
        }

        // —— Mapper —————————————————————————————————————————————————————————————

        private static ReceiptsModel MapReceipt(IDataRecord r) => new ReceiptsModel
        {
            ReceiptId   = r.GetInt32(r.GetOrdinal("ReceiptId")),
            OrderId     = r.GetInt32(r.GetOrdinal("OrderId")),
            // BUG 14 FIX: preserve the raw table number string — non-numeric values
            // like "A1" or "VIP-1" are now stored correctly instead of becoming 0.
            TableNumber = ReadTableNumber(r, "TableNumber"),
            Date        = r.IsDBNull(r.GetOrdinal("Date")) ? string.Empty : r.GetString(r.GetOrdinal("Date")),
            Amount      = r.IsDBNull(r.GetOrdinal("Amount")) ? 0m : Convert.ToDecimal(r.GetValue(r.GetOrdinal("Amount"))),
            OrderTotal  = r.IsDBNull(r.GetOrdinal("OrderTotal")) ? 0m : Convert.ToDecimal(r.GetValue(r.GetOrdinal("OrderTotal"))),
            PaymentMethod = r.IsDBNull(r.GetOrdinal("PaymentMethod")) ? "Cash" : r.GetString(r.GetOrdinal("PaymentMethod")),
            CashReceived = r.IsDBNull(r.GetOrdinal("CashReceived")) ? 0m : Convert.ToDecimal(r.GetValue(r.GetOrdinal("CashReceived"))),
            ChangeAmount = r.IsDBNull(r.GetOrdinal("ChangeAmount")) ? 0m : Convert.ToDecimal(r.GetValue(r.GetOrdinal("ChangeAmount"))),
            PaymentRemarks = r.IsDBNull(r.GetOrdinal("PaymentRemarks")) ? string.Empty : r.GetString(r.GetOrdinal("PaymentRemarks")),
            Status      = r.IsDBNull(r.GetOrdinal("Status")) ? "Active" : r.GetString(r.GetOrdinal("Status")),
            VoidReason  = r.IsDBNull(r.GetOrdinal("VoidReason")) ? string.Empty : r.GetString(r.GetOrdinal("VoidReason")),
            VoidedAt    = r.IsDBNull(r.GetOrdinal("VoidedAt")) ? null : DateTime.TryParse(r.GetString(r.GetOrdinal("VoidedAt")), out var voidedAt) ? voidedAt : null,
            VoidedByUserId = r.IsDBNull(r.GetOrdinal("VoidedByUserId")) ? null : r.GetInt32(r.GetOrdinal("VoidedByUserId")),
            RefundAmount = r.IsDBNull(r.GetOrdinal("RefundAmount")) ? 0m : Convert.ToDecimal(r.GetValue(r.GetOrdinal("RefundAmount"))),
        };

        private static string? ReadTableNumber(IDataRecord r, string col)
        {
            int ord = r.GetOrdinal(col);
            if (r.IsDBNull(ord)) return null;
            var s = r.GetString(ord);
            return string.IsNullOrWhiteSpace(s) ? null : s;
        }
    }
}

// —— Lightweight DTOs (unchanged) ——————————————————————————————————————————————
namespace SihyuPOSPayroll.Models
{
    public class ReceiptDetailsModel
    {
        public ReceiptsModel Header { get; set; } = new ReceiptsModel();
        public List<ReceiptLineModel> Lines { get; set; } = new List<ReceiptLineModel>();
        public int TotalUnits => Lines.Sum(l => l.Quantity);
        public string BreakdownSummary => $"{Lines.Count} SKUs • {TotalUnits} total units";
        public decimal GrandTotal
        {
            get { decimal s = 0m; foreach (var l in Lines) s += l.Subtotal; return s; }
        }
        public decimal VatableAmount => Header.Amount / 1.12m;
        public decimal VatAmount => Header.Amount - VatableAmount;
    }

    public class ReceiptLineModel
    {
        public int      ProductId   { get; set; }
        public string?  ProductName { get; set; }
        public int      Quantity    { get; set; }
        public decimal  UnitPrice   { get; set; }
        public decimal  Cost        { get; set; }
        public string?  Category    { get; set; }
        public decimal  Subtotal    => UnitPrice * Quantity;
        public decimal  CostTotal   => Cost * Quantity;
    }
}
