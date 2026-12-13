#nullable enable
using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SihyuPOSPayroll.Helpers;
using SihyuPOSPayroll.Models;
using SihyuPOSPayroll.Services;
using SihyuPOSPayroll.Views.Admin.Users;
using SihyuPOSPayroll.Views.Layouts;

namespace SihyuPOSPayroll.ViewModels
{
    public class LoginViewModel : INotifyPropertyChanged
    {
        // Win32: enable dark title bar on Windows 10/11
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private string? _email;
        private string? _password;
        private string? _errorMessage;
        private bool    _isBusy;

        // ── Bound properties ──────────────────────────────────────────────────

        public string? Email
        {
            get => _email;
            set { _email = value; OnPropertyChanged(); }
        }

        public string? Password
        {
            get => _password;
            set { _password = value; OnPropertyChanged(); }
        }

        public string? ErrorMessage
        {
            get => _errorMessage;
            set { _errorMessage = value; OnPropertyChanged(); }
        }

        /// <summary>True while the login request is in flight (disables the button).</summary>
        public bool IsBusy
        {
            get => _isBusy;
            set { _isBusy = value; OnPropertyChanged(); }
        }

        // ── Commands ──────────────────────────────────────────────────────────

        public ICommand LoginCommand { get; }

        // ── Services ──────────────────────────────────────────────────────────

        /// <summary>
        /// AuthService is the single entry point for authentication.
        /// DatabaseService is kept for the Menu/Inventory methods that have not
        /// yet been migrated to SQLite.
        /// </summary>
        private readonly AuthService _authService;

        // ── Constructor ───────────────────────────────────────────────────────

        public LoginViewModel()
        {
            _authService = new AuthService();
            LoginCommand = new RelayCommand(Login, _ => !IsBusy);
        }

        // ── Login logic ───────────────────────────────────────────────────────

        private void Login(object? parameter)
        {
            ErrorMessage = string.Empty;

            var emailInput    = Email?.Trim()  ?? string.Empty;
            var passwordInput = Password       ?? string.Empty;

            if (string.IsNullOrWhiteSpace(emailInput) || string.IsNullOrWhiteSpace(passwordInput))
            {
                ErrorMessage = "Please enter your email and password.";
                return;
            }

            IsBusy = true;

            try
            {
                // If a previous session is still in memory (e.g. the user hit Back
                // from a future logout screen), invalidate it before creating a new one.
                if (Session.IsLoggedIn)
                    _authService.Logout();

                // AuthService.Login:
                //   1. Verifies email + BCrypt password against SQLite users table.
                //   2. Writes a row to login_sessions.
                //   3. Populates Session.CurrentUser / CurrentUserId / CurrentUserRole / ActiveToken.
                var user = _authService.Login(emailInput, passwordInput);

                if (user != null)
                {
                    OpenDashboard(user, parameter);
                }
                else
                {
                    ErrorMessage = "Invalid email or password.";
                }
            }
            finally
            {
                IsBusy = false;
            }
        }

        private void OpenDashboard(UserModel user, object? loginWindowParam)
        {
            var sidebarViewModel = new SidebarViewModel(user);
            var mainLayout = new MainLayout
            {
                DataContext = sidebarViewModel
            };

            // Load the app logo for the window icon
            var logoUri   = new Uri("pack://application:,,,/assets/SihyuPOS-Logo.png", UriKind.Absolute);
            var logoImage = new System.Windows.Media.Imaging.BitmapImage(logoUri);

            var window = new Window
            {
                Title                  = $"Dashboard - SariQuick  [{user.Role}]",
                Content                = mainLayout,
                Width                  = 1024,
                Height                 = 768,
                WindowStartupLocation  = WindowStartupLocation.CenterScreen,
                WindowState            = WindowState.Maximized,
                Icon                   = logoImage,
                Background             = System.Windows.Media.Brushes.Black,
            };

            // Apply dark title bar via Win32 DwmSetWindowAttribute (DWMWA_USE_IMMERSIVE_DARK_MODE = 20)
            window.SourceInitialized += (_, __) =>
            {
                var hwnd     = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                int darkMode = 1;
                DwmSetWindowAttribute(hwnd, 20, ref darkMode, sizeof(int));
            };

            // Stamp the session as logged-out if the user simply closes the dashboard window
            // (covers the case where logout is not triggered through the sidebar button).
            // BUG 18 FIX: also dispose the SidebarViewModel to unsubscribe the SettingsChanged
            // event handler and prevent memory leaks across multiple login/logout cycles.
            window.Closed += (_, __) =>
            {
                if (Session.IsLoggedIn)
                    _authService.Logout();
                (mainLayout.DataContext as IDisposable)?.Dispose();
            };

            window.Show();

            if (AuthService.UsesDefaultAdminCredential(user))
            {
                window.Dispatcher.BeginInvoke(
                    DispatcherPriority.ApplicationIdle,
                    new Action(() => ShowDefaultAdminSecurityPrompt(window, sidebarViewModel, user)));
            }

            // Close the login window
            if (loginWindowParam is Window loginWindow)
                loginWindow.Close();

            // BUG 8 FIX: use Math.Min so a token shorter than 8 chars never throws
            // ArgumentOutOfRangeException.
            var tokenPreview = Session.ActiveToken is { } t
                ? t[..Math.Min(8, t.Length)]
                : "(none)";
            System.Diagnostics.Debug.WriteLine(
                $"[Login] OK — userId={user.Id}, role={user.Role}, token={tokenPreview}…");
        }

        // ── INotifyPropertyChanged ────────────────────────────────────────────

        private static void ShowDefaultAdminSecurityPrompt(
            Window dashboardWindow,
            SidebarViewModel sidebarViewModel,
            UserModel user)
        {
            var prompt = new Window
            {
                Title = "Security Recommendation",
                Owner = dashboardWindow,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                SizeToContent = SizeToContent.WidthAndHeight,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                Background = Brushes.White,
            };

            var root = new StackPanel { Margin = new Thickness(28), MaxWidth = 470 };
            root.Children.Add(new TextBlock
            {
                Text = "Secure your main admin account",
                FontSize = 21,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(21, 128, 61)),
                Margin = new Thickness(0, 0, 0, 12),
            });
            root.Children.Add(new TextBlock
            {
                Text = "You are still using the default admin email and password. For security, change at least one before using SariQuick in production.",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 14,
                Foreground = new SolidColorBrush(Color.FromRgb(55, 65, 81)),
                Margin = new Thickness(0, 0, 0, 22),
            });

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
            };
            var later = new Button
            {
                Content = "Later",
                MinWidth = 90,
                Padding = new Thickness(14, 8, 14, 8),
                Margin = new Thickness(0, 0, 10, 0),
            };
            var ok = new Button
            {
                Content = "OK",
                MinWidth = 90,
                Padding = new Thickness(14, 8, 14, 8),
                IsDefault = true,
            };
            later.Click += (_, _) => prompt.DialogResult = false;
            ok.Click += (_, _) => prompt.DialogResult = true;
            buttons.Children.Add(later);
            buttons.Children.Add(ok);
            root.Children.Add(buttons);
            prompt.Content = root;

            if (prompt.ShowDialog() != true)
                return;

            sidebarViewModel.Navigate("Users");
            if (sidebarViewModel.CurrentView is Users usersView)
                usersView.OpenEditUser(user.Id);
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
