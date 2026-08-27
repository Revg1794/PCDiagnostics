# RustDesk — bundled components

This project bundles unmodified, pre-built RustDesk binaries for the remote-control feature (Server:
`hbbs.exe`/`hbbr.exe`; Agent: the RustDesk client installer), fetched by
[`scripts/download-rustdesk.ps1`](../scripts/download-rustdesk.ps1) at build time rather than
committed to this repo.

RustDesk is licensed under the GNU Affero General Public License v3.0 (AGPL-3.0). A copy of that
license is included alongside this file as [`RustDesk-LICENSE.txt`](RustDesk-LICENSE.txt) — identical
text in both projects below. Nothing bundled here is modified from upstream; this project's own code
only launches and configures these binaries as separate, unmodified processes (the same pattern used
for `sc.exe`/`netsh.exe`), it does not link against or incorporate RustDesk's source.

## Exact versions bundled

| Component | Project | Version | Tag | Commit |
|---|---|---|---|---|
| `hbbs.exe` / `hbbr.exe` | [rustdesk/rustdesk-server](https://github.com/rustdesk/rustdesk-server) | 1.1.16 | [`1.1.16`](https://github.com/rustdesk/rustdesk-server/releases/tag/1.1.16) | `73523b31cfd25d77dee862e6fc9f5e1fb5e485ef` |
| RustDesk client installer | [rustdesk/rustdesk](https://github.com/rustdesk/rustdesk) | 1.4.9 | [`1.4.9`](https://github.com/rustdesk/rustdesk/releases/tag/1.4.9) | `6c578292e8ebbbec708b76986ba8c4bc7c509747` |

If these versions are ever bumped, update this table to match — the install/config sequence in
`RustDeskInstaller.cs` and `RustDeskServiceRegistration.cs` was verified by hand against exactly
these releases (see the plan notes for what was tested and why), and a version bump should be
re-verified the same way, not assumed to still work.
