# Changelog

Changes for Switch Handover Generator are tracked independently from the other network applications.

## [2.3.1] - 2026-12-25

Installing this update means you agree to the new terms: https://github.com/LazyAutomatar/Switch-Handover-Generator/blob/main/EULA.txt

### Added
- **Updates on Linux:** Download & install update now works on Linux as on Windows. The app downloads the package from the official release, checks its SHA-256 checksum, installs it and starts again. If the installation fails, the old version stays. Updating from 2.3.0 or older is done by hand one last time.

### Changed
- **First page of the PDF:** The page now uses its full width. It shows title and location with the logo at the top right, date, organization and engineer in one row, and the site in figures: switches, connected ports, VLANs, critical findings and warnings. The linked contents stand beside a list of the switches with model and address.
- **Excel cover sheet:** The cover has the same order and the same figures, with the linked sheets beside the switches. It still appears only when report branding is filled in.
- **Long names:** A name that does not fit on the first page of the PDF ends with "…".

### Fixed
- **Crash on Review:** Opening the list of selected sources no longer closes the app.
- **Crash in the vault:** Saving a credential preset, or unlocking a vault that holds one, no longer closes the app. Presets saved before the crash are still there.
- **Source list:** The Remove button is no longer cut off at the right edge.
- **Update button:** On Linux, Download & install update did nothing and gave no message.
- **Port Capacity and Readiness:** Both now cover every port, also when the All ports option is off. Before, err-disabled ports without a neighbour were missing then.
- **Captures without a hostname:** Such switches now appear in Port Capacity and in the device checks of Readiness, each one by itself.

## [2.3.0] - 2026-12-25

Installing this update means you agree to the new terms: https://github.com/LazyAutomatar/Switch-Handover-Generator/blob/main/EULA.txt

### Added
- **Topology tab:** The diagram now has device cards with name, address and model, cables coloured by type with a legend, port labels, and a port-channel drawn as one cable. Zoom with the mouse wheel, drag the background to look around, press Fit to see everything, and click a device or cable to highlight it.
- **PDF report:** The new PDF button saves a report to read or print, with linked contents, the topology diagram, readiness findings and the tables. The complete port configuration stays in Excel and CSV.
- **Report branding:** Enter your organization, engineer name and logo in Settings. They appear on the first page of the PDF. The Excel workbook, also inside the Report ZIP, then starts with a cover sheet and prints the organization on every page. The saved evidence log starts with both names. Leave everything empty and the reports stay as they were.

### Changed
- **Draw.io colours:** Fiber cables are a darker orange and copper cables a dark blue-grey, so they are easier to tell apart.
- **Long names:** A device with a long name gets a wider card, on screen and in Draw.io.
- **Links and port-channels:** Two port-channels between the same switches stay separate cables, and links to a wireless controller are drawn as uplinks.

### Fixed
- **Draw.io:** Stray control characters from a terminal log no longer make the file unreadable.
- **Reading captures:** UTF-16 text files without a marker are read, for example from PowerShell. Text corrected with backspace in a terminal is read as it was meant.
- **Neighbours in the diagram:** Port names of other makers are kept, a serial number behind a device name is removed, and access points with factory names are no longer merged into one device.
- **Reset layout:** Port-channels stay together after a reset.

## [2.2.2] - 2026-12-25

Installing this update means you agree to the new terms: https://github.com/LazyAutomatar/Switch-Handover-Generator/blob/main/EULA.txt

### Changed
- **Linux title bar:** Minimize, maximize and close are now in the app's own title bar, and the second title bar above it is gone. The window can still be moved by its bar and resized at its edges.

### Fixed
- **Linux icon:** The dock and menu show the app's icon right after installing, without signing in again, and also when the app is started from a terminal.
- **Command Reference:** The command boxes are as tall as their text, without empty space above and below.

## [2.2.1] - 2026-12-25

Installing this update means you agree to the new terms: https://github.com/LazyAutomatar/Switch-Handover-Generator/blob/main/EULA.txt

### Changed
- **New logo:** The window, menu entry, installer and README show the new logo.
- **Terms:** EULA.txt has a new section 8 about parts made by others and Microsoft .NET. The app stays free, also for commercial use.
- **Packages:** Every package contains EULA.txt and THIRD-PARTY-NOTICES.txt, and the Windows ZIP starts with the terms.
- **Downloads:** `SwitchHandover.Desktop.exe` is no longer offered by itself, because it cannot carry the terms. Use the installer or the ZIP.

## [2.2.0] - 2026-12-25

### Added
- **Sources & log tab:** Every capture file gets its own status (Parsed, Skipped, Not recognised, Duplicate or Failed) with the reason, and the evidence log can be copied or saved.
- **Readiness tab:** Readiness findings are listed critical first and can be exported as a Readiness Audit CSV.
- **Topology tab:** Preview the diagram before export, move devices and zoom. Draw.io and Report ZIP exports use the layout shown.
- **Source list:** Review the selected files, ZIPs and folders, remove any of them, and see missing paths flagged.
- **Live results per device:** Each target shows Captured, Login failed, Unreachable or Failed, and a run can be cancelled from the Live SSH page.
- **Linux installer:** `./install.sh` installs, updates and adds a menu entry without root.

### Changed
- **Adding folders:** Folder now adds to the selection instead of replacing it.
- **Seed entries:** Typos and oversized subnets are reported with a reason before a live run starts.
- **Capture folders:** Each live run saves into its own dated folder unless you pick one, and the last login that worked is tried first.
- **Remembered settings:** Theme, display scale and handover and live capture options are kept for the next start.
- **Clearer state:** Analyze stays off until the inputs are complete, exports stay off until there are results, and a notice appears when inputs change after an analysis.
- **Menu button:** The button now sits in the title bar, so there is no empty strip beside the menu.
- **Parsing:** Text patterns are prepared once instead of again for each line or port.

### Fixed
- **Bad files:** One unreadable or unrelated file no longer stops the analysis or adds an empty device, and a device captured twice is counted once, from the newest file.
- **SSH login:** Switches that ask for the password step by step (keyboard-interactive) now accept the login.
- **Small windows:** In the workspace every button can be reached: the menu shrinks to icons sooner and the page scrolls sideways when needed.
- **Labels:** The disabled Excel button is readable in light mode, and the location field hint is no longer cut off.
- **Status line:** Late progress messages no longer overwrite the final result.

## [2.1.0] - 2026-12-11

### Added
- **Navigation sidebar:** Handover Workspace, Live SSH & Vault, Command Reference, Settings, and About & System now have their own pages in a collapsible sidebar that switches to a compact rail on narrow windows.
- **Settings page:** Choose System Default, Dark (default) or Light theme and a display scale from 75% to 125%, or let the app pick one from your Windows display scaling. <kbd>Ctrl</kbd>+<kbd>+</kbd>, <kbd>Ctrl</kbd>+<kbd>-</kbd> and <kbd>Ctrl</kbd>+<kbd>0</kbd> zoom from anywhere.
- **About & System:** Version and runtime details, an in-app updater with release notes and download progress, developer links (LinkedIn, GitHub, Buy Me a Coffee), the release history, and a capabilities summary.
- **Automatic update check:** A few seconds after startup the app checks the latest GitHub release and shows an **Update vX.Y.Z** button in the title bar when a newer version is available. Updates are SHA-256 verified and install silently, then relaunch the app.

### Changed
- **Neighbour discovery:** Live discovery reads both CDP and LLDP details and classifies neighbours by their advertised capabilities first, using the same rules as Bulk Switch Backup Pro. IP phones, hosts, servers and unusable management addresses are never crawled.
- **Topology diagrams:** Draw.io layout, connector routing and the topology parser now match Network Health Reporter. Port-channel members collapse into one connector, and devices with similar names stay separate.
- **Secret redaction:** Logs and findings now also hide generic keys, pre-shared keys, SNMPv3 auth/priv passwords and key=value secrets, and SNMP communities are hidden completely.
- The window opens no larger than the screen's working area, and the title bar matches the other LazyAutomatar network tools.

### Security
- Live sessions block configuration, write, reload, copy and clear commands before they reach a device, and fall back to `terminal datadump` on Small Business switches that reject `terminal length 0`.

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
- **Headless CLI:** Scriptable command-line interface for automated workflows.
