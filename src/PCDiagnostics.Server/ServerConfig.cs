namespace PCDiagnostics.Server;

public enum ServerMode
{
    Standalone,
    Relay
}

/// <summary>Shape of the Windows wizard's server-config.json. Standalone uses Port and AdminEmail;
/// Relay uses only RelayUpstreamUrl. Read into the same IConfiguration surface the Linux/systemd
/// deployment already uses (env vars), so Program.cs has one config-reading path regardless of OS
/// — see the AddJsonFile call guarded by #if WINDOWS in Program.cs.</summary>
public sealed class ServerConfig
{
    public ServerMode Mode { get; set; } = ServerMode.Standalone;
    public int Port { get; set; } = 5000;
    public string? RelayUpstreamUrl { get; set; }
}
