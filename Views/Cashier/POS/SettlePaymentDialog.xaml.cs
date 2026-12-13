#nullable enable
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using SihyuPOSPayroll.Models;

namespace SihyuPOSPayroll.Views.Cashier.POS
{
    /// <summary>
    /// Two-column Settle Payment modal.
    /// Left  = payment fields (method, total, cash received, change, paid, remarks).
    /// Right = numpad for touch-screen entry.
    /// Raises <see cref="DialogClosed"/> with a <see cref="SettlePaymentResult"/> on
    /// Save/Print, or null on Cancel.
    /// </summary>
    public partial class SettlePaymentDialog : UserControl
    {
        // ── Output ───────────────────────────────────────────────────────────
        public event EventHandler<SettlePaymentResult?>? DialogClosed;

        // ── State ─────────────────────────────────────────────────────────────
        private readonly decimal _total;
        private readonly bool _ledgerMode;
        private string _numpadBuffer = "0";

        // ── Constructor ───────────────────────────────────────────────────────
        private bool _initialized = false;

        public SettlePaymentDialog(decimal total, int orderId)
            : this(total, $"Order #{orderId}", false)
        {
        }

        /// <summary>Creates the same payment surface for an Utang collection.</summary>
        public SettlePaymentDialog(decimal balance, string borrowerName)
            : this(balance, borrowerName, true)
        {
        }

        private SettlePaymentDialog(decimal total, string subtitle, bool ledgerMode)
        {
            InitializeComponent();
            _initialized = true;

            _total = total;
            _ledgerMode = ledgerMode;

            SubtitleText.Text    = subtitle;
            TotalText.Text       = $"\u20b1{total:N2}";
            PaidText.Text        = $"\u20b1{total:N2}";
            NumpadDisplay.Text   = "0";
            CashReceivedBox.Text = "0";
            if (_ledgerMode)
                ConfigureLedgerMode();
            else
                LoadBorrowers();

            RefreshChange(0m);

            // Auto-focus and select-all the cash received box as soon as the
            // dialog is rendered — must use Loaded + InvokeAsync(Input priority)
            // so the visual tree is fully ready before we move focus.
            Loaded += (_, __) =>
            {
                Dispatcher.InvokeAsync(() =>
                {
                    CashReceivedBox.Focus();
                    CashReceivedBox.SelectAll();
                }, DispatcherPriority.Input);
            };

            // Keyboard shortcuts inside the dialog:
            //   Enter → Print (save + print receipt)
            //   F4    → Save  (save only, no print)
            //   Esc   → Cancel
            PreviewKeyDown += Dialog_PreviewKeyDown;
        }

        private void ConfigureLedgerMode()
        {
            RbCredit.Visibility = Visibility.Collapsed;
            BorrowerPanel.Visibility = Visibility.Collapsed;
            PrintBtn.Visibility = Visibility.Collapsed;
            TotalLabel.Text = "Outstanding Balance";
            CashReceivedLabel.Text = "Amount Paid";
            PaidLabel.Text = "Remaining Balance";
            PaidText.Text = $"\u20b10.00";
            SaveBtn.Margin = new Thickness(0);
            SaveBtn.IsEnabled = true;
        }

        private void Dialog_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Enter:
                    // If focus is inside the Cash Received TextBox, Enter first
                    // commits the numpad buffer, then triggers Print on second press.
                    // Simpler: always trigger Print (cashier confirms with Enter).
                    if (_ledgerMode || SaveBtn.IsEnabled)
                    {
                        e.Handled = true;
                        Close(printReceipt: !_ledgerMode);
                    }
                    break;

                case Key.F4:
                    if (_ledgerMode || SaveBtn.IsEnabled)
                    {
                        e.Handled = true;
                        Close(printReceipt: false);
                    }
                    break;

                case Key.Escape:
                    e.Handled = true;
                    DialogClosed?.Invoke(this, null);
                    break;
            }
        }

        // ── Payment method radio ──────────────────────────────────────────────
        private void PayMethod_Checked(object sender, RoutedEventArgs e)
        {
            // RadioButton.Checked can fire while InitializeComponent is still
            // constructing the dialog. At that point CashReceivedBox may not
            // exist yet, so do not run any calculation until initialization is
            // complete.
            if (!_initialized) return;

            if (BorrowerPanel != null)
                BorrowerPanel.Visibility = SelectedPaymentMethod() == "Credit"
                    ? Visibility.Visible : Visibility.Collapsed;
            ApplyPaymentMethodDefaults();
            RefreshChange(ParseCashReceived());
        }

        private void LoadBorrowers()
        {
            BorrowerSelect.Items.Clear();
            BorrowerSelect.Items.Add("Other");

            foreach (var customer in new Services.CustomerService().GetAll())
            {
                if (!string.IsNullOrWhiteSpace(customer.Name))
                    BorrowerSelect.Items.Add(customer.Name);
            }

            BorrowerSelect.SelectedIndex = 0;
        }

        private void BorrowerSelect_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_initialized || BorrowerSelect.SelectedItem is not string selected)
                return;

            bool isOther = selected == "Other";
            OtherBorrowerPanel.Visibility = isOther ? Visibility.Visible : Visibility.Collapsed;

            if (isOther)
            {
                CustomerNameBox.Clear();
                CustomerNameBox.Focus();
            }
            else
            {
                CustomerNameBox.Text = selected;
            }
        }

        private void ApplyPaymentMethodDefaults()
        {
            var method = SelectedPaymentMethod();

            if (_ledgerMode)
            {
                // Cash collections may be partial. Electronic tenders start at the
                // complete outstanding balance, but remain editable for partial
                // collections when the actual payment is lower.
                var electronicTender = method is "GCash" or "Online Banking";
                CashReceivedBox.IsReadOnly = false;
                if (electronicTender)
                {
                    CashReceivedBox.Text = _total.ToString("0.00", CultureInfo.InvariantCulture);
                    _numpadBuffer = CashReceivedBox.Text;
                    NumpadDisplay.Text = _numpadBuffer;
                }
                else
                {
                    CashReceivedBox.Text = "0";
                    _numpadBuffer = "0";
                    NumpadDisplay.Text = "0";
                }
                return;
            }

            var acceptsManualPayment = method == "Cash" || method == "Credit";

            // Cash and Utang accept an optional manual amount. GCash and
            // Online Banking are automatically settled at the exact total.
            CashReceivedBox.IsReadOnly = !acceptsManualPayment;
            if (!acceptsManualPayment)
            {
                CashReceivedBox.Text = _total.ToString("0.00", CultureInfo.InvariantCulture);
                _numpadBuffer = CashReceivedBox.Text;
                NumpadDisplay.Text = _numpadBuffer;
            }
            else if (method == "Credit")
            {
                CashReceivedBox.Text = "0";
                _numpadBuffer = "0";
                NumpadDisplay.Text = "0";
            }
            else
            {
                CashReceivedBox.Text = "0";
                _numpadBuffer = "0";
                NumpadDisplay.Text = "0";
            }
        }

        private string SelectedPaymentMethod()
        {
            if (RbGcash.IsChecked  == true) return "GCash";
            if (RbOnline.IsChecked == true) return "Online Banking";
            if (RbCredit.IsChecked == true) return "Credit";
            return "Cash";
        }

        // ── Cash Received TextBox ─────────────────────────────────────────────
        private void NumericOnly_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            var tb = (TextBox)sender;
            string candidate = tb.Text.Remove(tb.SelectionStart, tb.SelectionLength)
                                      .Insert(tb.SelectionStart, e.Text);
            e.Handled = !System.Text.RegularExpressions.Regex.IsMatch(
                candidate, @"^\d{0,10}(\.\d{0,2})?$");
        }

        private void CashReceivedBox_GotFocus(object sender, RoutedEventArgs e)
        {
            // SelectAll deferred so WPF doesn't immediately deselect after focus
            Dispatcher.InvokeAsync(() => CashReceivedBox.SelectAll(), DispatcherPriority.Input);
        }

        private void CashReceived_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_initialized) return;

            if (_ledgerMode)
            {
                if (!decimal.TryParse(CashReceivedBox.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out var collection))
                    collection = 0m;

                _numpadBuffer = string.IsNullOrWhiteSpace(CashReceivedBox.Text) ? "0" : CashReceivedBox.Text;
                NumpadDisplay.Text = _numpadBuffer;
                ChangeText.Text = "\u20b10.00";
                ChangeText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x10, 0xB9, 0x81));
                InsufficientWarning.Visibility = Visibility.Collapsed;
                SaveBtn.IsEnabled = true;
                PrintBtn.IsEnabled = false;
                return;
            }

            if (SelectedPaymentMethod() == "Credit")
            {
                // Utang is always allowed. Only the unpaid balance is posted
                // to the borrower's ledger when the order is saved.
                ChangeText.Text = "₱0.00";
                InsufficientWarning.Visibility = Visibility.Collapsed;
                SaveBtn.IsEnabled = true;
                PrintBtn.IsEnabled = true;
                return;
            }

            if (SelectedPaymentMethod() != "Cash")
            {
                RefreshChange(_total);
                return;
            }

            if (!decimal.TryParse(CashReceivedBox.Text,
                    NumberStyles.Number, CultureInfo.InvariantCulture, out decimal cash))
                cash = 0m;

            // Keep numpad display in sync when user types directly
            _numpadBuffer      = string.IsNullOrWhiteSpace(CashReceivedBox.Text) ? "0" : CashReceivedBox.Text;
            NumpadDisplay.Text = _numpadBuffer;

            RefreshChange(cash);
        }

        // ── Change calculation + UI state ─────────────────────────────────────
        private void RefreshChange(decimal cashReceived)
        {
            if (!_initialized) return;

            if (_ledgerMode)
            {
                ChangeText.Text = "\u20b10.00";
                ChangeText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x10, 0xB9, 0x81));
                InsufficientWarning.Visibility = Visibility.Collapsed;
                SaveBtn.IsEnabled = true;
                PrintBtn.IsEnabled = false;
                return;
            }

            if (SelectedPaymentMethod() != "Cash")
            {
                ChangeText.Text = "₱0.00";
                InsufficientWarning.Visibility = Visibility.Collapsed;
                SaveBtn.IsEnabled = true;
                PrintBtn.IsEnabled = true;
                return;
            }

            decimal change    = cashReceived - _total;
            bool    sufficient = cashReceived >= _total;

            ChangeText.Text       = sufficient ? $"\u20b1{change:N2}" : "--";
            ChangeText.Foreground = sufficient
                ? new System.Windows.Media.SolidColorBrush(
                      System.Windows.Media.Color.FromRgb(0x10, 0xB9, 0x81))
                : new System.Windows.Media.SolidColorBrush(
                      System.Windows.Media.Color.FromRgb(0xEF, 0x44, 0x44));

            InsufficientWarning.Visibility = sufficient ? Visibility.Collapsed : Visibility.Visible;
            SaveBtn.IsEnabled              = sufficient;
            PrintBtn.IsEnabled             = sufficient;
        }

        private decimal ParseCashReceived()
        {
            var text = CashReceivedBox?.Text;
            return decimal.TryParse(text, NumberStyles.Number,
                CultureInfo.InvariantCulture, out var cash) ? cash : 0m;
        }

        // ── Numpad ────────────────────────────────────────────────────────────
        private void Numpad_Click(object sender, RoutedEventArgs e)
        {
            string key = (sender as Button)?.Tag?.ToString() ?? string.Empty;

            switch (key)
            {
                case "back":
                    _numpadBuffer = _numpadBuffer.Length > 1
                        ? _numpadBuffer[..^1]
                        : "0";
                    break;

                case "enter":
                    CommitNumpad();
                    return;

                case ".":
                    if (!_numpadBuffer.Contains('.'))
                        _numpadBuffer += ".";
                    break;

                default: // digit
                    if (_numpadBuffer == "0")
                        _numpadBuffer = key;
                    else
                        _numpadBuffer += key;
                    break;
            }

            NumpadDisplay.Text = _numpadBuffer;
        }

        private void CommitNumpad()
        {
            // Writing to the TextBox fires CashReceived_TextChanged automatically
            CashReceivedBox.Text = _numpadBuffer;
            NumpadDisplay.Text   = _numpadBuffer;
        }

        // ── Quick-amount shortcuts ────────────────────────────────────────────
        private void Quick_Click(object sender, RoutedEventArgs e)
        {
            string tag = (sender as Button)?.Tag?.ToString() ?? "0";
            _numpadBuffer = tag;
            CommitNumpad();
        }

        // ── Save / Print / Cancel ─────────────────────────────────────────────
        private void Save_Click(object sender, RoutedEventArgs e)  => Close(printReceipt: false);
        private void Print_Click(object sender, RoutedEventArgs e) => Close(printReceipt: true);
        private void Cancel_Click(object sender, RoutedEventArgs e) => DialogClosed?.Invoke(this, null);

        private void Close(bool printReceipt)
        {
            var paymentMethod = SelectedPaymentMethod();
            if (_ledgerMode)
            {
                CashReceivedBox.Text = _numpadBuffer;
            }

            if (!decimal.TryParse(CashReceivedBox.Text,
                    NumberStyles.Number, CultureInfo.InvariantCulture, out decimal cash))
                cash = _total;

            if (_ledgerMode)
            {
                if (cash <= 0m || cash > _total)
                {
                    MessageBox.Show("Enter an amount greater than zero and no more than the outstanding balance.", "Invalid Payment", MessageBoxButton.OK, MessageBoxImage.Warning);
                    CashReceivedBox.Focus();
                    return;
                }

                DialogClosed?.Invoke(this, new SettlePaymentResult
                {
                    PaymentMethod = paymentMethod,
                    CustomerName = SubtitleText.Text,
                    Total = _total,
                    CashReceived = cash,
                    Remarks = RemarksBox.Text.Trim(),
                    PrintReceipt = false
                });
                return;
            }

            if (paymentMethod == "Credit")
                cash = Math.Min(Math.Max(cash, 0m), _total);
            else if (paymentMethod != "Cash")
                cash = _total;

            if (paymentMethod == "Credit" && string.IsNullOrWhiteSpace(CustomerNameBox.Text))
            {
                MessageBox.Show("Select a borrower or add a borrower name to the Credit Ledger.", "Utang", MessageBoxButton.OK, MessageBoxImage.Warning);
                BorrowerSelect.Focus();
                return;
            }

            if (paymentMethod == "Cash" && cash < _total)
            {
                InsufficientWarning.Visibility = Visibility.Visible;
                return;
            }

            var result = new SettlePaymentResult
            {
                PaymentMethod = paymentMethod,
                CustomerName = CustomerNameBox.Text.Trim(),
                Total         = _total,
                CashReceived  = cash,
                Remarks       = RemarksBox.Text.Trim(),
                PrintReceipt  = printReceipt,
            };

            DialogClosed?.Invoke(this, result);
        }
    }
}
