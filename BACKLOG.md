# Backlog

Things deliberately left out of what's shipped, kept here so the reasoning isn't lost.
Ordered roughly by how much friction each one removes.

## Easier technician-client setup

Enrolled machines get RustDesk installed and pointed at the relay automatically by the Agent
wizard. The **technician's own viewing client** is still a manual job on every workstation:
copy or download the installer, run `--silent-install`, launch it once, then hand-enter the ID
server and key under Settings → Network. That's fine once, tedious past that, and easy to get
subtly wrong — a client left pointing at RustDesk's public servers can't reach an ID that only
the self-hosted relay knows about, and the failure looks like "it just won't connect".

Two ways to fix it, not mutually exclusive:

- **From the dashboard** — a "Set up remote control on this PC" page offering the bundled
  installer plus this server's relay host and key, ideally as a single pre-configured download so
  there's nothing to type. Note the constraint that killed the old Downloads page: it served files
  from the server's own folder, which 404s for anyone off the local network. Whatever replaces it
  has to work for a technician sitting anywhere.
- **From USB** — a self-contained folder (installer + a small script that writes the two TOML
  config files) that a tech can run on any workstation without reaching the dashboard first.
  Useful for onboarding a new machine before it has access to anything.

The config-writing half already exists and is proven: see `RustDeskInstaller` in the Agent, which
does exactly this for enrolled machines. The work is mostly packaging and delivery, not new logic.

## Somewhere to see device alerts

Machine alerts are listed on the machine's own page. Device alerts have no equivalent — a
NetworkDevice has no detail page, so once raised they're only reachable through the claim link in
the webhook, or by guessing the `/alerts/{id}/claim` URL. A site with no webhook configured gets
alerts recorded that nobody can find. A per-device page, or a simple alerts list on the dashboard,
would close it.

## Headless uninstall for the Server

Installing the Server can be scripted — `--console` runs it headless from a written
`server-config.json`, no wizard needed. Removing it can't: the uninstall lives only behind the
status window's button, so a machine administered remotely can be set up without a GUI but not torn
down without one. A `--uninstall` flag reusing the same code path would close the asymmetry.

## Network device discovery

Devices are typed in by hand today. The probe already runs on-site with the right network
visibility, so it could sweep its own subnet (ARP + ping), report anything responding that isn't
already a device or an enrolled machine, and offer them on the dashboard as one-click "add these"
suggestions. This is the biggest quality-of-life win for a site with more than a handful of
devices, and the main reason someone would expect a "scan" button and not find one.

## On-demand device check

A newly added device shows "No data" until the probe's next 5-minute cycle. A "check now" button
would need a way for the dashboard to reach the probe machine, which is the same gap that makes
remediation actions wait for the next scan — worth solving once, for both.

## Uptime history and graphs

`NetworkDevice` stores current state only (up/down, last seen, last change) — no history table, on
purpose: nothing in v1 reads it. Since every probe result flows through one ingest endpoint
(`/api/probe/results`), adding a bounded history table later is a single migration plus a single
code path.

## SNMP metrics

Bandwidth per port, switch CPU, printer toner, UPS battery — real WhatsUp Gold territory, and the
natural reason to go past up/down. Needs an SNMP library whose licence gets the same review
RustDesk's did, plus per-vendor MIB handling. Worth doing only once discovery and up/down
monitoring have proven themselves in real use.

## Before wider release

- ~~The Agent wizard prefills a Collector URL default that points at the author's own server~~ —
  done; both the Agent's Collector URL and the Server's Relay upstream now start blank.
- Get a real legal read on the "bundle unmodified AGPL binaries, orchestrate as separate
  processes" posture before shipping under a company name. Very likely fine — same shape as
  bundling ffmpeg — but worth confirming rather than assuming.
- The dashboard database is the system of record for clients, machines, and history, and nothing
  backs it up today.
