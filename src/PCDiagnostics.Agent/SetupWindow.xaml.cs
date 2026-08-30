using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using PCDiagnostics.Contracts;

namespace PCDiagnostics.Agent;

public partial class SetupWindow : Window
{
    private const string TaskName = "FullstackITSolutions PCDiagnostics Agent";
    private const string ProbeTaskName = "FullstackITSolutions PCDiagnostics Probe";
    private const string DiscoveryTaskName = "FullstackITSolutions PCDiagnostics Discovery";

    public SetupWindow()
    {
        InitializeComponent();

        var existing = AgentConfigStore.Load();
        MachineLabelBox.Text = existing?.MachineLabel is { Length: > 0 } label ? label : Environment.MachineName;
        ApiKeyBox.Text = existing?.ApiKey ?? "";
        // Deliberately blank rather than a real address: a prefilled default belonging to whoever
        // built the installer would quietly point a stranger's agent at someone else's server.
        CollectorUrlBox.Text = existing?.CollectorUrl ?? "";

        RemoteControlCheckBox.IsChecked = existing?.RemoteControlEnabled == true;
        RelayHostBox.Text = existing?.RemoteControlRelayHost ?? "";
        RelayKeyBox.Text = existing?.RemoteControlRelayKey ?? "";
        // Same radio group, so checking one unchecks the other; XAML default is Unattended.
        if (existing?.RemoteControlRequireApproval == true)
            AskFirstRadio.IsChecked = true;

        ProbeCheckBox.IsChecked = existing?.NetworkProbeEnabled == true;

        TestNowButton.IsEnabled = existing is not null;
        UninstallButton.IsEnabled = existing is not null;
        VersionText.Text = AppVersion.Display;
    }

    private void RemoteControlCheckBox_Toggled(object sender, RoutedEventArgs e)
    {
        RemoteControlPanel.Visibility = RemoteControlCheckBox.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void InstallButton_Click(object sender, RoutedEventArgs e)
    {
        var machineLabel = MachineLabelBox.Text.Trim();
        var apiKey = ApiKeyBox.Text.Trim();
        var collectorUrl = CollectorUrlBox.Text.Trim();
        var remoteControlEnabled = RemoteControlCheckBox.IsChecked == true;
        var relayHost = RelayHostBox.Text.Trim();
        var relayKey = RelayKeyBox.Text.Trim();
        var requireApproval = AskFirstRadio.IsChecked == true;
        var probeEnabled = ProbeCheckBox.IsChecked == true;

        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(collectorUrl))
        {
            ShowStatus("Please fill in the API key and Collector URL.", isError: true);
            return;
        }

        if (!Uri.TryCreate(collectorUrl, UriKind.Absolute, out _))
        {
            ShowStatus("Collector URL isn't valid. It needs to start with http:// or https:// and include the port, e.g. http://192.168.1.10:5000.", isError: true);
            return;
        }

        if (remoteControlEnabled && (string.IsNullOrWhiteSpace(relayHost) || string.IsNullOrWhiteSpace(relayKey)))
        {
            ShowStatus("Please fill in the relay server and relay key (from this machine's Add Machine page on the dashboard), or uncheck \"Enable remote control\".", isError: true);
            return;
        }

        InstallButton.IsEnabled = false;
        var lastStep = "";

        try
        {
            AgentConfigStore.Save(new AgentConfig
            {
                MachineLabel = machineLabel,
                ApiKey = apiKey,
                CollectorUrl = collectorUrl,
                RemoteControlEnabled = remoteControlEnabled,
                RemoteControlRelayHost = remoteControlEnabled ? relayHost : null,
                RemoteControlRelayKey = remoteControlEnabled ? relayKey : null,
                RemoteControlRequireApproval = remoteControlEnabled && requireApproval,
                NetworkProbeEnabled = probeEnabled
            });

            var exePath = Environment.ProcessPath
                ?? throw new InvalidOperationException("Could not determine this program's own exe path.");

            RegisterScheduledTask(exePath);

            if (probeEnabled)
            {
                RegisterProbeTask(exePath);
                RegisterDiscoveryTask(exePath);
            }
            else
            {
                // unchecking + reinstalling actually turns them off
                UnregisterProbeTask();
                UnregisterDiscoveryTask();
            }

            var remoteControlNote = "";
            if (remoteControlEnabled)
            {
                ShowStatus("Setting up remote control (this can take a minute)...", isError: false);
                var (password, _) = await RustDeskInstaller.InstallAsync(relayHost, relayKey, requireApproval,
                    onProgress: step =>
                    {
                        lastStep = step;
                        ShowStatus($"Setting up remote control: {step}", isError: false);
                    });
                remoteControlNote = password is null
                    ? " Remote control is set up in ask-first mode: each incoming connection shows an Accept prompt on this machine, and there is no saved password."
                    : $" Remote control is set up. Its password is: {password}\n\nCopy this now — it will not be shown again. " +
                      "If it's lost, uninstall and reinstall remote control to generate a new one.";
            }

            TestNowButton.IsEnabled = true;
            var probeNote = probeEnabled
                ? " Network probe runs every 5 minutes, and sweeps this network for new devices every 6 hours when discovery is enabled for the client on the dashboard."
                : "";
            ShowStatus(
                $"Installed. Runs daily at 9:00 AM as SYSTEM.{probeNote} Click \"Test Now\" to verify it reaches the dashboard.{remoteControlNote}",
                isError: false);
        }
        catch (Exception ex)
        {
            // Name the step that was in flight — errors surfaced without it (e.g. a bare "Expected
            // file was never created: ...") left no way to tell where in the sequence things died,
            // since the progress text is overwritten by the error itself.
            var during = lastStep.Length > 0 ? $" (during: {lastStep.TrimEnd('.')})" : "";
            ShowStatus($"Install failed{during}: {ex.Message}", isError: true);
        }
        finally
        {
            InstallButton.IsEnabled = true;
        }
    }

    private static void RegisterScheduledTask(string exePath)
    {
        // /F overwrites any existing registration, matching install-agent.ps1's
        // Unregister-then-Register pattern. exePath is always absolute (Environment.ProcessPath),
        // which is what fixed the relative-path bug the PowerShell installer had.
        RunSchtasks(
            $"/Create /TN \"{TaskName}\" /TR \"\\\"{exePath}\\\" --scan\" " +
            "/SC DAILY /ST 09:00 /RU SYSTEM /RL HIGHEST /F",
            tolerateMissing: false);
    }

    private static void RegisterProbeTask(string exePath)
    {
        RunSchtasks(
            $"/Create /TN \"{ProbeTaskName}\" /TR \"\\\"{exePath}\\\" --probe\" " +
            "/SC MINUTE /MO 5 /RU SYSTEM /RL HIGHEST /F",
            tolerateMissing: false);
    }

    private static void UnregisterProbeTask() =>
        RunSchtasks($"/Delete /TN \"{ProbeTaskName}\" /F", tolerateMissing: true);

    // Rides the same probe opt-in rather than adding a second checkbox: whether a sweep actually
    // happens is a per-client decision made on the dashboard, so a machine-local toggle would imply
    // a choice this design doesn't have. No /ST, so agents across sites land on different minutes
    // instead of all sweeping at once.
    private static void RegisterDiscoveryTask(string exePath) =>
        RunSchtasks(
            $"/Create /TN \"{DiscoveryTaskName}\" /TR \"\\\"{exePath}\\\" --discover\" " +
            "/SC HOURLY /MO 6 /RU SYSTEM /RL HIGHEST /F",
            tolerateMissing: false);

    private static void UnregisterDiscoveryTask() =>
        RunSchtasks($"/Delete /TN \"{DiscoveryTaskName}\" /F", tolerateMissing: true);

    /// <summary>Shared schtasks plumbing. tolerateMissing swallows "cannot find" on delete — an
    /// already-absent task is the desired end state, matching uninstall-agent.ps1's
    /// -ErrorAction SilentlyContinue.</summary>
    private static void RunSchtasks(string arguments, bool tolerateMissing)
    {
        var psi = new ProcessStartInfo("schtasks.exe", arguments)
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using var process = Process.Start(psi)!;
        // Read stderr while the process is still running (not after WaitForExit) to avoid a
        // classic deadlock if it writes enough output to fill the pipe buffer.
        var stderrTask = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        var error = stderrTask.GetAwaiter().GetResult();

        if (process.ExitCode != 0 && !(tolerateMissing && error.Contains("cannot find", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"schtasks.exe {arguments.Split(' ')[0]} failed ({process.ExitCode}): {error}");
    }

    private async void UninstallButton_Click(object sender, RoutedEventArgs e)
    {
        var result = MessageBox.Show(
            "This removes the daily scheduled scan, the network probe and discovery sweep if enabled, and this " +
            "machine's local configuration. The machine will stop reporting to the dashboard.\n\nContinue?",
            "Uninstall", MessageBoxButton.YesNo, MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes) return;

        UninstallButton.IsEnabled = false;
        TestNowButton.IsEnabled = false;

        try
        {
            var existing = AgentConfigStore.Load();

            UnregisterScheduledTask();
            // Unconditional, not gated on the config's NetworkProbeEnabled — if the config was
            // ever lost or hand-edited, a leftover probe task would keep running every 5 minutes
            // against a machine that's no longer enrolled. Tolerates "cannot find".
            UnregisterProbeTask();
            UnregisterDiscoveryTask();

            if (existing?.RemoteControlEnabled == true)
            {
                ShowStatus("Removing remote control...", isError: false);
                await RustDeskInstaller.UninstallAsync();
            }

            AgentConfigStore.DeleteAll();

            ShowStatus(
                "Uninstalled. The scheduled scan has been removed. You can now delete this program's folder if you like.",
                isError: false);
        }
        catch (Exception ex)
        {
            ShowStatus($"Uninstall failed: {ex.Message}", isError: true);
            UninstallButton.IsEnabled = true;
            TestNowButton.IsEnabled = true;
        }
    }

    private static void UnregisterScheduledTask() =>
        RunSchtasks($"/Delete /TN \"{TaskName}\" /F", tolerateMissing: true);

    private async void TestNowButton_Click(object sender, RoutedEventArgs e)
    {
        TestNowButton.IsEnabled = false;
        InstallButton.IsEnabled = false;
        ShowStatus("Running scan... this can take a minute.", isError: false);

        var result = await Program.RunScanAsync();

        ShowStatus(
            result.Success
                ? $"Success — health score {result.HealthScore} ({result.CriticalCount} critical, "
                  + $"{result.WarningCount} warning). Check the dashboard to confirm this machine now shows as checked in."
                : $"Failed: {result.Message}",
            isError: !result.Success);

        TestNowButton.IsEnabled = true;
        InstallButton.IsEnabled = true;
    }

    private void ShowStatus(string message, bool isError)
    {
        StatusPanel.Visibility = Visibility.Visible;
        StatusText.Text = message;
        StatusText.Foreground = isError ? Brushes.Firebrick : Brushes.Black;
    }
}
