# Architecture and Product Decisions

| Date | ID | Context | Options | Decision | Consequences | Status |
|---|---|---|---|---|---|---|
| 2026-11-06 | ADR-001 | Windows system integration dominates UI implementation | WPF / Electron / Tauri / WinUI | C# + WPF + .NET 10 | Windows-only; custom XAML UI required | Accepted |
| 2026-11-06 | ADR-002 | Need event-driven clipboard monitoring | polling / viewer chain / format listener | AddClipboardFormatListener | Hidden HWND lifecycle and sequence race handling required | Accepted |
| 2026-11-06 | ADR-003 | Large payloads can inflate SQLite WAL | all BLOBs in DB / external payload files | SQLite metadata + payload files | staging and orphan cleanup required | Accepted |
| 2026-11-09 | ENV-001 | Dev machine: Windows 11 23H2 Home (CoreCountrySpecific, 22631). .NET 10 support matrix lists 23H2 only for Enterprise/Education; Home is not listed | (a) block dev until OS upgrade; (b) proceed, record environment caveat, keep TFM at net10.0-windows | (b) proceed with dev on this machine; SDK install is local (user dir, no admin); all desktop acceptance results carry "Windows 11 23H2 Home, outside official .NET 10 support matrix" annotation; release claims (support statement, smoke test) must be re-validated on a supported OS before public release | No tech-stack change; acceptance evidence on this machine is provisional for OS-compatibility claims | Accepted |

## Change procedure

Any change to framework, storage model, privacy behavior, clipboard whitelist, click/paste behavior, network capability, or distribution target requires an ADR entry before implementation.
