# NSSM — bundled component

The Server's remote-control feature bundles [NSSM](https://nssm.cc/) (the Non-Sucking Service
Manager) unmodified, to run RustDesk's `hbbs`/`hbbr` as real Windows Services — they don't implement
the Windows Service Control Manager protocol themselves. Fetched by
[`scripts/download-rustdesk.ps1`](../scripts/download-rustdesk.ps1) at build time, not committed to
this repo.

NSSM is public domain — no license text to reproduce, no restrictions on use.

**Version bundled**: 2.24, from [nssm.cc/release/nssm-2.24.zip](https://nssm.cc/release/nssm-2.24.zip).
