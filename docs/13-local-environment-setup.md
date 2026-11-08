# 13 · 本地开发环境检查与磁盘空间建议

## 1. Windows 与 .NET 版本检查

在 PowerShell 中运行：

```powershell
winver
dotnet --info
dotnet --list-sdks
```

本项目目标为 .NET 10 WPF。按 Microsoft Learn 当前支持矩阵，.NET 10 支持 Windows 11 26H1、25H2、24H2 和 23H2 Enterprise/Education；不能把 Windows 11 23H2 Home 当作受支持环境。若本机仍为 Windows 11 23H2 Home，先升级至支持版本再进行正式开发和验收：

<https://learn.microsoft.com/en-us/dotnet/core/install/windows>

不要通过改 TargetFramework、降级到不受支持的 .NET 或绕过安装器检查来掩盖操作系统兼容性问题。

## 2. 建议开发目录

尽量把 Git 仓库、NuGet package cache、构建输出和临时文件放在非系统盘，例如：

```text
D:\Dev\WindowsClipboardClothesline\   # Git 仓库
D:\DevCache\NuGet\                    # NuGet 包缓存
D:\DevCache\DotNetHome\               # .NET CLI home
D:\DevCache\Temp\                     # 当前会话临时目录（可选）
```

不要把数据库、用户真实剪贴板或用户文件复制进 Git 仓库。

## 3. 当前 PowerShell 会话的缓存重定向（可选）

如果 C 盘空间紧张，可在启动 Agent 前仅对当前 PowerShell 会话设置：

```powershell
New-Item -ItemType Directory -Force D:\DevCache\NuGet, D:\DevCache\DotNetHome, D:\DevCache\Temp | Out-Null
$env:NUGET_PACKAGES = 'D:\DevCache\NuGet'
$env:DOTNET_CLI_HOME = 'D:\DevCache\DotNetHome'
$env:TEMP = 'D:\DevCache\Temp'
$env:TMP = 'D:\DevCache\Temp'
```

这样不会永久修改 Windows 的用户/系统环境变量；关闭该 PowerShell 窗口后设置失效。确保 D 盘路径存在且可写。Agent 从同一个 PowerShell 会话启动时会继承这些环境变量。

如果开发工具通过独立 GUI 启动且没有继承该终端环境，请通过工具自身的环境配置设置这些值，或保持默认路径；不要盲目修改系统级环境变量。

## 4. 磁盘使用纪律

- 仓库目录与 build artifacts 放到非系统盘。
- 不要反复执行 `dotnet clean` 后删除整个用户 `.nuget` 缓存；NuGet 缓存用于复用依赖，盲删会让下次 restore 重新下载。
- `bin/`、`obj/`、`artifacts/` 加入 `.gitignore`。
- 不要将完整发布包和调试符号长期保留多份；验证完成后清理本项目生成的旧 artifacts。
- 不要清理系统目录、Windows Installer 缓存、用户 AppData 中不相关的数据。
- Agent 执行磁盘清理前必须只针对本仓库可再生成文件，且列出将删除的具体路径。

## 5. 建议机器基线

- Windows 11 受支持版本。
- x64 CPU；首版发布 x64。
- 16 GB RAM 可用于开发和常规桌面验收，但不要同时运行多个大型 IDE/Agent 构建多个配置。
- 预留足够空间给 .NET SDK、NuGet packages、WPF build intermediates 和 self-contained publish artifacts；实际占用随 SDK 与依赖变化，以本机测量为准。
