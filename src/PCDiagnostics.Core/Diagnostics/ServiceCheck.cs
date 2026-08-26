using System.Management;
using PCDiagnostics.Core.Models;

namespace PCDiagnostics.Core.Diagnostics;

public sealed class ServiceCheck : IDiagnosticCheck
{
    public string CategoryName => "Services";

    public Task<IReadOnlyList<DiagnosticResult>> RunAsync(CancellationToken cancellationToken)
    {
        var results = new List<DiagnosticResult>();

        using var searcher = new ManagementObjectSearcher(
            "SELECT DisplayName, State, StartMode FROM Win32_Service WHERE StartMode = 'Auto' AND State != 'Running'");

        var failed = new List<string>();
        foreach (ManagementObject svc in searcher.Get())
        {
            var name = svc["DisplayName"]?.ToString() ?? "Unknown service";
            var state = svc["State"]?.ToString() ?? "Unknown";
            failed.Add($"{name} ({state})");
        }

        if (failed.Count > 0)
        {
            results.Add(DiagnosticResult.Warning("Services", "Auto-Start Services",
                $"{failed.Count} service(s) set to start automatically are not running.",
                "Some of these can be benign (trigger-start services correctly reporting as stopped). Review Services.msc for any that should genuinely be running.",
                details: string.Join(", ", failed.Take(15)) + (failed.Count > 15 ? ", ..." : "")));
        }
        else
        {
            results.Add(DiagnosticResult.Ok("Services", "Auto-Start Services", "All automatic-start services are running."));
        }

        return Task.FromResult<IReadOnlyList<DiagnosticResult>>(results);
    }
}
