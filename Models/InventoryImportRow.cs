namespace SihyuPOSPayroll.Models
{
    public sealed class InventoryImportRow
    {
        public int RowNumber { get; init; }
        public string Barcode { get; init; } = string.Empty;
        public string ProductName { get; init; } = string.Empty;
        public string? CategoryName { get; init; }
        public int Quantity { get; init; }
        public decimal Cost { get; init; }
        public decimal Price { get; init; }
    }
}
