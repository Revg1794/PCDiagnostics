using System.Management;
using PCDiagnostics.Core.Models;

namespace PCDiagnostics.Core.Diagnostics;

public sealed class SystemInfoCheck : IDiagnosticCheck
{
    public string CategoryName => "System Info";

    public Task<IReadOnlyList<DiagnosticResult>> RunAsync(CancellationToken cancellationToken)
    {
        var results = new List<DiagnosticResult>();

        using var osSearcher = new ManagementObjectSearcher(
            "SELECT Caption, Version, BuildNumber, LastBootUpTime, OSArchitecture FROM Win32_OperatingSystem");
        foreach (ManagementObject os in osSearcher.Get())
        {
            var caption = os["Caption"]?.ToString()?.Trim() ?? "Unknown OS";
            var version = os["Version"]?.ToString() ?? "";
            var build = os["BuildNumber"]?.ToString() ?? "";
            var arch = os["OSArchitecture"]?.ToString() ?? "";
            var lastBoot = ManagementDateTimeConverter.ToDateTime(os["LastBootUpTime"]?.ToString() ?? "");
            var uptime = DateTime.Now - lastBoot;

            results.Add(DiagnosticResult.Info("System Info", "Operating System",
                $"{caption} ({arch}), version {version}, build {build}"));

            if (uptime.TotalDays > 14)
            {
                results.Add(DiagnosticResult.Warning("System Info", "Uptime",
                    $"System has not been restarted in {uptime.TotalDays:F0} days.",
                    "Restart the PC — long uptimes accumulate memory leaks and stall pending updates."));
            }
            else
            {
                results.Add(DiagnosticResult.Ok("System Info", "Uptime",
                    $"System restarted {uptime.TotalHours:F0} hours ago."));
            }
        }

        using var csSearcher = new ManagementObjectSearcher(
            "SELECT Manufacturer, Model, TotalPhysicalMemory FROM Win32_ComputerSystem");
        foreach (ManagementObject cs in csSearcher.Get())
        {
            var manufacturer = cs["Manufacturer"]?.ToString() ?? "";
            var model = cs["Model"]?.ToString() ?? "";
            var totalMemBytes = Convert.ToUInt64(cs["TotalPhysicalMemory"] ?? 0UL);
            results.Add(DiagnosticResult.Info("System Info", "Hardware",
                $"{manufacturer} {model}, {totalMemBytes / (1024.0 * 1024 * 1024):F1} GB RAM installed"));
        }

        using var cpuSearcher = new ManagementObjectSearcher(
            "SELECT Name, NumberOfCores, NumberOfLogicalProcessors FROM Win32_Processor");
        foreach (ManagementObject cpu in cpuSearcher.Get())
        {
            var name = cpu["Name"]?.ToString()?.Trim() ?? "Unknown CPU";
            var cores = cpu["NumberOfCores"]?.ToString() ?? "?";
            var threads = cpu["NumberOfLogicalProcessors"]?.ToString() ?? "?";
            results.Add(DiagnosticResult.Info("System Info", "Processor",
                $"{name} ({cores} cores / {threads} threads)"));
        }

        return Task.FromResult<IReadOnlyList<DiagnosticResult>>(results);
    }
}
