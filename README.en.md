<div align="center">
  <img src="assets/brand/clothesline-icon-512.png" width="120" alt="Clothesline icon">

  # Clothesline

  A clipboard clothesline for Windows — don't let what you copied slip away.

  Pin text, links, images, and files to a clothesline on your desktop. Pick them back up whenever you need them.
</div>

<div align="center">

[![CI](https://img.shields.io/github/actions/workflow/status/Aswellle/Clothesline/ci.yml?branch=main&style=flat-square&label=CI)](https://github.com/Aswellle/Clothesline/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/Aswellle/Clothesline?style=flat-square&color=brightgreen)](https://github.com/Aswellle/Clothesline/releases/latest)
[![Platform](https://img.shields.io/badge/Platform-Windows%2011%20x64-0078D4?style=flat-square)](https://github.com/Aswellle/Clothesline/releases)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com)
[![License](https://img.shields.io/badge/License-MIT-brightgreen?style=flat-square)](LICENSE)
[![简体中文](https://img.shields.io/badge/Language-%E7%AE%80%E4%BD%93%E4%B8%AD%E6%96%87-e5484d?style=flat-square)](README.md)

</div>

![The Clothesline shelf](assets/hero.png)

Clothesline turns whatever you copied recently — text, links, images, and file lists — into cards hanging on a clothesline at the top of your desktop. Press `Ctrl+Alt+V` to bring it up; click a card to put the original content back on the clipboard. Everything stays on your machine.

## 🤔 Why you need it

When you copy between a browser, chat, office apps, and your IDE all day, Windows keeps only the last item. Clothesline shows your recent copies on a non-activating shelf: searchable, pinnable, removable, and one click away from being copied back. No account, no network, no uploads.

## 🎬 Demo

https://github.com/user-attachments/assets/f1a95488-c344-414e-87dd-4f7535e9ec72

If the player above does not load, download the full 1080p clip (MP4, 64 seconds) from the [Release](https://github.com/Aswellle/Clothesline/releases/tag/v0.2.1).

## 📋 Supported clipboard content

| Type | Format | Notes |
|---|---|---|
| Text | `CF_UNICODETEXT` | Strict UTF-16 validation; blank content is not captured |
| Link | `CF_UNICODETEXT` | Shown as a link card only when the whole text is an http/https URL |
| Image | `PNG`, `CF_DIB`, `CF_DIBV5` | Original bytes preserved; thumbnails up to 420 px on the long edge; 80 MP cap |
| File list | `CF_HDROP` | Up to 100 paths, 4096 characters each; paths only, the files themselves are never copied |
| Rich text | `HTML Format`, `Rich Text Format` | Stored as supported auxiliary formats and written back with the card |

Clicking a card writes the **supported original formats** back to the system clipboard; press `Ctrl+V` in the target app. Auto-paste is **off by default**. When enabled, clicking a card checks the original foreground target (the window still exists, the PID is unchanged, it is not a password field), tries to restore it, and sends `Ctrl+V`. If any step fails, it only writes the clipboard and tells you so.

## 🖱️ Usage

- `Ctrl+Alt+V`: show or hide the shelf (rebindable in settings; a conflict is reported and the old shortcut is kept).
- Click a card to copy it back. Right-click for pin / delete / clear unpinned history / view original (image cards).
- Press and drag a card to drop it into a folder or app (text and links become text, files become files, images become a temporary PNG). You can also drag files or text onto the shelf to capture them.
- Double-click an image card, or choose "View original": the built-in viewer opens at 1:1 physical pixels when the image fits, with fit-to-window, zoom (Ctrl+wheel or +/−), pan, rotate clockwise/counter-clockwise, flip horizontally/vertically, copy as PNG, and save as PNG.
- Cards are held to the rope with skeuomorphic pins; the rope slides and fades in and retracts in 150 ms, with optional 3/5/8/15-second auto-hide.
- "Privacy display" in settings can hide the source app, content preview, and image thumbnails, and redact URL query strings and file paths. Display only — copying and dragging always use the original data.
- Right-click an image card to copy it as PNG.
- After deleting a card, "Undo last removal" in the tray menu restores it once.
- Click an empty spot on the rope to retract it. Tray menu: show, pause capture, search history, settings, undo removal, quit.
- Search: click "Search" on the rope or use the tray menu; type in a separate window to filter live (text, URLs, file names, source names; type and time-range filters; Unicode NFC, case-insensitive).
- When a full-screen app is in front (a game or a presentation), "pop up on new copy" yields; the hotkey still works.
- The first run never starts with Windows and never turns on auto-paste; both are explicit switches.

## ⬇️ Download

- [Latest release](https://github.com/Aswellle/Clothesline/releases/latest): a portable ZIP and an installer.
- The portable ZIP runs right after extraction. The installer offers a Chinese wizard, a custom install directory, a Start menu shortcut, an optional desktop shortcut, and a standard uninstall.
- On first launch, SmartScreen may warn about an "unknown publisher" (the project currently uses a self-signed certificate); choose "Run anyway". See Platform and installation below for why.

## 🪟 Platform and installation

- Windows 11 x64 (developed and tested on Windows 11 23H2; check [Microsoft's .NET support matrix](https://learn.microsoft.com/en-us/dotnet/core/install/windows) for supported Windows versions).
- **Self-contained portable ZIP**: unzip and run; no .NET runtime or developer tools required.
- **Windows installer** (Inno Setup): Chinese wizard, custom install directory, Start menu shortcut, optional desktop shortcut, standard uninstall; installs for all users by default, with a current-user option. Build and signing details: [installer/README.md](installer/README.md).
- The exe and installer are signed with a project self-signed certificate: the signature and timestamp are valid, but the certificate is not publicly trusted, so Windows SmartScreen may still warn about an "unknown publisher" on first run; choose "Run anyway". Public distribution should use an OV/EV code-signing certificate (the build script already supports it, no code changes needed). Please do not disable Defender or SmartScreen for this.

## 🗄️ Where your data lives

```
%LOCALAPPDATA%\ClotheslineDev\
  history.sqlite        # card metadata (WAL mode)
  payloads\<card-id>\   # original format bytes (SHA-256 verified)
  thumbnails\           # image thumbnails
  staging\ logs\        # staging area and privacy-safe logs
```

- Defaults: the 300 most recent entries, 256 MiB total payload, 32 MiB per item, and up to 100 pinned entries; all adjustable in settings.
- Uninstalling (deleting the portable folder) does not remove this data directory; delete it manually to remove your history entirely.

## 🔒 Privacy model (please read)

Clothesline is a **local** app: no account, no server, no telemetry, and it never initiates a network connection.

Before capturing, it checks the system's public privacy markers. If any of them matches, **the whole generation is not read, not stored, and never written to logs in plain text**:

- `ExcludeClipboardContentFromMonitorProcessing`
- `CanIncludeInClipboardHistory` (a DWORD of 0 means no; unreadable payloads are treated as no)
- `org.nspasteboard.ConcealedType` / `TransientType` / `AutoGeneratedType`
- The app's own write-back marker `Clothesline.Internal.v1` (so it never captures itself)
- Conservative keyword rules (password, concealed, transient, secret)

Also available: a global pause, per-type switches (text / images / files), and a process-name exclusion list.

**Boundaries we will not overstate:**

- Windows has no universal marker that identifies every password field. Clothesline can only honor the public markers above and your settings; it **cannot promise it will never capture a password**. When copying sensitive content from a password manager, check that it sets a privacy marker, or use the exclusion list / temporary pause.
- Clearing history and deleting files is subject to SQLite WAL, the file system, and SSD wear leveling; it is **not a forensic-grade secure erase**.
- Clipboard source detection is best-effort: when it fails it shows "Unknown" rather than inventing a name.
- Not every app's private formats can be reproduced 100%; Clothesline stores and writes back only the formats listed above.

## 🛠️ Build from source

```powershell
dotnet restore
dotnet build -c Release
dotnet test  -c Release
dotnet publish src/Clothesline.App/Clothesline.App.csproj -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -o artifacts/portable/win-x64

# installer (requires Inno Setup 6; see installer/README.md)
powershell -ExecutionPolicy Bypass -File installer\build-installer.ps1
```

Stack: C# / WPF / .NET 10 / Win32 P/Invoke / SQLite (`Microsoft.Data.Sqlite`).

## 🚦 Project status

- The current version and change history are in [CHANGELOG.md](CHANGELOG.md) and on the Releases page.
- A desktop behavior is only reported as passing when there is real evidence; unverified items are not presented as passing.
- Maintained by an individual; no fixed release cadence is promised.

## 🤝 Contributing

- Build, test, and commit conventions: [CONTRIBUTING.md](CONTRIBUTING.md).
- Versioning rules: [VERSIONING.md](VERSIONING.md); release steps: [RELEASING.md](RELEASING.md).
- Please report security issues privately; see [SECURITY.md](SECURITY.md).
- Participation means you agree to the [Code of Conduct](CODE_OF_CONDUCT.md).

## ⭐ Support the project

If Clothesline is useful to you, a ⭐ Star on GitHub is the simplest way to help more people find it.

## ⚖️ License

MIT, see [LICENSE](LICENSE). Third-party components and PaddleOCR model sources: [NOTICE.md](NOTICE.md).
