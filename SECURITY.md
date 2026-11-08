# Security Policy

## Reporting

Please open a GitHub issue for non-sensitive problems. For sensitive reports
(privacy leaks, clipboard content exposure), contact the maintainer privately
before public disclosure.

## Scope and guarantees

- Clothesline is a local desktop application: it makes no network connections,
  has no account system and collects no telemetry.
- Clipboard payloads are stored unencrypted under `%LOCALAPPDATA%\ClotheslineDev`.
  Local storage is not a substitute for encryption at rest; see README privacy
  notes for the exact boundary.
- Logs are structured and privacy-safe: they contain decision codes and error
  types only, never clipboard content, URL tokens, file paths or window titles.
- The MVP does not support arbitrary clipboard formats or pass-through of
  unknown data objects.

## Supported versions

Security fixes target the latest release on the main branch.
