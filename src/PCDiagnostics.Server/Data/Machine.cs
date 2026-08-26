namespace PCDiagnostics.Server.Data;

public sealed class Machine
{
    public int Id { get; set; }
    public int ClientId { get; set; }
    public Client? Client { get; set; }

    public required string Label { get; set; }
    public required string ApiKeyHash { get; set; }
    public string? EnrolledHostname { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastSeenAt { get; set; }

    /// <summary>Set when a stale-machine alert has been sent, so the monitor doesn't re-alert every cycle. Cleared when the machine checks back in.</summary>
    public DateTimeOffset? StaleAlertSentAt { get; set; }

    public List<ScanRecord> Scans { get; set; } = [];
}
