using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace PCDiagnostics.Server.Services;

/// <summary>
/// Posts alerts to a Discord or Slack incoming webhook. Sends both "content" (Discord) and
/// "text" (Slack) keys in the same payload since each service ignores the field it doesn't use,
/// so one webhook URL setting works for either without asking which one is configured.
///
/// Editing a sent message (used when someone claims an alert) is a Discord-specific webhook
/// capability (?wait=true returns the message id; PATCH .../messages/{id} edits it). Slack's
/// plain incoming webhooks have no equivalent, so EditAsync degrades to a logged no-op there.
/// </summary>
public sealed class WebhookAlertNotifier(HttpClient http, AlertSettingsProvider settingsProvider, ILogger<WebhookAlertNotifier> logger) : IAlertNotifier
{
    public async Task<string?> NotifyAsync(string message, CancellationToken cancellationToken = default)
    {
        var (webhookUrl, _) = await settingsProvider.GetAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(webhookUrl))
        {
            logger.LogInformation("Alerts:WebhookUrl not configured, skipping notification: {Message}", message);
            return null;
        }

        var truncated = message.Length > 1900 ? message[..1900] + "..." : message;
        var payload = JsonSerializer.Serialize(new { content = truncated, text = truncated });

        try
        {
            var separator = webhookUrl.Contains('?') ? "&" : "?";
            using var content = new StringContent(payload, Encoding.UTF8, "application/json");
            var response = await http.PostAsync($"{webhookUrl}{separator}wait=true", content, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Webhook alert failed: {StatusCode} {Body}", response.StatusCode,
                    await response.Content.ReadAsStringAsync(cancellationToken));
                return null;
            }

            return await TryReadMessageIdAsync(response, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Webhook alert failed to send");
            return null;
        }
    }

    public async Task EditAsync(string providerMessageId, string newMessage, CancellationToken cancellationToken = default)
    {
        var (webhookUrl, _) = await settingsProvider.GetAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(webhookUrl))
            return;

        var truncated = newMessage.Length > 1900 ? newMessage[..1900] + "..." : newMessage;
        var payload = JsonSerializer.Serialize(new { content = truncated });

        try
        {
            using var content = new StringContent(payload, Encoding.UTF8, "application/json");
            var response = await http.PatchAsync($"{webhookUrl}/messages/{providerMessageId}", content, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogInformation("Could not edit alert message (provider may not support it): {StatusCode}", response.StatusCode);
            }
        }
        catch (Exception ex)
        {
            logger.LogInformation(ex, "Could not edit alert message (provider may not support it)");
        }
    }

    private static async Task<string?> TryReadMessageIdAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            return doc.RootElement.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
        }
        catch
        {
            return null;
        }
    }
}
