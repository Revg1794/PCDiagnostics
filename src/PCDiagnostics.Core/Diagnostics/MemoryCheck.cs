using System.Diagnostics.Eventing.Reader;
using System.Management;
using PCDiagnostics.Core.Models;

namespace PCDiagnostics.Core.Diagnostics;

public sealed class MemoryCheck : IDiagnosticCheck
{
    public string CategoryName => "Memory";

    public Task<IReadOnlyList<DiagnosticResult>> RunAsync(CancellationToken cancellationToken)
    {
        var results = new List<DiagnosticResult>();

        using var searcher = new ManagementObjectSearcher(
            "SELECT FreePhysicalMemory, TotalVisibleMemorySize FROM Win32_OperatingSystem");
        foreach (ManagementObject os in searcher.Get())
        {
            var freeKb = Convert.ToDouble(os["FreePhysicalMemory"] ?? 0);
            var totalKb = Convert.ToDouble(os["TotalVisibleMemorySize"] ?? 1);
            var usedPct = 100.0 * (totalKb - freeKb) / totalKb;

            if (usedPct >= 90)
            {
                results.Add(DiagnosticResult.Critical("Memory", "RAM Usage",
                    $"Memory usage is at {usedPct:F0}% ({(totalKb - freeKb) / 1024.0 / 1024:F1} GB of {totalKb / 1024.0 / 1024:F1} GB).",
                    "Close unused applications or consider a RAM upgrade if this is a persistent baseline."));
            }
            else if (usedPct >= 75)
            {
                results.Add(DiagnosticResult.Warning("Memory", "RAM Usage",
                    $"Memory usage is at {usedPct:F0}%.",
                    "Worth monitoring — check Task Manager for memory-heavy processes."));
            }
            else
            {
                results.Add(DiagnosticResult.Ok("Memory", "RAM Usage", $"Memory usage is at {usedPct:F0}%."));
            }
        }

        // Hardware memory errors (WHEA-Logger) in the last 30 days indicate failing RAM.
        try
        {
            var query = new EventLogQuery("System", PathType.LogName,
                "*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger']]]");
            using var reader = new EventLogReader(query);

            var cutoff = DateTime.Now.AddDays(-30);
            var count = 0;
            EventRecord? record;
            while ((record = reader.ReadEvent()) != null)
            {
                using (record)
                {
                    if (record.TimeCreated.HasValue && record.TimeCreated.Value >= cutoff)
                    {
                        count++;
                    }
                }
            }

            if (count > 0)
            {
                results.Add(DiagnosticResult.Critical("Memory", "Hardware Errors",
                    $"{count} hardware error event(s) (WHEA-Logger) recorded in the last 30 days.",
                    "This typically indicates failing RAM, an unstable overclock, or a CPU/motherboard issue. Run Windows Memory Diagnostic or memtest86 and check for correctable/uncorrectable error patterns."));
            }
            else
            {
                results.Add(DiagnosticResult.Ok("Memory", "Hardware Errors", "No WHEA hardware error events in the last 30 days."));
            }
        }
        catch (Exception ex)
        {
            results.Add(DiagnosticResult.Info("Memory", "Hardware Errors", $"Could not read WHEA-Logger events: {ex.Message}"));
        }

        return Task.FromResult<IReadOnlyList<DiagnosticResult>>(results);
    }
}
