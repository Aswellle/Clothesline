# 07 · 可执行实施路线

## 执行原则

始终以可运行的垂直切片推进。先验证系统链路，再扩大内容类型和视觉体验。每个小改动保持仓库可编译、测试可运行、行为可回退。不要一次生成大量文件后再集中调试。

## A — 环境与仓库基线

- 确认 Windows 版本属于 .NET 10 支持矩阵。
- 检查 `dotnet --info`、`dotnet --list-sdks`、Git、PowerShell、Windows SDK。
- 创建 `Clothesline.sln` 和四个项目：App、Core、Windows、Storage。
- 创建 Core / Storage / Windows 测试项目。
- 固定 Nullable、ImplicitUsings、TreatWarningsAsErrors（先解决真实 warning）。
- 加入 `.editorconfig`、`.gitignore`、`Directory.Build.props`。
- 建立 `docs/IMPLEMENTATION_STATUS.md` 与 `docs/DECISIONS.md`。

验收：`dotnet restore`、`dotnet build`、`dotnet test` 全过；空应用可启动并正常退出。

## B — 剪贴板监听技术验证

- 创建隐藏 HWND / HwndSource。
- AddClipboardFormatListener 注册成功，接收 WM_CLIPBOARDUPDATE。
- 记录 sequence number，不做 payload 保存。
- 正确注销 listener 和销毁 HWND。
- 支持退出、异常退出和重复启动清理。

验收：复制文本时收到一次 generation；相同 sequence 的重复消息不重复派发；退出后 listener 不残留；测试不读取用户 clipboard body。

## C — 安全文本采集与存储

- ClipboardPrivacyInspector 格式名枚举与 marker 策略。
- NativeClipboardReader 支持 CF_UNICODETEXT。
- 读取前后 sequence 校验。
- ClipboardAdmissionDecision 和拒绝原因。
- ClipClassifier / ClipFingerprint。
- SQLite 初始化、迁移、upsert、recent query。
- PayloadStore staging 与校验。

验收：普通文本可捕获；私密 marker fixture 被拒绝且读取器未读取正文；clipboard race 被丢弃；重启后文本历史恢复。

## D — 最小晾衣绳窗口

- WPF ClotheslineWindow。
- 非激活窗口样式，Show 不改变 foreground HWND。
- 读取当前前台目标显示器并定位。
- 先显示静态绳线、一个文本卡片和托盘。
- 注册 Ctrl+Alt+V 热键。
- 卡片点击写回 CF_UNICODETEXT。

验收：能呼出/收起；前台焦点保持；卡片点击后另一个应用能 Ctrl+V 粘贴文本。

## E — 四种内容类型

按顺序逐个新增：独立 URL（仍保存原始文本和 URL format）；CF_HDROP 文件列表；PNG 图片；DIB/DIBV5 图片。每次只新增一种类型，补充格式 fixture 和桌面验收说明。图片解码必须设置像素与内存限制。

## F — 搜索、固定与容量

- SearchWindow 显式聚焦输入。
- 即时搜索、键盘上下选择、Enter 复制、Escape 退出。
- pin/unpin；置顶上限。
- 删除单条、清空非置顶条目。
- 容量按条数和总字节数双限制。

验收：300 条规模下搜索流畅；置顶豁免淘汰；重启保留。

## G — 交互完善

- 绳线弧度、卡片衣夹、hover、落绳动效。
- 明暗主题、system reduce motion。
- 卡片右键菜单和设置界面。
- 空状态、暂停状态、异常提示。
- 多显示器、mixed DPI 和 taskbar 位置适配。

## H — 可靠性与边界

clipboard busy bounded retry；delayed rendering / unsupported handle 防护；图片畸形头/极端尺寸；owner 已退出、权限不足、PID reuse；数据库损坏、payload 丢失、staging 孤儿；热键冲突和修改失败回滚；暂停捕获和排除应用。

## I — 后续增强（MVP 完成之后）

依据真实 issue 和用户反馈决定：OLE drag-out、OCR、自动粘贴、多显示器每屏独立绳线、Tag boards、简单图片标注。

## 每个任务的标准闭环

1. Agent 先定位现有代码和契约，不重复建模块。
2. 写明目标、涉及文件、预期行为和测试。
3. 实施一个可验证的小范围改动。
4. 编译并运行相关测试。
5. 有桌面行为的功能补充真实 Windows 验收说明。
6. 更新 `IMPLEMENTATION_STATUS.md`。
7. 单独提交该小改动。
8. 检查 `git status`，确保没有不相关文件或意外生成物。
