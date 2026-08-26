using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace PCDiagnostics.Agent;

public partial class SetupWindow : Window
{
    private const string TaskName = "FullstackITSolutions PCDiagnostics Agent";

    public SetupWindow()
    {
        InitializeComponent();

        var existing = AgentConfigStore.Load();
        MachineLabelBox.Text = existing?.MachineLabel is { Length: > 0 } label ? label : Environment.MachineName;
        ApiKeyBox.Text = existing?.ApiKey ?? "";
        CollectorUrlBox.Text = existing?.CollectorUrl is { Length: > 0 } url ? url : "https://collector.example.com";

        TestNowButton.IsEnabled = existing is not null;
        UninstallButton.IsEnabled = existing is not null;
    }

    private void InstallButton_Click(object sender, RoutedEventArgs e)
    {
        var machineLabel = MachineLabelBox.Text.Trim();
        var apiKey = ApiKeyBox.Text.Trim();
        var collectorUrl = CollectorUrlBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(collectorUrl))
        {
            ShowStatus("Please fill in the API key and Collector URL.", isError: true);
            return;
        }

        try
        {
            AgentConfigStore.Save(new AgentConfig
            {
                MachineLabel = machineLabel,
                ApiKey = apiKey,
                CollectorUrl = collectorUrl
            });

            var exePath = Environment.ProcessPath
                ?? throw new InvalidOperationException("Could not determine this program's own exe path.");

            RegisterScheduledTask(exePath);

            TestNowButton.IsEnabled = true;
            ShowStatus(
                "Installed. Runs daily at 9:00 AM as SYSTEM. Click \"Test Now\" to verify it reaches the dashboard.",
                isError: false);
        }
        catch (Exception ex)
        {
            ShowStatus($"Install failed: {ex.Message}", isError: true);
        }
    }

    private static void RegisterScheduledTask(string exePath)
    {
        // /F overwrites any existing registration, matching install-agent.ps1's
        // Unregister-then-Register pattern. exePath is always absolute (Environment.ProcessPath),
        // which is what fixed the relative-path bug the PowerShell installer had.
        var arguments =
            $"/Create /TN \"{TaskName}\" /TR \"\\\"{exePath}\\\" --scan\" " +
            "/SC DAILY /ST 09:00 /RU SYSTEM /RL HIGHEST /F";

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

        if (process.ExitCode != 0)
            throw new InvalidOperationException($"schtasks.exe failed ({process.ExitCode}): {error}");
    }

    private void UninstallButton_Click(object sender, RoutedEventArgs e)
    {
        var result = MessageBox.Show(
            "This removes the daily scheduled scan and this machine's local configuration. " +
            "The machine will stop reporting to the dashboard.\n\nContinue?",
            "Uninstall", MessageBoxButton.YesNo, MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes) return;

        UninstallButton.IsEnabled = false;
        TestNowButton.IsEnabled = false;

        try
        {
            UnregisterScheduledTask();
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

    private static void UnregisterScheduledTask()
    {
        var psi = new ProcessStartInfo("schtasks.exe", $"/Delete /TN \"{TaskName}\" /F")
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using var process = Process.Start(psi)!;
        var stderrTask = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        var error = stderrTask.GetAwaiter().GetResult();

        // "cannot find" means it was already gone — fine, matches uninstall-agent.ps1's
        // -ErrorAction SilentlyContinue on Unregister-ScheduledTask.
        if (process.ExitCode != 0 && !error.Contains("cannot find", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"schtasks.exe /Delete failed ({process.ExitCode}): {error}");
    }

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
