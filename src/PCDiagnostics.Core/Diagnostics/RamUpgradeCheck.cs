using System.Management;
using PCDiagnostics.Core.Models;

namespace PCDiagnostics.Core.Diagnostics;

/// <summary>
/// Reports RAM slot usage vs. capacity — useful both as a health signal (single-channel
/// configs run slower) and as a natural upsell line item when building a quote.
/// </summary>
public sealed class RamUpgradeCheck : IDiagnosticCheck
{
    public string CategoryName => "Memory";

    public Task<IReadOnlyList<DiagnosticResult>> RunAsync(CancellationToken cancellationToken)
    {
        var results = new List<DiagnosticResult>();

        try
        {
            var totalSlots = 0;
            var maxCapacityBytes = 0UL;
            using (var arraySearcher = new ManagementObjectSearcher(
                "SELECT MemoryDevices, MaxCapacity FROM Win32_PhysicalMemoryArray"))
            {
                foreach (ManagementObject arr in arraySearcher.Get())
                {
                    totalSlots += Convert.ToInt32(arr["MemoryDevices"] ?? 0);
                    // MaxCapacity is reported in KB.
                    maxCapacityBytes += Convert.ToUInt64(arr["MaxCapacity"] ?? 0UL) * 1024;
                }
            }

            var usedSlots = 0;
            var installedBytes = 0UL;
            using (var moduleSearcher = new ManagementObjectSearcher(
                "SELECT Capacity FROM Win32_PhysicalMemory"))
            {
                foreach (ManagementObject module in moduleSearcher.Get())
                {
                    usedSlots++;
                    installedBytes += Convert.ToUInt64(module["Capacity"] ?? 0UL);
                }
            }

            if (totalSlots == 0)
            {
                results.Add(DiagnosticResult.Info("Memory", "RAM Upgrade Headroom",
                    "Could not determine physical memory slot count on this system."));
                return Task.FromResult<IReadOnlyList<DiagnosticResult>>(results);
            }

            var installedGb = installedBytes / (1024.0 * 1024 * 1024);
            var maxGb = maxCapacityBytes / (1024.0 * 1024 * 1024);
            var freeSlots = totalSlots - usedSlots;

            results.Add(DiagnosticResult.Info("Memory", "RAM Upgrade Headroom",
                $"{usedSlots} of {totalSlots} memory slots used ({installedGb:F0} GB installed, board supports up to {maxGb:F0} GB).",
                recommendation: freeSlots > 0
                    ? $"{freeSlots} free slot(s) available — a RAM upgrade is possible without removing existing sticks."
                    : null));

            if (usedSlots == 1 && totalSlots >= 2)
            {
                results.Add(DiagnosticResult.Warning("Memory", "Memory Channel Configuration",
                    "Only one memory module installed — running in single-channel mode.",
                    "Adding a second matched module enables dual-channel memory, which meaningfully improves performance (especially for integrated graphics)."));
            }
        }
        catch (Exception ex)
        {
            results.Add(DiagnosticResult.Info("Memory", "RAM Upgrade Headroom", $"Could not read memory slot data: {ex.Message}"));
        }

        return Task.FromResult<IReadOnlyList<DiagnosticResult>>(results);
    }
}
