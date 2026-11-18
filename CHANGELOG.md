# Changelog

## Unreleased — Avalonia migration & Handover Intelligence Expansion
- Add native .NET 10 Avalonia capture/import, report tables, filters, cancellation, themes/scaling, drag-and-drop and portable CLI.
- Preserve switch/AP inventory, SFP, complete-port and Excel/CSV/ZIP outputs, with atomic replacement.
- Parse detailed CDP, LLDP detail/summary fallback, actual trunk allowed VLANs, Voice VLAN, Speed/Duplex/MediaType, and standard interface-status output (`connected`, `notconnect`, `disabled`, `err-disabled`).
- Add fallback chains for Management IP (`running-config` SVIs, `show ip interface brief`, `Device IP` header) and Hostname (`running-config`, `show version` uptime, CLI prompts), plus stack member role (`Active`/`Member`/`Standalone`) and boot mode (`INSTALL`/`BUNDLE`).
- Add four new handover intelligence use cases from existing captures:
  - **VLAN & Layer-3 SVI Subnet Schedule** (`Vlans`: VLAN ID, Name, SVI IP/Mask, State, HSRP/VRRP VIP, DHCP Helpers).
  - **Port Capacity & Utilization Matrix** (`Capacities`: Total physical ports, Up, Down, Admin Down, Err-Disabled, Access/Trunk/Routed counts, SFP usage, % Utilization).
  - **Port-Channel / EtherChannel Summary** (`PortChannels`: Bundle ID, LACP/PAgP protocol mode, member interfaces, VLANs, peer hostname).
  - **Handover Health & Readiness Audit** (`AuditFindings`: Single PSU warnings, unused reclaimable SFPs, err-disabled/half-duplex ports, unpruned trunks, missing NTP/gateway, legacy BUNDLE mode, uncaptured neighbors).
- Add bounded SSH capture, CIDR validation, phone exclusions and archive extraction budgets.
- Embed validated Reporter/Visio topology subset with provenance; add draggable preview and matching-layout Visio export alongside existing Excel.
- Add focused/adopted core regressions, offline UI checks, three-OS CI and local packaging; no production release.
