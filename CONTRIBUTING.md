# Contributing

## Workflow

1. Read `docs/README-devdocs.md` and the relevant spec in `docs/` before
   changing behavior. The specs are the baseline; conflicts go through
   `docs/DECISIONS.md` (ADR) first.
2. Keep changes small and focused; each commit must compile.
3. Commit messages describe the actual change, e.g.
   `feat(clipboard): capture Unicode text`, `fix(storage): clean orphaned payloads`.
   No priority/batch/phase tags.
4. Add or update tests with every behavior change:
   - Core unit tests (pure logic; no system clipboard access)
   - Storage integration tests (temp directories)
   - Windows API tests (never touch the user's real clipboard)
5. Real-desktop acceptance items must be marked honestly — never claim a
   desktop behavior is verified without evidence.

## Rules

- No new dependencies without an ADR entry.
- No `catch { }` around system APIs; convert failures into explicit results.
- Never log clipboard content, URL tokens, file paths or window titles.
- Never write tests that silently overwrite the user's system clipboard.
