// Views/Admin/Payroll/AddEditPayroll.xaml.cs
#nullable enable
using SihyuPOSPayroll.Models;
using SihyuPOSPayroll.Services;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace SihyuPOSPayroll.Views.Admin.Payrolls
{
    public partial class AddEditPayroll : UserControl
    {
        // ── Services ──────────────────────────────────────────────────────────
        private readonly PayrollService     _payrollService     = new();
        private readonly EmployeeService    _employeeService    = new();
        private readonly AttendanceService  _attendanceService  = new();
        private readonly PositionSalaryService _positionService = new();

        // ── State ──────────────────────────────────────────────────────────────
        private readonly bool          _isEditMode;
        private readonly PayrollModel? _editingPayroll;

        // Loaded once at startup — keyed by "Position (₱rate/day)" label
        private List<PositionSalaryService.PositionSalary> _positions = new();

        // Loaded once — all employees (for ID→Name auto-fill)
        private List<EmployeeModel> _employees = new();

        // Guard flag: suppresses recursive TextChanged → recalculation loops
        private bool _suspendRecalc = false;

        // ── Events ────────────────────────────────────────────────────────────
        public delegate void PayrollSavedHandler();
        public event PayrollSavedHandler? OnPayrollSaved;
        public event Action? CloseRequested;

        // ─────────────────────────────────────────────────────────────────────
        // Constructor
        // ─────────────────────────────────────────────────────────────────────
        public AddEditPayroll(PayrollModel? payroll = null)
        {
            InitializeComponent();

            _isEditMode     = payroll != null;
            _editingPayroll = payroll;

            LoadPositions();
            LoadEmployees();
            SetDefaultPeriodDates();

            if (_isEditMode && payroll != null)
                PopulateForEdit(payroll);
            else
                PopulateForAdd();

            UpdateNetPreview();
        }

        // ─────────────────────────────────────────────────────────────────────
        // Initialisation helpers
        // ─────────────────────────────────────────────────────────────────────

        private void LoadPositions()
        {
            _positions = _positionService.Load()
                             .Where(p => p.IsActive)
                             .OrderBy(p => p.Position)
                             .ToList();

            PositionComboBox.Items.Clear();

            // Blank "choose" row
            var blank = new ComboBoxItem { Content = "— Select Position —", Tag = (decimal)0 };
            PositionComboBox.Items.Add(blank);

            foreach (var pos in _positions)
            {
                var item = new ComboBoxItem
                {
                    Content = $"{pos.Position}  (₱{pos.DailyRate:N2}/day)",
                    Tag     = pos.DailyRate
                };
                PositionComboBox.Items.Add(item);
            }

            PositionComboBox.SelectedIndex = 0;
        }

        private void LoadEmployees()
        {
            _employees = _employeeService.GetAllEmployees()
                                       .OrderBy(e => e.FullName)
                                       .ToList();

            EmployeeComboBox.Items.Clear();
            EmployeeComboBox.Items.Add(new ComboBoxItem { Content = "— Select Employee —" });

            foreach (var employee in _employees)
            {
                EmployeeComboBox.Items.Add(new ComboBoxItem
                {
                    Content = $"{employee.FullName}  (Employee #{employee.Id})",
                    Tag = employee
                });
            }

            EmployeeComboBox.SelectedIndex = 0;
        }

        private void SetDefaultPeriodDates()
        {
            // Default to First Half of the current month
            var now = DateTime.Now;
            StartDatePicker.SelectedDate = new DateTime(now.Year, now.Month, 1);
            EndDatePicker.SelectedDate   = new DateTime(now.Year, now.Month, 15);

            // Sync period combo
            PeriodComboBox.SelectedIndex = 0;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Populate for Add (blank defaults)
        // ─────────────────────────────────────────────────────────────────────
        private void PopulateForAdd()
        {
            TitleText.Text = "Add Payroll Record";

            _suspendRecalc = true;

            GrossSalaryTextBox.Text    = "0.00";
            BonusTextBox.Text          = "0.00";
            SSSTextBox.Text            = "0.00";
            PhilhealthTextBox.Text     = "0.00";
            PagibigTextBox.Text        = "0.00";
            OtherDeductionsTextBox.Text= "0.00";
            DaysWorkedTextBox.Text     = "0";
            DailyRateTextBox.Text      = "0.00";

            _suspendRecalc = false;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Populate for Edit
        // ─────────────────────────────────────────────────────────────────────
        private void PopulateForEdit(PayrollModel p)
        {
            TitleText.Text = "Edit Payroll Record";

            _suspendRecalc = true;

            // Employee identity
            EmpIdTextBox.Text   = p.EmployeeId.ToString();
            EmpNameTextBox.Text = p.EmployeeFullName;
            SelectEmployee(p.EmployeeId);

            // Dates
            StartDatePicker.SelectedDate = p.StartDate;
            EndDatePicker.SelectedDate   = p.EndDate;

            // Period combo — match by date range
            SyncPeriodCombo(p.StartDate, p.EndDate);

            // Position combo — match by employee's position (best effort)
            var emp = _employees.FirstOrDefault(e => e.Id == p.EmployeeId);
            if (emp != null)
                SelectPositionForEmployee(emp);

            // Numeric fields
            DaysWorkedTextBox.Text      = p.TotalDaysWorked.ToString();
            DailyRateTextBox.Text       = p.TotalDaysWorked > 0 && p.GrossSalary > 0
                                              ? Math.Round(p.GrossSalary / p.TotalDaysWorked, 2).ToString("0.00")
                                              : "0.00";
            GrossSalaryTextBox.Text     = p.GrossSalary.ToString("0.00");
            BonusTextBox.Text           = p.Bonus.ToString("0.00");
            SSSTextBox.Text             = p.SssDeduction.ToString("0.00");
            PhilhealthTextBox.Text      = p.PhilhealthDeduction.ToString("0.00");
            PagibigTextBox.Text         = p.PagibigDeduction.ToString("0.00");
            OtherDeductionsTextBox.Text = p.OtherDeductions.ToString("0.00");

            // Hidden fields preserved
            BranchNameTextBox.Text  = p.BranchName;
            ShiftTypeTextBox.Text   = p.ShiftType;

            _suspendRecalc = false;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Period combo → auto-set dates
        // ─────────────────────────────────────────────────────────────────────
        private void PeriodComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (PeriodComboBox.SelectedItem is not ComboBoxItem item) return;

            var now = DateTime.Now;

            if (item.Tag?.ToString() == "FirstHalf")
            {
                StartDatePicker.SelectedDate = new DateTime(now.Year, now.Month, 1);
                EndDatePicker.SelectedDate   = new DateTime(now.Year, now.Month, 15);
            }
            else if (item.Tag?.ToString() == "SecondHalf")
            {
                int lastDay = DateTime.DaysInMonth(now.Year, now.Month);
                StartDatePicker.SelectedDate = new DateTime(now.Year, now.Month, 16);
                EndDatePicker.SelectedDate   = new DateTime(now.Year, now.Month, lastDay);
            }
        }

        // Reverse: given dates, select the matching period combo item
        private void SyncPeriodCombo(DateTime start, DateTime end)
        {
            bool firstHalf  = start.Day == 1  && end.Day == 15;
            bool secondHalf = start.Day == 16 && end.Day == DateTime.DaysInMonth(start.Year, start.Month);

            foreach (ComboBoxItem ci in PeriodComboBox.Items)
            {
                if (firstHalf  && ci.Tag?.ToString() == "FirstHalf")  { PeriodComboBox.SelectedItem = ci; return; }
                if (secondHalf && ci.Tag?.ToString() == "SecondHalf") { PeriodComboBox.SelectedItem = ci; return; }
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // Position combo → auto-fill daily rate + recompute gross
        // ─────────────────────────────────────────────────────────────────────
        private void PositionComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suspendRecalc) return;
            if (PositionComboBox.SelectedItem is not ComboBoxItem item) return;
            if (item.Tag is not decimal rate || rate == 0) return;

            _suspendRecalc = true;
            DailyRateTextBox.Text = rate.ToString("0.00");
            _suspendRecalc = false;

            RecomputeGrossFromDaysAndRate();
            UpdateNetPreview();
        }

        private void EmployeeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (EmployeeComboBox.SelectedItem is not ComboBoxItem item ||
                item.Tag is not EmployeeModel employee)
                return;

            EmpIdTextBox.Text = employee.Id.ToString();
            EmpNameTextBox.Text = employee.FullName ?? string.Empty;

            if (_suspendRecalc) return;

            SelectPositionForEmployee(employee);
            RecalculateDaysWorked();
            UpdateNetPreview();
        }

        private void SelectEmployee(int employeeId)
        {
            foreach (ComboBoxItem item in EmployeeComboBox.Items)
            {
                if (item.Tag is EmployeeModel employee && employee.Id == employeeId)
                {
                    EmployeeComboBox.SelectedItem = item;
                    return;
                }
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // Date pickers → recalculate days worked
        // ─────────────────────────────────────────────────────────────────────
        public void RecalcInputs_Changed(object? sender, EventArgs e)
        {
            RecalculateDaysWorked();
        }

        private void RecalculateDaysWorked()
        {
            if (!TryGetDateInputs(out _, out var start, out var end)) return;
            if (end < start) { DaysWorkedTextBox.Text = "0"; return; }

            // We need an employee ID to query attendance
            if (!int.TryParse(EmpIdTextBox.Text.Trim(), out var empId) || empId <= 0)
            {
                // No valid ID yet — just leave days as-is
                RecomputeGrossFromDaysAndRate();
                UpdateNetPreview();
                return;
            }

            try
            {
                int days = _attendanceService.GetWorkedDaysCount(empId, start, end);
                DaysWorkedTextBox.Text = days.ToString();
            }
            catch (Exception ex)
            {
                DaysWorkedTextBox.Text = "0";
                Console.Error.WriteLine("RecalculateDaysWorked: " + ex.Message);
            }

            RecomputeGrossFromDaysAndRate();
            UpdateNetPreview();
        }

        // ─────────────────────────────────────────────────────────────────────
        // Gross = Days × Daily Rate  (runs whenever either changes)
        // ─────────────────────────────────────────────────────────────────────
        private void RecomputeGrossFromDaysAndRate()
        {
            if (_suspendRecalc) return;
            if (!int.TryParse(DaysWorkedTextBox.Text, out int days))    return;
            if (!decimal.TryParse(DailyRateTextBox.Text, NumberStyles.Any,
                                   CultureInfo.InvariantCulture, out decimal rate)) return;

            decimal gross = days * rate;

            _suspendRecalc = true;
            GrossSalaryTextBox.Text = gross.ToString("0.00");
            _suspendRecalc = false;

            UpdateNetPreview();
        }

        // ─────────────────────────────────────────────────────────────────────
        // Any deduction / earnings field changed → update net preview
        // ─────────────────────────────────────────────────────────────────────
        private void DeductionField_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_suspendRecalc) return;

            // If the daily rate or gross changed, recompute gross first
            if (sender == DailyRateTextBox || sender == GrossSalaryTextBox)
                RecomputeGrossFromDaysAndRate();

            UpdateNetPreview();
        }

        // ─────────────────────────────────────────────────────────────────────
        // Net Take-Home Pay live preview
        // ─────────────────────────────────────────────────────────────────────
        private void UpdateNetPreview()
        {
            decimal gross   = ParseDecimal(GrossSalaryTextBox.Text);
            decimal bonus   = ParseDecimal(BonusTextBox.Text);
            decimal sss     = ParseDecimal(SSSTextBox.Text);
            decimal phic    = ParseDecimal(PhilhealthTextBox.Text);
            decimal hdmf    = ParseDecimal(PagibigTextBox.Text);
            decimal other   = ParseDecimal(OtherDeductionsTextBox.Text);
            decimal totalDed = sss + phic + hdmf + other;
            decimal net      = gross - totalDed + bonus;

            PreviewFormulaText.Text =
                $"Gross ₱{gross:N2}  −  Deductions ₱{totalDed:N2}  +  Bonus ₱{bonus:N2}";
            PreviewNetText.Text = $"₱{net:N2}";

            // Keep hidden field in sync for Save
            NetSalaryTextBox.Text = net.ToString("0.00");
        }

        // ─────────────────────────────────────────────────────────────────────
        // Auto-Compute PH Statutory Deductions button
        // ─────────────────────────────────────────────────────────────────────
        private void AutoCompute_Click(object sender, RoutedEventArgs e)
        {
            decimal gross = ParseDecimal(GrossSalaryTextBox.Text);
            if (gross <= 0)
            {
                MessageBox.Show(
                    "Enter Gross Salary first before auto-computing deductions.",
                    "Missing Gross Salary", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var (sss, philhealth, pagibig) = ComputePhStatutory(gross);

            _suspendRecalc = true;
            SSSTextBox.Text        = sss.ToString("0.00");
            PhilhealthTextBox.Text = philhealth.ToString("0.00");
            PagibigTextBox.Text    = pagibig.ToString("0.00");
            _suspendRecalc = false;

            UpdateNetPreview();
        }

        /// <summary>
        /// Philippine statutory contribution rates (2024–2026 schedules).
        /// SSS: 4.5% employee share (capped at ₱900 for ₱20,000+ monthly).
        /// PhilHealth: 2.5% employee share of monthly basic (half of 5% total).
        /// Pag-IBIG: flat ₱100 employee share (standard voluntary contribution).
        /// All amounts are for the semi-monthly period (÷ 2).
        /// </summary>
        private static (decimal sss, decimal philhealth, decimal pagibig) ComputePhStatutory(decimal semiMonthlyGross)
        {
            // Annualise to monthly for bracket math, then halve back
            decimal monthlyGross = semiMonthlyGross * 2m;

            // ── SSS (employee share = 4.5% of monthly salary credit, max ₱900) ──
            decimal sssMonthlyCap = 900m;
            decimal sssMonthly    = Math.Min(Math.Round(monthlyGross * 0.045m, 2), sssMonthlyCap);
            decimal sssSemi       = Math.Round(sssMonthly / 2m, 2);

            // ── PhilHealth (employee share = 2.5% of monthly, floor ₱250, cap ₱2,500) ──
            decimal phicMonthly   = Math.Round(monthlyGross * 0.025m, 2);
            phicMonthly           = Math.Max(250m, Math.Min(phicMonthly, 2500m));
            decimal phicSemi      = Math.Round(phicMonthly / 2m, 2);

            // ── Pag-IBIG (employee share flat ₱100/month → ₱50 semi-monthly) ──
            decimal pagibigSemi   = 50m;

            return (sssSemi, phicSemi, pagibigSemi);
        }

        // ─────────────────────────────────────────────────────────────────────
        // Employee ID focus-lost → auto-fill name, position, daily rate
        // ─────────────────────────────────────────────────────────────────────
        private void EmpIdTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(EmpIdTextBox.Text.Trim(), out var empId) || empId <= 0) return;

            var emp = _employees.FirstOrDefault(x => x.Id == empId);
            if (emp == null) return;

            // Auto-fill name if blank
            if (string.IsNullOrWhiteSpace(EmpNameTextBox.Text))
                EmpNameTextBox.Text = emp.FullName ?? string.Empty;

            SelectPositionForEmployee(emp);
            RecalculateDaysWorked();
        }

        private void SelectPositionForEmployee(EmployeeModel emp)
        {
            if (string.IsNullOrWhiteSpace(emp.Position)) return;

            foreach (ComboBoxItem item in PositionComboBox.Items)
            {
                // Match the first word of the item content (position name) against employee.Position
                var label = item.Content?.ToString() ?? string.Empty;
                if (label.StartsWith(emp.Position, StringComparison.OrdinalIgnoreCase))
                {
                    PositionComboBox.SelectedItem = item;
                    return;
                }
            }

            // Position not in presets — still try to fill the daily rate from employee record
            if (emp.SalaryPerDay.HasValue && emp.SalaryPerDay.Value > 0)
            {
                _suspendRecalc = true;
                DailyRateTextBox.Text = emp.SalaryPerDay.Value.ToString("0.00");
                _suspendRecalc = false;
                RecomputeGrossFromDaysAndRate();
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // Input validation — numeric only
        // ─────────────────────────────────────────────────────────────────────
        private void NumericOnly_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !e.Text.All(char.IsDigit);
        }

        private void DecimalOnly_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            var box   = (TextBox)sender;
            var after = box.Text.Insert(box.SelectionStart, e.Text);
            e.Handled = !decimal.TryParse(after, NumberStyles.Any, CultureInfo.InvariantCulture, out _);
        }

        // ─────────────────────────────────────────────────────────────────────
        // Cancel
        // ─────────────────────────────────────────────────────────────────────
        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            CloseRequested?.Invoke();
        }

        // ─────────────────────────────────────────────────────────────────────
        // Save
        // ─────────────────────────────────────────────────────────────────────
        private void Save_Click(object sender, RoutedEventArgs e)
        {
            // ── Validate required fields ───────────────────────────────────
            if (EmployeeComboBox.SelectedItem is not ComboBoxItem employeeItem ||
                employeeItem.Tag is not EmployeeModel selectedEmployee)
            {
                MessageBox.Show("Please select an employee.", "Validation",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                EmployeeComboBox.Focus();
                return;
            }

            var employeeId = selectedEmployee.Id;

            if (!TryGetDateInputs(out _, out var startDate, out var endDate))
            {
                MessageBox.Show("Please select both Period Start and Period End dates.", "Validation",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (endDate < startDate)
            {
                MessageBox.Show("Period End cannot be earlier than Period Start.", "Validation",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // ── Re-compute days from attendance (authoritative) ────────────
            int totalDaysWorked;
            try
            {
                totalDaysWorked = _attendanceService.GetWorkedDaysCount(employeeId, startDate, endDate);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Save: GetWorkedDaysCount failed: " + ex.Message);
                int.TryParse(DaysWorkedTextBox.Text, out totalDaysWorked);
            }
            DaysWorkedTextBox.Text = totalDaysWorked.ToString();

            // ── Build model ────────────────────────────────────────────────
            decimal gross   = ParseDecimal(GrossSalaryTextBox.Text);
            decimal sss     = ParseDecimal(SSSTextBox.Text);
            decimal phic    = ParseDecimal(PhilhealthTextBox.Text);
            decimal hdmf    = ParseDecimal(PagibigTextBox.Text);
            decimal other   = ParseDecimal(OtherDeductionsTextBox.Text);
            decimal bonus   = ParseDecimal(BonusTextBox.Text);
            decimal net     = gross - (sss + phic + hdmf + other) + bonus;

            var payroll = new PayrollModel
            {
                EmployeeId          = employeeId,
                EmployeeFullName    = EmpNameTextBox.Text.Trim(),
                StartDate           = startDate,
                EndDate             = endDate,
                TotalDaysWorked     = totalDaysWorked,
                GrossSalary         = Math.Round(gross,  2),
                SssDeduction        = Math.Round(sss,    2),
                PhilhealthDeduction = Math.Round(phic,   2),
                PagibigDeduction    = Math.Round(hdmf,   2),
                OtherDeductions     = Math.Round(other,  2),
                Bonus               = Math.Round(bonus,  2),
                NetSalary           = Math.Round(net,    2),
                BranchName          = BranchNameTextBox.Text,
                ShiftType           = ShiftTypeTextBox.Text
            };

            // ── Persist ────────────────────────────────────────────────────
            bool success;
            if (_isEditMode && _editingPayroll != null)
            {
                payroll.Id = _editingPayroll.Id;
                success = _payrollService.UpdatePayroll(payroll);
                if (!success)
                {
                    MessageBox.Show("Failed to update payroll record.", "Error",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
                MessageBox.Show("Payroll record updated successfully.", "Success",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                success = _payrollService.AddPayroll(payroll);
                if (!success)
                {
                    MessageBox.Show("Failed to save payroll record.", "Error",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
                MessageBox.Show("Payroll record saved successfully.", "Success",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }

            OnPayrollSaved?.Invoke();
            CloseRequested?.Invoke();
        }

        // ─────────────────────────────────────────────────────────────────────
        // Private helpers
        // ─────────────────────────────────────────────────────────────────────

        private bool TryGetDateInputs(out int employeeId, out DateTime start, out DateTime end)
        {
            employeeId = 0;
            start      = default;
            end        = default;

            int.TryParse(EmpIdTextBox.Text.Trim(), out employeeId);

            if (StartDatePicker.SelectedDate is not DateTime s) return false;
            if (EndDatePicker.SelectedDate   is not DateTime t) return false;

            start = s.Date;
            end   = t.Date;
            return true;
        }

        private static decimal ParseDecimal(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return 0m;
            return decimal.TryParse(text.Trim(), NumberStyles.Any,
                                    CultureInfo.InvariantCulture, out var v) ? v : 0m;
        }
    }
}
