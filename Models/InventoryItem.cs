using System;

namespace SihyuPOSPayroll.Models
{
    public class InventoryItem
    {
        public int      Id           { get; set; }
        public int      StoreId      { get; set; } = 1;
        public string?  Barcode      { get; set; }
        public string   ProductName  { get; set; } = string.Empty;
        public string?  CategoryName { get; set; }
        public string   Unit         { get; set; } = "pcs";
        public int      Quantity     { get; set; }
        /// <summary>Unit acquisition cost, separate from the customer-facing selling price.</summary>
        public decimal  Cost         { get; set; }
        public string?  Supplier     { get; set; }
        public decimal  Price        { get; set; }
        public DateTime? ExpiryDate  { get; set; }
        /// <summary>Optional local file path or URL for the product image.</summary>
        public string?  ImagePath    { get; set; }

        public int DaysUntilExpiry => ExpiryDate.HasValue
            ? (ExpiryDate.Value.Date - DateTime.Today).Days
            : int.MaxValue;

        public decimal StockValue => Price * Quantity;

        public string Status
        {
            get
            {
                if (!ExpiryDate.HasValue) return "No Expiry";
                var daysLeft = (ExpiryDate.Value - DateTime.Now).Days;
                if (daysLeft < 0) return "Expired";
                if (daysLeft <= 7) return $"Expiring Soon ({daysLeft} days)";
                return $"Fresh ({daysLeft} days)";
            }
        }
    }
}
