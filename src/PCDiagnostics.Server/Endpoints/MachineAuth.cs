using Microsoft.EntityFrameworkCore;
using PCDiagnostics.Server.Data;

namespace PCDiagnostics.Server.Endpoints;

/// <summary>Shared bearer-token authentication for Agent-facing endpoints — resolves the request's
/// Authorization header to the Machine whose API key hash matches, or null if missing/invalid.
/// Used by both ScanEndpoints and RemediationEndpoints so there's one place that knows the header
/// format and lookup.</summary>
public static class MachineAuth
{
    public static async Task<Machine?> AuthenticateAsync(HttpRequest request, ApplicationDbContext db)
    {
        if (!TryGetBearerToken(request, out var apiKey))
            return null;

        var apiKeyHash = ApiKey.Hash(apiKey);
        return await db.Machines.Include(m => m.Client).FirstOrDefaultAsync(m => m.ApiKeyHash == apiKeyHash);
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
