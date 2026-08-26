using System.Net.Http;
using System.Net.Http.Headers;

namespace PCDiagnostics.Server.Endpoints;

/// <summary>Relay mode: a dumb transparent proxy, not a second copy of the collector's auth/storage
/// logic. Each Agent already carries its own per-machine API key from the central dashboard's Add
/// Machine page, so this just forwards the body + Authorization header upstream and mirrors back
/// whatever status came back. Use case: a site more comfortable with one machine reaching the
/// internet than every PC individually.</summary>
public static class RelayEndpoints
{
    public static void MapRelayEndpoints(this WebApplication app, string upstreamUrl)
    {
        var target = $"{upstreamUrl.TrimEnd('/')}/api/scans";

        app.MapPost("/api/scans", async (HttpRequest request, IHttpClientFactory httpClientFactory) =>
        {
            using var http = httpClientFactory.CreateClient();
            using var content = new StreamContent(request.Body);
            if (request.ContentType is not null)
                content.Headers.ContentType = MediaTypeHeaderValue.Parse(request.ContentType);

            using var forwardRequest = new HttpRequestMessage(HttpMethod.Post, target) { Content = content };
            if (request.Headers.Authorization.Count > 0)
                forwardRequest.Headers.TryAddWithoutValidation("Authorization", request.Headers.Authorization.ToArray());

            using var response = await http.SendAsync(forwardRequest);
            var body = await response.Content.ReadAsStringAsync();
            return Results.Text(body, response.Content.Headers.ContentType?.ToString(), statusCode: (int)response.StatusCode);
        });
    }
}
