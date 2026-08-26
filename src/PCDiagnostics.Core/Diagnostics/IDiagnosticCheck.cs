using PCDiagnostics.Core.Models;

namespace PCDiagnostics.Core.Diagnostics;

public interface IDiagnosticCheck
{
    string CategoryName { get; }

    Task<IReadOnlyList<DiagnosticResult>> RunAsync(CancellationToken cancellationToken);
}
