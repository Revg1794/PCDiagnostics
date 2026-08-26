using Microsoft.Win32;
using PCDiagnostics.Core.Models;

namespace PCDiagnostics.Core.Diagnostics;

public sealed class RegistryCheck : IDiagnosticCheck
{
    public string CategoryName => "Registry";

    private static readonly string[] UninstallKeyPaths =
    {
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
        @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
    };

    private static readonly (RegistryHive Hive, string Path)[] RunKeyPaths =
    {
        (RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"),
        (RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run"),
        (RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"),
    };

    public Task<IReadOnlyList<DiagnosticResult>> RunAsync(CancellationToken cancellationToken)
    {
        var results = new List<DiagnosticResult>();
        results.AddRange(CheckOrphanedUninstallEntries());
        results.AddRange(CheckStartupBloat());
        return Task.FromResult<IReadOnlyList<DiagnosticResult>>(results);
    }

    private static IEnumerable<DiagnosticResult> CheckOrphanedUninstallEntries()
    {
        var orphaned = new List<string>();
        var total = 0;

        foreach (var path in UninstallKeyPaths)
        {
            using var uninstallKey = Registry.LocalMachine.OpenSubKey(path);
            if (uninstallKey is null) continue;

            foreach (var subKeyName in uninstallKey.GetSubKeyNames())
            {
                using var subKey = uninstallKey.OpenSubKey(subKeyName);
                if (subKey is null) continue;

                var displayName = subKey.GetValue("DisplayName") as string;
                if (string.IsNullOrWhiteSpace(displayName)) continue;
                total++;

                var installLocation = subKey.GetValue("InstallLocation") as string;
                var uninstallString = subKey.GetValue("UninstallString") as string;

                // An entry with an InstallLocation that no longer exists on disk usually means a
                // broken/incomplete uninstall left registry debris behind.
                if (!string.IsNullOrWhiteSpace(installLocation) && !Directory.Exists(installLocation))
                {
                    orphaned.Add(displayName);
                }
            }
        }

        if (orphaned.Count > 0)
        {
            yield return DiagnosticResult.Warning("Registry", "Orphaned Uninstall Entries",
                $"{orphaned.Count} of {total} installed-program registry entries point to a missing install folder.",
                "These are typically leftover debris from incomplete uninstalls. A registry cleaner or manual removal can tidy this up — low risk, cosmetic only.",
                details: string.Join(", ", orphaned.Take(10)) + (orphaned.Count > 10 ? ", ..." : ""));
        }
        else
        {
            yield return DiagnosticResult.Ok("Registry", "Orphaned Uninstall Entries",
                $"No orphaned entries found among {total} installed programs.");
        }
    }

    private static IEnumerable<DiagnosticResult> CheckStartupBloat()
    {
        var totalEntries = 0;
        var names = new List<string>();

        foreach (var (hive, path) in RunKeyPaths)
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
            using var runKey = baseKey.OpenSubKey(path);
            if (runKey is null) continue;

            foreach (var valueName in runKey.GetValueNames())
            {
                totalEntries++;
                names.Add(valueName);
            }
        }

        var startupFolder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        if (Directory.Exists(startupFolder))
        {
            foreach (var file in Directory.GetFiles(startupFolder))
            {
                totalEntries++;
                names.Add(Path.GetFileNameWithoutExtension(file));
            }
        }

        if (totalEntries >= 15)
        {
            yield return DiagnosticResult.Warning("Registry", "Startup Programs",
                $"{totalEntries} programs are configured to launch at startup.",
                "A large number of startup entries slows boot time. Review Task Manager > Startup apps and disable anything unnecessary.",
                details: string.Join(", ", names.Take(15)) + (names.Count > 15 ? ", ..." : ""));
        }
        else if (totalEntries >= 8)
        {
            yield return DiagnosticResult.Info("Registry", "Startup Programs",
                $"{totalEntries} programs are configured to launch at startup.");
        }
        else
        {
            yield return DiagnosticResult.Ok("Registry", "Startup Programs", $"{totalEntries} programs configured to launch at startup.");
        }
    }
}
