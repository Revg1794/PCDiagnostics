using Microsoft.EntityFrameworkCore;
using PCDiagnostics.Server.Data;

namespace PCDiagnostics.Server.Services;

/// <summary>Reads alert config with the dashboard's Alert Settings row taking priority, falling
/// back to appsettings.json/environment config when no row exists yet — so a deployment that never
/// visits the new Settings page keeps behaving exactly as it does today.</summary>
public sealed class AlertSettingsProvider(ApplicationDbContext db, IConfiguration config)
{
    public async Task<(string? WebhookUrl, int StaleAfterHours)> GetAsync(CancellationToken cancellationToken = default)
    {
        var row = await db.AlertSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);

        var webhookUrl = row?.WebhookUrl ?? config["Alerts:WebhookUrl"];
        var staleAfterHours = row is not null ? row.StaleAfterHours : config.GetValue("Alerts:StaleAfterHours", 48);

        return (webhookUrl, staleAfterHours);
    }
}
