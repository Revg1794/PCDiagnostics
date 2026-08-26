#if WINDOWS
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace PCDiagnostics.Server;

/// <summary>Wraps sc.exe for the Fleet Server's Windows Service. Shared by the setup wizard
/// (install/reconfigure) and the status window (uninstall) so there's exactly one place that knows
/// the service name and how to talk to sc.exe.</summary>
public static class ServiceRegistration
{
    private const string ServiceName = "FullstackFleetServer";
    private const string ServiceDisplayName = "Fullstack IT Solutions Fleet Server";

    // Stops any previous run first (so Reconfigure actually picks up new config instead of leaving
    // a stale instance running with whatever it read at its own startup), then (re)registers and
    // starts it. Tolerant of "didn't exist yet" / "wasn't running" — both are the expected shape
    // of a fresh first-time install.
    public static async Task RegisterAndStartAsync(string exePath)
    {
        await StopIfRunningAsync();

        var (created, _) = await RunScExeTolerantAsync(
            $"create {ServiceName} binPath= \"{exePath}\" start= auto DisplayName= \"{ServiceDisplayName}\"",
            "already exists");

        if (!created)
            await RunScExeTolerantAsync($"config {ServiceName} binPath= \"{exePath}\"");

        await RunScExeTolerantAsync($"start {ServiceName}", "already running", "already been started");
    }

    public static async Task UninstallAsync()
    {
        await StopIfRunningAsync();
        await RunScExeTolerantAsync($"delete {ServiceName}", "does not exist", "marked for deletion");
    }

    public static async Task StopIfRunningAsync()
    {
        var (exitCode, _) = await RunScExeRawAsync($"stop {ServiceName}");
        if (exitCode != 0) return; // wasn't registered / wasn't running yet — nothing to wait for

        for (var i = 0; i < 20; i++)
        {
            var (_, output) = await RunScExeRawAsync($"query {ServiceName}");
            if (output.Contains("STOPPED", StringComparison.OrdinalIgnoreCase)) return;
            await Task.Delay(500);
        }
    }

    private static async Task<(bool Success, string Output)> RunScExeTolerantAsync(string arguments, params string[] toleratedSubstrings)
    {
        var (exitCode, output) = await RunScExeRawAsync(arguments);
        if (exitCode == 0) return (true, output);
        if (toleratedSubstrings.Any(s => output.Contains(s, StringComparison.OrdinalIgnoreCase)))
            return (false, output);

        throw new InvalidOperationException($"sc.exe {arguments} failed ({exitCode}): {output}");
    }

    private static Task<(int ExitCode, string Output)> RunScExeRawAsync(string arguments)
    {
        return Task.Run(() =>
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

            return (process.ExitCode, stdoutTask.GetAwaiter().GetResult() + stderrTask.GetAwaiter().GetResult());
        });
    }
}
#endif
