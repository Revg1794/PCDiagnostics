using Microsoft.EntityFrameworkCore;
using PCDiagnostics.Server.Data;

namespace PCDiagnostics.Server.Services;

/// <summary>Periodically flags machines that haven't posted a scan in a while and alerts once per
/// staleness episode (not on every check) via <see cref="IAlertNotifier"/>.</summary>
public sealed class StaleMachineMonitor(
    IServiceScopeFactory scopeFactory,
    IConfiguration config,
    ILogger<StaleMachineMonitor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                await CheckAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Stale machine check failed");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task CheckAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var notifier = scope.ServiceProvider.GetRequiredService<IAlertNotifier>();
        var settingsProvider = scope.ServiceProvider.GetRequiredService<AlertSettingsProvider>();

        var (_, staleAfterHours) = await settingsProvider.GetAsync(ct);
        var cutoff = DateTimeOffset.UtcNow.AddHours(-staleAfterHours);

        var machines = await db.Machines.Include(m => m.Client).ToListAsync(ct);

        foreach (var machine in machines)
        {
            var lastActivity = machine.LastSeenAt ?? machine.CreatedAt;
            var isStale = lastActivity < cutoff;

            if (isStale && machine.StaleAlertSentAt is null)
            {
                // AlertDispatcher's own SaveChangesAsync persists this alongside the new AlertEvent.
                machine.StaleAlertSentAt = DateTimeOffset.UtcNow;

                var message = $"⚠️ {machine.Client?.Name} — \"{machine.Label}\" hasn't checked in since {lastActivity:yyyy-MM-dd HH:mm} UTC (over {staleAfterHours}h ago).";
                await AlertDispatcher.DispatchAsync(db, notifier, config, machine.Id, message, ct);
            }
        }
    }
}
