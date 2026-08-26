using System.Diagnostics;
using PCDiagnostics.Core.Models;

namespace PCDiagnostics.Core.Diagnostics;

public sealed class CpuCheck : IDiagnosticCheck
{
    public string CategoryName => "CPU";

    public async Task<IReadOnlyList<DiagnosticResult>> RunAsync(CancellationToken cancellationToken)
    {
        var results = new List<DiagnosticResult>();

        try
        {
            using var counter = new PerformanceCounter("Processor", "% Processor Time", "_Total");
            counter.NextValue();
            await Task.Delay(1000, cancellationToken);
            var usage = counter.NextValue();

            if (usage >= 90)
            {
                results.Add(DiagnosticResult.Critical("CPU", "CPU Usage",
                    $"CPU usage is at {usage:F0}%.",
                    "Check Task Manager for runaway processes; sustained high CPU can indicate malware, a stuck process, or thermal throttling."));
            }
            else if (usage >= 70)
            {
                results.Add(DiagnosticResult.Warning("CPU", "CPU Usage",
                    $"CPU usage is at {usage:F0}%.",
                    "Elevated but not critical — worth checking Task Manager if the machine feels slow."));
            }
            else
            {
                results.Add(DiagnosticResult.Ok("CPU", "CPU Usage", $"CPU usage is at {usage:F0}%."));
            }
        }
        catch (Exception ex)
        {
            results.Add(DiagnosticResult.Info("CPU", "CPU Usage", $"Could not read CPU usage counter: {ex.Message}"));
        }

        return results;
    }
}
