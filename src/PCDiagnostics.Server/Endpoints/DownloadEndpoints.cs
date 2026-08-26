using System.IO;

namespace PCDiagnostics.Server.Endpoints;

public static class DownloadEndpoints
{
    private static readonly Dictionary<string, string> ContentTypes = new()
    {
        [".zip"] = "application/zip",
        [".exe"] = "application/vnd.microsoft.portable-executable"
    };

    public static void MapDownloadEndpoints(this WebApplication app)
    {
        app.MapGet("/downloads/files/{fileName}", (string fileName, HttpResponse response, IConfiguration config) =>
        {
            if (fileName != Path.GetFileName(fileName))
                return Results.BadRequest();

            var directory = config["Downloads:Directory"] ?? "DownloadableTools";
            var fullPath = Path.GetFullPath(Path.Combine(directory, fileName));
            if (!File.Exists(fullPath))
                return Results.NotFound();

            // These get rebuilt/replaced in place under the same filename, so browsers must never
            // serve a cached copy — a stale agent/tool zip silently "fixing nothing" is worse than
            // a 404.
            response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
            response.Headers.Pragma = "no-cache";

            var contentType = ContentTypes.GetValueOrDefault(Path.GetExtension(fileName), "application/octet-stream");
            return Results.File(fullPath, contentType, fileName, lastModified: null, enableRangeProcessing: false);
        }).RequireAuthorization();
    }
}
