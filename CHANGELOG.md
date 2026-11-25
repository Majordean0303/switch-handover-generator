# Changelog

## [2.0.0] - 2026-11-24

### Handover Intelligence & Reports
- **VLAN & Layer-3 SVI Subnet Schedule:** Extracts VLAN IDs, names, SVI IPv4/subnet masks, operational states, HSRP/VRRP Virtual IPs, and DHCP helper addresses.
- **Port Capacity & Utilization Matrix:** Physical port status accounting (Up, Down, Admin Down, Err-Disabled, Access/Trunk/Routed, active vs. total SFPs, utilization percentage).
- **Port-Channel Summary:** EtherChannel/LACP bundle ID mapping with protocol modes, member ports, trunk VLANs, and peer switch discovery.
- **Health & Readiness Audit:** Automated risk engine flagging single-PSU redundancy gaps, unused plugged SFPs, err-disabled/half-duplex links, unpruned trunks, missing NTP/gateway, and legacy BUNDLE boot mode.
- **Multi-Format Deliverables:** Complete 8-sheet Excel workbook (`.xlsx`), 8 granular CSV export options, report bundle ZIP, and interactive Draw.io (`.drawio`) topology diagrams.

### Parser & Core Enhancements
- **Multi-Stage Management IP Fallback:** Prioritizes explicit management VLAN, trap/TACACS/RADIUS source interfaces, active SVIs, `show ip interface brief`, and `Device IP` headers.
- **Extended Interface Media Support:** Full support for 40G, 25G, 10G, 5G, 2.5G, 1G, AppGigabit, and 2-tuple Catalyst interface nomenclature.
- **Neighbor & Inventory Resolution:** Dual-engine CDP and LLDP detail parsing with automatic fallback, stack member roles, and boot mode detection.
- **Optical Transceiver Auditing:** Unified SFP detection across `show interfaces status` and `show interfaces transceiver`.

### Modern Desktop Experience & Architecture
- **Windows User-Based Setup Installer:** Added Inno Setup 6 non-admin installer (`SwitchHandoverGenerator_UserSetup_v2.0.0.exe`) configuring per-user installation without requiring UAC elevation.
- **Single-Window Workspace Redesign:** Added NetHealth-style title bar with `By Yash Nalawde`, 3-way System-default theme toggle, zoom controls, horizontal upper input strip, centered Live SSH & AES-256 Credential Vault overlay, horizontally expanded pill tabs with formatted explicit tables, and bottom export bar.
- **Table Structure & Alignment:** Left-aligned DataGrid columns and headers with user-resizable headers and gridlines.
- **Drag-and-Drop Ingestion:** Direct loading of log files, folders, and `.zip` archives with decompression bomb safety guards.
- **Headless CLI:** Scriptable command-line interface (`SwitchHandover.Cli`) for automated workflows.
