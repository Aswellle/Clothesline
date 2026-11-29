# Contributing

感谢你愿意参与。Clothesline 是一个 Windows 原生、本地优先的剪贴板工具，
范围与隐私边界都是刻意收窄的；改动前请先读文档，避免破坏这些约束。

## 环境

- Windows 11 x64（开发与验收均在 Win11 23H2 上完成）
- [.NET 10 SDK](https://dotnet.microsoft.com/download)（`global.json` 要求 10.0.403+，
  同一 major.minor 下允许更高 feature band）
- 可选：Inno Setup 6（仅构建安装包时需要）

## 构建与测试

```powershell
dotnet restore
dotnet build -c Release
dotnet test  -c Release
```

真实桌面验收测试是 opt-in 的，会覆盖系统剪贴板，运行前请先退出正在运行的托盘实例：

```powershell
$env:CLOTHESLINE_REAL_CLIPBOARD_TESTS = "1"
dotnet test -c Release tests\Clothesline.Windows.Acceptance
```

常规 `dotnet test` 永不触碰真实剪贴板；CI 只跑不依赖真实桌面的单元测试。

## 工作流

1. 先读 [`docs/README-devdocs.md`](docs/README-devdocs.md) 与相关规格再改行为。
   规格是基线；与规格冲突的设计先写进 [`docs/DECISIONS.md`](docs/DECISIONS.md)（ADR）。
2. 保持改动小而聚焦；每个提交都必须能独立编译。
3. 提交信息标题用英文（纯 ASCII、≤ 72 字符），正文用中文说明改动内容与原因，例如：

   ```
   fix(storage): clean orphaned payload files

   删除卡片时同步清理未被引用的 payload 与缩略图，避免孤儿文件累积。
   ```

   不要加优先级、批次或阶段标签，也不要添加 AI 署名。
4. 行为变化必须同时更新测试：
   - Core 纯逻辑单测（不访问系统剪贴板）
   - Storage 集成测试（临时目录）
   - Windows API 测试（绝不触碰用户真实剪贴板）
5. 真实桌面行为未实测就如实标注「待用户实机验收」，不要写成已通过。
6. 行为/UI 变化同步更新 [`docs/CHANGELOG.md`](CHANGELOG.md) 与
   [`docs/IMPLEMENTATION_STATUS.md`](docs/IMPLEMENTATION_STATUS.md)。

## 规则

- 不新增 NuGet 依赖、不改技术栈，除非先写 ADR。
- 不用 `catch { }` 吞系统 API 错误；转成显式结果并保留诊断上下文。
- 日志只写决策码与错误串，绝不记录剪贴板正文、URL token、文件路径或窗口标题。
- 不写会静默覆盖用户系统剪贴板的测试。
- 不联网、不加遥测、不引入账号体系。
- 界面文案为中文；颜色走 `DynamicResource` 主题画刷，不硬编码白/黑。

## 提交 PR

- 说明改了什么、为什么、如何验证；桌面行为请附截图或可复现步骤。
- 一个 PR 尽量只解决一件事；无关重构请拆开。
- 参与即表示同意遵守 [行为准则](CODE_OF_CONDUCT.md)。
