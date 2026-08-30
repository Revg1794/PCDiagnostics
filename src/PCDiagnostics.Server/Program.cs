using System.IO;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting.WindowsServices;
using PCDiagnostics.Server.Components;
using PCDiagnostics.Server.Components.Account;
using PCDiagnostics.Server.Data;
using PCDiagnostics.Server.Endpoints;
using PCDiagnostics.Server.Services;
#if WINDOWS
using System.Windows;
#endif

namespace PCDiagnostics.Server;

public sealed record SeedResult(
    bool AccountAlreadyExisted,
    string AdminEmail,
    string? GeneratedPassword,
    bool PasswordVerifies,
    string? ErrorMessage);

public static class Program
{
#if WINDOWS
    [STAThread]
#endif
    public static int Main(string[] args)
    {
#if WINDOWS
        // SCM launches this same exe under its own service account, never through the interactive
        // shell — so a real service start always skips straight to RunHost, same as the Linux
        // build. Only a human double-click reaches the wizard/status window. --console is an
        // explicit escape hatch to the same headless path, for troubleshooting in a terminal
        // without installing the service.
        if (!args.Contains("--console") && !WindowsServiceHelpers.IsWindowsService())
        {
            var config = ServerConfigStore.Load();
            var wpfApp = new Application();
            wpfApp.Run(config is null ? new ServerSetupWindow() : new ServerStatusWindow(config));
            return 0;
        }

        // A WinExe-subsystem app has no reliable console to print to here, whether launched by SCM
        // or run directly as .exe from a terminal (unlike `dotnet the.dll`, which always has one) —
        // log any startup failure to a file so it's discoverable either way, then rethrow so SCM
        // still correctly sees the start as failed rather than silently "succeeding".
        try
        {
            RunHost(args);
        }
        catch (Exception ex)
        {
            ServerLog.Write($"Startup failed: {ex}");
            throw;
        }
#else
        RunHost(args);
#endif
        return 0;
    }

    public static void RunHost(string[] args)
    {
        var mode = ServerMode.Standalone;
        var relayUpstreamUrl = "";
        var port = 5000;

#if WINDOWS
        var windowsConfig = ServerConfigStore.Load();
        if (windowsConfig is not null)
        {
            mode = windowsConfig.Mode;
            relayUpstreamUrl = windowsConfig.RelayUpstreamUrl ?? "";
            port = windowsConfig.Port;
        }
#endif

        if (mode == ServerMode.Relay)
            RunRelay(args, relayUpstreamUrl, port);
        else
            RunStandalone(args);
    }

    // Relay mode: a dumb transparent proxy, no Identity/EF/Blazor/alerting at all — see
    // RelayEndpoints for why that's deliberate, not a shortcut.
    private static void RunRelay(string[] args, string upstreamUrl, int port)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Host.UseWindowsService();
        builder.Services.AddHttpClient();

#if WINDOWS
        // Without this, Kestrel falls back to its bare default (loopback-only) — meaning no Agent
        // on the LAN could ever reach it, defeating the entire point of Relay mode.
        builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
#endif

        var app = builder.Build();
        app.MapRelayEndpoints(upstreamUrl);
        app.Run();
    }

    private static void RunStandalone(string[] args)
    {
        var app = BuildStandaloneApp(args);
        MigrateDatabaseAsync(app).GetAwaiter().GetResult();
        SeedAdminAsync(app).GetAwaiter().GetResult();
        app.Run();
    }

    // Split out from RunStandalone so the Windows setup wizard can build the same app in-process
    // to run migrations and seed (and see the generated password) *before* handing off to the
    // Windows Service — without this, a freshly-generated admin password would be born inside the
    // headless service process where no one would ever see it. The wizard disposes this instance
    // without ever calling Run() on it, so it never binds Kestrel; the real service run builds its
    // own instance the normal way.
    public static WebApplication BuildStandaloneApp(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Host.UseWindowsService();

#if WINDOWS
        // The wizard writes Mode/Port/RelayUpstreamUrl here instead of systemd environment
        // variables. optional: true means a plain `dotnet PCDiagnostics.Server.dll` with no wizard
        // run yet (e.g. local dev) still falls back to appsettings.json untouched.
        //
        // reloadOnChange: true is required, not cosmetic — RustDeskPublicKey gets written to this
        // same file *after* this Windows Service process has already started and loaded it (the
        // wizard registers/starts the service first, then generates the RustDesk key and saves it
        // here). Without live reload, Config["RustDeskPublicKey"] stays permanently blank for the
        // life of the process — confirmed directly: AddMachine.razor showed an empty relay key even
        // though server-config.json on disk had it.
        builder.Configuration.AddJsonFile(ServerConfigStore.FilePath, optional: true, reloadOnChange: true);
        var port = builder.Configuration.GetValue("Port", 5000);
        builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
#endif

        // Add services to the container.
        builder.Services.AddRazorComponents()
            .AddInteractiveServerComponents();

        builder.Services.AddCascadingAuthenticationState();
        builder.Services.AddScoped<IdentityUserAccessor>();
        builder.Services.AddScoped<IdentityRedirectManager>();
        builder.Services.AddScoped<AuthenticationStateProvider, IdentityRevalidatingAuthenticationStateProvider>();

        builder.Services.AddAuthentication(options =>
            {
                options.DefaultScheme = IdentityConstants.ApplicationScheme;
                options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
            })
            .AddIdentityCookies();

        var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

        // A relative Data Source resolves against the process's current working directory, which
        // is NOT reliable here: an interactive double-click gets CWD = this exe's own folder, but a
        // Windows Service launched by the SCM defaults to C:\Windows\System32 — two completely
        // different files. (Confirmed live: the wizard's in-process seed call and the actual running
        // service ended up with two separate app.db files in exactly those two places.) Anchoring to
        // AppContext.BaseDirectory instead makes both paths resolve to the same file regardless of
        // how the process was launched. This also creates the parent directory, since SQLite creates
        // a missing *file* on first connection but not a missing parent directory (SQLITE_CANTOPEN)
        // — the Linux deployment's Data/ folder already exists from its original setup, but a fresh
        // install (this exe, run from a brand-new folder) has nothing to create it.
        var csBuilder = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(connectionString);
        if (!Path.IsPathRooted(csBuilder.DataSource))
            csBuilder.DataSource = Path.Combine(AppContext.BaseDirectory, csBuilder.DataSource);
        Directory.CreateDirectory(Path.GetDirectoryName(csBuilder.DataSource)!);
        connectionString = csBuilder.ConnectionString;

        builder.Services.AddDbContext<ApplicationDbContext>(options =>
            options.UseSqlite(connectionString));
        builder.Services.AddDatabaseDeveloperPageExceptionFilter();

        builder.Services.AddIdentityCore<ApplicationUser>(options => options.SignIn.RequireConfirmedAccount = true)
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();

        builder.Services.AddSingleton<IEmailSender<ApplicationUser>, IdentityNoOpEmailSender>();

        builder.Services.AddScoped<AlertSettingsProvider>();
        builder.Services.AddHttpClient<IAlertNotifier, WebhookAlertNotifier>();
        builder.Services.AddHostedService<StaleMachineMonitor>();

        var app = builder.Build();

        // Configure the HTTP request pipeline.
        if (app.Environment.IsDevelopment())
        {
            app.UseMigrationsEndPoint();
        }
        else
        {
            app.UseExceptionHandler("/Error", createScopeForErrors: true);
            // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
            app.UseHsts();
        }

        app.UseHttpsRedirection();

        app.UseStaticFiles();
        app.UseAntiforgery();

        app.MapRazorComponents<App>()
            .AddInteractiveServerRenderMode();

        // Add additional endpoints required by the Identity /Account Razor components.
        app.MapAdditionalIdentityEndpoints();

        app.MapScanEndpoints();
        app.MapRemediationEndpoints();
        app.MapNetworkProbeEndpoints();
        app.MapNetworkDiscoveryEndpoints();

        return app;
    }

    // Applies any pending EF Core migrations on startup so deploys (systemd restart) don't need a
    // separate manual "dotnet ef database update" step.
    public static async Task MigrateDatabaseAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.MigrateAsync();
    }

    // Ensures a single staff login exists. Configure via user-secrets/environment: Admin:Email, Admin:Password.
    // If Admin:Password isn't set, a random one is generated (returned in the result on this call
    // only — later calls find the existing account and return early, same as the Console output
    // below already implied before this was refactored to also return a result for the WPF wizard).
    // overrideEmail/overridePassword let the Windows wizard pass a value the user just typed
    // in-process, without ever writing it to server-config.json — the wizard's own password field
    // is the only place it exists in plaintext, and only for the duration of this call. The Linux
    // path never passes these; it keeps reading Admin:Email/Admin:Password from config as before.
    //
    // Deliberately no hardcoded fallback email: this app is publicly distributable, and every
    // self-hosted instance defaulting to the same well-known admin identity would turn "guess the
    // username" into a solved problem for anyone who finds an exposed instance. The wizard always
    // supplies overrideEmail, so this only matters for a headless (systemd/Docker) deploy without
    // Admin:Email set — which should fail loudly at startup rather than silently seed a guessable
    // account.
    public static async Task<SeedResult> SeedAdminAsync(WebApplication app, string? overrideEmail = null, string? overridePassword = null)
    {
        using var scope = app.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();

        // Check "does any admin already exist" *before* resolving an email — the wizard's own seed
        // call is the only place that ever has one (it's never persisted to server-config.json), so
        // every later start (the real service, --console, a reboot, systemd) calls this with no
        // override at all. Resolving the email first meant every one of those calls threw before it
        // could ever reach "an account already exists, nothing to do" — which is exactly what
        // crashed the service on every start attempt (SC error 1053: it never got the chance to
        // report itself running). This also fixes a second latent bug: an email-first lookup during
        // Reconfigure would have silently created a second admin account for a different-typed email
        // instead of correctly recognizing the instance was already set up.
        if (await userManager.Users.AnyAsync())
            return new SeedResult(true, overrideEmail ?? "", null, true, null);

        var adminEmail = overrideEmail ?? config["Admin:Email"]
            ?? throw new InvalidOperationException("No admin email configured. Set Admin:Email (user-secrets or environment variable) before starting, or run setup through the Windows wizard.");

        var password = overridePassword ?? config["Admin:Password"];
        var generated = string.IsNullOrEmpty(password);
        if (generated)
            // Hex/alphanumeric generators can fail Identity's default complexity policy (needs
            // lowercase + non-alphanumeric), so build from a charset that always satisfies it.
            password = GenerateCompliantPassword();

        var admin = new ApplicationUser { UserName = adminEmail, Email = adminEmail, EmailConfirmed = true };
        var result = await userManager.CreateAsync(admin, password!);

        if (!result.Succeeded)
        {
            var error = string.Join("; ", result.Errors.Select(e => e.Description));
            Console.WriteLine($"Failed to seed admin account: {error}");
            return new SeedResult(false, adminEmail, null, false, error);
        }

        // Self-check: verify the just-created account can actually authenticate with the password
        // we're about to hand out. Catches a broken hash at creation time instead of leaving a
        // silently-unusable login to be discovered later.
        var verifies = await userManager.CheckPasswordAsync(admin, password!);

        if (!verifies)
        {
            Console.WriteLine("==========================================================");
            Console.WriteLine("ERROR: Admin account was created, but the password does NOT verify");
            Console.WriteLine("against its own freshly-stored hash. This is a bug — the account");
            Console.WriteLine("is likely unusable. Please investigate before relying on this login.");
            Console.WriteLine("==========================================================");
        }
        else if (generated)
        {
            Console.WriteLine("==========================================================");
            Console.WriteLine($"Seeded admin account: {adminEmail}");
            Console.WriteLine($"Generated password (shown once): {password}");
            Console.WriteLine("Set Admin:Email / Admin:Password via user-secrets to control this instead.");
            Console.WriteLine("==========================================================");
        }

        return new SeedResult(false, adminEmail, generated ? password : null, verifies, null);
    }

    private static string GenerateCompliantPassword()
    {
        const string lower = "abcdefghijkmnopqrstuvwxyz";
        const string upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
        const string digits = "23456789";
        const string symbols = "!@#$%^&*-_=+";
        const string all = lower + upper + digits + symbols;

        Span<char> chars = stackalloc char[20];
        chars[0] = lower[System.Security.Cryptography.RandomNumberGenerator.GetInt32(lower.Length)];
        chars[1] = upper[System.Security.Cryptography.RandomNumberGenerator.GetInt32(upper.Length)];
        chars[2] = digits[System.Security.Cryptography.RandomNumberGenerator.GetInt32(digits.Length)];
        chars[3] = symbols[System.Security.Cryptography.RandomNumberGenerator.GetInt32(symbols.Length)];
        for (var i = 4; i < chars.Length; i++)
            chars[i] = all[System.Security.Cryptography.RandomNumberGenerator.GetInt32(all.Length)];

        // Shuffle so the fixed-category positions aren't predictable.
        for (var i = chars.Length - 1; i > 0; i--)
        {
            var j = System.Security.Cryptography.RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }

        return new string(chars);
    }
}
