namespace PCDiagnostics.Server.Data;

public sealed class Client
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public string? ContactName { get; set; }
    public string? ContactPhone { get; set; }
    public string? ContactEmail { get; set; }
    public string? Address { get; set; }

    /// <summary>Default off, and deliberately a per-client decision made on the dashboard rather
    /// than on the agent: sweeping a client's whole subnet is a bigger act than pinging devices
    /// they listed, so it should be turned on knowingly and be revocable without touching the
    /// probe machine.</summary>
    public bool DiscoveryEnabled { get; set; }

    /// <summary>Set when someone clicks "Discover now", cleared when a sweep reports back. Agents
    /// are pull-only — the server never opens a connection to them — so an on-demand sweep is a
    /// flag the probe collects on its next five-minute check-in rather than a push.</summary>
    public DateTimeOffset? DiscoveryRequestedAt { get; set; }

    public List<Machine> Machines { get; set; } = [];
    public List<NetworkDevice> Devices { get; set; } = [];
    public List<DiscoveredDevice> Discoveries { get; set; } = [];
}
