namespace PCDiagnostics.Agent;

public sealed class AgentConfig
{
    public string MachineLabel { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string CollectorUrl { get; set; } = "";

    // Remote control (RustDesk) — opt-in during install. RelayHost/RelayKey come from the
    // dashboard's Add Machine page and are re-shown if the setup wizard is reopened. The generated
    // client password is deliberately NOT stored here — it's shown once at install time (same
    // "won't be shown again" posture as the dashboard's own API key display) and never sent
    // anywhere else.
    public bool RemoteControlEnabled { get; set; }
    public string? RemoteControlRelayHost { get; set; }
    public string? RemoteControlRelayKey { get; set; }

    // When true, incoming connections show an Accept popup on this machine instead of using a
    // saved password (RustDesk's click approve-mode) — no unattended access at all.
    public bool RemoteControlRequireApproval { get; set; }

    // When true, this machine runs the 5-minute network probe cycle (--probe) checking the
    // client's network devices. Enable on one always-on machine per site — multiple probes work
    // but double the effective check rate, halving the 2-miss alert window.
    public bool NetworkProbeEnabled { get; set; }
}
