namespace PCDiagnostics.Server.Data;

public sealed class AlertEvent
{
    public int Id { get; set; }
    public int MachineId { get; set; }
    public Machine? Machine { get; set; }

    public required string Message { get; set; }

    /// <summary>The notification provider's message id (e.g. Discord message id), if the provider returned one — needed to edit the message when claimed.</summary>
    public string? ProviderMessageId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public string? ClaimedByName { get; set; }
    public DateTimeOffset? ClaimedAt { get; set; }

    public string? ResolvedByName { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
}
