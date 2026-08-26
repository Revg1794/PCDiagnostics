using PCDiagnostics.Core.Models;

namespace PCDiagnostics.App;

public sealed class CategoryGroupViewModel
{
    public required string Category { get; init; }
    public required List<ResultItemViewModel> Items { get; init; }
}

public sealed class ResultItemViewModel
{
    public required string Name { get; init; }
    public required string Message { get; init; }
    public string? Recommendation { get; init; }
    public required Severity Severity { get; init; }
    public bool HasRecommendation => !string.IsNullOrWhiteSpace(Recommendation);

    public static ResultItemViewModel From(DiagnosticResult r) => new()
    {
        Name = r.Name,
        Message = r.Message,
        Recommendation = r.Recommendation,
        Severity = r.Severity
    };
}
