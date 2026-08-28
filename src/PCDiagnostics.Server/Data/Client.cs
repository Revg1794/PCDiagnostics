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

    public List<Machine> Machines { get; set; } = [];
    public List<NetworkDevice> Devices { get; set; } = [];
}
