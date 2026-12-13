#nullable enable
using Microsoft.Data.Sqlite;
using SihyuPOSPayroll.Data;
using SihyuPOSPayroll.Models;
using System;
using System.Collections.Generic;

namespace SihyuPOSPayroll.Services
{
    public sealed class CustomerService
    {
        public CustomerModel GetOrCreate(string name, string phone = "", decimal creditLimit = 0,
            SqliteConnection? conn = null, SqliteTransaction? tx = null)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Customer name is required.");
            bool owns = conn == null;
            conn ??= SqliteConnectionFactory.CreateOpenConnection();
            try
            {
                using var find = conn.CreateCommand(); find.Transaction = tx;
                find.CommandText = "SELECT Id, Name, Phone, CreditLimit FROM customers WHERE Name = @name AND Phone = @phone LIMIT 1;";
                find.Parameters.AddWithValue("@name", name.Trim()); find.Parameters.AddWithValue("@phone", phone.Trim());
                using var reader = find.ExecuteReader();
                if (reader.Read())
                {
                    var customer = new CustomerModel { Id = reader.GetInt32(0), Name = reader.GetString(1), Phone = reader.GetString(2), CreditLimit = Convert.ToDecimal(reader.GetValue(3)) };
                    reader.Close(); LoadBalance(conn, tx, customer); return customer;
                }
                reader.Close();
                using var insert = conn.CreateCommand(); insert.Transaction = tx;
                insert.CommandText = "INSERT INTO customers (Name, Phone, CreditLimit) VALUES (@name, @phone, @limit); SELECT last_insert_rowid();";
                insert.Parameters.AddWithValue("@name", name.Trim()); insert.Parameters.AddWithValue("@phone", phone.Trim()); insert.Parameters.AddWithValue("@limit", (double)creditLimit);
                return new CustomerModel { Id = Convert.ToInt32(insert.ExecuteScalar()), Name = name.Trim(), Phone = phone.Trim(), CreditLimit = creditLimit };
            }
            finally { if (owns) conn.Dispose(); }
        }

        public List<CustomerModel> GetAll()
        {
            var result = new List<CustomerModel>(); using var conn = SqliteConnectionFactory.CreateOpenConnection();
            using var cmd = conn.CreateCommand(); cmd.CommandText = "SELECT Id, Name, Phone, CreditLimit FROM customers ORDER BY Name;";
            using var r = cmd.ExecuteReader(); while (r.Read()) { var c = new CustomerModel { Id = r.GetInt32(0), Name = r.GetString(1), Phone = r.GetString(2), CreditLimit = Convert.ToDecimal(r.GetValue(3)) }; result.Add(c); }
            r.Close(); foreach (var c in result) LoadBalance(conn, null, c); return result;
        }

        public static void RecordCredit(SqliteConnection conn, SqliteTransaction tx, int customerId, int orderId, decimal amount, string remarks)
        {
            using var cmd = conn.CreateCommand(); cmd.Transaction = tx; cmd.CommandText = "INSERT INTO customer_ledger (CustomerId, OrderId, EntryType, Amount, Remarks) VALUES (@customer, @order, 'Charge', @amount, @remarks);";
            cmd.Parameters.AddWithValue("@customer", customerId); cmd.Parameters.AddWithValue("@order", orderId); cmd.Parameters.AddWithValue("@amount", (double)amount); cmd.Parameters.AddWithValue("@remarks", remarks ?? "Credit sale"); cmd.ExecuteNonQuery();
        }

        public void RecordCollection(int customerId, decimal amount, string remarks = "Collection")
        {
            if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount)); using var conn = SqliteConnectionFactory.CreateOpenConnection();
            using var cmd = conn.CreateCommand(); cmd.CommandText = "INSERT INTO customer_ledger (CustomerId, EntryType, Amount, Remarks) VALUES (@customer, 'Payment', @amount, @remarks);";
            cmd.Parameters.AddWithValue("@customer", customerId); cmd.Parameters.AddWithValue("@amount", (double)-amount); cmd.Parameters.AddWithValue("@remarks", remarks); cmd.ExecuteNonQuery();
        }

        public void RecordCollectionForOrder(int customerId, int orderId, decimal amount, string remarks = "Payment / Collection")
        {
            if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
            using var conn = SqliteConnectionFactory.CreateOpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO customer_ledger (CustomerId, OrderId, EntryType, Amount, Remarks) VALUES (@customer, @order, 'Payment', @amount, @remarks);";
            cmd.Parameters.AddWithValue("@customer", customerId);
            cmd.Parameters.AddWithValue("@order", orderId);
            cmd.Parameters.AddWithValue("@amount", (double)-amount);
            cmd.Parameters.AddWithValue("@remarks", remarks);
            cmd.ExecuteNonQuery();
        }

        public List<CustomerLedgerEntryModel> GetLedgerEntries(int customerId)
        {
            var result = new List<CustomerLedgerEntryModel>();
            using var conn = SqliteConnectionFactory.CreateOpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT cl.Id, cl.CustomerId, cl.OrderId, cl.EntryType, cl.Amount, cl.Remarks,
                                       cl.RecordedAt, COALESCE(o.total_amount, 0), COALESCE(o.payment_status, '')
                                FROM customer_ledger cl
                                LEFT JOIN orders o ON o.id = cl.OrderId
                                WHERE cl.CustomerId = @customer
                                ORDER BY cl.RecordedAt DESC, cl.Id DESC;";
            cmd.Parameters.AddWithValue("@customer", customerId);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                DateTime.TryParse(reader.GetString(6), out var recordedAt);
                result.Add(new CustomerLedgerEntryModel
                {
                    Id = reader.GetInt32(0), CustomerId = reader.GetInt32(1),
                    OrderId = reader.IsDBNull(2) ? null : reader.GetInt32(2),
                    EntryType = reader.GetString(3), Amount = Convert.ToDecimal(reader.GetValue(4)),
                    Remarks = reader.GetString(5), RecordedAt = recordedAt,
                    OrderTotal = Convert.ToDecimal(reader.GetValue(7)), PaymentStatus = reader.GetString(8)
                });
            }
            return result;
        }

        private static void LoadBalance(SqliteConnection conn, SqliteTransaction? tx, CustomerModel customer)
        { using var cmd = conn.CreateCommand(); cmd.Transaction = tx; cmd.CommandText = "SELECT COALESCE(SUM(Amount), 0) FROM customer_ledger WHERE CustomerId = @id;"; cmd.Parameters.AddWithValue("@id", customer.Id); customer.Balance = Convert.ToDecimal(cmd.ExecuteScalar()); }
    }
}
