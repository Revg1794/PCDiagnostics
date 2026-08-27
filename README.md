# PCDiagnostics — Fullstack IT Solutions Toolset

A set of Windows tools built for **Fullstack IT Solutions**, an IT services company, for diagnosing
and remotely monitoring client PCs. Three related but independent pieces live in this repo.

## Fleet Dashboard (Agent + Server)

A lightweight remote-monitoring system: a small Agent runs a daily health scan on a client's PC and
reports the results to a central Server, which serves a web dashboard where staff can see every
enrolled machine's health at a glance, get alerted the moment something goes wrong, and claim/resolve
issues without duplicating work with a co-worker.

- **`src/PCDiagnostics.Agent`** — installs on each monitored PC. A GUI setup wizard (double-click,
  approve the UAC prompt, paste in an API key from the dashboard) registers a daily scheduled scan —
  no PowerShell or command line required. Runs the same health checks as the standalone PC
  Diagnostics app below, then posts the results to the Server and saves a local copy on the
  machine's own desktop, so the PC's owner can see it too, not just IT staff.
- **`src/PCDiagnostics.Server`** — the dashboard. One exe, two modes, chosen in its own setup wizard:
  - **Standalone** — this machine *is* the dashboard: a self-contained Blazor web app with its own
    login and SQLite database, installed as a real Windows Service. Optionally self-hosts a
    [RustDesk](https://github.com/rustdesk/rustdesk) relay too, so staff can remote-control an
    enrolled machine straight from its dashboard page — see "Third-party components" below.
  - **Relay** — a transparent proxy that forwards scans from every Agent on this network up to a
    central Standalone instance elsewhere, for sites that would rather have one machine reach the
    internet than every PC individually.
- **`android/FleetDashboard`** — a thin WebView wrapper that puts the Server's dashboard in an
  installable Android app, for checking on things from a phone.

## PC Diagnostics (standalone tool)

- **`src/PCDiagnostics.App`** — the original tool this project started as: a WPF desktop app for
  running a one-off, in-person health scan on a single PC (CPU/memory/disk, drivers, registry,
  event log/crash history, network, services, Windows Update, battery, GPU, antivirus/firewall,
  print spooler, best-effort thermal) and turning the findings straight into a priced, brandable
  PDF quote. No server or account needed — this one just runs and exports a report.

Shared logic (the actual diagnostic checks, scoring, and report/quote export) lives in
`src/PCDiagnostics.Core`, used by both the standalone app and the Agent, so scan behavior is
identical whether it's run in person or by the scheduled Agent.

## Requirements

- .NET 8 SDK
- Windows 10/11 for anything with a GUI (App, Agent, the Server's Windows build) — most diagnostic
  checks need Administrator rights and degrade gracefully to "unavailable" without it.
- The Server can also run headless on Linux — it doesn't need Windows or WPF for that.

## Building

```
dotnet build PCDiagnostics.sln
```

Each project can also be run directly, e.g. `dotnet run --project src\PCDiagnostics.App`.

The Server targets two frameworks from one project — `net8.0-windows` (the WPF setup wizard, plus
Windows Service support) and plain `net8.0` (headless, e.g. behind systemd on Linux, configured via
`Admin:Email` / `Admin:Password` / `ConnectionStrings:DefaultConnection` environment variables or
user-secrets instead of the wizard):

```
dotnet publish src\PCDiagnostics.Server -f net8.0-windows -c Release -o publish\server-windows
dotnet publish src\PCDiagnostics.Server -f net8.0 -c Release -o publish\server-linux
```

The Agent publishes as a single Windows target:

```
dotnet publish src\PCDiagnostics.Agent -c Release -o publish\agent
```

Remote control bundles third-party RustDesk binaries that aren't committed to this repo (see
"Third-party components" below) — run this once before publishing to fetch them:

```
.\scripts\download-rustdesk.ps1
```

Skipping it still produces a working build; only the remote-control feature will be missing from
that output.

## Making this your own

This was built for one company's branding and one company's server. Before distributing your own
build:

- `src/PCDiagnostics.Core/Branding.cs` — the company name shown in every window title, HTML report,
  and quote PDF.
- `src/PCDiagnostics.Agent/SetupWindow.xaml.cs` and `src/PCDiagnostics.Server/ServerSetupWindow.xaml`
  — the suggested Collector/Upstream URL fields default to this project's own hosted server; point
  them at wherever you're running your own Server instance instead.

There's deliberately no hardcoded default admin login — the Server's setup wizard always asks for
an email and password, and a headless deploy without `Admin:Email`/`Admin:Password` configured will
fail to start rather than silently create a guessable account.

## Third-party components

Remote control bundles unmodified, pre-built [RustDesk](https://github.com/rustdesk/rustdesk)
binaries — self-hosted, not RustDesk's own public servers. RustDesk is AGPL-3.0 licensed; this
project only launches and configures those binaries as separate processes (the same pattern used for
Windows' own `sc.exe`/`netsh.exe`), it doesn't link against or modify their source. See
[`THIRD-PARTY-LICENSES/RustDesk-SOURCE.md`](THIRD-PARTY-LICENSES/RustDesk-SOURCE.md) for the exact
versions bundled and [`THIRD-PARTY-LICENSES/RustDesk-LICENSE.txt`](THIRD-PARTY-LICENSES/RustDesk-LICENSE.txt)
for their license text.

It also bundles [NSSM](https://nssm.cc/) (public domain) to run RustDesk's `hbbs`/`hbbr` as real
Windows Services, since they don't implement the Service Control Manager protocol themselves — see
[`THIRD-PARTY-LICENSES/NSSM-NOTICE.md`](THIRD-PARTY-LICENSES/NSSM-NOTICE.md).

## License

MIT — see [LICENSE](LICENSE).
