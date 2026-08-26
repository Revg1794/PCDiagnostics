using System.Management;
using PCDiagnostics.Core.Models;

namespace PCDiagnostics.Core.Diagnostics;

/// <summary>
/// Best-effort thermal check. Most consumer motherboards do not expose CPU/GPU temperature
/// or throttle-reason data via standard WMI (that requires vendor tools like HWiNFO or
/// manufacturer utilities that talk directly to embedded controllers). This check reports
/// what the ACPI thermal zone exposes, and says so plainly when nothing is available rather
/// than fabricating a status.
/// </summary>
public sealed class ThermalCheck : IDiagnosticCheck
{
    public string CategoryName => "Thermal";

    public Task<IReadOnlyList<DiagnosticResult>> RunAsync(CancellationToken cancellationToken)
    {
        var results = new List<DiagnosticResult>();

        try
        {
            var scope = new ManagementScope(@"\\.\root\wmi");
            scope.Connect();
            using var searcher = new ManagementObjectSearcher(scope,
                new ObjectQuery("SELECT InstanceName, CurrentTemperature FROM MSAcpi_ThermalZoneTemperature"));

            var any = false;
            foreach (ManagementObject zone in searcher.Get())
            {
                any = true;
                var raw = Convert.ToDouble(zone["CurrentTemperature"] ?? 0);
                var celsius = (raw / 10.0) - 273.15;
                var name = zone["InstanceName"]?.ToString() ?? "Thermal zone";

                if (celsius >= 90)
                {
                    results.Add(DiagnosticResult.Critical("Thermal", name,
                        $"Temperature reading {celsius:F0}°C.",
                        "Check for dust buildup, failed fans, or dried thermal paste — this is high enough to trigger throttling or shutdown."));
                }
                else if (celsius >= 75)
                {
                    results.Add(DiagnosticResult.Warning("Thermal", name, $"Temperature reading {celsius:F0}°C.",
                        "Worth monitoring under load; check case airflow and fan operation."));
                }
                else
                {
                    results.Add(DiagnosticResult.Ok("Thermal", name, $"Temperature reading {celsius:F0}°C."));
                }
            }

            if (!any)
            {
                results.Add(DiagnosticResult.Info("Thermal", "Thermal Sensors",
                    "No ACPI thermal zone data exposed by this system's firmware. " +
                    "Most consumer boards don't expose CPU/GPU temperature this way — use a vendor tool (e.g. HWiNFO) for real-time temps if thermal issues are suspected."));
            }
        }
        catch (Exception ex)
        {
            results.Add(DiagnosticResult.Info("Thermal", "Thermal Sensors",
                $"Thermal sensor data unavailable on this system: {ex.Message}"));
        }

        return Task.FromResult<IReadOnlyList<DiagnosticResult>>(results);
    }
}
