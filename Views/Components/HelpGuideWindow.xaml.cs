using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SihyuPOSPayroll.Services;

namespace SihyuPOSPayroll.Views.Components
{
    public sealed class HelpGuidePage
    {
        public string ImageUri { get; }
        public string Caption { get; }

        public HelpGuidePage(string imageUri, string caption)
        {
            ImageUri = imageUri;
            Caption = caption;
        }
    }

    public partial class HelpGuideWindow : Window
    {
        private readonly IReadOnlyList<HelpGuidePage> _pages;
        private readonly string _settingsPage;
        private int _page;
        private Window? _owner;
        private double _ownerOpacity;

        public HelpGuideWindow(string title, IEnumerable<HelpGuidePage> pages, string settingsPage)
        {
            InitializeComponent();
            TitleText.Text = title;
            _pages = pages.ToList();
            _settingsPage = settingsPage;
            Width = Math.Min(1180, Math.Max(560, SystemParameters.WorkArea.Width - 48));
            Height = Math.Min(820, Math.Max(480, SystemParameters.WorkArea.Height - 48));
            Loaded += (_, _) => SetPage(0);
        }

        public bool ShowGuide(Window? owner)
        {
            _owner = owner;
            if (_owner != null)
            {
                Owner = _owner;
                _ownerOpacity = _owner.Opacity;
                _owner.Opacity = 0.45;
            }

            try { return ShowDialog() == true; }
            finally
            {
                if (_owner != null) _owner.Opacity = _ownerOpacity;
            }
        }

        private void SetPage(int page)
        {
            if (_pages.Count == 0) return;
            _page = Math.Clamp(page, 0, _pages.Count - 1);
            var selectedPage = _pages[_page];
            try
            {
                GuideImage.Source = new BitmapImage(new Uri(selectedPage.ImageUri, UriKind.Absolute));
                PageText.Text = $"Page {_page + 1} of {_pages.Count}  ·  {selectedPage.Caption}";
            }
            catch (Exception ex) when (ex is IOException || ex is UriFormatException || ex is NotSupportedException)
            {
                // Keep a bad/missing asset from taking down the entire POS window.
                GuideImage.Source = null;
                PageText.Text = $"Page {_page + 1} of {_pages.Count}  ·  {selectedPage.Caption} (image unavailable)";
            }
            var hasMultiplePages = _pages.Count > 1;
            BackButton.Visibility = hasMultiplePages ? Visibility.Visible : Visibility.Collapsed;
            NextButton.Visibility = hasMultiplePages ? Visibility.Visible : Visibility.Collapsed;
            BackButton.IsEnabled = _page > 0;
            NextButton.IsEnabled = _page < _pages.Count - 1;
        }

        private void BackButton_Click(object sender, RoutedEventArgs e) => SetPage(_page - 1);
        private void NextButton_Click(object sender, RoutedEventArgs e) => SetPage(_page + 1);
        private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

        private void DontShowButton_Click(object sender, RoutedEventArgs e)
        {
            AppSettingsService.SetIntSetting(_settingsPage, "help_guide_dismissed", 1);
            Close();
        }
    }
}
