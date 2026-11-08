# Architecture and Product Decisions

| Date | ID | Context | Options | Decision | Consequences | Status |
|---|---|---|---|---|---|---|
| 2026-11-06 | ADR-001 | Windows system integration dominates UI implementation | WPF / Electron / Tauri / WinUI | C# + WPF + .NET 10 | Windows-only; custom XAML UI required | Accepted |
| 2026-11-06 | ADR-002 | Need event-driven clipboard monitoring | polling / viewer chain / format listener | AddClipboardFormatListener | Hidden HWND lifecycle and sequence race handling required | Accepted |
| 2026-11-06 | ADR-003 | Large payloads can inflate SQLite WAL | all BLOBs in DB / external payload files | SQLite metadata + payload files | staging and orphan cleanup required | Accepted |

## Change procedure

Any change to framework, storage model, privacy behavior, clipboard whitelist, click/paste behavior, network capability, or distribution target requires an ADR entry before implementation.
