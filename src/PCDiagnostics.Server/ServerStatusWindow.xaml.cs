#if WINDOWS
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using PCDiagnostics.Contracts;

namespace PCDiagnostics.Server;

public partial class ServerStatusWindow : Window
{
    private readonly ServerConfig _config;

    public ServerStatusWindow(ServerConfig config)
    {
        InitializeComponent();
        _config = config;
        VersionText.Text = AppVersion.Display;

        ModeText.Text = config.Mode == ServerMode.Standalone
            ? $"Standalone — local dashboard on port {config.Port}" + (config.EnableRemoteControl ? ", remote control enabled" : "")
            : $"Relay — forwarding to {config.RelayUpstreamUrl}";

        OpenDashboardButton.Visibility = config.Mode == ServerMode.Standalone ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OpenDashboardButton_Click(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo($"http://localhost:{_config.Port}") { UseShellExecute = true });
    }

    private void ReconfigureButton_Click(object sender, RoutedEventArgs e)
    {
        var result = MessageBox.Show(
            "This clears the current setup. You'll need to click Install again to reconfigure, and the service will restart. Continue?",
            "Reconfigure", MessageBoxButton.YesNo, MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes) return;

        ServerConfigStore.Delete();
        new ServerSetupWindow().Show();
        Close();
    }

    private async void UninstallButton_Click(object sender, RoutedEventArgs e)
    {
        var confirm = MessageBox.Show(
            "This stops and permanently removes the Windows Service and this machine's local configuration. " +
            "This machine will stop acting as a fleet server.\n\nContinue?",
            "Uninstall", MessageBoxButton.YesNo, MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.Yes) return;

        var deleteData = false;
        if (_config.Mode == ServerMode.Standalone)
        {
            var dataResult = MessageBox.Show(
                "Also permanently delete the dashboard database and the remote-control relay's data? This removes all client, machine, scan, and alert history, plus the relay's keypair, and cannot be undone.\n\n" +
                "Choose No to leave it on disk — you can back it up or delete it by hand later.",
                "Delete dashboard data?", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            deleteData = dataResult == MessageBoxResult.Yes;
        }

        UninstallButton.IsEnabled = false;
        ReconfigureButton.IsEnabled = false;
        OpenDashboardButton.IsEnabled = false;
        ShowStatus("Uninstalling...", isError: false);

        try
        {
            await ServiceRegistration.UninstallAsync();
            await FirewallRule.RemoveAsync();

            if (_config.EnableRemoteControl)
            {
                await RustDeskServiceRegistration.UninstallAsync();
                await FirewallRule.RemoveRustDeskAsync();
            }

            ServerConfigStore.Delete();

            if (deleteData)
            {
                var dataDir = Path.Combine(AppContext.BaseDirectory, "Data");
                if (Directory.Exists(dataDir))
                    Directory.Delete(dataDir, recursive: true);

                // The relay's own data counts as server data: hbbs keeps its private keypair and
                // peer database here. Leaving a private key on disk after someone answered "yes,
                // delete the data" isn't what that answer implies. Only on the delete-data path —
                // answering "no" preserves the keypair so a reinstall keeps the same relay key and
                // enrolled agents reconnect without being reconfigured.
                if (Directory.Exists(RustDeskServiceRegistration.RustDeskDataRoot))
                    Directory.Delete(RustDeskServiceRegistration.RustDeskDataRoot, recursive: true);
            }

            ShowStatus(
                "Uninstalled. The Windows Service has been stopped and removed" +
                (deleteData ? ", and the dashboard data was deleted." : ", and the dashboard data was left in place.") +
                " You can now delete this program's folder if you like.",
                isError: false);
        }
        catch (Exception ex)
        {
            ShowStatus($"Uninstall failed: {ex.Message}", isError: true);
            UninstallButton.IsEnabled = true;
            ReconfigureButton.IsEnabled = true;
            OpenDashboardButton.IsEnabled = true;
        }
    }

    private void ShowStatus(string message, bool isError)
    {
        StatusPanel.Visibility = Visibility.Visible;
        StatusText.Text = message;
        StatusText.Foreground = isError ? Brushes.Firebrick : Brushes.Black;
    }
}
#endif
