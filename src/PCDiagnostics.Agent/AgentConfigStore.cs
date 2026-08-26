using System.IO;
using System.Text.Json;

namespace PCDiagnostics.Agent;

public static class AgentConfigStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "FullstackITSolutions", "PCDiagnostics", "agent-config.json");

    public static AgentConfig? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            var json = File.ReadAllText(FilePath);
            return JsonSerializer.Deserialize<AgentConfig>(json);
        }
        catch
        {
            return null;
        }
    }

    public static void Save(AgentConfig config)
    {
        var dir = Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(FilePath, json);
    }

    // Removes config + the agent log, mirroring uninstall-agent.ps1's Remove-Item -Recurse on the
    // same folder.
    public static void DeleteAll()
    {
        var dir = Path.GetDirectoryName(FilePath)!;
        if (Directory.Exists(dir))
            Directory.Delete(dir, recursive: true);
    }
}
