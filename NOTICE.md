# NOTICE

## Third-party components

| Component | Version | License | Use |
|---|---|---|---|
| Microsoft.Data.Sqlite (+ SQLitePCLRaw.bundle_e_sqlite3, SQLite) | 11.0.0 (SQLitePCLRaw 3.0.5) | MIT | SQLite storage |
| .NET 10 runtime (self-contained publish) | 10.0.x | .NET License | Application runtime |
| PaddleOCRSharp | 6.2.0 | Apache-2.0 | Local OCR engine wrapper (optional feature) |
| Paddle.Runtime.win_x64 | 3.4.0 | Apache-2.0 | PaddleOCR native CPU inference runtime |
| Microsoft.NET.Test.Sdk (test only) | 18.12.0 | MIT | Test host |
| xUnit.net (test only) | 2.9.3 | Apache-2.0 | Test framework |
| xunit.runner.visualstudio (test only) | 4.0.1 | Apache-2.0 | Test adapter |

SQLite is public domain. The bundled e_sqlite3 native binary is distributed
under the SQLite blessing / public-domain terms via SQLitePCLRaw.

## PaddleOCR models and runtime

The optional image-text-recognition feature bundles Baidu's open-source
PaddleOCR PP-OCR models and the CPU inference runtime via the PaddleOCRSharp
NuGet package (Apache-2.0, upstream:
https://github.com/raoyutian/PaddleOCRSharp). Recognition runs entirely
on-device: image pixels are never sent anywhere, and the recognised text is
stored only in the local history database. The feature is off by default and
can be disabled in settings; when the native runtime cannot initialise, OCR
degrades gracefully and all other features are unaffected.

## Fonts and system assets

- Segoe MDL2 Assets / Segoe UI glyphs are referenced from the Windows system
  fonts at runtime and are not redistributed with this project.
- The tray icon uses the stock application icon; no third-party artwork is
  bundled.

## Attribution

The product concept ("clipboard clothesline") was inspired by public
descriptions of ClipLine and related projects. All code in this repository is
an independent implementation written from scratch; no source code, images,
icons or brand assets were copied from any reference project.
