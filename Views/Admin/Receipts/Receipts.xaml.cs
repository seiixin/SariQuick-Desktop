using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SihyuPOSPayroll.Models;
using SihyuPOSPayroll.ViewModels;

namespace SihyuPOSPayroll.Views.Admin.Receipts
{
    public partial class Receipts : UserControl
    {
        public Receipts()
        {
            InitializeComponent();
            // Set VM in code-behind to avoid XAML CLR-type resolution issues during partial builds
            DataContext = new ReceiptsViewModel();
        }

        private void SettingsBtn_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.ContextMenu != null)
            {
                btn.ContextMenu.PlacementTarget = btn;
                btn.ContextMenu.IsOpen = true;
            }
        }

        private void ReceiptsGrid_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (FindVisualParent<Button>(e.OriginalSource as DependencyObject) != null)
                return;

            var row = FindVisualParent<DataGridRow>(e.OriginalSource as DependencyObject);
            if (row == null) return;

            var expand = row.DetailsVisibility != Visibility.Visible;
            row.DetailsVisibility = expand ? Visibility.Visible : Visibility.Collapsed;
            ApplyReceiptRowVisual(row);
            foreach (var arrow in FindVisualChildren<TextBlock>(row).Where(t => Equals(t.Tag, "ReceiptArrow")))
                arrow.Text = expand ? "⌄" : "›";
        }

        private void ReceiptRow_MouseEnter(object sender, MouseEventArgs e)
        {
            if (sender is DataGridRow row && row.DetailsVisibility != Visibility.Visible && !row.IsSelected)
            {
                row.Background = new SolidColorBrush(Color.FromRgb(6, 95, 70));
                row.Foreground = Brushes.White;
            }
        }

        private void ReceiptRow_MouseLeave(object sender, MouseEventArgs e)
        {
            if (sender is DataGridRow row)
                ApplyReceiptRowVisual(row);
        }

        private void ReceiptRow_Selected(object sender, RoutedEventArgs e)
        {
            if (sender is DataGridRow row)
                ApplyReceiptRowVisual(row);
        }

        private void ReceiptRow_Unselected(object sender, RoutedEventArgs e)
        {
            if (sender is DataGridRow row)
                ApplyReceiptRowVisual(row);
        }

        private static void ApplyReceiptRowVisual(DataGridRow row)
        {
            if (row.Item is ReceiptsModel { IsVoided: true })
            {
                row.Background = new SolidColorBrush(Color.FromRgb(255, 241, 242));
                row.Foreground = new SolidColorBrush(Color.FromRgb(159, 18, 57));
                return;
            }

            var isOpen = row.DetailsVisibility == Visibility.Visible;
            if (isOpen || row.IsSelected)
            {
                row.Background = new SolidColorBrush(Color.FromRgb(236, 253, 245));
                row.Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85));
            }
            else
            {
                row.Background = Brushes.White;
                row.Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105));
            }
        }

        private static T? FindVisualParent<T>(DependencyObject? child) where T : DependencyObject
        {
            while (child != null)
            {
                if (child is T match) return match;
                child = VisualTreeHelper.GetParent(child);
            }
            return null;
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
    }
}
