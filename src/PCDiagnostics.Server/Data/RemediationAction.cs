namespace PCDiagnostics.Server.Data;

// RemediationActionType itself lives in PCDiagnostics.Contracts.Models (globally usable here via
// the project's <Using Include="PCDiagnostics.Contracts.Models" />) since it's a shared concept the
// Agent needs to understand to execute a fix, not just a Server-side label.
public enum RemediationStatus
{
    Pending,
    Completed,
    Failed
}

public sealed class RemediationAction
{
    public int Id { get; set; }
    public int MachineId { get; set; }
    public Machine? Machine { get; set; }

    public RemediationActionType ActionType { get; set; }
    public RemediationStatus Status { get; set; } = RemediationStatus.Pending;

    public DateTimeOffset RequestedAt { get; set; }
    public string? RequestedByName { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }
    public string? ResultMessage { get; set; }
}
