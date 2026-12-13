using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Markup;
using SihyuPOSPayroll.Models;
using SihyuPOSPayroll.Services;
using SihyuPOSPayroll.Views.Dialogs;
using SihyuPOSPayroll.Views.Cashier.POS;

namespace SihyuPOSPayroll.Views.Admin.Utang
{
    public partial class UtangLedger : UserControl
    {
        private readonly CustomerService _customers = new();
        private List<CustomerModel> _borrowers = new();
        private List<CreditReceiptRow> _allRows = new();
        private string _statusFilter = "ALL";
        private DataGridRow? _hoveredReceiptRow;

        public UtangLedger()
        {
            InitializeComponent();
            ConfigureReceiptBreakdown();
            ReceiptsGrid.SelectionChanged += ReceiptsGrid_SelectionChanged;
            ReceiptsGrid.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler(PaymentButton_Loaded));
            ReceiptsGrid.AddHandler(DataGridRow.MouseEnterEvent, new System.Windows.Input.MouseEventHandler(ReceiptRow_MouseEnter));
            ReceiptsGrid.AddHandler(DataGridRow.MouseLeaveEvent, new System.Windows.Input.MouseEventHandler(ReceiptRow_MouseLeave));
            ReceiptsGrid.AddHandler(DataGridRow.PreviewMouseLeftButtonDownEvent, new System.Windows.Input.MouseButtonEventHandler(ReceiptRow_PreviewMouseLeftButtonDown));
            PreviewMouseDown += Page_PreviewMouseDown;
            Loaded += (_, _) => Refresh();
        }

        private void PaymentButton_Loaded(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource is Button button && button.Content?.ToString() == "Payment")
                ApplyPaymentButtonStyle(button);
        }

        private static void ApplyPaymentButtonStyle(Button button)
        {
            button.Template = CreatePaymentButtonTemplate();
            button.BorderThickness = new Thickness(0);
        }

        private static ControlTemplate CreatePaymentButtonTemplate()
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
            border.SetBinding(Border.BorderBrushProperty, new Binding("BorderBrush") { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
            border.SetBinding(Border.BorderThicknessProperty, new Binding("BorderThickness") { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            border.SetBinding(Border.PaddingProperty, new Binding("Padding") { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });

            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            content.SetBinding(TextElement.ForegroundProperty, new Binding("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
            border.AppendChild(content);
            template.VisualTree = border;
            return template;
        }

        private void ReceiptRow_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (e.OriginalSource is DependencyObject source && FindAncestor<DataGridRow>(source) is DataGridRow row)
            {
                if (_hoveredReceiptRow != null && !ReferenceEquals(_hoveredReceiptRow, row) && !_hoveredReceiptRow.IsSelected)
                    SetPaymentButtonState(_hoveredReceiptRow, false);
                _hoveredReceiptRow = row;
                SetPaymentButtonState(row, true);
            }
        }

        private void ReceiptRow_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (e.OriginalSource is DependencyObject source && FindAncestor<DataGridRow>(source) is DataGridRow row)
            {
                SetPaymentButtonState(row, row.IsSelected);
                if (ReferenceEquals(_hoveredReceiptRow, row)) _hoveredReceiptRow = null;
            }
        }

        private void ReceiptRow_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (e.OriginalSource is Button) return;
            if (e.OriginalSource is not DependencyObject source || FindAncestor<DataGridRow>(source) is not DataGridRow row) return;
            if (!ReferenceEquals(ReceiptsGrid.SelectedItem, row.Item) || row.DetailsVisibility != Visibility.Visible) return;

            row.DetailsVisibility = Visibility.Collapsed;
            if (FindFirstButton(row) is Button toggle) toggle.Content = ">";
            ReceiptsGrid.UnselectAll();
            e.Handled = true;
        }

        private static T? FindAncestor<T>(DependencyObject? source) where T : DependencyObject
        {
            while (source != null)
            {
                if (source is T match) return match;
                source = VisualTreeHelper.GetParent(source);
            }
            return null;
        }

        private static IEnumerable<Button> FindButtons(DependencyObject parent)
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is Button button) yield return button;
                foreach (var nested in FindButtons(child)) yield return nested;
            }
        }

        private static void SetPaymentButtonState(DataGridRow row, bool highlighted)
        {
            foreach (var button in FindButtons(row).Where(button => button.Content?.ToString() == "Payment"))
            {
                ApplyPaymentButtonStyle(button);
                button.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(highlighted ? "#FACC15" : "#15803D"));
                button.Foreground = new SolidColorBrush(highlighted ? Colors.Black : Colors.White);
            }
        }

        private void ReceiptsGrid_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            foreach (var item in ReceiptsGrid.Items)
            {
                if (ReceiptsGrid.ItemContainerGenerator.ContainerFromItem(item) is DataGridRow row && !ReferenceEquals(item, ReceiptsGrid.SelectedItem))
                {
                    row.DetailsVisibility = Visibility.Collapsed;
                    if (FindFirstButton(row) is Button collapsedToggle) collapsedToggle.Content = ">";
                    SetPaymentButtonState(row, false);
                }
            }

            if (ReceiptsGrid.SelectedItem == null) return;
            if (ReceiptsGrid.ItemContainerGenerator.ContainerFromItem(ReceiptsGrid.SelectedItem) is DataGridRow selectedRow)
            {
                selectedRow.DetailsVisibility = Visibility.Visible;
                SetPaymentButtonState(selectedRow, true);
                if (FindFirstButton(selectedRow) is Button toggle) toggle.Content = "⌄";
            }
        }

        private void Page_PreviewMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (e.OriginalSource is Visual source && source.IsDescendantOf(ReceiptsGrid)) return;
            ReceiptsGrid.UnselectAll();
            foreach (var item in ReceiptsGrid.Items)
                if (ReceiptsGrid.ItemContainerGenerator.ContainerFromItem(item) is DataGridRow row)
                    row.DetailsVisibility = Visibility.Collapsed;
        }

        private static Button? FindFirstButton(DependencyObject parent)
        {
            for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
                if (child is Button button) return button;
                if (FindFirstButton(child) is Button nested) return nested;
            }
            return null;
        }

        private void ConfigureReceiptBreakdown()
        {
            ReceiptsGrid.RowDetailsVisibilityMode = DataGridRowDetailsVisibilityMode.Collapsed;
            var toggleTemplate = new DataTemplate();
            var toggle = new FrameworkElementFactory(typeof(Button));
            toggle.SetValue(Button.ContentProperty, ">");
            toggle.SetValue(Button.WidthProperty, 24d);
            toggle.SetValue(Button.HeightProperty, 26d);
            toggle.SetValue(Button.PaddingProperty, new Thickness(0));
            toggle.SetValue(Button.BackgroundProperty, Brushes.Transparent);
            toggle.SetValue(Button.BorderThicknessProperty, new Thickness(0));
            toggle.SetValue(Button.ForegroundProperty, new SolidColorBrush(Color.FromRgb(4, 120, 87)));
            toggle.SetBinding(FrameworkElement.TagProperty, new Binding());
            toggle.AddHandler(Button.ClickEvent, new RoutedEventHandler(ToggleReceiptDetails_Click));
            toggleTemplate.VisualTree = toggle;
            ReceiptsGrid.Columns.Insert(0, new DataGridTemplateColumn { Header = "", Width = 32, CellTemplate = toggleTemplate });

            var detailTemplate = new DataTemplate();
            var card = new FrameworkElementFactory(typeof(Border));
            card.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(240, 247, 242)));
            card.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromRgb(213, 227, 218)));
            card.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            card.SetValue(Border.PaddingProperty, new Thickness(18, 12, 18, 12));
            var stack = new FrameworkElementFactory(typeof(StackPanel));
            var heading = new FrameworkElementFactory(typeof(TextBlock));
            heading.SetValue(TextBlock.TextProperty, "Payment breakdown for this credit receipt");
            heading.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
            heading.SetValue(TextBlock.ForegroundProperty, new SolidColorBrush(Color.FromRgb(4, 95, 70)));
            heading.SetValue(TextBlock.MarginProperty, new Thickness(0, 0, 0, 8));
            stack.AppendChild(heading);
            var payments = new FrameworkElementFactory(typeof(ItemsControl));
            payments.SetBinding(ItemsControl.ItemsSourceProperty, new Binding("PaymentBreakdown"));
            var paymentTemplate = new DataTemplate();
            var paymentRow = new FrameworkElementFactory(typeof(StackPanel));
            paymentRow.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            paymentRow.SetValue(StackPanel.MarginProperty, new Thickness(0, 3, 0, 3));
            paymentRow.AppendChild(BoundText("Date", 120, "yyyy-MM-dd HH:mm"));
            paymentRow.AppendChild(BoundText("Label", 260));
            paymentRow.AppendChild(BoundText("Type", 110));
            paymentRow.AppendChild(BoundText("Amount", 110, "₱{0:N2}", true));
            paymentTemplate.VisualTree = paymentRow;
            payments.SetValue(ItemsControl.ItemTemplateProperty, paymentTemplate);
            stack.AppendChild(payments);
            card.AppendChild(stack);
            detailTemplate.VisualTree = card;
            ReceiptsGrid.RowDetailsTemplate = detailTemplate;
        }

        private static FrameworkElementFactory BoundText(string path, double width, string? format = null, bool bold = false)
        {
            var text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetValue(TextBlock.WidthProperty, width);
            text.SetValue(TextBlock.ForegroundProperty, new SolidColorBrush(Color.FromRgb(51, 65, 85)));
            if (bold) text.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
            text.SetBinding(TextBlock.TextProperty, new Binding(path) { StringFormat = format });
            return text;
        }

        private void Refresh()
        {
            try
            {
                _borrowers = _customers.GetAll();
                var byOrder = new Dictionary<int, string>();
                var paymentsByOrder = new Dictionary<int, decimal>();
                var entriesByOrder = new Dictionary<int, List<CustomerLedgerEntryModel>>();
                foreach (var borrower in _borrowers)
                    foreach (var entry in _customers.GetLedgerEntries(borrower.Id).Where(e => e.OrderId.HasValue))
                    {
                        byOrder[entry.OrderId!.Value] = borrower.Name;
                        if (!entriesByOrder.TryGetValue(entry.OrderId.Value, out var orderEntries))
                            entriesByOrder[entry.OrderId.Value] = orderEntries = new List<CustomerLedgerEntryModel>();
                        orderEntries.Add(entry);
                        if (entry.EntryType.Equals("Payment", StringComparison.OrdinalIgnoreCase))
                            paymentsByOrder[entry.OrderId.Value] = paymentsByOrder.GetValueOrDefault(entry.OrderId.Value) + Math.Max(0, -entry.Amount);
                    }

                _allRows = ReceiptsServices.GetAllReceipts(includeVoided: false)
                    .Where(r => string.Equals(r.PaymentMethod, "Credit", StringComparison.OrdinalIgnoreCase))
                    .Select(r => MakeRow(r, byOrder, paymentsByOrder, entriesByOrder))
                    .OrderByDescending(r => r.IssuedAt)
                    .ToList();

                var active = _borrowers.Where(c => c.Balance > 0).OrderByDescending(c => c.Balance).ToList();
                var max = active.Count == 0 ? 1m : active.Max(c => c.Balance);
                BreakdownList.ItemsSource = active.Take(6).Select(c => new CustomerBreakdownRow { Name = c.Name, Balance = c.Balance, BarMaximum = max }).ToList();
                CustomerFilter.ItemsSource = new[] { "All Customers (Receipt Name)" }.Concat(_allRows.Select(r => r.CustomerName).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().OrderBy(n => n)).ToList();
                CustomerFilter.SelectedIndex = 0;
                UpdateSummary();
                ApplyFilters();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to load the credit ledger.\n{ex.Message}", "Utang Ledger", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private static CreditReceiptRow MakeRow(ReceiptsModel receipt, Dictionary<int, string> byOrder, Dictionary<int, decimal> paymentsByOrder, Dictionary<int, List<CustomerLedgerEntryModel>> entriesByOrder)
        {
            var issued = DateTime.TryParse(receipt.Date, out var parsed) ? parsed : DateTime.Now;
            var details = ReceiptsServices.GetDetailsByReceiptId(receipt.ReceiptId);
            var customer = byOrder.TryGetValue(receipt.OrderId, out var name) ? name : "Borrower";
            var collections = paymentsByOrder.GetValueOrDefault(receipt.OrderId);
            var paid = receipt.Amount + collections;
            var balance = Math.Max(0, receipt.OrderTotal - paid);
            var status = balance <= 0 ? "Paid" : issued.Date < DateTime.Today.AddDays(-15) ? "Overdue" : receipt.Amount > 0 ? "Partial" : "Unpaid";
            var breakdown = new List<PaymentBreakdownRow>
            {
                new() { Date = issued, Label = "Initial POS payment", Type = "POS Credit", Amount = receipt.Amount }
            };
            if (entriesByOrder.TryGetValue(receipt.OrderId, out var entries))
                breakdown.AddRange(entries.Where(e => e.EntryType.Equals("Payment", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e.RecordedAt).Select(e => new PaymentBreakdownRow
                {
                    Date = e.RecordedAt, Label = string.IsNullOrWhiteSpace(e.Remarks) ? "Payment / Collection" : e.Remarks, Type = "Collection", Amount = Math.Max(0, -e.Amount)
                }));
            return new CreditReceiptRow
            {
                Receipt = receipt, ReceiptNumber = $"RCP-{receipt.ReceiptId:0000}", CustomerName = customer,
                ItemsText = details == null ? "POS credit items" : string.Join(", ", details.Lines.Select(l => $"{l.ProductName} ({l.Quantity}x)")),
                IssuedAt = issued, DateDueText = $"{issued:yyyy-MM-dd}\nDue: {issued.AddDays(7):yyyy-MM-dd}",
                Total = receipt.OrderTotal, Paid = paid, Balance = balance, Status = status, PaymentBreakdown = breakdown
            };
        }

        private void UpdateSummary()
        {
            var active = _borrowers.Count(c => c.Balance > 0);
            var total = _borrowers.Sum(c => Math.Max(0, c.Balance));
            var partial = _allRows.Count(r => r.Status == "Partial");
            var overdue = _allRows.Where(r => r.Status == "Overdue").ToList();
            var current = _allRows.Count(r => r.Status == "Unpaid");
            TotalBalanceText.Text = $"₱{total:N2}";
            BalanceMetaText.Text = $"Across {_allRows.Count:N0} active credit receipts";
            BorrowerCountText.Text = $"{active:N0} Customers";
            ReceiptPillText.Text = $"{_allRows.Count:N0} unpaid";
            CustomerMetaText.Text = $"Total collected so far: ₱{_allRows.Sum(r => r.Paid):N2}";
            PartialCountText.Text = partial.ToString("N0");
            PartialMetaText.Text = $"Remaining on partial: ₱{_allRows.Where(r => r.Status == "Partial").Sum(r => r.Balance):N2}";
            OverdueCountText.Text = overdue.Count.ToString("N0");
            OverdueMetaText.Text = $"₱{overdue.Sum(r => r.Balance):N2} past due balance";
            PulseTotalText.Text = $"{_allRows.Count:N0} Credit Receipts";
            CurrentCountText.Text = $"{current:N0} Receipts";
            PulsePartialText.Text = $"{partial:N0} Receipts";
            PulseOverdueText.Text = $"{overdue.Count:N0} Receipts";
            RiskBalanceText.Text = $"₱{overdue.Sum(r => r.Balance):N2}";
            AgingProgress.Value = _allRows.Count == 0 ? 0 : (double)current / _allRows.Count;
        }

        private void ApplyFilters()
        {
            var search = SearchBox?.Text?.Trim() ?? string.Empty;
            var customer = CustomerFilter?.SelectedItem as string;
            var rows = _allRows.Where(r => (_statusFilter == "ALL" || r.Status == _statusFilter) &&
                (string.IsNullOrWhiteSpace(search) || r.CustomerName.Contains(search, StringComparison.OrdinalIgnoreCase) || r.ReceiptNumber.Contains(search, StringComparison.OrdinalIgnoreCase) || r.ItemsText.Contains(search, StringComparison.OrdinalIgnoreCase)) &&
                (string.IsNullOrWhiteSpace(customer) || customer.StartsWith("All Customers", StringComparison.OrdinalIgnoreCase) || r.CustomerName == customer)).ToList();
            ReceiptsGrid.ItemsSource = rows;
            TableCountText.Text = $"Showing {rows.Count:N0} of {_allRows.Count:N0} records";
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilters();
        private void CustomerFilter_SelectionChanged(object sender, SelectionChangedEventArgs e) => ApplyFilters();
        private void Refresh_Click(object sender, RoutedEventArgs e) => Refresh();
        private void FilterAll_Click(object sender, RoutedEventArgs e) { _statusFilter = "ALL"; ApplyFilters(); }
        private void FilterUnpaid_Click(object sender, RoutedEventArgs e) { _statusFilter = "Unpaid"; ApplyFilters(); }
        private void FilterPartial_Click(object sender, RoutedEventArgs e) { _statusFilter = "Partial"; ApplyFilters(); }
        private void FilterOverdue_Click(object sender, RoutedEventArgs e) { _statusFilter = "Overdue"; ApplyFilters(); }

        private void ReceiptRow_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is CreditReceiptRow row)
            {
                var details = ReceiptsServices.GetDetailsByReceiptId(row.Receipt.ReceiptId);
                if (details != null) new ReceiptInfoDialog(details) { Owner = Window.GetWindow(this) }.ShowDialog();
            }
        }

        private void ToggleReceiptDetails_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is not CreditReceiptRow row) return;
            var button = (Button)sender;
            var dataRow = DataGridRow.GetRowContainingElement(button);
            if (dataRow == null) return;
            var isOpen = dataRow.DetailsVisibility == Visibility.Visible;
            dataRow.DetailsVisibility = isOpen ? Visibility.Collapsed : Visibility.Visible;
            button.Content = isOpen ? ">" : "⌄";
        }

        private void PaymentRow_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is not CreditReceiptRow row) return;
            var borrower = _borrowers.FirstOrDefault(c => c.Name == row.CustomerName);
            if (borrower == null)
            {
                MessageBox.Show("Borrower record is not available.", "Record a Payment", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (row.Balance <= 0)
            {
                MessageBox.Show("This borrower has no outstanding balance.", "Record a Payment", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (!ShowPaymentDialog(borrower.Name, row.Balance, out var amount, out var remarks)) return;
            if (amount <= 0 || amount > row.Balance)
            {
                MessageBox.Show("Payment must be greater than zero and cannot exceed the current balance.", "Invalid Payment", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            try
            {
                _customers.RecordCollectionForOrder(borrower.Id, row.Receipt.OrderId, amount, remarks);
                Refresh();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to record payment.\n{ex.Message}", "Record a Payment", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private bool ShowPaymentDialog(string borrowerName, decimal balance, out decimal amount, out string remarks)
        {
            amount = 0;
            remarks = "Payment / Collection";

            var paymentDialog = new SettlePaymentDialog(balance, borrowerName);
            var owner = Window.GetWindow(this);
            var dialog = new Window
            {
                Title = "Record a Payment",
                Width = 760,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = owner,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                ResizeMode = ResizeMode.NoResize,
                Content = paymentDialog
            };

            decimal parsedAmount = 0;
            const string defaultRemarks = "Payment / Collection";
            string parsedRemarks = defaultRemarks;
            paymentDialog.DialogClosed += (_, result) =>
            {
                if (result == null)
                {
                    dialog.DialogResult = false;
                    return;
                }

                parsedAmount = result.CashReceived;
                parsedRemarks = string.IsNullOrWhiteSpace(result.Remarks) ? defaultRemarks : result.Remarks;
                dialog.DialogResult = true;
            };

            // Keep the settle-payment card as the visual focus while it is open.
            var previousOpacity = owner?.Opacity ?? 1.0;
            if (owner != null)
                owner.Opacity = 0.45;

            bool accepted;
            try
            {
                accepted = dialog.ShowDialog() == true;
            }
            finally
            {
                if (owner != null)
                    owner.Opacity = previousOpacity;
            }

            if (accepted)
            {
                amount = parsedAmount;
                remarks = parsedRemarks;
            }
            return accepted;
        }

        private bool ShowLegacyPaymentDialog(string borrowerName, decimal balance, out decimal amount, out string remarks)
        {
            amount = 0;
            remarks = "Payment / Collection";
            var dialog = new Window
            {
                Title = "Record a Payment", Width = 520, SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = Window.GetWindow(this),
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
                ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize
            };
            var panel = new StackPanel { Margin = new Thickness(28, 24, 28, 24) };
            panel.Children.Add(new TextBlock { Text = "Record a Payment", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(17, 24, 39)) });
            panel.Children.Add(new TextBlock { Text = $"Borrower: {borrowerName}", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(4, 120, 87)), Margin = new Thickness(0, 5, 0, 2) });
            panel.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.FromRgb(165, 214, 190)), Margin = new Thickness(0, 12, 0, 18) });
            panel.Children.Add(new TextBlock { Text = $"Current balance: ₱{balance:N2}", FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)), Margin = new Thickness(0, 0, 0, 20) });
            panel.Children.Add(new TextBlock { Text = "Amount paid", FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)), Margin = new Thickness(0, 0, 0, 6) });
            var amountBox = new TextBox { Height = 48, FontSize = 20, FontWeight = FontWeights.Bold, Padding = new Thickness(12, 0, 12, 0), VerticalContentAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Right, BorderBrush = new SolidColorBrush(Color.FromRgb(165, 214, 190)), Background = new SolidColorBrush(Color.FromRgb(240, 247, 242)), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 16) };
            panel.Children.Add(amountBox);
            panel.Children.Add(new TextBlock { Text = "Remarks", FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)), Margin = new Thickness(0, 0, 0, 6) });
            var remarksBox = new TextBox { Text = remarks, Height = 72, Padding = new Thickness(10, 8, 10, 8), TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, BorderBrush = new SolidColorBrush(Color.FromRgb(165, 214, 190)), Background = Brushes.White, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 24) };
            panel.Children.Add(remarksBox);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = new Button { Content = "Cancel", Padding = new Thickness(20, 10, 20, 10), Background = Brushes.Transparent, Foreground = new SolidColorBrush(Color.FromRgb(17, 24, 39)), BorderBrush = new SolidColorBrush(Color.FromRgb(165, 214, 190)), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 10, 0), Cursor = System.Windows.Input.Cursors.Hand };
            cancel.Click += (_, _) => dialog.DialogResult = false;
            var save = new Button { Content = "Save Payment", Padding = new Thickness(20, 10, 20, 10), Background = new SolidColorBrush(Color.FromRgb(21, 128, 61)), Foreground = Brushes.White, BorderThickness = new Thickness(0), FontWeight = FontWeights.SemiBold, Cursor = System.Windows.Input.Cursors.Hand };
            decimal parsedAmount = 0;
            string parsedRemarks = remarks;
            save.Click += (_, _) => { if (decimal.TryParse(amountBox.Text, out var parsed)) { parsedAmount = parsed; parsedRemarks = remarksBox.Text.Trim(); dialog.DialogResult = true; } else MessageBox.Show("Enter a valid payment amount.", "Invalid Payment", MessageBoxButton.OK, MessageBoxImage.Warning); };
            buttons.Children.Add(cancel); buttons.Children.Add(save); panel.Children.Add(buttons);
            var card = new Border { Background = new SolidColorBrush(Color.FromRgb(247, 252, 250)), BorderBrush = new SolidColorBrush(Color.FromRgb(165, 214, 190)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Child = panel };
            dialog.Content = card;
            var accepted = dialog.ShowDialog() == true;
            if (accepted) { amount = parsedAmount; remarks = parsedRemarks; }
            return accepted;
        }

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), $"utang-ledger-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
            var csv = new StringBuilder("Receipt,Customer,Items,Issued,Total,Paid,Balance,Status\r\n");
            foreach (var r in _allRows) csv.AppendLine($"{r.ReceiptNumber},\"{r.CustomerName}\",\"{r.ItemsText}\",{r.IssuedAt:yyyy-MM-dd},{r.Total:0.00},{r.Paid:0.00},{r.Balance:0.00},{r.Status}");
            File.WriteAllText(path, csv.ToString(), Encoding.UTF8);
            MessageBox.Show($"Ledger exported to:\n{path}", "Utang Ledger", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    public sealed class CustomerBreakdownRow { public string Name { get; set; } = string.Empty; public decimal Balance { get; set; } public decimal BarMaximum { get; set; } }
    public sealed class PaymentBreakdownRow { public DateTime Date { get; set; } public string Label { get; set; } = string.Empty; public string Type { get; set; } = string.Empty; public decimal Amount { get; set; } }
    public sealed class CreditReceiptRow { public ReceiptsModel Receipt { get; set; } = new(); public string ReceiptNumber { get; set; } = string.Empty; public string CustomerName { get; set; } = string.Empty; public string ItemsText { get; set; } = string.Empty; public DateTime IssuedAt { get; set; } public string DateDueText { get; set; } = string.Empty; public decimal Total { get; set; } public decimal Paid { get; set; } public decimal Balance { get; set; } public string Status { get; set; } = string.Empty; public List<PaymentBreakdownRow> PaymentBreakdown { get; set; } = new(); }
}
