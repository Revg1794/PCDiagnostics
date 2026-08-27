namespace PCDiagnostics.Contracts.Models;

// Deliberately small and fixed — one-click remediation is scoped to specific, pre-approved fixes,
// not arbitrary remote command execution. Adding a new fix is adding a case here plus a matching
// handler in the Agent, not opening up free-form execution.
public enum RemediationActionType
{
    RestartPrintSpooler
}

public sealed class PendingActionDto
{
    public required int Id { get; init; }
    public required RemediationActionType ActionType { get; init; }
}

public sealed class RemediationResultDto
{
    public required bool Success { get; init; }
    public required string Message { get; init; }
}
