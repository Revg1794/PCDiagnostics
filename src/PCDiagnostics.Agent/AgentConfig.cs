namespace PCDiagnostics.Agent;

public sealed class AgentConfig
{
    public string MachineLabel { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string CollectorUrl { get; set; } = "";
}
