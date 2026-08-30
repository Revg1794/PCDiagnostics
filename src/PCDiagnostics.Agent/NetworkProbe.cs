using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PCDiagnostics.Agent;

/// <summary>The 5-minute network probe cycle (--probe): fetch this client's device list from the
/// server, ping each (plus a TCP connect when a port is configured), post the results. One-shot
/// like --scan — the scheduled task provides the cadence, not a resident process.</summary>
public static class NetworkProbe
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        // The server's Results.Ok uses camelCase; a bare Deserialize is case-sensitive and would
        // silently bind nothing — the same gotcha documented on the pending-actions path.
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static async Task<bool> RunAsync()
    {
        var config = AgentConfigStore.Load();
        if (config is null || string.IsNullOrWhiteSpace(config.ApiKey) || string.IsNullOrWhiteSpace(config.CollectorUrl))
        {
            AgentLog.Write("Probe failed: agent-config.json is missing or incomplete (need ApiKey and CollectorUrl).");
            return false;
        }

        if (!Uri.TryCreate(config.CollectorUrl, UriKind.Absolute, out var collectorUri))
        {
            AgentLog.Write($"Probe failed: Collector URL \"{config.CollectorUrl}\" isn't a valid absolute URL.");
            return false;
        }

        try
        {
            using var http = new HttpClient { BaseAddress = collectorUri };
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", config.ApiKey);

            using var devicesResponse = await http.GetAsync("/api/probe/devices");
            if (!devicesResponse.IsSuccessStatusCode)
            {
                AgentLog.Write($"Probe failed: could not fetch device list: {(int)devicesResponse.StatusCode} {devicesResponse.ReasonPhrase}.");
                return false;
            }

            var devicesJson = await devicesResponse.Content.ReadAsStringAsync();
            var targets = JsonSerializer.Deserialize<List<ProbeTargetDto>>(devicesJson, JsonOptions);

            if (targets is null || targets.Count == 0)
            {
                AgentLog.Write("Probe: no network devices configured for this client — nothing to check.");
                return true;
            }

            var results = await Task.WhenAll(targets.Select(CheckDeviceAsync));

            var report = new ProbeReportDto { Results = results.ToList() };
            var reportJson = JsonSerializer.Serialize(report);
            using var content = new StringContent(reportJson, Encoding.UTF8, "application/json");
            using var postResponse = await http.PostAsync("/api/probe/results", content);

            if (!postResponse.IsSuccessStatusCode)
            {
                AgentLog.Write($"Probe failed: results rejected: {(int)postResponse.StatusCode} {postResponse.ReasonPhrase}.");
                return false;
            }

            // Same rule the server applies (a configured port is authoritative, ping decides
            // otherwise) so this log line can't disagree with the dashboard — it did while the two
            // formulas differed, and the log said "0 up" for devices the dashboard showed as Up.
            var upCount = results.Count(r => r.TcpSuccess ?? r.PingSuccess);
            AgentLog.Write($"Probe: {results.Length} device(s) checked, {upCount} up, {results.Length - upCount} down; results posted.");

            // The probe is this machine's most frequent contact with the server, so it's also where
            // dashboard requests get collected. Both are wrapped separately: neither an on-demand
            // sweep nor a pending fix should be able to turn a successful probe into a failure.
            try
            {
                await NetworkDiscovery.RunIfRequestedAsync();
            }
            catch (Exception ex)
            {
                AgentLog.Write($"Requested discovery sweep failed: {ex.Message}");
            }

            try
            {
                await Program.CheckAndRunPendingActionsAsync(http);
            }
            catch (Exception ex)
            {
                AgentLog.Write($"Checking for pending actions failed: {ex.Message}");
            }

            return true;
        }
        catch (Exception ex)
        {
            AgentLog.Write($"Probe failed: {ex.Message}");
            return false;
        }
    }

    private static async Task<ProbeResultDto> CheckDeviceAsync(ProbeTargetDto target)
    {
        var (pingSuccess, rtt) = await TryPingAsync(target.Host);

        // One immediate retry before declaring the ping down — cheap insurance against a single
        // dropped ICMP packet. The server's 2-consecutive-cycles threshold is the real anti-flap
        // mechanism; this just keeps ordinary packet loss from ever counting as a miss at all.
        if (!pingSuccess)
            (pingSuccess, rtt) = await TryPingAsync(target.Host);

        bool? tcpSuccess = null;
        if (target.TcpPort is int port)
            tcpSuccess = await TryTcpConnectAsync(target.Host, port);

        return new ProbeResultDto
        {
            DeviceId = target.Id,
            PingSuccess = pingSuccess,
            TcpSuccess = tcpSuccess,
            PingRttMs = pingSuccess ? rtt : null
        };
    }

    private static async Task<(bool Success, long RttMs)> TryPingAsync(string host)
    {
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(host, 2500);
            return (reply.Status == IPStatus.Success, reply.RoundtripTime);
        }
        catch (PingException)
        {
            // Unresolvable hostname (or no route) throws rather than returning a status — down,
            // which is the correct signal for a device whose DNS reservation lapsed.
            return (false, 0);
        }
    }

    private static async Task<bool> TryTcpConnectAsync(string host, int port)
    {
        try
        {
            using var tcp = new TcpClient();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await tcp.ConnectAsync(host, port, cts.Token);
            return true;
        }
        catch
        {
            return false; // refused, timed out, or unresolvable — all count as the port being down
        }
    }
}
