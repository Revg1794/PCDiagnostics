namespace PCDiagnostics.Contracts.Models;

public sealed class ScanReport
{
    public required string MachineName { get; init; }
    public required string ClientName { get; init; }
    public required string TechnicianName { get; init; }
    public required DateTimeOffset StartedAt { get; init; }
    public required DateTimeOffset CompletedAt { get; init; }
    public required List<DiagnosticResult> Results { get; init; }
    public required int HealthScore { get; init; }

    // Not required/init — set after the report is built (if at all), since it comes from reading
    // the locally-installed RustDesk client's current state, not from the scan itself. Read fresh
    // on every scan rather than cached, so the dashboard self-heals if the ID ever changes.
    public string? RustDeskId { get; set; }

    public int CriticalCount => Results.Count(r => r.Severity == Severity.Critical);
    public int WarningCount => Results.Count(r => r.Severity == Severity.Warning);
    public int OkCount => Results.Count(r => r.Severity == Severity.Ok);
}
