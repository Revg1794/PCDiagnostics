#if WINDOWS
using System.Diagnostics;
using System.Threading.Tasks;

namespace PCDiagnostics.Server;

/// <summary>Opens ports through Windows Firewall. Necessary because everything here runs as a
/// background Windows Service — the usual "Windows Defender Firewall has blocked some features of
/// this app" prompt only appears for an interactive session, so a service listening on a new port
/// gets silently dropped by the default inbound rules with no chance for anyone to click Allow.</summary>
public static class FirewallRule
{
    private const string ServerRuleName = "Fullstack IT Solutions Fleet Server";
    private const string RustDeskTcpRuleName = "Fullstack IT Solutions RustDesk TCP";
    private const string RustDeskUdpRuleName = "Fullstack IT Solutions RustDesk UDP";

    public static async Task EnsureOpenAsync(int port)
    {
        // Delete-then-add rather than just add: add is not idempotent about updating an existing
        // rule's port, only about not erroring when the name's already in use — so a Reconfigure
        // with a different port would otherwise leave the old port also open.
        await RemoveAsync(ServerRuleName);
        await RunNetshAsync($"advfirewall firewall add rule name=\"{ServerRuleName}\" dir=in action=allow protocol=TCP localport={port}");
    }

    public static Task RemoveAsync() => RemoveAsync(ServerRuleName);

    // Ports confirmed by directly connecting to each one during the Phase C spike, not taken from
    // documentation alone: hbbs listens TCP+UDP 21116, TCP 21115 (NAT test), TCP 21118 (websocket);
    // hbbr listens TCP 21117, TCP 21119 (websocket).
    public static async Task EnsureRustDeskOpenAsync()
    {
        await RemoveAsync(RustDeskTcpRuleName);
        await RemoveAsync(RustDeskUdpRuleName);
        await RunNetshAsync($"advfirewall firewall add rule name=\"{RustDeskTcpRuleName}\" dir=in action=allow protocol=TCP localport=21115-21119");
        await RunNetshAsync($"advfirewall firewall add rule name=\"{RustDeskUdpRuleName}\" dir=in action=allow protocol=UDP localport=21116");
    }

    public static async Task RemoveRustDeskAsync()
    {
        await RemoveAsync(RustDeskTcpRuleName);
        await RemoveAsync(RustDeskUdpRuleName);
    }

    private static Task RemoveAsync(string ruleName) =>
        RunNetshAsync($"advfirewall firewall delete rule name=\"{ruleName}\"");

    private static async Task RunNetshAsync(string arguments)
    {
        var psi = new ProcessStartInfo("netsh.exe", arguments)
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true
        };

        await Task.Run(() =>
        {
            using var process = Process.Start(psi)!;
            var stderrTask = process.StandardError.ReadToEndAsync();
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            process.WaitForExit();
            var output = stdoutTask.GetAwaiter().GetResult() + stderrTask.GetAwaiter().GetResult();

            // Deleting a rule that doesn't exist yet (first-ever install) is expected, not an error.
            if (process.ExitCode != 0 && !output.Contains("No rules match", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"netsh.exe {arguments} failed ({process.ExitCode}): {output}");
        });
    }
}
#endif
