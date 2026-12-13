#nullable enable
using Microsoft.Data.Sqlite;
using SihyuPOSPayroll.Data;
using SihyuPOSPayroll.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SihyuPOSPayroll.Services
{
    public class OrderService
    {
        // ── Table picker model ────────────────────────────────────────────────

        public sealed class TableOption
        {
            public string TableNumber { get; set; } = string.Empty;
            public string Status      { get; set; } = "Available";
            public bool   Selectable  => Status == "Available";
        }

        private static readonly string[] _openStatuses = { "Pending", "Preparing", "Served" };

        // ── Table picker ──────────────────────────────────────────────────────

        /// <summary>
        /// Returns all café tables with derived occupancy status.
        /// If <paramref name="currentOrderId"/> is supplied, that order's table
        /// is not counted as occupied (prevents blocking the current order's table).
        /// </summary>
        public List<TableOption> GetTablesForPicker(int? currentOrderId = null)
        {
            var result = new List<TableOption>();
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                using var cmd  = conn.CreateCommand();

                // SQLite does not support string interpolation of IN lists;
                // build a literal for the status values (safe — they are code constants).
                var inList = string.Join("','", _openStatuses);
                cmd.CommandText = $@"
                    SELECT
                        t.table_number AS TableNumber,
                        CASE WHEN EXISTS (
                            SELECT 1 FROM orders o
                            WHERE  o.table_number  = t.table_number
                              AND  o.payment_status = 'Unpaid'
                              AND  o.order_status  IN ('{inList}')
                              AND  (@ignoreId IS NULL OR o.id != @ignoreId)
                        ) THEN 'Occupied' ELSE 'Available' END AS Status
                    FROM   cafe_tables t
                    ORDER  BY t.table_number;";

                cmd.Parameters.AddWithValue("@ignoreId",
                    currentOrderId.HasValue ? (object)currentOrderId.Value : DBNull.Value);

                using var r = cmd.ExecuteReader();
                while (r.Read())
                    result.Add(new TableOption
                    {
                        TableNumber = r.GetString(r.GetOrdinal("TableNumber")),
                        Status      = r.GetString(r.GetOrdinal("Status")),
                    });
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[OrderService] GetTablesForPicker: {ex.Message}");
            }
            return result;
        }

        // ── READ ──────────────────────────────────────────────────────────────

        public List<OrderModel> GetAllOrders()
        {
            var orders = new List<OrderModel>();
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                using var cmd  = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT id, customer_id, table_number, total_amount,
                           payment_status, payment_method, cash_received, change_amount,
                           payment_remarks, order_status, cash_register_id,
                           ordered_by_user_id, created_at, order_type
                    FROM   orders
                    ORDER  BY created_at DESC;";

                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    orders.Add(MapOrder(reader));
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[OrderService] GetAllOrders: {ex.Message}");
            }

            foreach (var order in orders)
                order.Items = GetOrderItems(order.Id);

            return orders;
        }

        public List<OrderItemModel> GetOrderItems(int orderId)
        {
            var items = new List<OrderItemModel>();
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                using var cmd  = conn.CreateCommand();

                bool isStoreMode = SettingsService.Instance.CurrentMode == SystemMode.StoreMode;

                if (isStoreMode)
                {
                    // StoreMode: product_ids in order_items reference inventory_items
                    cmd.CommandText = @"
                        SELECT
                            oi.id, oi.order_id, oi.product_id,
                            oi.quantity, oi.unit_price,
                            inv.ProductName  AS product_name,
                            inv.CategoryName AS category
                        FROM   order_items oi
                        LEFT JOIN inventory_items inv ON inv.Id = oi.product_id
                        WHERE  oi.order_id = @orderId;";
                }
                else
                {
                    // Restaurant mode: product_ids reference menu
                    cmd.CommandText = @"
                        SELECT
                            oi.id, oi.order_id, oi.product_id,
                            oi.quantity, oi.unit_price,
                            m.Name     AS product_name,
                            m.Category AS category
                        FROM   order_items oi
                        LEFT JOIN menu m ON m.Id = oi.product_id
                        WHERE  oi.order_id = @orderId;";
                }

                cmd.Parameters.AddWithValue("@orderId", orderId);

                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    items.Add(MapOrderItem(reader));
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[OrderService] GetOrderItems: {ex.Message}");
            }
            return items;
        }

        // ── CREATE ────────────────────────────────────────────────────────────

        public int AddOrder(OrderModel order)
        {
            if (order.Items?.Count > 0)
                order.TotalAmount = order.Items.Sum(x => x.UnitPrice * x.Quantity);

            if (order.CreatedAt == default)
                order.CreatedAt = DateTime.Now;

            using var conn = SqliteConnectionFactory.CreateOpenConnection();
            using var tx   = conn.BeginTransaction();
            try
            {
                EnsureTableAvailable(conn, tx, order.TableNumber, ignoreOrderId: null);

                int newOrderId;
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = @"
                        INSERT INTO orders
                            (customer_id, table_number, total_amount, payment_status,
                             payment_method, cash_received, change_amount, payment_remarks,
                             order_status, cash_register_id, ordered_by_user_id, created_at,
                             order_type)
                        VALUES
                            (@customerId, @tableNumber, @totalAmount, @paymentStatus,
                             @paymentMethod, @cashReceived, @changeAmount, @paymentRemarks,
                             @orderStatus, @cashRegisterId, @orderedByUserId, @createdAt,
                             @orderType);
                        SELECT last_insert_rowid();";

                    BindOrderParams(cmd, order);
                    newOrderId = Convert.ToInt32(cmd.ExecuteScalar());
                }

                if (order.Items != null)
                    foreach (var item in order.Items)
                        InsertOrderItem(conn, tx, newOrderId, item);

                if (order.PaymentStatus == PaymentStatus.Paid)
                {
                    // POS checkouts are persisted as Paid. Deduct stock inside
                    // this same transaction so a stock failure rolls back the
                    // order and receipt as well.
                    new DeductionEngine().ApplyWithinTransaction(
                        conn, tx, order.Items ?? Enumerable.Empty<OrderItemModel>(), order.OrderType);
                    EnsureReceiptExists(conn, tx, newOrderId, order);
                }

                if (order.PaymentStatus == PaymentStatus.Paid)
                    RecordPayment(conn, tx, newOrderId, order);
                if (order.PaymentStatus == PaymentStatus.Paid && order.PaymentMethod == "Credit" && order.CustomerId.HasValue)
                {
                    var outstanding = Math.Max(0m, order.TotalAmount - order.CashReceived);
                    if (outstanding > 0m)
                        CustomerService.RecordCredit(conn, tx, order.CustomerId.Value, newOrderId, outstanding, order.PaymentRemarks);
                }

                tx.Commit();
                return newOrderId;
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        // ── UPDATE ────────────────────────────────────────────────────────────

        public void UpdateOrder(OrderModel order)
        {
            if (order.Items?.Count > 0)
                order.TotalAmount = order.Items.Sum(x => x.UnitPrice * x.Quantity);

            using var conn = SqliteConnectionFactory.CreateOpenConnection();
            using var tx   = conn.BeginTransaction();
            try
            {
                // Capture previous payment status before overwriting
                string prevPayment = "Unpaid";
                using (var getPrev = conn.CreateCommand())
                {
                    getPrev.Transaction  = tx;
                    getPrev.CommandText  = "SELECT payment_status FROM orders WHERE id=@id LIMIT 1;";
                    getPrev.Parameters.AddWithValue("@id", order.Id);
                    var obj = getPrev.ExecuteScalar();
                    if (obj != null && obj != DBNull.Value)
                        prevPayment = obj.ToString() ?? "Unpaid";
                }

                EnsureTableAvailable(conn, tx, order.TableNumber, ignoreOrderId: order.Id);

                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = @"
                        UPDATE orders SET
                            customer_id        = @customerId,
                            table_number       = @tableNumber,
                            total_amount       = @totalAmount,
                            payment_status     = @paymentStatus,
                            payment_method     = @paymentMethod,
                            cash_received      = @cashReceived,
                            change_amount      = @changeAmount,
                            payment_remarks    = @paymentRemarks,
                            order_status       = @orderStatus,
                            cash_register_id   = @cashRegisterId,
                            ordered_by_user_id = @orderedByUserId,
                            order_type         = @orderType
                        WHERE id = @id;";

                    BindOrderParams(cmd, order);
                    cmd.Parameters.AddWithValue("@id", order.Id);
                    cmd.ExecuteNonQuery();
                }

                // Replace items
                using (var del = conn.CreateCommand())
                {
                    del.Transaction = tx;
                    del.CommandText = "DELETE FROM order_items WHERE order_id=@id;";
                    del.Parameters.AddWithValue("@id", order.Id);
                    del.ExecuteNonQuery();
                }

                if (order.Items != null)
                    foreach (var item in order.Items)
                        InsertOrderItem(conn, tx, order.Id, item);

                // Receipt sync
                bool wasPaid = prevPayment.Equals("Paid", StringComparison.OrdinalIgnoreCase);
                bool nowPaid = order.PaymentStatus == PaymentStatus.Paid;

                if (!wasPaid && nowPaid)
                {
                    // Payment and inventory must succeed or fail together.
                    new DeductionEngine().ApplyWithinTransaction(
                        conn, tx, order.Items ?? Enumerable.Empty<OrderItemModel>(), order.OrderType);
                    EnsureReceiptExists(conn, tx, order.Id, order);
                }

                if (!wasPaid && nowPaid)
                    RecordPayment(conn, tx, order.Id, order);
                if (!wasPaid && nowPaid && order.PaymentMethod == "Credit" && order.CustomerId.HasValue)
                {
                    var outstanding = Math.Max(0m, order.TotalAmount - order.CashReceived);
                    if (outstanding > 0m)
                        CustomerService.RecordCredit(conn, tx, order.CustomerId.Value, order.Id, outstanding, order.PaymentRemarks);
                }

                tx.Commit();
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        // ── DELETE ────────────────────────────────────────────────────────────

        public void DeleteOrder(int orderId)
        {
            using var conn = SqliteConnectionFactory.CreateOpenConnection();
            using var tx   = conn.BeginTransaction();
            try
            {
                // order_items and receipts cascade via FK ON DELETE CASCADE
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "DELETE FROM orders WHERE id=@id;";
                cmd.Parameters.AddWithValue("@id", orderId);
                cmd.ExecuteNonQuery();

                tx.Commit();
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        // ── MENU PRODUCTS (for POS dropdown) ─────────────────────────────────

        /// <summary>
        /// StoreMode  → reads from <c>inventory_items</c> (barcode + price included).
        /// Restaurant → reads from <c>menu</c>.
        /// </summary>
        public List<MenuModel> GetAllMenu()
        {
            var products = new List<MenuModel>();
            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                using var cmd  = conn.CreateCommand();

                bool isStoreMode = SettingsService.Instance.CurrentMode == SystemMode.StoreMode;

                if (isStoreMode)
                {
                    cmd.CommandText = @"
                        SELECT Id          AS id,
                               Barcode     AS barcode,
                               ProductName AS name,
                               CategoryName AS category,
                               Price       AS price,
                               ImagePath   AS image_url
                        FROM   inventory_items
                        ORDER  BY ProductName;";
                }
                else
                {
                    cmd.CommandText = @"
                        SELECT Id, NULL AS barcode, Name AS name,
                               Category AS category, Price AS price,
                               image_url
                        FROM   menu
                        ORDER  BY Name;";
                }

                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    products.Add(new MenuModel
                    {
                        Id       = reader.GetInt32(reader.GetOrdinal("id")),
                        Barcode  = reader.IsDBNull(reader.GetOrdinal("barcode"))   ? null : reader.GetString(reader.GetOrdinal("barcode")),
                        Name     = reader.IsDBNull(reader.GetOrdinal("name"))      ? string.Empty : reader.GetString(reader.GetOrdinal("name")),
                        Category = reader.IsDBNull(reader.GetOrdinal("category"))  ? string.Empty : reader.GetString(reader.GetOrdinal("category")),
                        Price    = reader.IsDBNull(reader.GetOrdinal("price"))     ? 0m : Convert.ToDecimal(reader.GetValue(reader.GetOrdinal("price"))),
                        ImageUrl = reader.IsDBNull(reader.GetOrdinal("image_url")) ? null : reader.GetString(reader.GetOrdinal("image_url")),
                    });
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[OrderService] GetAllMenu: {ex.Message}");
            }
            return products;
        }

        // ── Private helpers ───────────────────────────────────────────────────

        private static OrderModel MapOrder(SqliteDataReader r)
        {
            var payStr = r.IsDBNull(r.GetOrdinal("payment_status")) ? null : r.GetString(r.GetOrdinal("payment_status"));
            var ordStr = r.IsDBNull(r.GetOrdinal("order_status"))   ? null : r.GetString(r.GetOrdinal("order_status"));
            var createdRaw = r.IsDBNull(r.GetOrdinal("created_at"))
                ? DateTime.Now
                : DateTime.TryParse(r.GetString(r.GetOrdinal("created_at")), out var d) ? d : DateTime.Now;

            // BUG 10 FIX: read order_type back from DB
            OrderType orderType = OrderType.NotApplicable;
            int otOrd = r.GetOrdinal("order_type");
            if (!r.IsDBNull(otOrd))
                Enum.TryParse(r.GetString(otOrd), true, out orderType);

            return new OrderModel
            {
                Id              = r.GetInt32(r.GetOrdinal("id")),
                CustomerId      = r.IsDBNull(r.GetOrdinal("customer_id"))         ? null : r.GetInt32(r.GetOrdinal("customer_id")),
                TableNumber     = r.IsDBNull(r.GetOrdinal("table_number"))        ? null : r.GetString(r.GetOrdinal("table_number")),
                TotalAmount     = r.IsDBNull(r.GetOrdinal("total_amount"))        ? 0m   : Convert.ToDecimal(r.GetValue(r.GetOrdinal("total_amount"))),
                PaymentStatus   = Enum.TryParse(payStr ?? "", true, out PaymentStatus ps) ? ps : PaymentStatus.Unpaid,
                PaymentMethod   = r.IsDBNull(r.GetOrdinal("payment_method")) ? "Cash" : r.GetString(r.GetOrdinal("payment_method")),
                CashReceived    = r.IsDBNull(r.GetOrdinal("cash_received")) ? 0m : Convert.ToDecimal(r.GetValue(r.GetOrdinal("cash_received"))),
                ChangeAmount    = r.IsDBNull(r.GetOrdinal("change_amount")) ? 0m : Convert.ToDecimal(r.GetValue(r.GetOrdinal("change_amount"))),
                PaymentRemarks  = r.IsDBNull(r.GetOrdinal("payment_remarks")) ? string.Empty : r.GetString(r.GetOrdinal("payment_remarks")),
                OrderStatus     = Enum.TryParse(ordStr ?? "", true, out OrderStatus os)   ? os : OrderStatus.Pending,
                CashRegisterId  = r.IsDBNull(r.GetOrdinal("cash_register_id"))    ? null : r.GetInt32(r.GetOrdinal("cash_register_id")),
                OrderedByUserId = r.IsDBNull(r.GetOrdinal("ordered_by_user_id")) ? null : r.GetInt32(r.GetOrdinal("ordered_by_user_id")),
                CreatedAt       = createdRaw,
                OrderType       = orderType,
                Items           = new List<OrderItemModel>(),
            };
        }

        private static OrderItemModel MapOrderItem(SqliteDataReader r) => new OrderItemModel
        {
            Id          = r.GetInt32(r.GetOrdinal("id")),
            OrderId     = r.GetInt32(r.GetOrdinal("order_id")),
            ProductId   = r.GetInt32(r.GetOrdinal("product_id")),
            Quantity    = r.GetInt32(r.GetOrdinal("quantity")),
            UnitPrice   = r.IsDBNull(r.GetOrdinal("unit_price"))    ? 0m  : Convert.ToDecimal(r.GetValue(r.GetOrdinal("unit_price"))),
            ProductName = r.IsDBNull(r.GetOrdinal("product_name"))  ? null : r.GetString(r.GetOrdinal("product_name")),
            Category    = r.IsDBNull(r.GetOrdinal("category"))      ? null : r.GetString(r.GetOrdinal("category")),
        };

        private static void BindOrderParams(SqliteCommand cmd, OrderModel order)
        {
            cmd.Parameters.AddWithValue("@customerId",       (object?)order.CustomerId      ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@tableNumber",      (object?)order.TableNumber     ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@totalAmount",      order.TotalAmount);
            cmd.Parameters.AddWithValue("@paymentStatus",    order.PaymentStatus.ToString());
            cmd.Parameters.AddWithValue("@paymentMethod",    order.PaymentMethod ?? "Cash");
            cmd.Parameters.AddWithValue("@cashReceived",     (double)order.CashReceived);
            cmd.Parameters.AddWithValue("@changeAmount",     (double)order.ChangeAmount);
            cmd.Parameters.AddWithValue("@paymentRemarks",   order.PaymentRemarks ?? string.Empty);
            cmd.Parameters.AddWithValue("@orderStatus",      order.OrderStatus.ToString());
            cmd.Parameters.AddWithValue("@cashRegisterId",   (object?)order.CashRegisterId  ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@orderedByUserId",  (object?)order.OrderedByUserId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@createdAt",        order.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss"));
            // BUG 10 FIX: include order_type so it is actually persisted.
            cmd.Parameters.AddWithValue("@orderType",        order.OrderType.ToString());
        }

        private static void InsertOrderItem(SqliteConnection conn, SqliteTransaction tx, int orderId, OrderItemModel item)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = @"
                INSERT INTO order_items (order_id, product_id, quantity, unit_price)
                VALUES (@orderId, @productId, @quantity, @unitPrice);";
            cmd.Parameters.AddWithValue("@orderId",   orderId);
            cmd.Parameters.AddWithValue("@productId", item.ProductId);
            cmd.Parameters.AddWithValue("@quantity",  item.Quantity);
            cmd.Parameters.AddWithValue("@unitPrice", item.UnitPrice);
            cmd.ExecuteNonQuery();
        }

        private void EnsureTableAvailable(SqliteConnection conn, SqliteTransaction tx, string? tableNumber, int? ignoreOrderId)
        {
            if (string.IsNullOrWhiteSpace(tableNumber)) return;
            if (IsTableOccupied(conn, tx, tableNumber!, ignoreOrderId))
                throw new InvalidOperationException($"Table {tableNumber} is currently occupied.");
        }

        private bool IsTableOccupied(SqliteConnection conn, SqliteTransaction tx, string tableNumber, int? ignoreOrderId)
        {
            var inList = string.Join("','", _openStatuses);
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = $@"
                SELECT COUNT(*) FROM orders o
                WHERE  o.table_number  = @tn
                  AND  o.payment_status = 'Unpaid'
                  AND  o.order_status  IN ('{inList}')
                  AND  (@ignoreId IS NULL OR o.id != @ignoreId);";
            cmd.Parameters.AddWithValue("@tn",       tableNumber);
            cmd.Parameters.AddWithValue("@ignoreId", ignoreOrderId.HasValue ? (object)ignoreOrderId.Value : DBNull.Value);
            return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
        }

        private static void EnsureReceiptExists(SqliteConnection conn, SqliteTransaction tx, int orderId, OrderModel order)
        {
            using var check = conn.CreateCommand();
            check.Transaction = tx;
            check.CommandText = "SELECT id FROM receipts WHERE order_id=@oid LIMIT 1;";
            check.Parameters.AddWithValue("@oid", orderId);
            if (check.ExecuteScalar() != null) return;

            using var ins = conn.CreateCommand();
            ins.Transaction = tx;
            ins.CommandText = @"
                INSERT INTO receipts (order_id, amount_paid, payment_method, cash_received, change_amount, issued_at)
                VALUES (@oid, @amt, @method, @cash, @change, datetime('now'));";
            ins.Parameters.AddWithValue("@oid", orderId);
            ins.Parameters.AddWithValue("@amt", (double)(order.PaymentMethod == "Credit" ? order.CashReceived : order.TotalAmount));
            ins.Parameters.AddWithValue("@method", order.PaymentMethod ?? "Cash");
            ins.Parameters.AddWithValue("@cash", (double)order.CashReceived);
            ins.Parameters.AddWithValue("@change", (double)order.ChangeAmount);
            ins.ExecuteNonQuery();
        }

        private static void RecordPayment(SqliteConnection conn, SqliteTransaction tx, int orderId, OrderModel order)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = @"
                INSERT INTO cash_reconciliation
                    (order_id, payment_method, sale_amount, cash_received, change_amount, remarks)
                VALUES (@orderId, @method, @saleAmount, @cashReceived, @changeAmount, @remarks);";
            cmd.Parameters.AddWithValue("@orderId", orderId);
            cmd.Parameters.AddWithValue("@method", order.PaymentMethod ?? "Cash");
            cmd.Parameters.AddWithValue("@saleAmount", (double)order.TotalAmount);
            cmd.Parameters.AddWithValue("@cashReceived", (double)order.CashReceived);
            cmd.Parameters.AddWithValue("@changeAmount", (double)order.ChangeAmount);
            cmd.Parameters.AddWithValue("@remarks", order.PaymentRemarks ?? string.Empty);
            cmd.ExecuteNonQuery();
        }
    }
}
