using System.Net.NetworkInformation;
using PCDiagnostics.Core.Models;

namespace PCDiagnostics.Core.Diagnostics;

public sealed class NetworkCheck : IDiagnosticCheck
{
    public string CategoryName => "Network";

    public async Task<IReadOnlyList<DiagnosticResult>> RunAsync(CancellationToken cancellationToken)
    {
        var results = new List<DiagnosticResult>();

        var activeAdapters = NetworkInterface.GetAllNetworkInterfaces()
            .Where(ni => ni.NetworkInterfaceType != NetworkInterfaceType.Loopback
                      && ni.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
            .ToList();

        var up = activeAdapters.Where(ni => ni.OperationalStatus == OperationalStatus.Up).ToList();

        if (up.Count == 0)
        {
            results.Add(DiagnosticResult.Critical("Network", "Adapters", "No network adapters are up.",
                "Check physical cable connections or Wi-Fi status."));
            return results;
        }

        foreach (var adapter in up)
        {
            var speed = adapter.Speed > 0 ? $", link speed {adapter.Speed / 1_000_000} Mbps" : "";
            results.Add(DiagnosticResult.Ok("Network", $"Adapter: {adapter.Name}",
                $"{adapter.NetworkInterfaceType} up{speed}."));
        }

        // DNS resolution.
        try
        {
            var addresses = await System.Net.Dns.GetHostAddressesAsync("www.microsoft.com", cancellationToken);
            if (addresses.Length > 0)
            {
                results.Add(DiagnosticResult.Ok("Network", "DNS Resolution", "DNS resolution succeeded."));
            }
            else
            {
                results.Add(DiagnosticResult.Warning("Network", "DNS Resolution", "DNS query returned no addresses.",
                    "Check DNS server configuration."));
            }
        }
        catch (Exception ex)
        {
            results.Add(DiagnosticResult.Critical("Network", "DNS Resolution", $"DNS resolution failed: {ex.Message}",
                "Check DNS server settings or internet connectivity."));
        }

        // Default gateway reachability.
        var gateway = up
            .SelectMany(ni => ni.GetIPProperties().GatewayAddresses)
            .Select(g => g.Address)
            .FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork);

        if (gateway is null)
        {
            results.Add(DiagnosticResult.Warning("Network", "Default Gateway", "No IPv4 default gateway configured.",
                "Expected if this machine is not connected to a router (e.g. isolated lab network)."));
        }
        else
        {
            try
            {
                using var ping = new Ping();
                var reply = await ping.SendPingAsync(gateway, 2000);
                if (reply.Status == IPStatus.Success)
                {
                    results.Add(DiagnosticResult.Ok("Network", "Default Gateway", $"Gateway {gateway} reachable ({reply.RoundtripTime} ms)."));
                }
                else
                {
                    results.Add(DiagnosticResult.Warning("Network", "Default Gateway", $"Gateway {gateway} did not respond ({reply.Status}).",
                        "Some routers block ICMP ping — treat as informational unless connectivity issues are also reported."));
                }
            }
            catch (Exception ex)
            {
                results.Add(DiagnosticResult.Info("Network", "Default Gateway", $"Could not ping gateway: {ex.Message}"));
            }
        }

        return results;
    }
}
