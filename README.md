# Switch Handover Generator

Parse Cisco Catalyst switch configurations, wireless AP operational logs, and live network discovery sessions into client-ready technical deliverables. Audit infrastructure health, verify interface evidence, trace multi-tier physical connections, and export presentation-grade Excel workbooks and interactive Draw.io (`.drawio`) topology diagrams.

[![Version](https://img.shields.io/badge/version-2.0.0-0078D4.svg)](CHANGELOG.md)
[![Platform](https://img.shields.io/badge/platform-Windows%20%7C%20macOS%20%7C%20Linux-555555.svg)](#download)
[![Runtime](https://img.shields.io/badge/.NET-10.0-512BD4.svg)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/badge/license-MIT-brightgreen.svg)](LICENSE.md)
[![Developer](https://img.shields.io/badge/developer-Yash%20Nalawde-blue.svg)](#support-and-license)

---

[Download](#download) · [Quickstart](#quickstart) · [Commands](#what-to-capture) · [Diagnostics](#diagnostics-and-scoring) · [Deliverables](#deliverables) · [CLI Usage](#headless-cli-reference) · [Changelog](CHANGELOG.md)

<a id="changelog"></a>

> [!NOTE]
> **What's New in v2.0.0**
> - **Four New Handover Intelligence Engines:** Added Layer-3 SVI Subnet Schedules, Port Capacity Utilization Matrices, Port-Channel (LACP) Summaries, and Automated Infrastructure Health Audits.
> - **Complete 8-Sheet Excel & Granular CSVs:** Enhanced workbook generation with left-aligned tables, zebra striping, and auto-filters across all sheets.
> - **Refined Table Alignment:** DataGrid column headers and cells now use structured left alignment, user-resizable columns, and unified gridlines.
> - **ZIP Archive Ingestion & One-Click Bundles:** Drag-and-drop support for `.zip` archives with decompression safety limits and instant report bundling.
> - [View complete changes in the Changelog](CHANGELOG.md)

---

<a id="download"></a>

## Download

Standalone single-file executables are self-contained and do not require a pre-installed .NET runtime.

| Platform | Architecture | Package Type | How to Start |
| :--- | :--- | :--- | :--- |
| **Windows** | x64 (User Installer) | `SwitchHandoverGenerator_UserSetup_v2.0.0.exe` | Run installer (per-user, no administrator rights required). |
| **Windows** | x64 (Portable Zip) | `SwitchHandoverGenerator-v2.0.0-win-x64.zip` | Extract archive and run `SwitchHandover.Desktop.exe`. |
| **Windows** | x64 (Standalone) | `SwitchHandover.Desktop.exe` | Launch directly from Explorer or command line. |
| **Linux** | x64 | Single-File Binary | Run `chmod +x SwitchHandover.Desktop && ./SwitchHandover.Desktop`. |
| **macOS** | ARM64 (Apple Silicon) | Standalone Application | Extract and execute `./SwitchHandover.Desktop`. |

> [!TIP]
> - **Non-Admin Installation:** The Windows User Setup installer installs into `%LOCALAPPDATA%\Programs\SwitchHandoverGenerator` without triggering UAC administrator elevation prompts.
> - **Display Scaling:** Press <kbd>Ctrl</kbd> + <kbd>+</kbd> or <kbd>Ctrl</kbd> + <kbd>-</kbd> to scale the interface, or <kbd>Ctrl</kbd> + <kbd>0</kbd> to reset.
> - **Theme Synchronization:** Use the **Theme** button in the top toolbar to switch between Dark and Light modes.

---

<a id="quickstart"></a>

## Quickstart

```
  ┌──────────────────┐      ┌──────────────────┐      ┌──────────────────┐
  │  1. Ingestion    │ ───► │  2. Analysis     │ ───► │  3. Deliverable  │
  │  Logs, ZIPs, SSH │      │  Rules & Audits  │      │  XLSX, VSDX, ZIP │
  └──────────────────┘      └──────────────────┘      └──────────────────┘
```

1. **Ingest Evidence:** Drag and drop PuTTY/SecureCRT text logs, a folder of configuration files, or a `.zip` backup into the source input box.
2. **Execute Analysis:** Set the Site name (e.g., `HQ-DataCenter`) and click **Analyze captures**. The engine parses inventories, links, VLANs, and hardware optics.
3. **Inspect Diagnostics:** Navigate across the 8 data tables (**Devices**, **Neighbor ports**, **SFP inventory**, **Complete port config**, **VLANs & Subnets**, **Port capacity**, **Port-Channels**, **Health audit**) or drag nodes in the interactive **Topology** canvas.
4. **Export Handover:** Click **Excel (.xlsx)** for the comprehensive workbook, **Draw.io (.drawio)** for interactive topology diagrams, or **Report ZIP** for the complete deliverable archive.

---

<a id="what-to-capture"></a>

## What to capture

The parser extracts operational telemetry without requiring write access or intrusive commands.

| Target Family | Profile Role | Baseline Commands | Primary Telemetry Extracted |
| :--- | :--- | :--- | :--- |
| **Cisco Catalyst Switches** | Core, Distribution, Access | 11 | Stack inventory, power supply redundancy, transceiver PIDs/serials, VLAN SVIs, Port-Channels, CDP/LLDP neighbors |
| **Cisco Catalyst APs** | 9100 Series Wireless APs | 3 | Device hostname, operational IP, MAC address, serial number, firmware version, and default gateway |

```text
CORE-01# show version
Cisco IOS XE Software, Version 17.09.04a
Model Number                    : C9300-48UXM
System Serial Number            : FCW2438L0AA

CORE-01# show inventory
NAME: "c9300 Stack", DESCR: "c9300 Stack"
PID: C9300-48UXM       , VID: V02  , SN: FCW2438L0AA
NAME: "TenGigabitEthernet1/1/1", DESCR: "SFP-10G-SR"
PID: SFP-10G-SR        , VID: V01  , SN: ONS194200AA

CORE-01# show cdp neighbors detail
Device ID: ACCESS-01.corp
Entry address(es):
  IP address: 10.10.20.12
Platform: cisco C9200L-48P-4G,  Capabilities: Switch IGMP
Interface: TenGigabitEthernet1/1/1,  Port ID (outgoing port): TenGigabitEthernet1/0/1
```

> [!IMPORTANT]
> Always retain standard command headers, prompts, and unmodified terminal output. Preserving command banners ensures multi-stage fallback logic can verify data integrity across diverse IOS and IOS-XE releases.

---

<a id="diagnostics-and-scoring"></a>

## Diagnostics and scoring

### Port Utilization Metric

Hardware port capacity is computed per physical switch unit:

$$\text{Port Utilization} = \left( \frac{\text{Connected (Up) Ports}}{\text{Total Physical Ports}} \right) \times 100$$

### Automated Health Audit Engine

The built-in audit engine validates operational health across 5 core categories:

| Category | Finding Trigger | Severity | Recommended Remediation |
| :--- | :--- | :--- | :--- |
| **Power** | Single active power supply detected (`1 PSU`) | Warning | Verify secondary PSU installation or dual feed redundancy |
| **Optics** | Transceiver inserted in inactive port (`In Use == No`) | Info | Verify fiber link operational status or reclaim transceiver |
| **Availability** | Interface in err-disabled or half-duplex state | Critical / Warning | Inspect BPDU guard, duplex negotiation, or link flaps |
| **Security** | Active trunk allows all VLANs (`VLAN == All`) | Info | Restrict allowed VLAN list using trunk pruning |
| **Configuration** | Missing NTP server, default gateway, or BUNDLE boot mode | Warning / Info | Configure NTP/gateway or migrate stack to INSTALL mode |

---

<a id="deliverables"></a>

## Deliverables

### Export Formats

| Deliverable | Format | Target Audience | Primary Contents |
| :--- | :--- | :--- | :--- |
| **Complete Handover Workbook** | `.xlsx` | Network Engineering & Operations | 8 formatted worksheets with auto-filters and zebra styling |
| **Granular Reports** | `.csv` | Automation & Asset Management | Export individual data tables (switches, ports, SFPs, audit) |
| **Network Topology** | `.drawio` | Architects & Documentation Teams | Orthogonal Draw.io topology diagram preserving canvas layout |
| **Deliverable Bundle** | `.zip` | Project Handover Delivery | Complete package containing Excel workbook and all 8 CSVs |

### Handover Workbook Sheets

| Worksheet Name | Data Fields Included | Operational Purpose |
| :--- | :--- | :--- |
| **Switch Details** | Model, serial, MAC, firmware, uptime, power supplies | Physical and logical hardware inventory |
| **Port Mapping** | Port, state, mode, VLAN, neighbor host/IP/port | Uplink verification and physical connectivity |
| **SFP Inventory** | Interface, PID, transceiver serial, in-use status | Optical module tracking and reclaim audits |
| **Complete Port Config** | Port status, speed, duplex, media type, description | Comprehensive interface operational baseline |
| **VLAN & Subnets** | VLAN ID, name, SVI IP/mask, VIP, DHCP helpers | Layer-2 and Layer-3 subnet documentation |
| **Port Capacity** | Up/down/err-disabled counts, access/trunk/routed, util % | Port utilization and site capacity planning |
| **Port-Channels** | Bundle ID, protocol mode, member ports, trunk VLANs | Link aggregation and EtherChannel validation |
| **Health Audit** | Severity, category, finding details, recommendation | Engineering readiness and configuration audit |

---

<a id="headless-cli-reference"></a>

## Headless CLI reference

The command-line interface (`SwitchHandover.Cli`) provides headless automation for scripts and CI/CD pipelines:

| Option Flag | Description | Default / Example |
| :--- | :--- | :--- |
| `--input <path>` | Input log file, directory, or ZIP archive (repeatable) | `SwitchHandover.Tests/Fixtures/access.txt` |
| `--location <name>` | Site location name (required) | `HQ-DataCenter` |
| `--location-type <type>` | Location type category | `Branch` (options: `DC`, `DR`, `Vendor`) |
| `--mgmt-vlan <id>` | Target management VLAN ID | Optional integer (e.g., `10`) |
| `--excel <path>` | Standard 4-sheet Excel report | `artifacts/handover.xlsx` |
| `--excel-full <path>` | Full 8-sheet Excel report | `artifacts/handover_full.xlsx` |
| `--csv <path>` | Granular CSV report output | `artifacts/audit.csv` |
| `--csv-kind <type>` | CSV report kind | `ports` (options: `switches`, `sfp`, `allports`, `vlans`, `capacity`, `portchannels`, `audit`) |
| `--drawio <path>` | Draw.io interactive network topology diagram | `artifacts/topology.drawio` |
| `--bundle <path>` | Complete report bundle ZIP package | `artifacts/bundle.zip` |
| `--no-sfp` | Exclude SFP optical inventory from report | Flag |
| `--no-all-ports` | Exclude complete port configuration from report | Flag |

```bash
# Example: Generate complete 8-sheet Excel report, audit CSV, and Draw.io diagram
dotnet run --project SwitchHandover.Cli -- \
  --input "SwitchHandover.Tests/Fixtures/access.txt" \
  --location "HQ-DataCenter" \
  --location-type "DC" \
  --mgmt-vlan 10 \
  --excel-full "artifacts/handover_full.xlsx" \
  --csv "artifacts/audit.csv" --csv-kind audit \
  --drawio "artifacts/topology.drawio" \
  --bundle "artifacts/reports.zip"
```

---

<a id="support-and-license"></a>

## Support and license

Switch Handover Generator is developed and maintained by **Yash Nalawde**.

- **Author:** Yash Nalawde ([@Majordean0303](https://github.com/Majordean0303))
- **Repository:** [https://github.com/Majordean0303/switch-handover-generator](https://github.com/Majordean0303/switch-handover-generator)
- **License:** [MIT License](LICENSE.md)
