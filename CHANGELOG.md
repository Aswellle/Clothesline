# Changelog

All notable changes to this project are documented here.
Format based on Keep a Changelog; versioning follows [SemVer](VERSIONING.md).

## [Unreleased]

### Changed

- Dependency upkeep: Microsoft.Data.Sqlite 11.0.0 (SQLitePCLRaw 3.0.5),
  Paddle.Runtime.win_x64 3.4.0, Microsoft.NET.Test.Sdk 18.12.0 (includes the
  CVE-2026-105544 fix), xunit.runner.visualstudio 4.0.1, plus
  actions/checkout v7 and actions/setup-dotnet v6. No behavior change: all
  unit tests, the persistence/retention end-to-end suite and the OCR
  end-to-end suite pass on the new versions.

## [0.2.1] - 2026-11-30

### Fixed

- Drag-out image file names now carry eight hex digits of the per-drag
  session instead of four. Two drags at the same displayed second had a
  1/65536 chance of minting the same name and raising the Explorer
  replace/skip dialog that blocks later drops into that folder; the release
  gate caught the collision. The regression test now asserts the wider
  suffix.

## [0.2.0] - 2026-11-30

### Fixed (2026-11-29 second review round: all 51 findings)

A three-lens (code quality / product UX / security) workflow review produced
50 independently confirmed findings plus 1 that needs a human call; all are
addressed here, one focused commit each:

- **Crashes and functional failures**: prose ending in ")" no longer throws
  out of colour parsing (it used to abort the capture and make such text
  permanently uncapturable); the listener auto-restart deadlock is gone
  (BeginInvoke instead of a blocking Invoke); the low-level chord hook read a
  non-existent `LLKHF_CONTROL` bit, so the ADR-015 UWP-fallback hotkey never
  fired — Ctrl state now comes from GetAsyncKeyState; hotkey re-registration
  now runs on the hotkey thread (it always failed cross-thread, so changing
  the shortcut in settings never took effect); the tray stop signal survives
  the popup-menu modal loop; maximized windows are no longer mistaken for
  fullscreen.
- **Data integrity**: retention limits now govern the unpinned history only —
  pinned payload over budget could previously wipe all unpinned history on
  every capture with no convergence; thumbnails shared by content hash are
  kept while any surviving card references them; the payload read and delete
  paths are both anchored to the payloads directory (a corrupted row could
  otherwise read `history.sqlite` out as a card payload or delete arbitrary
  files under the data root); the startup orphan sweep skips a locked file
  instead of failing startup; capture compensation keeps the root-cause
  exception; unknown clip kinds are skipped instead of rendered as text;
  non-positive retention settings fall back to defaults.
- **Image handling**: V4/V5 DIB headers no longer double-count bitfield
  masks (legal CF_DIBV5 images used to fail decoding); the DIB validator and
  wrapper now agree on the 40-byte BITFIELDS layout; PNG validation requires
  the first chunk to actually be IHDR (fake dimensions could bypass the
  pixel cap and the decode-size limits); text preview truncation never splits
  a surrogate pair.
- **Threading**: the startup catch-up runs as the capture worker's first item
  (off the UI thread, still strictly ordered); OCR backfill, worker start,
  OCR result writes, settings writes, manual-monitor memory, image preview
  decode/encode and dropped-bitmap PNG encoding all move off the UI thread;
  dropped-bitmap extraction itself stays on the UI thread where the STA data
  object lives — which also fixes valid drops being reported as
  "no recognisable content".
- **UX**: clicks on the search list's blank area no longer copy a row and
  close the window; the result count follows reloads/deletes/pins; the
  pin-cap rejection gets visible sticky feedback; search/settings/full-text
  windows now follow the dark theme (application-level brushes replace the
  window-local ones that shadowed them); the image preview's pan/zoom no
  longer hijacks the scrollbars; a rejected hotkey change restores the UI;
  manual OCR keeps sticky progress and result feedback for the whole run;
  the preview window acknowledges the request while decoding; the full-text
  button keeps its label (status moved to its own line); the preview's info
  line is no longer overwritten by copy/save status; retention inputs state
  their valid ranges.
- **Tests and build**: E2E negative paths wait for log decisions or FIFO
  sentinels instead of fixed sleeps (and the host disables startup catch-up
  for isolation); coordinator tests synchronise on outcomes; hotkey tests use
  unlikely chords instead of the app's default; the vacuous retention,
  thumbnail, smoke and always-true E2E assertions are replaced by real ones;
  delete/undo/clear orchestration is extracted into a tested helper; the
  product version has a single source (Directory.Build.props) and the
  installer name/version follow it; `.editorconfig` covers the XML project
  files with 2-space indents; a PFX without a password fails with the real
  reason. E2E acceptance: 51/51 pass with the real clipboard (opt-in).

### Fixed (2026-11-28 full-codebase review round)

A whole-repository review (one agent lane over the WPF app layer plus a
manual pass over Core, the Win32 interop layer, storage and the installer
scripts) produced 20 findings; all of them are fixed here, one focused commit
each:

- A failure while starting the tray icon thread (for example the taskbar not
  being ready at autostart) crashed the whole process; the tray now degrades
  to running without an icon and reports the reason to the log, and the hotkey
  service reports abnormal message-loop exits the same way.
- The capture worker no longer dies silently: a fatal loop exception is now
  written to the capture diagnostic log instead of disappearing.
- Several operations no longer block the UI thread: first-use loading of the
  OCR engine, native-resolution decode and PNG encode in the image viewer,
  the SQLite writes for OCR results, settings saves and the manual-monitor
  memory, and payload staging for drops (whose OLE data extraction stays on
  the UI thread where the STA data object lives, fixing valid drops being
  misreported as "no recognisable content").
- The settings window's save handler contains its failures in an error
  dialog instead of crashing the process through an unobserved async-void
  path; every shelf card action now goes through the guarded wrapper, with
  cancellation exempted from the failure toast.
- Full-text copy goes through the shared clipboard write-back path (internal
  marker, background thread) instead of WPF's Clipboard.SetText, so the app
  no longer recaptures its own copy as a fresh generation.
- Data-hardening: unknown clip kinds in the database skip their row instead
  of rendering as invented text cards; malformed payload paths normalize to
  the documented rejection; non-positive retention settings fall back to the
  shipped defaults instead of letting a corrupt row wipe the history; the
  drag-temp cleanup and the OCR worker's failure path can no longer strand
  state or mislead at startup.
- UX corrections: the search list's visual selection follows programmatic
  and keyboard navigation (the view model now raises change notifications),
  original source paths are probed once per search session so dead network
  shares cannot stall every keystroke, and all element-level color literals
  across the five windows are routed through named theme brushes (values
  unchanged; decorative pin-art gradients stay by design).
- The DIB-to-BMP wrapping arithmetic lives in one shared Core function
  instead of two drifting copies, and the shelf's deferred-hide release is
  an instance event rather than a static root that pinned the host window
  for the process lifetime.

### Changed (2026-11-19 OCR model trim)

- The installer and portable build now drop the OCR models the shipping engine
  never loads: the app initialises PaddleOCR with `OCRModelConfig.Default`
  (PP-OCRv6 small detection + recognition, PP-OCRv5 mobile direction
  classifier, `ppocr_keys.txt`), so the V5 mobile, V6 tiny, English and SLANet
  table models the NuGet package also ships are deleted from the payload
  before packing (`installer/trim-ocr-models.ps1`, wired into
  `build-installer.ps1`). The trim set was verified behaviourally: with
  exactly those items removed, all four OCR acceptance tests still pass
  against the real engine, and the full 497-test suite stays green. Setup
  size drops from 178.6 MB to 140.5 MB; the installed footprint shown by the
  wizard drops from 541.3 MB to 499.0 MB, and its space note now quotes the
  measured OCR share (~350 MB) instead of the earlier underestimated 220 MB.

### Fixed (2026-11-19 settings sizing and installer note)

- The settings window now opens at 620 DIP wide with the same minimum width:
  the privacy section's two-column layout (switches + live preview card)
  needs about 572 client DIP, so the previous 520-wide default clipped the
  preview card and switch labels, and the 440 minimum let users resize into
  truncation. Vertical resizing still works — the panel scrolls, nothing is
  hidden.
- The installer's directory page now explains where the 541 MB disk-space
  requirement comes from: roughly 220 MB is the bundled PaddleOCR inference
  engine and models for on-device image text recognition used by search —
  it runs locally only, is off by default and never uploads anything.

### Added (2026-11-18 installer and app icon)

- Windows installer built with Inno Setup 6, in Chinese: the user can pick any
  installation directory, chooses between all-users and per-user install, gets
  a Start Menu shortcut and an optional desktop shortcut, and uninstalls
  through Windows Settings. User data under `%LocalAppData%\ClotheslineDev`
  is intentionally kept on uninstall. The wizard warns and can close a running
  instance before installing.
- A build script publishes the self-contained payload, signs
  `Clothesline.App.exe`, compiles the installer, signs the setup and prints its
  SHA-256. Signing uses a project self-signed certificate by default and
  accepts a PFX or a store thumbprint for a CA-issued certificate; SHA-256
  digests are used and timestamps are added when the timestamp server is
  reachable.
- The application icon is generated from the brand artwork (left variant) into
  a ten-resolution ICO (16, 20, 24, 32, 40, 48, 64, 96, 128, 256) with a
  transparent background, and drives the executable, title bar, taskbar and
  tray. The tray loads the frame matching the current notification-area size
  instead of scaling a single bitmap, so it stays sharp at 125–200% DPI.

### Fixed (2026-11-16 full-type live round)

- A clipboard file list over the 100-path limit now reports "一次复制的文件
  超过 100 个，未采集" instead of the misleading "内容过大" message. The
  decision-to-text mapping moved to Core (`CaptureFailureText`) with three
  unit tests covering the path limit, a genuinely oversized payload and a
  read failure. Found by copying 101 files during the live file-type
  walkthrough.

### Added (2026-11-14 drag ghost)

- Card drags now carry an Explorer-style preview stuck to the cursor for the
  whole drag (ADR-014): a semi-transparent panel showing the thumbnail plus
  size for images, a type-coloured mini cover with name/count for files, the
  swatch for colours and the first preview line for text/links, with the kind
  badge underneath. It follows the cursor at the display's DPI, flips to the
  other side near screen edges and never leaves the monitor. The window is
  click-through (`WS_EX_TRANSPARENT|WS_EX_NOACTIVATE`), so it can never
  intercept the drop, steal focus or show up in alt-tab.
- The ghost is rendered from the same privacy-filtered card projection as the
  shelf card: hidden thumbnails become the redacted placeholder, hidden file
  paths reduce the ghost to "N 个文件" with a generic badge, and hidden
  previews render no body text at all.
- Placement is pure math (`DragGhostPlacement`, 8 unit tests), ghost content
  is a tested projection (`DragGhostContent`, 14 unit tests), and the window
  itself has STA smoke tests for theming, show/close and the double-end guard.

### Fixed (2026-11-14 drag ghost live round)

- The first drag-out used to silently kill every later drag: the OLE loop
  swallows the mouse-up (it lands on the drop target, not the card), so the
  drag-in-progress flag never reset. The drag path now resets it at a
  background dispatcher priority, after any genuinely queued mouse-up has
  had its input-priority chance to consume the gesture. Found by live
  coordinate-injection verification.

### Fixed (2026-11-13 second live-run round)

- Dark theme no longer flashes a hardcoded white rectangle around image
  thumbnails; the backdrop follows the surface brush.
- Card header badges (类型/代码/已脱敏/置顶/富文本) no longer run underneath
  the timestamp; the header is now a two-column layout with a width-capped
  badge row.
- A superseded one-level undo no longer leaks the previous removal's
  thumbnail file for the whole session; the thumbnail now goes with its
  payload files (both the supersede path and the recapture-while-undoing
  path).
- Search rows show a "文字识别" badge on images whose text was recognised
  locally, so a text query matching a picture explains itself; the badge is
  projection-tested to appear only for images with OCR text.

### Added (2026-11-13 acceptance tooling)

- The full real-machine acceptance matrix (scenarios, per-case expectations,
  edge cases) with the recorded results and evidence of the 2026-11-13 live
  walkthrough.

### Fixed (2026-11-13 live-run + review round)

- The shelf no longer disappears out from under its own popups, and a modal
  confirmation can no longer lose its owner. Hold rules moved into a tested
  state machine (`ShelfHoldState`): card-menu holds are identity-checked
  (each open is a new x:Shared=False instance, so a late Closed from a
  replaced menu cannot release the live one), modal holds are depth-counted
  (nested confirmations release in order), a hide requested while held is
  deferred and replayed when the last hold releases, and hiding resets the
  pointer flag (a hidden window gets no MouseLeave).
- Destructive confirmations ("删除", "清空未置顶历史") are owned by the window
  the user is looking at (`ChooseConfirmOwner`: search before shelf; a window
  mid exit-fade never owns), and the shelf is held while the box is up.
  Previously an ownerless box opened from the topmost, non-activating shelf
  could open behind the foreground app, so clearing unpinned history silently
  never ran.
- Six warning call sites dropped a dead `sticky` flag the policy silently
  ignored; `ToastPolicy.For` is now the single presentation authority and the
  presenter derives its hint from the resolved presentation instead of a
  hardcoded parameter.
- OCR copy/recognition fire-and-forget tasks report failures through the
  status toast instead of vanishing as unobserved exceptions.

### Added (2026-11-13 ocr-ux round)

- OCR becomes actionable: image cards gain "识别图中文字" (works on demand
  even with background OCR off, results join search) and "复制识别文字"
  (copies the recognised text); enabling OCR in settings backfills existing
  image cards (bounded to 200).
- The status toast has a real lifecycle: severity categories (success/info/
  warning/failure) with tuned durations, click-to-dismiss on every toast, and
  a "点击关闭" hint on persistent failures — which now hold the shelf for at
  most 30 seconds instead of indefinitely. The toast is a plain strip of text
  with no severity colour bar; persistence is the severity signal.
- Acceptance tests stopped hosting WPF: the OCR fixture is a 4.7 KB checked-in
  PNG, settings are seeded through `SettingsStore` instead of a hand-written
  JSON literal, and an engine skip/failure fails the OCR test immediately with
  the log line rather than after a 120s timeout. The STA pump moved into a
  shared `StaHarness`.
- Event-sequence tests for the hold machine and owner precedence
  (`ShelfHoldStateTests`), the clear-unpinned storage contract, and OCR E2E
  cases for recopy-refresh and payload-untouched-by-recognition. The negative
  OCR E2E now proves the worker never ran by asserting the log carries no
  "ocr:" category line at all, instead of a fixed sleep.

### Added (2026-11-13 ocr round)

- Image text search: an opt-in background worker
  recognises text in newly captured image cards with Baidu's open-source
  PaddleOCR models (bundled, fully on-device) and stores it in the local
  history; search now matches the words inside images. Schema v2 adds the
  `ocr_text` column with a tested v1→v2 upgrade path. Native runtime
  failure degrades gracefully — capture and every other feature are
  unaffected. Off by default; pixels never leave the machine.

### Added (2026-11-13 file-type coverage round)

- File-kind badges now cover 15 families and 130+ extensions (new groups:
  电子书, 设计, 字体, 数据, 镜像, 3D; plus log/toml/avif/nef/m4v/opus/tgz/
  zst/jar/deb/php/swift/gradle/ipynb/bat and friends), each with its own
  cover colour locked by tests.
- File lists with more than three distinct types show a "…更多" overflow
  marker instead of silently dropping the remaining type information.
- Colour cards can now be dragged out as their original token; drag payloads
  for every card kind are covered by contract tests over fake storage.

### Added (2026-11-13 e2e round)

- Five new real-clipboard E2E cases: whole-text colour capture, text+PNG+HDROP
  priority, folder paths in a file drop, and the 100-path file-list limit in
  both directions (captured at 100, rejected at 101).

### Added (2026-11-12 P2 first batch)

- Colour cards: a whole-text colour token (`#RGB/#RGBA/
  #RRGGBB/#RRGGBBAA`, `rgb()/rgba()/hsl()/hsla()`, 27 common CSS names,
  `transparent`) is captured as a new `ClipKind.Color` card with the canonical
  form as its title and a real colour swatch on the card. Hiding the preview
  turns the swatch neutral — the colour cannot leak through it. Search gains a
  "颜色" type filter.
- Code presentation: a two-signal heuristic recognises code-like text (JSON,
  HTML/XML, SQL, C#, Python, JavaScript, CSS, Shell) and labels the card
  "代码 · 语言" with a monospace preview. Presentation only — the stored kind
  stays Text, and hiding the preview also hides the language label.
- Monitor layout memory: the tray's "显示晾衣绳" remembers the display it was
  asked onto (persisted in settings) and returns there on the next manual
  show; capture-triggered shows keep following the foreground window, and an
  unplugged display falls back gracefully.

### Fixed (2026-11-12 e2e round)

- Capture failures (oversize content, unreadable clipboard) wrote their sticky
  toast onto the hidden shelf window, so the user never saw the reason; the
  failure path now goes through the app wrapper and brings the shelf on screen
  first. Found by live testing, covered by the expanded E2E matrix.
- A card whose payload is unavailable no longer renders the "内容已模糊"
  redaction bars — it only shows the unavailable warning, since promising a
  blurred original would be false.

### Added (2026-11-12 e2e round)

- Seven new real-clipboard E2E cases: text+PNG and text+HDROP classification
  priority, >1 MiB text rejection, empty file-drop rejection, a 30-file list
  keeping every path, file-list deduplication, and a CF_DIB writer round trip.
- New unit/integration tests: settings persistence round trips, `MaskUrl` and
  hidden-content-style parsing edges, and redaction boundary cases.

### Changed (2026-11-12 settings & privacy round)

- The settings form scrolls in 30-DIP eased steps instead of the platform's
  three-line jump, and a wheel tick over a ComboBox now scrolls the page rather
  than silently changing that option.
- Privacy display now separates always-visible structural metadata (card type,
  time, pin/availability, file count, rich-text marker) from hideable content
  (source app, text/link body and host, file names/paths, media pixels, URL
  query); the settings panel presents the two groups explicitly.
- Hidden text renders as decorative blurred bars or disappears entirely,
  depending on the new "隐藏文本的呈现" choice. The real string is never drawn
  or exposed to accessibility, so the blur cannot be reversed from the UI.
- Hiding the source removes the source row instead of showing a placeholder;
  hiding a link's content also hides its host; hiding file names keeps only the
  count, a neutral cover and a "文件名已隐藏" hint.
- File cards use a type-coloured cover placeholder (PDF/文档/表格/演示/图片/
  音视频/压缩包/安装包/代码) with a stacked back sheet for multi-file lists and
  a neutral fallback when file names are hidden. Source files are never read.

### Fixed (2026-11-12 settings & privacy round)

- The "已脱敏" marker was applied to every card whenever any privacy switch was
  off; it is now scoped to the card type (text/link preview, file names, or
  image pixels) so an image-only setting no longer labels text cards.

### Changed (2026-11-12 architecture watch close-out)

- `CardCopyService` now consumes `IClipRepository`/`IPayloadStore` instead of
  concrete storage types, and its nine unit tests cover valid, corrupt,
  deleted, writer-failure, PNG-export and text-fallback outcomes.
- The shelf status toast moved into `ShelfToastPresenter`, which owns the text,
  visibility, single dismissal timer and sticky flag; the window only decides
  when to recompute auto-hide.
- The card context menu is defined in window resources (`x:Shared="False"`)
  with tag-based groups for text-only and image-only entries; code-behind only
  supplies the card and toggles visibility, and the pin header flips in place.
- Drop ingestion moved into `ShelfDropIngestion` (five tests with a fake
  history sink): empty drops, rejections and storage exceptions produce a
  sticky status, while cancellation is not reported as a failure.

### Fixed (2026-11-12 architecture watch close-out)

- "复制为 PNG" selected any stored format that was not DIB/DIBV5 as PNG bytes;
  it now exports only PNG or DIB/DIBV5 representations.

### Changed (2026-11-12 architecture cleanup round)

- Cards and search rows now share one privacy projection (`ClipProjection`), so
  masking rules cannot drift; file-list JSON is parsed once per projection and
  the discreet mode no longer shows file-type badges.
- Drag-drop payload reconstruction moved out of the Application class into
  `ShelfDropPayloads` with tests for files, text, both, bitmap and empty input.
- Copy outcomes are a typed `CopyResult`; sticky toasts and auto-paste gating
  use `Succeeded` instead of matching display strings.
- Shelf panning lives in `ShelfScrollController`: chevrons, wheel and touchpad
  swipes share one eased scroll with proper cancellation, and the step comes
  from the realized card width (Core `ShelfScrollMath` is unit-tested).
- A sticky failure now pauses auto-hide and always brings the shelf on screen,
  so it cannot vanish before it is read.

### Added (2026-11-12 full-text & polish round)

- Text and link cards gain a "查看全文" action: a read-only window with the
  complete content, a character count and a copy-all button (Esc closes,
  Ctrl+C copies the selection). The text loader is shared by copy, drag and
  the viewer so the three paths cannot drift.
- The settings window has a "跳转到" section navigator; the image viewer's
  transform buttons are labelled (左转/右转/横翻/竖翻).

### Fixed (2026-11-12 full-text & polish round)

- Double-clicking an image card no longer copies first and previews second;
  the copy waits just past the double-click window and is cancelled by the
  second click.
- Sticky failures (capture rejected, hotkey registration) now bring the shelf
  up with the message instead of writing it onto a hidden window, and the
  empty-state hint follows the configured hotkey.
- The search window keeps the selected row (by id) after pin/delete refreshes.

### Fixed (2026-11-12 review round)

- New captures kept disappearing once the visible strip reached its 60-card
  window; the window now slides (oldest evicted, removal promotes the first
  hidden card) and is locked by view-model tests in a new App test project.
- Touchpad swipe panning read the pointer's screen Y as the wheel delta from
  the wrong message parameter; the delta now comes from wParam.
- Auto-paste success ("已粘贴到 …") no longer sticks to the screen like a
  failure; the toast uses a single timer so a stale success tick cannot hide
  a newer sticky failure.
- Delete in the search window only deletes a row when the query box is empty,
  and the delete confirmation defaults to Cancel; deleting an already-gone
  card no longer opens a dialog or overwrites the pending undo slot.
- Tray "显示晾衣绳" repositions the shelf to the current monitor even when it
  is visible elsewhere (capture bursts keep holding the pose), and the search
  handoff waits on a shared fade-duration constant instead of a magic 170 ms.
- Pinning a card updates the strip surgically instead of rebuilding it;
  rope preset order is an explicit contract and the drag export name documents
  its last-copy semantics.

### Fixed (2026-11-12 gesture & stability round)

- Copying while the shelf is already open no longer replays the entrance
  animation or snaps the strip back to the newest card — the shelf holds its
  pose during bursts of copies.
- Card inserts now update the visible strip surgically instead of rebuilding
  it, which removes the scroll-offset drift and visual jitter behind the
  shake reported during capture.
- The edge chevrons step one card slot (268 DIP) per click instead of most of
  a viewport.
- Touchpad two-finger horizontal swipes (WM_MOUSEHWHEEL) pan the card strip.
- Entrance/exit motion tightened: 200 ms in from -12 px, 140 ms out to -8 px.

### Added (2026-11-12 media & colour round)

- Media cards drag straight into chat windows and file managers: image cards
  export a friendly-named PNG (图片_yyyyMMdd_HHmmss_xxxx.png) carrying both
  CF_HDROP and bitmap formats; video and other files drag as their original
  paths. The dragged card dims and shrinks slightly while held.
- Image cards can show a neutral "媒体预览已隐藏" placeholder instead of the
  real thumbnail when the privacy switch is off (copy and drag still use the
  original data).
- Six low-saturation rope colour presets (walnut default, indigo, pine, wine,
  plum, graphite) selectable in settings, applied live and per light/dark.
- File cards badge their content by extension (PDF, 文档, 表格, 演示, 图片,
  音视频, 压缩包, 安装包, 代码) with a generic fallback for unknown types.

### Added (2026-11-12 interaction round)

- The shelf reveals off-screen cards: edge chevrons appear only when content
  sits out of view, the mouse wheel scrolls the strip smoothly from anywhere
  over the shelf, and every show starts at the newest card (ScrollHints
  covered by unit tests).
- Hovering the shelf pauses the auto-hide countdown; leaving resumes it.
- The search window takes over with a graceful handoff: the shelf finishes
  its exit before the panel eases in (respecting system animation settings).
- Search rows can be pinned (Ctrl+P) and deleted (Delete, with confirmation
  owned to the panel) from the keyboard; rows show a pinned badge, a
  missing-files badge and a full-text tooltip; footer hints use user language.
- Failure toasts (copy failure, pin limit, listener stopped, restore failure)
  stay until the next action or the shelf hides; success toasts auto-dismiss.
- The tray menu shows the current hotkey ("显示晾衣绳（Ctrl+Alt+V）") and the
  empty state mentions wheel/chevron scrolling and right-click management.

### Fixed (2026-11-12 demo round)

- Deleting a card no longer deletes its payload files immediately, so the tray's
  one-level undo restores the content instead of a content-less row; older
  removals are still purged by the next removal and the startup orphan sweep.

### Added (2026-11-11 card & privacy round)

- Cards are pinned with a skeuomorphic metal tack (dome, highlight, collar,
  needle through the rope) instead of a ring.
- Shelf appearance and dismissal animate (220 ms in, 150 ms out) with a
  configurable inactivity auto-hide (off/3/5/8/15 s) that defers to reduced motion.
- Privacy display switches: hide source app, hide text/URL preview, hide image
  thumbnails, mask URL query/fragment, and hide file paths (count only).
- The image viewer opens at physical 1:1 when the display can show the whole
  image, so screenshots stay pixel-sharp.

### Fixed (2026-11-11 card & privacy round)

- Thumbnails never rendered: the resolver accepted only a bare file name while
  the database stores `thumbnails\<hash>.png`; resolving and deleting now accept
  the stored form and reject anything outside the thumbnails directory.
- Clipboard sources showed "Idle" when the clipboard had no owner window; the
  capture now falls back to the foreground process, and legacy Idle rows render
  as 未知来源.
- The settings window could open taller than the work area; it is clamped now.

### Added (2026-11-11 viewer & UI round)

- Built-in image viewer with physical-pixel 1:1 and fit modes, Ctrl+wheel zoom,
  drag pan, 90° rotation, flips, copy-as-PNG and save-as-PNG, plus a checkerboard
  canvas for transparency and keyboard shortcuts (0/1/+=/R/Ctrl+C/Ctrl+S/Esc).
- Each card kind now has a distinguishable preview: link host plus URL, image
  thumbnail with outline and size badge, file name/count with a "files missing"
  warning, and a rich-text badge for HTML/RTF captures.
- A metal connector ring hangs every card from the rope above its clothespin.
- Search rows show type, source, time and missing-file warnings, a live result
  count, and report the copy outcome through the shelf toast instead of a modal.
- Settings are regrouped with help text, a primary save action, input clamping
  and a shortcut to the data folder.

### Fixed (2026-11-11 viewer & UI round)

- The image viewer claimed 100% while rendering at the monitor's DPI scale; 100%
  now means one image pixel per physical pixel, and fit never upscales.
- Copying from the viewer failed because the clipboard owner handle was queried
  from a background thread; the handle is captured on the UI thread.
- The connector ring was clipped by the card scroller; ring and clothespin now
  live inside the template bounds.
- The E2E clipboard driver now retries while another process briefly holds the
  clipboard instead of failing the rapid-copy scenario.

### Added (2026-11-11 E2E round)

- End-to-end acceptance suite (34 tests) over the shipping app process: real
  clipboard, isolated data root, real SQLite; opt-in via
  `CLOTHESLINE_REAL_CLIPBOARD_TESTS=1`.
- Test/automation entry points: `--data-root`, `--e2e-headless`, `--e2e-ready`,
  `--quit-after`, `--show-shelf`, `--open-search`, `--open-settings`.

### Fixed (2026-11-11 E2E round)

- Real multi-format copies (e.g. `Set-Clipboard`) were dropped as stale before
  capture; the coordinator now follows sequence advances instead of discarding.
- Search window crashed at load because a filter selection change fired before
  the view model existed.
- Card template overlapped the "unavailable" label with the preview text and
  rendered link cards blank; previews now show for both Text and Link kinds.
- Card colours used static resources, and the saved theme was never applied at
  startup; brushes are dynamic and the shelf applies the theme when created.
- Newly captured cards were inserted above pinned cards; pinned cards stay first.
- Image preview, search and settings windows opened behind the topmost shelf and
  could sit partly off-screen; they are now topmost, foregrounded and clamped.

### Added (2026-11-11 completeness round)

- Opt-in automatic paste: on card click the app restores the recorded foreground
  target (window/PID validation, UIA password-field guard) and injects Ctrl+V;
  copy-only remains the fallback and the default is off (ADR-009).
- OLE drag in and out for all card kinds: text and links drag as text, file cards drag
  as a file list, image cards drag a temporary PNG (stale temp files cleaned up);
  dropping files, text or bitmaps onto the shelf captures them through the same pipeline.
- Undo of the most recent card removal from the tray menu.
- Search window filters by content type and time range.
- Full-size image preview (double-click or context menu) and copy-as-PNG.
- Auto-show now yields to exclusive-fullscreen foregrounds; hotkey keeps working.

### Deferred (ADR-010)

- P2 items stay feedback-driven: OCR search, tag boards, color/code cards,
  image annotation, per-monitor independent shelves and monitor layout memory.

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

### Fixed (2026-11-11 review round)

- PNG capture now rejects payloads declaring more than 80 megapixels before
  any decode; thumbnails decode directly at the capped size.
- Availability display checks no longer hash full payloads; repository reads,
  history mutations and copy preparation run off the UI thread.
- Enforced the per-generation 32 MiB total payload budget during reads.
- Fixed integer overflow in DIB stride math for extreme widths.
- Thumbnails are garbage-collected on startup, delete, clear and retention.
- The clipboard lock is released before the owner process is resolved;
  EmptyClipboard failures abort the write; writes use the listener window as owner.
- Stop signals wait for worker thread id publication (no shutdown hangs).
- The capture worker runs a blocking loop so disposal quiesces in-flight work;
  listener shutdown is now diagnosed with bounded automatic recovery.
- User-relevant capture failures (clipboard busy, oversize) surface as visible feedback.
- The exclusion list normalizes process names ("notepad.exe" ≡ "notepad").
- The capture pipeline moved behind Core storage interfaces with unit tests;
  staged payloads are fsynced before promotion; schema-format loading is scoped.

### Security

- Content of rejected/private clipboard generations is never read, stored or
  logged; logs carry decision codes only.
