#if WINDOWS
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PCDiagnostics.Server;

/// <summary>Registers/starts/stops/removes hbbs (rendezvous) and hbbr (relay) as real Windows
/// Services, via NSSM — unlike the Fleet Server's own service (see ServiceRegistration.cs), hbbs/hbbr
/// don't implement the Service Control Manager protocol themselves (confirmed: they're plain console
/// binaries, the same shape the Fleet Server itself was before UseWindowsService() was added, and
/// registering them via raw sc.exe create fails the same way). NSSM is the community-established fix,
/// bundled unmodified alongside hbbs/hbbr in the same RustDesk\ output folder (see
/// scripts/download-rustdesk.ps1).
///
/// Three NSSM settings are required, not optional — all confirmed necessary by testing/community
/// reports, not assumptions:
///  - AppDirectory: hbbs resolves its key file (id_ed25519/id_ed25519.pub) and database relative to
///    its working directory, and a bare `sc.exe`/NSSM-launched service defaults to C:\Windows\
///    System32 — the exact same class of bug already found and fixed once this session for the Fleet
///    Server's own SQLite path. Confirmed directly: hbbs's own --config flag does NOT influence this,
///    only AppDirectory does.
///  - AppNoConsole 1: without this, NSSM silently fails to start the service on Windows 10/11 (a
///    documented NSSM behavior on modern Windows).
///  - DependOnService NlaSvc: without this, the service can start before the network adapter is
///    ready and fail to bind its ports.</summary>
public static class RustDeskServiceRegistration
{
    private const string HbbsServiceName = "FullstackRustDeskHbbs";
    private const string HbbsDisplayName = "Fullstack IT Solutions RustDesk Rendezvous";
    private const string HbbrServiceName = "FullstackRustDeskHbbr";
    private const string HbbrDisplayName = "Fullstack IT Solutions RustDesk Relay";

    // All bundled/derived paths — hbbs.exe/hbbr.exe/nssm.exe are bundled files at a known location
    // relative to this exe (unlike the Fleet Server's own service, which uses Environment.ProcessPath
    // since it *is* the running process), and the data dirs follow the same %ProgramData% convention
    // agent-config.json/server-config.json already use.
    private static string RustDeskBinDir => Path.Combine(AppContext.BaseDirectory, "RustDesk");
    private static string NssmPath => Path.Combine(RustDeskBinDir, "nssm.exe");
    private static string HbbsExePath => Path.Combine(RustDeskBinDir, "hbbs.exe");
    private static string HbbrExePath => Path.Combine(RustDeskBinDir, "hbbr.exe");

    /// <summary>hbbs/hbbr working data — their generated keypair and peer database. Public so the
    /// uninstall path can remove it when the operator asks for data to be deleted; keeping it
    /// otherwise is deliberate, since preserving hbbs's keypair means a reinstall keeps the same
    /// relay key and already-enrolled agents reconnect without being reconfigured.</summary>
    public static string RustDeskDataRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "FullstackITSolutions", "PCDiagnostics", "RustDesk");
    private static string HbbsDataDir => Path.Combine(RustDeskDataRoot, "hbbs");
    private static string HbbrDataDir => Path.Combine(RustDeskDataRoot, "hbbr");

    /// <summary>Installs and starts both services, waits for hbbs to generate its key on first
    /// start, and returns the public key.</summary>
    public static async Task<string> RegisterAndStartAsync()
    {
        Directory.CreateDirectory(HbbsDataDir);
        Directory.CreateDirectory(HbbrDataDir);

        await InstallServiceAsync(HbbsServiceName, HbbsDisplayName, HbbsExePath, HbbsDataDir);
        await InstallServiceAsync(HbbrServiceName, HbbrDisplayName, HbbrExePath, HbbrDataDir);

        var keyFile = Path.Combine(HbbsDataDir, "id_ed25519.pub");
        for (var i = 0; i < 20 && !File.Exists(keyFile); i++)
            await Task.Delay(500);

        if (!File.Exists(keyFile))
            throw new InvalidOperationException("hbbs did not generate a key file (id_ed25519.pub) within 10 seconds of starting — check that the service actually started (Services.msc / sc.exe query FullstackRustDeskHbbs).");

        return (await File.ReadAllTextAsync(keyFile)).Trim();
    }

    public static async Task UninstallAsync()
    {
        await StopIfRunningAsync(HbbsServiceName);
        await StopIfRunningAsync(HbbrServiceName);
        await RunNssmTolerantAsync($"remove {HbbsServiceName} confirm", "does not exist", "can't open service");
        await RunNssmTolerantAsync($"remove {HbbrServiceName} confirm", "does not exist", "can't open service");
    }

    private static async Task InstallServiceAsync(string serviceName, string displayName, string exePath, string dataDir)
    {
        await StopIfRunningAsync(serviceName);
        // NSSM's own wording for "service doesn't exist" is "Can't open service!" — distinct from
        // sc.exe's "does not exist" used elsewhere in this file. Confirmed directly: a fresh install
        // (no prior service to remove) threw here with exit code 3 before this substring was added.
        await RunNssmTolerantAsync($"remove {serviceName} confirm", "does not exist", "can't open service");

        await RunNssmAsync($"install {serviceName} \"{exePath}\"");
        await RunNssmAsync($"set {serviceName} DisplayName \"{displayName}\"");
        await RunNssmAsync($"set {serviceName} AppDirectory \"{dataDir}\"");
        await RunNssmAsync($"set {serviceName} AppNoConsole 1");
        await RunNssmAsync($"set {serviceName} DependOnService NlaSvc");
        await RunNssmAsync($"set {serviceName} Start SERVICE_AUTO_START");

        await RunNssmTolerantAsync($"start {serviceName}", "already running", "already been started");
    }

    private static async Task StopIfRunningAsync(string serviceName)
    {
        var (exitCode, _) = await RunRawAsync(NssmPath, $"stop {serviceName}", NssmOutputEncoding);
        if (exitCode != 0) return; // wasn't registered / wasn't running — nothing to wait for

        for (var i = 0; i < 20; i++)
        {
            // sc.exe, unlike nssm.exe below, writes plain ANSI text — leave its encoding at the
            // system default rather than passing NssmOutputEncoding here.
            var (_, output) = await RunRawAsync("sc.exe", $"query {serviceName}");
            if (output.Contains("STOPPED", StringComparison.OrdinalIgnoreCase) || output.Contains("does not exist", StringComparison.OrdinalIgnoreCase))
                return;
            await Task.Delay(500);
        }
    }

    private static async Task RunNssmAsync(string arguments)
    {
        var (exitCode, output) = await RunRawAsync(NssmPath, arguments, NssmOutputEncoding);
        if (exitCode != 0)
            throw new InvalidOperationException($"nssm.exe {arguments} failed ({exitCode}): {output}");
    }

    private static async Task<(bool Success, string Output)> RunNssmTolerantAsync(string arguments, params string[] toleratedSubstrings)
    {
        var (exitCode, output) = await RunRawAsync(NssmPath, arguments, NssmOutputEncoding);
        if (exitCode == 0) return (true, output);
        if (toleratedSubstrings.Any(s => output.Contains(s, StringComparison.OrdinalIgnoreCase)))
            return (false, output);

        throw new InvalidOperationException($"nssm.exe {arguments} failed ({exitCode}): {output}");
    }

    // Confirmed by direct testing: nssm.exe writes its console output as UTF-16 when its stdout/
    // stderr are redirected (not attached to a real console), but Process's redirected streams
    // default to the OS's single-byte console encoding unless told otherwise — silently corrupting
    // every other character into a null byte. That doesn't show up when the raw text is later
    // embedded in a UI string (WPF just skips the nulls when rendering), which is why this passed
    // visual inspection but broke every Contains(...) tolerance check against nssm's own output.
    // sc.exe, used elsewhere in this file, is unaffected — it writes plain ANSI and must NOT get
    // this encoding forced on it too.
    private static readonly Encoding NssmOutputEncoding = Encoding.Unicode;

    private static Task<(int ExitCode, string Output)> RunRawAsync(string exe, string arguments, Encoding? outputEncoding = null)
    {
        return Task.Run(() =>
        {
            var psi = new ProcessStartInfo(exe, arguments)
            {
                UseShellExecute = false,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };

            if (outputEncoding is not null)
            {
                psi.StandardOutputEncoding = outputEncoding;
                psi.StandardErrorEncoding = outputEncoding;
            }

            using var process = Process.Start(psi)!;
            var stderrTask = process.StandardError.ReadToEndAsync();
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            process.WaitForExit();

            return (process.ExitCode, stdoutTask.GetAwaiter().GetResult() + stderrTask.GetAwaiter().GetResult());
        });
    }
}
#endif
