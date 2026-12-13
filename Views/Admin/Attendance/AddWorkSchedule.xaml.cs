#nullable enable
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SihyuPOSPayroll.Models;

namespace SihyuPOSPayroll.Views.Admin.Attendance
{
    public partial class AddWorkSchedule : UserControl
    {
        public event Action<WorkScheduleModel?>? DialogClosed;

        public AddWorkSchedule(WorkScheduleModel? existing = null)
        {
            InitializeComponent();
            if (existing != null)
            {
                DialogTitle.Text = "Edit Work Schedule";
                SaveButton.Content = "Update Schedule";
                Populate(existing);
            }
            PreviewKeyDown += OnPreviewKeyDown;
            LabelTextBox.Focus();
        }

        private void Populate(WorkScheduleModel schedule)
        {
            LabelTextBox.Text = schedule.Label;
            ShiftTypeComboBox.SelectedIndex = schedule.ShiftType == "Night" ? 1 : schedule.ShiftType == "Custom" ? 2 : 0;
            StartTimeBox.Text = DateTime.Today.Add(schedule.StartTime).ToString("h:mm tt");
            EndTimeBox.Text = DateTime.Today.Add(schedule.EndTime).ToString("h:mm tt");
            MonToggle.IsChecked = schedule.Mon;
            TueToggle.IsChecked = schedule.Tue;
            WedToggle.IsChecked = schedule.Wed;
            ThuToggle.IsChecked = schedule.Thu;
            FriToggle.IsChecked = schedule.Fri;
            SatToggle.IsChecked = schedule.Sat;
            SunToggle.IsChecked = schedule.Sun;
            ActiveToggle.IsChecked = schedule.IsActive;
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close(null);
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e) => Close(null);

        private void ShiftType_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (StartTimeBox == null || EndTimeBox == null) return;

            var shift = (ShiftTypeComboBox.SelectedItem as ComboBoxItem)?.Content?.ToString();
            if (shift == "Morning")
            {
                StartTimeBox.Text = "9:00 AM";
                EndTimeBox.Text = "5:00 PM";
            }
            else if (shift == "Night")
            {
                StartTimeBox.Text = "10:00 PM";
                EndTimeBox.Text = "6:00 AM";
            }
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            ValidationText.Visibility = Visibility.Collapsed;

            if (string.IsNullOrWhiteSpace(LabelTextBox.Text))
            {
                ShowValidation("Please enter a schedule name.");
                LabelTextBox.Focus();
                return;
            }

            if (!AnyDaySelected())
            {
                ShowValidation("Please select at least one working day.");
                return;
            }

            if (!TryParseTime(StartTimeBox.Text, out var startTime) ||
                !TryParseTime(EndTimeBox.Text, out var endTime))
            {
                ShowValidation("Use a valid time format, for example 9:00 AM or 10:30 PM.");
                return;
            }

            var schedule = new WorkScheduleModel
            {
                Label = LabelTextBox.Text.Trim(),
                ShiftType = (ShiftTypeComboBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Custom",
                StartTime = startTime,
                EndTime = endTime,
                Mon = MonToggle.IsChecked == true,
                Tue = TueToggle.IsChecked == true,
                Wed = WedToggle.IsChecked == true,
                Thu = ThuToggle.IsChecked == true,
                Fri = FriToggle.IsChecked == true,
                Sat = SatToggle.IsChecked == true,
                Sun = SunToggle.IsChecked == true,
                IsActive = ActiveToggle.IsChecked == true,
                UpdatedAt = DateTime.Now
            };

            Close(schedule);
        }

        private bool AnyDaySelected()
            => MonToggle.IsChecked == true || TueToggle.IsChecked == true ||
               WedToggle.IsChecked == true || ThuToggle.IsChecked == true ||
               FriToggle.IsChecked == true || SatToggle.IsChecked == true ||
               SunToggle.IsChecked == true;

        private static bool TryParseTime(string text, out TimeSpan time)
        {
            if (DateTime.TryParse(text?.Trim(), CultureInfo.CurrentCulture,
                    DateTimeStyles.AllowWhiteSpaces, out var value))
            {
                time = value.TimeOfDay;
                return true;
            }

            time = default;
            return false;
        }

        private void ShowValidation(string message)
        {
            ValidationText.Text = message;
            ValidationText.Visibility = Visibility.Visible;
        }

        private void Close(WorkScheduleModel? schedule)
        {
            DialogClosed?.Invoke(schedule);
        }
    }
}
