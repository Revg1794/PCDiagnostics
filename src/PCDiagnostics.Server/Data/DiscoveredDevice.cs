namespace PCDiagnostics.Server.Data;

public enum DiscoveredDeviceStatus { New, Added, Ignored }

/// <summary>A host the probe saw on its own subnet that isn't already monitored — a suggestion for
/// a human, never a monitored device in its own right. Nothing here is ever promoted automatically:
/// someone adds it (creating a NetworkDevice) or ignores it, and Ignored is permanent so the same
/// host doesn't come back every six hours.</summary>
public sealed class DiscoveredDevice
{
    public int Id { get; set; }
    public int ClientId { get; set; }
    public Client? Client { get; set; }

    /// <summary>Last observed address — updated in place when a device moves, rather than creating
    /// a second suggestion (see MacAddress).</summary>
    public required string IpAddress { get; set; }

    /// <summary>Normalised AA-BB-CC-DD-EE-FF. The stable identity across IP changes; null when the
    /// ARP cache had no entry, in which case matching falls back to IP.</summary>
    public string? MacAddress { get; set; }

    public string? Hostname { get; set; }

    public bool RespondedToPing { get; set; }
    public bool FoundInArp { get; set; }

    /// <summary>Where the probe was looking, e.g. "192.168.1.0/24" — shown on the suggestions page
    /// so a probe sweeping the wrong adapter's subnet is obvious rather than silent.</summary>
    public string? SubnetCidr { get; set; }

    public DiscoveredDeviceStatus Status { get; set; }
    public DateTimeOffset FirstSeenAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }

    /// <summary>Set when someone turned this suggestion into a monitored device.</summary>
    public int? NetworkDeviceId { get; set; }
    public NetworkDevice? NetworkDevice { get; set; }

    public DateTimeOffset? ResolvedAt { get; set; }
    public string? ResolvedByName { get; set; }
}
