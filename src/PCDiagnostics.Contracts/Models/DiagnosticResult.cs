namespace PCDiagnostics.Contracts.Models;

public enum Severity
{
    Ok,
    Info,
    Warning,
    Critical
}

public sealed class DiagnosticResult
{
    public required string Category { get; init; }
    public required string Name { get; init; }
    public required Severity Severity { get; init; }
    public required string Message { get; init; }
    public string? Recommendation { get; init; }
    public string? Details { get; init; }

    public static DiagnosticResult Ok(string category, string name, string message, string? details = null) =>
        new() { Category = category, Name = name, Severity = Severity.Ok, Message = message, Details = details };

    public static DiagnosticResult Info(string category, string name, string message, string? recommendation = null, string? details = null) =>
        new() { Category = category, Name = name, Severity = Severity.Info, Message = message, Recommendation = recommendation, Details = details };

    public static DiagnosticResult Warning(string category, string name, string message, string? recommendation = null, string? details = null) =>
        new() { Category = category, Name = name, Severity = Severity.Warning, Message = message, Recommendation = recommendation, Details = details };

    public static DiagnosticResult Critical(string category, string name, string message, string? recommendation = null, string? details = null) =>
        new() { Category = category, Name = name, Severity = Severity.Critical, Message = message, Recommendation = recommendation, Details = details };
}
