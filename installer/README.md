# Windows 安装包

出包脚本与 Inno Setup 6 脚本。产物：`artifacts/installer/Clothesline-<版本>-setup.exe`。

## 构建

前置：Inno Setup 6（`ISCC.exe`）、本仓库使用的 .NET SDK（默认查找
`..\tools\dotnet-sdk\dotnet.exe`，可用 `CLOTHESLINE_DOTNET` 覆盖）、
Windows SDK 的 `signtool.exe`（签名时）。

```powershell
# 完整构建（发布 self-contained payload → 签名 exe → 编译安装包 → 签名安装包）
powershell -ExecutionPolicy Bypass -File installer\build-installer.ps1

# 复用已发布的 payload，只重编安装包（改 .iss 后快速验证）
powershell -ExecutionPolicy Bypass -File installer\build-installer.ps1 -SkipPublish

# 不签名
powershell -ExecutionPolicy Bypass -File installer\build-installer.ps1 -NoSign
```

## 安装行为

- **安装目录可选**：向导启用目录页（`DisableDirPage=no`），可编辑路径或点
  “浏览”；默认 `%ProgramFiles%\Clothesline`。
- 默认全用户安装；普通用户可通过向导或 `/CURRENTUSER` 安装到
  `%LocalAppData%\Programs`（无需管理员权限）。
- 创建开始菜单快捷方式；桌面快捷方式为可选任务（默认不勾选）。
- 卸载保留 `%LocalAppData%\ClotheslineDev`（历史、置顶与设置），重装后可继续使用。
- 安装/卸载会提示关闭正在运行的 Clothesline（`AppMutex`）。

## 代码签名

`installer\new-dev-cert.ps1` 生成自签名代码签名证书（CurrentUser\My），
`build-installer.ps1` 默认自动发现主题含 `Clothesline` 的证书并签名 exe 与安装包。

自签名证书**不是公共受信任证书**：签名本身有效，但 Windows SmartScreen 仍会
显示“未知发布者”。正式分发需要 OV/EV 代码签名证书，无需改脚本：

```powershell
# 证书在 CurrentUser\My 中
powershell -File installer\build-installer.ps1 -Thumbprint <证书指纹>

# 或使用 PFX
$env:CLOTHESLINE_SIGN_PFX = "D:\secure\codesign.pfx"
$env:CLOTHESLINE_SIGN_PFX_PASSWORD = "..."
powershell -File installer\build-installer.ps1
```

签名包含 SHA-256 摘要；时间戳服务器不可达时会自动重试为无时间戳签名并给出提示。
构建结束会打印安装包的 SHA-256 与证书主体。

## 中文界面

`languages\ChineseSimplified.isl` 取自 Inno Setup 官方翻译仓库，随安装脚本
一起分发（许可与 Inno Setup 相同）。更新 Inno Setup 大版本后可同步替换。
