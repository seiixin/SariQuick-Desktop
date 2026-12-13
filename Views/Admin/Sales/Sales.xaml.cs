using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Data;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Series;
using SihyuPOSPayroll.Models;
using SihyuPOSPayroll.ViewModels;
using SihyuPOSPayroll.Services;
using SihyuPOSPayroll.Views.Dialogs;

namespace SihyuPOSPayroll.Views.Admin.Sales
{
    public partial class Sales : UserControl
    {
        private bool _analytics;
        private bool _printButtonWired;
        private SalesViewModel Vm => (SalesViewModel)DataContext;

        public Sales()
        {
            InitializeComponent();
            UpdateAnalyticsLabels();
            WirePrintButton();
            if (SummaryGrid.Columns.LastOrDefault() is DataGridTextColumn summaryAov)
                summaryAov.Binding = new Binding("Aov") { StringFormat = "₱{0:N2}" };
            if (AnalyticsGrid.Columns.LastOrDefault() is DataGridTextColumn analyticsAov)
                analyticsAov.Binding = new Binding("Aov") { StringFormat = "₱{0:N2}" };
            AddCostColumns(SummaryGrid);
            AddCostColumns(AnalyticsGrid);
            AddViewReceiptsColumn(SummaryGrid);
            AddViewReceiptsColumn(AnalyticsGrid);
            SummaryGrid.MinWidth = 880;
            AnalyticsGrid.MinWidth = 700;
            SummaryGrid.RowHeight = 54;
            AnalyticsGrid.RowHeight = 54;
            SummaryGrid.ColumnHeaderHeight = 48;
            AnalyticsGrid.ColumnHeaderHeight = 48;
            ScrollViewer.SetHorizontalScrollBarVisibility(SummaryGrid, ScrollBarVisibility.Auto);
            ScrollViewer.SetHorizontalScrollBarVisibility(AnalyticsGrid, ScrollBarVisibility.Auto);
            DataContext = new SalesViewModel();
            SummaryGrid.MouseDoubleClick += SummaryGrid_MouseDoubleClick;
            Vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(SalesViewModel.GrandTotal)
                    or nameof(SalesViewModel.TotalReceipts)
                    or nameof(SalesViewModel.Rows))
                    Dispatcher.BeginInvoke(RefreshDashboard);
            };
            Loaded += (_, _) =>
            {
                WirePrintButton();
                RefreshDashboard();
            };
        }

        private void WirePrintButton()
        {
            if (_printButtonWired) return;
            var printButton = FindVisualChildren<Button>(this)
                .FirstOrDefault(b => string.Equals(b.Content?.ToString(), "Print Summary", StringComparison.OrdinalIgnoreCase));
            if (printButton == null) return;

            printButton.Command = null;
            printButton.Click += PrintReport_Click;
            _printButtonWired = true;
        }

        private void SummaryTab_Click(object sender, MouseButtonEventArgs e) => SwitchTab(false);
        private void AnalyticsTab_Click(object sender, RoutedEventArgs e) => SwitchTab(true);
        private void AnalyticsTab_Click(object sender, MouseButtonEventArgs e) => SwitchTab(true);

        public void OpenAnalyticsTab() => SwitchTab(true);

        private void PrintReport_Click(object sender, RoutedEventArgs e)
        {
            var panel = SalesPageRoot;
            if (panel == null) return;

            var actionColumn = _analytics
                ? AnalyticsGrid.Columns.LastOrDefault(c => string.Equals(c.Header?.ToString(), "ACTION", StringComparison.OrdinalIgnoreCase))
                : SummaryGrid.Columns.LastOrDefault(c => string.Equals(c.Header?.ToString(), "ACTION", StringComparison.OrdinalIgnoreCase));
            var grid = _analytics ? AnalyticsGrid : SummaryGrid;
            var hiddenForPrint = HidePrintControls();

            try
            {
                // The action is useful on screen but has no place in a printed report.
                if (actionColumn != null) grid.Columns.Remove(actionColumn);

                var printDialog = new PrintDialog();
                if (printDialog.ShowDialog() == true)
                {
                    PrintFullSalesPage(printDialog, panel, _analytics ? "Sales Analytics" : "Sales Summary");
                }
            }
            finally
            {
                if (actionColumn != null && !grid.Columns.Contains(actionColumn))
                    grid.Columns.Add(actionColumn);
                foreach (var item in hiddenForPrint)
                    item.Element.Visibility = item.Visibility;
            }
        }

        private List<(UIElement Element, Visibility Visibility)> HidePrintControls()
        {
            var hidden = new List<(UIElement, Visibility)>();

            void Hide(UIElement? element)
            {
                if (element == null || element.Visibility == Visibility.Collapsed) return;
                hidden.Add((element, element.Visibility));
                element.Visibility = Visibility.Collapsed;
            }

            Hide(SummaryTab);
            Hide(AnalyticsTab);

            var printButton = FindVisualChildren<Button>(this)
                .Where(b => b.Content is string)
                .Where(b => b.Content.ToString() is "Generate" or "Export CSV" or "Print Summary")
                .ToList();
            foreach (var button in printButton) Hide(button);

            foreach (var searchBox in FindVisualChildren<TextBox>(this))
                Hide(searchBox);

            return hidden;
        }

        private static void PrintFullSalesPage(PrintDialog printDialog, FrameworkElement page, string title)
        {
            page.UpdateLayout();
            var width = Math.Max(page.ActualWidth, 900);
            page.Measure(new Size(width, double.PositiveInfinity));
            var height = Math.Max(page.DesiredSize.Height, page.ActualHeight);
            page.Arrange(new Rect(0, 0, width, height));
            page.UpdateLayout();

            var bitmapWidth = Math.Max(1, (int)Math.Ceiling(width * 144d / 96d));
            var bitmapHeight = Math.Max(1, (int)Math.Ceiling(height * 144d / 96d));
            var bitmap = new RenderTargetBitmap(bitmapWidth, bitmapHeight, 144, 144, PixelFormats.Pbgra32);
            bitmap.Render(page);
            bitmap.Freeze();

            var document = new FixedDocument();
            var pageWidth = printDialog.PrintableAreaWidth;
            var pageHeight = printDialog.PrintableAreaHeight;
            var margin = 24d;
            var targetWidth = Math.Max(1, pageWidth - margin * 2);
            var scale = targetWidth / (bitmap.PixelWidth * 96d / bitmap.DpiX);
            var sourcePageHeight = Math.Max(1, (pageHeight - margin * 2) / scale * bitmap.DpiY / 96d);
            var sourceY = 0;

            while (sourceY < bitmap.PixelHeight)
            {
                var sourceHeight = Math.Min((int)Math.Ceiling(sourcePageHeight), bitmap.PixelHeight - sourceY);
                var cropped = new CroppedBitmap(bitmap, new Int32Rect(0, sourceY, bitmap.PixelWidth, sourceHeight));
                cropped.Freeze();

                var fixedPage = new FixedPage { Width = pageWidth, Height = pageHeight };
                var image = new Image
                {
                    Source = cropped,
                    Width = targetWidth,
                    Height = sourceHeight * 96d / bitmap.DpiY * scale,
                    Stretch = Stretch.Fill
                };
                FixedPage.SetLeft(image, margin);
                FixedPage.SetTop(image, margin);
                fixedPage.Children.Add(image);

                var content = new PageContent();
                ((IAddChild)content).AddChild(fixedPage);
                document.Pages.Add(content);
                sourceY += sourceHeight;
            }

            document.DocumentPaginator.PageSize = new Size(pageWidth, pageHeight);
            printDialog.PrintDocument(document.DocumentPaginator, title);
        }

        private void UpdateAnalyticsLabels()
        {
            foreach (var textBlock in FindVisualChildren<TextBlock>(this))
            {
                if (textBlock.Text == "Payment Tender & Revenue Share")
                    textBlock.Text = "Recorded Revenue Coverage";
                else if (textBlock.Text == "Payment channel distribution from reconciled receipts.")
                    textBlock.Text = "Actual reconciled revenue in the active reporting scope.";
                else if (textBlock.Text == "Category Revenue Pareto Breakdown")
                    textBlock.Text = "Category Profit Pareto Breakdown";
                else if (textBlock.Text == "Gross sales contribution by merchandise category.")
                    textBlock.Text = "Gross profit contribution by merchandise category, based on inventory cost.";
            }
        }

        private static IEnumerable<T> FindVisualChildren<T>(DependencyObject root) where T : DependencyObject
        {
            if (root == null) yield break;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T match) yield return match;
                foreach (var descendant in FindVisualChildren<T>(child)) yield return descendant;
            }
        }

        private void SwitchTab(bool analytics)
        {
            _analytics = analytics;
            SummaryPanel.Visibility = analytics ? Visibility.Collapsed : Visibility.Visible;
            AnalyticsPanel.Visibility = analytics ? Visibility.Visible : Visibility.Collapsed;
            SummaryTab.Background = analytics ? Brushes.Transparent : Brush("#065F46");
            AnalyticsTab.Background = analytics ? Brush("#065F46") : Brushes.Transparent;
            SummaryTabText.Foreground = analytics ? Brush("#4B6358") : Brushes.White;
            AnalyticsTabText.Foreground = analytics ? Brushes.White : Brush("#4B6358");
            RefreshDashboard();
        }

        private void SummaryGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (FindVisualParent<DataGridRow>(e.OriginalSource as DependencyObject)?.DataContext is SalesRow row)
                OpenReceipt(row.Receipts.FirstOrDefault());
        }

        private void ViewReceipts_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is SalesRow row)
                ShowReceiptList(row);
        }

        private void AddViewReceiptsColumn(DataGrid grid)
        {
            var button = new FrameworkElementFactory(typeof(Button));
            button.SetValue(Button.ContentProperty, "View Receipts");
            button.SetValue(Button.WidthProperty, 150d);
            button.SetValue(Button.MinWidthProperty, 150d);
            button.SetValue(Button.HeightProperty, 38d);
            button.SetValue(Button.MinHeightProperty, 38d);
            button.SetValue(Button.PaddingProperty, new Thickness(10, 7, 10, 7));
            button.SetValue(Control.FontSizeProperty, 11d);
            button.SetValue(Control.FontWeightProperty, System.Windows.FontWeights.SemiBold);
            button.SetValue(Button.BackgroundProperty, Brush("#059669"));
            button.SetValue(Button.ForegroundProperty, Brushes.White);
            button.SetValue(Button.BorderBrushProperty, Brush("#047857"));
            button.SetValue(Button.BorderThicknessProperty, new Thickness(1));
            button.SetValue(Button.HorizontalContentAlignmentProperty, System.Windows.HorizontalAlignment.Center);
            button.SetValue(Button.TagProperty, new Binding());
            button.SetValue(Button.TemplateProperty, RoundedButtonTemplate(new Thickness(8)));
            button.AddHandler(Button.ClickEvent, new RoutedEventHandler(ViewReceipts_Click));
            var template = new DataTemplate { VisualTree = button };
            grid.Columns.Add(new DataGridTemplateColumn { Header = "ACTION", CellTemplate = template, Width = 180, MinWidth = 180 });
        }

        private static void AddCostColumns(DataGrid grid)
        {
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "COST / COGS",
                Binding = new Binding("CostAmount") { StringFormat = "₱{0:N2}" },
                Width = 125,
                MinWidth = 125
            });
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "GROSS PROFIT",
                Binding = new Binding("GrossProfit") { StringFormat = "₱{0:N2}" },
                Width = 135,
                MinWidth = 135
            });
        }

        private void ShowReceiptList(SalesRow row)
        {
            var dialog = new Window { Title = $"Receipts — {row.Period}", Width = 980, Height = 680, WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = Window.GetWindow(this), Background = Brush("#F8FAFC") };
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var header = new Border { Background = Brush("#F8FAFC"), BorderBrush = Brush("#E2E8F0"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(24, 16, 24, 16) };
            var title = new StackPanel();
            title.Children.Add(new TextBlock { Text = $"Individual POS Receipts — {row.Period}", FontSize = 19, FontWeight = System.Windows.FontWeights.Bold, Foreground = Brush("#0F172A") });
            title.Children.Add(new TextBlock { Text = $"Showing {row.ReceiptCount:N0} reconciled receipts ({row.StartDate:yyyy-MM-dd} to {row.EndDate:yyyy-MM-dd}). Click any row to expand ordered items.", FontSize = 11, Foreground = Brush("#64748B"), Margin = new Thickness(0, 4, 0, 0) });
            header.Child = title; Grid.SetRow(header, 0); root.Children.Add(header);

            var banner = new Grid { Background = Brush("#ECFDF5"), Margin = new Thickness(24, 0, 24, 0) };
            for (int i = 0; i < 3; i++) banner.ColumnDefinitions.Add(new ColumnDefinition());
            AddSummaryCell(banner, 0, "RECEIPTS ISSUED", row.ReceiptCount.ToString("N0"));
            AddSummaryCell(banner, 1, "PERIOD AOV", $"₱{row.Aov:N2}");
            AddSummaryCell(banner, 2, "RECONCILED PERIOD TOTAL", $"₱{row.TotalAmount:N2}");
            Grid.SetRow(banner, 1); root.Children.Add(banner);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(24, 16, 24, 12) };
            var list = new StackPanel();
            foreach (var receipt in row.Receipts) list.Children.Add(BuildReceiptAccordionRow(receipt));
            scroll.Content = list; Grid.SetRow(scroll, 2); root.Children.Add(scroll);

            var footer = new DockPanel { Background = Brush("#F8FAFC"), LastChildFill = false, Margin = new Thickness(24, 12, 24, 12) };
            footer.Children.Add(new TextBlock { Text = "All receipts are VAT-inclusive (12% Philippine VAT)", Foreground = Brush("#64748B"), FontSize = 11, VerticalAlignment = System.Windows.VerticalAlignment.Center });
            var close = new Button { Content = "Close", Width = 90, Padding = new Thickness(12, 6, 12, 6), Background = Brush("#059669"), Foreground = Brushes.White, BorderThickness = new Thickness(0), Cursor = Cursors.Hand };
            close.Template = RoundedButtonTemplate(new Thickness(8));
            close.Click += (_, _) => dialog.Close(); DockPanel.SetDock(close, Dock.Right); footer.Children.Add(close);
            Grid.SetRow(footer, 3); root.Children.Add(footer);
            dialog.Content = root; dialog.ShowDialog();
        }

        private void AddSummaryCell(Grid grid, int column, string label, string value)
        {
            var s = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };
            s.Children.Add(new TextBlock { Text = label, FontSize = 10, FontWeight = System.Windows.FontWeights.SemiBold, Foreground = Brush("#047857") });
            s.Children.Add(new TextBlock { Text = value, FontSize = 19, FontWeight = System.Windows.FontWeights.ExtraBold, Foreground = Brush("#064E3B"), Margin = new Thickness(0, 3, 0, 0) });
            Grid.SetColumn(s, column); grid.Children.Add(s);
        }

        private Border BuildReceiptAccordionRow(ReceiptsModel receipt)
        {
            var details = ReceiptsServices.GetDetailsByReceiptId(receipt.ReceiptId);
            var outer = new Border { Background = Brushes.White, BorderBrush = Brush("#E2E8F0"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 0, 8), Cursor = Cursors.Hand };
            var root = new StackPanel();
            var main = new Grid { Margin = new Thickness(12, 9, 12, 9) };
            for (int i = 0; i < 7; i++) main.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 6 ? GridLength.Auto : new GridLength(1, GridUnitType.Star) });
            var arrow = new TextBlock { Text = "›", FontSize = 24, Foreground = Brush("#64748B"), VerticalAlignment = System.Windows.VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            var id = new TextBlock { Text = $"OR-{receipt.ReceiptId:0000}", FontFamily = new FontFamily("Consolas"), FontWeight = System.Windows.FontWeights.Bold, Foreground = Brush("#0F172A"), VerticalAlignment = System.Windows.VerticalAlignment.Center };
            var idCell = new StackPanel { Orientation = Orientation.Horizontal }; idCell.Children.Add(arrow); idCell.Children.Add(id); Grid.SetColumn(idCell, 0); main.Children.Add(idCell);
            AddReceiptCell(main, 1, receipt.Date, "#475569");
            AddReceiptCell(main, 2, $"Order #{receipt.OrderId}", "#475569");
            AddReceiptCell(main, 3, receipt.TableNumber == null ? "—" : $"Table {receipt.TableNumber}", "#475569");
            AddReceiptCell(main, 4, details?.Lines.Sum(x => x.Quantity).ToString("N0") ?? "—", "#334155", true);
            AddReceiptCell(main, 5, $"₱{receipt.Amount:N2}", "#0F172A", true);
            var slip = new Button { Content = "Receipt Slip", Padding = new Thickness(9, 5, 9, 5), Background = Brush("#ECFDF5"), Foreground = Brush("#047857"), BorderBrush = Brush("#A7F3D0"), BorderThickness = new Thickness(1), Cursor = Cursors.Hand, FontSize = 11, FontWeight = System.Windows.FontWeights.Bold, Tag = receipt };
            slip.Template = RoundedButtonTemplate(new Thickness(7));
            slip.Click += ReceiptSlip_Click; Grid.SetColumn(slip, 6); main.Children.Add(slip);

            var detail = new Border { Visibility = Visibility.Collapsed, Background = Brush("#F0FDF4"), BorderBrush = Brush("#D1FAE5"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(18, 12, 18, 14) };
            var detailStack = new StackPanel();
            var lines = details?.Lines ?? new System.Collections.Generic.List<ReceiptLineModel>();
            var vatable = receipt.Amount / 1.12m; var vat = receipt.Amount - vatable;
            var detailHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            detailHeader.Children.Add(new TextBlock { Text = $"ORDERED ITEMS BREAKDOWN ({lines.Count} {(lines.Count == 1 ? "SKU" : "SKUs")} • {lines.Sum(x => x.Quantity):N0} total units)", FontSize = 11, FontWeight = System.Windows.FontWeights.Bold, Foreground = Brush("#047857") });
            var vatText = new TextBlock { Text = $"Vatable: ₱{vatable:N2} • 12% VAT: ₱{vat:N2}", FontSize = 11, Foreground = Brush("#64748B"), HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
            DockPanel.SetDock(vatText, Dock.Right); detailHeader.Children.Add(vatText); detailStack.Children.Add(detailHeader);
            var itemGrid = new Grid { SnapsToDevicePixels = true };
            Grid.SetIsSharedSizeScope(itemGrid, true);
            itemGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            itemGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star), SharedSizeGroup = "ReceiptProduct" });
            itemGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150), SharedSizeGroup = "ReceiptCategory" });
            itemGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60), SharedSizeGroup = "ReceiptQty" });
            itemGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110), SharedSizeGroup = "ReceiptUnitPrice" });
            itemGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120), SharedSizeGroup = "ReceiptSubtotal" });
            AddItemHeader(itemGrid, 0, "PRODUCT NAME"); AddItemHeader(itemGrid, 1, "CATEGORY"); AddItemHeader(itemGrid, 2, "QTY"); AddItemHeader(itemGrid, 3, "UNIT PRICE"); AddItemHeader(itemGrid, 4, "SUBTOTAL");
            int rowIndex = 1;
            foreach (var line in lines)
            {
                itemGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                AddItemCell(itemGrid, 0, rowIndex, line.ProductName ?? $"Product #{line.ProductId}", false, true);
                AddCategoryCell(itemGrid, 1, rowIndex, line.Category ?? "Uncategorized");
                AddItemCell(itemGrid, 2, rowIndex, line.Quantity.ToString("N0"), true);
                AddItemCell(itemGrid, 3, rowIndex, $"₱{line.UnitPrice:N2}", true);
                AddItemCell(itemGrid, 4, rowIndex++, $"₱{line.Subtotal:N2}", true);
            }
            detailStack.Children.Add(new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = itemGrid }); detail.Child = detailStack;
            root.Children.Add(main); root.Children.Add(detail); outer.Child = root;

            outer.PreviewMouseLeftButtonDown += (_, e) =>
            {
                if (FindVisualParent<Button>(e.OriginalSource as DependencyObject) != null) return;
                bool open = detail.Visibility != Visibility.Visible;
                detail.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                arrow.Text = open ? "⌄" : "›";
                outer.Background = open ? Brush("#F0FDF4") : Brushes.White;
                SetReceiptRowText(main, open);
                e.Handled = true;
            };
            outer.MouseEnter += (_, _) => { if (detail.Visibility != Visibility.Visible) outer.Background = Brush("#065F46"); SetReceiptRowText(main, true); };
            outer.MouseLeave += (_, _) => { if (detail.Visibility != Visibility.Visible) outer.Background = Brushes.White; SetReceiptRowText(main, detail.Visibility == Visibility.Visible); };
            return outer;
        }

        private static void AddReceiptCell(Grid grid, int column, string text, string color, bool center = false)
        {
            var b = new TextBlock { Text = text, Foreground = Brush(color), FontSize = 11, VerticalAlignment = System.Windows.VerticalAlignment.Center, TextAlignment = center ? TextAlignment.Center : TextAlignment.Left };
            Grid.SetColumn(b, column); grid.Children.Add(b);
        }
        private static void SetReceiptRowText(Grid grid, bool hover) { foreach (var child in grid.Children.OfType<TextBlock>()) child.Foreground = Brush(hover ? "#FFFFFF" : "#475569"); }
        private static void AddItemHeader(Grid grid, int column, string text)
        {
            var b = new TextBlock { Text = text, FontSize = 9, FontWeight = System.Windows.FontWeights.Bold, Foreground = Brush("#94A3B8"), Margin = new Thickness(0, 0, 0, 6) };
            Grid.SetColumn(b, column); grid.Children.Add(b);
        }
        private static void AddItemCell(Grid grid, int column, int row, string text, bool right, bool product = false)
        {
            var b = new TextBlock { Text = text, FontSize = 11, Foreground = Brush("#334155"), Margin = new Thickness(0, 4, 12, 4), TextAlignment = right ? TextAlignment.Right : TextAlignment.Left, TextWrapping = product ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = product ? TextTrimming.CharacterEllipsis : TextTrimming.None, ToolTip = product ? text : null, MaxHeight = product ? 36 : double.PositiveInfinity };
            Grid.SetColumn(b, column); Grid.SetRow(b, row); grid.Children.Add(b);
        }
        private static void AddCategoryCell(Grid grid, int column, int row, string category)
        {
            var tag = new Border { Background = Brushes.White, BorderBrush = Brush("#CBD5E1"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0, 2, 8, 2) };
            tag.Child = new TextBlock { Text = category, FontSize = 10, Foreground = Brush("#475569") };
            Grid.SetColumn(tag, column); Grid.SetRow(tag, row); grid.Children.Add(tag);
        }

        private void ReceiptSlip_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is ReceiptsModel receipt)
                OpenReceipt(receipt);
        }

        private void OpenReceipt(ReceiptsModel? receipt)
        {
            if (receipt == null) return;
            var details = ReceiptsServices.GetDetailsByReceiptId(receipt.ReceiptId);
            if (details == null)
            {
                MessageBox.Show("Receipt details are not available.", "Sales", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var dialog = new ReceiptInfoDialog(details) { Owner = Window.GetWindow(this) };
            dialog.ShowDialog();

            try
            {
                if (dialog.ExportChoice == ReceiptInfoDialog.ReceiptExportChoice.ExportPdf)
                    ReceiptsViewModel.ExportReceiptAsPdf(details);
                else if (dialog.ExportChoice == ReceiptInfoDialog.ReceiptExportChoice.ExportJpg)
                    ReceiptsViewModel.ExportReceiptAsJpg(details);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Receipt export failed:\n{ex.Message}", "Sales", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private static T? FindVisualParent<T>(DependencyObject? child) where T : DependencyObject
        {
            while (child != null)
            {
                if (child is T match) return match;
                child = System.Windows.Media.VisualTreeHelper.GetParent(child);
            }
            return null;
        }

        private void RefreshDashboard()
        {
            if (!IsLoaded || Vm == null) return;
            var rows = Vm.Rows.ToList();
            var receiptRows = rows.SelectMany(r => r.Receipts).ToList();
            var total = rows.Sum(r => r.TotalAmount);
            var receipts = rows.Sum(r => r.ReceiptCount);
            var cost = rows.Sum(r => r.CostAmount);
            var grossProfit = total - cost;
            var aov = receipts == 0 ? 0 : total / receipts;
            var peak = rows.OrderByDescending(r => r.TotalAmount).FirstOrDefault();

            TotalSalesText.Text = Money(total);
            TotalReceiptsText.Text = receipts.ToString("N0");
            AovText.Text = Money(aov);
            SalesPeriodMeta.Text = $"Across {rows.Count:N0} active periods • Cost {Money(cost)}";
            ReceiptsMeta.Text = rows.Count == 0 ? "No receipts in scope" : $"Avg. {receipts / (decimal)rows.Count:0.00} receipts per period";
            AovMeta.Text = $"{Money(total)} ÷ {receipts:N0} receipts";
            PeakSalesText.Text = Money(peak?.TotalAmount ?? 0);
            ProfitText.Text = Money(grossProfit);
            ProfitMeta.Text = total == 0 ? "No revenue data" : $"{grossProfit / total:P1} margin • Cost {Money(cost)}";
            PeakMeta.Text = peak == null ? "No sales data" : $"{peak.Period} • {peak.ReceiptCount} receipts";
            FooterReceipts.Text = $"Receipts: {receipts:N0}";
            FooterTotal.Text = $"Revenue: {Money(total)} • Cost: {Money(cost)} • Gross Profit: {Money(grossProfit)}";

            var mean = rows.Count == 0 ? 0 : rows.Average(r => r.TotalAmount);
            var latest = rows.OrderByDescending(r => r.EndDate).FirstOrDefault();
            TopPeriodText.Text = peak?.Period ?? "—";
            TopPeriodMeta.Text = peak == null ? "No revenue data" : Money(peak.TotalAmount) + " gross revenue";
            VarianceText.Text = mean == 0 || latest == null ? "+0.0%" : $"{(latest.TotalAmount - mean) / mean:+0.0%;-0.0%;0.0%}";
            var unitCounts = receiptRows.ToDictionary(r => r.ReceiptId, r => ReceiptsServices.GetDetailsByReceiptId(r.ReceiptId)?.Lines.Sum(x => x.Quantity) ?? 0);
            var totalUnits = unitCounts.Values.Sum();
            var peakReceiptRow = rows.OrderByDescending(r => r.ReceiptCount).ThenByDescending(r => r.TotalAmount).FirstOrDefault();
            var peakUnits = peakReceiptRow?.Receipts.Sum(r => unitCounts.TryGetValue(r.ReceiptId, out var units) ? units : 0) ?? 0;
            PeakReceiptsText.Text = peakReceiptRow == null ? "0 rcpts" : $"{peakReceiptRow.ReceiptCount:N0} rcpts • {(peakReceiptRow.ReceiptCount == 0 ? 0 : peakUnits / (decimal)peakReceiptRow.ReceiptCount):0.0} items";
            var weekdaySales = receiptRows.Where(r => DateTime.TryParse(r.Date, out var date) && date.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday).Sum(SalesValue);
            var weekendSales = receiptRows.Where(r => DateTime.TryParse(r.Date, out var date) && date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday).Sum(SalesValue);
            DaySplitText.Text = $"₱{weekdaySales:N0} / ₱{weekendSales:N0}";
            SampleBadge.Text = $"n = {rows.Count} periods • {receipts:N0} receipts";
            MedianText.Text = Money(Median(rows.Select(r => r.TotalAmount)));
            var std = StdDev(rows.Select(r => r.TotalAmount));
            StdDevText.Text = Money(std);
            SpreadText.Text = Money(rows.Count == 0 ? 0 : rows.Max(r => r.TotalAmount) - rows.Min(r => r.TotalAmount));
            ParetoText.Text = rows.Count == 0 ? "0.0%" : $"{rows.OrderByDescending(r => r.TotalAmount).Take(Math.Max(1, (int)Math.Ceiling(rows.Count * .2))).Sum(r => r.TotalAmount) / Math.Max(1, total) * 100:0.0}%";
            BasketText.Text = $"{(receipts == 0 ? 0 : (decimal)totalUnits / receipts):0.00} items / receipt";
            var vat = total - total / 1.12m;
            VatableText.Text = Money(total / 1.12m);
            VatMeta.Text = $"12% VAT: {Money(vat)}";

            BuildSummaryPlot(rows);
            BuildAnalyticsPlots(rows);
        }

        private static decimal SalesValue(Models.ReceiptsModel receipt)
            => receipt.OrderTotal > 0m ? receipt.OrderTotal : receipt.Amount;

        private void BuildSummaryPlot(IReadOnlyList<SalesRow> rows)
        {
            var ordered = rows.OrderBy(r => r.StartDate).ToList();
            SummaryTrendPlot.Model = LineModel(ordered, r => r.TotalAmount, "Gross Sales (₱)", OxyColor.FromRgb(0x05, 0x96, 0x69));
        }

        private void BuildAnalyticsPlots(IReadOnlyList<SalesRow> rows)
        {
            var ordered = rows.OrderBy(r => r.StartDate).ToList();
            SalesVolumePlot.Model = LineModel(ordered, r => r.TotalAmount, "Gross Sales (₱)", OxyColor.FromRgb(0x05, 0x96, 0x69));
            AovPlot.Model = LineModel(ordered, r => r.ReceiptCount == 0 ? 0 : r.TotalAmount / r.ReceiptCount, "AOV (₱)", OxyColor.FromRgb(0x02, 0x84, 0xC7));
            PaymentPlot.Model = Bars(new[] { "Recorded revenue" }, new[] { (double)ordered.Sum(r => r.TotalAmount) }, "Revenue (₱)", OxyColor.FromRgb(0x05, 0x96, 0x69));
            DayPlot.Model = Bars(new[] { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" }, DayTotals(rows), "Gross Sales (₱)", OxyColor.FromRgb(0xD9, 0x77, 0x06));
            ShiftPlot.Model = Bars(new[] { "Morning", "Afternoon", "Evening" }, ShiftTotals(ordered), "Revenue (₱)", OxyColor.FromRgb(0x7C, 0x3A, 0xED));
            var categories = ordered.SelectMany(r => r.ReceiptDetails.SelectMany(d => d.Lines.Select(l => new { Category = string.IsNullOrWhiteSpace(l.Category) ? "Uncategorized" : l.Category!, Profit = l.Subtotal - l.CostTotal })))
                .GroupBy(x => x.Category).Select(g => new { Category = g.Key, Profit = g.Sum(x => x.Profit) })
                .OrderByDescending(x => x.Profit).Take(8).Reverse().ToList();
            CategoryPlot.Model = Bars(categories.Select(x => x.Category).ToArray(), categories.Select(x => (double)x.Profit).ToArray(), "Gross Profit (₱)", OxyColor.FromRgb(0xE1, 0x1D, 0x48));
        }

        private static PlotModel LineModel(IReadOnlyList<SalesRow> rows, Func<SalesRow, decimal> value, string title, OxyColor color)
        {
            var model = BaseModel();
            model.Padding = new OxyThickness(8, 8, 8, 42);
            var axis = new CategoryAxis { Position = AxisPosition.Bottom, Angle = rows.Count > 8 ? 45 : 0, GapWidth = 0.2, IsPanEnabled = true, IsZoomEnabled = true };
            var labelStep = rows.Count > 12 ? (int)Math.Ceiling(rows.Count / 10d) : 1;
            for (var i = 0; i < rows.Count; i++) axis.Labels.Add(i % labelStep == 0 ? rows[i].Period : string.Empty);
            model.Axes.Add(axis);
            model.Axes.Add(new LinearAxis { Position = AxisPosition.Left, Title = title, Minimum = 0, MajorGridlineStyle = LineStyle.Solid, MinorGridlineStyle = LineStyle.None });
            var series = new LineSeries { Title = title, Color = color, StrokeThickness = 3, MarkerType = MarkerType.Circle, MarkerSize = 4, MarkerFill = color };
            for (var i = 0; i < rows.Count; i++) series.Points.Add(new DataPoint(i, (double)value(rows[i])));
            model.Series.Add(series);
            return model;
        }

        private static PlotModel Bars(IReadOnlyList<string> labels, IReadOnlyList<double> values, string title, OxyColor color)
        {
            var model = BaseModel();
            var axis = new CategoryAxis { Position = AxisPosition.Left, GapWidth = 0.35 };
            foreach (var label in labels) axis.Labels.Add(label);
            model.Axes.Add(axis);
            model.Axes.Add(new LinearAxis { Position = AxisPosition.Bottom, Title = title, Minimum = 0, MajorGridlineStyle = LineStyle.Solid, MinorGridlineStyle = LineStyle.None });
            var series = new BarSeries { Title = title, FillColor = color };
            foreach (var value in values) series.Items.Add(new BarItem(value));
            model.Series.Add(series);
            return model;
        }

        private static PlotModel BaseModel() => new() { Background = OxyColors.Transparent, PlotAreaBorderColor = OxyColors.Transparent, TextColor = OxyColor.FromRgb(0x6B, 0x72, 0x80), Padding = new OxyThickness(4), IsLegendVisible = true };
        private static double[] DayTotals(IEnumerable<SalesRow> rows) => Enumerable.Range(0, 7).Select(day => (double)rows.Where(r => (int)r.StartDate.DayOfWeek == (day + 1) % 7).Sum(r => r.TotalAmount)).ToArray();

        private static double[] ShiftTotals(IEnumerable<SalesRow> rows)
        {
            var receipts = rows.SelectMany(r => r.ReceiptDetails);
            return new[]
            {
                (double)receipts.Where(d => DateTime.TryParse(d.Header.Date, out var date) && date.Hour < 12).Sum(d => d.GrandTotal),
                (double)receipts.Where(d => DateTime.TryParse(d.Header.Date, out var date) && date.Hour >= 12 && date.Hour < 18).Sum(d => d.GrandTotal),
                (double)receipts.Where(d => DateTime.TryParse(d.Header.Date, out var date) && date.Hour >= 18).Sum(d => d.GrandTotal)
            };
        }
        private static decimal Median(IEnumerable<decimal> values) { var a = values.OrderBy(x => x).ToArray(); return a.Length == 0 ? 0 : a.Length % 2 == 1 ? a[a.Length / 2] : (a[a.Length / 2 - 1] + a[a.Length / 2]) / 2; }
        private static decimal StdDev(IEnumerable<decimal> values) { var a = values.ToArray(); if (a.Length == 0) return 0; var mean = a.Average(); return (decimal)Math.Sqrt((double)a.Select(x => (x - mean) * (x - mean)).Average()); }
        private static ControlTemplate RoundedButtonTemplate(Thickness padding)
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            border.SetValue(Border.PaddingProperty, padding);
            border.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
            border.SetBinding(Border.BorderBrushProperty, new Binding("BorderBrush") { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
            border.SetBinding(Border.BorderThicknessProperty, new Binding("BorderThickness") { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
            var content = new FrameworkElementFactory(typeof(TextBlock));
            content.SetValue(TextBlock.TextAlignmentProperty, TextAlignment.Center);
            content.SetValue(TextBlock.TextWrappingProperty, TextWrapping.NoWrap);
            content.SetBinding(TextBlock.TextProperty, new Binding("Content") { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
            content.SetBinding(TextBlock.ForegroundProperty, new Binding("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
            border.AppendChild(content); template.VisualTree = border; return template;
        }
        private static SolidColorBrush Brush(string hex) => new((Color)ColorConverter.ConvertFromString(hex));
        private static string Money(decimal value) => $"₱{value:N2}";
    }
}
