using System.Net;
using Microsoft.EntityFrameworkCore;
using PCDiagnostics.Server.Data;

namespace PCDiagnostics.Server.Endpoints;

/// <summary>Discovery check-in: the probe asks whether discovery is on for its client, and if so
/// reports the live hosts it found on its own subnet. Everything here writes to DiscoveredDevices
/// only — a suggestion never becomes a monitored NetworkDevice without someone clicking Add.</summary>
public static class NetworkDiscoveryEndpoints
{
    private const int MaxHostsPerReport = 1024;
    private const int MaxHostnameLength = 300;

    public static void MapNetworkDiscoveryEndpoints(this WebApplication app)
    {
        app.MapGet("/api/discovery/config", async (HttpRequest request, ApplicationDbContext db) =>
        {
            var machine = await MachineAuth.AuthenticateAsync(request, db);
            if (machine is null)
                return Results.Unauthorized();

            // MachineAuth already includes Client.
            return Results.Ok(new DiscoveryConfigDto
            {
                Enabled = machine.Client?.DiscoveryEnabled == true,
                SweepRequested = machine.Client?.DiscoveryRequestedAt is not null
            });
        });

        app.MapPost("/api/discovery/report", async (DiscoveryReportDto report, HttpRequest request, ApplicationDbContext db) =>
        {
            var machine = await MachineAuth.AuthenticateAsync(request, db);
            if (machine is null)
                return Results.Unauthorized();

            // Turning discovery off between the agent's config fetch and this post is a race, not an
            // error — accept the request and store nothing, the same tolerance the probe's ingest
            // shows for devices deleted mid-cycle.
            if (machine.Client?.DiscoveryEnabled != true)
                return Results.Ok(new DiscoveryIngestResultDto { NewCount = 0, UpdatedCount = 0, SkippedCount = report.Hosts.Count });

            var now = DateTimeOffset.UtcNow;
            var subnet = Truncate(report.SubnetCidr, 64);

            // Exclusion sets, loaded once rather than per host.
            var monitoredHosts = (await db.NetworkDevices
                .Where(d => d.ClientId == machine.ClientId)
                .Select(d => d.Host)
                .ToListAsync())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var enrolledHostnames = (await db.Machines
                .Where(m => m.ClientId == machine.ClientId && m.EnrolledHostname != null)
                .Select(m => m.EnrolledHostname!)
                .ToListAsync())
                .Select(ShortName)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var existing = await db.DiscoveredDevices
                .Where(d => d.ClientId == machine.ClientId)
                .ToListAsync();

            int newCount = 0, updatedCount = 0, skippedCount = 0;
            var consumed = new HashSet<int>();

            foreach (var host in report.Hosts.Take(MaxHostsPerReport))
            {
                // Never trust the agent's formatting or values: validate the address, re-normalise
                // the MAC here, and bound the hostname before any of it reaches the database.
                if (!IPAddress.TryParse(host.IpAddress, out var parsed) ||
                    parsed.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
                {
                    skippedCount++;
                    continue;
                }

                var ip = parsed.ToString();
                var mac = NormalizeMac(host.MacAddress);
                var hostname = Truncate(host.Hostname, MaxHostnameLength);

                // MAC first, so a device that changed address is recognised rather than re-suggested.
                // The MacAddress-is-null qualifier on the IP fallback is load-bearing: without it a
                // device that moved from .50 to .60 would be matched by whatever now sits at .50,
                // silently merging two devices into one row.
                var match = mac is not null
                    ? existing.FirstOrDefault(d => d.MacAddress == mac && !consumed.Contains(d.Id))
                    : null;
                match ??= existing.FirstOrDefault(d => d.MacAddress is null && d.IpAddress == ip && !consumed.Contains(d.Id));

                if (match is not null)
                {
                    consumed.Add(match.Id);
                    match.LastSeenAt = now;
                    match.IpAddress = ip;
                    match.RespondedToPing = host.RespondedToPing;
                    match.FoundInArp = host.FoundInArp;
                    // Backfill only — a null this sweep must never erase a good value from a previous one.
                    match.MacAddress ??= mac;
                    match.Hostname ??= hostname;
                    match.SubnetCidr ??= subnet;
                    // Status is deliberately untouched: that is what keeps Ignored permanent and
                    // stops an already-Added device reappearing as a fresh suggestion.
                    updatedCount++;
                    continue;
                }

                var shortName = hostname is null ? null : ShortName(hostname);
                var alreadyKnown =
                    monitoredHosts.Contains(ip) ||
                    (hostname is not null && monitoredHosts.Contains(hostname)) ||
                    (shortName is not null && (monitoredHosts.Contains(shortName) || enrolledHostnames.Contains(shortName))) ||
                    string.Equals(ip, report.ProbeIpAddress, StringComparison.OrdinalIgnoreCase);

                if (alreadyKnown)
                {
                    skippedCount++;
                    continue;
                }

                var created = new DiscoveredDevice
                {
                    ClientId = machine.ClientId,
                    IpAddress = ip,
                    MacAddress = mac,
                    Hostname = hostname,
                    RespondedToPing = host.RespondedToPing,
                    FoundInArp = host.FoundInArp,
                    SubnetCidr = subnet,
                    Status = DiscoveredDeviceStatus.New,
                    FirstSeenAt = now,
                    LastSeenAt = now
                };
                db.DiscoveredDevices.Add(created);
                existing.Add(created);
                newCount++;
            }

            // A completed sweep satisfies any outstanding "Discover now", whatever it found.
            if (machine.Client is not null)
                machine.Client.DiscoveryRequestedAt = null;

            await db.SaveChangesAsync();

            return Results.Ok(new DiscoveryIngestResultDto
            {
                NewCount = newCount,
                UpdatedCount = updatedCount,
                SkippedCount = skippedCount
            });
        });
    }

    /// <summary>Reverse DNS returns FQDNs while machines enrol under a short name, so comparisons
    /// between the two only work on the leading label.</summary>
    private static string ShortName(string hostname)
    {
        var dot = hostname.IndexOf('.');
        return dot > 0 ? hostname[..dot] : hostname;
    }

    private static string? Truncate(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : (value.Length > max ? value[..max] : value);

    /// <summary>Reduces whatever the agent sent to AA-BB-CC-DD-EE-FF, or null if it isn't 12 hex
    /// digits. Normalising server-side means the identity match can't be defeated by formatting.</summary>
    private static string? NormalizeMac(string? mac)
    {
        if (string.IsNullOrWhiteSpace(mac))
            return null;

        var hex = new string(mac.Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();
        return hex.Length == 12
            ? string.Join('-', Enumerable.Range(0, 6).Select(i => hex.Substring(i * 2, 2)))
            : null;
    }
}
