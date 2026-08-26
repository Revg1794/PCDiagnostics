namespace PCDiagnostics.Server.Services;

public interface IAlertNotifier
{
    /// <summary>Sends an alert. Returns the provider's message id if it gave one back (so the message can later be edited to show a claim), or null otherwise.</summary>
    Task<string?> NotifyAsync(string message, CancellationToken cancellationToken = default);

    /// <summary>Edits a previously-sent message in place, if the provider supports it. No-ops (logged) if it doesn't.</summary>
    Task EditAsync(string providerMessageId, string newMessage, CancellationToken cancellationToken = default);
}
