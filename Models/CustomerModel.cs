#nullable enable
using System;

namespace SihyuPOSPayroll.Models
{
    public class CustomerModel
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public decimal CreditLimit { get; set; }
        public decimal Balance { get; set; }
    }

    public class CustomerLedgerEntryModel
    {
        public int Id { get; set; }
        public int CustomerId { get; set; }
        public int? OrderId { get; set; }
        public string EntryType { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Remarks { get; set; } = string.Empty;
        public DateTime RecordedAt { get; set; }
        public decimal OrderTotal { get; set; }
        public string PaymentStatus { get; set; } = string.Empty;
        public string Reference => OrderId.HasValue ? $"Order #{OrderId}" : "Manual entry";
    }

    public class CashSessionModel
    {
        public int Id { get; set; }
        public DateTime OpenedAt { get; set; }
        public decimal OpeningCash { get; set; }
        public decimal ExpectedCash { get; set; }
        public decimal CountedCash { get; set; }
        public decimal Variance => CountedCash - ExpectedCash;
        public DateTime? ClosedAt { get; set; }
        public string Remarks { get; set; } = string.Empty;
    }
}
