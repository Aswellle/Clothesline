# ADR-009: Click-to-paste with foreground restoration (opt-in)

## Context

docs/01 §8 lists "点击卡片自动粘贴" as a setting whose default is off ("MVP 只回写剪贴板"),
and ADR-005 kept the MVP copy-only because automatic pasting needs focus restore,
target validation and input-injection safeguards. The completeness request now asks
for the P1 feature; the documented procedure (docs/10, docs/11) is to decide it in a
dedicated ADR before implementation, keep it opt-in, degrade to copy-only on any
doubt, and mark real-desktop acceptance items honestly.

## Decision

1. Auto-paste ships **disabled by default**; a single settings toggle enables it.
2. On card click with the toggle on, the sequence is:
   write the stored formats to the clipboard → validate the recorded foreground
   target (HWND still exists, PID unchanged, not one of our own windows, focused
   element is not a password field) → restore the target to the foreground →
   inject Ctrl+V via SendInput → report the actual outcome.
3. Status strings must distinguish "已复制到剪贴板" / "已粘贴到 <来源>" /
   "已复制（目标已变化，未自动粘贴）" / "已复制（目标为密码框，未自动粘贴）".
   Copy-only is always the fallback; we never report pasted unless SendInput ran.
4. The recorded target is captured at shelf-show time (ForegroundTargetTracker)
   and never includes window titles, control text or clipboard content.
5. Real-desktop acceptance (focus restore across elevation/UWP/remote desktop)
   remains a 待实机 item; the feature is marked experimental in the README.

## Consequences

- SendInput is now present in the codebase behind the opt-in toggle; the
  "no automatic pasting" MVP statement in the README is updated to
  "自动粘贴默认关闭，需在设置中开启".
- Password-manager targets are protected only when they expose the UIA
  IsPassword property — the README privacy notes must not overclaim.
- Copy-only remains reliable regardless of paste success.
