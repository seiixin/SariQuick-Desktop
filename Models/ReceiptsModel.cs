    namespace SihyuPOSPayroll.Models
    {
        public class ReceiptsModel
        {
            public int     ReceiptId   { get; set; }
            public int     OrderId     { get; set; }
            // BUG 14 FIX: table numbers can be non-numeric (e.g. "A1", "VIP-1").
            // Storing as string? preserves them exactly instead of silently mapping
            // any non-integer value to 0.
            public string? TableNumber { get; set; }
            public string  Date        { get; set; } = string.Empty;
            public decimal Amount      { get; set; }
            public decimal OrderTotal  { get; set; }
            public string  PaymentMethod { get; set; } = "Cash";
            public decimal CashReceived { get; set; }
            public decimal ChangeAmount { get; set; }
            public string  PaymentRemarks { get; set; } = string.Empty;
            public decimal Balance => string.Equals(PaymentMethod, "Credit", StringComparison.OrdinalIgnoreCase)
                ? Math.Max(0m, OrderTotal - CashReceived) : 0m;
            public string  Status      { get; set; } = "Active";
            public string  VoidReason  { get; set; } = string.Empty;
            public DateTime? VoidedAt  { get; set; }
            public int? VoidedByUserId { get; set; }
            public decimal RefundAmount { get; set; }
            public bool IsVoided => string.Equals(Status, "Voided", StringComparison.OrdinalIgnoreCase);
            public ReceiptDetailsModel? Details { get; set; }
        }
    }
