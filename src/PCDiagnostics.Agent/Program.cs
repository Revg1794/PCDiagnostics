using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using PCDiagnostics.Agent.Remediation;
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
        if (args.Contains("--probe"))
            return NetworkProbe.RunAsync().GetAwaiter().GetResult() ? 0 : 1;

        if (args.Contains("--discover"))
            return NetworkDiscovery.RunAsync().GetAwaiter().GetResult() ? 0 : 1;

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

        // Fails fast with an actionable message instead of running a full scan just to hit a
        // cryptic "Invalid URI: The format of the URI could not be determined" from HttpClient — a
        // bare IP or hostname with no scheme (e.g. "192.168.1.10" instead of "http://192.168.1.10:5000")
        // isn't a valid absolute URI on its own, which is an easy mistake to make pointing this at a
        // Server's raw IP.
        if (!Uri.TryCreate(config.CollectorUrl, UriKind.Absolute, out var collectorUri))
        {
            var message = $"Collector URL \"{config.CollectorUrl}\" isn't valid. It needs to start with http:// or https:// and include the port, e.g. http://192.168.1.10:5000.";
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

            // Read fresh every scan (not cached from install time) so the dashboard self-heals if
            // the ID ever changes; best-effort — null just means "unknown this cycle", not an error.
            report.RustDeskId = await RustDeskInstaller.TryGetCurrentIdAsync();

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

            using var http = new HttpClient { BaseAddress = collectorUri };
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", config.ApiKey);

            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var response = await http.PostAsync("/api/scans", content);

            if (response.IsSuccessStatusCode)
            {
                AgentLog.Write($"Scan posted successfully. HealthScore={report.HealthScore}, Critical={report.CriticalCount}, Warning={report.WarningCount}.");

                // Runs after the scan POST (not before) so a machine that can't reach the Server at
                // all doesn't get stuck here first. Wrapped so a remediation failure never flips the
                // scan's own success — the scan already succeeded regardless of what happens next.
                try
                {
                    await CheckAndRunPendingActionsAsync(http);
                }
                catch (Exception ex)
                {
                    AgentLog.Write($"Checking for pending actions failed: {ex.Message}");
                }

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

    /// <summary>Internal rather than private: the probe calls this too, so a "Fix this" click is
    /// picked up within five minutes on a probe machine instead of waiting for the next daily scan.</summary>
    internal static async Task CheckAndRunPendingActionsAsync(HttpClient http)
    {
        using var pendingResponse = await http.GetAsync("/api/machines/pending-actions");
        if (!pendingResponse.IsSuccessStatusCode)
        {
            AgentLog.Write($"Could not check for pending actions: {(int)pendingResponse.StatusCode} {pendingResponse.ReasonPhrase}.");
            return;
        }

        var pendingJson = await pendingResponse.Content.ReadAsStringAsync();
        // The Server's Results.Ok(...) uses Minimal API's default camelCase naming ("actionType"),
        // but a bare JsonSerializer.Deserialize call is case-sensitive by default unless told
        // otherwise — without this, every check would throw a "missing required properties"
        // exception (caught by the try/catch around this method's call site, so it'd fail silently
        // rather than crash the scan, but pending actions would never actually run).
        var pending = JsonSerializer.Deserialize<List<PendingActionDto>>(pendingJson, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            Converters = { new JsonStringEnumConverter() }
        });

        if (pending is null || pending.Count == 0)
            return;

        foreach (var action in pending)
        {
            AgentLog.Write($"Running pending action {action.ActionType} (id {action.Id})...");
            var result = RemediationExecutor.Execute(action.ActionType);
            AgentLog.Write(result.Success
                ? $"Pending action {action.Id} succeeded: {result.Message}"
                : $"Pending action {action.Id} failed: {result.Message}");

            var resultJson = JsonSerializer.Serialize(result);
            using var resultContent = new StringContent(resultJson, Encoding.UTF8, "application/json");
            using var resultResponse = await http.PostAsync($"/api/machines/pending-actions/{action.Id}/result", resultContent);

            if (!resultResponse.IsSuccessStatusCode)
                AgentLog.Write($"Could not report result for pending action {action.Id}: {(int)resultResponse.StatusCode} {resultResponse.ReasonPhrase}.");
        }
    }
}
