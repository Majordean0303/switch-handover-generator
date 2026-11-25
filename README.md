# Switch Handover Generator

Parse Cisco Catalyst switch configurations, wireless AP operational logs, and read-only live SSH discovery sessions into client-ready handover deliverables. Reconcile multi-tier campus topologies, inspect unified port/VLAN/optic tables, and export presentation-grade Excel workbooks, CSVs, and interactive Draw.io (`.drawio`) diagrams.

[![Version](https://img.shields.io/badge/version-2.0.0-0078D4.svg)](CHANGELOG.md)
[![Platform](https://img.shields.io/badge/platform-Windows%20%7C%20macOS%20%7C%20Linux-555555.svg)](#download)
[![Runtime](https://img.shields.io/badge/.NET-10.0-512BD4.svg)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/badge/license-MIT-brightgreen.svg)](LICENSE.md)
[![Developer](https://img.shields.io/badge/developer-Yash%20Nalawde-blue.svg)](#support-and-license)

---

[Download](#download) · [Quickstart](#quickstart) · [Live SSH & Vault](#live-ssh-and-credential-vault) · [What to Capture](#what-to-capture) · [Tables & Diagnostics](#tables-and-diagnostics) · [Topology & Draw.io](#topology-and-drawio-export) · [Deliverables](#deliverables) · [CLI Reference](#headless-cli-reference) · [Changelog](CHANGELOG.md)

<!-- Hero Screenshot Placeholder: Main single-window workspace showing upper input bar, pill tabs, and bottom export bar -->
<!-- ![Switch Handover Generator main workspace](assets/screenshots/main-workspace.png) -->

<a id="changelog"></a>

> [!NOTE]
> **What's New in v2.0.0**
> - **Single-Window Pill UI:** Redesigned around a NetHealth-style title bar (`By Yash Nalawde`, UI zoom pill, **About & Updates**, and 3-way **System-default** theme toggle), an upper horizontal input card, 8 horizontally expanded pill tabs, and a bottom report export bar.
> - **Live SSH & Encrypted Credential Vault:** Bounded multi-hop CDP/LLDP discovery (`1–32` workers, `0–32` hops, max `512` devices) with CIDR/range target expansion and an **AES-256-GCM** (PBKDF2 600k iterations) Credential Vault supporting multi-credential failover.
> - **Multi-Threaded Parsing & Pop-Up Alerts:** Parallel file parsing (`256 MiB` per file / `2 GiB` total), automatic exclusion of `.capture`/metadata/JSON files, and modal pop-up alerts for missing inputs, runtime errors, and unmatched **Management VLANs**.
> - **Draw.io Topology & Bundled ZIP:** Replaced `.vsdx` output with interactive Draw.io (`.drawio`) topology export featuring automatic device role classification, parent-switch AP grouping, and Port-Channel bundling, and included `Handover_Topology.drawio` directly inside **Report ZIP**.
> - **In-App Auto-Updater:** Added **About & Updates** wired to the `LazyAutomatar/switch-handover-generator` GitHub release feed with SHA-256 verification.
> - [View complete changes in the Changelog](CHANGELOG.md)

---

<a id="download"></a>

## Download

Choose the package for your operating system. All packages are self-contained and bundle the .NET 10 runtime—no separate runtime installation is required.

| Platform | Architecture | Package | How to Start |
| :--- | :--- | :--- | :--- |
| **Windows** | x64 (User Installer) | `SwitchHandoverGenerator_UserSetup_v2.0.0.exe` | Run the per-user setup wizard (no admin rights required); launches from Start menu or Desktop shortcut. |
| **Windows** | x64 (Portable ZIP) | `SwitchHandoverGenerator-v2.0.0-win-x64.zip` | Extract the archive and run `SwitchHandover.Desktop.exe`. |
| **Windows** | x64 (Standalone) | `SwitchHandover.Desktop.exe` | Launch directly from Explorer or command line. |
| **Linux** | x64 | Single-File Binary | Run `chmod +x SwitchHandover.Desktop && ./SwitchHandover.Desktop`. |
| **macOS** | ARM64 (Apple Silicon) | Standalone Application | Extract and execute `./SwitchHandover.Desktop`. |

[View all available release packages and checksums](https://github.com/LazyAutomatar/switch-handover-generator/releases)

> [!TIP]
> - **Appearance & Scaling:** Click the theme pill in the title bar to cycle **System Default → Dark Mode → Light Mode**. Use <kbd>Ctrl</kbd> + <kbd>+</kbd> / <kbd>-</kbd> (or the title bar zoom pill) for high-DPI scaling, and <kbd>Ctrl</kbd> + <kbd>0</kbd> to reset.
> - **Non-Admin Installation:** The Windows User Setup installer installs into `%LOCALAPPDATA%\Programs\SwitchHandoverGenerator` without UAC elevation prompts.
> - **About & Updates:** Click **About** in the title bar to view build metadata, release history, and check for updates against `LazyAutomatar/switch-handover-generator`.

---

<a id="quickstart"></a>

## Quickstart

```
  ┌──────────────────┐      ┌──────────────────┐      ┌──────────────────┐      ┌──────────────────┐
  │  1. Ingestion    │ ───► │  2. Parallel     │ ───► │  3. Reconcile &  │ ───► │  4. Deliverables │
  │  Logs, ZIPs, SSH │      │  Parsing Engine  │      │  Topology Layout │      │  XLSX, CSV, ZIP  │
  └──────────────────┘      └──────────────────┘      └──────────────────┘      └──────────────────┘
```

1. **Configure Site & Inputs:**
   - In the upper horizontal card, enter **Location name** (required), select **Location type** (`Branch`, `DC`, `DR`, or `Vendor`), and optionally specify **Mgmt VLAN** (`1–4094`).
   - Toggle **SFP inventory** and **All ports** as needed, then click **Files / ZIP**, **Folder** (replaces current selection), or drag-and-drop capture logs/archives anywhere onto the window.
2. **Run Analysis:**
   - Click **Analyze captures**. The multi-threaded parser processes all eligible captures while reporting per-file progress and honoring **Cancel** mid-file.
   - If a specified **Mgmt VLAN** is not found in the analyzed switch VLAN tables (or no devices are recognized), a pop-up alert notifies you immediately.
3. **Inspect Unified Tables:**
   - Switch across the **8 pill tabs**: **Devices**, **Neighbor ports**, **SFP inventory**, **All ports**, **VLANs & Subnets**, **Port capacity**, **Port-Channels**, and **Evidence log**.
   - Use **Filter tables...** in the top card to filter rows across all tables in real time.
4. **Export Handover Deliverables:**
   - Use the bottom export bar to generate **Excel (.xlsx)**, a single-table **Export CSV** (via the capitalized table selector), **Report ZIP** (Excel + CSVs + `.drawio`), or standalone **Draw.io (.drawio)**.

<!-- Screenshot Placeholder: Upper horizontal input bar and unified pill-tab DataGrid -->
<!-- ![Upper input card and pill tabs](assets/screenshots/tables-view.png) -->

---

<a id="live-ssh-and-credential-vault"></a>

## Live SSH and Credential Vault

Click **Live SSH & Vault** in the upper card to open the centered discovery modal:

- **Target Expansion:** Enter individual IPs, CIDR subnets (`/20`–`/32`), short/full IPv4 ranges (e.g. `192.168.1.10-50`), or import a `.txt`/`.csv` IP list. Comment lines (`#`, `!`, `//`) are automatically ignored.
- **Bounded Multi-Hop Discovery:** Configure **Parallel workers** (`1–32`), **Max hops** (`0–32`), **Traverse CDP/LLDP**, **Include APs**, and optional **Subnet limit** filtering (capped at `512` devices).
- **Encrypted Credential Vault:** Store named device credential presets locally using **AES-256-GCM** authenticated encryption with **PBKDF2-SHA256** (600,000 iterations) derived from a 12+ character master password. Enable **Vault failover** to automatically try saved vault profiles if primary credentials fail.
- **Capture Archive:** Export raw collected transcripts directly via **Export Captures ZIP**.

<!-- Screenshot Placeholder: Centered Live SSH Discovery & Encrypted Credential Vault modal -->
<!-- ![Live SSH Discovery and Credential Vault modal](assets/screenshots/live-ssh-vault.png) -->

---

<a id="what-to-capture"></a>

## What to capture

Click **Required Commands** in the upper card at any time to view and copy the exact read-only command sets used by the parser and live SSH collector:

| Target Family | Profile Role | Baseline Commands | Primary Telemetry Extracted |
| :--- | :--- | :---: | :--- |
| **Cisco Catalyst Switches** | Core, Distribution, Access | 11 (+ `terminal length 0`) | Stack inventory, power supply redundancy, transceiver PIDs/serials, VLAN SVIs, Port-Channels, CDP/LLDP neighbors, running-config |
| **Cisco Catalyst APs** | Standalone / CAPWAP APs | 3 | Device hostname, operational IP, MAC address, serial number, firmware version, wired interface |

```text
terminal length 0
show version
show inventory
show idprom backplane
show env power
show environment
show vlan brief
show ip interface brief
show interfaces status
show cdp neighbors detail
show lldp neighbors detail
show running-config
```

> [!IMPORTANT]
> Always retain standard command headers, prompts (e.g. `SWITCH#`), and unmodified terminal output. Hidden metadata folders (`.capture`, `.git`, `node_modules`) and non-CLI files (`.json`, `.xml`, binaries) are automatically skipped during folder/ZIP scans.

---

<a id="tables-and-diagnostics"></a>

## Tables and Diagnostics

All 7 structured data tables use unified left-aligned typography, resizable/sortable columns, and live search filtering, paired with an **Evidence log** tab:

| Tab | Key Columns & Purpose |
| :--- | :--- |
| **Devices** | Location, Type, Hostname, Stack, Role, IP Address, Device Type, Model, Serial No., Firmware, Boot Mode, Ports, MAC Address, Gateway, PSUs |
| **Neighbor ports** | Hostname, Device IP, Port, Description, State, Mode, VLAN, Port-Ch, Media, Neighbor Host, Neighbor IP, Neighbor Port |
| **SFP inventory** | Location, Type, Hostname, Device IP, Interface, Description, Optic PID, Serial Number, In Use |
| **All ports** | Complete interface baseline including Access/Trunk/Routed mode, Voice VLAN, Speed, Duplex, Media, and Neighbor |
| **VLANs & Subnets** | VLAN ID, VLAN Name, SVI IP Address, Subnet Mask, SVI State, Gateway VIP (HSRP/VRRP), DHCP Helpers |
| **Port capacity** | Total, Up, Down, Admin Down, Err-Disabled, Access/Trunk/Routed counts, Total/Active SFPs, and Utilization % |
| **Port-Channels** | Bundle ID, Protocol (LACP/PAgP), Mode, VLANs, Member Ports, Count, Peer Hostname |
| **Evidence log** | Per-file parse progress, reconciliation warnings, and live SSH capture logs |

### Port Utilization Metric

$$\text{Port Utilization} = \left( \frac{\text{Connected (Up) Ports}}{\text{Total Physical Ports}} \right) \times 100$$

---

<a id="topology-and-drawio-export"></a>

## Topology and Draw.io Export

Topology generation automatically reconciles device identities, classifies network tiers, and exports clean hierarchical Draw.io diagrams:

- **Automatic Role & Tier Classification:** Classifies `Core`, `Distribution`, `Access`, `Router`, `Firewall`, `AP`, `Phone`, `Server`, and `External` devices from model, platform, capability, and hostname patterns.
- **Parent-Switch Leaf Attachment:** Automatically attaches discovered APs (`AIR-`, `C91`, `CW91`, `Catalyst Wireless`, `Aironet`, `WLAN` capabilities) directly beneath their parent access switch.
- **Orthogonal Routing & Port-Channel Bundling:** Routes parallel links into distinct lanes, bundles EtherChannels with capsule metadata, and exports clean `.drawio` XML with zero swimlane sectioning boxes.

<!-- Screenshot Placeholder: Exported Draw.io topology diagram opened in diagrams.net -->
<!-- ![Exported Draw.io topology diagram](assets/screenshots/drawio-topology.png) -->

---

<a id="deliverables"></a>

## Deliverables

| Deliverable | Format | Trigger | Primary Contents |
| :--- | :--- | :--- | :--- |
| **Complete Handover Workbook** | `.xlsx` | **Excel (.xlsx)** | Formatted multi-sheet workbook with auto-filters and zebra styling |
| **Single-Table CSV** | `.csv` | **Export CSV** | Selected table (`Neighbor Ports`, `Devices`, `SFP Inventory`, `All Ports`, `VLANs & Subnets`, `Port Capacity`, `Port-Channels`) |
| **Network Topology** | `.drawio` | **Draw.io (.drawio)** | Interactive Draw.io topology diagram |
| **Complete Report Bundle** | `.zip` | **Report ZIP** | `Complete_Handover.xlsx`, all CSV reports, and `Handover_Topology.drawio` |

---

<a id="headless-cli-reference"></a>

## Headless CLI Reference

Automate offline handover generation in CI/CD pipelines or batch scripts using `SwitchHandover.Cli`:

```bash
SwitchHandover.Cli --input "./captures" --location "HQ-Campus" --location-type Branch --mgmt-vlan 10 --excel "./out/Handover.xlsx" --drawio "./out/Topology.drawio" --bundle "./out/Handover_Reports.zip"
```

### Supported Arguments

| Flag | Description |
| :--- | :--- |
| `--input <path>` | Path to capture file, `.zip` archive, or directory (repeatable) |
| `--location <name>` | Required site/location name |
| `--location-type <type>` | `Branch` (default), `DC`, `DR`, or `Vendor` |
| `--mgmt-vlan <id>` | Optional management VLAN ID for SVI IP lookup |
| `--excel <path>` | Export handover Excel workbook (`.xlsx`) |
| `--excel-full <path>` | Export full 8-sheet Excel workbook (`.xlsx`) |
| `--csv <path>` | Export a single CSV table |
| `--csv-kind <kind>` | `ports` (default), `switches`, `sfp`, `allports`, `vlans`, `capacity`, `portchannels` |
| `--drawio <path>` | Export Draw.io topology diagram (`.drawio`) |
| `--bundle <path>` | Export complete Report ZIP (`.xlsx` + CSVs + `.drawio`) |
| `--no-sfp` / `--no-all-ports` | Omit SFP inventory or complete port config parsing |

---

<a id="support-and-license"></a>

## Support and License

- **Developer:** Yash Nalawde
- **Repository & Releases:** [github.com/LazyAutomatar/switch-handover-generator](https://github.com/LazyAutomatar/switch-handover-generator)
- **License:** Distributed under the [MIT License](LICENSE.md).
