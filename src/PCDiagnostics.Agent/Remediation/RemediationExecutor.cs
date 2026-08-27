using System.Diagnostics;
using PCDiagnostics.Contracts.Models;

namespace PCDiagnostics.Agent.Remediation;

/// <summary>Executes pre-approved remediation actions locally, via the same sc.exe-orchestration
/// pattern already used throughout this codebase (the Server's ServiceRegistration/FirewallRule)
/// rather than adding a .NET service-management package dependency. Deliberately a small, fixed set
/// of handlers matching RemediationActionType — not arbitrary command execution; adding a new fix
/// means adding a case here plus a matching enum value in Contracts, not opening up free-form
/// execution.</summary>
public static class RemediationExecutor
{
    public static RemediationResultDto Execute(RemediationActionType actionType) => actionType switch
    {
        RemediationActionType.RestartPrintSpooler => RestartService("Spooler", "Print Spooler"),
        _ => new RemediationResultDto { Success = false, Message = $"Unknown action type: {actionType}" }
    };

    private static RemediationResultDto RestartService(string serviceName, string displayName)
    {
        try
        {
            // Tolerant of "wasn't running" — we're about to start it anyway, so that's not a real
            // failure, just the expected shape when the service was already down (which is usually
            // exactly why this fix was requested).
            RunScExe($"stop {serviceName}", "has not been started");
            RunScExe($"start {serviceName}");
            return new RemediationResultDto { Success = true, Message = $"{displayName} restarted successfully." };
        }
        catch (Exception ex)
        {
            return new RemediationResultDto { Success = false, Message = ex.Message };
        }
    }

    private static void RunScExe(string arguments, params string[] toleratedSubstrings)
    {
        var psi = new ProcessStartInfo("sc.exe", arguments)
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true
        };

        using var process = Process.Start(psi)!;
        var stderrTask = process.StandardError.ReadToEndAsync();
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        process.WaitForExit();
        var output = stdoutTask.GetAwaiter().GetResult() + stderrTask.GetAwaiter().GetResult();

        if (process.ExitCode != 0 && !toleratedSubstrings.Any(s => output.Contains(s, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"sc.exe {arguments} failed ({process.ExitCode}): {output}");
    }
}
