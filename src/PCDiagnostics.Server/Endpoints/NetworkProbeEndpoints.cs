using Microsoft.EntityFrameworkCore;
using PCDiagnostics.Server.Data;
using PCDiagnostics.Server.Services;

namespace PCDiagnostics.Server.Endpoints;

/// <summary>Probe check-in: an enrolled machine acting as its site's network probe fetches its
/// client's device list, checks each device, and posts results. Transition detection happens here
/// at ingest (the probe reports every 5 minutes) rather than in a background service — silence is
/// not the signal the way it is for StaleMachineMonitor.</summary>
public static class NetworkProbeEndpoints
{
    public static void MapNetworkProbeEndpoints(this WebApplication app)
    {
        app.MapGet("/api/probe/devices", async (HttpRequest request, ApplicationDbContext db) =>
        {
            var machine = await MachineAuth.AuthenticateAsync(request, db);
            if (machine is null)
                return Results.Unauthorized();

            var targets = await db.NetworkDevices
                .Where(d => d.ClientId == machine.ClientId)
                .Select(d => new ProbeTargetDto { Id = d.Id, Label = d.Label, Host = d.Host, TcpPort = d.TcpPort })
                .ToListAsync();

            return Results.Ok(targets);
        });

        app.MapPost("/api/probe/results", async (ProbeReportDto report, HttpRequest request, ApplicationDbContext db, IAlertNotifier notifier, IConfiguration config) =>
        {
            var machine = await MachineAuth.AuthenticateAsync(request, db);
            if (machine is null)
                return Results.Unauthorized();

            var deviceIds = report.Results.Select(r => r.DeviceId).ToList();
            // Ownership by client, and unknown ids are skipped silently — a device deleted on the
            // dashboard between the probe's GET and this POST is expected batch behavior, not an error.
            var devices = await db.NetworkDevices
                .Where(d => d.ClientId == machine.ClientId && deviceIds.Contains(d.Id))
                .ToDictionaryAsync(d => d.Id);

            var now = DateTimeOffset.UtcNow;

            foreach (var result in report.Results)
            {
                if (!devices.TryGetValue(result.DeviceId, out var device))
                    continue;

                // A configured port is authoritative — it's the thing the user explicitly asked
                // to monitor — and ping only decides for devices without one. Requiring both
                // instead marks any ICMP-blocking host permanently down even while its service
                // answers perfectly, which is the Windows Firewall default on Private/Public
                // profiles and common on hardened appliances. Found on a real VM: the Fleet
                // Server itself reported down with TCP 5000 responding.
                var up = result.TcpSuccess ?? result.PingSuccess;
                device.LastCheckedAt = now;

                if (up)
                {
                    device.LastSeenUpAt = now;
                    device.ConsecutiveFailures = 0;

                    if (device.IsUp != true) // recovery, or first-ever result
                    {
                        // Recovery only fires when the down alert actually went out — a blip that
                        // never crossed the 2-cycle threshold, or an outage with alerts disabled,
                        // produces no recovery noise either.
                        var downAlertWasSent = device.IsUp == false && device.DownAlertSentAt is not null;
                        device.IsUp = true;
                        device.LastStateChangeAt = now;
                        device.DownAlertSentAt = null;

                        if (downAlertWasSent && device.AlertsEnabled)
                        {
                            var message = $"✅ {machine.Client?.Name} — network device \"{device.Label}\" ({device.Host}) is back up.";
                            await AlertDispatcher.DispatchForDeviceAsync(db, notifier, config, device.Id, message);
                        }
                    }
                }
                else
                {
                    device.ConsecutiveFailures++;

                    // 2 consecutive misses (~10 minutes at the 5-minute cadence) before declaring
                    // down — one dropped ping or a quick reboot never pages anyone.
                    if (device.ConsecutiveFailures >= 2 && device.IsUp != false)
                    {
                        device.IsUp = false;
                        device.LastStateChangeAt = now;

                        if (device.AlertsEnabled)
                        {
                            // Latch (StaleAlertSentAt pattern) — AlertDispatcher's own save flushes it.
                            device.DownAlertSentAt = now;
                            var message = $"🔴 {machine.Client?.Name} — network device \"{device.Label}\" ({device.Host}) is down (2 consecutive failed checks).";
                            await AlertDispatcher.DispatchForDeviceAsync(db, notifier, config, device.Id, message);
                        }
                    }
                }
            }

            // Covers every path that didn't dispatch an alert (steady-state, first miss, disabled).
            await db.SaveChangesAsync();

            return Results.Ok();
        });
    }
}
