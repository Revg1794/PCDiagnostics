#if WINDOWS
using System.ComponentModel.DataAnnotations;
using System.Windows;
using System.Windows.Media;
using PCDiagnostics.Contracts;

namespace PCDiagnostics.Server;

public partial class ServerSetupWindow : Window
{
    public ServerSetupWindow()
    {
        InitializeComponent();
        VersionText.Text = AppVersion.Display;
    }

    private void ModeRadio_Checked(object sender, RoutedEventArgs e)
    {
        // Fires while InitializeComponent is still wiring up the other panel — bail until both exist.
        if (StandalonePanel is null || RelayPanel is null) return;

        StandalonePanel.Visibility = StandaloneRadio.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        RelayPanel.Visibility = RelayRadio.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void InstallButton_Click(object sender, RoutedEventArgs e)
    {
        InstallButton.IsEnabled = false;

        try
        {
            var config = new ServerConfig();

            if (StandaloneRadio.IsChecked == true)
            {
                if (!int.TryParse(PortBox.Text.Trim(), out var port) || port is < 1 or > 65535)
                {
                    ShowStatus("Please enter a valid port (1-65535).", isError: true);
                    InstallButton.IsEnabled = true;
                    return;
                }

                // Uses the exact same [EmailAddress] validator the dashboard's own Login page runs
                // (Components/Account/Pages/Login.razor) — without this, a plain non-email string
                // like "admin" seeds into the database fine (Identity's CreateAsync doesn't enforce
                // email shape), but then can never pass the login form's own validation, locking the
                // account out permanently. Confirmed directly: this exact scenario happened before
                // this check existed.
                if (string.IsNullOrWhiteSpace(AdminEmailBox.Text) || !new EmailAddressAttribute().IsValid(AdminEmailBox.Text.Trim()))
                {
                    ShowStatus("Please enter an admin email that looks like an email address (e.g. admin@thisserver.local) — it doesn't need to be real or working, but it does need to be in that shape, since the login page validates it as one.", isError: true);
                    InstallButton.IsEnabled = true;
                    return;
                }

                if (AdminPasswordBox.Password.Length == 0)
                {
                    ShowStatus("Please choose an admin password.", isError: true);
                    InstallButton.IsEnabled = true;
                    return;
                }

                if (AdminPasswordBox.Password != ConfirmPasswordBox.Password)
                {
                    ShowStatus("Passwords don't match.", isError: true);
                    InstallButton.IsEnabled = true;
                    return;
                }

                config.Mode = ServerMode.Standalone;
                config.Port = port;
                config.EnableRemoteControl = RemoteControlCheckBox.IsChecked == true;
            }
            else
            {
                var upstreamUrl = UpstreamUrlBox.Text.Trim();
                if (string.IsNullOrWhiteSpace(upstreamUrl))
                {
                    ShowStatus("Please enter the upstream collector URL.", isError: true);
                    InstallButton.IsEnabled = true;
                    return;
                }

                config.Mode = ServerMode.Relay;
                config.RelayUpstreamUrl = upstreamUrl;
            }

            ServerConfigStore.Save(config);

            var accountAlreadyExisted = false;
            var adminEmail = AdminEmailBox.Text.Trim();

            if (config.Mode == ServerMode.Standalone)
            {
                ShowStatus("Setting up the local dashboard database...", isError: false);

                var app = Program.BuildStandaloneApp([]);
                await Program.MigrateDatabaseAsync(app);
                var seedResult = await Program.SeedAdminAsync(app, overrideEmail: adminEmail, overridePassword: AdminPasswordBox.Password);
                await app.DisposeAsync();

                if (seedResult is { AccountAlreadyExisted: false, ErrorMessage: not null })
                {
                    ServerConfigStore.Delete();
                    ShowStatus($"Database setup failed: {seedResult.ErrorMessage}", isError: true);
                    InstallButton.IsEnabled = true;
                    return;
                }

                accountAlreadyExisted = seedResult.AccountAlreadyExisted;
            }

            ShowStatus("Opening the firewall port...", isError: false);
            await FirewallRule.EnsureOpenAsync(config.Port);

            ShowStatus("Registering the Windows Service...", isError: false);
            var exePath = Environment.ProcessPath
                ?? throw new InvalidOperationException("Could not determine this program's own exe path.");
            await ServiceRegistration.RegisterAndStartAsync(exePath);

            if (config.EnableRemoteControl)
            {
                ShowStatus("Setting up remote control (this can take a few seconds)...", isError: false);
                await FirewallRule.EnsureRustDeskOpenAsync();
                config.RustDeskPublicKey = await RustDeskServiceRegistration.RegisterAndStartAsync();
                // Port/Mode were already known at the first Save — this adds the key once it exists.
                ServerConfigStore.Save(config);
            }

            var remoteControlNote = config.EnableRemoteControl ? " Remote control is set up and ready." : "";

            if (config.Mode == ServerMode.Standalone && accountAlreadyExisted)
            {
                // A DB from a previous install already had an admin account — SeedAdminAsync never
                // overwrites an existing account's email/password, so what was just typed above
                // wasn't actually applied. Say so instead of claiming credentials that aren't real.
                ShowStatus($"Installed and running. Log in at http://localhost:{config.Port} with your existing admin account — the email/password you just entered weren't applied, since an account already existed.{remoteControlNote}", isError: false);
            }
            else if (config.Mode == ServerMode.Standalone)
            {
                ShowStatus($"Installed and running. Log in at http://localhost:{config.Port} with the email and password you just set.{remoteControlNote}", isError: false);
            }
            else
            {
                ShowStatus($"Installed and running as a relay to {config.RelayUpstreamUrl}.", isError: false);
            }
        }
        catch (Exception ex)
        {
            // Config may already be on disk at this point (Save happens before DB setup / service
            // registration, since BuildStandaloneApp needs the just-chosen Port to already be
            // there). Without this, a failure here leaves a config file claiming setup finished,
            // so relaunching shows the "already running" status window instead of Setup — even
            // though nothing was actually installed. Roll it back so a retry starts clean.
            ServerConfigStore.Delete();
            ShowStatus($"Install failed: {ex.Message}", isError: true);
            InstallButton.IsEnabled = true;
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
