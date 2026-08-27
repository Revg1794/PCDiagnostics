namespace PCDiagnostics.Server.Data;

/// <summary>Singleton row (Id is always 1) holding dashboard-editable alert config. A missing row is
/// the expected first-run state — AlertSettingsProvider falls back to appsettings.json/environment
/// config in that case, so existing deployments keep working unchanged until someone visits the
/// Alert Settings page.</summary>
public sealed class AlertSettings
{
    public int Id { get; set; }
    public string? WebhookUrl { get; set; }
    public int StaleAfterHours { get; set; } = 48;
}
