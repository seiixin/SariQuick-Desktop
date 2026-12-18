#nullable enable
using Microsoft.Data.Sqlite;
using SihyuPOSPayroll.Data;
using SihyuPOSPayroll.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace SihyuPOSPayroll.Services
{
    public sealed class InventoryQuantityAdjustment
    {
        public int ItemId { get; init; }
        public int? SetQuantity { get; init; }
        public int Delta { get; init; }
        public string Reason { get; init; } = "AI Assistant inventory adjustment";
    }

    public sealed class InventoryPriceAdjustment
    {
        public int ItemId { get; init; }
        public decimal? SetPrice { get; init; }
        public decimal? ProfitPerUnit { get; init; }
        public decimal? ProfitPercent { get; init; }
        public string Reason { get; init; } = "AI Assistant price adjustment";
    }

    /// <summary>
    /// CRUD and transactional domain service for the <c>inventory_items</c> table (SQLite).
    /// Column names are PascalCase (with <c>store_id</c>) to match the existing schema and query patterns.
    /// Schema is created by <see cref="AuthSchemaInitializer"/>.
    /// </summary>
    public class InventoryService
    {
        // Schema is guaranteed by AuthSchemaInitializer — no constructor work needed.

        // ── Read ───────────────────────────────────────────────────────────────

        public int GetCurrentStoreId()
        {
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT SettingValue FROM SystemSettings WHERE SettingKey = 'StoreId' LIMIT 1;";
                var raw = cmd.ExecuteScalar() as string;
                if (int.TryParse(raw, out var storeId) && storeId > 0)
                    return storeId;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[InventoryService] GetCurrentStoreId: {ex.Message}");
            }
            return 1;
        }

        public ObservableCollection<InventoryItem> GetAllItems()
        {
            var items = new ObservableCollection<InventoryItem>();
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                using var cmd  = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT Id, store_id, Barcode, ProductName, CategoryName, Unit,
                           Quantity, Cost, Price, ExpiryDate, ImagePath
                    FROM   inventory_items
                    ORDER  BY ProductName;";

                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    items.Add(MapItem(reader));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[InventoryService] GetAllItems: {ex.Message}");
            }
            return items;
        }

        public List<InventoryItem> GetItemsByStore(int storeId)
        {
            var items = new List<InventoryItem>();
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                using var cmd  = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT Id, store_id, Barcode, ProductName, CategoryName, Unit,
                           Quantity, Cost, Price, ExpiryDate, ImagePath
                    FROM   inventory_items
                    WHERE  store_id = @storeId
                    ORDER  BY ProductName;";
                cmd.Parameters.AddWithValue("@storeId", storeId);

                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    items.Add(MapItem(reader));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[InventoryService] GetItemsByStore: {ex.Message}");
            }
            return items;
        }

        public InventoryItem? GetItemByBarcode(string barcode)
        {
            if (string.IsNullOrWhiteSpace(barcode)) return null;
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                using var cmd  = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT Id, store_id, Barcode, ProductName, CategoryName, Unit,
                           Quantity, Cost, Price, ExpiryDate, ImagePath
                    FROM   inventory_items
                    WHERE  Barcode = @barcode
                    LIMIT  1;";
                cmd.Parameters.AddWithValue("@barcode", barcode.Trim());
                using var reader = cmd.ExecuteReader();
                return reader.Read() ? MapItem(reader) : null;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[InventoryService] GetItemByBarcode: {ex.Message}");
                return null;
            }
        }

        public InventoryItem? GetItemById(int id)
        {
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                using var cmd  = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT Id, store_id, Barcode, ProductName, CategoryName, Unit,
                           Quantity, Cost, Price, ExpiryDate, ImagePath
                    FROM   inventory_items
                    WHERE  Id = @id;";
                cmd.Parameters.AddWithValue("@id", id);
                using var reader = cmd.ExecuteReader();
                return reader.Read() ? MapItem(reader) : null;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[InventoryService] GetItemById: {ex.Message}");
                return null;
            }
        }

        public ObservableCollection<InventoryItem> SearchItems(string searchText)
        {
            if (string.IsNullOrWhiteSpace(searchText)) return GetAllItems();

            var items = new ObservableCollection<InventoryItem>();
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                using var cmd  = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT Id, store_id, Barcode, ProductName, CategoryName, Unit,
                           Quantity, Cost, Price, ExpiryDate, ImagePath
                    FROM   inventory_items
                    WHERE  ProductName  LIKE @q
                       OR  CategoryName LIKE @q
                       OR  Barcode      LIKE @q
                    ORDER  BY ProductName;";
                cmd.Parameters.AddWithValue("@q", $"%{searchText}%");
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    items.Add(MapItem(reader));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[InventoryService] SearchItems: {ex.Message}");
            }
            return items;
        }

        /// <summary>Items expiring within the next 7 days (or already expired).</summary>
        public ObservableCollection<InventoryItem> GetExpiringItems()
        {
            var items = new ObservableCollection<InventoryItem>();
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                using var cmd  = conn.CreateCommand();
                // TEXT date comparison works correctly for ISO-8601 'YYYY-MM-DD' strings.
                cmd.CommandText = @"
                    SELECT Id, store_id, Barcode, ProductName, CategoryName, Unit,
                           Quantity, Cost, Price, ExpiryDate, ImagePath
                    FROM   inventory_items
                    WHERE  ExpiryDate IS NOT NULL
                      AND  ExpiryDate <= date('now', '+7 days')
                    ORDER  BY ExpiryDate;";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    items.Add(MapItem(reader));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[InventoryService] GetExpiringItems: {ex.Message}");
            }
            return items;
        }

        public ObservableCollection<InventoryItem> GetLowStockItems(int threshold = 10)
        {
            var items = new ObservableCollection<InventoryItem>();
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                using var cmd  = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT Id, store_id, Barcode, ProductName, CategoryName, Unit,
                           Quantity, Cost, Price, ExpiryDate, ImagePath
                    FROM   inventory_items
                    WHERE  Quantity <= @threshold
                    ORDER  BY Quantity;";
                cmd.Parameters.AddWithValue("@threshold", threshold);
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    items.Add(MapItem(reader));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[InventoryService] GetLowStockItems: {ex.Message}");
            }
            return items;
        }

        // ── Create ─────────────────────────────────────────────────────────────

        public bool AddItem(InventoryItem item)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                using var tx = conn.BeginTransaction();
                int id = CreateItemWithinTransaction(conn, tx, item, recordInitialMovement: true);
                item.Id = id;
                tx.Commit();
                return id > 0;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[InventoryService] AddItem: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Creates a new inventory item inside an active <see cref="SqliteTransaction"/>,
        /// ensuring its category exists in <c>inventory_categories</c>.
        /// </summary>
        public int CreateItemWithinTransaction(SqliteConnection conn, SqliteTransaction tx, InventoryItem item,
            bool recordInitialMovement = true)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));
            if (string.IsNullOrWhiteSpace(item.ProductName))
                throw new InvalidOperationException("Product name is required.");

            if (!string.IsNullOrWhiteSpace(item.CategoryName))
            {
                using var catCmd = conn.CreateCommand();
                catCmd.Transaction = tx;
                catCmd.CommandText = "INSERT OR IGNORE INTO inventory_categories (Name) VALUES (@name);";
                catCmd.Parameters.AddWithValue("@name", item.CategoryName.Trim());
                catCmd.ExecuteNonQuery();
            }

            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = @"
                INSERT INTO inventory_items
                    (store_id, Barcode, ProductName, CategoryName, Unit, Quantity, Cost, Price, ExpiryDate, ImagePath)
                VALUES
                    (@storeId, @barcode, @productName, @categoryName, @unit, @quantity, @cost, @price, @expiryDate, @imagePath);";

            BindItemParams(cmd, item);
            if (cmd.ExecuteNonQuery() <= 0)
                throw new InvalidOperationException($"Failed to create inventory item '{item.ProductName}'.");

            using var idCmd = conn.CreateCommand();
            idCmd.Transaction = tx;
            idCmd.CommandText = "SELECT last_insert_rowid();";
            int id = Convert.ToInt32(idCmd.ExecuteScalar());
            item.Id = id;

            if (recordInitialMovement)
            {
                RecordMovement(conn, tx, id, item.Quantity, item.Quantity, item.Cost,
                    "Restock", item.Supplier ?? string.Empty, "Initial inventory item");
            }

            return id;
        }

        // ── Update ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Posts a positive stock addition inside an active <see cref="SqliteTransaction"/>
        /// and records a <c>Restock</c> row in <c>inventory_movements</c>.
        /// </summary>
        public (int BeforeQuantity, int AfterQuantity, string ProductName) AddStockWithinTransaction(
            SqliteConnection conn,
            SqliteTransaction tx,
            int itemId,
            int storeId,
            int quantityToAdd,
            decimal? unitCost,
            string supplier,
            string remarks)
        {
            if (quantityToAdd <= 0)
                throw new InvalidOperationException($"Quantity to add for item {itemId} must be greater than zero.");

            int beforeQuantity;
            string productName;
            decimal currentCost;

            using (var selectCmd = conn.CreateCommand())
            {
                selectCmd.Transaction = tx;
                selectCmd.CommandText = @"
                    SELECT Quantity, ProductName, Cost
                    FROM   inventory_items
                    WHERE  Id = @id AND store_id = @storeId
                    LIMIT  1;";
                selectCmd.Parameters.AddWithValue("@id", itemId);
                selectCmd.Parameters.AddWithValue("@storeId", storeId);

                using var reader = selectCmd.ExecuteReader();
                if (!reader.Read())
                    throw new InvalidOperationException($"Inventory item #{itemId} was not found for store {storeId}.");

                beforeQuantity = reader.GetInt32(0);
                productName = reader.GetString(1);
                currentCost = Convert.ToDecimal(reader.GetValue(2));
            }

            int afterQuantity = beforeQuantity + quantityToAdd;
            decimal effectiveCost = unitCost.HasValue && unitCost.Value > 0m ? unitCost.Value : currentCost;

            using (var updateCmd = conn.CreateCommand())
            {
                updateCmd.Transaction = tx;
                updateCmd.CommandText = @"
                    UPDATE inventory_items
                    SET    Quantity  = @after,
                           Cost      = @cost,
                           UpdatedAt = datetime('now')
                    WHERE  Id = @id AND store_id = @storeId;";
                updateCmd.Parameters.AddWithValue("@after", afterQuantity);
                updateCmd.Parameters.AddWithValue("@cost", effectiveCost);
                updateCmd.Parameters.AddWithValue("@id", itemId);
                updateCmd.Parameters.AddWithValue("@storeId", storeId);
                if (updateCmd.ExecuteNonQuery() == 0)
                    throw new InvalidOperationException($"Failed to update stock for inventory item #{itemId}.");
            }

            RecordMovement(conn, tx, itemId, quantityToAdd, afterQuantity, effectiveCost,
                "Restock", supplier ?? string.Empty, remarks ?? string.Empty);

            return (beforeQuantity, afterQuantity, productName);
        }

        /// <summary>
        /// Atomically increments the Quantity of an item by <paramref name="delta"/> (default +1).
        /// Returns the new quantity, or -1 on failure.
        /// </summary>
        public int IncrementItemQuantity(int itemId, int delta = 1)
            => IncrementItemQuantity(itemId, delta, string.Empty, "Quick stock adjustment");

        public int IncrementItemQuantity(int itemId, int delta, string supplier, string remarks)
        {
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();

                // BUG 4 FIX: SQLite's ExecuteScalar() returns null for an UPDATE because
                // UPDATE produces no result set. Split into two separate commands so the
                // SELECT actually executes.
                // BUG 25 FIX: when delta is negative (a deduction), only apply it if
                // sufficient stock remains. This prevents Quantity going below zero.
                using (var updateCmd = conn.CreateCommand())
                {
                    updateCmd.CommandText = delta >= 0
                        ? @"UPDATE inventory_items
                            SET    Quantity   = Quantity + @delta,
                                   UpdatedAt = datetime('now')
                            WHERE  Id = @id;"
                        : @"UPDATE inventory_items
                            SET    Quantity   = Quantity + @delta,
                                   UpdatedAt = datetime('now')
                            WHERE  Id = @id AND Quantity >= @absDelta;";
                    updateCmd.Parameters.AddWithValue("@delta", delta);
                    updateCmd.Parameters.AddWithValue("@id",    itemId);
                    if (delta < 0)
                        updateCmd.Parameters.AddWithValue("@absDelta", Math.Abs(delta));
                    updateCmd.ExecuteNonQuery();
                }

                using var selectCmd = conn.CreateCommand();
                selectCmd.CommandText = "SELECT Quantity FROM inventory_items WHERE Id = @id;";
                selectCmd.Parameters.AddWithValue("@id", itemId);
                var result = selectCmd.ExecuteScalar();
                if (result is null) return -1;
                int newQuantity = Convert.ToInt32(result);
                using var detailCmd = conn.CreateCommand();
                detailCmd.CommandText = "SELECT ProductName, Cost FROM inventory_items WHERE Id = @id;";
                detailCmd.Parameters.AddWithValue("@id", itemId);
                using var reader = detailCmd.ExecuteReader();
                if (!reader.Read()) return -1;
                string productName = reader.GetString(0);
                decimal cost = Convert.ToDecimal(reader.GetValue(1));
                reader.Close();
                RecordMovement(conn, null, itemId, delta, newQuantity, cost,
                    delta >= 0 ? "Restock" : "Adjustment", supplier, remarks);
                return newQuantity;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[InventoryService] IncrementItemQuantity: {ex.Message}");
                return -1;
            }
        }

        public List<(int ItemId, string ProductName, int BeforeQuantity, int AfterQuantity)> ApplyQuantityAdjustments(
            int storeId, IReadOnlyList<InventoryQuantityAdjustment> adjustments, string remarks)
        {
            if (adjustments == null || adjustments.Count == 0)
                throw new InvalidOperationException("No inventory adjustments were supplied.");

            using var conn = SqliteConnectionFactory.CreateOpenConnection();
            using var tx = conn.BeginTransaction();
            var results = new List<(int ItemId, string ProductName, int BeforeQuantity, int AfterQuantity)>();

            foreach (var adjustment in adjustments)
            {
                if (adjustment.ItemId <= 0)
                    throw new InvalidOperationException("Invalid inventory item selected.");
                if (adjustment.SetQuantity.HasValue && adjustment.Delta != 0)
                    throw new InvalidOperationException("An adjustment cannot use both set quantity and delta.");
                if (adjustment.SetQuantity is < 0)
                    throw new InvalidOperationException("Quantity cannot be negative.");

                int beforeQuantity;
                string productName;
                decimal cost;
                using (var select = conn.CreateCommand())
                {
                    select.Transaction = tx;
                    select.CommandText = @"SELECT Quantity, ProductName, Cost FROM inventory_items WHERE Id = @id AND store_id = @storeId LIMIT 1;";
                    select.Parameters.AddWithValue("@id", adjustment.ItemId);
                    select.Parameters.AddWithValue("@storeId", storeId);
                    using var reader = select.ExecuteReader();
                    if (!reader.Read())
                        throw new InvalidOperationException($"Inventory item #{adjustment.ItemId} was not found in the current store.");
                    beforeQuantity = reader.GetInt32(0);
                    productName = reader.GetString(1);
                    cost = Convert.ToDecimal(reader.GetValue(2));
                }

                var afterQuantity = adjustment.SetQuantity ?? checked(beforeQuantity + adjustment.Delta);
                if (afterQuantity < 0)
                    throw new InvalidOperationException($"{productName} cannot go below zero stock.");

                using (var update = conn.CreateCommand())
                {
                    update.Transaction = tx;
                    update.CommandText = @"UPDATE inventory_items SET Quantity = @quantity, UpdatedAt = datetime('now') WHERE Id = @id AND store_id = @storeId;";
                    update.Parameters.AddWithValue("@quantity", afterQuantity);
                    update.Parameters.AddWithValue("@id", adjustment.ItemId);
                    update.Parameters.AddWithValue("@storeId", storeId);
                    if (update.ExecuteNonQuery() != 1)
                        throw new InvalidOperationException($"Failed to update {productName}.");
                }

                var quantityDelta = afterQuantity - beforeQuantity;
                if (quantityDelta != 0)
                    RecordMovement(conn, tx, adjustment.ItemId, quantityDelta, afterQuantity, cost,
                        "AI Adjustment", "AI Assistant", string.IsNullOrWhiteSpace(adjustment.Reason) ? remarks : adjustment.Reason);

                results.Add((adjustment.ItemId, productName, beforeQuantity, afterQuantity));
            }

            tx.Commit();
            return results;
        }

        public List<(int ItemId, string ProductName, decimal BeforePrice, decimal AfterPrice)> ApplyPriceAdjustments(
            int storeId, IReadOnlyList<InventoryPriceAdjustment> adjustments)
        {
            if (adjustments == null || adjustments.Count == 0)
                throw new InvalidOperationException("No inventory price adjustments were supplied.");

            using var conn = SqliteConnectionFactory.CreateOpenConnection();
            using var tx = conn.BeginTransaction();
            var results = new List<(int ItemId, string ProductName, decimal BeforePrice, decimal AfterPrice)>();

            foreach (var adjustment in adjustments)
            {
                var priceModes = (adjustment.SetPrice.HasValue ? 1 : 0) +
                                 (adjustment.ProfitPerUnit.HasValue ? 1 : 0) +
                                 (adjustment.ProfitPercent.HasValue ? 1 : 0);
                if (adjustment.ItemId <= 0 || priceModes != 1)
                    throw new InvalidOperationException("Invalid selling price adjustment.");

                string productName;
                decimal cost;
                decimal beforePrice;
                using (var select = conn.CreateCommand())
                {
                    select.Transaction = tx;
                    select.CommandText = @"SELECT ProductName, Cost, Price FROM inventory_items WHERE Id = @id AND store_id = @storeId LIMIT 1;";
                    select.Parameters.AddWithValue("@id", adjustment.ItemId);
                    select.Parameters.AddWithValue("@storeId", storeId);
                    using var reader = select.ExecuteReader();
                    if (!reader.Read())
                        throw new InvalidOperationException($"Inventory item #{adjustment.ItemId} was not found in the current store.");
                    productName = reader.GetString(0);
                    cost = Convert.ToDecimal(reader.GetValue(1));
                    beforePrice = Convert.ToDecimal(reader.GetValue(2));
                }

                var afterPrice = adjustment.SetPrice
                    ?? (adjustment.ProfitPerUnit.HasValue
                        ? cost + adjustment.ProfitPerUnit.Value
                        : cost + (cost * adjustment.ProfitPercent!.Value / 100m));
                if (afterPrice <= 0m)
                    throw new InvalidOperationException($"Selling price for {productName} must be greater than zero.");

                using (var update = conn.CreateCommand())
                {
                    update.Transaction = tx;
                    update.CommandText = @"UPDATE inventory_items SET Price = @price, UpdatedAt = datetime('now') WHERE Id = @id AND store_id = @storeId;";
                    update.Parameters.AddWithValue("@price", afterPrice);
                    update.Parameters.AddWithValue("@id", adjustment.ItemId);
                    update.Parameters.AddWithValue("@storeId", storeId);
                    if (update.ExecuteNonQuery() != 1)
                        throw new InvalidOperationException($"Failed to update selling price for {productName}.");
                }

                results.Add((adjustment.ItemId, productName, beforePrice, afterPrice));
            }

            tx.Commit();
            return results;
        }

        public bool UpdateItem(InventoryItem item)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                int previousQuantity;
                using (var oldCmd = conn.CreateCommand())
                {
                    oldCmd.CommandText = "SELECT Quantity FROM inventory_items WHERE Id = @id;";
                    oldCmd.Parameters.AddWithValue("@id", item.Id);
                    var old = oldCmd.ExecuteScalar();
                    if (old == null) return false;
                    previousQuantity = Convert.ToInt32(old);
                }
                using var cmd  = conn.CreateCommand();
                cmd.CommandText = @"
                    UPDATE inventory_items SET
                        store_id     = @storeId,
                        Barcode      = @barcode,
                        ProductName  = @productName,
                        CategoryName = @categoryName,
                        Unit         = @unit,
                        Quantity     = @quantity,
                        Cost         = @cost,
                        Price        = @price,
                        ExpiryDate   = @expiryDate,
                        ImagePath    = @imagePath,
                        UpdatedAt    = datetime('now')
                    WHERE Id = @id;";

                BindItemParams(cmd, item);
                cmd.Parameters.AddWithValue("@id", item.Id);
                bool updated = cmd.ExecuteNonQuery() > 0;
                if (updated && item.Quantity != previousQuantity)
                    RecordMovement(conn, null, item.Id, item.Quantity - previousQuantity, item.Quantity,
                        item.Cost, item.Quantity > previousQuantity ? "Restock" : "Adjustment",
                        item.Supplier ?? string.Empty, "Manual inventory update");
                return updated;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[InventoryService] UpdateItem: {ex.Message}");
                return false;
            }
        }

        public List<InventoryMovementModel> GetMovementHistory(int? itemId = null, int? limit = 500)
        {
            var result = new List<InventoryMovementModel>();
            using var conn = SqliteConnectionFactory.CreateOpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT m.Id, m.InventoryItemId, i.ProductName, m.QuantityDelta,
                       m.QuantityAfter, m.UnitCost, m.TotalCost, m.MovementType,
                       m.Supplier, m.Remarks, m.RecordedAt
                FROM inventory_movements m
                LEFT JOIN inventory_items i ON i.Id = m.InventoryItemId
                WHERE (@itemId IS NULL OR m.InventoryItemId = @itemId)
                ORDER BY m.RecordedAt DESC, m.Id DESC LIMIT @limit;";
            cmd.Parameters.AddWithValue("@itemId", itemId.HasValue ? (object)itemId.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("@limit", limit.GetValueOrDefault(500));
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                result.Add(new InventoryMovementModel
                {
                    Id = reader.GetInt32(0), InventoryItemId = reader.GetInt32(1),
                    ProductName = reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                    QuantityDelta = reader.GetInt32(3), QuantityAfter = reader.GetInt32(4),
                    UnitCost = Convert.ToDecimal(reader.GetValue(5)), TotalCost = Convert.ToDecimal(reader.GetValue(6)),
                    MovementType = reader.GetString(7), Supplier = reader.GetString(8), Remarks = reader.GetString(9),
                    RecordedAt = DateTime.TryParse(reader.GetString(10), out var date) ? date : DateTime.MinValue
                });
            return result;
        }

        public decimal GetTotalRestockCost(DateTime? from = null, DateTime? toExclusive = null)
        {
            using var conn = SqliteConnectionFactory.CreateOpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT COALESCE(SUM(TotalCost), 0) FROM inventory_movements
                WHERE MovementType = 'Restock'
                  AND (@from IS NULL OR RecordedAt >= @from)
                  AND (@toExclusive IS NULL OR RecordedAt < @toExclusive);";
            cmd.Parameters.AddWithValue("@from", from.HasValue ? (object)from.Value.ToString("yyyy-MM-dd HH:mm:ss") : DBNull.Value);
            cmd.Parameters.AddWithValue("@toExclusive", toExclusive.HasValue ? (object)toExclusive.Value.ToString("yyyy-MM-dd HH:mm:ss") : DBNull.Value);
            return Convert.ToDecimal(cmd.ExecuteScalar());
        }

        private static void RecordMovement(SqliteConnection conn, SqliteTransaction? tx, int itemId, int delta, int quantityAfter,
            decimal unitCost, string type, string supplier, string remarks)
        {
            using var cmd = conn.CreateCommand();
            if (tx != null) cmd.Transaction = tx;
            cmd.CommandText = @"
                INSERT INTO inventory_movements
                    (InventoryItemId, QuantityDelta, QuantityAfter, UnitCost, TotalCost,
                     MovementType, Supplier, Remarks)
                VALUES (@itemId, @delta, @after, @cost, @total, @type, @supplier, @remarks);";
            cmd.Parameters.AddWithValue("@itemId", itemId);
            cmd.Parameters.AddWithValue("@delta", delta);
            cmd.Parameters.AddWithValue("@after", quantityAfter);
            cmd.Parameters.AddWithValue("@cost", (double)unitCost);
            cmd.Parameters.AddWithValue("@total", (double)(delta > 0 ? delta * unitCost : 0m));
            cmd.Parameters.AddWithValue("@type", type);
            cmd.Parameters.AddWithValue("@supplier", supplier ?? string.Empty);
            cmd.Parameters.AddWithValue("@remarks", remarks ?? string.Empty);
            cmd.ExecuteNonQuery();
        }

        // ── Delete ─────────────────────────────────────────────────────────────

        public bool DeleteItem(int id)
        {
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                using var cmd  = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM inventory_items WHERE Id = @id;";
                cmd.Parameters.AddWithValue("@id", id);
                return cmd.ExecuteNonQuery() > 0;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[InventoryService] DeleteItem: {ex.Message}");
                return false;
            }
        }

        // ── Legacy compat ──────────────────────────────────────────────────────
        /// <summary>
        /// No-op — schema and sample data are handled by
        /// <see cref="AuthSchemaInitializer"/> at startup.
        /// </summary>
        public void InitializeDatabase() { /* handled by AuthSchemaInitializer */ }

        // ── Private helpers ────────────────────────────────────────────────────

        private static InventoryItem MapItem(SqliteDataReader r) => new InventoryItem
        {
            Id           = r.GetInt32(r.GetOrdinal("Id")),
            StoreId      = r.IsDBNull(r.GetOrdinal("store_id")) ? 1 : r.GetInt32(r.GetOrdinal("store_id")),
            Barcode      = r.IsDBNull(r.GetOrdinal("Barcode"))      ? null : r.GetString(r.GetOrdinal("Barcode")),
            ProductName  = r.GetString(r.GetOrdinal("ProductName")),
            CategoryName = r.IsDBNull(r.GetOrdinal("CategoryName")) ? null : r.GetString(r.GetOrdinal("CategoryName")),
            Unit         = r.IsDBNull(r.GetOrdinal("Unit")) ? "pcs" : r.GetString(r.GetOrdinal("Unit")),
            Quantity     = r.GetInt32(r.GetOrdinal("Quantity")),
            Cost         = Convert.ToDecimal(r.GetValue(r.GetOrdinal("Cost"))),
            Price        = Convert.ToDecimal(r.GetValue(r.GetOrdinal("Price"))),
            ExpiryDate   = r.IsDBNull(r.GetOrdinal("ExpiryDate"))   ? null
                               : DateTime.TryParse(r.GetString(r.GetOrdinal("ExpiryDate")), out var d) ? d : null,
            ImagePath    = r.IsDBNull(r.GetOrdinal("ImagePath"))    ? null : r.GetString(r.GetOrdinal("ImagePath")),
        };

        private static void BindItemParams(SqliteCommand cmd, InventoryItem item)
        {
            cmd.Parameters.AddWithValue("@storeId",      item.StoreId > 0 ? item.StoreId : 1);
            cmd.Parameters.AddWithValue("@barcode",      (object?)item.Barcode      ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@productName",  item.ProductName.Trim());
            cmd.Parameters.AddWithValue("@categoryName", (object?)item.CategoryName ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@unit",         string.IsNullOrWhiteSpace(item.Unit) ? "pcs" : item.Unit.Trim());
            cmd.Parameters.AddWithValue("@quantity",     item.Quantity);
            cmd.Parameters.AddWithValue("@cost",         item.Cost);
            cmd.Parameters.AddWithValue("@price",        item.Price);
            cmd.Parameters.AddWithValue("@expiryDate",   item.ExpiryDate.HasValue
                                                             ? item.ExpiryDate.Value.ToString("yyyy-MM-dd")
                                                             : (object)DBNull.Value);
            cmd.Parameters.AddWithValue("@imagePath",    (object?)item.ImagePath    ?? DBNull.Value);
        }
    }
}
