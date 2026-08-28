namespace PCDiagnostics.Contracts.Models;

/// <summary>A device the probe should check — sent by GET /api/probe/devices. DeviceType and
/// AlertsEnabled deliberately never cross the wire: the probe checks whatever it's given, and
/// alert suppression is entirely server-side.</summary>
public sealed class ProbeTargetDto
{
    public required int Id { get; init; }
    public required string Label { get; init; }

    /// <summary>Hostname or IP.</summary>
    public required string Host { get; init; }

    /// <summary>When set, the device also gets a TCP connect check on this port; it only counts
    /// as up when every configured check passes.</summary>
    public int? TcpPort { get; init; }
}

public sealed class ProbeResultDto
{
    public required int DeviceId { get; init; }
    public required bool PingSuccess { get; init; }

    /// <summary>Null when the device has no TCP port configured — distinct from false (check ran
    /// and failed).</summary>
    public bool? TcpSuccess { get; init; }

    public long? PingRttMs { get; init; }
}

public sealed class ProbeReportDto
{
    public required List<ProbeResultDto> Results { get; init; }
}
