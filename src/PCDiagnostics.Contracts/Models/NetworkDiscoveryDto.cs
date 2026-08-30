namespace PCDiagnostics.Contracts.Models;

/// <summary>The server's answer to "should I sweep?". An object rather than a bare bool so adding
/// a cadence override or exclusion list later isn't a breaking wire change. Note what is NOT here:
/// the server never supplies a range or a size limit — the agent sweeps only its own subnet and
/// caps that itself, so a misconfigured or hostile server can't widen a sweep.</summary>
public sealed class DiscoveryConfigDto
{
    public required bool Enabled { get; init; }

    /// <summary>Someone asked for a sweep from the dashboard and it hasn't run yet. The probe
    /// checks this on every five-minute cycle, which is how "Discover now" works without the
    /// server ever needing to reach the agent.</summary>
    public bool SweepRequested { get; init; }
}

public sealed class DiscoveredHostDto
{
    public required string IpAddress { get; init; }

    /// <summary>From the ARP cache; null when there was no entry. Doubles as the stable identity —
    /// a device that changes IP is recognised by MAC rather than suggested again as new.</summary>
    public string? MacAddress { get; init; }

    /// <summary>Reverse DNS, best effort. Often an FQDN where enrolled machines record a short name.</summary>
    public string? Hostname { get; init; }

    public required bool RespondedToPing { get; init; }

    /// <summary>True with RespondedToPing false is the case this feature exists for: a host that
    /// answers ARP but drops ICMP, which is the Windows Firewall default.</summary>
    public required bool FoundInArp { get; init; }
}

public sealed class DiscoveryReportDto
{
    /// <summary>The subnet actually swept, e.g. "192.168.1.0/24". Echoed so a probe that picked the
    /// wrong adapter (an active VPN, a Hyper-V vSwitch) is visible on the dashboard rather than
    /// quietly surveying the wrong network.</summary>
    public required string SubnetCidr { get; init; }

    public required string AdapterName { get; init; }
    public required string ProbeIpAddress { get; init; }
    public required List<DiscoveredHostDto> Hosts { get; init; }
}

/// <summary>What the server did with a report, so the agent's one-line summary can say what was
/// actually accepted rather than just what was sent.</summary>
public sealed class DiscoveryIngestResultDto
{
    public required int NewCount { get; init; }
    public required int UpdatedCount { get; init; }
    public required int SkippedCount { get; init; }
}
