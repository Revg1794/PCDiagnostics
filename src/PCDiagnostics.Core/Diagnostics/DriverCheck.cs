using System.Management;
using PCDiagnostics.Core.Models;

namespace PCDiagnostics.Core.Diagnostics;

public sealed class DriverCheck : IDiagnosticCheck
{
    public string CategoryName => "Drivers";

    public Task<IReadOnlyList<DiagnosticResult>> RunAsync(CancellationToken cancellationToken)
    {
        var results = new List<DiagnosticResult>();

        // Devices with a non-zero Device Manager error code (e.g. code 28 = no driver, code 43 = device stopped).
        using var pnpSearcher = new ManagementObjectSearcher(
            "SELECT Name, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode != 0");
        var problemCount = 0;
        foreach (ManagementObject device in pnpSearcher.Get())
        {
            problemCount++;
            var name = device["Name"]?.ToString() ?? "Unknown device";
            var code = device["ConfigManagerErrorCode"]?.ToString() ?? "?";
            results.Add(DiagnosticResult.Critical("Drivers", name,
                $"Device Manager error code {code}.",
                "Update or reinstall the driver for this device. Code 28 = driver missing, code 43 = device reported a failure, code 10 = device cannot start."));
        }

        if (problemCount == 0)
        {
            results.Add(DiagnosticResult.Ok("Drivers", "Device Manager", "No devices with Device Manager error codes."));
        }

        // Unsigned drivers are a common source of stability issues.
        using var signedSearcher = new ManagementObjectSearcher(
            "SELECT DeviceName, IsSigned, DriverDate FROM Win32_PnPSignedDriver WHERE IsSigned = FALSE");
        var unsignedCount = 0;
        foreach (ManagementObject driver in signedSearcher.Get())
        {
            var name = driver["DeviceName"]?.ToString();
            if (string.IsNullOrWhiteSpace(name)) continue;
            unsignedCount++;
            results.Add(DiagnosticResult.Warning("Drivers", name,
                "Driver is unsigned.",
                "Unsigned drivers are more likely to cause crashes (BSODs) and are a common malware vector. Verify this driver is legitimate and update it if a signed version exists."));
        }

        if (unsignedCount == 0)
        {
            results.Add(DiagnosticResult.Ok("Drivers", "Driver Signing", "All installed drivers are digitally signed."));
        }

        // Flag drivers that haven't been updated in a long time as a maintenance note, not a hard failure.
        using var staleSearcher = new ManagementObjectSearcher(
            "SELECT DeviceName, DriverDate FROM Win32_PnPSignedDriver WHERE DriverDate IS NOT NULL");
        var staleCutoff = DateTime.Now.AddYears(-5);
        var staleCount = 0;
        foreach (ManagementObject driver in staleSearcher.Get())
        {
            var dateRaw = driver["DriverDate"]?.ToString();
            if (string.IsNullOrEmpty(dateRaw)) continue;
            try
            {
                var date = ManagementDateTimeConverter.ToDateTime(dateRaw);
                if (date < staleCutoff)
                {
                    staleCount++;
                }
            }
            catch
            {
                // Some entries have malformed dates — skip rather than fail the whole check.
            }
        }

        if (staleCount > 0)
        {
            results.Add(DiagnosticResult.Info("Drivers", "Driver Age",
                $"{staleCount} driver(s) have not been updated in over 5 years.",
                "Not necessarily a problem, but worth reviewing chipset/GPU/network drivers for updates if the machine has issues."));
        }

        return Task.FromResult<IReadOnlyList<DiagnosticResult>>(results);
    }
}
