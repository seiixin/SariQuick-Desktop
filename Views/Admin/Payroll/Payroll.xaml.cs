using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;                 // XamlParseException
using System.Windows.Media;
using SihyuPOSPayroll.Models;
using SihyuPOSPayroll.Services;
using SihyuPOSPayroll.ViewModels;
using SihyuPOSPayroll.Views.Admin.Payrolls; // AddEditPayroll
using SihyuPOSPayroll.Views.Layouts;

namespace SihyuPOSPayroll.Views.Admin.Payroll
{
    public partial class Payroll : UserControl
    {
        private readonly PayrollService _payrollService = new();
        private readonly PayslipService _payslipService = new();
        private readonly PayrollViewModel _vm;

        public Payroll()
        {
            // Wire the VM with the DB-delete delegate so single and bulk deletes
            // are persisted automatically.
            _vm = new PayrollViewModel(id => _payrollService.DeletePayrollById(id));

            try
            {
                InitializeComponent();
            }
            catch (XamlParseException xpe)
            {
                var root = xpe.InnerException ?? xpe;
                MessageBox.Show(
                    $"UI load failed (XAML).\n\n{root.GetType().Name}: {root.Message}\n\n{root.StackTrace}",
                    "Payroll", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            catch (Exception ex)
            {
                var root = ex.InnerException ?? ex;
                MessageBox.Show(
                    $"UI load failed.\n\n{root.GetType().Name}: {root.Message}\n\n{root.StackTrace}",
                    "Payroll", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            DataContext = _vm;
            RefreshFromDatabase();
        }

        private void RefreshFromDatabase()
        {
            try
            {
                var data = _payrollService.GetAllPayrolls();
                _vm.LoadPayrolls(data);
                UpdateKpisAndFooter(data);
            }
            catch (Exception ex)
            {
                var root = ex.InnerException ?? ex;
                MessageBox.Show(
                    $"Failed to load payrolls from DB.\n\n{root.GetType().Name}: {root.Message}",
                    "Database Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void UpdateKpisAndFooter(System.Collections.Generic.List<PayrollModel> data)
        {
            if (data == null || data.Count == 0)
            {
                KpiGross.Text        = "₱0.00";
                KpiDeductions.Text   = "₱0.00";
                KpiBonuses.Text      = "₱0.00";
                KpiNet.Text          = "₱0.00";
                KpiRecordCount.Text  = "0 records";
                KpiDeductionBreakdown.Text = "SSS, PhilHealth, Pag-IBIG & Other";
                FooterGross.Text      = "₱0.00";
                FooterDeductions.Text = "₱0.00";
                FooterNet.Text        = "₱0.00";
                FooterCount.Text      = "0 employees";
                return;
            }

            decimal gross      = data.Sum(p => p.GrossSalary);
            decimal sss        = data.Sum(p => p.SssDeduction);
            decimal philhealth = data.Sum(p => p.PhilhealthDeduction);
            decimal pagibig    = data.Sum(p => p.PagibigDeduction);
            decimal other      = data.Sum(p => p.OtherDeductions);
            decimal bonus      = data.Sum(p => p.Bonus);
            decimal net        = data.Sum(p => p.NetSalary);
            decimal totalDed   = sss + philhealth + pagibig + other;

            KpiGross.Text        = $"₱{gross:N2}";
            KpiDeductions.Text   = $"₱{totalDed:N2}";
            KpiBonuses.Text      = $"₱{bonus:N2}";
            KpiNet.Text          = $"₱{net:N2}";
            KpiRecordCount.Text  = $"{data.Count} {(data.Count == 1 ? "record" : "records")}";
            KpiDeductionBreakdown.Text = $"SSS ₱{sss:N2}  •  PHIC ₱{philhealth:N2}  •  HDMF ₱{pagibig:N2}";

            FooterGross.Text      = $"₱{gross:N2}";
            FooterDeductions.Text = $"₱{totalDed:N2}";
            FooterNet.Text        = $"₱{net:N2}";
            FooterCount.Text      = $"{data.Count} {(data.Count == 1 ? "employee" : "employees")}";
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            var filter = (sender as TextBox)?.Text ?? string.Empty;
            _vm.FilterPayroll(filter);
        }

        private void AddPayroll_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var editor = new AddEditPayroll();
                editor.OnPayrollSaved += RefreshFromDatabase;
                editor.CloseRequested += CloseOverlay;
                ShowOverlay(editor);
            }
            catch (XamlParseException xpe)
            {
                var root = xpe.InnerException ?? xpe;
                MessageBox.Show(
                    $"Failed to open Add Payroll (XAML).\n\n{root.GetType().Name}: {root.Message}\n\n{root.StackTrace}",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch (Exception ex)
            {
                var root = ex.InnerException ?? ex;
                MessageBox.Show(
                    $"Failed to open Add Payroll.\n\n{root.GetType().Name}: {root.Message}\n\n{root.StackTrace}",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ViewPayslip_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not PayrollModel row) return;

            var owner = Window.GetWindow(this);
            var preview = new PayslipPreviewWindow(row, owner);
            preview.ShowDialog();
        }

        private void EditPayroll_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not PayrollModel row) return;
            try
            {
                var editor = new AddEditPayroll(row);
                editor.OnPayrollSaved += RefreshFromDatabase;
                editor.CloseRequested += CloseOverlay;
                ShowOverlay(editor);
            }
            catch (XamlParseException xpe)
            {
                var root = xpe.InnerException ?? xpe;
                MessageBox.Show(
                    $"Failed to open Edit Payroll (XAML).\n\n{root.GetType().Name}: {root.Message}\n\n{root.StackTrace}",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch (Exception ex)
            {
                var root = ex.InnerException ?? ex;
                MessageBox.Show(
                    $"Failed to open Edit Payroll.\n\n{root.GetType().Name}: {root.Message}\n\n{root.StackTrace}",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ===== Positions & Salaries shortcut =====
        private void OpenPositionSalary_Click(object sender, RoutedEventArgs e)
        {
            GetShell()?.Navigate("Positions");
        }

        private SidebarViewModel? GetShell()
        {
            DependencyObject? current = this;
            while (current != null)
            {
                if (current is FrameworkElement element && element.DataContext is SidebarViewModel shell)
                    return shell;
                current = VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        public bool DeletePayrollById(int id)
        {
            try
            {
                var ok = _payrollService.DeletePayrollById(id);
                if (ok) RefreshFromDatabase();
                return ok;
            }
            catch (Exception ex)
            {
                var root = ex.InnerException ?? ex;
                MessageBox.Show(
                    $"Delete failed.\n\n{root.GetType().Name}: {root.Message}",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }
        }

        // ===== Overlay host utilities =====
        private void ShowOverlay(UserControl editor)
        {
            try
            {
                var host = RootGrid.Children
                                   .OfType<ContentControl>()
                                   .FirstOrDefault(c => c.Name == "OverlayHost");
                if (host == null)
                {
                    host = new ContentControl { Name = "OverlayHost" };
                    Grid.SetRow(host, 0);        // start from the very first row
                    Grid.SetRowSpan(host, 4);    // span all 4 rows → covers the whole page
                    Panel.SetZIndex(host, 999);  // sit above every other element
                    RootGrid.Children.Add(host);
                }
                host.Content = editor;
            }
            catch (Exception ex)
            {
                var root = ex.InnerException ?? ex;
                MessageBox.Show(
                    $"Failed to show overlay.\n\n{root.GetType().Name}: {root.Message}\n\n{root.StackTrace}",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void CloseOverlay()
        {
            try
            {
                var host = RootGrid.Children
                                   .OfType<ContentControl>()
                                   .FirstOrDefault(c => c.Name == "OverlayHost");
                if (host != null) host.Content = null;
            }
            catch (Exception ex)
            {
                var root = ex.InnerException ?? ex;
                MessageBox.Show(
                    $"Failed to close overlay.\n\n{root.GetType().Name}: {root.Message}\n\n{root.StackTrace}",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ===== Single-row delete button =====
        private void DeleteSingle_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not PayrollModel row) return;
            _vm.DeleteCommand.Execute(row);
            RefreshFromDatabase();
        }

        // ===== Bulk delete (from the selection bar) =====
        private void DeleteSelected_Click(object sender, RoutedEventArgs e)
        {
            _vm.DeleteSelected();
            RefreshFromDatabase();
        }

        // ===== Clear selection =====
        private void ClearSelection_Click(object sender, RoutedEventArgs e)
        {
            foreach (var p in _vm.PayrollList) p.IsSelected = false;
        }

        // ===== Generate Payroll =====
        private void GeneratePayroll_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Mouse.OverrideCursor = Cursors.Wait;

                var now = DateTime.Now;
                var choice = ((PeriodCombo.SelectedItem as ComboBoxItem)?.Content as string) ?? "FirstHalf";

                DateTime start, end;

                if (string.Equals(choice, "Custom", StringComparison.OrdinalIgnoreCase))
                {
                    if (CustomStartPicker.SelectedDate is not DateTime s ||
                        CustomEndPicker.SelectedDate is not DateTime t)
                    {
                        MessageBox.Show("Please select Custom Start and End dates.", "Missing Dates",
                            MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    if (t.Date < s.Date)
                    {
                        MessageBox.Show("End date must be on/after Start date.", "Invalid Range",
                            MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    start = s.Date; end = t.Date;
                }
                else if (string.Equals(choice, "SecondHalf", StringComparison.OrdinalIgnoreCase))
                {
                    (start, end) = _payrollService.GetSecondHalfRange(now.Year, now.Month);
                }
                else
                {
                    (start, end) = _payrollService.GetFirstHalfRange(now.Year, now.Month);
                }

                var generated = _payrollService.GenerateForPeriod(start, end);
                if (generated.Count == 0)
                {
                    MessageBox.Show($"No payroll rows generated for {start:yyyy-MM-dd} to {end:yyyy-MM-dd}.",
                        "Nothing to Save", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                var saveOk = _payrollService.SaveGeneratedPayrolls(generated);
                if (!saveOk)
                {
                    MessageBox.Show("Failed to save generated payroll rows.", "Save Failed",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                var createdSlips = _payslipService.CreatePayslipsFromPayrollPeriod(start, end);

                MessageBox.Show(
                    $"Generated payroll for {start:yyyy-MM-dd} ? {end:yyyy-MM-dd}\n" +
                    $"Rows: {generated.Count}\n" +
                    $"Payslips created: {createdSlips}",
                    "Success", MessageBoxButton.OK, MessageBoxImage.Information);

                RefreshFromDatabase();
            }
            catch (Exception ex)
            {
                var root = ex.InnerException ?? ex;
                MessageBox.Show(
                    $"Error generating payroll.\n\n{root.GetType().Name}: {root.Message}\n\n{root.StackTrace}",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                Mouse.OverrideCursor = null;
            }
        }
    }
}
