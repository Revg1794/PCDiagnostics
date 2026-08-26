using System.Management;
using PCDiagnostics.Core.Models;

namespace PCDiagnostics.Core.Diagnostics;

public sealed class BatteryCheck : IDiagnosticCheck
{
    public string CategoryName => "Battery";

    public Task<IReadOnlyList<DiagnosticResult>> RunAsync(CancellationToken cancellationToken)
    {
        var results = new List<DiagnosticResult>();

        using var searcher = new ManagementObjectSearcher(
            "SELECT EstimatedChargeRemaining, BatteryStatus, EstimatedRunTime FROM Win32_Battery");

        var found = false;
        foreach (ManagementObject battery in searcher.Get())
        {
            found = true;
            var charge = battery["EstimatedChargeRemaining"]?.ToString() ?? "?";
            var statusCode = battery["BatteryStatus"]?.ToString();

            // BatteryStatus: 1=Discharging(other/unknown low), 2=AC/Charging(full), 3=Fully Charged,
            // 4=Low, 5=Critical, 6=Charging, 7=Charging High, 8=Charging Low, 9=Charging Critical.
            var isCritical = statusCode is "5" or "9";
            var isLow = statusCode is "4";

            if (isCritical)
            {
                results.Add(DiagnosticResult.Critical("Battery", "Battery Status",
                    $"Battery is critically low ({charge}%).", "Connect the charger immediately."));
            }
            else if (isLow)
            {
                results.Add(DiagnosticResult.Warning("Battery", "Battery Status", $"Battery is low ({charge}%)."));
            }
            else
            {
                results.Add(DiagnosticResult.Ok("Battery", "Battery Status", $"Battery at {charge}%."));
            }
        }

        if (!found)
        {
            results.Add(DiagnosticResult.Info("Battery", "Battery", "No battery detected (desktop system or battery not reporting)."));
        }

        return Task.FromResult<IReadOnlyList<DiagnosticResult>>(results);
    }
}
