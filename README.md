<img src="assets/logo.png" alt="Switch Handover Generator" width="80">

# Switch Handover Generator

Parse Cisco Catalyst switch configurations, wireless AP operational logs, and read-only live SSH discovery sessions into client-ready handover deliverables. Reconcile multi-tier campus topologies, inspect unified port/VLAN/optic tables, and export presentation-grade Excel workbooks, CSVs, and interactive Draw.io (`.drawio`) diagrams.

[![Version](https://img.shields.io/badge/version-2.1.0-0078D4.svg)](CHANGELOG.md)
[![Platform](https://img.shields.io/badge/platform-Windows%20%7C%20macOS%20%7C%20Linux-555555.svg)](#download)
[![Runtime](https://img.shields.io/badge/.NET-10.0-512BD4.svg)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/badge/license-Freeware%20EULA-brightgreen.svg)](EULA.txt)
[![Developer](https://img.shields.io/badge/developer-Yash%20Nalawde-blue.svg)](#support-and-license)

---

[Download](#download) · [Feature Guide](#feature-guide) · [Quickstart](#quickstart) · [Live SSH & Vault](#live-ssh-and-credential-vault) · [What to Capture](#what-to-capture) · [Tables & Diagnostics](#tables-and-diagnostics) · [Topology & Draw.io](#topology-and-drawio-export) · [Deliverables](#deliverables) · [Updates](#updates) · [Support](#support-and-license) · [Changelog](CHANGELOG.md)

<a id="screenshots"></a>

![Handover Workspace in Dark mode with site inputs, the Devices table for five synthetic switches, and the export bar](assets/screenshots/workspace-dark.png)

*Handover Workspace in v2.1.0 with five synthetic Catalyst captures (documentation addresses only). The top card holds site details and capture sources, the tabs show the parsed tables, and the bottom bar exports the deliverables.*

<a id="changelog"></a>

> [!NOTE]
> **What's New in v2.1.0** (11 December 2026)
> - **Sidebar navigation:** Handover Workspace, Live SSH & Vault, Command Reference, Settings and About & System each have their own page, with a compact rail on narrow windows.
> - **Settings and display scaling:** System Default, Dark (default) or Light theme, display scale presets from 75% to 125%, and <kbd>Ctrl</kbd>+<kbd>+</kbd>/<kbd>-</kbd>/<kbd>0</kbd> zoom.
> - **Automatic updates:** The app checks for a newer release after startup, shows an **Update vX.Y.Z** button in the title bar, and installs SHA-256 verified updates silently.
> - **Smarter discovery and diagrams:** CDP and LLDP neighbours are classified by advertised capabilities, and Draw.io layouts now match Network Health Reporter.
> - [View complete changes in the Changelog](CHANGELOG.md)

---

<a id="feature-guide"></a>

## Feature guide

| If you want to… | Open this part of the app | What to look for |
| :--- | :--- | :--- |
| Import saved CLI logs or ZIPs | **Handover Workspace → Files / ZIP or Folder** | [Drag-and-drop ingestion and analysis](#quickstart) |
| Collect live captures over SSH | **Sidebar → Live SSH & Vault** | [Seed ranges, CDP/LLDP traversal, and hop limits](#live-ssh-and-credential-vault) |
| Save and reuse device logins | **Live SSH & Vault → Encrypted Credential Vault** | [AES-256-GCM vault setup and credential failover](#live-ssh-and-credential-vault) |
| Copy required show commands | **Sidebar → Command Reference** | [Catalyst switch and AP capture profiles](#what-to-capture) |
| Inspect hardware, ports, VLANs, and SFPs | **Handover Workspace → Devices through Evidence log tabs** | [7 data tables, search filter, and readiness checks](#tables-and-diagnostics) |
| Export handover workbooks or diagrams | **Handover Workspace → Export Reports bar** | [Excel, CSV, Report ZIP, and Draw.io formats](#deliverables) |
| Switch theme, scale, or redaction defaults | **Sidebar → Settings** | [Theme and display scaling](#settings-and-display) |
| Check release notes or install updates | **Sidebar → About & System** | [Release history and verified updates](#updates) |

---

<a id="download"></a>

## Download

Choose the package for your operating system. All packages are self-contained and bundle the .NET 10 runtime—no separate runtime installation is required.

| Platform | Architecture | Package | How to Start |
| :--- | :--- | :--- | :--- |
| **Windows** | x64 (Installer) | `SwitchHandoverGenerator_Setup_v2.1.0.exe` | Run the per-user setup wizard (no admin rights required); launches from Start menu or Desktop shortcut. |
| **Windows** | x64 (Portable ZIP) | `SwitchHandoverGenerator-win-x64.zip` | Extract the archive and run `SwitchHandover.Desktop.exe`. |
| **Windows** | x64 (Standalone) | `SwitchHandover.Desktop.exe` | Launch directly from Explorer or command line. |
| **macOS** | Apple Silicon | `SwitchHandoverGenerator-osx-arm64.zip` | Extract archive and drag `SwitchHandoverGenerator.app` to `/Applications`. |
| **macOS** | Intel x64 | `SwitchHandoverGenerator-osx-x64.zip` | Extract archive and drag `SwitchHandoverGenerator.app` to `/Applications`. |
| **Linux** | x64 | `SwitchHandoverGenerator-linux-x64.tar.gz` | Extract, run `chmod +x SwitchHandover.Desktop`, and execute `./SwitchHandover.Desktop`. |
| **Linux** | ARM64 | `SwitchHandoverGenerator-linux-arm64.tar.gz` | Extract, run `chmod +x SwitchHandover.Desktop`, and execute `./SwitchHandover.Desktop`. |

[View all available release packages and checksums](https://github.com/LazyAutomatar/Switch-Handover-Generator/releases)

### Install on Linux

1. Download `SwitchHandoverGenerator-linux-x64.tar.gz` from the releases page.
2. Extract the archive and run the installer (no `sudo` required):
   ```bash
   tar -xzf SwitchHandoverGenerator-linux-x64.tar.gz
   cd SwitchHandoverGenerator-linux-x64
   ./install.sh
   ```
3. Start the app by running `switchhandover` (or `~/.local/bin/switchhandover` if `~/.local/bin` is not in your `PATH`), or launch **Switch Handover Generator** from your applications menu.
4. To update, extract the newer archive and run `./install.sh` again; your saved settings, captures, and credentials remain untouched.
5. To uninstall without removing your saved data, run `~/.local/share/switch-handover-generator/uninstall.sh` (or `./uninstall.sh` from the extracted folder).

### System requirements

| Item | Requirement |
| :--- | :--- |
| Operating system | Windows 10 or 11 (x64), macOS 12 or later (Apple Silicon or Intel), or a current 64-bit Linux desktop (x64 or ARM64) |
| Runtime | None. Every package is self-contained. |
| Disk and memory | About 250 MB free disk space and 4 GB RAM. Large multi-site captures benefit from 8 GB. |
| Network (live mode only) | SSH (TCP 22) or Telnet (TCP 23) reach to the switches, and a read-only account that can run `show` commands in privileged EXEC |
| Display | 1280 x 720 or larger. The interface scales automatically at 125%, 150% and 175% Windows display settings. |

> [!TIP]
> - **Non-admin Windows install:** The setup wizard installs into `%LOCALAPPDATA%\Programs\SwitchHandoverGenerator` without a UAC prompt. Windows may show a SmartScreen prompt; compare `Get-FileHash .\SwitchHandoverGenerator_Setup_v2.1.0.exe -Algorithm SHA256` with the `sha256` value in the release's `update_manifest.json`.
> - **Silent install:** `SwitchHandoverGenerator_Setup_v2.1.0.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART` installs without prompts for scripted roll-outs.

<a id="settings-and-display"></a>

### Settings and display

Open **Settings** at the bottom of the sidebar to choose **System Default**, **Dark Mode** (the default) or **Light Mode**, and a display scale. **Auto** picks 100%, 85% or 75% from your Windows display scaling; presets run from 75% to 125%. The title-bar theme button switches between Dark and Light, and <kbd>Ctrl</kbd>+<kbd>+</kbd>, <kbd>Ctrl</kbd>+<kbd>-</kbd> and <kbd>Ctrl</kbd>+<kbd>0</kbd> zoom in, zoom out and return to Auto. Settings also holds the handover defaults (location type, SFP and all-ports sheets, vault failover) and the log redaction switch.

<details>
<summary><b>Screenshots: every page in Dark and Light mode</b></summary>

| Page | Dark | Light |
| :--- | :---: | :---: |
| Handover Workspace | ![Handover Workspace, Dark](assets/screenshots/workspace-dark.png) | ![Handover Workspace, Light](assets/screenshots/workspace-light.png) |
| Live SSH & Vault | ![Live SSH and Credential Vault, Dark](assets/screenshots/live-ssh-dark.png) | ![Live SSH and Credential Vault, Light](assets/screenshots/live-ssh-light.png) |
| Settings | ![Settings, Dark](assets/screenshots/settings-dark.png) | ![Settings, Light](assets/screenshots/settings-light.png) |
| About & System | ![About and System, Dark](assets/screenshots/about-dark.png) | ![About and System, Light](assets/screenshots/about-light.png) |

All screenshots use synthetic captures with documentation addresses.

</details>

---

<a id="quickstart"></a>

## Quickstart

```text
  ┌──────────────────┐      ┌──────────────────┐      ┌──────────────────┐      ┌──────────────────┐
  │  1. Ingestion    │ ───► │  2. Parallel     │ ───► │  3. Reconcile &  │ ───► │  4. Deliverables │
  │  Logs, ZIPs, SSH │      │  Parsing Engine  │      │  Topology Layout │      │  XLSX, CSV, ZIP  │
  └──────────────────┘      └──────────────────┘      └──────────────────┘      └──────────────────┘
```

1. **Configure Site & Inputs:**
   - Open **Handover Workspace** from the sidebar. In the top card, enter **Location name** (required), select **Location type** (`Branch`, `DC`, `DR`, or `Vendor`), and optionally specify **Mgmt VLAN** (`1–4094`).
   - Toggle **SFP inventory** and **All ports** as needed, then click **Files / ZIP**, **Folder** (replaces current selection), or drag-and-drop capture logs/archives onto the window.
2. **Run Analysis:**
   - Click **Analyze captures**. The parallel parser processes eligible captures (up to `256 MiB` per file / `2 GiB` total) while reporting progress and honoring **Cancel** mid-run.
   - If a specified **Mgmt VLAN** is not present in the analyzed switch VLAN tables or no devices are recognized, a pop-up alert notifies you immediately.
3. **Inspect Unified Tables:**
   - Switch across the **8 pill tabs**: **Devices**, **Neighbor ports**, **SFP inventory**, **All ports**, **VLANs & Subnets**, **Port capacity**, **Port-Channels**, and **Evidence log**.
   - Use **Filter tables...** in the top card to filter rows across all tables in real time.
4. **Export Handover Deliverables:**
   - Use the **Export Reports** bar at the bottom to generate **Excel (.xlsx)**, a single-table **Export CSV**, **Report ZIP** (Excel + 8 CSVs + `.drawio`), or standalone **Draw.io (.drawio)**.

---

<a id="live-ssh-and-credential-vault"></a>

## Live SSH and Credential Vault

Open **Live SSH & Vault** from the sidebar (or the **Live SSH & Vault** button in the workspace). When a live run finishes, the app returns to the workspace and analyses the new captures.

- **Target Expansion:** Enter individual IPv4 addresses, CIDR subnets (`/20`–`/32`), short or full IPv4 ranges (e.g., `192.168.1.10-50` or `192.168.1.10-192.168.1.50`), or import a `.txt`/`.csv` IP list. Comment lines (`#`, `!`, `//`) are automatically ignored.
- **Bounded Multi-Hop Discovery:** Configure **Parallel workers** (`1–32`), **Max hops** (`0–32`), **Traverse CDP/LLDP**, **Include APs**, and optional **Subnet limit** filtering (capped at `512` devices). Discovery reads both CDP and LLDP neighbour details and trusts the advertised capabilities first (switch, router, WLAN access point), falling back to the platform model only when none are advertised. Unusable management addresses (`0.0.0.0`, loopback, link-local, multicast), IP phones, hosts and servers are never crawled.
- **Read-Only Execution & Paging:** Every SSH session enforces a read-only guard that rejects configuration writes, reloads, and destructive commands before transmission, and falls back to `terminal datadump` on Cisco Small Business switches.
- **Encrypted Credential Vault:** Store named device credential presets locally in an **AES-256-GCM** encrypted vault (`PBKDF2-SHA256`, `600,000` iterations) derived from a `12+` character master password. Vault keys are scrubbed from memory on lock and application exit. Enable **Vault failover** to automatically try saved presets when primary credentials fail.
- **Capture Archive:** Export raw collected transcripts directly via **Export Captures ZIP**.

---

<a id="what-to-capture"></a>

## What to capture

Open **Command Reference** from the sidebar (or **Required Commands** in the workspace) at any time to view and copy the exact read-only command sets used by the parser and live SSH collector:

| Target Family | Profile Role | Baseline Commands | Primary Telemetry Extracted |
| :--- | :--- | :---: | :--- |
| **Cisco Catalyst Switches** | Core, Distribution, Access | 11 (+ `terminal length 0`) | Stack inventory, power supply redundancy, transceiver PIDs/serials, VLAN SVIs, Port-Channels, CDP/LLDP neighbors, running-config |
| **Cisco Catalyst APs** | Standalone / CAPWAP APs | 3 | Device hostname, operational IP, MAC address, serial number, firmware version, wired interface |

```text
ACCESS-EAST#terminal length 0
ACCESS-EAST#show version
ACCESS-EAST#show inventory
ACCESS-EAST#show idprom backplane
ACCESS-EAST#show env power
ACCESS-EAST#show environment
ACCESS-EAST#show vlan brief
ACCESS-EAST#show ip interface brief
ACCESS-EAST#show interfaces status
ACCESS-EAST#show cdp neighbors detail
ACCESS-EAST#show lldp neighbors detail
ACCESS-EAST#show running-config
```

> [!IMPORTANT]
> Always retain standard command headers, device prompts (e.g., `ACCESS-EAST#`), and unmodified terminal output. Hidden metadata directories (`.capture`, `.git`, `node_modules`) and non-CLI files (`.json`, `.xml`, binaries) are skipped automatically during folder and ZIP scans.

---

<a id="tables-and-diagnostics"></a>

## Tables and Diagnostics

All 7 structured data tables feature unified left-aligned typography, resizable/sortable columns, and live search filtering, paired with an **Evidence log** tab:

| Tab | Key Columns & Operational Purpose |
| :--- | :--- |
| **Devices** | Location, Type, Hostname, Stack, Role, IP Address, Device Type, Model, Serial No., Firmware, Boot Mode, Ports, MAC Address, Gateway, PSUs |
| **Neighbor ports** | Hostname, Device IP, Port, Description, State, Mode, VLAN, Port-Ch, Media, Neighbor Host, Neighbor IP, Neighbor Port |
| **SFP inventory** | Location, Type, Hostname, Device IP, Interface, Description, Optic PID, Serial Number, In Use |
| **All ports** | Complete interface baseline including Access/Trunk/Routed mode, Voice VLAN, Speed, Duplex, Media, and Neighbor |
| **VLANs & Subnets** | VLAN ID, VLAN Name, SVI IP Address, Subnet Mask, SVI State, Gateway VIP (HSRP/VRRP), DHCP Helpers |
| **Port capacity** | Total, Up, Down, Admin Down, Err-Disabled, Access/Trunk/Routed counts, Total/Active SFPs, and Utilization % |
| **Port-Channels** | Bundle ID, Protocol (LACP/PAgP), Mode, VLANs, Member Ports, Count, Peer Hostname |
| **Evidence log** | Redacted per-file parse progress, reconciliation warnings, and live SSH capture logs |

### Port Utilization Metric

$$\text{Port Utilization} = \left( \frac{\text{Connected (Up) Ports}}{\text{Total Physical Ports}} \right) \times 100$$

### Handover Readiness & Secret Redaction

- **Automated Readiness Checks:** Flags single active power supplies, legacy `BUNDLE` boot mode, missing NTP servers or default gateways, unused optical transceivers, `err-disabled` interfaces, half-duplex links, unpruned all-VLAN trunks, and uncaptured neighbor switches.
- **Secret Redaction:** Passwords, Type 5/7/8/9 hashes, enable secrets, SNMP communities, SNMPv3 auth/priv passwords, TACACS/RADIUS and server keys, PSKs, `key=value` secrets, and private key blocks are redacted before findings or logs are displayed or exported. Descriptive text such as "password incorrect" stays readable.

---

<a id="topology-and-drawio-export"></a>

## Topology and Draw.io Export

Topology generation reconciles captured device identities, classifies network tiers, and exports hierarchical Draw.io diagrams. Layout and connector routing match Network Health Reporter, so the same captures produce the same diagram in both tools:

- **Automatic Role & Tier Classification:** Classifies `Core`, `Distribution`, `Access`, `Router`, `Firewall`, `AP`, `Phone`, `Server`, and `External` devices from model, platform, capability, and hostname evidence without inventing links or addresses.
- **Parent-Switch Leaf Attachment:** Attaches discovered APs (`AIR-`, `C91`, `CW91`, `Aironet`, `WLAN` capabilities) directly beneath their parent access switch.
- **Orthogonal Routing & Port-Channel Bundling:** Routes parallel links into non-overlapping lanes and collapses EtherChannel members into one labelled connector. Devices with similar names (for example `SW-01` and `SW_01`) stay separate, and links are drawn only from captured neighbour evidence.

---

<a id="deliverables"></a>

## Deliverables

| Deliverable | Format | Trigger | Primary Contents |
| :--- | :---: | :--- | :--- |
| **Complete Handover Workbook** | `.xlsx` | **Excel (.xlsx)** | 8 formatted worksheets with auto-filters and zebra styling |
| **Single-Table CSV** | `.csv` | **Export CSV** | Selected table (`Neighbor Ports`, `Devices`, `SFP Inventory`, `All Ports`, `VLANs & Subnets`, `Port Capacity`, `Port-Channels`) |
| **Network Topology** | `.drawio` | **Draw.io (.drawio)** | Interactive Draw.io topology diagram |
| **Complete Report Bundle** | `.zip` | **Report ZIP** | `Complete_Handover.xlsx`, all 8 CSV reports, and `Handover_Topology.drawio` |

### Excel Workbook Breakdown (`Complete_Handover.xlsx`)

| Worksheet Name | Operational Purpose |
| :--- | :--- |
| `Switch Details` | Hardware inventory, stack roles, serial numbers, firmware versions, boot mode, MACs, gateways, and PSU counts |
| `Port Mapping` | Uplinks and neighbor-connected interfaces with local/remote port and IP mappings |
| `SFP Inventory` | Optical transceiver PIDs, serial numbers, descriptions, and active `In Use` status |
| `Complete Port Config` | Full interface configuration baseline across all physical ports |
| `VLAN & Subnets` | L2 VLAN definitions, L3 SVI addressing, HSRP/VRRP VIPs, and DHCP helpers |
| `Port Capacity` | Per-switch physical port counts, operational states, mode breakdown, and utilization % |
| `Port-Channels` | EtherChannel bundles, LACP/PAgP protocols, member ports, and peer switches |
| `Health Audit` | Prioritized readiness findings and remediation guidance |

---

<a id="updates"></a>

## Updates and release history

A few seconds after startup the app checks the latest release of [LazyAutomatar/Switch-Handover-Generator](https://github.com/LazyAutomatar/Switch-Handover-Generator/releases). When a newer version exists, an **Update vX.Y.Z** button appears in the title bar. Click it, or open **About & System → Check for Updates**, to read the release notes and review the update.

On Windows, **Download & Install** fetches the installer from the official release only, checks its SHA-256 checksum, closes the app, installs silently and relaunches. On macOS and Linux, **Browse Releases** opens the downloads page. **About & System → Release Changelog & History** lists the installed release notes offline. Offline or air-gapped machines skip the check silently.

---

<a id="support-and-license"></a>

## Support and License

For a bug report, include the app version (shown in **About & System**), your operating system, the switch model and IOS/IOS-XE version, and the sanitized command output that was parsed incorrectly. Review captures for internal identifiers before posting. [Public issue tracker](https://github.com/LazyAutomatar/Switch-Handover-Generator/issues)

Designed and engineered by **Yash Nalawde**, independent developer. Switch Handover Generator is distributed as closed-source freeware for personal and commercial use under its [EULA](EULA.txt) and [License](LICENSE.md). Redistribution of unmodified binary packages requires the accompanying EULA and attribution.

> [!TIP]
> **Want to contribute or access the source code?** Connect with Yash on [LinkedIn](https://www.linkedin.com/in/yash-nalawde) or [GitHub](https://github.com/Majordean0303) to request repository access or collaborator authorization.
>
> **Support the project:** [Buy Me a Coffee](https://buymeacoffee.com/yashn0303)

[Releases & checksums](https://github.com/LazyAutomatar/Switch-Handover-Generator/releases) · [License agreement](EULA.txt) · [LinkedIn](https://www.linkedin.com/in/yash-nalawde) · [Buy Me a Coffee](https://buymeacoffee.com/yashn0303)

Cisco product names are trademarks of Cisco Systems, Inc. This independent project has no affiliation with Cisco. Network administrators are responsible for reviewing command sets against their change-control policies before running them on production equipment.
