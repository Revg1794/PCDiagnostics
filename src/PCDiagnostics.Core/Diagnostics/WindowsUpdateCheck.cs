using Microsoft.Win32;
using System.Management;
using PCDiagnostics.Core.Models;

namespace PCDiagnostics.Core.Diagnostics;

public sealed class WindowsUpdateCheck : IDiagnosticCheck
{
    public string CategoryName => "Windows Update";

    public Task<IReadOnlyList<DiagnosticResult>> RunAsync(CancellationToken cancellationToken)
    {
        var results = new List<DiagnosticResult>();

        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT InstalledOn FROM Win32_QuickFixEngineering");

            DateTime? mostRecent = null;
            foreach (ManagementObject hotfix in searcher.Get())
            {
                var raw = hotfix["InstalledOn"]?.ToString();
                if (string.IsNullOrWhiteSpace(raw)) continue;
                if (DateTime.TryParse(raw, out var installed))
                {
                    if (mostRecent is null || installed > mostRecent) mostRecent = installed;
                }
            }

            if (mostRecent is null)
            {
                results.Add(DiagnosticResult.Info("Windows Update", "Last Update", "Could not determine last update install date."));
            }
            else
            {
                var age = DateTime.Now - mostRecent.Value;
                if (age.TotalDays > 60)
                {
                    results.Add(DiagnosticResult.Warning("Windows Update", "Last Update",
                        $"Most recent update was installed {age.TotalDays:F0} days ago ({mostRecent.Value:yyyy-MM-dd}).",
                        "Run Windows Update — missing security patches is a real risk even without a dedicated security tool."));
                }
                else
                {
                    results.Add(DiagnosticResult.Ok("Windows Update", "Last Update",
                        $"Most recent update installed {age.TotalDays:F0} days ago ({mostRecent.Value:yyyy-MM-dd})."));
                }
            }
        }
        catch (Exception ex)
        {
            results.Add(DiagnosticResult.Info("Windows Update", "Last Update", $"Could not query update history: {ex.Message}"));
        }

        results.Add(CheckPendingReboot());

        return Task.FromResult<IReadOnlyList<DiagnosticResult>>(results);
    }

    private static DiagnosticResult CheckPendingReboot()
    {
        try
        {
            var pendingFileRename = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Session Manager")?.GetValue("PendingFileRenameOperations") is not null;

            var cbsRebootPending = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending") is not null;

            var wuRebootRequired = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired") is not null;

            if (pendingFileRename || cbsRebootPending || wuRebootRequired)
            {
                return DiagnosticResult.Warning("Windows Update", "Pending Reboot",
                    "A system reboot is pending to finish applying updates.",
                    "Restart the PC to complete pending update installation.");
            }

            return DiagnosticResult.Ok("Windows Update", "Pending Reboot", "No reboot pending.");
        }
        catch (Exception ex)
        {
            return DiagnosticResult.Info("Windows Update", "Pending Reboot", $"Could not check pending reboot state: {ex.Message}");
        }
    }
}
