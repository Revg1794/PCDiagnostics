using PCDiagnostics.Core.Diagnostics;
using PCDiagnostics.Core.Models;
using PCDiagnostics.Core.Scoring;

namespace PCDiagnostics.Core.Services;

public sealed record ScanProgress(string CurrentCategory, int Completed, int Total);

public sealed class ScanOrchestrator
{
    private readonly IReadOnlyList<IDiagnosticCheck> _checks;

    public ScanOrchestrator()
    {
        _checks = new List<IDiagnosticCheck>
        {
            new SystemInfoCheck(),
            new CpuCheck(),
            new MemoryCheck(),
            new DiskHealthCheck(),
            new DriverCheck(),
            new RegistryCheck(),
            new EventLogCheck(),
            new NetworkCheck(),
            new ServiceCheck(),
            new WindowsUpdateCheck(),
            new BatteryCheck(),
            new ThermalCheck(),
            new TempFilesCheck(),
            new RamUpgradeCheck(),
            new GpuCheck(),
            new SecurityStatusCheck(),
            new PrintSpoolerCheck(),
        };
    }

    public async Task<ScanReport> RunFullScanAsync(
        string clientName,
        string technicianName,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        var startedAt = DateTimeOffset.Now;
        var allResults = new List<DiagnosticResult>();
        var completed = 0;

        foreach (var check in _checks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new ScanProgress(check.CategoryName, completed, _checks.Count));

            try
            {
                var results = await check.RunAsync(cancellationToken);
                allResults.AddRange(results);
            }
            catch (Exception ex)
            {
                allResults.Add(DiagnosticResult.Info(check.CategoryName, check.CategoryName,
                    $"This check could not complete: {ex.Message}"));
            }

            completed++;
            progress?.Report(new ScanProgress(check.CategoryName, completed, _checks.Count));
        }

        var completedAt = DateTimeOffset.Now;

        return new ScanReport
        {
            MachineName = Environment.MachineName,
            ClientName = clientName,
            TechnicianName = technicianName,
            StartedAt = startedAt,
            CompletedAt = completedAt,
            Results = allResults,
            HealthScore = HealthScoreCalculator.Calculate(allResults)
        };
    }
}
