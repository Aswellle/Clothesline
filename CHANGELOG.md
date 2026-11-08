# Changelog

All notable changes to this project are documented here.
Format based on Keep a Changelog; versioning follows SemVer.

## [0.1.0] - 2026-11-09 (MVP)

### Added

- Win32 clipboard format listener (AddClipboardFormatListener + WM_CLIPBOARDUPDATE)
  with sequence-number race checks and bounded read retries.
- Privacy admission: system privacy markers, fail-closed CanIncludeInClipboardHistory,
  conservative keyword rules, internal write-back marker, per-type switches,
  process exclusion list and a global pause.
- Capture of Unicode text, standalone URLs, CF_HDROP file lists and
  PNG / CF_DIB / CF_DIBV5 images with bounded decoding and 420px thumbnails.
- SQLite storage (WAL, migrations, fingerprint dedup) with external SHA-256
  verified payload files, staging, atomic promotion and orphan cleanup.
- Non-activating top shelf window (WS_EX_NOACTIVATE + MA_NOACTIVATE) with
  per-monitor DPI positioning, rope/clothespin visual, per-kind cards.
- Global hotkey Ctrl+Alt+V with conflict reporting and safe re-binding.
- Card copy back to the clipboard of supported original formats.
- Search window with NFC/case-insensitive matching, pin/delete/clear with
  confirmation, retention limits (300 entries / 256 MiB / 100 pins default).
- Tray icon menu, settings window, light/dark theme, optional auto-start,
  single-instance guard and privacy-safe structured logging.
- Card hover/drop-in animations honoring the system reduced-motion preference,
  paused-capture banner, and a graceful startup failure path for an
  unavailable data layer.

### Security

- Content of rejected/private clipboard generations is never read, stored or
  logged; logs carry decision codes only.
