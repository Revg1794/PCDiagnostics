namespace PCDiagnostics.Server.Data;

public enum NetworkDeviceType { Switch, Printer, Nas, Camera, Ups, Other }

/// <summary>A non-agent device (switch, printer, NAS, …) monitored by a site's probe machine.
/// Probe state is current-state-only scalars — no history table in v1, matching the
/// Machine.LastSeenAt/StaleAlertSentAt precedent; every write flows through the single
/// /api/probe/results ingest, so a bounded history table is a clean later addition if uptime
/// graphs are ever wanted.</summary>
public sealed class NetworkDevice
{
    public int Id { get; set; }
    public int ClientId { get; set; }
    public Client? Client { get; set; }

    public required string Label { get; set; }

    /// <summary>Hostname or IP. IPs are the safer choice on networks without reliable local DNS —
    /// an unresolvable hostname counts as down, which is correct but surprising.</summary>
    public required string Host { get; set; }

    public NetworkDeviceType DeviceType { get; set; }

    /// <summary>Optional TCP connect check; the device is up only when every configured check passes.</summary>
    public int? TcpPort { get; set; }

    /// <summary>When false, state is still tracked (the dashboard shows Down) but no webhook fires
    /// in either direction — for devices that are expected to go dark (a printer switched off nightly).</summary>
    public bool AlertsEnabled { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Null = never checked yet.</summary>
    public bool? IsUp { get; set; }

    /// <summary>Down-transition threshold counter: the down alert fires at 2 consecutive failed
    /// cycles (~10 minutes at the 5-minute cadence), so one dropped ping or a quick reboot never pages anyone.</summary>
    public int ConsecutiveFailures { get; set; }

    public DateTimeOffset? LastCheckedAt { get; set; }
    public DateTimeOffset? LastSeenUpAt { get; set; }
    public DateTimeOffset? LastStateChangeAt { get; set; }

    /// <summary>Alert-once latch, same pattern as Machine.StaleAlertSentAt: set when the down alert
    /// fires, cleared on recovery — and the recovery alert only fires if this was latched, so a
    /// blip that never alerted produces no recovery noise either.</summary>
    public DateTimeOffset? DownAlertSentAt { get; set; }
}
