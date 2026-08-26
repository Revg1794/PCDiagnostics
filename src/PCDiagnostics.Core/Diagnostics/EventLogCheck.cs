using System.Diagnostics.Eventing.Reader;
using PCDiagnostics.Core.Models;

namespace PCDiagnostics.Core.Diagnostics;

public sealed class EventLogCheck : IDiagnosticCheck
{
    public string CategoryName => "Event Log";

    public Task<IReadOnlyList<DiagnosticResult>> RunAsync(CancellationToken cancellationToken)
    {
        var results = new List<DiagnosticResult>();
        results.AddRange(CheckUnexpectedShutdowns());
        results.AddRange(CheckRecentErrors());
        return Task.FromResult<IReadOnlyList<DiagnosticResult>>(results);
    }

    private static IEnumerable<DiagnosticResult> CheckUnexpectedShutdowns()
    {
        // Event ID 41 = Kernel-Power "unexpected shutdown" (crash/power loss/hard hang).
        // Event ID 6008 = legacy "previous system shutdown was unexpected".
        var cutoff = DateTime.Now.AddDays(-30);
        var count = 0;

        DiagnosticResult? failure = null;
        try
        {
            var query = new EventLogQuery("System", PathType.LogName,
                "*[System[(EventID=41 or EventID=6008)]]");
            using var reader = new EventLogReader(query);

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
        }
        catch (Exception ex)
        {
            failure = DiagnosticResult.Info("Event Log", "Unexpected Shutdowns", $"Could not read System event log: {ex.Message}");
        }

        if (failure is not null)
        {
            yield return failure;
        }
        else if (count >= 3)
        {
            yield return DiagnosticResult.Critical("Event Log", "Unexpected Shutdowns",
                $"{count} unexpected shutdown/crash event(s) in the last 30 days.",
                "Frequent unexpected shutdowns point to hardware instability (PSU, RAM, overheating) or a driver crash. Check Reliability Monitor for correlated events.");
        }
        else if (count > 0)
        {
            yield return DiagnosticResult.Warning("Event Log", "Unexpected Shutdowns",
                $"{count} unexpected shutdown/crash event(s) in the last 30 days.",
                "Isolated occurrences can be a fluke (e.g. power outage) but worth keeping an eye on.");
        }
        else
        {
            yield return DiagnosticResult.Ok("Event Log", "Unexpected Shutdowns", "No unexpected shutdown events in the last 30 days.");
        }
    }

    private static IEnumerable<DiagnosticResult> CheckRecentErrors()
    {
        var cutoff = DateTime.Now.AddDays(-7);
        var errorCount = 0;

        DiagnosticResult? failure = null;
        try
        {
            var query = new EventLogQuery("System", PathType.LogName, "*[System[(Level=1 or Level=2)]]");
            using var reader = new EventLogReader(query);

            EventRecord? record;
            while ((record = reader.ReadEvent()) != null)
            {
                using (record)
                {
                    if (record.TimeCreated.HasValue && record.TimeCreated.Value >= cutoff)
                    {
                        errorCount++;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            failure = DiagnosticResult.Info("Event Log", "System Errors (7 days)", $"Could not read System event log: {ex.Message}");
        }

        if (failure is not null)
        {
            yield return failure;
        }
        else if (errorCount >= 50)
        {
            yield return DiagnosticResult.Warning("Event Log", "System Errors (7 days)",
                $"{errorCount} critical/error-level events logged in the System log in the last 7 days.",
                "A high error volume suggests something is misbehaving. Open Event Viewer > Windows Logs > System and sort by source to find the noisiest offender.");
        }
        else
        {
            yield return DiagnosticResult.Ok("Event Log", "System Errors (7 days)", $"{errorCount} critical/error-level events in the last 7 days.");
        }
    }
}
