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
            if (!TryGetBearerToken(request, out var apiKey))
                return Results.Unauthorized();

            var apiKeyHash = ApiKey.Hash(apiKey);
            var machine = await db.Machines.Include(m => m.Client).FirstOrDefaultAsync(m => m.ApiKeyHash == apiKeyHash);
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

    private static bool TryGetBearerToken(HttpRequest request, out string token)
    {
        token = "";
        var header = request.Headers.Authorization.ToString();
        const string prefix = "Bearer ";
        if (string.IsNullOrEmpty(header) || !header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return false;

        token = header[prefix.Length..].Trim();
        return token.Length > 0;
    }
}
