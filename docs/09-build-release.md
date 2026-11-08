# 09 · 构建、打包与发布规格

## 1. 构建环境

- Windows 11 受支持版本；按 .NET 10 官方 Windows 支持矩阵确认。
- .NET 10 SDK 与 Desktop Runtime；最终用户若采用 framework-dependent 发布则需要 .NET Desktop Runtime。
- Git、PowerShell 7 或 Windows PowerShell。
- 首版不要求 Node.js、Python、Rust 或 Visual Studio IDE；开发只需 .NET SDK。

官方安装说明：<https://learn.microsoft.com/en-us/dotnet/core/install/windows>。

## 2. 本地开发命令

```powershell
dotnet --info
dotnet restore
dotnet build -c Debug
dotnet test -c Debug
```

建议 `Directory.Build.props`：

```xml
<Project>
  <PropertyGroup>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <LangVersion>latest</LangVersion>
    <Deterministic>true</Deterministic>
    <DebugType>portable</DebugType>
  </PropertyGroup>
</Project>
```

第一步不添加大量 NuGet 包；保持依赖最少。

## 3. 发布模式

首个公开版本提供 `win-x64` self-contained portable folder ZIP：解压即运行，不要求用户预先安装 .NET Desktop Runtime。安装器待便携版稳定后再加入，可采用成熟工具，但不是开发闭环先决条件。

不要在没有实测 WPF 发布兼容性的情况下宣称“单 exe、零依赖”。优先可验证的 self-contained 目录发布。

### 发布命令

```powershell
dotnet publish src/Clothesline.App/Clothesline.App.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishReadyToRun=true `
  -o artifacts/portable/win-x64
```

如果 ReadyToRun 导致兼容/体积问题，先移除该参数，不得牺牲启动可靠性。

## 4. 应用标识与数据兼容

- App identity、产品名和 AppData 目录需在首个 Release 前锁定。
- 版本格式 SemVer：`MAJOR.MINOR.PATCH`。
- 数据库 schema version 独立于应用版本。
- 升级保留用户历史和设置。
- 卸载默认保留历史数据；后续可提供“卸载时也删除本地历史”选项。

## 5. 数字签名

- 未签名公开发布会触发 SmartScreen / Windows 安全提示；README 必须如实说明。
- 不伪造或借用他人证书。
- 有合法代码签名证书时签名 exe/installer，并展示发布者身份。
- 不建议用户关闭 Defender、SmartScreen 或系统安全设置。

## 6. 发布前清单

- [ ] Release build / unit tests 全过。
- [ ] Windows 桌面验收完成并记录系统版本。
- [ ] x64 portable 在干净 Windows 用户环境启动成功。
- [ ] 关闭应用后 payload / SQLite 数据完整。
- [ ] 升级安装保留历史。
- [ ] 卸载不误删用户源文件。
- [ ] 依赖清单与许可证文件齐全。
- [ ] README 截图为本项目自制素材。
- [ ] 隐私说明没有无法验证的安全承诺。
- [ ] 不包含开发日志、用户剪贴板、测试截图、绝对路径或个人信息。
- [ ] Release ZIP SHA-256 生成并公布。

## 7. GitHub 仓库内容

```text
README.md
LICENSE
NOTICE.md                 # 如有第三方依赖/素材
SECURITY.md
CONTRIBUTING.md
CHANGELOG.md
docs/
.github/workflows/
```

建议新项目使用 MIT License（仅适用于新写代码和确认可再分发的依赖；第三方素材/字体需另行检查）。正式发布前确定版权主体与年份。

## 8. README 必须说明

产品解决什么问题；支持 Windows 版本/架构；支持哪些 clipboard formats；历史保存位置；哪些隐私 marker 导致不采集以及无法保证识别所有密码内容；是否默认自动启动/自动粘贴；如何暂停采集、清空历史、卸载和保留/删除数据；未签名状态和安装安全提示（如适用）。
