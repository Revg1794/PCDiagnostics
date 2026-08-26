namespace PCDiagnostics.Server.Data;

public sealed class ScanRecord
{
    public int Id { get; set; }
    public int MachineId { get; set; }
    public Machine? Machine { get; set; }

    public DateTimeOffset CompletedAt { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public int HealthScore { get; set; }
    public int CriticalCount { get; set; }
    public int WarningCount { get; set; }
    public int OkCount { get; set; }

    /// <summary>Full serialized ScanReport (see PCDiagnostics.Contracts.Models.ScanReport) for drill-down.</summary>
    public required string ReportJson { get; set; }
}
