# 11 · 技术决策与未决事项

## 已冻结决策（ADR 简表）

| ID | 决策 | 原因 | 状态 |
|---|---|---|---|
| ADR-001 | C# + WPF + .NET 10 | Windows 原生 API 集成简单；窗口与动画成熟；避免 Web runtime | Accepted |
| ADR-002 | Win32 clipboard format listener | 事件通知，不使用高频轮询 | Accepted |
| ADR-003 | SQLite + 外置 payload 文件 | 元数据查询轻量，大型二进制不持续膨胀 WAL | Accepted |
| ADR-004 | 本地优先、无网络、无遥测 | 降低隐私风险与开发复杂度 | Accepted |
| ADR-005 | MVP 点击卡片只回写剪贴板，不自动发送 Ctrl+V | 避免焦点误判和误粘贴 | Accepted |
| ADR-006 | 搜索使用显式激活 SearchWindow | 非激活 overlay 不可靠接收普通键盘输入；禁止全局键盘 hook 偷读输入 | Accepted |
| ADR-007 | 先支持 whitelist 格式，不做任意格式透传 | 控制安全面、内存和恢复行为 | Accepted |
| ADR-008 | 原始代码独立重写，不复制 ClipLine/竞品源码和品牌素材 | 保持独立项目和清晰许可边界 | Accepted |

## ADR-001 技术栈

**Context：** 主要系统交互是 Windows clipboard、HWND、hotkey、focus、DPI 和 OLE，而不是复杂 Web UI。  
**Decision：** C# + WPF + .NET 10 + P/Invoke + SQLite。  
**Consequences：** 仅支持 Windows；视觉需建立自己的 WPF styles/templates；原生 API 需要真实桌面验收。

## ADR-002 剪贴板监听

**Context：** 轮询浪费资源并增加延迟。  
**Decision：** AddClipboardFormatListener + WM_CLIPBOARDUPDATE；GetClipboardSequenceNumber 只用于 generation 校验。  
**Consequences：** 需要隐藏 HWND 和正确 unregister 生命周期；读取发生竞态时丢弃整批 payload。

## ADR-003 数据存储

**Context：** 图片可能造成 SQLite/WAL 持续增长。  
**Decision：** SQLite 保存索引和元数据，原始格式 blob 保存到应用数据目录。  
**Consequences：** 文件和 DB 无法同事务，需要 staging、原子 rename、孤儿清理和 hash 验证。

## ADR-004 隐私与网络

**Context：** 剪贴板可能包含敏感信息。  
**Decision：** 默认只处理明确 whitelist 格式；先查 marker；无服务端和遥测。  
**Consequences：** 不能宣传能识别全部密码；未知自定义格式不保证保存；应用排除名单是必要设置。

## ADR-005 点击行为

**Context：** 自动向此前台应用发送 Ctrl+V 需要焦点恢复、目标可编辑检查、权限和应用兼容性验证。  
**Decision：** 首版点击卡片只写回剪贴板，用户在目标应用执行 Ctrl+V。  
**Consequences：** 比原版 ClipLine 多一步，但不误粘贴；自动粘贴单独做增强功能。

## 未决但不阻塞 MVP

1. 正式品牌名、图标和 repo slug：在商标/仓库重名检索后确认。
2. 首版是否支持 ARM64：先发布 x64，架构清晰后增加 ARM64。
3. 首版是否提供 Inno Setup 安装器：先便携包，后续看用户反馈。
4. 标签板是否属于 1.x：MVP 不做，先看真实使用需求。
5. OCR 引擎：MVP 不做；未来评估 Windows OCR / Windows SDK API，避免带入大型模型运行时。
6. 自动粘贴安全策略：必须单独 ADR 与 acceptance，不得由 Agent 直接默认开启。

## 需要实机验证的事项

- WPF `WS_EX_NOACTIVATE` overlay 点击是否在目标 Windows 版本正确路由鼠标事件。
- 多屏幕混合 DPI 的 WPF window bounds 与 hit-test。
- 各类 DIB/DIBV5 provider 的实际格式字节与 alpha 行为。
- 某些应用的 delayed rendering / clipboard owner 消失场景。
- Shell 文件拖放的多文件体验（后续功能）。
