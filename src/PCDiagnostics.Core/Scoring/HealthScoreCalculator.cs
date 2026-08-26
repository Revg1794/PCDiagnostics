using PCDiagnostics.Core.Models;

namespace PCDiagnostics.Core.Scoring;

public static class HealthScoreCalculator
{
    private const int CriticalPenalty = 15;
    private const int WarningPenalty = 5;

    public static int Calculate(IReadOnlyList<DiagnosticResult> results)
    {
        var criticals = results.Count(r => r.Severity == Severity.Critical);
        var warnings = results.Count(r => r.Severity == Severity.Warning);

        var score = 100 - (criticals * CriticalPenalty) - (warnings * WarningPenalty);
        return Math.Clamp(score, 0, 100);
    }
}
