using System.Management;
using PCDiagnostics.Core.Models;

namespace PCDiagnostics.Core.Diagnostics;

public sealed class PrintSpoolerCheck : IDiagnosticCheck
{
    public string CategoryName => "Print Spooler";

    public Task<IReadOnlyList<DiagnosticResult>> RunAsync(CancellationToken cancellationToken)
    {
        var results = new List<DiagnosticResult>();

        var spoolerRunning = false;
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT State FROM Win32_Service WHERE Name = 'Spooler'");
            var state = searcher.Get().Cast<ManagementObject>().FirstOrDefault()?["State"]?.ToString();

            if (string.Equals(state, "Running", StringComparison.OrdinalIgnoreCase))
            {
                spoolerRunning = true;
                results.Add(DiagnosticResult.Ok("Print Spooler", "Spooler Service", "Print Spooler service is running."));
            }
            else
            {
                results.Add(DiagnosticResult.Warning("Print Spooler", "Spooler Service",
                    $"Print Spooler service is not running (state: {state ?? "unknown"}).",
                    "Restart the Print Spooler service if this machine needs to print."));
            }
        }
        catch (Exception ex)
        {
            results.Add(DiagnosticResult.Info("Print Spooler", "Spooler Service", $"Could not query Print Spooler service state: {ex.Message}"));
        }

        if (!spoolerRunning)
        {
            return Task.FromResult<IReadOnlyList<DiagnosticResult>>(results);
        }

        try
        {
            using var jobSearcher = new ManagementObjectSearcher("SELECT Document, JobStatus FROM Win32_PrintJob");
            var jobs = jobSearcher.Get().Cast<ManagementObject>().ToList();

            var errored = jobs.Where(j => (j["JobStatus"]?.ToString() ?? "").Contains("Error", StringComparison.OrdinalIgnoreCase)).ToList();

            if (errored.Count > 0)
            {
                var names = errored.Select(j => j["Document"]?.ToString() ?? "Unknown document");
                results.Add(DiagnosticResult.Warning("Print Spooler", "Stuck Print Jobs",
                    $"{errored.Count} print job(s) in an error state.",
                    "Clear the print queue (or restart the Print Spooler service) to resolve stuck jobs.",
                    details: string.Join(", ", names)));
            }
            else if (jobs.Count > 0)
            {
                results.Add(DiagnosticResult.Info("Print Spooler", "Print Queue", $"{jobs.Count} job(s) currently in the print queue."));
            }
            else
            {
                results.Add(DiagnosticResult.Ok("Print Spooler", "Print Queue", "No pending print jobs."));
            }
        }
        catch (Exception ex)
        {
            results.Add(DiagnosticResult.Info("Print Spooler", "Print Queue", $"Could not read print queue: {ex.Message}"));
        }

        return Task.FromResult<IReadOnlyList<DiagnosticResult>>(results);
    }
}
