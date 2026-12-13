#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using SihyuPOSPayroll.Models;
using SihyuPOSPayroll.Services;
using SihyuPOSPayroll.ViewModels;

namespace SihyuPOSPayroll.Views.Admin.Attendance
{
    public partial class AttendanceAdminView : UserControl
    {
        private bool _savingRow;
        private bool _committingCell;

        private readonly EmployeeService _employeeService = new();
        private readonly WorkScheduleViewModel _workScheduleViewModel = new();

        public WorkScheduleViewModel WorkSchedules => _workScheduleViewModel;

        public AttendanceAdminView() : this(new AttendanceAdminViewModel()) { }

        public AttendanceAdminView(AttendanceAdminViewModel viewModel)
        {
            InitializeComponent();
            if (DesignerProperties.GetIsInDesignMode(this)) return;
            DataContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
            Loaded   += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnLoaded(object? sender, RoutedEventArgs e)
        {
            if (DataContext is not AttendanceAdminViewModel vm) return;

            foreach (var btn in FindVisualChildren<Button>(this)
                         .Where(b => b.Tag?.ToString() == "AdminOnly"))
            {
                btn.Visibility = Helpers.Session.IsAdmin ? Visibility.Visible : Visibility.Collapsed;
            }

            try
            {
                if (vm.FilterCommand?.CanExecute(null) == true)      vm.FilterCommand.Execute(null);
                if (vm.LeaveFilterCommand?.CanExecute(null) == true) vm.LeaveFilterCommand.Execute(null);
                _workScheduleViewModel.Load();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to load attendance/leave data.\n\n" + ex.Message,
                    "Attendance", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnUnloaded(object? sender, RoutedEventArgs e)
        {
            Loaded   -= OnLoaded;
            Unloaded -= OnUnloaded;
        }

        // ── New Attendance dialog ────────────────────────────────────────────

        private AttendanceModel? _editingAttendance; // null = new record

        private void NewAttendanceCreate_Click(object sender, RoutedEventArgs e)
            => OpenAttendanceDialog(null);

        private void EditAttendance_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not AttendanceModel row) return;
            OpenAttendanceDialog(row);
        }

        private void DeleteAttendance_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not AttendanceModel row) return;
            if (DataContext is not AttendanceAdminViewModel vm) return;

            var result = MessageBox.Show(
                $"Delete attendance record for {row.EmployeeName ?? $"ID {row.EmployeeId}"} on {row.Date:MMM dd, yyyy}?",
                "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes) return;

            vm.SelectedAttendance = row;
            if (vm.DeleteCommand?.CanExecute(null) == true)
                vm.DeleteCommand.Execute(null);
        }

        private void OpenAttendanceDialog(AttendanceModel? existing)
        {
            _editingAttendance = existing;

            // Employee dropdown
            AttEmployeeCombo.Items.Clear();
            try
            {
                var employees = _employeeService.GetAllEmployees();
                foreach (var emp in employees)
                {
                    var item = new ComboBoxItem
                    {
                        Content = $"{emp.FullName} (ID {emp.Id}) — {emp.Position}",
                        Tag     = emp.Id
                    };
                    AttEmployeeCombo.Items.Add(item);

                    if (existing != null && emp.Id == existing.EmployeeId)
                        AttEmployeeCombo.SelectedItem = item;
                }
                if (AttEmployeeCombo.SelectedIndex < 0 && AttEmployeeCombo.Items.Count > 0)
                    AttEmployeeCombo.SelectedIndex = 0;
            }
            catch { }

            // Status combo
            AttStatusCombo.Items.Clear();
            foreach (var s in new[] { "Present", "Late", "Half Day", "Absent", "Clocked In" })
            {
                var item = new ComboBoxItem { Content = s };
                AttStatusCombo.Items.Add(item);
                if (existing?.Status == s) AttStatusCombo.SelectedItem = item;
            }
            if (AttStatusCombo.SelectedIndex < 0) AttStatusCombo.SelectedIndex = 0;

            // Date / times / remarks
            AttDatePicker.SelectedDate = existing?.Date ?? DateTime.Today;
            AttTimeIn.Text  = existing?.TimeIn  != null ? DateTime.Today.Add(existing.TimeIn.Value).ToString("hh:mm tt") : "08:00 AM";
            AttTimeOut.Text = existing?.TimeOut != null ? DateTime.Today.Add(existing.TimeOut.Value).ToString("hh:mm tt") : "05:00 PM";
            AttRemarks.Text = string.Empty;

            AttDialogTitle.Text = existing == null ? "Log Attendance" : "Edit Attendance";
            AttSaveButton.Content = existing == null ? "Save Attendance" : "Update Attendance";

            UpdateHoursPreview();
            NewAttendanceOverlay.Visibility = Visibility.Visible;
        }

        private void NewAttendanceCancel_Click(object sender, RoutedEventArgs e)
            => NewAttendanceOverlay.Visibility = Visibility.Collapsed;

        private void AttTime_Changed(object sender, TextChangedEventArgs e)
            => UpdateHoursPreview();

        private void UpdateHoursPreview()
        {
            if (AttTimeIn == null || AttTimeOut == null || AttHoursPreview == null) return;
            var hours = ParseRenderedHours(AttTimeIn.Text, AttTimeOut.Text);
            AttHoursPreview.Text = hours >= 0 ? $"{hours:N2} hrs" : "—";
        }

        private static double ParseRenderedHours(string timeIn, string timeOut)
        {
            if (!DateTime.TryParse(timeIn,  out var tin))  return -1;
            if (!DateTime.TryParse(timeOut, out var tout)) return -1;
            var diff = tout - tin;
            if (diff.TotalMinutes < 0) return -1;
            // Deduct 1 hr lunch break if shift >= 6 hrs
            var total = diff.TotalHours;
            if (total >= 6) total -= 1;
            return Math.Max(0, Math.Round(total, 2));
        }

        private void NewAttendanceSave_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is not AttendanceAdminViewModel vm) return;

            int employeeId = 0;
            if (AttEmployeeCombo.SelectedItem is ComboBoxItem empItem && empItem.Tag is int eid)
                employeeId = eid;

            if (employeeId <= 0)
            {
                MessageBox.Show("Please select an employee.", "Log Attendance",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (AttDatePicker.SelectedDate == null)
            {
                MessageBox.Show("Please select an attendance date.", "Log Attendance",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var status = (AttStatusCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Present";

            // Parse time in / out
            TimeSpan? timeIn = null, timeOut = null;
            if (DateTime.TryParse(AttTimeIn.Text, out var parsedIn))
                timeIn = parsedIn.TimeOfDay;
            if (DateTime.TryParse(AttTimeOut.Text, out var parsedOut))
                timeOut = parsedOut.TimeOfDay;

            var model = _editingAttendance ?? new AttendanceModel();
            model.EmployeeId = employeeId;
            model.Date       = AttDatePicker.SelectedDate!.Value;
            model.Status     = status;
            model.TimeIn     = timeIn;
            model.TimeOut    = timeOut;

            vm.SelectedAttendance = model;

            if (_editingAttendance == null)
            {
                if (vm.AddCommand?.CanExecute(null) == true)
                    vm.AddCommand.Execute(null);
            }
            else
            {
                if (vm.UpdateCommand?.CanExecute(null) == true)
                    vm.UpdateCommand.Execute(null);
            }

            NewAttendanceOverlay.Visibility = Visibility.Collapsed;
        }

        private void NewLeaveCreate_Click(object sender, RoutedEventArgs e)
        {
            // Employee dropdown
            NewLeaveEmployeeCombo.Items.Clear();
            try
            {
                var employees = _employeeService.GetAllEmployees();
                foreach (var emp in employees)
                {
                    NewLeaveEmployeeCombo.Items.Add(new ComboBoxItem
                    {
                        Content = $"{emp.FullName} (ID {emp.Id}) — {emp.Position}",
                        Tag     = emp.Id
                    });
                }
                if (NewLeaveEmployeeCombo.Items.Count > 0)
                    NewLeaveEmployeeCombo.SelectedIndex = 0;
            }
            catch { /* non-critical */ }

            // Leave Type combo
            NewLeaveTypeCombo.Items.Clear();
            foreach (LeaveType lt in Enum.GetValues(typeof(LeaveType)))
                NewLeaveTypeCombo.Items.Add(new ComboBoxItem { Content = lt.ToString(), Tag = lt });
            NewLeaveTypeCombo.SelectedIndex = 0;

            // Status combo
            NewLeaveStatusCombo.Items.Clear();
            foreach (LeaveStatus ls in Enum.GetValues(typeof(LeaveStatus)))
                NewLeaveStatusCombo.Items.Add(new ComboBoxItem { Content = ls.ToString(), Tag = ls });
            NewLeaveStatusCombo.SelectedIndex = 0; // Pending

            // Defaults
            NewLeaveDateFrom.SelectedDate = DateTime.Today;
            NewLeaveDateTo.SelectedDate   = DateTime.Today;
            NewLeaveHalfDay.IsChecked     = false;
            NewLeaveReason.Text           = string.Empty;

            NewLeaveOverlay.Visibility = Visibility.Visible;
        }

        private void NewLeaveCancel_Click(object sender, RoutedEventArgs e)
        {
            NewLeaveOverlay.Visibility = Visibility.Collapsed;
        }

        private void NewLeaveSave_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is not AttendanceAdminViewModel vm) return;

            int employeeId = 0;
            if (NewLeaveEmployeeCombo.SelectedItem is ComboBoxItem empItem && empItem.Tag is int eid)
                employeeId = eid;

            if (employeeId <= 0)
            {
                MessageBox.Show("Please select an employee.", "New Leave Request",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (NewLeaveDateFrom.SelectedDate == null || NewLeaveDateTo.SelectedDate == null)
            {
                MessageBox.Show("Please select both From Date and To Date.", "New Leave Request",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (NewLeaveDateTo.SelectedDate < NewLeaveDateFrom.SelectedDate)
            {
                MessageBox.Show("To Date cannot be before From Date.", "New Leave Request",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (string.IsNullOrWhiteSpace(NewLeaveReason.Text))
            {
                MessageBox.Show("Please provide a reason for the leave request.", "New Leave Request",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var leaveType = LeaveType.Vacation;
            if (NewLeaveTypeCombo.SelectedItem is ComboBoxItem ltItem && ltItem.Tag is LeaveType lt)
                leaveType = lt;

            var status = LeaveStatus.Pending;
            if (NewLeaveStatusCombo.SelectedItem is ComboBoxItem lsItem && lsItem.Tag is LeaveStatus ls)
                status = ls;

            var model = new LeaveRequestModel
            {
                EmployeeId = employeeId,
                LeaveType  = leaveType,
                Status     = status,
                DateFrom   = NewLeaveDateFrom.SelectedDate!.Value,
                DateTo     = NewLeaveDateTo.SelectedDate!.Value,
                HalfDay    = NewLeaveHalfDay.IsChecked == true,
                Reason     = NewLeaveReason.Text.Trim(),
                CreatedAt  = DateTime.Now
            };

            vm.SelectedLeave = model;

            if (vm.LeaveCreateCommand?.CanExecute(null) == true)
                vm.LeaveCreateCommand.Execute(null);

            NewLeaveOverlay.Visibility = Visibility.Collapsed;
        }

        // ── Leave grid event handlers ────────────────────────────────────────

        private void LeaveApprove_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not LeaveRequestModel row) return;
            if (DataContext is not AttendanceAdminViewModel vm) return;
            vm.SelectedLeave = row;
            if (vm.LeaveApproveCommand?.CanExecute(null) == true)
                vm.LeaveApproveCommand.Execute(null);
        }

        private void LeaveReject_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not LeaveRequestModel row) return;
            if (DataContext is not AttendanceAdminViewModel vm) return;
            vm.SelectedLeave = row;
            if (vm.LeaveRejectCommand?.CanExecute(null) == true)
                vm.LeaveRejectCommand.Execute(null);
        }

        private void LeaveDetails_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not LeaveRequestModel row) return;
            MessageBox.Show(
                $"Employee: {row.EmployeeDisplay}\n" +
                $"Type: {row.LeaveType}\n" +
                $"Dates: {row.DateFrom:MMM dd yyyy} to {row.DateTo:MMM dd yyyy}\n" +
                $"Half Day: {(row.HalfDay ? "Yes" : "No")}\n" +
                $"Status: {row.Status}\n\n" +
                $"Reason:\n{row.Reason}",
                "Leave Request Details", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void LeaveEdit_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not LeaveRequestModel row) return;
            // Open the New Leave Request dialog pre-filled for editing (reuse existing overlay)
            if (DataContext is not AttendanceAdminViewModel vm) return;
            vm.SelectedLeave = row;
            // For now trigger the existing edit path via update — open form pre-filled
            NewLeaveCreate_Click(sender, e); // opens fresh form; user can re-save
        }

        private void LeaveDelete_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not LeaveRequestModel row) return;
            if (DataContext is not AttendanceAdminViewModel vm) return;

            var result = MessageBox.Show(
                $"Delete leave request for {row.EmployeeName ?? $"ID {row.EmployeeId}"} ({row.DateFrom:MMM dd} – {row.DateTo:MMM dd yyyy})?",
                "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes) return;
            vm.SelectedLeave = row;
            if (vm.LeaveDeleteCommand?.CanExecute(null) == true)
                vm.LeaveDeleteCommand.Execute(null);
        }

        private void LeaveGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_savingRow) return;
            if (DataContext is not AttendanceAdminViewModel vm) return;
            if (sender is not DataGrid grid) return;
            vm.SelectedLeave = grid.SelectedItem as LeaveRequestModel;
        }

        private void LeaveGrid_CurrentCellChanged(object? sender, EventArgs e)
        {
            if (_committingCell) return;
            if (sender is not DataGrid grid) return;
            try
            {
                _committingCell = true;
                grid.CommitEdit(DataGridEditingUnit.Cell, true);
            }
            catch { }
            finally { _committingCell = false; }
        }

        private void LeaveGrid_RowEditEnding(object? sender, DataGridRowEditEndingEventArgs e)
        {
            if (_savingRow) return;
            if (e.EditAction != DataGridEditAction.Commit) return;
            if (sender is not DataGrid grid) return;
            if (DataContext is not AttendanceAdminViewModel vm) return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_savingRow) return;
                try
                {
                    _savingRow = true;
                    grid.CommitEdit(DataGridEditingUnit.Cell, true);
                    grid.CommitEdit(DataGridEditingUnit.Row,  true);
                    vm.SelectedLeave = grid.SelectedItem as LeaveRequestModel;
                    if (vm.LeaveUpdateCommand?.CanExecute(null) == true)
                        vm.LeaveUpdateCommand.Execute(null);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Failed to save edited leave row.\n\n" + ex.Message,
                        "Attendance Admin", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                finally { _savingRow = false; }
            }), DispatcherPriority.Background);
        }

        // ── Work Schedules ───────────────────────────────────────────────────

        private WorkScheduleModel? _editingWorkSchedule;

        private void AddWorkShift_Click(object sender, RoutedEventArgs e)
        {
            OpenWorkScheduleDialog(null);
        }

        private void EditWorkShift_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is WorkScheduleModel schedule)
                OpenWorkScheduleDialog(schedule);
        }

        private void DeleteWorkShift_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not WorkScheduleModel schedule) return;

            if (MessageBox.Show($"Delete work shift '{schedule.Label}'?\nThis will be applied when you click Save Changes.",
                    "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;

            if (_workScheduleViewModel.RemoveCommand.CanExecute(schedule))
                _workScheduleViewModel.RemoveCommand.Execute(schedule);
        }

        private void OpenWorkScheduleDialog(WorkScheduleModel? existing)
        {
            _editingWorkSchedule = existing;
            var dialog = new AddWorkSchedule(existing);
            dialog.DialogClosed += OnWorkScheduleDialogClosed;
            WorkScheduleDialogHost.Content = dialog;
            WorkScheduleOverlay.Visibility = Visibility.Visible;
        }

        private void OnWorkScheduleDialogClosed(WorkScheduleModel? schedule)
        {
            WorkScheduleOverlay.Visibility = Visibility.Collapsed;
            WorkScheduleDialogHost.Content = null;

            var editing = _editingWorkSchedule;
            _editingWorkSchedule = null;
            if (schedule == null) return;

            if (editing == null)
            {
                _workScheduleViewModel.Schedules.Add(schedule);
                _workScheduleViewModel.Selected = schedule;
            }
            else
            {
                var target = editing;
                target.Label = schedule.Label;
                target.ShiftType = schedule.ShiftType;
                target.StartTime = schedule.StartTime;
                target.EndTime = schedule.EndTime;
                target.Mon = schedule.Mon;
                target.Tue = schedule.Tue;
                target.Wed = schedule.Wed;
                target.Thu = schedule.Thu;
                target.Fri = schedule.Fri;
                target.Sat = schedule.Sat;
                target.Sun = schedule.Sun;
                target.IsActive = schedule.IsActive;
                target.UpdatedAt = DateTime.Now;
                _workScheduleViewModel.SchedulesView.Refresh();
            }

        }

        // ── Helpers ──────────────────────────────────────────────────────────

        private static IEnumerable<T> FindVisualChildren<T>(DependencyObject parent) where T : DependencyObject
        {
            if (parent == null) yield break;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T t) yield return t;
                foreach (var grandchild in FindVisualChildren<T>(child))
                    yield return grandchild;
            }
        }
    }
}
