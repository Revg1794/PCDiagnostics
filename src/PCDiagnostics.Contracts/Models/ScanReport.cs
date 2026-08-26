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

    public int CriticalCount => Results.Count(r => r.Severity == Severity.Critical);
    public int WarningCount => Results.Count(r => r.Severity == Severity.Warning);
    public int OkCount => Results.Count(r => r.Severity == Severity.Ok);
}
