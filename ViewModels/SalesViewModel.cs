using SihyuPOSPayroll.Helpers;
using SihyuPOSPayroll.Models;
using SihyuPOSPayroll.Services;
using System;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;

namespace SihyuPOSPayroll.ViewModels
{
    public class SalesViewModel : BaseViewModel
    {
        public Array PeriodChoices => Enum.GetValues(typeof(ReportPeriod));
        public ObservableCollection<SalesMonthOption> MonthChoices { get; } = new();
        public ObservableCollection<SalesRow> Rows { get; } = new();

        private ReportPeriod _selected = ReportPeriod.Daily;
        private SalesMonthOption? _selectedMonth;
        private string _searchText = string.Empty;
        private System.Collections.Generic.List<ReceiptsModel> _allReceipts = new();

        public ReportPeriod SelectedPeriod { get => _selected; set { if (_selected != value) { _selected = value; OnPropertyChanged(); if (_allReceipts.Count > 0) Generate(); } } }
        public SalesMonthOption? SelectedMonth { get => _selectedMonth; set { if (!ReferenceEquals(_selectedMonth, value)) { _selectedMonth = value; OnPropertyChanged(); if (_allReceipts.Count > 0) Generate(); } } }
        public string SearchText { get => _searchText; set { if (_searchText != value) { _searchText = value; OnPropertyChanged(); Generate(); } } }

        public decimal GrandTotal => Rows.Sum(r => r.TotalAmount);
        public int TotalReceipts => Rows.Sum(r => r.ReceiptCount);
        public ICommand GenerateCommand { get; }
        public ICommand ExportCsvCommand { get; }
        public ICommand ExportPdfCommand { get; }

        public SalesViewModel()
        {
            GenerateCommand = new RelayCommand(_ => Generate());
            ExportCsvCommand = new RelayCommand(_ => ExportCsv(), _ => Rows.Any());
            ExportPdfCommand = new RelayCommand(_ => ExportPdf(), _ => Rows.Any());
            LoadReceipts();
            Generate();
        }

        private void LoadReceipts()
        {
            _allReceipts = ReceiptsServices.GetAllReceipts();
            var months = _allReceipts.Select(ParseDate).Where(d => d.HasValue).Select(d => d!.Value.ToString("yyyy-MM"))
                .Distinct().OrderByDescending(x => x).ToList();
            MonthChoices.Clear();
            MonthChoices.Add(new SalesMonthOption("All months (Compare)", null));
            foreach (var month in months)
            {
                var date = DateTime.ParseExact(month, "yyyy-MM", CultureInfo.InvariantCulture);
                MonthChoices.Add(new SalesMonthOption(date.ToString("MMMM yyyy"), month));
            }
            SelectedMonth = MonthChoices.FirstOrDefault();
        }

        public void Generate()
        {
            try
            {
                var receipts = FilterReceipts();
                Rows.Clear();
                foreach (var group in receipts.GroupBy(r => GroupKey(r, SelectedPeriod)).OrderByDescending(g => g.Min(x => ParseDate(x) ?? DateTime.MinValue)))
                {
                    var dates = group.Select(ParseDate).Where(d => d.HasValue).Select(d => d!.Value).ToList();
                    if (dates.Count == 0) continue;
                    var receiptList = group.OrderByDescending(ParseDate).ToList();
                    var detailList = receiptList
                        .Select(r => ReceiptsServices.GetDetailsByReceiptId(r.ReceiptId))
                        .Where(d => d != null)
                        .Select(d => d!)
                        .ToList();
                    Rows.Add(new SalesRow
                    {
                        Period = SelectedPeriod == ReportPeriod.Last15Days ? "Last 15 Days" : group.Key,
                        StartDate = dates.Min().Date, EndDate = dates.Max().Date,
                        // Sales analytics must use the full order value. A receipt's
                        // Amount is the amount actually paid, which is lower for
                        // Utang/partial payments and would falsely inflate the
                        // cost-to-sales ratio.
                        ReceiptCount = group.Count(), TotalAmount = group.Sum(r => r.OrderTotal > 0m ? r.OrderTotal : r.Amount),
                        CostAmount = detailList.Sum(d => d.Lines.Sum(l => l.CostTotal)),
                        UnitsSold = detailList.Sum(d => d.Lines.Sum(l => l.Quantity)),
                        ReceiptDetails = detailList,
                        Receipts = receiptList
                    });
                }
                OnPropertyChanged(nameof(GrandTotal));
                OnPropertyChanged(nameof(TotalReceipts));
                CommandManager.InvalidateRequerySuggested();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to generate report.\n{ex.Message}", "Sales", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private IEnumerable<ReceiptsModel> FilterReceipts()
        {
            IEnumerable<ReceiptsModel> query = _allReceipts;
            if (!string.IsNullOrWhiteSpace(SelectedMonth?.MonthKey))
                query = query.Where(r => ParseDate(r)?.ToString("yyyy-MM") == SelectedMonth!.MonthKey);
            if (SelectedPeriod == ReportPeriod.Last15Days)
            {
                var anchor = SelectedMonth?.MonthKey == null ? DateTime.Today : DateTime.ParseExact(SelectedMonth.MonthKey + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);
                var start = SelectedMonth?.MonthKey == null
                    ? anchor.AddDays(-14)
                    : (anchor.Month == DateTime.Today.Month ? anchor : anchor.AddDays(15));
                var end = SelectedMonth?.MonthKey == null
                    ? anchor
                    : (anchor.Month == DateTime.Today.Month ? anchor.AddDays(14) : anchor.AddMonths(1).AddDays(-1));
                query = query.Where(r => ParseDate(r)?.Date >= start.Date && ParseDate(r)?.Date <= end.Date);
            }
            if (!string.IsNullOrWhiteSpace(SearchText))
            {
                var term = SearchText.Trim();
                query = query.Where(r => r.Date.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || r.OrderId.ToString().Contains(term, StringComparison.OrdinalIgnoreCase)
                    || (r.TableNumber ?? string.Empty).Contains(term, StringComparison.OrdinalIgnoreCase));
            }
            return query;
        }

        private static DateTime? ParseDate(ReceiptsModel r) => DateTime.TryParse(r.Date, out var d) ? d : null;
        private static string GroupKey(ReceiptsModel r, ReportPeriod p)
        {
            var d = ParseDate(r) ?? DateTime.MinValue;
            return p switch
            {
                ReportPeriod.Last15Days => "Last 15 Days",
                ReportPeriod.Weekly => $"{d:yyyy}-W{ISOWeek.GetWeekOfYear(d):00}",
                ReportPeriod.Monthly => d.ToString("yyyy-MM"),
                ReportPeriod.Quarterly => $"{d:yyyy} Q{((d.Month - 1) / 3) + 1}",
                ReportPeriod.Yearly => d.ToString("yyyy"),
                _ => d.ToString("yyyy-MM-dd")
            };
        }

        private void ExportCsv()
        {
            var sfd = new Microsoft.Win32.SaveFileDialog { Filter = "CSV files (*.csv)|*.csv", FileName = $"sales_{DateTime.Now:yyyyMMdd_HHmm}.csv" };
            if (sfd.ShowDialog() != true) return;
            var sb = new StringBuilder("Period,From,To,Receipts,Revenue,CostOfGoodsSold,GrossProfit,Margin,AOV\n");
            foreach (var r in Rows) sb.AppendLine($"{r.Period},{r.StartDate:yyyy-MM-dd},{r.EndDate:yyyy-MM-dd},{r.ReceiptCount},{r.TotalAmount:0.##},{r.CostAmount:0.##},{r.GrossProfit:0.##},{r.GrossMargin:P2},{r.Aov:0.##}");
            File.WriteAllText(sfd.FileName, sb.ToString(), Encoding.UTF8);
            MessageBox.Show("CSV exported.", "Sales", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void ExportPdf()
        {
            var doc = new FlowDocument { PagePadding = new Thickness(40), FontSize = 12 };
            doc.Blocks.Add(new Paragraph(new Run($"Sales Report — {SelectedPeriod}")) { FontSize = 18, FontWeight = FontWeights.Bold });
            doc.Blocks.Add(new Paragraph(new Run($"Receipts: {TotalReceipts}    Total: ₱{GrandTotal:N2}")) { FontWeight = FontWeights.Bold });
            var dlg = new System.Windows.Controls.PrintDialog();
            if (dlg.ShowDialog() == true) { doc.PageWidth = dlg.PrintableAreaWidth; doc.PageHeight = dlg.PrintableAreaHeight; dlg.PrintDocument(((IDocumentPaginatorSource)doc).DocumentPaginator, "Sales Report"); }
        }
    }
}
