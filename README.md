<img src="assets/logo.png" alt="Switch Handover Generator" width="80">

# Switch Handover Generator

Parse Cisco Catalyst switch configurations, wireless AP operational logs, and read-only live SSH discovery sessions into client-ready handover deliverables. Reconcile multi-tier campus topologies, inspect unified port/VLAN/optic tables, and export presentation-grade Excel workbooks, PDF reports, CSVs, and interactive Draw.io (`.drawio`) diagrams.

[![Version](https://img.shields.io/badge/version-2.3.1-0078D4.svg)](CHANGELOG.md)
[![Platform](https://img.shields.io/badge/platform-Windows%20%7C%20Linux-555555.svg)](#download)
[![Runtime](https://img.shields.io/badge/.NET-10.0-512BD4.svg)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/badge/license-Freeware%20EULA-brightgreen.svg)](EULA.txt)
[![Developer](https://img.shields.io/badge/developer-Yash%20Nalawde-blue.svg)](#support-and-license)

---

[Download](#download) · [Feature Guide](#feature-guide) · [Quickstart](#quickstart) · [Live SSH & Vault](#live-ssh-and-credential-vault) · [What to Capture](#what-to-capture) · [Tables & Diagnostics](#tables-and-diagnostics) · [Topology & Draw.io](#topology-and-drawio-export) · [Deliverables](#deliverables) · [Updates](#updates) · [Support](#support-and-license) · [Changelog](CHANGELOG.md)

<a id="screenshots"></a>

![Handover Workspace in Dark mode with site inputs, the workspace tabs, the Devices table for five synthetic switches, and the export bar](assets/screenshots/workspace-dark.png)

*Handover Workspace in v2.3.1 with five synthetic Catalyst captures (invented data). The top card holds site details and capture sources, the tabs show the parsed tables, and the bottom bar exports the deliverables.*

<a id="changelog"></a>

> [!NOTE]
> **What's New in v2.3.1** (25 December 2026)
> - **First page of the PDF:** It now shows the site in figures (switches, connected ports, VLANs, critical findings and warnings) and lists the switches beside the contents.
> - **Excel cover sheet:** The `Cover` sheet has the same order and the same figures.
> - **Two crashes repaired:** Opening the list of selected sources, and saving or unlocking credential presets in the vault, no longer close the app.
> - **Updates on Linux:** **Download & install update** now works on Linux too.
> - **Port Capacity and Readiness:** Both cover every port, also when **All ports** is off.
>
> **New in v2.3.0**
> - **Topology tab:** The diagram shows device cards, coloured cables and port labels. Zoom with the mouse wheel, drag the background to look around, press **Fit** to see everything, and click a device or cable to highlight it.
> - **PDF report:** The new **PDF** button saves a report to read or print, with the topology diagram and the tables.
> - **Report branding:** Add your organization, engineer name and logo in **Settings**. They appear on the PDF and on a cover sheet in the Excel workbook. The saved evidence log starts with the names.
> - **Draw.io:** Stray terminal characters no longer make the file unreadable, and the cable colours are easier to tell apart.
> - **Reading captures:** UTF-16 text files are read. The diagram keeps port names of other makers and removes serial numbers behind device names.
>
> **New in v2.2.2**
> - **Linux window:** The title bar is part of the app, with its own minimize, maximize and close buttons.
> - **Linux icon:** The app's icon appears in the dock and menu right after installing.
> - **Command Reference:** The command boxes fit their text.
>
> **New in v2.2.1**
> - **New logo** in the window, menu entry and installer.
> - **New terms:** [EULA.txt](EULA.txt) has a section about parts made by others and Microsoft .NET. The app stays free, also for commercial use.
> - **Downloads:** Every package contains the terms. The program is no longer offered as a separate `.exe`; use the installer or the ZIP.
>
> **New in v2.2.0**
> - **See what happened to every file:** The new **Sources & log** tab gives each capture a status and reason, and one bad file no longer stops the analysis.
> - **Readiness and Topology tabs:** Read the findings critical first, and preview and arrange the diagram before you export it.
> - **Live capture results:** A result per device, a Cancel button, a dated folder for each run, and keyboard-interactive SSH login.
> - **Linux installer:** `./install.sh` installs and updates without root.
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
| Inspect hardware, ports, VLANs, and SFPs | **Handover Workspace → Devices through Sources & log tabs** | [10 tabs, search filter, and readiness checks](#tables-and-diagnostics) |
| Export handover workbooks or diagrams | **Handover Workspace → Export Reports bar** | [Excel, PDF, CSV, Report ZIP, and Draw.io formats](#deliverables) |
| Switch theme, scale, or redaction defaults | **Sidebar → Settings** | [Theme and display scaling](#settings-and-display) |
| Put your organization and logo on reports | **Sidebar → Settings → Report Branding** | [Settings and display](#settings-and-display) |
| Check release notes or install updates | **Sidebar → About & System** | [Release history and verified updates](#updates) |

---

<a id="download"></a>

## Download

Choose the package for your operating system. All packages are self-contained and bundle the .NET 10 runtime—no separate runtime installation is required.

| Platform | Architecture | Package | How to Start |
| :--- | :--- | :--- | :--- |
| **Windows** | x64 (Installer) | `SwitchHandoverGenerator_Setup_v2.3.1.exe` | Run the per-user setup wizard (no admin rights required); launches from the Start menu, or from a desktop shortcut if you tick that option. |
| **Windows** | x64 (Portable ZIP) | `SwitchHandoverGenerator-win-x64.zip` | Extract the archive and run `SwitchHandover.Desktop.exe`. |
| **Linux** | x64 | `SwitchHandoverGenerator-linux-x64.tar.gz` | Extract and run `./install.sh`, or run `./SwitchHandover.Desktop` without installing. |
| **Linux** | ARM64 | `SwitchHandoverGenerator-linux-arm64.tar.gz` | Same steps as x64. Built, but not yet started on a real ARM64 machine. |

By downloading or using Switch Handover Generator you agree to its [terms](EULA.txt). Licences of the parts made by others are in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

There is no macOS download.

[View all available release packages and checksums](https://github.com/LazyAutomatar/Switch-Handover-Generator/releases)

### Install on Linux

1. Download `SwitchHandoverGenerator-linux-x64.tar.gz` from the releases page. On ARM64, take `SwitchHandoverGenerator-linux-arm64.tar.gz` and use `arm64` in place of `x64` below.
2. Extract the archive and run the installer (no `sudo` required):
   ```bash
   tar -xzf SwitchHandoverGenerator-linux-x64.tar.gz
   cd SwitchHandoverGenerator-linux-x64
   ./install.sh
   ```
3. Start the app by running `switchhandover` (or `~/.local/bin/switchhandover` if `~/.local/bin` is not in your `PATH`), or launch **Switch Handover Generator** from your applications menu.
4. To update, use the **Update** button in the app (from version 2.3.1 on), or extract the newer archive and run `./install.sh` again; your saved settings, captures, and credentials remain untouched.
5. To uninstall without removing your saved data, run `~/.local/share/switch-handover-generator/uninstall.sh` (or `./uninstall.sh` from the extracted folder).

### System requirements

| Item | Requirement |
| :--- | :--- |
| Operating system | Windows 10 or 11 (x64), or a current 64-bit Linux desktop (x64 or ARM64) |
| Runtime | None. Every package is self-contained. |
| Disk and memory | About 250 MB free disk space and 4 GB RAM. Large multi-site captures benefit from 8 GB. |
| Network (live mode only) | SSH (TCP 22) reach to the switches, and a read-only account that can run `show` commands in privileged EXEC |
| Display | 1280 x 720 or larger. The interface scales automatically at 125%, 150% and 175% Windows display settings. |

> [!TIP]
> - **Non-admin Windows install:** The setup wizard installs into `%LOCALAPPDATA%\Programs\SwitchHandoverGenerator` without a UAC prompt.
> - **Unsigned Windows files:** The Windows files of this version are not code-signed, so Windows shows an "unknown publisher" or SmartScreen notice. Before you run the installer, compare `Get-FileHash .\SwitchHandoverGenerator_Setup_v2.3.1.exe -Algorithm SHA256` with the `sha256` value in the release's `update_manifest.json`. The `packages` list in that file holds the hashes of the ZIP and the Linux packages.
> - **Silent install:** `SwitchHandoverGenerator_Setup_v2.3.1.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART` installs without prompts for scripted roll-outs.

<a id="settings-and-display"></a>

### Settings and display

Open **Settings** at the bottom of the sidebar to choose **System Default**, **Dark Mode** (the default) or **Light Mode**, and a display scale. **Auto** picks 100%, 85% or 75% from your Windows display scaling; presets run from 75% to 125%. The title-bar theme button switches between Dark and Light, and <kbd>Ctrl</kbd>+<kbd>+</kbd>, <kbd>Ctrl</kbd>+<kbd>-</kbd> and <kbd>Ctrl</kbd>+<kbd>0</kbd> zoom in, zoom out and return to Auto. Settings also holds the handover defaults (location type, SFP and all-ports sheets, vault failover) and the log redaction switch. Theme, scale, these defaults and the live capture options (CDP/LLDP traversal, APs, workers, hops) are remembered for the next start.

**Report Branding** in Settings takes an organization, an engineer name and a logo (PNG, JPEG, BMP or WebP). All three are optional. When one is filled in, it appears on the first page of the PDF, the Excel workbook starts with a `Cover` sheet, and the saved evidence log starts with the names. CSV and Draw.io files stay as they are. The names and a small copy of the logo are kept in the settings file on your computer.

<details>
<summary><b>Screenshots: pages in Dark and Light mode, Readiness and Topology tabs, PDF report</b></summary>

| Page | Dark | Light |
| :--- | :---: | :---: |
| Handover Workspace | ![Handover Workspace with the Devices table, Dark](assets/screenshots/workspace-dark.png) | ![Handover Workspace with the Devices table, Light](assets/screenshots/workspace-light.png) |
| Live SSH & Vault | ![Live SSH page with seed targets and capture options beside the new-vault form, Dark](assets/screenshots/live-ssh-dark.png) | ![Live SSH page with seed targets and capture options beside the new-vault form, Light](assets/screenshots/live-ssh-light.png) |
| Settings | ![Settings with theme, display scaling, handover defaults and report branding, Dark](assets/screenshots/settings-dark.png) | ![Settings with theme, display scaling, handover defaults and report branding, Light](assets/screenshots/settings-light.png) |
| About & System | ![About and System showing version 2.3.1 and developer details, Dark](assets/screenshots/about-dark.png) | ![About and System showing version 2.3.1 and developer details, Light](assets/screenshots/about-light.png) |
| Readiness tab | ![Readiness tab listing warnings before information findings, each with a recommendation, Dark](assets/screenshots/workspace-readiness-dark.png) | |
| Topology tab | ![Topology tab with a core switch, four access switches and two access points on cards joined by coloured cables, Dark](assets/screenshots/workspace-topology-dark.png) | |
| First page of the PDF report | ![First page of a PDF report with title, logo, the site in figures, contents and switches](assets/screenshots/pdf-first-page.png) | |

All screenshots use synthetic captures with documentation and private example addresses. The names and the logo in the PDF are invented.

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
   - Toggle **SFP inventory** and **All ports** as needed, then click **Files / ZIP** or **Folder**, or drag and drop captures onto the window. Each adds to the selection; the source list removes single items and flags missing paths, and **Clear** empties it.
2. **Run Analysis:**
   - Click **Analyze captures**. The parallel parser processes eligible captures (up to `1,000` files, `256 MiB` per file and `2 GiB` total; inside a ZIP, `128 MiB` per file and `512 MiB` per archive) while reporting progress and honoring **Cancel** mid-run.
   - A file that cannot be used does not stop the run. **Sources & log** lists it with the reason.
   - If a specified **Mgmt VLAN** is not present in the analyzed switch VLAN tables or no devices are recognized, a pop-up alert notifies you immediately.
3. **Inspect Unified Tables:**
   - Switch across the **10 tabs**: **Devices**, **Neighbors**, **SFPs**, **All ports**, **VLANs**, **Capacity**, **Port-Channels**, **Readiness**, **Topology**, and **Sources & log**.
   - Use **Filter tables...** in the top card to filter the rows of the device, port, SFP, VLAN, capacity, Port-Channel and readiness tables.
4. **Export Handover Deliverables:**
   - Use the **Export Reports** bar at the bottom to generate **Excel**, a **PDF** report, a single-table **Export CSV**, **Report ZIP** (Excel + 8 CSVs + `.drawio`), or standalone **Draw.io**.

---

<a id="live-ssh-and-credential-vault"></a>

## Live SSH and Credential Vault

Open **Live SSH & Vault** from the sidebar (or the **Live SSH & Vault** button in the workspace). When a live run finishes, the app analyses the new captures. It returns to the workspace if every device was captured; otherwise it stays on this page and lists each device as **Captured**, **Login failed**, **Unreachable** or **Failed** with the reason. **Cancel** stops a run.

- **Target Expansion:** Enter individual IPv4 addresses, CIDR subnets (`/20`–`/32`), short or full IPv4 ranges (e.g., `192.168.1.10-50` or `192.168.1.10-192.168.1.50`), or import a `.txt`/`.csv` IP list. Comment lines (`#`, `!`, `//`) are automatically ignored. Typos and subnets larger than `/20` are listed with a reason, and the run does not start until they are fixed.
- **Bounded Multi-Hop Discovery:** Configure **Parallel workers** (`1–32`), **Max hops** (`0–32`), **Traverse CDP/LLDP**, **Include APs**, and optional **Subnet limit** filtering (capped at `512` devices). Discovery reads both CDP and LLDP neighbour details and trusts the advertised capabilities first (switch, router, WLAN access point), falling back to the platform model only when none are advertised. Unusable management addresses (`0.0.0.0`, loopback, link-local, multicast), IP phones, hosts and servers are never crawled.
- **SSH Login:** Password and keyboard-interactive logins are both answered. With several credentials, the one that last worked is tried first.
- **Read-Only Execution & Paging:** Every SSH session enforces a read-only guard that rejects configuration writes, reloads, and destructive commands before transmission, and falls back to `terminal datadump` on Cisco Small Business switches.
- **Encrypted Credential Vault:** Store named device credential presets locally in an **AES-256-GCM** encrypted vault (`PBKDF2-SHA256`, `600,000` iterations) derived from a `12+` character master password. Vault keys are scrubbed from memory on lock and application exit. Enable **Vault failover** to automatically try saved presets when primary credentials fail.
- **Capture Archive:** Each run saves into its own dated folder unless you pick one. Export the raw transcripts with **Export Captures ZIP**.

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

The table tabs have resizable, sortable columns. The search box filters all of them except **Sources & log**.

| Tab | Key Columns & Operational Purpose |
| :--- | :--- |
| **Devices** | Location, Type, Hostname, Stack, Role, IP Address, Device Type, Model, Serial No., Firmware, Boot, Ports, MAC Address, Gateway, PSUs |
| **Neighbors** | Hostname, Device IP, Port, Description, State, Mode, VLAN, Port-Ch, Media, Neighbor Host, Neighbor IP, Neighbor Port |
| **SFPs** | Location, Type, Hostname, Device IP, Interface, Description, Optic PID, Serial Number, In Use |
| **All ports** | Complete interface baseline including Access/Trunk/Routed mode, Voice VLAN, Speed, Duplex, Media, and Neighbor |
| **VLANs** | VLAN ID, VLAN Name, SVI IP Address, Subnet Mask, SVI State, Gateway VIP (HSRP/VRRP), DHCP Helpers |
| **Capacity** | Total, Up, Down, Admin Down, Err-Disabled, Access/Trunk/Routed counts, Total/Active SFPs, and Utilization % |
| **Port-Channels** | Bundle ID, Protocol (LACP/PAgP), Mode, VLANs, Member Ports, Count, Peer Hostname |
| **Readiness** | Severity, Category, Hostname, Device IP, Target, Finding, Recommendation; critical first |
| **Topology** | Diagram preview: move devices, mouse-wheel zoom, **Fit**, highlight a device or cable, **Reset layout** |
| **Sources & log** | Status, File, Selected as, Hostname and Detail for each capture file, and the redacted evidence log with **Copy** and **Save** (the saved file starts with your [branding](#settings-and-display) names, if set) |

### Port Utilization Metric

$$\text{Port Utilization} = \left( \frac{\text{Connected (Up) Ports}}{\text{Total Physical Ports}} \right) \times 100$$

### Handover Readiness & Secret Redaction

- **Automated Readiness Checks:** Flags single active power supplies, legacy `BUNDLE` boot mode, missing NTP servers or default gateways, unused optical transceivers, `err-disabled` interfaces, half-duplex links, unpruned all-VLAN trunks, and neighbors with no capture of their own.
- **Secret Redaction:** Passwords, Type 5/7/8/9 hashes, enable secrets, SNMP communities, SNMPv3 auth/priv passwords, TACACS/RADIUS and server keys, PSKs, `key=value` secrets, and private key blocks are redacted before findings or logs are displayed or exported. Descriptive text such as "password incorrect" stays readable.

---

<a id="topology-and-drawio-export"></a>

## Topology and Draw.io Export

Topology generation reconciles captured device identities, classifies network tiers, and exports hierarchical Draw.io diagrams. The topology code comes from Visio Creator. The **Topology** tab is a preview for arranging the diagram: devices can be moved, but not added, edited or deleted. Devices you move on the **Topology** tab keep their new place in the Draw.io export:

- **Automatic Role & Tier Classification:** Classifies `Core`, `Distribution`, `Access`, `Router`, `Firewall`, `AP`, `Phone`, `Server`, and `External` devices from model, platform, capability, and hostname evidence without inventing links or addresses.
- **Parent-Switch Leaf Attachment:** Attaches discovered APs (`AIR-`, `C91`, `CW91`, `Aironet`, `WLAN` capabilities) directly beneath their parent access switch.
- **Orthogonal Routing & Port-Channel Bundling:** Routes parallel links into non-overlapping lanes and collapses EtherChannel members into one labelled connector. Devices with similar names (for example `SW-01` and `SW_01`) stay separate, and links are drawn only from captured neighbour evidence.

---

<a id="deliverables"></a>

## Deliverables

| Deliverable | Format | Trigger | Primary Contents |
| :--- | :---: | :--- | :--- |
| **Complete Handover Workbook** | `.xlsx` | **Excel** | Up to 8 formatted worksheets, plus a cover with your [branding](#settings-and-display), with auto-filters and zebra styling; optional sheets with no rows are left out |
| **PDF Report** | `.pdf` | **PDF** | A4 landscape report: a first page with the site in figures, linked contents and the switches, then topology diagram, health audit, switches, port capacity, port mapping, port-channels, VLANs and SFPs. A large site gets a larger diagram page. The complete port configuration is only in Excel and CSV |
| **Single-Table CSV** | `.csv` | **Export CSV** | Selected table (`Neighbor Ports`, `Devices`, `SFP Inventory`, `All Ports`, `VLANs & Subnets`, `Port Capacity`, `Port-Channels`, `Readiness Audit`) |
| **Network Topology** | `.drawio` | **Draw.io** | Interactive Draw.io topology diagram |
| **Complete Report Bundle** | `.zip` | **Report ZIP** | `Complete_Handover.xlsx`, all 8 CSV reports, and `Handover_Topology.drawio` |

### Excel Workbook Breakdown (`Complete_Handover.xlsx`)

| Worksheet Name | Operational Purpose |
| :--- | :--- |
| `Cover` | Only with report branding: title, location, logo, date, organization and engineer, the site in figures, a linked list of the sheets and the first switches |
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

On Windows and Linux, **Download & install update** fetches the package from the official release only, checks its SHA-256 checksum, installs it and starts the app again. On Linux this needs a copy installed with `./install.sh`; a copy that runs from an extracted folder points to the release page instead. If the installation fails, the old version stays. **About & System → Release Changelog & History** lists the installed release notes offline. Offline or air-gapped machines skip the check silently.

---

<a id="support-and-license"></a>

## Support and License

For a bug report, include the app version (shown in **About & System**), your operating system, the switch model and IOS/IOS-XE version, and the sanitized command output that was parsed incorrectly. Review captures for internal identifiers before posting. [Public issue tracker](https://github.com/LazyAutomatar/Switch-Handover-Generator/issues)

Designed and engineered by **Yash Nalawde**, independent developer. Switch Handover Generator is distributed as closed-source freeware for personal and commercial use under its [EULA](EULA.txt) and [License](LICENSE.md). Redistribution of unmodified binary packages requires the accompanying EULA and attribution.

> [!TIP]
> **Want to contribute or access the source code?** Connect with Yash on [LinkedIn](https://www.linkedin.com/in/yash-nalawde) or [GitHub](https://github.com/Majordean0303) to request repository access or collaborator authorization.
>
> **Support the project:** [Buy Me a Coffee](https://buymeacoffee.com/yashn0303)

[Releases & checksums](https://github.com/LazyAutomatar/Switch-Handover-Generator/releases) · [License agreement](EULA.txt) · [Third-party notices](THIRD-PARTY-NOTICES.txt) · [LinkedIn](https://www.linkedin.com/in/yash-nalawde) · [Buy Me a Coffee](https://buymeacoffee.com/yashn0303)

Cisco product names are trademarks of Cisco Systems, Inc. This independent project has no affiliation with Cisco. Network administrators are responsible for reviewing command sets against their change-control policies before running them on production equipment.
