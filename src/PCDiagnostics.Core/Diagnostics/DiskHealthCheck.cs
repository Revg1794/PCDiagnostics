using System.Diagnostics;
using System.Management;
using PCDiagnostics.Core.Models;

namespace PCDiagnostics.Core.Diagnostics;

public sealed class DiskHealthCheck : IDiagnosticCheck
{
    public string CategoryName => "Disk";

    public async Task<IReadOnlyList<DiagnosticResult>> RunAsync(CancellationToken cancellationToken)
    {
        var results = new List<DiagnosticResult>();

        // Overall drive status (works for most drives without needing the SMART-specific WMI namespace).
        using var driveSearcher = new ManagementObjectSearcher(
            "SELECT Model, Status, Size, InterfaceType FROM Win32_DiskDrive");
        foreach (ManagementObject drive in driveSearcher.Get())
        {
            var model = drive["Model"]?.ToString()?.Trim() ?? "Unknown drive";
            var status = drive["Status"]?.ToString() ?? "Unknown";
            var sizeBytes = Convert.ToUInt64(drive["Size"] ?? 0UL);

            if (string.Equals(status, "OK", StringComparison.OrdinalIgnoreCase))
            {
                results.Add(DiagnosticResult.Ok("Disk", model,
                    $"Status OK, {sizeBytes / (1024.0 * 1024 * 1024):F0} GB."));
            }
            else
            {
                results.Add(DiagnosticResult.Critical("Disk", model,
                    $"Drive reports status '{status}'.",
                    "Back up data immediately and consider replacing this drive."));
            }
        }

        // SMART predict-failure status, when the vendor driver exposes it (root\wmi namespace).
        try
        {
            var scope = new ManagementScope(@"\\.\root\wmi");
            scope.Connect();
            using var smartSearcher = new ManagementObjectSearcher(scope,
                new ObjectQuery("SELECT InstanceName, PredictFailure FROM MSStorageDriver_FailurePredictStatus"));
            var any = false;
            foreach (ManagementObject item in smartSearcher.Get())
            {
                any = true;
                var predictFailure = (bool)(item["PredictFailure"] ?? false);
                var instance = item["InstanceName"]?.ToString() ?? "disk";
                if (predictFailure)
                {
                    results.Add(DiagnosticResult.Critical("Disk", "SMART Status",
                        $"SMART predicts imminent failure for: {instance}",
                        "Back up this drive immediately and replace it."));
                }
            }
            if (!any)
            {
                results.Add(DiagnosticResult.Info("Disk", "SMART Status",
                    "No SMART predict-failure data exposed by this system's storage drivers."));
            }
        }
        catch (Exception ex)
        {
            results.Add(DiagnosticResult.Info("Disk", "SMART Status",
                $"SMART predict-failure data unavailable on this system: {ex.Message}"));
        }

        // Free disk space per fixed volume.
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed))
        {
            var freePct = 100.0 * drive.AvailableFreeSpace / drive.TotalSize;
            var freeGb = drive.AvailableFreeSpace / (1024.0 * 1024 * 1024);

            if (freePct < 5)
            {
                results.Add(DiagnosticResult.Critical("Disk", $"Free Space ({drive.Name})",
                    $"Only {freeGb:F1} GB ({freePct:F0}%) free.",
                    "Free up disk space immediately — Windows needs headroom for updates, paging, and temp files."));
            }
            else if (freePct < 15)
            {
                results.Add(DiagnosticResult.Warning("Disk", $"Free Space ({drive.Name})",
                    $"{freeGb:F1} GB ({freePct:F0}%) free.",
                    "Consider cleaning up disk space soon."));
            }
            else
            {
                results.Add(DiagnosticResult.Ok("Disk", $"Free Space ({drive.Name})", $"{freeGb:F1} GB ({freePct:F0}%) free."));
            }
        }

        // Filesystem "dirty bit" — set when NTFS detects corruption that needs chkdsk to repair.
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed))
        {
            var driveLetter = drive.Name.TrimEnd('\\');
            try
            {
                var output = await RunFsutilDirtyQueryAsync(driveLetter, cancellationToken);
                var lower = output.ToLowerInvariant();

                if (lower.Contains("not dirty"))
                {
                    results.Add(DiagnosticResult.Ok("Disk", $"Filesystem Integrity ({driveLetter})", "No dirty bit set."));
                }
                else if (lower.Contains("dirty"))
                {
                    results.Add(DiagnosticResult.Warning("Disk", $"Filesystem Integrity ({driveLetter})",
                        "Volume dirty bit is set — filesystem inconsistencies were detected.",
                        $"Run \"chkdsk {driveLetter} /f\" (requires a restart) to repair."));
                }
                else
                {
                    results.Add(DiagnosticResult.Info("Disk", $"Filesystem Integrity ({driveLetter})", $"Unrecognized fsutil output: {output.Trim()}"));
                }
            }
            catch (Exception ex)
            {
                results.Add(DiagnosticResult.Info("Disk", $"Filesystem Integrity ({driveLetter})", $"Could not check dirty bit: {ex.Message}"));
            }
        }

        return results;
    }

    private static async Task<string> RunFsutilDirtyQueryAsync(string driveLetter, CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo("fsutil.exe", $"dirty query {driveLetter}")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start fsutil.exe");
        var stdout = await process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderr = await process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);

        return string.IsNullOrWhiteSpace(stdout) ? stderr : stdout;
    }
}
