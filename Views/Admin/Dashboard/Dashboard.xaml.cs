using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SihyuPOSPayroll.Services;
using SihyuPOSPayroll.ViewModels;
using SihyuPOSPayroll.Views.Dialogs;
using InventoryPage = SihyuPOSPayroll.Views.Admin.Inventory.Inventory;
using SalesPage = SihyuPOSPayroll.Views.Admin.Sales.Sales;

namespace SihyuPOSPayroll.Views.Admin.Dashboard
{
    public partial class Dashboard : UserControl
    {
        private DashboardViewModel Vm => (DashboardViewModel)DataContext;

        public Dashboard()
        {
            InitializeComponent();
            DataContext = new DashboardViewModel();
            Loaded += async (_, _) => await Vm.LoadDataAsync();
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e)
            => await Vm.LoadDataAsync();

        private void SalesAnalyticsShortcut_Click(object sender, RoutedEventArgs e)
        {
            if (GetShell() is not { } shell) return;
            shell.Navigate("sales");
            if (shell.CurrentView is SalesPage sales) sales.OpenAnalyticsTab();
        }

        private void InventoryAnalyticsShortcut_Click(object sender, RoutedEventArgs e)
        {
            if (GetShell() is not { } shell) return;
            shell.Navigate("inventory");
            if (shell.CurrentView is InventoryPage inventory) inventory.OpenAnalyticsTab();
        }

        private void RenameStoreShortcut_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new RenameStoreDialog(SettingsService.Instance.StoreName);
            var window = Window.GetWindow(this);
            if (window != null) dialog.Owner = window;

            var previousOpacity = window?.Opacity ?? 1.0;
            if (window != null)
                window.Opacity = 0.45;

            bool accepted;
            try
            {
                accepted = dialog.ShowDialog() == true;
            }
            finally
            {
                if (window != null)
                    window.Opacity = previousOpacity;
            }

            if (accepted && !string.IsNullOrWhiteSpace(dialog.NewName))
                SettingsService.Instance.SaveStoreName(dialog.NewName);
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

        // Redirect wheel events from the DataGrid's own internal ScrollViewer
        // up to our outer MinimalistScrollViewer so the thin thumb actually moves.
        private void RecentOrdersGrid_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (!e.Handled)
            {
                e.Handled = true;
                var args = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
                {
                    RoutedEvent = UIElement.MouseWheelEvent,
                    Source      = sender,
                };
                RecentOrdersScroller.RaiseEvent(args);
            }
        }

        private void MonthlyPill_Click(object sender, MouseButtonEventArgs e)
            => Vm.IsMonthlyMode = true;

        private void YearlyPill_Click(object sender, MouseButtonEventArgs e)
            => Vm.IsYearlyMode = true;
    }
}
