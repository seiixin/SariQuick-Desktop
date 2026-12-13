using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SihyuPOSPayroll.Helpers;
using SihyuPOSPayroll.Models;
using SihyuPOSPayroll.Services;
using SihyuPOSPayroll.ViewModels;
using SihyuPOSPayroll.Views.Admin.Attendance;
using SihyuPOSPayroll.Views.Admin.Categories;
using SihyuPOSPayroll.Views.Admin.Dashboard;
using SihyuPOSPayroll.Views.Admin.Database;
using SihyuPOSPayroll.Views.Admin.Employees;
using SihyuPOSPayroll.Views.Admin.Inventory;
using SihyuPOSPayroll.Views.Admin.Payroll;
using SihyuPOSPayroll.Views.Admin.Payslip_Requests;
using SihyuPOSPayroll.Views.Admin.Permissions;
using SihyuPOSPayroll.Views.Admin.Positions;
using SihyuPOSPayroll.Views.Admin.Receipts;
using SihyuPOSPayroll.Views.Admin.Sales;
using SihyuPOSPayroll.Views.Admin.Utang;
using SihyuPOSPayroll.Views.Admin.Users;
using SihyuPOSPayroll.Views.Cashier.POS;
using SihyuPOSPayroll.Views.Employee.Attendance;
using SihyuPOSPayroll.Views.Employee.Payslip;

namespace SihyuPOSPayroll.Views.Layouts
{
    /// <summary>
    /// Interaction logic for MainLayout.xaml
    /// </summary>
    public partial class MainLayout : UserControl
    {
        // Tracks the sidebar visibility state
        private bool isSidebarVisible = true;
        private readonly OwnerNotificationService _notificationService = new();
        private readonly DispatcherTimer _notificationTimer;
        private readonly HashSet<string> _readNotificationKeys = new(StringComparer.Ordinal);
        private List<OwnerNotification> _currentNotifications = new();

        /// <summary>
        /// Initializes the MainLayout component.
        /// </summary>
        public MainLayout()
        {
            InitializeComponent();
            _notificationTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            _notificationTimer.Tick += (_, _) => RefreshNotifications();
            Loaded += MainLayout_Loaded;
            Unloaded += MainLayout_Unloaded;
        }

        private void MainLayout_Loaded(object sender, RoutedEventArgs e)
        {
            _readNotificationKeys.Clear();
            foreach (var key in _notificationService.GetReadNotificationKeys(Session.CurrentUserId))
                _readNotificationKeys.Add(key);

            RefreshNotifications();
            _notificationTimer.Start();
        }

        private void MainLayout_Unloaded(object sender, RoutedEventArgs e) => _notificationTimer.Stop();

        private void NotificationButton_Click(object sender, RoutedEventArgs e)
        {
            if (NotificationPopup.IsOpen)
            {
                NotificationPopup.IsOpen = false;
                return;
            }

            RefreshNotifications();
            NotificationPopup.IsOpen = true;
        }

        private void HelpGuideButton_Click(object sender, RoutedEventArgs e)
        {
            var view = (DataContext as SidebarViewModel)?.CurrentView;
            var guide = GetGuide(view);
            if (guide == null) return;

            new Components.HelpGuideWindow(guide.Value.Title, guide.Value.Pages, guide.Value.SettingsPage)
                .ShowGuide(Window.GetWindow(this));
        }

        private static (string Title, IReadOnlyList<Components.HelpGuidePage> Pages, string SettingsPage)? GetGuide(object? view)
        {
            var pages = (IEnumerable<(string Image, string Caption)> items) =>
                items.Select(item => new Components.HelpGuidePage(
                    $"pack://application:,,,/assets/{item.Image}", item.Caption)).ToArray();

            return view switch
            {
                Dashboard => ("Dashboard Help Guide", pages(new[] { ("dashboard-step-by-step.jpeg", "Dashboard overview") }), "dashboard"),
                POSView => ("POS Help Guide", pages(new[] { ("POS-step-by-step.jpeg", "Creating a sale and taking payment") }), "pos"),
                Sales => ("Sales Help Guide", pages(new[] { ("Sales-step-by-step-page1.jpeg", "Sales summary"), ("Sales-step-by-step-page2.jpeg", "Sales details and filters") }), "sales"),
                Inventory => ("Inventory Help Guide", pages(new[] { ("inventory-step-by-step.jpeg", "Getting started"), ("inventory-step-by-step-page2.jpeg", "Settings and barcode actions"), ("inventory-step-by-step-page3.jpeg", "Quick scan workflow"), ("inventory-step-by-step-page4.jpeg", "Inventory workflow continued"), ("excel-csv-step-by-step.jpeg", "Excel and CSV import/export") }), "inventory"),
                CategoriesView => ("Categories Help Guide", pages(new[] { ("categories-step-by-step.jpeg", "Managing product categories") }), "categories"),
                Employees => ("Employees Help Guide", pages(new[] { ("employees-step-by-step.jpeg", "Managing employee records") }), "employees"),
                Users => ("Users Help Guide", pages(new[] { ("users-step-by-step.jpeg", "Managing user accounts") }), "users"),
                Permissions => ("Roles and Permissions Help Guide", pages(new[] { ("role-and-permissions-step-by-step.jpeg", "Managing roles and permissions") }), "permissions"),
                Positions => ("Positions Help Guide", pages(new[] { ("positions-step-by-step-page3.jpeg", "Managing positions") }), "positions"),
                Database => ("Database Help Guide", pages(new[] { ("database-step-by-step.jpeg", "Database backup and maintenance") }), "database"),
                Receipts => ("Receipts Help Guide", pages(new[] { ("receipts-step-by-step-page1.jpeg", "Finding receipts"), ("receipts-step-by-step-page2.jpeg", "Receipt actions and exports") }), "receipts"),
                UtangLedger => ("Utang Ledger Help Guide", pages(new[] { ("utang-ledger-step-by-step-page1.jpeg", "Reviewing credit balances"), ("utang-ledger-step-by-step-page2.jpeg", "Recording a payment") }), "utang-ledger"),
                Payroll => ("Payroll Help Guide", pages(new[] { ("payroll-step-by-step.jpeg", "Managing payroll") }), "payroll"),
                AttendanceAdminView => ("Attendance Help Guide", pages(new[] { ("attendance-leave-step-by-step.jpeg", "Attendance and leave management"), ("work-sched-step-by-step-page1.jpeg", "Work schedules") }), "attendance"),
                AttendanceView => ("Attendance Help Guide", pages(new[] { ("attendance-leave-step-by-step.jpeg", "Clock-in and leave requests") }), "attendance"),
                Payslip => ("Payslip Requests Help Guide", pages(new[] { ("payslip-request-admin-step-by-step.jpeg", "Reviewing employee payslip requests") }), "payslip-admin"),
                PayslipView => ("Payslip Requests Help Guide", pages(new[] { ("payslip-request-employee-step-by-step.jpeg", "Submitting a payslip request") }), "payslip-employee"),
                _ => null
            };
        }

        private void RefreshNotifications_Click(object sender, RoutedEventArgs e) => RefreshNotifications();

        private void MarkAllRead_Click(object sender, RoutedEventArgs e)
        {
            foreach (var notification in _currentNotifications)
            {
                _readNotificationKeys.Add(NotificationKey(notification));
                _notificationService.MarkAsRead(notification, Session.CurrentUserId);
            }

            RenderNotifications();
        }

        private void RefreshNotifications()
        {
            _currentNotifications = _notificationService.GetNotifications();
            RenderNotifications();
        }

        private void RenderNotifications()
        {
            var notifications = _currentNotifications;
            NotificationList.Items.Clear();
            foreach (var notification in notifications)
                NotificationList.Items.Add(CreateNotificationRow(notification));

            var unreadCount = notifications.Count(n => !_readNotificationKeys.Contains(NotificationKey(n)));
            NotificationBadge.Visibility = unreadCount > 0 ? Visibility.Visible : Visibility.Collapsed;
            NotificationBadgeText.Text = unreadCount > 9 ? "9+" : unreadCount.ToString();
            MarkAllReadButton.IsEnabled = unreadCount > 0;
        }

        private FrameworkElement CreateNotificationRow(OwnerNotification notification)
        {
            var (color, softColor, icon, label) = notification.Severity switch
            {
                OwnerNotificationSeverity.Critical => ("#DC2626", "#FEF2F2", "!", "Critical"),
                OwnerNotificationSeverity.Warning => ("#D97706", "#FFFBEB", "!", "Warning"),
                _ => ("#15803D", "#ECFDF5", "i", "Information")
            };

            var panel = new Grid { Margin = new Thickness(0) };
            panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var iconBorder = new Border
            {
                Width = 30,
                Height = 30,
                CornerRadius = new CornerRadius(9),
                Background = Brush(softColor),
                VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock
                {
                    Text = icon,
                    FontSize = 15,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brush(color),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetColumn(iconBorder, 0);
            panel.Children.Add(iconBorder);

            var content = new StackPanel { Margin = new Thickness(10, 0, 8, 0) };
            var title = new TextBlock
            {
                Text = notification.Title,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush("#111827")
            };
            var message = new TextBlock
            {
                Text = notification.Message,
                FontSize = 11,
                Foreground = Brush("#475569"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0)
            };
            var severity = new TextBlock
            {
                Text = label.ToUpperInvariant(),
                FontSize = 9,
                FontWeight = FontWeights.Bold,
                Foreground = Brush(color),
                Margin = new Thickness(0, 6, 0, 0)
            };
            content.Children.Add(title);
            content.Children.Add(message);
            content.Children.Add(severity);

            if (!_readNotificationKeys.Contains(NotificationKey(notification)))
            {
                var markRead = new Button
                {
                    Content = "Mark as read",
                    Tag = NotificationKey(notification),
                    Style = (Style)FindResource("SecondaryButton"),
                    Padding = new Thickness(8, 4, 8, 4),
                    FontSize = 10,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 2, 0, 0)
                };
                markRead.Click += MarkNotificationRead_Click;
                Grid.SetColumn(markRead, 2);
                panel.Children.Add(markRead);
            }

            Grid.SetColumn(content, 1);
            panel.Children.Add(content);

            var row = new Border
            {
                BorderBrush = Brush("#E2E8F0"),
                BorderThickness = new Thickness(1),
                Background = Brush(_readNotificationKeys.Contains(NotificationKey(notification)) ? "#FFFFFF" : softColor),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(11, 10, 11, 10),
                Margin = new Thickness(0, 0, 0, 8),
                Cursor = Cursors.Hand,
                Tag = notification,
                Child = panel
            };

            row.MouseLeftButtonUp += NotificationRow_Click;
            return row;
        }

        private static SolidColorBrush Brush(string hex) =>
            new((Color)ColorConverter.ConvertFromString(hex));

        private void MarkNotificationRead_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is string key)
            {
                _readNotificationKeys.Add(key);
                var notification = _currentNotifications.FirstOrDefault(n => NotificationKey(n) == key);
                if (notification != null)
                    _notificationService.MarkAsRead(notification, Session.CurrentUserId);

                RenderNotifications();
            }
        }

        private void NotificationRow_Click(object sender, MouseButtonEventArgs e)
        {
            // Do not open the details dialog when the dedicated Mark as read button is clicked.
            if (e.OriginalSource is DependencyObject source && FindParent<Button>(source) != null)
                return;

            if (sender is Border { Tag: OwnerNotification notification })
            {
                var severity = notification.Severity switch
                {
                    OwnerNotificationSeverity.Critical => "Critical",
                    OwnerNotificationSeverity.Warning => "Warning",
                    _ => "Information"
                };

                MessageBox.Show(
                    $"{notification.Message}\n\nSeverity: {severity}\nGenerated: {notification.CreatedAt:MMM d, yyyy h:mm tt}",
                    notification.Title,
                    MessageBoxButton.OK,
                    notification.Severity == OwnerNotificationSeverity.Critical
                        ? MessageBoxImage.Error
                        : notification.Severity == OwnerNotificationSeverity.Warning
                            ? MessageBoxImage.Warning
                            : MessageBoxImage.Information);
            }
        }

        private static T? FindParent<T>(DependencyObject? element) where T : DependencyObject
        {
            while (element != null)
            {
                if (element is T match) return match;
                element = System.Windows.Media.VisualTreeHelper.GetParent(element);
            }

            return null;
        }

        private static string NotificationKey(OwnerNotification notification)
            => OwnerNotificationService.NotificationKey(notification);

        /// <summary>
        /// Handles the sidebar toggle button click.
        /// Shows or hides the sidebar and adjusts the column width.
        /// </summary>
        private void ToggleSidebar_Click(object sender, RoutedEventArgs e)
        {
            isSidebarVisible = !isSidebarVisible;

            if (SidebarControl != null && SidebarColumn != null)
            {
                SidebarControl.Visibility = isSidebarVisible ? Visibility.Visible : Visibility.Collapsed;
                SidebarColumn.Width = isSidebarVisible ? new GridLength(250) : new GridLength(0);
            }

            // Flip the arrow icon: ← when open, → when collapsed
            if (ToggleIcon != null)
                ToggleIcon.Text = isSidebarVisible ? "‹" : "›";

            if (SidebarToggleBtn != null)
                SidebarToggleBtn.ToolTip = isSidebarVisible ? "Collapse sidebar" : "Expand sidebar";
        }
    }
}
