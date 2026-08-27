using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using PCDiagnostics.Server.Data;
using PCDiagnostics.Server.Services;

namespace PCDiagnostics.Server.Endpoints;

public static class ScanEndpoints
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static void MapScanEndpoints(this WebApplication app)
    {
        app.MapPost("/api/scans", async (HttpRequest request, ApplicationDbContext db, IAlertNotifier notifier, IConfiguration config) =>
        {
            var machine = await MachineAuth.AuthenticateAsync(request, db);
            if (machine is null)
                return Results.Unauthorized();

            using var reader = new StreamReader(request.Body);
            var rawJson = await reader.ReadToEndAsync();

            ScanReport? report;
            try
            {
                report = JsonSerializer.Deserialize<ScanReport>(rawJson, JsonOptions);
            }
            catch (JsonException)
            {
                return Results.BadRequest("Invalid ScanReport JSON.");
            }

            if (report is null)
                return Results.BadRequest("Invalid ScanReport JSON.");

            // Ordered by Id (not CompletedAt) since SQLite can't translate ORDER BY on DateTimeOffset server-side.
            var previousScan = await db.ScanRecords
                .Where(s => s.MachineId == machine.Id)
                .OrderByDescending(s => s.Id)
                .FirstOrDefaultAsync();

            var now = DateTimeOffset.UtcNow;

            db.ScanRecords.Add(new ScanRecord
            {
                MachineId = machine.Id,
                CompletedAt = report.CompletedAt,
                ReceivedAt = now,
                HealthScore = report.HealthScore,
                CriticalCount = report.CriticalCount,
                WarningCount = report.WarningCount,
                OkCount = report.OkCount,
                ReportJson = rawJson
            });

            machine.LastSeenAt = now;
            machine.StaleAlertSentAt = null;

            // Only overwrite with a real value — never null. The Agent's ID read (--get-id) has
            // documented per-version flakiness and runs under SYSTEM in the daily scheduled task,
            // so a single failed read is expected noise; nulling here would make the dashboard's
            // Connect card silently vanish until a later scan happened to succeed. The cost is
            // that a genuinely uninstalled RustDesk leaves a stale ID behind — which fails
            // visibly (Connect can't reach it) rather than invisibly, the better failure mode.
            if (report.RustDeskId is not null)
                machine.RustDeskId = report.RustDeskId;

            await db.SaveChangesAsync();

            var previousCriticalCount = previousScan?.CriticalCount ?? 0;
            if (report.CriticalCount > previousCriticalCount)
            {
                var previousCriticalKeys = GetPreviousCriticalKeys(previousScan);
                var currentCriticals = report.Results.Where(r => r.Severity == Severity.Critical).ToList();
                var newCriticals = currentCriticals.Where(r => !previousCriticalKeys.Contains((r.Category, r.Name))).ToList();

                // Falls back to all current criticals if none matched as "new" by (Category, Name) —
                // keeps the alert non-empty even if a finding's wording changed between scans.
                var findingsToShow = newCriticals.Count > 0 ? newCriticals : currentCriticals;
                var findingLines = findingsToShow.Select(r =>
                {
                    var line = $"• {r.Category} — {r.Name}: {r.Message}";
                    if (!string.IsNullOrWhiteSpace(r.Recommendation))
                        line += $"\n  → {r.Recommendation}";
                    return line;
                });

                var message =
                    $"🔴 {machine.Client?.Name} — \"{machine.Label}\" now has {report.CriticalCount} critical finding(s) (was {previousCriticalCount}). Health score {report.HealthScore}.\n" +
                    string.Join("\n", findingLines);

                await AlertDispatcher.DispatchAsync(db, notifier, config, machine.Id, message);
            }

            return Results.Created();
        });
    }

    private static HashSet<(string Category, string Name)> GetPreviousCriticalKeys(ScanRecord? previousScan)
    {
        if (previousScan is null)
            return [];

        try
        {
            var previousReport = JsonSerializer.Deserialize<ScanReport>(previousScan.ReportJson, JsonOptions);
            return previousReport?.Results
                .Where(r => r.Severity == Severity.Critical)
                .Select(r => (r.Category, r.Name))
                .ToHashSet() ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

}
