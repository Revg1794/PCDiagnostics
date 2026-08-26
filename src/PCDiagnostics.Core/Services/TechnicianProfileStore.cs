using System.Text.Json;
using PCDiagnostics.Core.Models;

namespace PCDiagnostics.Core.Services;

/// <summary>
/// Persists the technician's name/email/phone locally (per Windows user) so it's
/// remembered between scans and pre-fills future quotes.
/// </summary>
public static class TechnicianProfileStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "FullstackITSolutions", "PCDiagnostics", "technician-profile.json");

    public static TechnicianProfile Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new TechnicianProfile();
            var json = File.ReadAllText(FilePath);
            return JsonSerializer.Deserialize<TechnicianProfile>(json) ?? new TechnicianProfile();
        }
        catch
        {
            return new TechnicianProfile();
        }
    }

    public static void Save(TechnicianProfile profile)
    {
        var dir = Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(profile, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(FilePath, json);
    }
}
