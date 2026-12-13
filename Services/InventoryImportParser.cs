using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using SihyuPOSPayroll.Models;

namespace SihyuPOSPayroll.Services
{
    public static class InventoryImportParser
    {
        public static List<InventoryImportRow> Parse(string path)
        {
            var rows = Path.GetExtension(path).Equals(".xlsx", StringComparison.OrdinalIgnoreCase)
                ? ReadXlsx(path)
                : ReadCsv(File.ReadAllText(path));

            if (rows.Count == 0)
                throw new InvalidDataException("The file does not contain any inventory rows.");
            return rows;
        }

        private static List<InventoryImportRow> ReadCsv(string text)
        {
            var lines = text.Replace("\r\n", "\n").Replace('\r', '\n')
                .Split('\n').Where(line => !string.IsNullOrWhiteSpace(line)).ToList();
            if (lines.Count < 2) return new();
            var delimiter = lines[0].Count(c => c == '\t') > lines[0].Count(c => c == ',') ? '\t' : ',';
            var header = ParseCsvLine(lines[0], delimiter).Select(h => h.Trim('\uFEFF')).ToList();
            return lines.Skip(1).Select((line, index) => ToRow(ParseCsvLine(line, delimiter), header, index + 2)).Where(r => r != null).Select(r => r!).ToList();
        }

        private static List<InventoryImportRow> ReadXlsx(string path)
        {
            using var archive = ZipFile.OpenRead(path);
            var shared = new List<string>();
            var sharedEntry = archive.GetEntry("xl/sharedStrings.xml");
            if (sharedEntry != null)
            {
                using var stream = sharedEntry.Open();
                var doc = XDocument.Load(stream);
                shared.AddRange(doc.Descendants().Where(e => e.Name.LocalName == "si")
                    .Select(si => string.Concat(si.Descendants().Where(e => e.Name.LocalName == "t").Select(t => t.Value))));
            }

            var sheet = archive.GetEntry("xl/worksheets/sheet1.xml")
                ?? throw new InvalidDataException("The Excel file does not contain a first worksheet.");
            using var sheetStream = sheet.Open();
            var sheetDoc = XDocument.Load(sheetStream);
            var matrix = new List<List<string>>();
            foreach (var row in sheetDoc.Descendants().Where(e => e.Name.LocalName == "row"))
            {
                var values = new List<string>();
                foreach (var cell in row.Elements().Where(e => e.Name.LocalName == "c"))
                {
                    var reference = (string?)cell.Attribute("r") ?? string.Empty;
                    var column = ColumnIndex(reference);
                    while (values.Count < column) values.Add(string.Empty);
                    var type = (string?)cell.Attribute("t");
                    var value = cell.Elements().FirstOrDefault(e => e.Name.LocalName == "v")?.Value ?? string.Empty;
                    if (type == "s" && int.TryParse(value, out var sharedIndex) && sharedIndex >= 0 && sharedIndex < shared.Count)
                        value = shared[sharedIndex];
                    else if (type == "inlineStr")
                        value = string.Concat(cell.Descendants().Where(e => e.Name.LocalName == "t").Select(t => t.Value));
                    values[column - 1] = value;
                }
                matrix.Add(values);
            }

            if (matrix.Count < 2) return new();
            var header = matrix[0].Select(h => h.Trim('\uFEFF')).ToList();
            return matrix.Skip(1).Select((values, index) => ToRow(values, header, index + 2)).Where(r => r != null).Select(r => r!).ToList();
        }

        private static int ColumnIndex(string reference)
        {
            var result = 0;
            foreach (var c in reference.TakeWhile(char.IsLetter)) result = result * 26 + char.ToUpperInvariant(c) - 'A' + 1;
            return Math.Max(1, result);
        }

        private static List<string> ParseCsvLine(string line, char delimiter)
        {
            var values = new List<string>();
            var current = new System.Text.StringBuilder();
            var quoted = false;
            for (var i = 0; i < line.Length; i++)
            {
                var c = line[i];
                if (c == '"' && quoted && i + 1 < line.Length && line[i + 1] == '"') { current.Append('"'); i++; continue; }
                if (c == '"') { quoted = !quoted; continue; }
                if (c == delimiter && !quoted) { values.Add(current.ToString().Trim()); current.Clear(); }
                else current.Append(c);
            }
            values.Add(current.ToString().Trim());
            return values;
        }

        private static InventoryImportRow? ToRow(IReadOnlyList<string> values, IReadOnlyList<string> headers, int rowNumber)
        {
            string Get(params string[] names)
            {
                var index = headers.ToList().FindIndex(h => names.Contains(Normalize(h)));
                return index >= 0 && index < values.Count ? values[index].Trim() : string.Empty;
            }

            var barcode = Get("barcode", "barcodeno", "barcodeid", "sku");
            if (string.IsNullOrWhiteSpace(barcode)) return null;
            var name = Get("productname", "product", "name", "itemname");
            if (!int.TryParse(Get("quantity", "qty", "stock", "onhand", "stockquantity"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var quantity) || quantity < 0)
                throw new InvalidDataException($"Row {rowNumber}: Quantity must be a non-negative whole number.");
            if (!TryDecimal(Get("cost", "unitcost", "acquisitioncost"), out var cost) || cost < 0)
                throw new InvalidDataException($"Row {rowNumber}: Cost must be a non-negative number.");
            if (!TryDecimal(Get("price", "sellingprice", "unitprice"), out var price) || price < 0)
                throw new InvalidDataException($"Row {rowNumber}: Price must be a non-negative number.");

            return new InventoryImportRow { RowNumber = rowNumber, Barcode = barcode, ProductName = name, CategoryName = Get("category", "categoryname"), Quantity = quantity, Cost = cost, Price = price };
        }

        private static string Normalize(string value) => new string(value.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

        private static bool TryDecimal(string value, out decimal result)
            => decimal.TryParse(value.Replace("₱", string.Empty).Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out result)
               || decimal.TryParse(value.Replace("₱", string.Empty).Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out result);
    }
}
