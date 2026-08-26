using PCDiagnostics.Server.Data;

namespace PCDiagnostics.Server.Services;

/// <summary>Records an alert as an <see cref="AlertEvent"/> (so it can be claimed later), sends
/// it with a claim link appended, then stores the provider's message id so the message can be
/// edited in place once someone claims it.</summary>
public static class AlertDispatcher
{
    public static async Task DispatchAsync(
        ApplicationDbContext db,
        IAlertNotifier notifier,
        IConfiguration config,
        int machineId,
        string baseMessage,
        CancellationToken cancellationToken = default)
    {
        var alertEvent = new AlertEvent
        {
            MachineId = machineId,
            Message = baseMessage,
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.AlertEvents.Add(alertEvent);
        await db.SaveChangesAsync(cancellationToken);

        var collectorUrl = (config["Fleet:CollectorUrl"] ?? "").TrimEnd('/');
        var claimLink = $"{collectorUrl}/alerts/{alertEvent.Id}/claim";
        var fullMessage = $"{baseMessage}\n\n🔗 Claim this: {claimLink}";

        var providerMessageId = await notifier.NotifyAsync(fullMessage, cancellationToken);
        if (providerMessageId is not null)
        {
            alertEvent.ProviderMessageId = providerMessageId;
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
