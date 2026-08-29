using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace PCDiagnostics.Agent;

/// <summary>Installs the bundled RustDesk client for remote control. Follows the corrected sequence
/// found during Phase C's spike, verified by hand — NOT the documented filename-encoding config
/// trick, which was tested directly and does not survive --silent-install. Confirmed install
/// sequence, in order: install → generate identity+password interactively (this is what --password
/// actually does — runs the app briefly to write its own config) → register as a service → stop it
/// → copy the resulting config into the service's own profile (LocalService, which has a config
/// completely separate from the interactive user's — confirmed by direct testing, not assumed) →
/// start it.</summary>
public static class RustDeskInstaller
{
    private const string ServiceName = "RustDesk";

    private static string BundledExePath => Path.Combine(AppContext.BaseDirectory, "RustDesk", "rustdesk-client.exe");
    private static string InstalledExePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "RustDesk", "rustdesk.exe");
    private static string UserConfigDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RustDesk", "config");
    private static string ServiceConfigDir => Path.Combine(
        Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows",
        "ServiceProfiles", "LocalService", "AppData", "Roaming", "RustDesk", "config");

    /// <summary>Returns the generated password (null in ask-first mode, which has no password at
    /// all), and the RustDesk ID if it could be read back (null if not — best-effort; the Agent's
    /// regular scan cycle can retry the ID read later, since reporting it to the dashboard already
    /// self-heals by design). requireApproval switches RustDesk to click approve-mode: every
    /// incoming connection shows an Accept prompt on this machine instead of accepting a saved
    /// password — no unattended access. onProgress, if given, is called with a short description
    /// before each major step — added after this install hung silently with no way to tell which
    /// step it was stuck on; every step is now both timeout-bounded (see RunCapturedAsync) and
    /// visible on screen as it happens.</summary>
    public static async Task<(string? Password, string? RustDeskId)> InstallAsync(string relayHost, string relayKey, bool requireApproval, Action<string>? onProgress = null)
    {
        if (!File.Exists(BundledExePath))
            throw new InvalidOperationException("RustDesk client isn't bundled with this build — run scripts/download-rustdesk.ps1 before publishing.");

        onProgress?.Invoke("Installing RustDesk client...");
        // Not RunAsync/WaitForExit: confirmed by direct reproduction that --silent-install, once its
        // output is redirected, launches the full GUI app as a side effect ("executing ...
        // rustdesk.exe" appears in its own captured stdout) — and because that spawned app inherits
        // the SAME redirected stdout/stderr handles, reading them to EOF never completes until that
        // window closes, which nobody is present to do. Reproduced directly: a "--silent-install"
        // call sat blocked for 7+ minutes and unblocked the instant the orphaned window was killed
        // by hand. Verify success via the installed exe's existence instead, sidestepping the
        // redirected-handle issue entirely rather than trying to out-wait it.
        StartDetached(BundledExePath, "--silent-install");
        await WaitForFileAsync(InstalledExePath, TimeSpan.FromSeconds(60));

        // Deliberately NO process kills between here and the password step. --silent-install
        // auto-starts the RustDesk service, and --password below works by talking to a RUNNING
        // instance — with nothing running it exits silently having done nothing. Confirmed on a
        // fresh VM: an earlier version of this code killed the auto-started processes right after
        // install, and RustDesk.toml then never appeared no matter how long the wait.
        //
        // The explicit app launch below is also required, not decorative: the installer's
        // auto-started processes are the service (SYSTEM context, whose config lives in its own
        // ServiceProfiles folder) — nothing it starts ever creates the interactive user's config.
        // Confirmed on a fresh VM: the user-profile RustDesk.toml never appeared until the app was
        // launched as the logged-in user (by hand, via the desktop shortcut — this line is that
        // same action, automated), after which the whole remaining sequence succeeded end to end.
        onProgress?.Invoke("Waiting for RustDesk's first run...");
        StartDetached(InstalledExePath, "");
        var identityFile = Path.Combine(UserConfigDir, "RustDesk.toml");
        await WaitForFileAsync(identityFile, TimeSpan.FromSeconds(60));

        // Ask-first mode has no password at all — click approve-mode disables password auth
        // entirely, so setting one would only mislead whoever reads it off the success screen.
        string? password = null;
        if (!requireApproval)
        {
            onProgress?.Invoke("Setting the access password...");
            password = GeneratePassword();
            StartDetached(InstalledExePath, $"--password \"{password}\"");
            // The file merely existing isn't proof the password landed (first run creates the file
            // before any password is set, possibly with an empty password = '' field) — wait for a
            // non-empty encrypted password value to show up.
            await WaitForFileContentAsync(identityFile, @"password\s*=\s*'[^']+'", TimeSpan.FromSeconds(60));
        }

        onProgress?.Invoke("Registering the RustDesk service...");
        if (!await IsServiceRegisteredAsync())
        {
            StartDetached(InstalledExePath, "--install-service");
            await WaitForServiceRegisteredAsync(TimeSpan.FromSeconds(60));
        }

        // Now — and only now — quiesce everything so the config swap below can't be overwritten by
        // a live process: the service stopped properly via sc.exe, then leftover GUI/tray killed.
        await StopServiceAsync();
        KillStrayClientWindow();

        onProgress?.Invoke("Writing network configuration...");
        Directory.CreateDirectory(ServiceConfigDir);
        WriteNetworkConfig(ServiceConfigDir, relayHost, relayKey, requireApproval);
        CopyIdentityConfig();

        // The interactive user's copy matters too, and originally didn't get written: the service
        // and the logged-in user keep entirely separate configs. With only the service configured,
        // the service reaches the relay (so the machine's ID resolves and a connection gets as far
        // as requesting a session) while the user-session app sits on RustDesk's defaults showing
        // "Not ready. Please check your connection". Invisible in unattended mode, where the
        // service does everything — but fatal in ask-first mode, because the Accept prompt is
        // drawn by the user session, so it never appears and the connecting technician waits
        // forever. Confirmed on a real agent VM.
        Directory.CreateDirectory(UserConfigDir);
        WriteNetworkConfig(UserConfigDir, relayHost, relayKey, requireApproval);

        onProgress?.Invoke("Starting the RustDesk service...");
        await StartServiceAsync();
        await Task.Delay(2000); // give the service a moment to come up before querying its id

        // Ask-first has no saved password, so the Accept prompt is the only way in — and it can
        // only be drawn from the interactive session, not by the session-0 service. Leave the app
        // running so the very first connection can be accepted without someone opening RustDesk by
        // hand first. (Unattended mode needs no UI at all, so it stays closed there.)
        if (requireApproval)
            StartDetached(InstalledExePath, "");

        onProgress?.Invoke("Reading back the RustDesk ID...");
        return (password, await TryGetCurrentIdAsync());
    }

    /// <summary>Best-effort read of the currently-configured RustDesk client's ID, or null if
    /// RustDesk isn't installed or the ID can't be read right now. Called both right after install
    /// and on every scan cycle (see Program.cs) — --get-id has documented reliability caveats on
    /// some RustDesk versions, so a failed read here isn't fatal; the next scan just tries again.</summary>
    public static async Task<string?> TryGetCurrentIdAsync()
    {
        if (!File.Exists(InstalledExePath))
            return null;

        try
        {
            // Default stream encoding, deliberately: rustdesk.exe writes plain ASCII here, unlike
            // nssm.exe (which really does write UTF-16 — see RustDeskServiceRegistration.cs).
            // Confirmed by running both ways against a live install: default yields the real
            // numeric ID ("30965336"), while forcing Encoding.Unicode pairs the ASCII bytes into
            // CJK mojibake ("〳㘹㌵㘳") — which is exactly what an earlier version of this call
            // shipped to the dashboard. Per-tool verification, not blanket assumptions.
            var (exitCode, output) = await RunCapturedAsync(InstalledExePath, "--get-id");
            return exitCode == 0 && !string.IsNullOrWhiteSpace(output) ? output.Trim() : null;
        }
        catch
        {
            return null;
        }
    }

    public static async Task UninstallAsync()
    {
        await StopServiceAsync();
        await RunCapturedAsync("sc.exe", $"delete {ServiceName}");

        if (File.Exists(InstalledExePath))
            await RunCapturedAsync(InstalledExePath, "--uninstall"); // best-effort — not fatal if this version/state doesn't support it
    }

    private static void StartDetached(string exe, string arguments)
    {
        var psi = new ProcessStartInfo(exe, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        Process.Start(psi);
    }

    private static void KillStrayClientWindow()
    {
        // Both names: the installed app runs as "rustdesk", but the bundled installer exe runs as
        // "rustdesk-client" (process name = exe name) and can itself linger as a stray window.
        foreach (var name in new[] { "rustdesk", "rustdesk-client" })
        foreach (var process in Process.GetProcessesByName(name))
        {
            try { process.Kill(); } catch { /* already gone, or not ours to kill — ignore */ }
        }
    }

    private static string GeneratePassword()
    {
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789!@#$%^&*";
        Span<char> result = stackalloc char[20];
        for (var i = 0; i < result.Length; i++)
            result[i] = chars[RandomNumberGenerator.GetInt32(chars.Length)];
        return new string(result);
    }

    // Field names/shape confirmed against a real hbbs/hbbr instance during the spike, not from
    // documentation alone. Two approval modes:
    //  - unattended: approve-mode 'password' + allow-logon-screen-password are what make it truly
    //    unattended (a permanent password alone still waits for a click, or fails at a locked
    //    screen, without them);
    //  - ask-first: approve-mode 'click' shows an Accept prompt on this machine for every incoming
    //    connection and disables password auth entirely (no logon-screen line — it's meaningless
    //    when a person must be present to click anyway).
    private static void WriteNetworkConfig(string configDir, string relayHost, string relayKey, bool requireApproval)
    {
        var approvalLines = requireApproval
            ? "approve-mode = 'click'\n"
            : "approve-mode = 'password'\n" +
              "allow-logon-screen-password = 'Y'\n";

        var content =
            $"rendezvous_server = '{relayHost}:21116'\n" +
            "nat_type = 1\n" +
            "serial = 0\n" +
            "unlock_pin = ''\n" +
            "trusted_devices = ''\n" +
            "\n" +
            "[options]\n" +
            $"custom-rendezvous-server = '{relayHost}'\n" +
            $"key = '{relayKey}'\n" +
            $"relay-server = '{relayHost}'\n" +
            approvalLines;

        File.WriteAllText(Path.Combine(configDir, "RustDesk2.toml"), content);
    }

    // The password is stored encrypted (password/salt/key_pair fields) — copied as one consistent
    // unit rather than templated, since only the interactive --password invocation above can
    // generate it correctly.
    private static void CopyIdentityConfig()
    {
        var source = Path.Combine(UserConfigDir, "RustDesk.toml");
        var dest = Path.Combine(ServiceConfigDir, "RustDesk.toml");
        File.Copy(source, dest, overwrite: true);
    }

    private static async Task StopServiceAsync()
    {
        var (exitCode, _) = await RunCapturedAsync("sc.exe", $"stop {ServiceName}");
        if (exitCode != 0) return; // wasn't registered / wasn't running yet

        for (var i = 0; i < 20; i++)
        {
            var (_, output) = await RunCapturedAsync("sc.exe", $"query {ServiceName}");
            if (output.Contains("STOPPED", StringComparison.OrdinalIgnoreCase)) return;
            await Task.Delay(500);
        }
    }

    /// <summary>Starts the service and waits for it to actually reach RUNNING. sc.exe start
    /// returns as soon as the service is START_PENDING, so firing it and moving on reports success
    /// over a service that may never come up — which is exactly what happened on a real agent VM:
    /// the service hit the SCM's 30-second start timeout, the wizard said "Installed", and the
    /// machine then had no relay registration, no local IPC for the UI ("Not ready. Please check
    /// your connection", one-time password stuck "Generating…") and no way to raise the ask-first
    /// Accept prompt. Failing loudly here is the whole point.</summary>
    private static async Task StartServiceAsync()
    {
        var (exitCode, output) = await RunCapturedAsync("sc.exe", $"start {ServiceName}");
        // 1056 = already running, which is a fine end state, not an error.
        if (exitCode != 0 && exitCode != 1056)
            throw new InvalidOperationException($"sc.exe start {ServiceName} failed ({exitCode}): {output}");

        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            var (_, query) = await RunCapturedAsync("sc.exe", $"query {ServiceName}");
            if (query.Contains("RUNNING", StringComparison.OrdinalIgnoreCase))
                return;
            await Task.Delay(1000);
        }

        throw new InvalidOperationException(
            $"The {ServiceName} service was installed but never reached RUNNING within 60 seconds. " +
            "Remote control will not work until it starts — check Services.msc and the System event log " +
            "for \"RustDesk Service\" entries.");
    }

    private static async Task WaitForServiceRegisteredAsync(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var (exitCode, _) = await RunCapturedAsync("sc.exe", $"query {ServiceName}");
            if (exitCode == 0) return; // sc.exe query exits 0 once the service exists, regardless of run state
            await Task.Delay(500);
        }

        throw new InvalidOperationException($"RustDesk did not register its \"{ServiceName}\" service within {timeout.TotalSeconds:0}s of running --install-service.");
    }

    private static async Task WaitForFileAsync(string path, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (!File.Exists(path) && DateTime.UtcNow < deadline)
            await Task.Delay(250);

        if (!File.Exists(path))
            throw new InvalidOperationException($"Expected file was never created: {path}");
    }

    private static async Task WaitForFileContentAsync(string path, string regexPattern, TimeSpan timeout)
    {
        var regex = new System.Text.RegularExpressions.Regex(regexPattern);
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                if (File.Exists(path) && regex.IsMatch(await File.ReadAllTextAsync(path)))
                    return;
            }
            catch (IOException)
            {
                // Mid-write by RustDesk — just poll again.
            }
            await Task.Delay(250);
        }

        throw new InvalidOperationException($"File never gained the expected content (pattern: {regexPattern}): {path}");
    }

    private static async Task<bool> IsServiceRegisteredAsync()
    {
        var (exitCode, _) = await RunCapturedAsync("sc.exe", $"query {ServiceName}");
        return exitCode == 0; // query exits 0 once the service exists, regardless of run state
    }

    private static async Task RunAsync(string exe, string arguments)
    {
        var (exitCode, output) = await RunCapturedAsync(exe, arguments);
        if (exitCode != 0)
            throw new InvalidOperationException($"{Path.GetFileName(exe)} {arguments} failed ({exitCode}): {output}");
    }

    // 20s default: generous for sc.exe/schtasks-class tools, but still bounded. Three RustDesk client
    // flags (--password, --install-service, and — discovered after those two — almost certainly
    // --get-id too) turned out not to exit on their own the way their names suggest, each one hanging
    // this installer indefinitely with zero on-screen indication of where. Rather than keep
    // discovering these one at a time, every process this file launches now has a hard ceiling: it
    // either finishes, or fails loudly and specifically, but it can never again hang silently forever.
    private static readonly TimeSpan DefaultProcessTimeout = TimeSpan.FromSeconds(20);

    private static async Task<(int ExitCode, string Output)> RunCapturedAsync(string exe, string arguments, System.Text.Encoding? outputEncoding = null, TimeSpan? timeout = null)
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

        // Not process.WaitForExit(timeoutMs): confirmed by direct reproduction that overload does
        // NOT reliably honor its timeout when a spawned child process keeps the redirected
        // stdout/stderr handles open (the exact --silent-install scenario above) — it was observed
        // blocking 7+ minutes despite a 30-second parameter. Racing WaitForExitAsync against an
        // independent Task.Delay is not subject to that same failure mode, since the delay task
        // owes nothing to the child process's handles.
        var exitTask = process.WaitForExitAsync();
        var timeoutMs = (int)(timeout ?? DefaultProcessTimeout).TotalMilliseconds;
        var winner = await Task.WhenAny(exitTask, Task.Delay(timeoutMs));

        if (winner != exitTask)
        {
            try { process.Kill(entireProcessTree: true); } catch { /* best-effort — it's going away either way */ }
            throw new TimeoutException($"{Path.GetFileName(exe)} {arguments} did not exit within {timeoutMs}ms — killed it.");
        }

        // Same reasoning as the exit race above applies here too: a lingering grandchild holding
        // the redirected handles open can block these reads even after the immediate process has
        // exited. A short grace period, not an unconditional await, so this can't become a second
        // hang vector in the same method — unfinished output just comes back empty.
        var readTask = Task.WhenAll(stdoutTask, stderrTask);
        var output = await Task.WhenAny(readTask, Task.Delay(2000)) == readTask
            ? stdoutTask.Result + stderrTask.Result
            : "";

        return (process.ExitCode, output);
    }
}
