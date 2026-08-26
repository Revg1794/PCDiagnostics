using PCDiagnostics.Core.Models;

namespace PCDiagnostics.Core.Diagnostics;

public sealed class TempFilesCheck : IDiagnosticCheck
{
    public string CategoryName => "Disk Cleanup";

    public Task<IReadOnlyList<DiagnosticResult>> RunAsync(CancellationToken cancellationToken)
    {
        var results = new List<DiagnosticResult>();

        var userTemp = Path.GetTempPath();
        var windowsTemp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp");

        var totalBytes = GetDirectorySizeSafe(userTemp) + GetDirectorySizeSafe(windowsTemp);
        var totalGb = totalBytes / (1024.0 * 1024 * 1024);

        if (totalGb >= 5)
        {
            results.Add(DiagnosticResult.Warning("Disk Cleanup", "Temp Files",
                $"Temp folders contain {totalGb:F1} GB of files.",
                "Run Disk Cleanup or Storage Sense to reclaim space — temp files are safe to delete."));
        }
        else
        {
            results.Add(DiagnosticResult.Ok("Disk Cleanup", "Temp Files", $"Temp folders contain {totalGb:F2} GB."));
        }

        return Task.FromResult<IReadOnlyList<DiagnosticResult>>(results);
    }

    private static long GetDirectorySizeSafe(string path)
    {
        if (!Directory.Exists(path)) return 0;

        long total = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                try
                {
                    total += new FileInfo(file).Length;
                }
                catch
                {
                    // Locked/permission-denied files are common in temp folders — skip them.
                }
            }
        }
        catch
        {
            // Permission-denied subdirectories — best-effort total is still useful.
        }

        return total;
    }
}
