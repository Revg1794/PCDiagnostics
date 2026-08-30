using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace PCDiagnostics.Agent;

/// <summary>The 6-hourly subnet sweep (--discover): ask the server whether discovery is enabled for
/// this client, and if so find live hosts on the probe's OWN subnet and report them as suggestions.
/// One-shot like --scan and --probe; the scheduled task provides the cadence.
///
/// Two boundaries are deliberate. The server can only answer yes or no — it never supplies a range,
/// so a misconfigured or hostile server cannot widen a sweep. And this finds hosts only: no port
/// scanning, no service fingerprinting, which keeps it a passive census rather than a scanner.</summary>
public static class NetworkDiscovery
{
    // A /20 is 4094 addresses — roughly a minute at the concurrency below, and it happens to be
    // what Hyper-V's Default Switch hands out, so the feature works in a typical test lab. Anything
    // larger (a /16 is 65k addresses and ~17 minutes) is refused rather than attempted: that much
    // traffic from one host looks like a scan and churns the ARP cache for no practical benefit.
    private const int MinPrefixLength = 20;
    private const int MaxConcurrentPings = 64;
    private const int MaxConcurrentDnsLookups = 32;
    private const int PingTimeoutMs = 1000;
    private const int MaxHosts = 4096;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        // Server responses are camelCase; a bare Deserialize is case-sensitive and would bind
        // nothing — the same gotcha documented on the pending-actions and probe paths.
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>Matches an IPv4 address followed by a MAC anywhere on a line. Deliberately ignores
    /// arp's column layout, headers and the type column: all of those are localised on non-English
    /// Windows, while this pattern is not.</summary>
    private static readonly Regex ArpEntry = new(
        @"(\d{1,3}(?:\.\d{1,3}){3})\s+([0-9a-fA-F]{2}(?:-[0-9a-fA-F]{2}){5})",
        RegexOptions.Compiled);

    /// <summary>The scheduled six-hourly sweep.</summary>
    public static Task<bool> RunAsync() => RunCoreAsync(onlyIfRequested: false);

    /// <summary>Called at the end of every five-minute probe cycle. Sweeps only when someone has
    /// clicked "Discover now" on the dashboard, and stays silent otherwise — this is what turns a
    /// pull-only agent into something that responds to a dashboard button within five minutes,
    /// without the server ever needing to reach the agent.</summary>
    public static Task<bool> RunIfRequestedAsync() => RunCoreAsync(onlyIfRequested: true);

    private static async Task<bool> RunCoreAsync(bool onlyIfRequested)
    {
        var config = AgentConfigStore.Load();
        if (config is null || string.IsNullOrWhiteSpace(config.ApiKey) || string.IsNullOrWhiteSpace(config.CollectorUrl))
        {
            AgentLog.Write("Discovery failed: agent-config.json is missing or incomplete (need ApiKey and CollectorUrl).");
            return false;
        }

        if (!config.NetworkProbeEnabled)
        {
            // Belt and braces against a scheduled task left behind by a partial uninstall.
            if (!onlyIfRequested)
                AgentLog.Write("Discovery: this machine isn't configured as a network probe — nothing swept.");
            return true;
        }

        if (!Uri.TryCreate(config.CollectorUrl, UriKind.Absolute, out var collectorUri))
        {
            AgentLog.Write($"Discovery failed: Collector URL \"{config.CollectorUrl}\" isn't a valid absolute URL.");
            return false;
        }

        try
        {
            using var http = new HttpClient { BaseAddress = collectorUri };
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", config.ApiKey);

            // Consent is checked before a single packet is sent, and before any adapter enumeration.
            using var configResponse = await http.GetAsync("/api/discovery/config");
            if (!configResponse.IsSuccessStatusCode)
            {
                AgentLog.Write($"Discovery failed: could not read discovery config: {(int)configResponse.StatusCode} {configResponse.ReasonPhrase}.");
                return false;
            }

            var discoveryConfig = JsonSerializer.Deserialize<DiscoveryConfigDto>(
                await configResponse.Content.ReadAsStringAsync(), JsonOptions);

            if (discoveryConfig?.Enabled != true)
            {
                // Returns success, not failure: this is a policy decision, and a scheduled task
                // reporting 0x1 every six hours on a healthy machine is a false alarm.
                if (!onlyIfRequested)
                    AgentLog.Write("Discovery: disabled for this client on the dashboard — nothing swept.");
                return true;
            }

            // Nothing asked for: the overwhelmingly common case on a five-minute cycle, so it logs
            // nothing at all rather than burying real entries under 288 lines a day.
            if (onlyIfRequested && !discoveryConfig.SweepRequested)
                return true;

            if (onlyIfRequested)
                AgentLog.Write("Discovery: sweep requested from the dashboard — starting now.");

            var target = SelectAdapter();
            if (target is null)
            {
                AgentLog.Write("Discovery: no suitable network adapter found (needs an IPv4 address and a default gateway) — nothing swept.");
                return true;
            }

            var (nicName, localIp, mask) = target.Value;
            var prefix = PrefixLength(mask);
            var network = NetworkAddress(localIp, mask);
            var cidr = $"{network}/{prefix}";

            if (prefix < MinPrefixLength)
            {
                AgentLog.Write($"Discovery: skipped — {cidr} is larger than the /{MinPrefixLength} this agent will sweep. " +
                               "Monitor these devices by hand, or split the subnet.");
                return true;
            }

            var stopwatch = Stopwatch.StartNew();
            var hosts = EnumerateHosts(localIp, mask).Take(MaxHosts).ToList();
            var ownAddresses = LocalAddresses();

            var pingResults = await PingSweepAsync(hosts);
            // Read ARP only after the sweep: the sweep is what populates the cache, and a host that
            // answers ARP but drops ICMP — the Windows Firewall default — is exactly what this
            // catches. An ARP entry is conclusive evidence of a live host at layer 2.
            var arp = ReadArpTable(localIp, mask);

            var live = new List<DiscoveredHostDto>();
            foreach (var ip in hosts)
            {
                var text = ip.ToString();
                if (ownAddresses.Contains(text))
                    continue;

                var pinged = pingResults.Contains(text);
                var inArp = arp.TryGetValue(text, out var mac);
                if (!pinged && !inArp)
                    continue;

                live.Add(new DiscoveredHostDto
                {
                    IpAddress = text,
                    MacAddress = inArp ? mac : null,
                    Hostname = null,
                    RespondedToPing = pinged,
                    FoundInArp = inArp
                });
            }

            var hostnames = await ResolveHostnamesAsync(live.Select(h => h.IpAddress).ToList());
            var report = new DiscoveryReportDto
            {
                SubnetCidr = cidr,
                AdapterName = nicName,
                ProbeIpAddress = localIp.ToString(),
                Hosts = live.Select(h => new DiscoveredHostDto
                {
                    IpAddress = h.IpAddress,
                    MacAddress = h.MacAddress,
                    Hostname = hostnames.GetValueOrDefault(h.IpAddress),
                    RespondedToPing = h.RespondedToPing,
                    FoundInArp = h.FoundInArp
                }).ToList()
            };

            stopwatch.Stop();

            var json = JsonSerializer.Serialize(report);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var postResponse = await http.PostAsync("/api/discovery/report", content);

            if (!postResponse.IsSuccessStatusCode)
            {
                AgentLog.Write($"Discovery failed: report rejected: {(int)postResponse.StatusCode} {postResponse.ReasonPhrase}.");
                return false;
            }

            var ingest = JsonSerializer.Deserialize<DiscoveryIngestResultDto>(
                await postResponse.Content.ReadAsStringAsync(), JsonOptions);

            var pingOnly = report.Hosts.Count(h => h.RespondedToPing);
            var arpOnly = report.Hosts.Count(h => !h.RespondedToPing);
            var accepted = ingest is null
                ? "server response unreadable"
                : $"server accepted {ingest.NewCount} new, {ingest.UpdatedCount} known, {ingest.SkippedCount} skipped";

            AgentLog.Write(
                $"Discovery: swept {cidr} via \"{nicName}\" ({hosts.Count} addresses, {stopwatch.Elapsed.TotalSeconds:0.0}s) — " +
                $"{report.Hosts.Count} live ({pingOnly} ping, {arpOnly} ARP-only); {accepted}.");
            return true;
        }
        catch (Exception ex)
        {
            AgentLog.Write($"Discovery failed: {ex.Message}");
            return false;
        }
    }

    /// <summary>Picks the adapter most likely to be the site LAN. Requiring an IPv4 default gateway
    /// is what keeps a Hyper-V vSwitch, a WSL/Docker bridge or a host-only adapter from being
    /// mistaken for it. Only one adapter is ever swept, and its name and subnet are reported so a
    /// wrong choice — an active VPN, say — is visible on the dashboard rather than silent.</summary>
    private static (string Name, IPAddress Address, IPAddress Mask)? SelectAdapter()
    {
        var candidates = NetworkInterface.GetAllNetworkInterfaces()
            .Where(ni => ni.NetworkInterfaceType != NetworkInterfaceType.Loopback
                      && ni.NetworkInterfaceType != NetworkInterfaceType.Tunnel
                      && ni.OperationalStatus == OperationalStatus.Up)
            .Select(ni => new { Nic = ni, Props = ni.GetIPProperties() })
            .Where(x => x.Props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
            .Select(x => new
            {
                x.Nic,
                Unicast = x.Props.UnicastAddresses.FirstOrDefault(u =>
                    u.Address.AddressFamily == AddressFamily.InterNetwork
                    && u.IPv4Mask is not null
                    && !u.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal))
            })
            .Where(x => x.Unicast is not null)
            .OrderBy(x => x.Nic.NetworkInterfaceType == NetworkInterfaceType.Ethernet ? 0 : 1)
            .ThenBy(x => x.Nic.Name, StringComparer.Ordinal)
            .ToList();

        var chosen = candidates.FirstOrDefault();
        return chosen is null ? null : (chosen.Nic.Name, chosen.Unicast!.Address, chosen.Unicast.IPv4Mask);
    }

    private static int PrefixLength(IPAddress mask) =>
        mask.GetAddressBytes().Sum(b => BitOperations.PopCount(b));

    private static IPAddress NetworkAddress(IPAddress ip, IPAddress mask)
    {
        var a = BinaryPrimitives.ReadUInt32BigEndian(ip.GetAddressBytes());
        var m = BinaryPrimitives.ReadUInt32BigEndian(mask.GetAddressBytes());
        return FromUInt32(a & m);
    }

    /// <summary>Every host address in the subnet, excluding network and broadcast by construction.
    /// BinaryPrimitives rather than BitConverter: the latter is little-endian on x86 and would
    /// reverse the octets.</summary>
    private static IEnumerable<IPAddress> EnumerateHosts(IPAddress ip, IPAddress mask)
    {
        var addr = BinaryPrimitives.ReadUInt32BigEndian(ip.GetAddressBytes());
        var m = BinaryPrimitives.ReadUInt32BigEndian(mask.GetAddressBytes());
        var network = addr & m;
        var broadcast = network | ~m;

        for (var a = network + 1; a < broadcast; a++)
            yield return FromUInt32(a);
    }

    private static IPAddress FromUInt32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return new IPAddress(bytes);
    }

    private static HashSet<string> LocalAddresses() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .SelectMany(ni => ni.GetIPProperties().UnicastAddresses)
            .Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork)
            .Select(u => u.Address.ToString())
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>Bounded-concurrency ping sweep. Unlike NetworkProbe's unbounded Task.WhenAll — fine
    /// for a handful of configured devices — thousands of simultaneous Ping objects would exhaust
    /// sockets. Each task parks on the semaphore before allocating one, so at most
    /// MaxConcurrentPings exist at any moment. No retry here either: a missed ping costs at most a
    /// six-hour delay on a suggestion, and ARP catches most of what ICMP misses.</summary>
    private static async Task<HashSet<string>> PingSweepAsync(List<IPAddress> hosts)
    {
        using var gate = new SemaphoreSlim(MaxConcurrentPings);
        var tasks = hosts.Select(async ip =>
        {
            await gate.WaitAsync();
            try
            {
                using var ping = new Ping();
                var reply = await ping.SendPingAsync(ip, PingTimeoutMs);
                return reply.Status == IPStatus.Success ? ip.ToString() : null;
            }
            catch (PingException)
            {
                return null;
            }
            catch (SocketException)
            {
                return null;
            }
            finally
            {
                gate.Release();
            }
        });

        var results = await Task.WhenAll(tasks);
        return results.Where(r => r is not null).Select(r => r!).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Reads the ARP cache by running arp.exe, matching how this codebase already
    /// orchestrates sc.exe/netsh/schtasks/nssm rather than introducing its first P/Invoke. Failure
    /// degrades discovery to ping-only rather than failing the run.</summary>
    private static Dictionary<string, string> ReadArpTable(IPAddress localIp, IPAddress mask)
    {
        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            var psi = new ProcessStartInfo("arp.exe", "-a")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var process = Process.Start(psi)!;
            // Read before WaitForExit, the same deadlock avoidance used everywhere else here.
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            process.WaitForExit();
            var output = stdoutTask.GetAwaiter().GetResult();

            var m = BinaryPrimitives.ReadUInt32BigEndian(mask.GetAddressBytes());
            var network = BinaryPrimitives.ReadUInt32BigEndian(localIp.GetAddressBytes()) & m;

            foreach (Match match in ArpEntry.Matches(output))
            {
                var ipText = match.Groups[1].Value;
                var macText = match.Groups[2].Value.ToUpperInvariant();

                if (!IPAddress.TryParse(ipText, out var parsed) || parsed.AddressFamily != AddressFamily.InterNetwork)
                    continue;

                // Keep only addresses inside the swept subnet — this drops other interfaces' caches
                // without having to understand arp's per-interface sections.
                if ((BinaryPrimitives.ReadUInt32BigEndian(parsed.GetAddressBytes()) & m) != network)
                    continue;

                // Broadcast and multicast rows are not hosts.
                if (macText == "FF-FF-FF-FF-FF-FF" || macText.StartsWith("01-00-5E", StringComparison.Ordinal))
                    continue;

                entries[ipText] = macText;
            }
        }
        catch (Exception ex)
        {
            // Distinct from the run's summary line so this degradation is diagnosable rather than
            // just looking like a quiet network.
            AgentLog.Write($"Discovery: could not read the ARP table ({ex.Message}) — continuing with ping results only.");
        }

        return entries;
    }

    /// <summary>Best-effort reverse DNS for hosts already known to be live. Bounded and
    /// individually timed out because on a network with no reverse zone every lookup runs to
    /// timeout, which would turn a one-minute sweep into many.</summary>
    private static async Task<Dictionary<string, string>> ResolveHostnamesAsync(List<string> addresses)
    {
        using var gate = new SemaphoreSlim(MaxConcurrentDnsLookups);
        var tasks = addresses.Select(async ip =>
        {
            await gate.WaitAsync();
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                var entry = await Dns.GetHostEntryAsync(ip, cts.Token);
                return (Ip: ip, Name: string.IsNullOrWhiteSpace(entry.HostName) ? null : entry.HostName);
            }
            catch (SocketException)
            {
                return (Ip: ip, Name: null);
            }
            catch (OperationCanceledException)
            {
                return (Ip: ip, Name: null);
            }
            finally
            {
                gate.Release();
            }
        });

        var results = await Task.WhenAll(tasks);
        return results.Where(r => r.Name is not null).ToDictionary(r => r.Ip, r => r.Name!, StringComparer.Ordinal);
    }
}
