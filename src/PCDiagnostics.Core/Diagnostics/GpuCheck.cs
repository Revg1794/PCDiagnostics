using System.Management;
using PCDiagnostics.Core.Models;

namespace PCDiagnostics.Core.Diagnostics;

public sealed class GpuCheck : IDiagnosticCheck
{
    public string CategoryName => "Graphics";

    public Task<IReadOnlyList<DiagnosticResult>> RunAsync(CancellationToken cancellationToken)
    {
        var results = new List<DiagnosticResult>();

        using var searcher = new ManagementObjectSearcher(
            "SELECT Name, Status, DriverDate, AdapterRAM FROM Win32_VideoController");

        var found = false;
        var staleCutoff = DateTime.Now.AddYears(-5);

        foreach (ManagementObject gpu in searcher.Get())
        {
            found = true;
            var name = gpu["Name"]?.ToString()?.Trim() ?? "Unknown GPU";
            var status = gpu["Status"]?.ToString() ?? "Unknown";

            string? vramNote = null;
            // AdapterRAM is a 32-bit field and overflows (reports garbage) for cards with >4GB VRAM
            // on many driver/OS combinations — only trust plausible positive values.
            if (gpu["AdapterRAM"] is not null)
            {
                var vramBytes = Convert.ToInt64(Convert.ToUInt32(gpu["AdapterRAM"]));
                if (vramBytes > 0 && vramBytes < 4L * 1024 * 1024 * 1024)
                {
                    vramNote = $", {vramBytes / (1024.0 * 1024 * 1024):F1} GB VRAM";
                }
            }

            if (!string.Equals(status, "OK", StringComparison.OrdinalIgnoreCase))
            {
                results.Add(DiagnosticResult.Warning("Graphics", name,
                    $"Adapter reports status '{status}'{vramNote}.",
                    "Update or reinstall the graphics driver."));
            }
            else
            {
                results.Add(DiagnosticResult.Ok("Graphics", name, $"Status OK{vramNote}."));
            }

            var dateRaw = gpu["DriverDate"]?.ToString();
            if (!string.IsNullOrEmpty(dateRaw))
            {
                try
                {
                    var date = ManagementDateTimeConverter.ToDateTime(dateRaw);
                    if (date < staleCutoff)
                    {
                        results.Add(DiagnosticResult.Info("Graphics", $"{name} — Driver Age",
                            $"Graphics driver dated {date:yyyy-MM-dd} (over 5 years old).",
                            "An updated GPU driver can improve stability and performance — worth checking the manufacturer's site."));
                    }
                }
                catch
                {
                    // Malformed date on some driver entries — not worth failing the check over.
                }
            }
        }

        if (!found)
        {
            results.Add(DiagnosticResult.Info("Graphics", "Video Adapter", "No video controller reported by WMI."));
        }

        return Task.FromResult<IReadOnlyList<DiagnosticResult>>(results);
    }
}
