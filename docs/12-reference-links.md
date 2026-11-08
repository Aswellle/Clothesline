# 12 · 参考资料与竞品仓库

## 原始产品

- ClipLine: <https://github.com/xygkevin/ClipLine>
- ClipLine README: <https://github.com/xygkevin/ClipLine/blob/main/README.md>
- ClipLine LICENSE (Apache-2.0): <https://github.com/xygkevin/ClipLine/blob/main/LICENSE>
- ClipLine source model `ClipItem.swift`: <https://github.com/xygkevin/ClipLine/blob/main/Sources/ClipLine/ClipItem.swift>
- ClipLine `ClipStore.swift`: <https://github.com/xygkevin/ClipLine/blob/main/Sources/ClipLine/ClipStore.swift>
- ClipLine `ClipArchive.swift`: <https://github.com/xygkevin/ClipLine/blob/main/Sources/ClipLine/ClipArchive.swift>

ClipLine 是 macOS 剪贴板晾衣绳，不是截图专用工具。其公开 README 提供文本、链接、代码、颜色、图片、文件、来源应用、搜索、OCR、置顶、标签板和本地 SQLite 等产品能力说明。

## Windows 对照项目

- ClipBoardLine: <https://github.com/orkunisitmak/clipboardline>
- ClipBoardLine Windows guide: <https://github.com/orkunisitmak/clipboardline/blob/main/windows/README.md>
- Snapline: <https://github.com/mohabujubara/snapline>
- Clothesline: <https://github.com/quaner1234-cmd/clothesline>

ClipBoardLine 是最直接的 Windows 功能竞品，采用 Electron/Windows 原生辅助模块，展示了 clipboard privacy policy、sequence race 检测、internal marker 和 foreground target 管理等实现思路。Snapline/Clothesline 偏截图晾绳，主要参考它们的 WPF/Win32 窗口、DPI、透明 hit-test 和图像格式边界。

## Microsoft 官方资料

- Clipboard overview: <https://learn.microsoft.com/en-us/windows/win32/dataxchg/clipboard>
- Using the Clipboard: <https://learn.microsoft.com/en-us/windows/win32/dataxchg/using-the-clipboard>
- AddClipboardFormatListener: <https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-addclipboardformatlistener>
- .NET on Windows install/support matrix: <https://learn.microsoft.com/en-us/dotnet/core/install/windows>
- .NET support policy: <https://dotnet.microsoft.com/en-us/platform/support/policy>
- WPF what's new: <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/whats-new/>
- Per-Monitor DPI-aware WPF: <https://learn.microsoft.com/en-us/windows/win32/hidpi/declaring-managed-apps-dpi-aware>

## 许可与独立实现注意事项

ClipLine 当前声明 Apache License 2.0，并在 NOTICE / ATTRIBUTION 中说明其对 Tendedero、Maccy 的第三方使用。即使某个参考仓库是 MIT，也不代表其名称、图标、截图、字体或全部第三方素材自动获得相同许可。

本项目以**独立代码实现**为默认方式：只吸收公开的产品概念、API 用法和工程经验；不复制参考项目源文件、图片、图标、名称、README 截图或独特品牌资产。新项目使用自己的名称、图标、UI 素材和许可证。正式开源前对所有 NuGet 包、字体、图标和图片分别做 license inventory。
