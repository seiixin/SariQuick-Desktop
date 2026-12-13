using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security;
using System.Text;
using System.Xml.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using Microsoft.Win32;
using SihyuPOSPayroll.Models;
using SihyuPOSPayroll.Services;
using SihyuPOSPayroll.Views.Admin.Inventory;
namespace SihyuPOSPayroll.ViewModels
{
    public class InventoryViewModel : INotifyPropertyChanged
    {
        private readonly InventoryService _inventoryService;
        private ObservableCollection<InventoryItem> _filteredItems = new();
        private ObservableCollection<InventoryItem> _inventoryItems = new();
        private string _searchText = string.Empty;
        private InventoryItem? _selectedItem;
        private object? _currentDialog;
        private bool _isLookingUp;
        private bool _showQty      = true;
        private bool _showExpiry   = true;
        private bool _showCategory = true;
        // Barcode scan action — 3-state, persisted in app_settings as an int:
        //   -1 = not set → ModalPrompt (default)
        //    1 = QuickAdd (+1 qty, no modal)
        //    2 = QuickUpdate (open edit modal)
        private int _barcodeAction = -1;

        public InventoryViewModel()
        {
            _inventoryService = new InventoryService();
            _inventoryService.InitializeDatabase();

            // Ensure app_settings table exists then load persisted column states
            AppSettingsService.EnsureTable();
            _showQty       = AppSettingsService.GetColumnVisibility("inventory", "qty");
            _showCategory  = AppSettingsService.GetColumnVisibility("inventory", "category");
            _showExpiry    = AppSettingsService.GetColumnVisibility("inventory", "expiry_date");
            // -1 = not set (ModalPrompt default), 1 = QuickAdd, 2 = QuickUpdate
            _barcodeAction = AppSettingsService.GetIntSetting("inventory", "barcode_scan_action", defaultValue: -1);

            AddItemCommand    = new DelegateCommand(AddItem);
            EditItemCommand   = new DelegateCommand<InventoryItem>(EditItem);
            DeleteItemCommand = new DelegateCommand<InventoryItem>(DeleteItem);
            RefreshCommand    = new DelegateCommand(RefreshData);
            MovementHistoryCommand = new DelegateCommand(ShowMovementHistory);

            LoadInventoryItems();
        }

        /// <summary>True while the barcode lookup chain is running (shows spinner in UI).</summary>
        public bool IsLookingUp
        {
            get => _isLookingUp;
            set { _isLookingUp = value; OnPropertyChanged(); }
        }

        /// <summary>Toggles the Qty column visibility in the inventory table.</summary>
        public bool ShowQty
        {
            get => _showQty;
            set
            {
                _showQty = value;
                OnPropertyChanged();
                AppSettingsService.SetColumnVisibility("inventory", "qty", value);
            }
        }

        /// <summary>Toggles the Expiry Date column visibility in the inventory table.</summary>
        public bool ShowExpiry
        {
            get => _showExpiry;
            set
            {
                _showExpiry = value;
                OnPropertyChanged();
                AppSettingsService.SetColumnVisibility("inventory", "expiry_date", value);
            }
        }

        /// <summary>Toggles the Category column visibility in the inventory table.</summary>
        public bool ShowCategory
        {
            get => _showCategory;
            set
            {
                _showCategory = value;
                OnPropertyChanged();
                AppSettingsService.SetColumnVisibility("inventory", "category", value);
            }
        }

        // ── Barcode scan action (persisted per-page, not global) ───────────────

        // Convention: -1 = not set (ModalPrompt), 1 = QuickAdd, 2 = QuickUpdate
        private void SetBarcodeAction(int value)
        {
            if (_barcodeAction == value) return;
            _barcodeAction = value;
            OnPropertyChanged(nameof(BarcodeActionIsDefault));
            OnPropertyChanged(nameof(BarcodeActionIsQuickAdd));
            OnPropertyChanged(nameof(BarcodeActionIsQuickUpdate));
            AppSettingsService.SetIntSetting("inventory", "barcode_scan_action", value);
        }

        /// <summary>True when no scan action has been set (ModalPrompt default).</summary>
        public bool BarcodeActionIsDefault
        {
            get => _barcodeAction == -1;
            set { if (value) SetBarcodeAction(-1); }
        }

        /// <summary>Silently add +1 qty on scan.</summary>
        public bool BarcodeActionIsQuickAdd
        {
            get => _barcodeAction == 1;
            set { if (value) SetBarcodeAction(1); }
        }

        /// <summary>Open pre-filled Edit modal on scan.</summary>
        public bool BarcodeActionIsQuickUpdate
        {
            get => _barcodeAction == 2;
            set { if (value) SetBarcodeAction(2); }
        }

        /// <summary>True when the system is running in StoreMode.</summary>
        public bool IsStoreMode => SettingsService.Instance.CurrentMode == SystemMode.StoreMode;

        /// <summary>True when the system is running in RestaurantMode.</summary>
        public bool IsRestaurantMode => !IsStoreMode;

        public ObservableCollection<InventoryItem> FilteredItems
        {
            get => _filteredItems;
            set { _filteredItems = value; OnPropertyChanged(); }
        }

        public ObservableCollection<InventoryItem> InventoryItems
        {
            get => _inventoryItems;
            set { _inventoryItems = value; OnPropertyChanged(); }
        }

        public string SearchText
        {
            get => _searchText;
            set { _searchText = value; OnPropertyChanged(); FilterItems(); }
        }

        public InventoryItem? SelectedItem
        {
            get => _selectedItem;
            set { _selectedItem = value; OnPropertyChanged(); }
        }

        public object? CurrentDialog
        {
            get => _currentDialog;
            set { _currentDialog = value; OnPropertyChanged(); }
        }

        public ICommand AddItemCommand    { get; }
        public ICommand EditItemCommand   { get; }
        public ICommand DeleteItemCommand { get; }
        public ICommand RefreshCommand    { get; }

        public void ShowImportOptions()
        {
            var workArea = SystemParameters.WorkArea;
            var windowWidth = Math.Min(1000, Math.Max(360, workArea.Width - 32));
            var windowHeight = Math.Min(760, Math.Max(420, workArea.Height - 32));

            var window = new Window
            {
                Title = "Import Inventory",
                Width = windowWidth,
                Height = windowHeight,
                MaxWidth = workArea.Width - 16,
                MaxHeight = workArea.Height - 16,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = Brushes.White,
                ShowInTaskbar = false
            };

            var panel = new Grid { Margin = new Thickness(26) };
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            panel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var title = new TextBlock
            {
                Text = "Import inventory from Excel or CSV",
                FontSize = 20,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(17, 24, 39))
            };
            Grid.SetRow(title, 0);
            panel.Children.Add(title);

            var description = new TextBlock
            {
                Text = "Use the sample format to prepare your file. Include Barcode, Quantity, Cost, and Price for every item. Product Name and Category are optional.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 10, 0, 24),
                Foreground = new SolidColorBrush(Color.FromRgb(75, 85, 99))
            };
            Grid.SetRow(description, 1);
            panel.Children.Add(description);

            var guideImage = new Image
            {
                Source = new BitmapImage(new Uri(
                    "pack://application:,,,/assets/excel-csv-step-by-step.jpeg",
                    UriKind.Absolute)),
                Stretch = System.Windows.Media.Stretch.Uniform,
                Margin = new Thickness(0, 0, 0, 16),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Grid.SetRow(guideImage, 2);
            panel.Children.Add(guideImage);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var download = new Button
            {
                Content = "Download Excel Format with Samples",
                Padding = new Thickness(14, 9, 14, 9),
                Background = new SolidColorBrush(Color.FromRgb(254, 242, 242)),
                Foreground = new SolidColorBrush(Color.FromRgb(185, 28, 28)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(248, 113, 113)),
                FontWeight = FontWeights.SemiBold
            };
            download.Click += (_, _) => DownloadInventoryTemplate();

            var close = new Button
            {
                Content = "Close",
                Padding = new Thickness(14, 9, 14, 9),
                Margin = new Thickness(10, 0, 0, 0),
                Background = Brushes.White,
                Foreground = new SolidColorBrush(Color.FromRgb(55, 65, 81)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(209, 213, 219))
            };
            close.Click += (_, _) => window.Close();

            var import = new Button
            {
                Content = new TextBlock { Text = "Import Now", Foreground = Brushes.White, FontWeight = FontWeights.SemiBold },
                Padding = new Thickness(18, 9, 18, 9),
                Margin = new Thickness(10, 0, 0, 0),
                Background = new SolidColorBrush(Color.FromRgb(220, 38, 38)),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(185, 28, 28)),
                FontWeight = FontWeights.SemiBold
            };
            import.Click += (_, _) => { window.Close(); ImportInventoryFromFile(); };
            buttons.Children.Add(download);
            buttons.Children.Add(import);
            buttons.Children.Add(close);
            Grid.SetRow(buttons, 3);
            panel.Children.Add(buttons);
            window.Content = panel;
            var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);
            if (owner != null) window.Owner = owner;

            // Dim the inventory page while the modal import guide is open.
            var previousOwnerOpacity = owner?.Opacity ?? 1.0;
            if (owner != null) owner.Opacity = 0.45;
            try
            {
                window.ShowDialog();
            }
            finally
            {
                if (owner != null) owner.Opacity = previousOwnerOpacity;
            }
        }

        private static void DownloadInventoryTemplate()
        {
            var dialog = new SaveFileDialog
            {
                Title = "Download Inventory Excel Format",
                Filter = "Excel Workbook (*.xlsx)|*.xlsx",
                FileName = "inventory_import_format.xlsx"
            };
            if (dialog.ShowDialog() != true) return;

            try
            {
                using var archive = ZipFile.Open(dialog.FileName, ZipArchiveMode.Create);
                AddZipEntry(archive, "[Content_Types].xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/></Types>");
                AddZipEntry(archive, "_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
                AddZipEntry(archive, "xl/workbook.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"Inventory Import\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
                AddZipEntry(archive, "xl/_rels/workbook.xml.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>");

                var rows = new[]
                {
                    new[] { "Barcode", "Product Name", "Category", "Quantity", "Cost", "Price" },
                    new[] { "480000000001", "Sample Coffee", "Beverages", "25", "35.00", "50.00" },
                    new[] { "480000000002", "Sample Biscuit", "Snacks", "40", "10.00", "15.00" }
                };
                var sheet = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");
                for (var rowIndex = 0; rowIndex < rows.Length; rowIndex++)
                {
                    sheet.Append($"<row r=\"{rowIndex + 1}\">");
                    for (var columnIndex = 0; columnIndex < rows[rowIndex].Length; columnIndex++)
                    {
                        var cell = new string((char)('A' + columnIndex), 1) + (rowIndex + 1);
                        var value = SecurityElement.Escape(rows[rowIndex][columnIndex]);
                        sheet.Append($"<c r=\"{cell}\" t=\"inlineStr\"><is><t>{value}</t></is></c>");
                    }
                    sheet.Append("</row>");
                }
                sheet.Append("</sheetData></worksheet>");
                AddZipEntry(archive, "xl/worksheets/sheet1.xml", sheet.ToString());
                CenterBannerService.Success("Format Downloaded", "The inventory Excel format with sample rows is ready.");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"The inventory format could not be downloaded.\n{ex.Message}", "Download Format", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private static void AddZipEntry(ZipArchive archive, string name, string content)
        {
            using var writer = new StreamWriter(archive.CreateEntry(name).Open(), new UTF8Encoding(false));
            writer.Write(content);
        }

        public void ImportInventoryFromFile()
        {
            var dialog = new OpenFileDialog
            {
                Title = "Import Inventory",
                Filter = "Excel or CSV files (*.xlsx;*.csv)|*.xlsx;*.csv|Excel files (*.xlsx)|*.xlsx|CSV files (*.csv)|*.csv",
                Multiselect = false
            };
            if (dialog.ShowDialog() != true) return;

            try
            {
                var rows = InventoryImportParser.Parse(dialog.FileName);
                var duplicates = rows.GroupBy(r => r.Barcode, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
                if (duplicates.Count > 0)
                    throw new InvalidDataException($"The file contains duplicate barcodes: {string.Join(", ", duplicates.Take(5))}.");

                var current = _inventoryService.GetAllItems()
                    .Where(i => !string.IsNullOrWhiteSpace(i.Barcode))
                    .ToDictionary(i => i.Barcode!, StringComparer.OrdinalIgnoreCase);
                var conflicts = rows.Where(r => current.TryGetValue(r.Barcode, out var item) &&
                    (item.Cost != r.Cost || item.Price != r.Price)).ToList();

                var replacePrices = false;
                if (conflicts.Count > 0)
                {
                    var choice = ShowImportConflictDialog(conflicts.Count);
                    if (choice == ImportConflictChoice.Cancel) return;
                    replacePrices = choice == ImportConflictChoice.ReplaceCurrent;
                }

                var added = 0;
                var updated = 0;
                foreach (var row in rows)
                {
                    if (current.TryGetValue(row.Barcode, out var item))
                    {
                        item.Quantity = row.Quantity;
                        if (replacePrices || !conflicts.Any(c => c.Barcode.Equals(row.Barcode, StringComparison.OrdinalIgnoreCase)))
                        {
                            item.Cost = row.Cost;
                            item.Price = row.Price;
                        }
                        if (!string.IsNullOrWhiteSpace(row.ProductName)) item.ProductName = row.ProductName;
                        if (!string.IsNullOrWhiteSpace(row.CategoryName)) item.CategoryName = row.CategoryName;
                        if (!_inventoryService.UpdateItem(item)) throw new InvalidOperationException($"Could not update barcode {row.Barcode}.");
                        updated++;
                    }
                    else
                    {
                        var itemToAdd = new InventoryItem
                        {
                            Barcode = row.Barcode,
                            ProductName = string.IsNullOrWhiteSpace(row.ProductName) ? $"Imported item {row.Barcode}" : row.ProductName,
                            CategoryName = row.CategoryName,
                            Quantity = row.Quantity,
                            Cost = row.Cost,
                            Price = row.Price
                        };
                        if (!_inventoryService.AddItem(itemToAdd)) throw new InvalidOperationException($"Could not add barcode {row.Barcode}.");
                        added++;
                    }
                }

                RefreshData();
                CenterBannerService.Success("Inventory Imported", $"Imported {rows.Count} item(s): {added} added, {updated} updated.");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"The inventory file could not be imported.\n{ex.Message}", "Import Inventory", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private enum ImportConflictChoice { ReplaceCurrent, KeepCurrent, Cancel }

        private static ImportConflictChoice ShowImportConflictDialog(int conflictCount)
        {
            var result = ImportConflictChoice.Cancel;
            var window = new Window
            {
                Title = "Inventory Import Conflicts",
                Width = 520,
                SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = Brushes.White,
                ShowInTaskbar = false
            };
            var panel = new StackPanel { Margin = new Thickness(24) };
            panel.Children.Add(new TextBlock { Text = "Some imported items have cost or selling price conflicts with the current inventory.", TextWrapping = TextWrapping.Wrap, FontSize = 15, Foreground = new SolidColorBrush(Color.FromRgb(17, 24, 39)) });
            panel.Children.Add(new TextBlock { Text = $"{conflictCount} item(s) have conflicting values. Choose how to handle the cost and selling price for these items.", Margin = new Thickness(0, 10, 0, 20), TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(75, 85, 99)) });
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };

            Button MakeButton(string text, ImportConflictChoice choice, Brush background, Brush foreground)
            {
                var button = new Button { Content = text, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(8, 0, 0, 0), Background = background, Foreground = foreground, BorderThickness = new Thickness(0), FontWeight = FontWeights.SemiBold };
                button.Click += (_, _) => { result = choice; window.Close(); };
                return button;
            }

            buttons.Children.Add(MakeButton("Replace Existing Values", ImportConflictChoice.ReplaceCurrent, new SolidColorBrush(Color.FromRgb(21, 128, 61)), Brushes.White));
            buttons.Children.Add(MakeButton("Keep Current Values", ImportConflictChoice.KeepCurrent, new SolidColorBrush(Color.FromRgb(254, 243, 199)), new SolidColorBrush(Color.FromRgb(146, 64, 14))));
            buttons.Children.Add(MakeButton("Cancel", ImportConflictChoice.Cancel, new SolidColorBrush(Color.FromRgb(229, 231, 235)), new SolidColorBrush(Color.FromRgb(31, 41, 55))));
            panel.Children.Add(buttons);
            window.Content = panel;
            var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);
            if (owner != null) window.Owner = owner;
            window.ShowDialog();
            return result;
        }

        // ── KPI properties ────────────────────────────────────────────────────
        private int     _totalItems;
        private decimal _totalStockValue;
        private int     _lowStockCount;
        private int     _expiringCount;
        private ObservableCollection<InventoryItem> _nearExpiryItems = new();

        public int TotalItems
        {
            get => _totalItems;
            private set { _totalItems = value; OnPropertyChanged(); }
        }

        public decimal TotalStockValue
        {
            get => _totalStockValue;
            private set { _totalStockValue = value; OnPropertyChanged(); }
        }

        public int LowStockCount
        {
            get => _lowStockCount;
            private set { _lowStockCount = value; OnPropertyChanged(); }
        }

        public int ExpiringCount
        {
            get => _expiringCount;
            private set { _expiringCount = value; OnPropertyChanged(); }
        }

        public ICommand MovementHistoryCommand { get; }

        private void ShowMovementHistory()
        {
            try
            {
                var movements = _inventoryService.GetMovementHistory(limit: 50);
                if (movements.Count == 0)
                {
                    MessageBox.Show("No stock movements recorded yet.", "Stock Movement History",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                var lines = movements.Select(m =>
                    $"{m.RecordedAt:yyyy-MM-dd HH:mm}  {m.ProductName}  " +
                    $"{(m.QuantityDelta >= 0 ? "+" : string.Empty)}{m.QuantityDelta}  " +
                    $"after: {m.QuantityAfter}  {m.MovementType}" +
                    (string.IsNullOrWhiteSpace(m.Supplier) ? string.Empty : $"  supplier: {m.Supplier}") +
                    (m.TotalCost > 0 ? $"  cost: ₱{m.TotalCost:N2}" : string.Empty));
                decimal total = _inventoryService.GetTotalRestockCost();
                MessageBox.Show(string.Join(Environment.NewLine, lines) +
                    $"\n\nTotal recorded restock capital: ₱{total:N2}",
                    "Stock Movement History (latest 50)", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to load stock movement history.\n{ex.Message}",
                    "Inventory", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        public ObservableCollection<InventoryItem> NearExpiryItems
        {
            get => _nearExpiryItems;
            private set { _nearExpiryItems = value; OnPropertyChanged(); }
        }

        // ── Analyst KPI properties ─────────────────────────────────────────────
        private decimal _nearExpiryValueAtRisk;
        private decimal _avgUnitPrice;
        private string  _highestValueCategory = "—";
        private decimal _highestValueCategoryAmount;

        public decimal NearExpiryValueAtRisk
        {
            get => _nearExpiryValueAtRisk;
            private set { _nearExpiryValueAtRisk = value; OnPropertyChanged(); }
        }

        public decimal AvgUnitPrice
        {
            get => _avgUnitPrice;
            private set { _avgUnitPrice = value; OnPropertyChanged(); }
        }

        public string HighestValueCategory
        {
            get => _highestValueCategory;
            private set { _highestValueCategory = value; OnPropertyChanged(); }
        }

        public decimal HighestValueCategoryAmount
        {
            get => _highestValueCategoryAmount;
            private set { _highestValueCategoryAmount = value; OnPropertyChanged(); }
        }

        private void LoadInventoryItems()
        {
            try
            {
                FilteredItems  = _inventoryService.GetAllItems();
                InventoryItems = _inventoryService.GetExpiringItems();
                RefreshKpis();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error loading inventory items: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void RefreshKpis()
        {
            try
            {
                var all = _inventoryService.GetAllItems();
                TotalItems      = all.Count;
                TotalStockValue = all.Sum(i => i.Price * i.Quantity);
                LowStockCount   = _inventoryService.GetLowStockItems(10).Count;
                NearExpiryItems  = new ObservableCollection<InventoryItem>(all
                    .Where(i => i.ExpiryDate.HasValue && i.DaysUntilExpiry <= 30)
                    .OrderBy(i => i.ExpiryDate));
                ExpiringCount   = NearExpiryItems.Count;
                AvgUnitPrice    = TotalItems > 0 ? all.Average(i => i.Price) : 0;

                // Near-expiry value at risk (items expiring within 30 days)
                NearExpiryValueAtRisk = NearExpiryItems
                    .Sum(i => i.Price * i.Quantity);

                // Highest-value category
                var catGroup = all
                    .GroupBy(i => i.CategoryName ?? "Uncategorized")
                    .Select(g => new { Category = g.Key, Total = g.Sum(i => i.Price * i.Quantity) })
                    .OrderByDescending(g => g.Total)
                    .FirstOrDefault();

                HighestValueCategory       = catGroup?.Category ?? "—";
                HighestValueCategoryAmount = catGroup?.Total ?? 0;
            }
            catch { /* non-critical */ }
        }

        private void FilterItems()
        {
            try
            {
                FilteredItems = _inventoryService.SearchItems(SearchText);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error filtering items: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void AddItem()
        {
            var dialog = new AddEditInventoryDialog();
            dialog.DialogClosed += (sender, saved) =>
            {
                CurrentDialog = null;
                if (!saved)
                {
                    FocusBarcodeRequested?.Invoke();
                    return;
                }
                if (sender is not AddEditInventoryDialog src) return;
                PersistNewItem(src);
                FocusBarcodeRequested?.Invoke();
            };
            CurrentDialog = dialog;
        }

        private void EditItem(InventoryItem item)
        {
            if (item == null) return;

            var dialog = new AddEditInventoryDialog(item);
            dialog.DialogClosed += (sender, saved) =>
            {
                CurrentDialog = null;
                if (!saved)
                {
                    FocusBarcodeRequested?.Invoke();
                    return;
                }
                if (sender is not AddEditInventoryDialog src) return;

                item.Barcode      = src.Barcode;
                item.ProductName  = src.ProductName;
                item.CategoryName = src.CategoryName;
                item.Quantity     = src.Quantity;
                item.Cost         = src.Cost;
                item.Supplier     = src.Supplier;
                item.Price        = src.Price;
                item.ExpiryDate   = src.ExpiryDate;
                item.ImagePath    = src.ImagePath;

                try
                {
                if (_inventoryService.UpdateItem(item))
                    {
                        RefreshData();
                        CenterBannerService.Success("Item Updated", $"'{item.ProductName}' saved successfully.");
                    }
                    else
                    {
                        ToastService.Error("Failed to update item.");
                    }
                }
                catch (Exception ex)
                {
                    ToastService.Error($"Update error: {ex.Message}");
                }
                FocusBarcodeRequested?.Invoke();
            };
            CurrentDialog = dialog;
        }

        private void DeleteItem(InventoryItem item)
        {
            if (item == null) return;

            // Confirmation is intentionally still a blocking dialog — the user
            // must explicitly confirm a destructive action before it executes.
            var result = MessageBox.Show(
                $"Delete '{item.ProductName}'?",
                "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Question);

            if (result != MessageBoxResult.Yes) return;

            try
            {
                if (_inventoryService.DeleteItem(item.Id))
                {
                    RefreshData();
                    CenterBannerService.Warning("Item Deleted", $"'{item.ProductName}' removed from inventory.");
                }
                else
                {
                    ToastService.Error("Failed to delete item.");
                }
            }
            catch (Exception ex)
            {
                ToastService.Error($"Delete error: {ex.Message}");
            }
        }

        public void RefreshData() => LoadInventoryItems();

        // ── Quick-Add barcode chain ────────────────────────────────────────────
        // Callback invoked by Inventory.xaml.cs — returns the hint text to show
        // in the barcode strip while the lookup is running / finished.
        // Format: (hintText, isError)
        public event Action<string, bool>? LookupStatusChanged;

        /// <summary>
        /// Fired after an Add or Edit dialog closes (saved or cancelled) so the
        /// view can return keyboard focus to the quick-add barcode input.
        /// </summary>
        public event Action? FocusBarcodeRequested;

        /// <summary>
        /// Barcode scan entry point — called from Inventory.xaml.cs on Enter.
        ///
        /// For EXISTING inventory items the behaviour depends on BarcodeScanAction:
        ///   QuickAdd     — silent +1 stock increment, no modal
        ///   QuickUpdate  — opens the full Edit modal pre-filled
        ///   ModalPrompt  — shows the compact BarcodeActionDialog with two buttons
        ///
        /// For NEW barcodes (not yet in inventory) falls through to the 3-step
        /// lookup chain: Local JSON → Open Food Facts → Manual entry.
        /// </summary>
        public async Task QuickAddByBarcodeAsync(string barcode)
        {
            string bc = barcode?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(bc)) return;

            if (CurrentDialog != null) return;
            if (IsLookingUp) return;

            // ── Check inventory first ────────────────────────────────────────
            var existing = _inventoryService.GetItemByBarcode(bc);
            if (existing != null)
            {
                // Read action from local VM property (persisted per page via AppSettingsService)
                if (_barcodeAction == 1)
                {
                    HandleQuickAddExisting(existing);
                }
                else if (_barcodeAction == 2)
                {
                    HandleQuickUpdateExisting(existing);
                }
                else
                {
                    // -1 or any unset value → ModalPrompt (default)
                    HandleModalPrompt(existing);
                }
                return;
            }

            // ── New barcode — 3-step lookup chain ────────────────────────────
            QuickAddPrefill prefill;

            // Step 1 — Local JSON
            var localHit = BarcodeLookupService.Lookup(bc);
            if (localHit != null)
            {
                string? guessedCat = AddEditInventoryDialog.GuessCategory(localHit.Brand, localHit.ProductName);
                prefill = new QuickAddPrefill
                {
                    Barcode     = bc,
                    ProductName = localHit.ProductName,
                    Brand       = localHit.Brand,
                    Category    = guessedCat,
                    Source      = QuickAddPrefill.PrefillSource.LocalJson,
                };
                LookupStatusChanged?.Invoke($"Found: {localHit.ProductName}", false);
                OpenQuickAddDialog(prefill);
                return;
            }

            // Step 2 — Open Food Facts API
            IsLookingUp = true;
            LookupStatusChanged?.Invoke("Searching online…", false);

            OFFLookupResult offResult;
            try
            {
                offResult = await OpenFoodFactsService.LookupAsync(bc).ConfigureAwait(true);
            }
            finally
            {
                IsLookingUp = false;
            }

            if (offResult.IsFound)
            {
                prefill = new QuickAddPrefill
                {
                    Barcode     = bc,
                    ProductName = offResult.ProductName,
                    Brand       = offResult.Brand,
                    Category    = offResult.Category,
                    Source      = QuickAddPrefill.PrefillSource.OpenFoodFacts,
                };
                LookupStatusChanged?.Invoke($"Found: {offResult.ProductName}", false);
                OpenQuickAddDialog(prefill);
                return;
            }

            // Step 3 — Manual entry fallback
            string hint = offResult.Status switch
            {
                OFFLookupResult.LookupStatus.Offline  => "Offline — enter manually",
                OFFLookupResult.LookupStatus.Timeout  => "Lookup timed out — enter manually",
                OFFLookupResult.LookupStatus.NotFound => "Not found — enter manually",
                _                                     => "Not found — enter manually",
            };
            LookupStatusChanged?.Invoke(hint, true);

            prefill = new QuickAddPrefill
            {
                Barcode = bc,
                Source  = QuickAddPrefill.PrefillSource.ManualEntry,
            };
            OpenQuickAddDialog(prefill);
        }

        // ── Existing-item scan handlers ───────────────────────────────────────

        /// <summary>QuickAdd — silently increments stock by +1, no modal.</summary>
        private void HandleQuickAddExisting(InventoryItem item)
        {
            int newQty = _inventoryService.IncrementItemQuantity(item.Id, delta: 1);
            if (newQty >= 0)
            {
                item.Quantity = newQty;
                RefreshData();
                CenterBannerService.Success("Stock Updated", $"+1 added — {item.ProductName}  (stock: {newQty})");
                LookupStatusChanged?.Invoke($"+1 → {item.ProductName} (stock: {newQty})", false);
            }
            else
            {
                ToastService.Error($"Failed to update stock for '{item.ProductName}'.");
                LookupStatusChanged?.Invoke("Failed to update stock.", true);
            }
        }

        /// <summary>QuickUpdate — opens the full Edit modal pre-filled with item details.</summary>
        private void HandleQuickUpdateExisting(InventoryItem item)
        {
            LookupStatusChanged?.Invoke($"Edit: {item.ProductName}", false);
            EditItem(item);
        }

        /// <summary>ModalPrompt — shows the compact BarcodeActionDialog.</summary>
        private void HandleModalPrompt(InventoryItem item)
        {
            LookupStatusChanged?.Invoke($"Found: {item.ProductName}", false);

            var dialog = new BarcodeActionDialog(item);
            dialog.ActionChosen += (_, action) =>
            {
                CurrentDialog = null;
                LookupStatusChanged?.Invoke(string.Empty, false);

                switch (action)
                {
                    case BarcodeActionDialog.BarcodeDialogAction.AddStock:
                        HandleQuickAddExisting(item);
                        break;

                    case BarcodeActionDialog.BarcodeDialogAction.Edit:
                        HandleQuickUpdateExisting(item);
                        break;

                    // Cancel — do nothing
                }
            };
            CurrentDialog = dialog;
        }

        private void OpenQuickAddDialog(QuickAddPrefill prefill)
        {
            var dialog = new AddEditInventoryDialog(prefill);
            dialog.DialogClosed += (sender, saved) =>
            {
                CurrentDialog = null;
                LookupStatusChanged?.Invoke(string.Empty, false);
                if (!saved) return;
                if (sender is not AddEditInventoryDialog src) return;
                PersistNewItem(src);
            };
            CurrentDialog = dialog;
        }

        private void PersistNewItem(AddEditInventoryDialog src)
        {
            var newItem = new InventoryItem
            {
                Barcode      = src.Barcode,
                ProductName  = src.ProductName,
                CategoryName = src.CategoryName,
                Quantity     = src.Quantity,
                Cost         = src.Cost,
                Supplier     = src.Supplier,
                Price        = src.Price,
                ExpiryDate   = src.ExpiryDate,
                ImagePath    = src.ImagePath,
            };

            try
            {
                if (_inventoryService.AddItem(newItem))
                {
                    RefreshData();
                    CenterBannerService.Success("Item Added", $"'{newItem.ProductName}' saved to inventory.");
                }
                else
                {
                    ToastService.Error("Failed to add item.");
                }
            }
            catch (Exception ex)
            {
                ToastService.Error($"Add error: {ex.Message}");
            }
        }

        // ── Legacy shim (kept so any remaining callers still compile) ─────────
        [Obsolete("Use QuickAddByBarcodeAsync instead.")]
        public void AddItemWithBarcode(string barcode) =>
            _ = QuickAddByBarcodeAsync(barcode);

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    public class DelegateCommand : ICommand
    {
        private readonly Action _execute;
        private readonly Func<bool>? _canExecute;
        public DelegateCommand(Action execute, Func<bool>? canExecute = null)
        {
            _execute = execute ?? throw new ArgumentNullException(nameof(execute));
            _canExecute = canExecute;
        }
        public event EventHandler? CanExecuteChanged
        {
            add => CommandManager.RequerySuggested += value;
            remove => CommandManager.RequerySuggested -= value;
        }
        public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;
        public void Execute(object? parameter) => _execute();
    }

    public class DelegateCommand<T> : ICommand
    {
        private readonly Action<T> _execute;
        private readonly Predicate<T>? _canExecute;
        public DelegateCommand(Action<T> execute, Predicate<T>? canExecute = null)
        {
            _execute = execute ?? throw new ArgumentNullException(nameof(execute));
            _canExecute = canExecute;
        }
        public event EventHandler? CanExecuteChanged
        {
            add => CommandManager.RequerySuggested += value;
            remove => CommandManager.RequerySuggested -= value;
        }
        public bool CanExecute(object? parameter)
        {
            if (_canExecute == null) return true;
            if (parameter is T typed) return _canExecute(typed);
            return _canExecute(default!);
        }
        public void Execute(object? parameter)
        {
            if (parameter is T typed) _execute(typed);
            else _execute(default!);
        }
    }
}
