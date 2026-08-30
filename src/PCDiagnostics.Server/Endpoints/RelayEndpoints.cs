using System.Net.Http;
using System.Net.Http.Headers;

namespace PCDiagnostics.Server.Endpoints;

/// <summary>Relay mode: a dumb transparent proxy, not a second copy of the collector's auth/storage
/// logic. Each Agent already carries its own per-machine API key from the central dashboard's Add
/// Machine page, so this just forwards the body + Authorization header upstream and mirrors back
/// whatever status came back. Use case: a site more comfortable with one machine reaching the
/// internet than every PC individually.
///
/// Every Agent-facing route needs a matching forward here — an endpoint that only exists on
/// ScanEndpoints/RemediationEndpoints silently 404s for any site running Relay mode.</summary>
public static class RelayEndpoints
{
    public static void MapRelayEndpoints(this WebApplication app, string upstreamUrl)
    {
        var baseUrl = upstreamUrl.TrimEnd('/');

        app.MapPost("/api/scans", (HttpRequest request, IHttpClientFactory factory) =>
            ForwardAsync(request, factory, HttpMethod.Post, $"{baseUrl}/api/scans"));

        app.MapGet("/api/machines/pending-actions", (HttpRequest request, IHttpClientFactory factory) =>
            ForwardAsync(request, factory, HttpMethod.Get, $"{baseUrl}/api/machines/pending-actions"));

        app.MapPost("/api/machines/pending-actions/{id:int}/result", (int id, HttpRequest request, IHttpClientFactory factory) =>
            ForwardAsync(request, factory, HttpMethod.Post, $"{baseUrl}/api/machines/pending-actions/{id}/result"));

        app.MapGet("/api/probe/devices", (HttpRequest request, IHttpClientFactory factory) =>
            ForwardAsync(request, factory, HttpMethod.Get, $"{baseUrl}/api/probe/devices"));

        app.MapPost("/api/probe/results", (HttpRequest request, IHttpClientFactory factory) =>
            ForwardAsync(request, factory, HttpMethod.Post, $"{baseUrl}/api/probe/results"));

        app.MapGet("/api/discovery/config", (HttpRequest request, IHttpClientFactory factory) =>
            ForwardAsync(request, factory, HttpMethod.Get, $"{baseUrl}/api/discovery/config"));

        app.MapPost("/api/discovery/report", (HttpRequest request, IHttpClientFactory factory) =>
            ForwardAsync(request, factory, HttpMethod.Post, $"{baseUrl}/api/discovery/report"));
    }

    private static async Task<IResult> ForwardAsync(HttpRequest request, IHttpClientFactory httpClientFactory, HttpMethod method, string target)
    {
        using var http = httpClientFactory.CreateClient();
        using var forwardRequest = new HttpRequestMessage(method, target);

        if (method != HttpMethod.Get)
        {
            var content = new StreamContent(request.Body);
            if (request.ContentType is not null)
                content.Headers.ContentType = MediaTypeHeaderValue.Parse(request.ContentType);
            forwardRequest.Content = content;
        }

        if (request.Headers.Authorization.Count > 0)
            forwardRequest.Headers.TryAddWithoutValidation("Authorization", request.Headers.Authorization.ToArray());

        using var response = await http.SendAsync(forwardRequest);
        var body = await response.Content.ReadAsStringAsync();
        return Results.Text(body, response.Content.Headers.ContentType?.ToString(), statusCode: (int)response.StatusCode);
    }
}
