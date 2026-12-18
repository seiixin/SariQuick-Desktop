#nullable enable
using Microsoft.Data.Sqlite;
using System;
using System.Diagnostics;

namespace SihyuPOSPayroll.Data
{
    /// <summary>
    /// Creates the complete SQLite schema for all migrated modules and seeds
    /// default data on first run. Call <see cref="EnsureSchemaAtStartup"/> once
    /// from <c>App.xaml.cs</c> before any view is constructed.
    ///
    /// Modules covered:
    ///   Auth      — roles, users, login_sessions
    ///   Employees — employees, work_schedule, position_salary
    ///   Inventory — inventory_items, inventory_categories
    ///   Menu      — menu
    ///   POS       — cafe_tables, orders, order_items, receipts
    ///
    /// SQLite type mapping (MySQL → SQLite):
    ///   AUTO_INCREMENT / BIGINT UNSIGNED  → INTEGER PRIMARY KEY AUTOINCREMENT
    ///   TINYINT(1)                        → INTEGER  (0 = false, 1 = true)
    ///   DATETIME / TIMESTAMP              → TEXT     (ISO-8601: "YYYY-MM-DD HH:MM:SS")
    ///   DATE                              → TEXT     ("YYYY-MM-DD")
    ///   TIME                              → TEXT     ("HH:MM:SS")
    ///   DECIMAL(p,s)                      → REAL
    ///   VARCHAR(n) / TEXT                 → TEXT
    /// </summary>
    public static class AuthSchemaInitializer
    {
        private static bool _initialized = false;

        /// <summary>Idempotent — safe to call more than once.</summary>
        public static void EnsureSchemaAtStartup()
        {
            if (_initialized) return;

            try
            {
                using var conn = SqliteConnectionFactory.CreateOpenConnection();
                CreateTables(conn);
                MigrateDefaultBrandingAndAdminEmail(conn);
                SeedRoles(conn);
                SeedDefaultAdmin(conn);
                SeedDefaultTestUsers(conn);
                SeedSettings(conn);
                _initialized = true;
                Debug.WriteLine("[Schema] All tables ensured.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Schema] Initialization error: {ex.Message}");
                throw;
            }
        }

        // ── DDL ───────────────────────────────────────────────────────────────

        private static void CreateTables(SqliteConnection conn)
        {
            // Execute each group separately so a failure in one block is easy to trace.
            ExecuteSql(conn, AuthTables,      "Auth");
            ExecuteSql(conn, EmployeeTables,  "Employees");
            ExecuteSql(conn, InventoryTables, "Inventory");
            ExecuteSql(conn, MenuTables,      "Menu");
            ExecuteSql(conn, POSTables,       "POS");
            ExecuteSql(conn, SettingsTables,  "Settings");
            ExecuteSql(conn, HRTables,        "HR");
            MigrateInventoryCostColumn(conn);
            MigrateOrderTypeColumn(conn);
            MigrateRolePermissionsTable(conn);
            MigrateAttendanceDropUnique(conn);
            MigratePaymentAndReconciliationSchema(conn);
            MigrateReceiptVoidSchema(conn);
            MigrateInventoryReceivingAndAuditSchema(conn);
            ExecuteSql(conn, @"
                CREATE TABLE IF NOT EXISTS inventory_movements (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    InventoryItemId INTEGER NOT NULL,
                    QuantityDelta INTEGER NOT NULL,
                    QuantityAfter INTEGER NOT NULL,
                    UnitCost REAL NOT NULL DEFAULT 0,
                    TotalCost REAL NOT NULL DEFAULT 0,
                    MovementType TEXT NOT NULL DEFAULT 'Adjustment',
                    Supplier TEXT NOT NULL DEFAULT '',
                    Remarks TEXT NOT NULL DEFAULT '',
                    RecordedAt TEXT NOT NULL DEFAULT (datetime('now')),
                    FOREIGN KEY (InventoryItemId) REFERENCES inventory_items(Id) ON DELETE CASCADE
                );
                CREATE INDEX IF NOT EXISTS idx_inv_mov_item ON inventory_movements(InventoryItemId);
                CREATE INDEX IF NOT EXISTS idx_inv_mov_date ON inventory_movements(RecordedAt);
                CREATE INDEX IF NOT EXISTS idx_inv_mov_type ON inventory_movements(MovementType);
            ", "Inventory movements");
            ExecuteSql(conn, @"
                CREATE TABLE IF NOT EXISTS customers (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Name TEXT NOT NULL,
                    Phone TEXT NOT NULL DEFAULT '',
                    CreditLimit REAL NOT NULL DEFAULT 0,
                    CreatedAt TEXT NOT NULL DEFAULT (datetime('now'))
                );
                CREATE TABLE IF NOT EXISTS customer_ledger (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    CustomerId INTEGER NOT NULL,
                    OrderId INTEGER,
                    EntryType TEXT NOT NULL,
                    Amount REAL NOT NULL,
                    Remarks TEXT NOT NULL DEFAULT '',
                    RecordedAt TEXT NOT NULL DEFAULT (datetime('now')),
                    FOREIGN KEY (CustomerId) REFERENCES customers(Id) ON DELETE CASCADE,
                    FOREIGN KEY (OrderId) REFERENCES orders(Id) ON DELETE SET NULL
                );
                CREATE INDEX IF NOT EXISTS idx_customer_ledger_customer ON customer_ledger(CustomerId);
                CREATE TABLE IF NOT EXISTS cash_sessions (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    OpenedAt TEXT NOT NULL DEFAULT (datetime('now')),
                    OpeningCash REAL NOT NULL,
                    ExpectedCash REAL,
                    CountedCash REAL,
                    ClosedAt TEXT,
                    Remarks TEXT NOT NULL DEFAULT ''
                );
                CREATE UNIQUE INDEX IF NOT EXISTS idx_one_open_cash_session
                    ON cash_sessions(ClosedAt) WHERE ClosedAt IS NULL;
            ", "Customers and cash sessions");
        }

        /// <summary>
        /// Updates only the application's original defaults. User-customized store
        /// names and existing accounts with the new email are left untouched.
        /// </summary>
        private static void MigrateDefaultBrandingAndAdminEmail(SqliteConnection conn)
        {
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    UPDATE users
                    SET email = 'admin@sariquick.com'
                    WHERE email = 'admin@sihyupos.com'
                      AND NOT EXISTS (
                          SELECT 1 FROM users WHERE email = 'admin@sariquick.com'
                      );

                    UPDATE SystemSettings
                    SET SettingValue = 'SariQuick'
                    WHERE SettingKey = 'StoreName'
                      AND SettingValue = 'SihyuPOS';";
                cmd.ExecuteNonQuery();
            }
        }

        private static void MigratePaymentAndReconciliationSchema(SqliteConnection conn)
        {
            AddColumnIfMissing(conn, "orders", "payment_method", "TEXT NOT NULL DEFAULT 'Cash'");
            AddColumnIfMissing(conn, "orders", "cash_received", "REAL NOT NULL DEFAULT 0");
            AddColumnIfMissing(conn, "orders", "change_amount", "REAL NOT NULL DEFAULT 0");
            AddColumnIfMissing(conn, "orders", "payment_remarks", "TEXT NOT NULL DEFAULT ''");
            AddColumnIfMissing(conn, "receipts", "payment_method", "TEXT NOT NULL DEFAULT 'Cash'");
            AddColumnIfMissing(conn, "receipts", "cash_received", "REAL NOT NULL DEFAULT 0");
            AddColumnIfMissing(conn, "receipts", "change_amount", "REAL NOT NULL DEFAULT 0");

            ExecuteSql(conn, @"
                CREATE TABLE IF NOT EXISTS cash_reconciliation (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    order_id INTEGER NOT NULL,
                    payment_method TEXT NOT NULL,
                    sale_amount REAL NOT NULL,
                    cash_received REAL NOT NULL DEFAULT 0,
                    change_amount REAL NOT NULL DEFAULT 0,
                    recorded_at TEXT NOT NULL DEFAULT (datetime('now')),
                    remarks TEXT NOT NULL DEFAULT '',
                    FOREIGN KEY (order_id) REFERENCES orders(id) ON DELETE CASCADE
                );
                CREATE INDEX IF NOT EXISTS idx_cash_recon_recorded ON cash_reconciliation(recorded_at);
                CREATE INDEX IF NOT EXISTS idx_cash_recon_method ON cash_reconciliation(payment_method);
            ", "Payment reconciliation");
        }

        private static void MigrateReceiptVoidSchema(SqliteConnection conn)
        {
            AddColumnIfMissing(conn, "receipts", "status", "TEXT NOT NULL DEFAULT 'Active'");
            AddColumnIfMissing(conn, "receipts", "void_reason", "TEXT NOT NULL DEFAULT ''");
            AddColumnIfMissing(conn, "receipts", "voided_by_user_id", "INTEGER");
            AddColumnIfMissing(conn, "receipts", "voided_at", "TEXT");
            AddColumnIfMissing(conn, "receipts", "refund_amount", "REAL NOT NULL DEFAULT 0");

            ExecuteSql(conn, @"
                CREATE INDEX IF NOT EXISTS idx_rec_status ON receipts(status);
                CREATE TABLE IF NOT EXISTS audit_logs (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    user_id INTEGER,
                    action_type TEXT NOT NULL,
                    entity_type TEXT NOT NULL,
                    entity_id INTEGER,
                    old_value TEXT NOT NULL DEFAULT '',
                    new_value TEXT NOT NULL DEFAULT '',
                    description TEXT NOT NULL DEFAULT '',
                    created_at TEXT NOT NULL DEFAULT (datetime('now'))
                );
                CREATE INDEX IF NOT EXISTS idx_audit_entity ON audit_logs(entity_type, entity_id);
                CREATE INDEX IF NOT EXISTS idx_audit_created ON audit_logs(created_at);
            ", "Receipt void/refund and audit schema");
        }

        private static void MigrateInventoryReceivingAndAuditSchema(SqliteConnection conn)
        {
            AddColumnIfMissing(conn, "inventory_items", "store_id", "INTEGER NOT NULL DEFAULT 1");
            AddColumnIfMissing(conn, "inventory_items", "Unit", "TEXT NOT NULL DEFAULT 'pcs'");

            ExecuteSql(conn, @"
                CREATE INDEX IF NOT EXISTS idx_inv_store ON inventory_items(store_id);
                CREATE TABLE IF NOT EXISTS ai_assistant_audit (
                    id                INTEGER PRIMARY KEY AUTOINCREMENT,
                    store_id          INTEGER NOT NULL DEFAULT 1,
                    user_id           INTEGER,
                    idempotency_key   TEXT    NOT NULL UNIQUE,
                    draft_id          TEXT    NOT NULL,
                    receipt_reference TEXT    NOT NULL DEFAULT '',
                    receipt_hash      TEXT    NOT NULL DEFAULT '',
                    supplier          TEXT    NOT NULL DEFAULT '',
                    receipt_date      TEXT    NOT NULL DEFAULT '',
                    receipt_total     REAL    NOT NULL DEFAULT 0,
                    created_item_ids  TEXT    NOT NULL DEFAULT '[]',
                    updated_item_ids  TEXT    NOT NULL DEFAULT '[]',
                    quantity_changes  TEXT    NOT NULL DEFAULT '[]',
                    status            TEXT    NOT NULL DEFAULT 'Posted',
                    summary           TEXT    NOT NULL DEFAULT '',
                    created_at        TEXT    NOT NULL DEFAULT (datetime('now'))
                );
                CREATE INDEX IF NOT EXISTS idx_ai_audit_store ON ai_assistant_audit(store_id, created_at);
                CREATE INDEX IF NOT EXISTS idx_ai_audit_draft ON ai_assistant_audit(draft_id);
                CREATE INDEX IF NOT EXISTS idx_ai_audit_hash  ON ai_assistant_audit(store_id, receipt_hash);
            ", "AI receiving audit and inventory store columns");
        }

        private static void AddColumnIfMissing(SqliteConnection conn, string table, string column, string definition)
        {
            using var check = conn.CreateCommand();
            check.CommandText = $"PRAGMA table_info({table});";
            using var reader = check.ExecuteReader();
            while (reader.Read())
                if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                    return;

            using var alter = conn.CreateCommand();
            alter.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {definition};";
            alter.ExecuteNonQuery();
        }

        private static void ExecuteSql(SqliteConnection conn, string sql, string label)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
            Debug.WriteLine($"[Schema] {label} tables ensured.");
        }

        private static void MigrateInventoryCostColumn(SqliteConnection conn)
        {
            bool hasCost = false;
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "PRAGMA table_info(inventory_items);";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    if (string.Equals(reader.GetString(1), "Cost", StringComparison.OrdinalIgnoreCase))
                    {
                        hasCost = true;
                        break;
                    }
                }
            }

            if (hasCost) return;

            using var alter = conn.CreateCommand();
            alter.CommandText = "ALTER TABLE inventory_items ADD COLUMN Cost REAL NOT NULL DEFAULT 0;";
            alter.ExecuteNonQuery();
            Debug.WriteLine("[Schema] Added inventory_items.Cost column.");
        }

        // ── Auth ──────────────────────────────────────────────────────────────

        private const string AuthTables = @"
            -- ── roles ────────────────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS roles (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                name        TEXT    NOT NULL UNIQUE,
                description TEXT    NOT NULL DEFAULT ''
            );

            -- ── employees (full schema — also satisfies AuthService LEFT JOIN) ──
            CREATE TABLE IF NOT EXISTS employees (
                id                  INTEGER PRIMARY KEY AUTOINCREMENT,
                full_name           TEXT    NOT NULL,
                age                 INTEGER,
                sex                 TEXT,
                address             TEXT,
                birthday            TEXT,                -- DATE as TEXT 'YYYY-MM-DD'
                contact_number      TEXT,
                position            TEXT,
                salary_per_day      REAL,
                work_schedule_id    INTEGER,
                shift               TEXT,
                sss_number          TEXT,
                philhealth_number   TEXT,
                pagibig_number      TEXT,
                image_url           TEXT,
                emergency_contact   TEXT,
                date_hired          TEXT,                -- DATE as TEXT 'YYYY-MM-DD'
                is_active           INTEGER NOT NULL DEFAULT 1,
                created_at          TEXT    NOT NULL DEFAULT (datetime('now'))
            );

            CREATE INDEX IF NOT EXISTS idx_employees_position ON employees(position);
            CREATE INDEX IF NOT EXISTS idx_employees_schedule ON employees(work_schedule_id);

            -- ── users ──────────────────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS users (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                email       TEXT    NOT NULL UNIQUE COLLATE NOCASE,
                password    TEXT    NOT NULL,
                role        TEXT    NOT NULL DEFAULT 'Employee',
                employee_id INTEGER,
                is_active   INTEGER NOT NULL DEFAULT 1,
                created_at  TEXT    NOT NULL DEFAULT (datetime('now')),
                FOREIGN KEY (employee_id) REFERENCES employees(id) ON DELETE SET NULL
            );

            CREATE INDEX IF NOT EXISTS idx_users_email     ON users(email);
            CREATE INDEX IF NOT EXISTS idx_users_role      ON users(role);
            CREATE INDEX IF NOT EXISTS idx_users_is_active ON users(is_active);

            -- ── login_sessions ─────────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS login_sessions (
                id            INTEGER PRIMARY KEY AUTOINCREMENT,
                user_id       INTEGER NOT NULL,
                token         TEXT    NOT NULL UNIQUE,
                logged_in_at  TEXT    NOT NULL DEFAULT (datetime('now')),
                logged_out_at TEXT,
                FOREIGN KEY (user_id) REFERENCES users(id) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS idx_sessions_user_id ON login_sessions(user_id);
            CREATE INDEX IF NOT EXISTS idx_sessions_token   ON login_sessions(token);
        ";

        // ── Employees ─────────────────────────────────────────────────────────

        private const string EmployeeTables = @"
            -- ── work_schedule ─────────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS work_schedule (
                id         INTEGER PRIMARY KEY AUTOINCREMENT,
                label      TEXT    NOT NULL UNIQUE,
                days_mask  INTEGER NOT NULL DEFAULT 0,   -- bitmask: Sun=1,Mon=2,Tue=4,...
                is_active  INTEGER NOT NULL DEFAULT 1,
                updated_at TEXT    NOT NULL DEFAULT (datetime('now'))
            );

            CREATE INDEX IF NOT EXISTS idx_ws_label  ON work_schedule(label);
            CREATE INDEX IF NOT EXISTS idx_ws_active ON work_schedule(is_active);

            -- ── position_salary ────────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS position_salary (
                id         INTEGER PRIMARY KEY AUTOINCREMENT,
                position   TEXT NOT NULL UNIQUE,
                daily_rate REAL NOT NULL DEFAULT 0,
                is_active  INTEGER NOT NULL DEFAULT 1,
                updated_at TEXT    NOT NULL DEFAULT (datetime('now'))
            );

            CREATE INDEX IF NOT EXISTS idx_ps_position ON position_salary(position);
            CREATE INDEX IF NOT EXISTS idx_ps_active   ON position_salary(is_active);
        ";

        // ── Inventory ─────────────────────────────────────────────────────────

        private const string InventoryTables = @"
            -- ── inventory_categories ──────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS inventory_categories (
                Id   INTEGER PRIMARY KEY AUTOINCREMENT,
                Name TEXT    NOT NULL UNIQUE
            );

            -- ── inventory_items ────────────────────────────────────────────────
            -- Column names are PascalCase to match the existing InventoryService queries.
            CREATE TABLE IF NOT EXISTS inventory_items (
                Id           INTEGER PRIMARY KEY AUTOINCREMENT,
                store_id     INTEGER NOT NULL DEFAULT 1,
                Barcode      TEXT,
                ProductName  TEXT    NOT NULL,
                CategoryName TEXT,
                Unit         TEXT    NOT NULL DEFAULT 'pcs',
                Quantity     INTEGER NOT NULL DEFAULT 0,
                Cost         REAL    NOT NULL DEFAULT 0,
                Price        REAL    NOT NULL DEFAULT 0,
                ExpiryDate   TEXT,                       -- DATE as TEXT 'YYYY-MM-DD'
                ImagePath    TEXT,
                CreatedAt    TEXT    NOT NULL DEFAULT (datetime('now')),
                UpdatedAt    TEXT    NOT NULL DEFAULT (datetime('now'))
            );

            CREATE INDEX IF NOT EXISTS idx_inv_barcode  ON inventory_items(Barcode);
            CREATE INDEX IF NOT EXISTS idx_inv_product  ON inventory_items(ProductName);
            CREATE INDEX IF NOT EXISTS idx_inv_category ON inventory_items(CategoryName);
            CREATE INDEX IF NOT EXISTS idx_inv_expiry   ON inventory_items(ExpiryDate);
        ";

        // ── Menu ──────────────────────────────────────────────────────────────

        private const string MenuTables = @"
            -- ── menu ──────────────────────────────────────────────────────────
            -- Column names match the existing MenuService queries exactly.
            CREATE TABLE IF NOT EXISTS menu (
                Id          INTEGER PRIMARY KEY AUTOINCREMENT,
                Name        TEXT    NOT NULL,
                Category    TEXT,
                Price       REAL,
                image_url   TEXT,
                Description TEXT,
                Created_At  TEXT    NOT NULL DEFAULT (datetime('now'))
            );

            CREATE INDEX IF NOT EXISTS idx_menu_name     ON menu(Name);
            CREATE INDEX IF NOT EXISTS idx_menu_category ON menu(Category);
        ";

        // ── Settings ─────────────────────────────────────────────────────────

        private const string SettingsTables = @"
            -- ── SystemSettings ────────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS SystemSettings (
                SettingKey   TEXT NOT NULL PRIMARY KEY,
                SettingValue TEXT NOT NULL
            );

            -- ── ModuleVisibility ───────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS ModuleVisibility (
                ModuleName TEXT    NOT NULL PRIMARY KEY,
                IsEnabled  INTEGER NOT NULL DEFAULT 1   -- 1 = visible, 0 = hidden
            );

            -- ── IngredientRecipes ──────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS IngredientRecipes (
                Id                 INTEGER PRIMARY KEY AUTOINCREMENT,
                MenuItemId         INTEGER NOT NULL,
                IngredientId       INTEGER NOT NULL,
                QuantityPerServing REAL    NOT NULL,
                UNIQUE (MenuItemId, IngredientId),
                FOREIGN KEY (MenuItemId)   REFERENCES menu(Id)             ON DELETE CASCADE,
                FOREIGN KEY (IngredientId) REFERENCES inventory_items(Id)  ON DELETE CASCADE
            );

            -- ── IngredientBatches ──────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS IngredientBatches (
                Id            INTEGER PRIMARY KEY AUTOINCREMENT,
                IngredientId  INTEGER NOT NULL,
                BatchQuantity REAL    NOT NULL,
                YieldPerBatch REAL    NOT NULL,
                CreatedAt     TEXT    NOT NULL DEFAULT (datetime('now')),
                FOREIGN KEY (IngredientId) REFERENCES inventory_items(Id) ON DELETE CASCADE
            );

            -- ── PackagingMaterials ─────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS PackagingMaterials (
                PackagingMaterialId INTEGER PRIMARY KEY AUTOINCREMENT,
                MenuItemId          INTEGER NOT NULL,
                InventoryItemId     INTEGER NOT NULL,
                QuantityPerOrder    INTEGER NOT NULL DEFAULT 1,
                FOREIGN KEY (MenuItemId)      REFERENCES menu(Id)             ON DELETE CASCADE,
                FOREIGN KEY (InventoryItemId) REFERENCES inventory_items(Id)  ON DELETE RESTRICT
            );

            -- ── app_settings ───────────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS app_settings (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                user        TEXT    NOT NULL DEFAULT 'global',
                page        TEXT    NOT NULL,
                column_name TEXT    NOT NULL,
                is_show     INTEGER NOT NULL DEFAULT 1,
                UNIQUE (user, page, column_name)
            );
        ";

        // ── POS ───────────────────────────────────────────────────────────────

        private const string POSTables = @"
            -- ── cafe_tables ───────────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS cafe_tables (
                id             INTEGER PRIMARY KEY AUTOINCREMENT,
                table_number   TEXT    NOT NULL UNIQUE,
                is_available   INTEGER NOT NULL DEFAULT 1
            );

            CREATE INDEX IF NOT EXISTS idx_ct_number    ON cafe_tables(table_number);
            CREATE INDEX IF NOT EXISTS idx_ct_available ON cafe_tables(is_available);

            -- ── orders ────────────────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS orders (
                id                  INTEGER PRIMARY KEY AUTOINCREMENT,
                customer_id         INTEGER,
                table_number        TEXT,
                total_amount        REAL    NOT NULL DEFAULT 0,
                payment_status      TEXT    NOT NULL DEFAULT 'Unpaid',
                order_status        TEXT    NOT NULL DEFAULT 'Pending',
                cash_register_id    INTEGER,
                ordered_by_user_id  INTEGER,
                created_at          TEXT    NOT NULL DEFAULT (datetime('now'))
            );

            CREATE INDEX IF NOT EXISTS idx_ord_table    ON orders(table_number);
            CREATE INDEX IF NOT EXISTS idx_ord_payment  ON orders(payment_status);
            CREATE INDEX IF NOT EXISTS idx_ord_status   ON orders(order_status);
            CREATE INDEX IF NOT EXISTS idx_ord_created  ON orders(created_at);

            -- ── order_items ────────────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS order_items (
                id         INTEGER PRIMARY KEY AUTOINCREMENT,
                order_id   INTEGER NOT NULL,
                product_id INTEGER NOT NULL,
                quantity   INTEGER NOT NULL DEFAULT 1,
                unit_price REAL    NOT NULL,
                FOREIGN KEY (order_id) REFERENCES orders(id) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS idx_oi_order   ON order_items(order_id);
            CREATE INDEX IF NOT EXISTS idx_oi_product ON order_items(product_id);

            -- ── receipts ──────────────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS receipts (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                order_id    INTEGER NOT NULL,
                amount_paid REAL    NOT NULL,
                issued_at   TEXT    NOT NULL DEFAULT (datetime('now')),
                status      TEXT    NOT NULL DEFAULT 'Active',
                void_reason TEXT    NOT NULL DEFAULT '',
                voided_by_user_id INTEGER,
                voided_at   TEXT,
                refund_amount REAL NOT NULL DEFAULT 0,
                FOREIGN KEY (order_id) REFERENCES orders(id) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS idx_rec_order   ON receipts(order_id);
            CREATE INDEX IF NOT EXISTS idx_rec_issued  ON receipts(issued_at);
        ";

        // ── HR (Attendance, Payroll, Leave) ───────────────────────────────────

        private const string HRTables = @"
            -- ── attendance ────────────────────────────────────────────────────
            -- Multiple entries per day are allowed so employees can clock in/out
            -- multiple times (e.g. break periods). No UNIQUE constraint on (employee_id, date).
            CREATE TABLE IF NOT EXISTS attendance (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                employee_id INTEGER NOT NULL,
                date        TEXT    NOT NULL,              -- 'YYYY-MM-DD'
                time_in     TEXT,                          -- 'HH:MM:SS' or null
                time_out    TEXT,                          -- 'HH:MM:SS' or null
                status      TEXT,                          -- 'Clocked In' | 'Present' | etc.
                created_at  TEXT    NOT NULL DEFAULT (datetime('now')),
                FOREIGN KEY (employee_id) REFERENCES employees(id) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS idx_att_employee ON attendance(employee_id);
            CREATE INDEX IF NOT EXISTS idx_att_date     ON attendance(date);

            -- ── payroll ────────────────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS payroll (
                id                   INTEGER PRIMARY KEY AUTOINCREMENT,
                employee_id          INTEGER NOT NULL,
                start_date           TEXT    NOT NULL,
                end_date             TEXT    NOT NULL,
                total_days_worked    INTEGER NOT NULL DEFAULT 0,
                gross_salary         REAL    NOT NULL DEFAULT 0,
                sss_deduction        REAL    NOT NULL DEFAULT 0,
                philhealth_deduction REAL    NOT NULL DEFAULT 0,
                pagibig_deduction    REAL    NOT NULL DEFAULT 0,
                other_deductions     REAL    NOT NULL DEFAULT 0,
                bonus                REAL    NOT NULL DEFAULT 0,
                net_salary           REAL    NOT NULL DEFAULT 0,
                branch_name          TEXT,
                shift_type           TEXT,
                created_at           TEXT    NOT NULL DEFAULT (datetime('now')),
                FOREIGN KEY (employee_id) REFERENCES employees(id) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS idx_pay_employee ON payroll(employee_id);
            CREATE INDEX IF NOT EXISTS idx_pay_period   ON payroll(start_date, end_date);

            -- ── leave_requests ─────────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS leave_requests (
                id           INTEGER PRIMARY KEY AUTOINCREMENT,
                employee_id  INTEGER NOT NULL,
                leave_type   TEXT    NOT NULL,
                reason       TEXT,
                date_from    TEXT    NOT NULL,              -- 'YYYY-MM-DD'
                date_to      TEXT    NOT NULL,              -- 'YYYY-MM-DD'
                half_day     INTEGER NOT NULL DEFAULT 0,    -- 0 = false, 1 = true
                status       TEXT    NOT NULL DEFAULT 'Pending',
                approver_id  INTEGER,
                approved_at  TEXT,
                created_at   TEXT    NOT NULL DEFAULT (datetime('now')),
                updated_at   TEXT,
                FOREIGN KEY (employee_id) REFERENCES employees(id) ON DELETE CASCADE,
                FOREIGN KEY (approver_id) REFERENCES users(id)     ON DELETE SET NULL
            );

            CREATE INDEX IF NOT EXISTS idx_lr_employee ON leave_requests(employee_id);
            CREATE INDEX IF NOT EXISTS idx_lr_status   ON leave_requests(status);
            CREATE INDEX IF NOT EXISTS idx_lr_dates    ON leave_requests(date_from, date_to);

            -- ── PayslipRequests ────────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS PayslipRequests (
                Id          INTEGER PRIMARY KEY AUTOINCREMENT,
                EmployeeId  INTEGER NOT NULL,
                PayrollId   INTEGER,
                FullName    TEXT    NOT NULL DEFAULT '',
                RequestDate TEXT    NOT NULL DEFAULT (datetime('now')),
                Status      TEXT    NOT NULL DEFAULT 'Pending',
                Reason      TEXT,
                UpdatedDate TEXT,
                FOREIGN KEY (EmployeeId) REFERENCES employees(id) ON DELETE CASCADE,
                FOREIGN KEY (PayrollId)  REFERENCES payroll(id)   ON DELETE SET NULL
            );

            CREATE INDEX IF NOT EXISTS idx_pr_employee ON PayslipRequests(EmployeeId);
            CREATE INDEX IF NOT EXISTS idx_pr_status   ON PayslipRequests(Status);

            -- ── Payslips ───────────────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS Payslips (
                PayslipId   INTEGER PRIMARY KEY AUTOINCREMENT,
                EmployeeId  INTEGER NOT NULL,
                PayDate     TEXT    NOT NULL,
                HoursWorked REAL    NOT NULL DEFAULT 0,
                RatePerHour REAL    NOT NULL DEFAULT 0,
                Deductions  REAL    NOT NULL DEFAULT 0,
                NetSalary   REAL    NOT NULL DEFAULT 0,
                UpdatedDate TEXT,
                UNIQUE (EmployeeId, PayDate),
                FOREIGN KEY (EmployeeId) REFERENCES employees(id) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS idx_ps_employee ON Payslips(EmployeeId);
            CREATE INDEX IF NOT EXISTS idx_ps_paydate  ON Payslips(PayDate);
        ";

        /// <summary>
        /// Adds the order_type column to orders if it doesn't exist yet.
        /// SQLite has no ALTER TABLE ... ADD COLUMN IF NOT EXISTS, so we attempt
        /// the ALTER and swallow the "duplicate column" error silently.
        /// </summary>
        private static void MigrateOrderTypeColumn(SqliteConnection conn)
        {
            try
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "ALTER TABLE orders ADD COLUMN order_type TEXT NOT NULL DEFAULT 'NotApplicable';";
                cmd.ExecuteNonQuery();
                Debug.WriteLine("[Schema] orders.order_type column added.");
            }
            catch
            {
                // Column already exists — safe to ignore.
            }
        }

        // ── Migrations ────────────────────────────────────────────────────────

        /// <summary>
        /// Removes the UNIQUE(employee_id, date) constraint from the attendance table
        /// so multiple clock-in/out entries per day are allowed.
        /// SQLite can't DROP CONSTRAINT, so we recreate the table without it.
        /// Safe to run repeatedly — checks the CREATE TABLE SQL first.
        /// </summary>
        private static void MigrateAttendanceDropUnique(SqliteConnection conn)
        {
            try
            {
                using var checkCmd = conn.CreateCommand();
                checkCmd.CommandText = @"
                    SELECT COUNT(*) FROM sqlite_master
                    WHERE  type = 'table' AND name = 'attendance'
                      AND  sql LIKE '%UNIQUE (employee_id, date)%';";
                var hasUnique = Convert.ToInt32(checkCmd.ExecuteScalar()) > 0;
                if (!hasUnique) return;

                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    ALTER TABLE attendance RENAME TO attendance_old;

                    CREATE TABLE attendance (
                        id          INTEGER PRIMARY KEY AUTOINCREMENT,
                        employee_id INTEGER NOT NULL,
                        date        TEXT    NOT NULL,
                        time_in     TEXT,
                        time_out    TEXT,
                        status      TEXT,
                        created_at  TEXT NOT NULL DEFAULT (datetime('now')),
                        FOREIGN KEY (employee_id) REFERENCES employees(id) ON DELETE CASCADE
                    );

                    INSERT INTO attendance (id, employee_id, date, time_in, time_out, status, created_at)
                    SELECT id, employee_id, date, time_in, time_out, status, created_at
                    FROM   attendance_old;

                    DROP TABLE attendance_old;";
                cmd.ExecuteNonQuery();
                Debug.WriteLine("[Schema] attendance UNIQUE constraint removed.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Schema] MigrateAttendanceDropUnique: {ex.Message}");
            }
        }

        // ── Seed data ─────────────────────────────────────────────────────────
        private static void SeedRoles(SqliteConnection conn)
        {
            const string sql = @"
                INSERT OR IGNORE INTO roles (name, description) VALUES
                    ('Admin',    'Full access to all modules'),
                    ('Cashier',  'POS, Orders, and Inventory read access'),
                    ('Employee', 'Self-service: profile, attendance, payslip');
            ";
            using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            var affected = cmd.ExecuteNonQuery();
            if (affected > 0)
                Debug.WriteLine($"[Schema] Seeded {affected} role(s).");

            // Seed default per-role module permissions
            SeedRolePermissions(conn);
        }

        /// <summary>
        /// Creates the role_permissions table if absent and inserts the default
        /// module grants for Admin, Cashier, and Employee.
        /// Safe to call repeatedly — uses INSERT OR IGNORE.
        /// </summary>
        private static void MigrateRolePermissionsTable(SqliteConnection conn)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS role_permissions (
                    role_name  TEXT NOT NULL,
                    module_key TEXT NOT NULL,
                    PRIMARY KEY (role_name, module_key)
                );
                CREATE INDEX IF NOT EXISTS idx_rp_role ON role_permissions(role_name);
            ";
            cmd.ExecuteNonQuery();
            Debug.WriteLine("[Schema] role_permissions table ensured.");
        }

        private static void SeedRolePermissions(SqliteConnection conn)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                -- Admin: every module
                INSERT OR IGNORE INTO role_permissions (role_name, module_key) VALUES
                    ('Admin', 'Dashboard'),
                    ('Admin', 'Inventory'),
                    ('Admin', 'Categories'),
                    ('Admin', 'Users'),
                    ('Admin', 'Employees'),
                    ('Admin', 'Permissions'),
                    ('Admin', 'Positions'),
                    ('Admin', 'Payroll'),
                    ('Admin', 'Receipts'),
                    ('Admin', 'POS'),
                    ('Admin', 'Sales'),
                    ('Admin', 'Attendance'),
                    ('Admin', 'PayslipRequests');

                -- Cashier: POS-facing modules
                INSERT OR IGNORE INTO role_permissions (role_name, module_key) VALUES
                    ('Cashier', 'POS'),
                    ('Cashier', 'Inventory'),
                    ('Cashier', 'Receipts');

                -- Employee: self-service modules
                INSERT OR IGNORE INTO role_permissions (role_name, module_key) VALUES
                    ('Employee', 'Attendance'),
                    ('Employee', 'PayslipRequests'),
                    ('Employee', 'Profile');
            ";
            cmd.ExecuteNonQuery();
            Debug.WriteLine("[Schema] Default role permissions seeded.");
        }

        /// <summary>
        /// Seeds a default Admin account when no active admin exists.
        ///
        /// BUG 24 FIX: previously only seeded on an empty users table, so deleting
        /// the last admin left the app with no way to log in. Now also re-seeds
        /// when the table has users but none has role='Admin' and is_active=1.
        ///
        /// Credentials: admin@sariquick.com / admin123
        /// </summary>
        private static void SeedDefaultAdmin(SqliteConnection conn)
        {
            // If any active admin already exists, nothing to do.
            using var adminCheckCmd = conn.CreateCommand();
            adminCheckCmd.CommandText =
                "SELECT COUNT(*) FROM users WHERE role = 'Admin' AND is_active = 1;";
            var activeAdminCount = Convert.ToInt64(adminCheckCmd.ExecuteScalar() ?? 0L);
            if (activeAdminCount > 0) return;

            var hash = BCrypt.Net.BCrypt.HashPassword("admin123", workFactor: 12);

            // INSERT OR IGNORE ensures we don't violate the UNIQUE email constraint if
            // the account already exists (e.g. deactivated). The UPDATE re-activates it.
            using var insertCmd = conn.CreateCommand();
            insertCmd.CommandText = @"
                INSERT OR IGNORE INTO users (email, password, role, is_active, created_at)
                VALUES (@email, @password, 'Admin', 1, datetime('now'));

                UPDATE users
                SET    is_active = 1,
                       role      = 'Admin',
                       password  = @password
                WHERE  email = @email;";
            insertCmd.Parameters.AddWithValue("@email",    "admin@sariquick.com");
            insertCmd.Parameters.AddWithValue("@password", hash);
            insertCmd.ExecuteNonQuery();

            Debug.WriteLine("[Schema] Default admin seeded/recovered: admin@sariquick.com");
        }

        /// <summary>Seeds one default Cashier and one default Employee account for testing.</summary>
        private static void SeedDefaultTestUsers(SqliteConnection conn)
        {
            var accounts = new[]
            {
                (Email: "cashier@sariquick.com", Password: "cashier123", Role: "Cashier"),
                (Email: "employee@sariquick.com", Password: "employee123", Role: "Employee"),
            };

            foreach (var (email, password, role) in accounts)
            {
                // Skip if this email already exists (idempotent).
                using var checkCmd = conn.CreateCommand();
                checkCmd.CommandText = "SELECT COUNT(*) FROM users WHERE email = @email;";
                checkCmd.Parameters.AddWithValue("@email", email);
                var exists = Convert.ToInt64(checkCmd.ExecuteScalar() ?? 0L) > 0;
                if (exists) continue;

                var hash = BCrypt.Net.BCrypt.HashPassword(password, workFactor: 12);

                using var insertCmd = conn.CreateCommand();
                insertCmd.CommandText = @"
                    INSERT INTO users (email, password, role, is_active, created_at)
                    VALUES (@email, @password, @role, 1, datetime('now'));";
                insertCmd.Parameters.AddWithValue("@email",    email);
                insertCmd.Parameters.AddWithValue("@password", hash);
                insertCmd.Parameters.AddWithValue("@role",     role);
                insertCmd.ExecuteNonQuery();

                Debug.WriteLine($"[Schema] Default {role} seeded: {email}");
            }
        }

        /// <summary>Seeds SystemMode and all 13 default module visibility rows.</summary>
        private static void SeedSettings(SqliteConnection conn)
        {
            // SystemMode default
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    INSERT OR IGNORE INTO SystemSettings (SettingKey, SettingValue)
                    VALUES ('SystemMode', 'StoreMode');";
                cmd.ExecuteNonQuery();
            }

            // Module visibility defaults
            string[] modules =
            {
                "Attendance", "Dashboard", "Employees", "Inventory",
                "Menu", "Orders", "Payroll", "PayslipRequests",
                "Permissions", "Positions",
                "Receipts", "Sales", "Tables", "Users", "Settings"
            };

            using var insert = conn.CreateCommand();
            insert.CommandText = "INSERT OR IGNORE INTO ModuleVisibility (ModuleName, IsEnabled) VALUES (@name, 1);";
            var param = insert.Parameters.Add("@name", Microsoft.Data.Sqlite.SqliteType.Text);
            foreach (var m in modules)
            {
                param.Value = m;
                insert.ExecuteNonQuery();
            }

            Debug.WriteLine("[Schema] Settings and ModuleVisibility seeded.");

            // Seed default StoreName
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    INSERT OR IGNORE INTO SystemSettings (SettingKey, SettingValue)
                    VALUES ('StoreName', 'SariQuick');
                    INSERT OR IGNORE INTO SystemSettings (SettingKey, SettingValue)
                    VALUES ('StoreId', '1');";
                cmd.ExecuteNonQuery();
            }
        }
    }
}
