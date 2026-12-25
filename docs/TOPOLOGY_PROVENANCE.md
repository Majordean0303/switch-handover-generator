# Embedded topology provenance

`Topology/VisioCreator.Core` and `Topology/VisioCreator.Export` are local projects in this repository. Builds need no sibling checkout or package feed. Export invariants are copied into `.agents/rules/visio-export-invariants.md`.

## Sync source

Visio Creator 1.1.0 (`VisioCreator.Core`, `VisioCreator.Export`), selected parts taken over 2026-12-25; before that Network Health Reporter `NetHealth.Core/Topology`, synced 2026-12-11. The original subset came from the Visio Creator topology engine, which Reporter also tracks.

Adopted from Visio Creator on 2026-12-25:

- `GraphEngine`: indexed name lookup and duplicate check, warnings for omitted chassis MACs, wires share a port-channel only with matching evidence at both ends. Input links are still copied, members are still oriented, and wireless controllers are excluded from the access-point link type.
- `DataReconciler`: devices with the same hostname get distinct names and a note, multi-part domains match, sites come only from whole hostname codes (`SiteHints`). `HostKey` keeps the dots of factory access-point names.
- `ConfigParser`: UTF-16 without a byte order mark, terminal leftovers (`TerminalTextSanitizer`), port names of other makers, CDP serial suffixes, tab-indented configurations, no address from `ip address dhcp`, no device from a file name alone.
- `DiagramLayoutEngine`: cards widen for long hostnames. `LabelFormatter`: values are inserted as plain text.
- Draw.io: text is cleaned for XML, and the fiber and copper colours follow Visio Creator.
- `SwitchHandover.Desktop/TopologyCanvas.cs`: a small viewer with the look of the Visio Creator canvas.

Not adopted: the canvas editor, inventory import, discovery, projects, validation, `ExportReport`, rerouting on every Draw.io export (this app promises the layout shown on screen), and the broad access-point guess from `Trans-Bridge` or the hostname alone.

Adopted from Reporter on 2026-12-11:

- `GraphEngine`: chassis-MAC neighbours never become nodes or links; hostname identity uses `HostKey` only, so `SW-01` and `SW_01` stay distinct; pair keys keep both identities; phone observations from either direction keep distinct switch ports; logical-link members are oriented before port assignment; link records are copied instead of mutated.
- `DiagramLayoutEngine`: `DiagramOptions` is a record stored on the layout as `RoutingOptions`, so `Reroute` reuses the build options; `ShowPortChannels` / `ShowPortLabels` with `CreateExportSnapshot`; snapshots copy `SourceWire`; straight-segment tolerance follows Reporter.
- `HostKey.IsChassisMac`, trimmed host keys; `PortKey.IsPhysical`; `Device.ApCount` / `IsWlcDevice` and Reporter's stricter `IsApDevice` (no Trans-Bridge-only or hostname-only AP guess); WLC/IP Phone/Server stencils; `LinkMediaHelper` role aliases; FortiGate platform rule and the AP guard in `RuleEngine`.
- `ConfigParser`: hostname lines with colons are not prompts, LLDP `System Description` on the following line, client endpoints are dropped before remote-port validation.
- Export: Reporter's OpenXML Visio writer and stencil manager. The Draw.io writer uses Reporter's export preparation: it keeps the routes held by the canvas, collapses port-channel members by `BundleIndex`, reroutes only when a bundle collapsed, and uses Reporter's port-pill colours.

Kept from this repository on purpose:

- `DataReconciler` keeps its conflict and ambiguity notes. Reporter's last-octet address fallback and first-candidate pick are not adopted, because this app never invents a link or address from ambiguous evidence.
- `ConfigParser` keeps its bounded prompt quantifiers (no regex timeouts on large captures).
- `PortKey` keeps its generated regexes and management-port handling; `OrthogonalLinkRouter` keeps its indexed corridor buckets (same results as Reporter).
- Cancellation-token overloads, `TopologyGraph.Warnings`, device evidence and the page-per-site `LayoutResult` writer (now `LegacyOpenXmlVisioExporter`) for the COM fallback.
- `Device.IsApModel` and the first `RuleEngine` rules: "AIR-CT" and "AIR-WLC" models are wireless controllers, not access points. `HostKey` also removes a domain behind a factory access point name.
- Reporter telemetry (`TopologyBridge` health inference, inferred parent/port fallbacks) is not included.

## Handover adapter

The handover adapter groups stack inventory rows into devices, attaches parsed port-channel members, reconciles only unambiguous observed IPs, and adds links only from captured neighbor evidence. Blank/unknown values never become invented management addresses or switch links. Conflicting addresses stay unresolved with notes. Unknown neighbor devices remain external, with an IP only when unambiguously observed. Reciprocal observations deduplicate; port-channel members collapse into one cable on the canvas and in Draw.io; other parallel links stay separate.

The adapter generates a single `DiagramLayout`. The native preview edits that layout; Draw.io and VSDX exports use an independent snapshot of it. Excel/CSV report models and sheet meanings are retained separately.

Validation includes adopted graph/layout regressions, the Reporter topology tests ported in `SwitchHandover.Tests/TopologySyncTests.cs`, and handover-specific parser, workbook, archive, transport and topology checks. Native Visio/custom stencil rendering is a manual review item, not certified by XML package checks.
