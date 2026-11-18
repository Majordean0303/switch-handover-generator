# Switch Handover Generator 🚀

[![.NET 10](https://img.shields.io/badge/.NET-10.0-blue.svg)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![Platform](https://img.shields.io/badge/Platform-Windows%20|%20macOS%20|%20Linux-lightgrey.svg)](https://dotnet.microsoft.com/)
[![UI](https://img.shields.io/badge/UI-Avalonia%2011%20Fluent-purple.svg)](https://avaloniaui.net/)
[![Format](https://img.shields.io/badge/Export-Excel%20|%20CSV%20|%20Visio%20VSDX%20|%20ZIP-green.svg)](https://github.com/Majordean0303/switch-handover-generator)

An enterprise-grade network engineering and documentation application built in **C# (.NET 10)** with **Avalonia UI (Cross-Platform Fluent Design)** and **System.CommandLine**. **Switch Handover Generator** automates parsing Cisco switch configurations, Cisco Catalyst 9100 AP operational logs, and live SSH network topologies to produce client-ready handover reports in formatted Excel (`.xlsx`), granular CSVs, reports bundle ZIPs, and interactive Microsoft Visio (`.vsdx`) topology diagrams.

---

## ✨ Key Capabilities

* **⚡ Bounded Live Network Discovery (SSH & CDP Traversal):**
  * Explicit, safe SSH session management across Cisco Catalyst switches and access points.
  * Configurable concurrency (1–32 bounded workers), hop depth limit, and 512-device discovery ceiling.
  * Subnet CIDR boundary filtering (e.g. `10.1.0.0/16`) to strictly keep crawling within designated site limits.
  * Automatically filters out VoIP phones (`CP-`, `SEP...`) and discovers Cisco Catalyst 9100 series Access Points.
  * In-memory session credential handling without disk caching; supports graceful cancellation while keeping completed captures intact.
* **📁 Offline Configuration Logs Parser:**
  * High-speed parsing of PuTTY, SecureCRT, and raw CLI text logs.
  * **Smart Stack Detection:** Extracts stack member IDs, roles (`Active`, `Member`, `Standalone`), boot mode (`INSTALL` vs `BUNDLE`), individual MAC addresses, serial numbers, and models (Catalyst 9200, 9300, 9500, 3850 series, etc.).
  * **Layer 2 vs. Layer 3 Context:** Automatically detects Core/Distribution vs. Access roles based on active IP routing status.
  * **CDP & LLDP Neighbor Mapping:** Parses both summary and detailed CDP & LLDP blocks to map local interfaces, remote hostnames, remote ports, and neighbor management IPs.
  * **Extended Interface Attributes:** Captures actual trunk allowed VLANs, Voice VLANs, Port-Channel (`LACP`/`PAgP`) memberships, Speed/Duplex, and Media Type (`10GBASE-SR`, `10/100/1000BaseTX`, `QSFP-40G`).
  * **Environmental & Power Supplies:** Scans operational logs for active/redundant power supply status and hardware health.
* **🌐 VLAN & Layer-3 SVI Subnet Schedule:**
  * Extracts Layer-2 VLAN IDs and names (`vlan` database & `show vlan brief`) alongside Layer-3 `interface Vlan` SVIs, subnet masks, SVI operational states, HSRP/VRRP Virtual IPs, and DHCP `ip helper-address` relays.
* **📈 Port Capacity & Utilization Matrix:**
  * Per-switch hardware utilization breakdown: Total Physical Ports, Connected (Up), Free (Down), Admin Down, Err-Disabled, Access/Trunk/Routed port counts, active vs. total SFPs, and overall port utilization percentage.
* **🔗 Port-Channel (EtherChannel / LACP) Summary:**
  * Maps logical `Port-channel` bundles (`Po10`) to member physical ports, aggregation protocol (`active`, `desirable`, `on`), trunk VLANs, and connected remote peer switches.
* **🛡️ Handover Health & Readiness Audit:**
  * Automated engineering audit flagging:
    * **Single Active Power Supply** (`1 PSU` redundancy risk)
    * **Unused Plugged SFPs** (`InUse == No` — reclaimable optical transceivers)
    * **Err-Disabled & Half-Duplex Interfaces**
    * **Unpruned Active Trunks** (`VLAN == All`)
    * **Missing NTP Server or Default Gateway**
    * **Legacy `BUNDLE` Boot Mode**
    * **Uncaptured CDP/LLDP Neighbor Devices**
* **🗺️ Interactive Topology Visualizer & Visio (`.vsdx`) Export:**
  * Interactive canvas with draggable device nodes organized into hierarchical tiers (Core, Access, APs, External).
  * Direct export to Microsoft Visio (`.vsdx`) based on the canvas layout snapshot using validated OpenXML packaging.
  * Physical-wire links preserving port labels, Port-Channel groupings, and media types without fabricating unobserved connections.
* **💎 SFP Optics & Wireless AP Inventory:**
  * Optical transceiver inventory (100G, 40G, 25G, 10G SFP+, 1G SFP) with PID, serial numbers, and In-Use vs. Plugged operational status across both `show ip interface brief` and `show interfaces status`.
  * Dedicated Cisco Catalyst 9100 series Access Point configuration parser extracting hostname, IP, MAC, model, serial number, software version, uptime, and default gateway.
* **🗜️ Complete ZIP Archive Support (Input & Export):**
  * Direct ingestion of `.zip` archives (e.g. from *Bulk Switch Backup*) without manual file extraction, plus drag-and-drop support.
  * Built-in safety limits (1,000 files, 128 MiB per file / 512 MiB total) to guard against decompression bombs.
  * **One-Click Reports Bundle (.zip):** Exports the Complete Handover Excel workbook and all 8 CSV reports in a single package.
  * **Captured Logs Backup (.zip):** Instantly bundles raw show command outputs from live discovery as a timestamped ZIP archive.
* **📊 Multi-Sheet Excel & Granular CSV Export:**
  * Generates auto-styled Excel (`.xlsx`) workbooks with corporate headers, zebra striping, and auto-fitted columns.
  * Instant CSV exports for *Switch Details*, *Port Mapping*, *SFP Inventory*, *Complete Port Config*, *VLAN & Subnets*, *Port Capacity*, *Port-Channels*, and *Health Audit*.
* **💻 Headless CLI (`SwitchHandover.Cli`):**
  * Fully automatable command-line interface for CI/CD, batch processing, and scheduled network audits.
  * Accepts single files, directories, and ZIP archives with flags for location metadata, VLAN filtering, and all export formats.
* **🎨 Modern Cross-Platform Fluent UI (`SwitchHandover.Desktop`):**
  * Native rendering across Windows, macOS, and Linux using Avalonia 11 Fluent Theme.
  * Instant Light and Dark theme switching, drag-and-drop file/ZIP loading, seed IP file import, and UI display scaling (`Ctrl +` / `Ctrl -` / `Ctrl 0`).

---

## 🛠️ Technology Stack

* **Runtime & Framework:** .NET 10.0 (C# 13)
* **Desktop UI:** [Avalonia UI 11](https://avaloniaui.net/) — Cross-platform Fluent Design
* **CLI:** Portable C# .NET 10 console application
* **Topology Engine & Visio Export:** OpenXml Visio generator (`Topology/VisioCreator.*`)
* **Excel Reporting:** [ClosedXML](https://github.com/ClosedXML/ClosedXML)
* **SSH Networking:** [SSH.NET](https://github.com/sshnet/SSH.NET)
* **Testing:** xUnit (`SwitchHandover.Tests`) & Skia Headless UI Testing (`SwitchHandover.UiTests`)
* **Legacy Reference:** WPF-UI (.NET 8) preserved in `SwitchHandover.App` / `SwitchHandoverGenerator.LegacyWpf.sln`

---

## 💻 Recommended Cisco CLI Commands

When capturing configuration logs via PuTTY or SecureCRT for offline analysis, ensure the session includes the following commands:

```text
terminal length 0
show version
show inventory
show running-config
show ip interface brief
show interfaces status
show cdp neighbors detail
show lldp neighbors detail
show interfaces transceiver
show environment all       (or 'show env power')
```

---

## 🚀 Building & Running

### Prerequisites
* [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
* Windows 10/11, macOS, or Linux

### 1. Build & Test via CLI
```bash
# Clone the repository
git clone https://github.com/Majordean0303/switch-handover-generator.git
cd switch-handover-generator

# Run full test suite (core unit tests + UI smoke tests)
dotnet test SwitchHandover.sln

# Or execute the complete test pipeline via PowerShell
powershell -ExecutionPolicy Bypass -File scripts/test-all.ps1
```

### 2. Launch the Desktop Application
```bash
dotnet run --project SwitchHandover.Desktop
```

### 3. Run the CLI
```bash
# Generate standard or full 8-sheet Excel report, specific CSVs, report bundle ZIP, and Visio topology diagram
dotnet run --project SwitchHandover.Cli -- \
  --input SwitchHandover.Tests/Fixtures/access.txt \
  --location "HQ-DataCenter" \
  --location-type "DC" \
  --mgmt-vlan 10 \
  --excel artifacts/handover.xlsx \
  --excel-full artifacts/handover_full.xlsx \
  --csv artifacts/audit.csv --csv-kind audit \
  --vsdx artifacts/topology.vsdx
```

### 4. Publish Standalone Single-File Executable
```powershell
# Windows x64
powershell -ExecutionPolicy Bypass -File scripts/package.ps1 -Runtime win-x64

# Linux x64
powershell -ExecutionPolicy Bypass -File scripts/package.ps1 -Runtime linux-x64

# macOS ARM64 (Apple Silicon)
powershell -ExecutionPolicy Bypass -File scripts/package.ps1 -Runtime osx-arm64
```
The published standalone executable will be generated at `artifacts/packages/<runtime>/`.

---

## 📂 Project Structure

```text
switch-handover-generator/
├── SwitchHandover.sln                         # Primary .NET 10 Solution
├── SwitchHandover.Desktop/                    # Avalonia 11 Cross-Platform UI Application
│   ├── MainWindow.axaml                       # Fluent AXAML views, report tabs, and topology canvas
│   ├── MainViewModel.cs                       # Reactive ViewModel with search, capture, and export logic
│   └── TopologyCanvas.cs                      # Interactive draggable 2D network diagram control
├── SwitchHandover.Cli/                        # Headless Command-Line Interface
├── SwitchHandover.Core/                       # Core Parsing and Reporting Engine Library
│   ├── Models/                                # SwitchDetails, PortMapping, SfpInventory, VlanSummary, AuditFinding, etc.
│   ├── Parsers/                               # SwitchHandoverParser, APHandoverParser
│   └── Services/                              # BoundedLiveCapture, HandoverAnalysis, ZipArchiveService, Exporters
├── Topology/                                  # Visio Diagram & Graph Engine
│   ├── VisioCreator.Core/                     # Graph layout engine, tier assignment, node models
│   └── VisioCreator.Export/                   # OpenXML VSDX generator with standard stencils
├── SwitchHandover.Tests/                      # xUnit Core Unit Tests
├── SwitchHandover.UiTests/                    # Skia Headless UI Integration Tests
├── SwitchHandoverGenerator.LegacyWpf.sln      # Legacy WPF .NET 8 Reference Solution
├── SwitchHandover.App/                        # Legacy WPF Windows-only Application
├── docs/                                      # Topology provenance and architecture notes
├── scripts/                                   # Build, test, and packaging PowerShell scripts
└── README.md                                  # Application documentation
```

---

## 👤 Author & Credits

* **Author:** Yash Nalawde ([@Majordean0303](https://github.com/Majordean0303))
