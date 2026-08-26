using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using PCDiagnostics.Core;
using PCDiagnostics.Core.Reporting;
using PCDiagnostics.Core.Services;

namespace PCDiagnostics.Agent;

public sealed record ScanRunResult(bool Success, string Message, int? HealthScore = null, int? CriticalCount = null, int? WarningCount = null);

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--scan"))
        {
            var result = RunScanAsync().GetAwaiter().GetResult();
            return result.Success ? 0 : 1;
        }

        var app = new Application();
        app.Run(new SetupWindow());
        return 0;
    }

    /// <summary>Runs one scan and posts it to the collector. Used both by the daily scheduled
    /// task (--scan) and by the setup window's "Test Now" button, so both paths always behave
    /// identically.</summary>
    public static async Task<ScanRunResult> RunScanAsync()
    {
        var config = AgentConfigStore.Load();
        if (config is null || string.IsNullOrWhiteSpace(config.ApiKey) || string.IsNullOrWhiteSpace(config.CollectorUrl))
        {
            const string message = "agent-config.json is missing or incomplete (need ApiKey and CollectorUrl).";
            AgentLog.Write($"Startup failed: {message}");
            return new ScanRunResult(false, message);
        }

        try
        {
            var orchestrator = new ScanOrchestrator();
            var machineLabel = string.IsNullOrWhiteSpace(config.MachineLabel) ? Environment.MachineName : config.MachineLabel;

            var report = await orchestrator.RunFullScanAsync(
                clientName: machineLabel,
                technicianName: "Automated Agent",
                progress: null,
                cancellationToken: CancellationToken.None);

            try
            {
                // Public Desktop (not the SYSTEM account's own desktop) so the report is visible to
                // whoever is actually using the machine, regardless of who's logged in when this runs.
                var reportPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
                    $"{Branding.CompanyName} - PC Health Report.html");
                HtmlReportExporter.Export(report, reportPath);
            }
            catch (Exception ex)
            {
                AgentLog.Write($"Could not write local health report: {ex.Message}");
            }

            var json = JsonSerializer.Serialize(report, new JsonSerializerOptions
            {
                Converters = { new JsonStringEnumConverter() }
            });

            using var http = new HttpClient { BaseAddress = new Uri(config.CollectorUrl) };
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", config.ApiKey);

            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var response = await http.PostAsync("/api/scans", content);

            if (response.IsSuccessStatusCode)
            {
                AgentLog.Write($"Scan posted successfully. HealthScore={report.HealthScore}, Critical={report.CriticalCount}, Warning={report.WarningCount}.");
                return new ScanRunResult(true, "Scan posted successfully.", report.HealthScore, report.CriticalCount, report.WarningCount);
            }

            var body = await response.Content.ReadAsStringAsync();
            var failMessage = $"Collector rejected the scan: {(int)response.StatusCode} {response.ReasonPhrase}. {body}";
            AgentLog.Write(failMessage);
            return new ScanRunResult(false, failMessage, report.HealthScore, report.CriticalCount, report.WarningCount);
        }
        catch (Exception ex)
        {
            AgentLog.Write($"Scan run failed: {ex}");
            return new ScanRunResult(false, $"Scan run failed: {ex.Message}");
        }
    }
}
