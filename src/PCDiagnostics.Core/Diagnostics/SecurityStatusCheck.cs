using System.Management;
using PCDiagnostics.Core.Models;

namespace PCDiagnostics.Core.Diagnostics;

/// <summary>
/// Read-only status check via Windows Security Center (root\SecurityCenter2): is an antivirus
/// and firewall product registered and reporting itself enabled. This is a status flag only —
/// no remediation, hardening, or malware scanning. The productState bitmask isn't officially
/// documented by Microsoft; the decode below is the widely-used community reverse-engineered
/// interpretation (the same approach most third-party PC health tools use).
/// </summary>
public sealed class SecurityStatusCheck : IDiagnosticCheck
{
    public string CategoryName => "Security";

    public Task<IReadOnlyList<DiagnosticResult>> RunAsync(CancellationToken cancellationToken)
    {
        var results = new List<DiagnosticResult>();

        results.Add(CheckProduct("AntiVirusProduct", "Antivirus",
            missingMessage: "No antivirus product is registered with Windows Security Center.",
            missingRecommendation: "Enable Windows Defender or install an antivirus product — running unprotected is a real risk."));

        results.Add(CheckProduct("FirewallProduct", "Firewall",
            missingMessage: "No firewall product is registered with Windows Security Center.",
            missingRecommendation: "Enable Windows Defender Firewall or a third-party firewall."));

        return Task.FromResult<IReadOnlyList<DiagnosticResult>>(results);
    }

    private static DiagnosticResult CheckProduct(string wmiClass, string label, string missingMessage, string missingRecommendation)
    {
        try
        {
            var scope = new ManagementScope(@"\\.\root\SecurityCenter2");
            scope.Connect();
            using var searcher = new ManagementObjectSearcher(scope,
                new ObjectQuery($"SELECT displayName, productState FROM {wmiClass}"));

            var products = searcher.Get().Cast<ManagementObject>().ToList();
            if (products.Count == 0)
            {
                return DiagnosticResult.Warning("Security", label, missingMessage, missingRecommendation);
            }

            var enabledNames = new List<string>();
            var disabledNames = new List<string>();

            foreach (var product in products)
            {
                var name = product["displayName"]?.ToString() ?? "Unknown product";
                var state = Convert.ToUInt32(product["productState"] ?? 0U);
                if (IsEnabled(state))
                    enabledNames.Add(name);
                else
                    disabledNames.Add(name);
            }

            if (enabledNames.Count > 0)
            {
                return DiagnosticResult.Ok("Security", label, $"{label} active: {string.Join(", ", enabledNames)}.");
            }

            return DiagnosticResult.Critical("Security", label,
                $"{label} registered but reporting disabled: {string.Join(", ", disabledNames)}.",
                $"Re-enable {label.ToLowerInvariant()} protection.");
        }
        catch (Exception ex)
        {
            return DiagnosticResult.Info("Security", label, $"Could not read {label.ToLowerInvariant()} status: {ex.Message}");
        }
    }

    private static bool IsEnabled(uint productState)
    {
        // The middle byte of the 3-byte productState value encodes on/off/snoozed/expired.
        // 0x10 and 0x11 are the commonly observed "on" patterns.
        var middleByte = (productState >> 8) & 0xFF;
        return middleByte is 0x10 or 0x11;
    }
}
