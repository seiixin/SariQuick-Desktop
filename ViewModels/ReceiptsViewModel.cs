﻿﻿﻿using SihyuPOSPayroll.Helpers;
using SihyuPOSPayroll.Models;
using SihyuPOSPayroll.Services;
using SihyuPOSPayroll.Views.Dialogs;
using Microsoft.Win32;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SihyuPOSPayroll.ViewModels
{
    public class ReceiptsViewModel : INotifyPropertyChanged
    {
        // ----------- Bindable state -----------
        private string? _searchText;
        public string? SearchText
        {
            get => _searchText;
            set
            {
                if (Set(ref _searchText, value))
                {
                    // live search (optional)
                    LoadReceipts(_searchText);
                }
            }
        }

        private ReceiptsModel? _selected;
        public ReceiptsModel? Selected
        {
            get => _selected;
            set => Set(ref _selected, value);
        }

        private string _periodFilter = "All time";
        public string PeriodFilter
        {
            get => _periodFilter;
            set { if (Set(ref _periodFilter, value)) LoadReceipts(); }
        }

        private string _monthFilter = "All months";
        public string MonthFilter
        {
            get => _monthFilter;
            set { if (Set(ref _monthFilter, value)) LoadReceipts(); }
        }

        public ObservableCollection<string> PeriodOptions { get; } = new(new[]
        {
            "All time", "Today", "Last 15 days", "Last 30 days", "Last month", "This month"
        });
        public ObservableCollection<string> MonthOptions { get; } = new();

        public ObservableCollection<ReceiptsModel> Receipts { get; } = new();

        // ----------- Commands -----------
        public ICommand RefreshCommand { get; }
        public ICommand SearchCommand { get; }
        public ICommand ClearSearchCommand { get; }
        public ICommand AddCommand { get; }
        public ICommand EditCommand { get; }
        public ICommand VoidCommand { get; }
        public ICommand PrintCommand { get; }
        public ICommand RenameStoreCommand { get; }

        // ----------- Ctor -----------
        public ReceiptsViewModel()
        {
            RefreshCommand = new RelayCommand(_ => LoadReceipts());
            SearchCommand = new RelayCommand(_ => LoadReceipts(SearchText));
            ClearSearchCommand = new RelayCommand(_ => { SearchText = string.Empty; LoadReceipts(); });

            AddCommand = new RelayCommand(_ => AddReceipt(), _ => true);
            EditCommand = new RelayCommand(_ => EditReceipt(), _ => Selected != null);
            VoidCommand = new RelayCommand(p => VoidReceipt(p),
                p => ReceiptsServices.CanManageReceipts() && p is ReceiptsModel receipt && !receipt.IsVoided);

            // IMPORTANT: PrintCommand now accepts parameter
            PrintCommand = new RelayCommand(p => PrintReceipt(p));

            RenameStoreCommand = new RelayCommand(_ => RenameStore());

            MonthOptions.Add("All months");
            var month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            for (var i = 0; i < 24; i++) MonthOptions.Add(month.AddMonths(-i).ToString("MMMM yyyy"));

            LoadReceipts();
        }

        // ----------- Store rename -----------
        private void RenameStore()
        {
            var dialog = new Views.Dialogs.RenameStoreDialog(SettingsService.Instance.StoreName);
            var main = System.Windows.Application.Current.MainWindow;
            if (main != null && main.IsLoaded && main.IsVisible)
                dialog.Owner = main;

            if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.NewName))
            {
                try
                {
                    SettingsService.Instance.SaveStoreName(dialog.NewName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Failed to save store name.\n{ex.Message}", "Rename Store",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        // ----------- Data ops -----------
        public void LoadReceipts(string? term = null)
        {
            try
            {
                // Non-fatal bulk sync so Paid orders have receipts
                try { ReceiptsServices.EnsureAllForPaidOrders(); } catch { /* ignore */ }

                GetDateRange(out var from, out var toExclusive);
                var data = ReceiptsServices.GetAllReceipts(term, null, from, toExclusive, includeVoided: true);
                Receipts.Clear();
                foreach (var r in data)
                {
                    r.Details = ReceiptsServices.GetDetailsByReceiptId(r.ReceiptId);
                    Receipts.Add(r);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to load receipts.\n{ex.Message}", "Receipts",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void AddReceipt()
        {
            try
            {
                // Stub: replace with your editor dialog
                var newModel = new ReceiptsModel
                {
                    OrderId = 0,
                    Amount = 0m
                };

                var newId = ReceiptsServices.Create(newModel);
                var created = ReceiptsServices.GetById(newId);
                if (created != null) Receipts.Insert(0, created);
                Selected = created;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to create receipt.\n{ex.Message}", "Receipts",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void EditReceipt()
        {
            if (Selected == null) return;

            try
            {
                ReceiptsServices.Update(Selected);

                var updated = ReceiptsServices.GetById(Selected.ReceiptId);
                if (updated != null)
                {
                    var idx = Receipts.ToList().FindIndex(r => r.ReceiptId == updated.ReceiptId);
                    if (idx >= 0) Receipts[idx] = updated;
                    Selected = updated;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to update receipt.\n{ex.Message}", "Receipts",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void VoidReceipt(object? parameter = null)
        {
            if (!ReceiptsServices.CanManageReceipts())
            {
                MessageBox.Show("Your role does not have Receipts access.", "Access Denied",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var target = parameter as ReceiptsModel ?? Selected;
            if (target == null || target.IsVoided) return;

            var dialog = new Views.Dialogs.VoidReceiptDialog();
            var owner = FindDialogOwner(dialog);
            if (ShowDialogDimmed(dialog, owner) != true) return;

            try
            {
                ReceiptsServices.VoidOrRefund(target.ReceiptId, dialog.Reason);
                LoadReceipts(SearchText);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to void/refund receipt.\n{ex.Message}", "Receipts",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Finds a usable owner without ever assigning a window as its own owner.
        /// MainWindow is not always the active host while dialogs are being opened.
        /// </summary>
        private static Window? FindDialogOwner(Window dialog)
        {
            var windows = System.Windows.Application.Current?.Windows
                .OfType<Window>()
                .Where(w => !ReferenceEquals(w, dialog) && w.IsLoaded && w.IsVisible)
                .ToList();

            if (windows == null || windows.Count == 0)
                return null;

            return windows.FirstOrDefault(w => w.IsActive)
                ?? windows.FirstOrDefault(w => ReferenceEquals(w, System.Windows.Application.Current?.MainWindow))
                ?? windows[0];
        }

        /// <summary>
        /// Shows a modal receipt dialog while dimming the full owner window so the
        /// receipt slip or void form remains the visual focus.
        /// </summary>
        private static bool? ShowDialogDimmed(Window dialog, Window? owner)
        {
            if (owner != null)
                dialog.Owner = owner;

            var previousOpacity = owner?.Opacity ?? 1.0;
            if (owner != null)
                owner.Opacity = 0.45;

            try
            {
                return dialog.ShowDialog();
            }
            finally
            {
                if (owner != null)
                    owner.Opacity = previousOpacity;
            }
        }

        private void GetDateRange(out DateTime? from, out DateTime? toExclusive)
        {
            from = null;
            toExclusive = null;
            var today = DateTime.Today;

            if (!string.Equals(MonthFilter, "All months", StringComparison.OrdinalIgnoreCase) &&
                DateTime.TryParseExact(MonthFilter, "MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var selectedMonth))
            {
                from = new DateTime(selectedMonth.Year, selectedMonth.Month, 1);
                toExclusive = from.Value.AddMonths(1);
                return;
            }

            switch (PeriodFilter)
            {
                case "Today": from = today; toExclusive = today.AddDays(1); break;
                case "Last 15 days": from = today.AddDays(-14); toExclusive = today.AddDays(1); break;
                case "Last 30 days": from = today.AddDays(-29); toExclusive = today.AddDays(1); break;
                case "Last month":
                    from = new DateTime(today.Year, today.Month, 1).AddMonths(-1);
                    toExclusive = new DateTime(today.Year, today.Month, 1);
                    break;
                case "This month":
                    from = new DateTime(today.Year, today.Month, 1);
                    toExclusive = from.Value.AddMonths(1);
                    break;
            }
        }

        // ----------- Print / Export flow -----------
        // Accepts CommandParameter:
        //  - int receiptId
        //  - ReceiptsModel row
        //  - or falls back to Selected
        private void PrintReceipt(object? parameter)
        {
            try
            {
                int receiptId = 0;

                if (parameter is int idParam) receiptId = idParam;
                else if (parameter is ReceiptsModel row) receiptId = row.ReceiptId;
                else if (Selected != null) receiptId = Selected.ReceiptId;

                if (receiptId <= 0)
                {
                    MessageBox.Show("Select a receipt to print.", "Print",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                // Always fetch fresh details (avoids stale data after sync)
                var details = ReceiptsServices.GetDetailsByReceiptId(receiptId);
                if (details == null)
                {
                    MessageBox.Show("Receipt details not found.", "Print",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                // Show themed receipt info dialog
                var dialog = new ReceiptInfoDialog(details);
                var owner = FindDialogOwner(dialog);
                ShowDialogDimmed(dialog, owner);

                if (dialog.ExportChoice == ReceiptInfoDialog.ReceiptExportChoice.ExportPdf)
                {
                    ExportReceiptAsPdf(details);
                }
                else if (dialog.ExportChoice == ReceiptInfoDialog.ReceiptExportChoice.ExportJpg)
                {
                    ExportReceiptAsJpg(details);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Print failed:\n{ex.Message}", "Print",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        public static void ExportReceiptAsPdf(ReceiptDetailsModel d)
        {
            // Strategy: start with a generous height estimate from the visual,
            // then ask the paginator how many pages it actually needs.
            // If it spills to page 2, keep growing until it fits on one page.
            const double docUsableWidth = 260 - 12 - 12; // PageWidth 260 − padding 12×2
            var visual = (FrameworkElement)BuildReceiptVisual(d);
            visual.Measure(new Size(docUsableWidth, double.PositiveInfinity));
            double estimate = Math.Ceiling(visual.DesiredSize.Height * 1.15) + 32;

            FlowDocument doc = BuildReceiptDocument(d, estimate);

            // Grow height until everything fits on a single page.
            // Each iteration adds 60px and rebuilds — converges in 1–3 iterations.
            for (int attempt = 0; attempt < 10; attempt++)
            {
                var paginator = ((IDocumentPaginatorSource)doc).DocumentPaginator;
                paginator.PageSize = new Size(doc.PageWidth, doc.PageHeight);
                if (paginator.PageCount <= 1) break;
                estimate += 60;
                doc = BuildReceiptDocument(d, estimate);
            }

            var dlg = new PrintDialog();
            if (dlg.ShowDialog() == true)
            {
                dlg.PrintDocument(((IDocumentPaginatorSource)doc).DocumentPaginator,
                    $"Receipt #{d.Header.ReceiptId}");
            }
        }

        public static void ExportReceiptAsJpg(ReceiptDetailsModel d)
        {
            var visual = (FrameworkElement)BuildReceiptVisual(d);

            // Measure to actual content height
            double width = ReceiptWidth;
            visual.Measure(new Size(width, double.PositiveInfinity));
            double height = visual.DesiredSize.Height + 4;
            visual.Arrange(new Rect(0, 0, width, height));
            visual.UpdateLayout();

            var rtb = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);

            var encoder = new JpegBitmapEncoder { QualityLevel = 92 };
            encoder.Frames.Add(BitmapFrame.Create(rtb));

            var sfd = new SaveFileDialog
            {
                Title = "Save Receipt as JPG",
                Filter = "JPEG Image (*.jpg)|*.jpg",
                FileName = $"receipt_{d.Header.ReceiptId}.jpg"
            };

            if (sfd.ShowDialog() == true)
            {
                using var fs = new FileStream(sfd.FileName, FileMode.Create, FileAccess.Write);
                encoder.Save(fs);
                MessageBox.Show("JPG saved successfully.", "Export",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        // ----------- Builders (Visual + FlowDocument) -----------
        // Slim thermal receipt — 58 mm equivalent, monospaced layout

        private const double ReceiptWidth   = 310;
        private const double ReceiptPadding = 16;

        // Store name is read live from SettingsService so it reflects any rename.
        private static string StoreName => SettingsService.Instance.StoreName;

        /// <summary>Builds a slim thermal-style WPF visual for JPG export.</summary>
        private static FrameworkElement BuildReceiptVisual(ReceiptDetailsModel d)
        {
            var h    = d.Header;
            var font = new FontFamily("Courier New");

            var root = new StackPanel
            {
                Background = Brushes.White,
                Width      = ReceiptWidth
            };

            void AddText(string text, double size = 10.5,
                         FontWeight? weight = null,
                         TextAlignment align = TextAlignment.Left,
                         double topMargin = 0,
                         Brush? color = null)
            {
                root.Children.Add(new TextBlock
                {
                    Text          = text,
                    FontFamily    = font,
                    FontSize      = size,
                    FontWeight    = weight ?? FontWeights.Normal,
                    TextAlignment = align,
                    Foreground    = color ?? Brushes.Black,
                    Margin        = new Thickness(ReceiptPadding, topMargin, ReceiptPadding, 0),
                    TextWrapping  = TextWrapping.Wrap
                });
            }

            void AddRule(double topMargin = 4) =>
                root.Children.Add(new Border
                {
                    Height     = 1,
                    Background = Brushes.Black,
                    Margin     = new Thickness(ReceiptPadding, topMargin, ReceiptPadding, 0)
                });

            // ── Header ──
            AddText(StoreName, 16, FontWeights.Bold, TextAlignment.Center, 14);
            AddText(h.IsVoided ? "VOID / REFUND" : "Official Receipt", 10, FontWeights.Bold,
                TextAlignment.Center, 2, h.IsVoided ? Brushes.DarkRed : Brushes.Gray);
            AddRule(8);

            // ── Meta ──
            var metaGrid = new Grid { Margin = new Thickness(ReceiptPadding, 6, ReceiptPadding, 0) };
            metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            void MetaRow(string label, string value, int rowIdx)
            {
                metaGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var lbl = new TextBlock { Text = label, FontFamily = font, FontSize = 10, Foreground = Brushes.Gray, Margin = new Thickness(0, 1, 8, 1) };
                var val = new TextBlock { Text = value, FontFamily = font, FontSize = 10, TextAlignment = TextAlignment.Right, Margin = new Thickness(0, 1, 0, 1) };
                Grid.SetRow(lbl, rowIdx); Grid.SetColumn(lbl, 0); metaGrid.Children.Add(lbl);
                Grid.SetRow(val, rowIdx); Grid.SetColumn(val, 1); metaGrid.Children.Add(val);
            }
            MetaRow("Receipt #:", $"{h.ReceiptId}", 0);
            MetaRow("Order #:",   $"{h.OrderId}",   1);
            MetaRow("Date:",       string.IsNullOrWhiteSpace(h.Date) ? "—" : h.Date, 2);
            MetaRow("Payment:",    h.PaymentMethod == "Credit" ? "UTANG / CREDIT" : h.PaymentMethod, 3);
            root.Children.Add(metaGrid);
            if (h.PaymentMethod == "Credit")
            {
                AddText("UTANG / CREDIT", 12, FontWeights.Bold, TextAlignment.Center, 5, Brushes.DarkRed);
                if (!string.IsNullOrWhiteSpace(h.PaymentRemarks))
                    AddText(h.PaymentRemarks, 9, null, TextAlignment.Center, 2, Brushes.Gray);
            }
            AddRule(6);

            // ── Column headers ──
            var hdrGrid = new Grid { Margin = new Thickness(ReceiptPadding, 5, ReceiptPadding, 0) };
            hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
            hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });

            TextBlock HdrCell(string t, int col, TextAlignment a = TextAlignment.Left)
            {
                var tb = new TextBlock { Text = t, FontFamily = font, FontSize = 9.5, FontWeight = FontWeights.Bold, TextAlignment = a, Foreground = Brushes.DimGray };
                Grid.SetColumn(tb, col); return tb;
            }
            hdrGrid.Children.Add(HdrCell("ITEM",   0));
            hdrGrid.Children.Add(HdrCell("QTY",    1, TextAlignment.Center));
            hdrGrid.Children.Add(HdrCell("AMOUNT", 2, TextAlignment.Right));
            root.Children.Add(hdrGrid);
            AddRule(3);

            // ── Line items ──
            foreach (var line in d.Lines)
            {
                var name = !string.IsNullOrWhiteSpace(line.ProductName)
                    ? line.ProductName
                    : $"Item #{line.ProductId}";

                var rowGrid = new Grid { Margin = new Thickness(ReceiptPadding, 5, ReceiptPadding, 0) };
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });

                var namePanel = new StackPanel();
                namePanel.Children.Add(new TextBlock
                {
                    Text = name, FontFamily = font, FontSize = 10.5,
                    TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Black
                });
                namePanel.Children.Add(new TextBlock
                {
                    Text = $"  @ {line.UnitPrice:N2}", FontFamily = font,
                    FontSize = 9, Foreground = Brushes.Gray
                });

                var qtyTb = new TextBlock
                {
                    Text = $"{line.Quantity}", FontFamily = font, FontSize = 10.5,
                    TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Top
                };
                var subTb = new TextBlock
                {
                    Text = $"{line.Subtotal:N2}", FontFamily = font, FontSize = 10.5,
                    TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Top
                };

                Grid.SetColumn(namePanel, 0);
                Grid.SetColumn(qtyTb, 1);
                Grid.SetColumn(subTb, 2);
                rowGrid.Children.Add(namePanel);
                rowGrid.Children.Add(qtyTb);
                rowGrid.Children.Add(subTb);
                root.Children.Add(rowGrid);
            }
            AddRule(6);

            // ── Totals ──
            var totGrid = new Grid { Margin = new Thickness(ReceiptPadding, 5, ReceiptPadding, 0) };
            totGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            totGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            totGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            totGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            if (h.PaymentMethod == "Credit")
                totGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            void TotRow(string lbl, string val, int rowIdx, bool bold)
            {
                var fw = bold ? FontWeights.Bold : FontWeights.Normal;
                var fs = bold ? 12.0 : 10.5;
                var l = new TextBlock { Text = lbl, FontFamily = font, FontSize = fs, FontWeight = fw, Margin = new Thickness(0, 1, 8, 1) };
                var v = new TextBlock { Text = val, FontFamily = font, FontSize = fs, FontWeight = fw, TextAlignment = TextAlignment.Right, MinWidth = 64 };
                Grid.SetRow(l, rowIdx); Grid.SetColumn(l, 0); totGrid.Children.Add(l);
                Grid.SetRow(v, rowIdx); Grid.SetColumn(v, 1); totGrid.Children.Add(v);
            }
            TotRow("TOTAL",       $"{d.GrandTotal:N2}", 0, true);
            TotRow("Amount Paid", $"{h.Amount:N2}",     1, false);
            if (h.PaymentMethod == "Credit")
                TotRow("BALANCE DUE", $"{h.Balance:N2}", 2, true);
            root.Children.Add(totGrid);
            AddRule(6);

            // ── Footer ──
            AddText("Thank you for your purchase!", 9.5, null, TextAlignment.Center, 8, Brushes.Gray);
            AddText("Please come again.", 9.5, null, TextAlignment.Center, 3, Brushes.Gray);
            AddText("", 8, null, TextAlignment.Center, 12); // bottom padding

            return root;
        }

        /// <summary>Builds a slim thermal-style FlowDocument for PDF/print output.</summary>
        private static FlowDocument BuildReceiptDocument(ReceiptDetailsModel d, double pageHeight = 4000)
        {
            var h    = d.Header;
            var font = new FontFamily("Courier New");

            var fd = new FlowDocument
            {
                FontFamily    = font,
                FontSize      = 10,
                PageWidth     = 260,
                PageHeight    = pageHeight,    // caller passes measured content height
                PagePadding   = new Thickness(12, 28, 12, 28),
                ColumnWidth   = double.PositiveInfinity,
                TextAlignment = TextAlignment.Left
            };

            Paragraph Para(string text, double size = 10,
                            TextAlignment align = TextAlignment.Left,
                            bool bold = false, double spaceAfter = 0,
                            Brush? fg = null)
            {
                Inline inline = bold ? (Inline)new Bold(new Run(text)) : new Run(text);
                if (fg != null) inline.Foreground = fg;
                return new Paragraph(inline)
                {
                    FontSize      = size,
                    TextAlignment = align,
                    Margin        = new Thickness(0, 0, 0, spaceAfter),
                    LineHeight    = size * 1.35
                };
            }

            string Dashes() => new string('-', 30);

            // ── Header ──
            fd.Blocks.Add(Para(StoreName, 14, TextAlignment.Center, bold: true));
            fd.Blocks.Add(Para("Official Receipt", 9, TextAlignment.Center, fg: Brushes.Gray, spaceAfter: 3));
            fd.Blocks.Add(Para(Dashes(), 8, TextAlignment.Center, fg: Brushes.Gray, spaceAfter: 4));

            // ── Meta ──
            fd.Blocks.Add(Para($"Receipt # : {h.ReceiptId}", 9.5));
            fd.Blocks.Add(Para($"Order #   : {h.OrderId}",   9.5));
            fd.Blocks.Add(Para($"Date      : {(string.IsNullOrWhiteSpace(h.Date) ? "—" : h.Date)}", 9.5, spaceAfter: 3));
            fd.Blocks.Add(Para($"Payment   : {(h.PaymentMethod == "Credit" ? "UTANG / CREDIT" : h.PaymentMethod)}", 9.5,
                spaceAfter: h.PaymentMethod == "Credit" ? 0 : 3));
            if (h.PaymentMethod == "Credit")
            {
                fd.Blocks.Add(Para("UTANG / CREDIT", 11, TextAlignment.Center, bold: true,
                    spaceAfter: 1, fg: Brushes.DarkRed));
                if (!string.IsNullOrWhiteSpace(h.PaymentRemarks))
                    fd.Blocks.Add(Para(h.PaymentRemarks, 8.5, TextAlignment.Center,
                        spaceAfter: 3, fg: Brushes.Gray));
            }
            fd.Blocks.Add(Para(Dashes(), 8, TextAlignment.Center, fg: Brushes.Gray, spaceAfter: 4));

            // ── Items table ──
            // Items table — columns sum to 236px (= PageWidth 260 − padding 12×2)
            var tbl = new Table { CellSpacing = 0, FontFamily = font, FontSize = 9.5 };
            tbl.Columns.Add(new TableColumn { Width = new GridLength(118) }); // ITEM
            tbl.Columns.Add(new TableColumn { Width = new GridLength(24) });  // QTY
            tbl.Columns.Add(new TableColumn { Width = new GridLength(46) });  // UNIT
            tbl.Columns.Add(new TableColumn { Width = new GridLength(48) });  // TOTAL
            tbl.RowGroups.Add(new TableRowGroup());

            TableCell TC(string text, bool bold = false,
                         TextAlignment align = TextAlignment.Left,
                         bool bottomBorder = false)
            {
                Inline run = bold ? (Inline)new Bold(new Run(text)) : new Run(text);
                var cell = new TableCell(new Paragraph(run)
                {
                    Margin     = new Thickness(0, 1, 0, 1),
                    LineHeight = 13
                })
                {
                    TextAlignment = align,
                    Padding       = new Thickness(0, 2, 2, 2)
                };
                if (bottomBorder)
                {
                    cell.BorderBrush     = Brushes.Black;
                    cell.BorderThickness = new Thickness(0, 0, 0, 1);
                }
                return cell;
            }

            var hRow = new TableRow();
            hRow.Cells.Add(TC("ITEM",  bold: true, bottomBorder: true));
            hRow.Cells.Add(TC("QTY",   bold: true, align: TextAlignment.Center, bottomBorder: true));
            hRow.Cells.Add(TC("UNIT",  bold: true, align: TextAlignment.Right,  bottomBorder: true));
            hRow.Cells.Add(TC("TOTAL", bold: true, align: TextAlignment.Right,  bottomBorder: true));
            tbl.RowGroups[0].Rows.Add(hRow);

            foreach (var line in d.Lines)
            {
                var name = !string.IsNullOrWhiteSpace(line.ProductName)
                    ? line.ProductName
                    : $"Item #{line.ProductId}";
                var iRow = new TableRow();
                iRow.Cells.Add(TC(name));
                iRow.Cells.Add(TC(line.Quantity.ToString(), align: TextAlignment.Center));
                iRow.Cells.Add(TC($"{line.UnitPrice:N2}",  align: TextAlignment.Right));
                iRow.Cells.Add(TC($"{line.Subtotal:N2}",   align: TextAlignment.Right));
                tbl.RowGroups[0].Rows.Add(iRow);
            }
            fd.Blocks.Add(tbl);
            fd.Blocks.Add(Para(Dashes(), 8, TextAlignment.Center, fg: Brushes.Gray, spaceAfter: 2));

            // ── Totals ──
            // Totals table — fixed widths (Star/Auto unreliable in FlowDocument)
            var totTbl = new Table { CellSpacing = 0, FontFamily = font };
            totTbl.Columns.Add(new TableColumn { Width = new GridLength(164) }); // label
            totTbl.Columns.Add(new TableColumn { Width = new GridLength(72) });  // value
            totTbl.RowGroups.Add(new TableRowGroup());

            void TotRow(string label, string value, bool bold)
            {
                var r  = new TableRow();
                var fs = bold ? 11.0 : 10.0;
                Inline lInline = bold ? (Inline)new Bold(new Run(label)) : new Run(label);
                Inline vInline = bold ? (Inline)new Bold(new Run(value)) : new Run(value);
                r.Cells.Add(new TableCell(new Paragraph(lInline)
                    { Margin = new Thickness(0, 1, 0, 1), FontSize = fs }));
                r.Cells.Add(new TableCell(new Paragraph(vInline)
                    { Margin = new Thickness(0, 1, 0, 1), TextAlignment = TextAlignment.Right, FontSize = fs }));
                totTbl.RowGroups[0].Rows.Add(r);
            }
            TotRow("TOTAL",       $"{d.GrandTotal:N2}", true);
            TotRow("Amount Paid", $"{h.Amount:N2}",     false);
            if (h.PaymentMethod == "Credit")
                TotRow("BALANCE DUE", $"{h.Balance:N2}", true);
            fd.Blocks.Add(totTbl);

            fd.Blocks.Add(Para(Dashes(), 8, TextAlignment.Center, fg: Brushes.Gray, spaceAfter: 6));
            fd.Blocks.Add(Para("Thank you for your purchase!", 9, TextAlignment.Center, fg: Brushes.Gray));
            fd.Blocks.Add(Para("Please come again.", 9, TextAlignment.Center, fg: Brushes.Gray));

            return fd;
        }

        // ----------- INotifyPropertyChanged -----------
        public event PropertyChangedEventHandler? PropertyChanged;
        protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            if (Equals(field, value)) return false;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            return true;
        }
    }
}
