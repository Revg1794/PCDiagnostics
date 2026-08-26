#if WINDOWS
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PCDiagnostics.Server;

/// <summary>Windows-only: backs the setup wizard's config file. The Linux/systemd deployment
/// configures Mode/Port/etc. via environment variables instead and never touches this.</summary>
public static class ServerConfigStore
{
    public static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "FullstackITSolutions", "PCDiagnostics", "server-config.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static ServerConfig? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            var json = File.ReadAllText(FilePath);
            return JsonSerializer.Deserialize<ServerConfig>(json, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public static void Save(ServerConfig config)
    {
        var dir = Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(FilePath, json);
    }

    public static void Delete()
    {
        File.Delete(FilePath);
    }
}
#endif
