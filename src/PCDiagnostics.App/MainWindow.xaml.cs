using System.Windows;
using Microsoft.Win32;
using PCDiagnostics.Core.Models;
using PCDiagnostics.Core.Reporting;
using PCDiagnostics.Core.Services;

namespace PCDiagnostics.App;

public partial class MainWindow : Window
{
    private readonly ScanOrchestrator _orchestrator = new();
    private ScanReport? _lastReport;

    public MainWindow()
    {
        InitializeComponent();

        var profile = TechnicianProfileStore.Load();
        TechnicianNameBox.Text = profile.Name;
        TechnicianEmailBox.Text = profile.Email;
        TechnicianPhoneBox.Text = profile.Phone;
    }

    private async void RunScanButton_Click(object sender, RoutedEventArgs e)
    {
        SaveTechnicianProfile();

        RunScanButton.IsEnabled = false;
        BuildQuoteButton.IsEnabled = false;
        ExportHtmlButton.IsEnabled = false;
        ExportJsonButton.IsEnabled = false;
        ScoreCard.Visibility = Visibility.Collapsed;
        ResultsItemsControl.ItemsSource = null;

        ProgressCard.Visibility = Visibility.Visible;
        ScanProgressBar.Value = 0;
        ProgressStatusText.Text = "Starting scan...";

        var progress = new Progress<ScanProgress>(p =>
        {
            ScanProgressBar.Maximum = p.Total;
            ScanProgressBar.Value = p.Completed;
            ProgressStatusText.Text = p.Completed < p.Total
                ? $"Checking {p.CurrentCategory}... ({p.Completed}/{p.Total})"
                : "Finalizing report...";
        });

        var clientName = string.IsNullOrWhiteSpace(ClientNameBox.Text) ? "N/A" : ClientNameBox.Text.Trim();
        var technicianName = string.IsNullOrWhiteSpace(TechnicianNameBox.Text) ? "N/A" : TechnicianNameBox.Text.Trim();

        try
        {
            var report = await _orchestrator.RunFullScanAsync(clientName, technicianName, progress, CancellationToken.None);
            _lastReport = report;
            DisplayReport(report);
            BuildQuoteButton.IsEnabled = true;
            ExportHtmlButton.IsEnabled = true;
            ExportJsonButton.IsEnabled = true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Scan failed: {ex.Message}", "PC Diagnostics", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            ProgressCard.Visibility = Visibility.Collapsed;
            RunScanButton.IsEnabled = true;
        }
    }

    private void DisplayReport(ScanReport report)
    {
        ScoreCard.Visibility = Visibility.Visible;
        ScoreText.Text = report.HealthScore.ToString();
        ScoreText.Foreground = report.HealthScore >= 80
            ? System.Windows.Media.Brushes.SeaGreen
            : report.HealthScore >= 50
                ? System.Windows.Media.Brushes.DarkOrange
                : System.Windows.Media.Brushes.Firebrick;

        CriticalCountText.Text = $"{report.CriticalCount} Critical";
        WarningCountText.Text = $"{report.WarningCount} Warning";
        OkCountText.Text = $"{report.OkCount} OK";

        var groups = report.Results
            .GroupBy(r => r.Category)
            .Select(g => new CategoryGroupViewModel
            {
                Category = g.Key,
                Items = g.OrderBy(SeveritySortKey).Select(ResultItemViewModel.From).ToList()
            })
            .OrderBy(g => g.Items.Min(i => SeveritySortKey(i.Severity)))
            .ToList();

        ResultsItemsControl.ItemsSource = groups;
    }

    private static int SeveritySortKey(DiagnosticResult r) => SeveritySortKey(r.Severity);

    private static int SeveritySortKey(Severity s) => s switch
    {
        Severity.Critical => 0,
        Severity.Warning => 1,
        Severity.Info => 2,
        Severity.Ok => 3,
        _ => 4
    };

    private void SaveTechnicianProfile()
    {
        TechnicianProfileStore.Save(new TechnicianProfile
        {
            Name = TechnicianNameBox.Text.Trim(),
            Email = TechnicianEmailBox.Text.Trim(),
            Phone = TechnicianPhoneBox.Text.Trim()
        });
    }

    private void BuildQuoteButton_Click(object sender, RoutedEventArgs e)
    {
        if (_lastReport is null) return;

        SaveTechnicianProfile();

        var clientName = string.IsNullOrWhiteSpace(ClientNameBox.Text) ? "N/A" : ClientNameBox.Text.Trim();
        var quoteWindow = new QuoteWindow(_lastReport, clientName,
            TechnicianNameBox.Text.Trim(), TechnicianEmailBox.Text.Trim(), TechnicianPhoneBox.Text.Trim())
        {
            Owner = this
        };
        quoteWindow.ShowDialog();
    }

    private void ExportHtmlButton_Click(object sender, RoutedEventArgs e)
    {
        if (_lastReport is null) return;

        var dialog = new SaveFileDialog
        {
            Filter = "HTML report (*.html)|*.html",
            FileName = $"PC-Diagnostics-{_lastReport.MachineName}-{_lastReport.StartedAt:yyyyMMdd-HHmm}.html"
        };

        if (dialog.ShowDialog(this) == true)
        {
            HtmlReportExporter.Export(_lastReport, dialog.FileName);
            MessageBox.Show(this, "HTML report saved.", "PC Diagnostics", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void ExportJsonButton_Click(object sender, RoutedEventArgs e)
    {
        if (_lastReport is null) return;

        var dialog = new SaveFileDialog
        {
            Filter = "JSON report (*.json)|*.json",
            FileName = $"PC-Diagnostics-{_lastReport.MachineName}-{_lastReport.StartedAt:yyyyMMdd-HHmm}.json"
        };

        if (dialog.ShowDialog(this) == true)
        {
            JsonReportExporter.Export(_lastReport, dialog.FileName);
            MessageBox.Show(this, "JSON report saved.", "PC Diagnostics", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
