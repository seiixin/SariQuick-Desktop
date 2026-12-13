using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Collections.Generic;
using System.Linq;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Series;
using SihyuPOSPayroll.Models;
using SihyuPOSPayroll.Services;
using SihyuPOSPayroll.ViewModels;
using SihyuPOSPayroll.Views.Components;

namespace SihyuPOSPayroll.Views.Admin.Inventory
{
    public partial class Inventory : UserControl
    {
        public Inventory()
        {
            InitializeComponent();
            Loaded             += Inventory_Loaded;
            DataContextChanged += Inventory_DataContextChanged;
            PreviewKeyDown     += Inventory_PreviewKeyDown;
        }

        private InventoryViewModel? VM => DataContext as InventoryViewModel;

        private void ImportInventory_Click(object sender, RoutedEventArgs e)
            => VM?.ShowImportOptions();

        private void HelpGuideBtn_Click(object sender, RoutedEventArgs e)
            => ShowReusableInventoryHelpGuide();

        private void ShowReusableInventoryHelpGuide()
        {
            var pages = new[]
            {
                new HelpGuidePage("pack://application:,,,/assets/inventory-step-by-step.jpeg", "Getting started"),
                new HelpGuidePage("pack://application:,,,/assets/inventory-step-by-step-page2.jpeg", "Settings and barcode actions"),
                new HelpGuidePage("pack://application:,,,/assets/inventory-step-by-step-page3.jpeg", "Quick scan workflow")
            };

            var owner = Window.GetWindow(this);
            new HelpGuideWindow("Inventory Help Guide", pages, "inventory")
                .ShowGuide(owner);
        }

        private void ShowInventoryHelpGuide()
        {
            var workArea = SystemParameters.WorkArea;
            var windowWidth = Math.Min(1200, Math.Max(360, workArea.Width - 32));
            var windowHeight = Math.Min(820, Math.Max(420, workArea.Height - 32));

            var window = new Window
            {
                Title = "Inventory Help Guide",
                Width = windowWidth,
                Height = windowHeight,
                MaxWidth = workArea.Width - 16,
                MaxHeight = workArea.Height - 16,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false
            };

            var pageText = new TextBlock
            {
                Text = "Page 1 of 3 — Getting started",
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                Margin = new Thickness(0, 4, 0, 14)
            };
            var guideImage = new Image
            {
                Stretch = Stretch.Uniform,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center
            };
            var back = new Button
            {
                Content = "‹  Back",
                Padding = new Thickness(16, 0, 16, 0),
                Height = 36,
                IsEnabled = false,
                Background = Brushes.White,
                Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225))
            };
            var next = new Button
            {
                Content = "Next  ›",
                Padding = new Thickness(20, 0, 20, 0),
                Height = 36,
                Margin = new Thickness(10, 0, 0, 0),
                Background = new SolidColorBrush(Color.FromRgb(4, 90, 60)),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(4, 120, 87)),
                FontWeight = System.Windows.FontWeights.SemiBold
            };
            var topClose = new Button
            {
                Content = "Close",
                Padding = new Thickness(14, 0, 14, 0),
                Height = 34,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                VerticalAlignment = System.Windows.VerticalAlignment.Top
            };
            var dontShowAgain = new Button
            {
                Content = "Don't show again",
                Padding = new Thickness(16, 0, 16, 0),
                Height = 36,
                Margin = new Thickness(10, 0, 0, 0),
                Background = new SolidColorBrush(Color.FromRgb(254, 242, 242)),
                Foreground = new SolidColorBrush(Color.FromRgb(185, 28, 28)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(248, 113, 113))
            };

            var images = new[]
            {
                "pack://application:,,,/assets/inventory-step-by-step.jpeg",
                "pack://application:,,,/assets/inventory-step-by-step-page2.jpeg",
                "pack://application:,,,/assets/inventory-step-by-step-page3.jpeg"
            };
            var pageDescriptions = new[]
            {
                "Page 1 of 3 — Getting started",
                "Page 2 of 3 — Settings and barcode actions",
                "Page 3 of 3 — Quick scan workflow"
            };
            var page = 0;

            void SetPage(int selectedPage)
            {
                page = Math.Clamp(selectedPage, 0, images.Length - 1);
                guideImage.Source = new BitmapImage(new Uri(images[page], UriKind.Absolute));
                pageText.Text = pageDescriptions[page];
                back.IsEnabled = page > 0;
                next.IsEnabled = page < images.Length - 1;
            }

            back.Click += (_, _) => SetPage(page - 1);
            next.Click += (_, _) => SetPage(page + 1);
            topClose.Click += (_, _) => window.Close();
            dontShowAgain.Click += (_, _) =>
            {
                AppSettingsService.SetIntSetting("inventory", "help_guide_dismissed", 1);
                window.Close();
            };

            var header = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            header.Children.Add(new StackPanel
            {
                Children =
                {
                    new TextBlock
                    {
                        Text = "Inventory Help Guide",
                        FontSize = 20,
                        FontWeight = System.Windows.FontWeights.Bold,
                        Foreground = new SolidColorBrush(Color.FromRgb(17, 24, 39))
                    },
                    pageText
                }
            });
            header.Children.Add(topClose);

            var actions = new Grid
            {
                Margin = new Thickness(0, 16, 0, 0)
            };
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid.SetColumn(back, 1);
            Grid.SetColumn(next, 2);
            Grid.SetColumn(dontShowAgain, 4);
            actions.Children.Add(back);
            actions.Children.Add(next);
            actions.Children.Add(dontShowAgain);

            var panel = new Grid { Margin = new Thickness(26) };
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            panel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(header, 0);
            Grid.SetRow(guideImage, 1);
            Grid.SetRow(actions, 2);
            panel.Children.Add(header);
            panel.Children.Add(guideImage);
            panel.Children.Add(actions);

            window.Content = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(209, 234, 224)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(22),
                Child = panel
            };

            SetPage(0);
            var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);
            if (owner != null) window.Owner = owner;

            var previousOwnerOpacity = owner?.Opacity ?? 1.0;
            if (owner != null) owner.Opacity = 0.45;
            try
            {
                window.ShowDialog();
            }
            finally
            {
                if (owner != null) owner.Opacity = previousOwnerOpacity;
            }
        }

        private void ExpiringSoonKpi_Click(object sender, MouseButtonEventArgs e)
        {
            OpenExpiryPopup("Expiring Soon", "Items expiring within the next 30 days or already expired.");
            e.Handled = true;
        }

        private void ExpiryRiskKpi_Click(object sender, MouseButtonEventArgs e)
        {
            OpenExpiryPopup("Expiry Value at Risk", "Inventory value exposed to expiry within the next 30 days.");
            e.Handled = true;
        }

        private void OpenExpiryPopup(string title, string subtitle)
        {
            ExpiryPopupTitleText.Text = title;
            ExpiryPopupSubtitleText.Text = subtitle;
            ExpiryRiskPopup.IsOpen = true;
        }

        private void CloseExpiryPopup_Click(object sender, RoutedEventArgs e) => ExpiryRiskPopup.IsOpen = false;

        // ── DataContext / ViewModel wiring ────────────────────────────────────
        private InventoryViewModel? _subscribedVm;

        private void Inventory_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_subscribedVm != null)
            {
                _subscribedVm.LookupStatusChanged  -= OnLookupStatusChanged;
                _subscribedVm.PropertyChanged      -= OnVmPropertyChanged;
                _subscribedVm.FocusBarcodeRequested -= OnFocusBarcodeRequested;
            }
            _subscribedVm = e.NewValue as InventoryViewModel;
            if (_subscribedVm != null)
            {
                _subscribedVm.LookupStatusChanged  += OnLookupStatusChanged;
                _subscribedVm.PropertyChanged      += OnVmPropertyChanged;
                _subscribedVm.FocusBarcodeRequested += OnFocusBarcodeRequested;
            }
        }

        private void Inventory_Loaded(object sender, RoutedEventArgs e)
        {
            if (_subscribedVm == null && VM != null)
            {
                _subscribedVm = VM;
                _subscribedVm.LookupStatusChanged  += OnLookupStatusChanged;
                _subscribedVm.PropertyChanged      += OnVmPropertyChanged;
                _subscribedVm.FocusBarcodeRequested += OnFocusBarcodeRequested;
            }
            // Register the toast control so ToastService can reach it from the ViewModel
            ToastService.Register(InventoryToast);
            CenterBannerService.Register(InventoryCenterBanner);
            ApplyColumnVisibility();
            AsOfDateBadge.Text = "As of " + DateTime.Now.ToString("MMM d, yyyy");
            QuickAddBarcodeBox.Focus();

            if (AppSettingsService.GetIntSetting("inventory", "help_guide_dismissed") != 1)
                ShowReusableInventoryHelpGuide();

            // Wire tab pill clicks
            Tab1Pill.MouseLeftButtonDown += (s, _) => SwitchTab(1);
            Tab2Pill.MouseLeftButtonDown += (s, _) => SwitchTab(2);
            RefreshCharts();
        }

        // ── Tab switching ─────────────────────────────────────────────────────
        private int _activeTab = 1;
        private bool _categoryMetricByValue;

        private void SwitchTab(int tab)
        {
            _activeTab = tab;

            PanelOperations.Visibility = tab == 1 ? Visibility.Visible : Visibility.Collapsed;
            PanelAnalyst.Visibility    = tab == 2 ? Visibility.Visible : Visibility.Collapsed;

            // Tab1 pill: selected = white bg + green text
            Tab1Pill.Background      = tab == 1 ? new SolidColorBrush(Color.FromRgb(0x15, 0x80, 0x3D)) : Brushes.Transparent;
            Tab1Pill.BorderBrush     = tab == 1 ? new SolidColorBrush(Color.FromRgb(0x15, 0x80, 0x3D)) : Brushes.Transparent;
            Tab1Pill.BorderThickness = tab == 1 ? new Thickness(1) : new Thickness(0);
            Tab1Text.Foreground      = tab == 1
                ? Brushes.White
                : new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));
            Tab1Icon.Foreground      = tab == 1
                ? Brushes.White
                : new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));

            // Tab2 pill
            Tab2Pill.Background      = tab == 2 ? new SolidColorBrush(Color.FromRgb(0x15, 0x80, 0x3D)) : Brushes.Transparent;
            Tab2Pill.BorderBrush     = tab == 2 ? new SolidColorBrush(Color.FromRgb(0x15, 0x80, 0x3D)) : Brushes.Transparent;
            Tab2Pill.BorderThickness = tab == 2 ? new Thickness(1) : new Thickness(0);
            Tab2Text.Foreground      = tab == 2
                ? Brushes.White
                : new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));
            Tab2Icon.Foreground      = tab == 2
                ? Brushes.White
                : new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));

            RefreshCharts();
        }

        public void OpenAnalyticsTab() => SwitchTab(2);

        // The page has one vertical scroll surface shared by both tabs. DataGrid
        // has its own internal ScrollViewer, so forward the wheel to the page
        // scroll viewer to keep the whole tab content reachable.
        private void InventoryDataGrid_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (InventoryPageScroller == null) return;

            e.Handled = true;
            InventoryPageScroller.ScrollToVerticalOffset(
                InventoryPageScroller.VerticalOffset - e.Delta);
        }

        // ── Column toggle ─────────────────────────────────────────────────────
        private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(InventoryViewModel.ShowQty)
                               or nameof(InventoryViewModel.ShowExpiry)
                               or nameof(InventoryViewModel.ShowCategory))
                ApplyColumnVisibility();

            if (e.PropertyName is nameof(InventoryViewModel.FilteredItems)
                               or nameof(InventoryViewModel.InventoryItems)
                               or nameof(InventoryViewModel.TotalItems)
                               or nameof(InventoryViewModel.TotalStockValue)
                               or nameof(InventoryViewModel.LowStockCount)
                               or nameof(InventoryViewModel.ExpiringCount)
                               or nameof(InventoryViewModel.NearExpiryValueAtRisk))
                RefreshCharts();
        }

        private void RefreshCharts()
        {
            if (!IsLoaded || VM == null) return;

            var items = VM.FilteredItems?.ToList() ?? new List<InventoryItem>();
            BuildCategoryPie(MiniCategoryPlot, items, byValue: _categoryMetricByValue);
            BuildCategoryPie(CategoryValuationPlot, items, byValue: true);
            UpdateCategoryMetricToggle();
            BuildUnitsVsValuePlot(items);
            BuildTopSkusPlot(items);
            BuildExpiryHorizonPlot(items);
        }

        private static readonly OxyColor[] ChartColors =
        {
            OxyColor.FromRgb(0x05, 0x96, 0x69), OxyColor.FromRgb(0x02, 0x84, 0xC7),
            OxyColor.FromRgb(0xD9, 0x77, 0x06), OxyColor.FromRgb(0x7C, 0x3A, 0xED),
            OxyColor.FromRgb(0xE1, 0x1D, 0x48), OxyColor.FromRgb(0x0D, 0x94, 0x88),
            OxyColor.FromRgb(0x25, 0x63, 0xEB), OxyColor.FromRgb(0xEA, 0x58, 0x0C),
            OxyColor.FromRgb(0x4F, 0x46, 0xE5), OxyColor.FromRgb(0x16, 0xA3, 0x4A)
        };

        private static List<(string Name, decimal Units, decimal Value)> CategoryTotals(IEnumerable<InventoryItem> items)
            => items.GroupBy(i => string.IsNullOrWhiteSpace(i.CategoryName) ? "Uncategorized" : i.CategoryName!)
                    .Select(g => (Name: g.Key,
                                  Units: g.Sum(i => (decimal)i.Quantity),
                                  Value: g.Sum(i => i.Price * i.Quantity)))
                    .OrderByDescending(x => x.Value)
                    .ToList();

        private static PlotModel BasePlot(string title = "")
            => new()
            {
                Title = title,
                Background = OxyColors.Transparent,
                PlotAreaBorderColor = OxyColors.Transparent,
                TextColor = OxyColor.FromRgb(0x6B, 0x72, 0x80),
                TitleColor = OxyColor.FromRgb(0x37, 0x41, 0x51),
                IsLegendVisible = false,
                Padding = new OxyThickness(4)
            };

        private void BuildCategoryPie(OxyPlot.Wpf.PlotView view, IEnumerable<InventoryItem> items, bool byValue)
        {
            var categories = CategoryTotals(items).Take(8).ToList();
            var model = BasePlot();
            var series = new PieSeries
            {
                StrokeThickness = 2,
                Stroke = OxyColors.White,
                InnerDiameter = ReferenceEquals(view, MiniCategoryPlot) ? 0.62 : 0.58,
                AngleSpan = 360,
                StartAngle = 0,
                InsideLabelFormat = string.Empty,
                OutsideLabelFormat = string.Empty,
                TickDistance = 0,
                TickRadialLength = 0,
                TickHorizontalLength = 0,
                TickLabelDistance = 0,
            };

            foreach (var (category, index) in categories.Select((x, i) => (x, i)))
            {
                var amount = byValue ? category.Value : category.Units;
                series.Slices.Add(new PieSlice(category.Name, (double)amount)
                {
                    Fill = ChartColors[index % ChartColors.Length],
                    IsExploded = false
                });
            }

            model.Series.Add(series);
            view.Model = model;

            // Keep the operations pie clean: category names are shown in a
            // compact side legend instead of OxyPlot's label leader lines.
            if (ReferenceEquals(view, MiniCategoryPlot))
                UpdateCategoryLegend(MiniCategoryLegend, categories, byValue);
            else if (ReferenceEquals(view, CategoryValuationPlot))
                UpdateCategoryLegend(CategoryValuationLegend, categories, byValue);
        }

        private void UpdateCategoryLegend(
            Panel legend,
            IReadOnlyList<(string Name, decimal Units, decimal Value)> categories,
            bool byValue)
        {
            legend.Children.Clear();
            var total = categories.Sum(x => byValue ? x.Value : x.Units);

            foreach (var (category, index) in categories.Select((x, i) => (x, i)))
            {
                var color = ChartColors[index % ChartColors.Length];
                var amount = byValue ? category.Value : category.Units;
                var percentage = total > 0 ? amount / total * 100 : 0;
                var item = new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(0xF9, 0xFA, 0xFB)),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(6, 5, 6, 5),
                    Margin = new Thickness(0, 0, 4, 4),
                    ToolTip = $"{category.Name}: {amount:N0}"
                };

                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var label = new StackPanel { Orientation = Orientation.Horizontal };
                label.Children.Add(new Ellipse
                {
                    Width = 10,
                    Height = 10,
                    Fill = new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B)),
                    Margin = new Thickness(0, 0, 6, 0),
                    VerticalAlignment = System.Windows.VerticalAlignment.Center
                });
                label.Children.Add(new TextBlock
                {
                    Text = category.Name,
                    FontSize = 10,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x37, 0x41, 0x51)),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = System.Windows.VerticalAlignment.Center
                });
                row.Children.Add(label);
                var displayValue = byValue ? $"₱{amount:N0}" : $"{amount:N0}u";
                var summary = new TextBlock
                {
                    Text = $"{percentage:0.0}% ({displayValue})",
                    FontSize = 9,
                    FontFamily = new FontFamily("Consolas"),
                    FontWeight = System.Windows.FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80)),
                    VerticalAlignment = System.Windows.VerticalAlignment.Center,
                    Margin = new Thickness(6, 0, 0, 0)
                };
                Grid.SetColumn(summary, 1);
                row.Children.Add(summary);
                item.Child = row;
                legend.Children.Add(item);
            }
        }

        private void CategoryMetric_Click(object sender, MouseButtonEventArgs e)
        {
            _categoryMetricByValue = ReferenceEquals(sender, ByValueToggle);
            RefreshCharts();
            e.Handled = true;
        }

        private void UpdateCategoryMetricToggle()
        {
            ByUnitsToggle.Background = _categoryMetricByValue
                ? new SolidColorBrush(Color.FromRgb(0xF9, 0xFA, 0xFB))
                : Brushes.White;
            ByValueToggle.Background = _categoryMetricByValue
                ? Brushes.White
                : new SolidColorBrush(Color.FromRgb(0xF9, 0xFA, 0xFB));
            ByUnitsToggleText.Foreground = _categoryMetricByValue
                ? new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80))
                : new SolidColorBrush(Color.FromRgb(0x15, 0x80, 0x3D));
            ByValueToggleText.Foreground = _categoryMetricByValue
                ? new SolidColorBrush(Color.FromRgb(0x15, 0x80, 0x3D))
                : new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));
        }

        private void BuildUnitsVsValuePlot(IEnumerable<InventoryItem> items)
        {
            var categories = CategoryTotals(items).Take(8).ToList();
            var model = BasePlot();
            var categoryAxis = new CategoryAxis { Position = AxisPosition.Left, GapWidth = 0.4 };
            categoryAxis.Labels.AddRange(categories.Select(x => x.Name));
            model.Axes.Add(categoryAxis);
            model.Axes.Add(new LinearAxis { Position = AxisPosition.Left, Title = "Units", Minimum = 0, MajorGridlineStyle = LineStyle.Solid, MinorGridlineStyle = LineStyle.None });
            var units = new BarSeries { Title = "Units", FillColor = OxyColor.FromRgb(0x10, 0xB9, 0x81) };
            var values = new BarSeries { Title = "Value (PHP)", FillColor = OxyColor.FromRgb(0x63, 0x66, 0xF1) };
            foreach (var category in categories)
            {
                units.Items.Add(new BarItem((double)category.Units));
                values.Items.Add(new BarItem((double)category.Value));
            }
            model.Series.Add(units);
            model.Series.Add(values);
            UnitsVsValuePlot.Model = model;
        }

        private void BuildTopSkusPlot(IEnumerable<InventoryItem> items)
        {
            var top = items.OrderByDescending(i => i.Price * i.Quantity).Take(8).Reverse().ToList();
            var model = BasePlot();
            var topAxis = new CategoryAxis { Position = AxisPosition.Left, GapWidth = 0.35 };
            topAxis.Labels.AddRange(top.Select(i => ShortLabel(i.ProductName)));
            model.Axes.Add(topAxis);
            model.Axes.Add(new LinearAxis { Position = AxisPosition.Bottom, Minimum = 0, Title = "PHP", MajorGridlineStyle = LineStyle.Solid, MinorGridlineStyle = LineStyle.None });
            var series = new BarSeries { FillColor = OxyColor.FromRgb(0x63, 0x66, 0xF1) };
            foreach (var item in top) series.Items.Add(new BarItem((double)(item.Price * item.Quantity)));
            model.Series.Add(series);
            TopSkusPlot.Model = model;
        }

        private void BuildExpiryHorizonPlot(IEnumerable<InventoryItem> items)
        {
            var bucketNames = new[] { "Expired", "≤7d", "8–30d", "31d+", "No expiry" };
            var bucketUnits = new int[bucketNames.Length];
            foreach (var item in items)
            {
                var index = !item.ExpiryDate.HasValue ? 4 : (item.ExpiryDate.Value.Date < DateTime.Today ? 0 : (item.ExpiryDate.Value.Date <= DateTime.Today.AddDays(7) ? 1 : (item.ExpiryDate.Value.Date <= DateTime.Today.AddDays(30) ? 2 : 3)));
                bucketUnits[index] += item.Quantity;
            }
            var model = BasePlot();
            var bucketAxis = new CategoryAxis { Position = AxisPosition.Left };
            bucketAxis.Labels.AddRange(bucketNames);
            model.Axes.Add(bucketAxis);
            model.Axes.Add(new LinearAxis { Position = AxisPosition.Bottom, Minimum = 0, Title = "Units", MajorGridlineStyle = LineStyle.Solid, MinorGridlineStyle = LineStyle.None });
            var series = new BarSeries { FillColor = OxyColor.FromRgb(0xF5, 0x9E, 0x0B) };
            foreach (var units in bucketUnits) series.Items.Add(new BarItem(units));
            model.Series.Add(series);
            ExpiryHorizonPlot.Model = model;
        }

        private static string ShortLabel(string value)
            => value.Length <= 18 ? value : value[..17] + "…";

        private void ApplyColumnVisibility()
        {
            var vm = VM;
            if (vm == null) return;
            QtyColumn.Visibility      = vm.ShowQty      ? Visibility.Visible : Visibility.Collapsed;
            ExpiryColumn.Visibility   = vm.ShowExpiry   ? Visibility.Visible : Visibility.Collapsed;
            CategoryColumn.Visibility = vm.ShowCategory ? Visibility.Visible : Visibility.Collapsed;
        }

        // Toggles called from inside the popup — just re-apply after binding updates
        private void ColumnToggle_Click(object sender, RoutedEventArgs e)
            => ApplyColumnVisibility();

        // Barcode action toggle — VM handles mutual exclusion; nothing extra needed here
        private void BarcodeActionToggle_Click(object sender, RoutedEventArgs e) { }

        // Opens / closes the settings popup
        private void SettingsBtn_Click(object sender, RoutedEventArgs e)
            => SettingsPopup.IsOpen = !SettingsPopup.IsOpen;

        // ── Lookup status callback ────────────────────────────────────────────
        private void OnLookupStatusChanged(string hint, bool isError)
        {
            LookupHintText.Text       = hint;
            LookupHintText.Foreground = isError
                ? new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44))
                : new SolidColorBrush(Color.FromRgb(0x47, 0x7C, 0x60));

            SpinnerBorder.Visibility = (VM?.IsLookingUp ?? false)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        // ── Focus restore callback ────────────────────────────────────────────
        private void OnFocusBarcodeRequested()
        {
            QuickAddBarcodeBox.Focus();
        }

        // ── Page-level key capture (barcode scanner redirect) ─────────────────
        private void Inventory_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            bool isInOtherEditable =
                Keyboard.FocusedElement is TextBox tb && tb != QuickAddBarcodeBox;

            if (IsBarcodeKey(e.Key) && !isInOtherEditable)
            {
                if (Keyboard.FocusedElement != QuickAddBarcodeBox)
                {
                    char? ch = KeyToChar(e.Key);
                    if (ch.HasValue)
                    {
                        int caret = QuickAddBarcodeBox.SelectionStart;
                        string text = (QuickAddBarcodeBox.Text ?? string.Empty)
                                        .Remove(caret, QuickAddBarcodeBox.SelectionLength)
                                        .Insert(caret, ch.Value.ToString());
                        QuickAddBarcodeBox.Text            = text;
                        QuickAddBarcodeBox.SelectionStart  = caret + 1;
                        QuickAddBarcodeBox.SelectionLength = 0;
                        e.Handled = true;
                    }
                    QuickAddBarcodeBox.Focus();
                }
            }

            if (e.Key == Key.Enter && !isInOtherEditable && !e.Handled)
            {
                string bc = QuickAddBarcodeBox.Text?.Trim() ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(bc))
                {
                    e.Handled = true;
                    _ = DoQuickAddAsync();
                }
            }
        }

        private static char? KeyToChar(Key k)
        {
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            return k switch
            {
                Key.D0 => shift ? ')' : '0', Key.D1 => shift ? '!' : '1',
                Key.D2 => shift ? '@' : '2', Key.D3 => shift ? '#' : '3',
                Key.D4 => shift ? '$' : '4', Key.D5 => shift ? '%' : '5',
                Key.D6 => shift ? '^' : '6', Key.D7 => shift ? '&' : '7',
                Key.D8 => shift ? '*' : '8', Key.D9 => shift ? '(' : '9',
                Key.NumPad0 => '0', Key.NumPad1 => '1', Key.NumPad2 => '2',
                Key.NumPad3 => '3', Key.NumPad4 => '4', Key.NumPad5 => '5',
                Key.NumPad6 => '6', Key.NumPad7 => '7', Key.NumPad8 => '8',
                Key.NumPad9 => '9',
                Key.OemMinus => shift ? '_' : '-',
                Key.Subtract => '-',
                _ => null
            };
        }

        private static bool IsBarcodeKey(Key k) =>
            k is Key.D0 or Key.D1 or Key.D2 or Key.D3 or Key.D4
              or Key.D5 or Key.D6 or Key.D7 or Key.D8 or Key.D9
              or Key.NumPad0 or Key.NumPad1 or Key.NumPad2 or Key.NumPad3 or Key.NumPad4
              or Key.NumPad5 or Key.NumPad6 or Key.NumPad7 or Key.NumPad8 or Key.NumPad9
              or Key.OemMinus or Key.Subtract;

        // ── Quick Add box events ──────────────────────────────────────────────
        private void QuickAddBarcodeBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            string bc = QuickAddBarcodeBox.Text?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(bc))
            {
                LookupHintText.Text      = string.Empty;
                SpinnerBorder.Visibility = Visibility.Collapsed;
                return;
            }

            var hit = BarcodeLookupService.Lookup(bc);
            if (hit != null)
            {
                LookupHintText.Text       = "Found: " + hit.ProductName;
                LookupHintText.Foreground = new SolidColorBrush(Color.FromRgb(0x4A, 0xDE, 0x80));
            }
            else
            {
                LookupHintText.Text = string.Empty;
            }
        }

        private void QuickAddBarcodeBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                _ = DoQuickAddAsync();
            }
        }

        private void QuickAddBarcode_Click(object sender, RoutedEventArgs e)
            => _ = DoQuickAddAsync();

        // ── Core async quick-add ──────────────────────────────────────────────
        private async System.Threading.Tasks.Task DoQuickAddAsync()
        {
            string bc = QuickAddBarcodeBox.Text?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(bc)) { QuickAddBarcodeBox.Focus(); return; }

            var vm = VM;
            if (vm == null) return;

            QuickAddBarcodeBox.IsEnabled = false;
            SpinnerBorder.Visibility     = Visibility.Visible;

            try
            {
                await vm.QuickAddByBarcodeAsync(bc);
            }
            finally
            {
                QuickAddBarcodeBox.IsEnabled = true;
                if (!vm.IsLookingUp)
                    SpinnerBorder.Visibility = Visibility.Collapsed;
                QuickAddBarcodeBox.Clear();
                QuickAddBarcodeBox.Focus();
            }
        }
    }
}
