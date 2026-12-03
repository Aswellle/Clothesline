<div align="center">
  <img src="assets/brand/clothesline-icon-512.png" width="120" alt="Clothesline 图标">

  # Clothesline

  Windows 剪贴板晾衣绳 —— 复制过的，别让它转眼就丢。

  把文本、链接、图片和文件挂在桌面晾衣绳上。需要的时候，随手取回。
</div>

<div align="center">

[![CI](https://img.shields.io/github/actions/workflow/status/Aswellle/Clothesline/ci.yml?branch=main&style=flat-square&label=CI)](https://github.com/Aswellle/Clothesline/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/Aswellle/Clothesline?style=flat-square&color=brightgreen)](https://github.com/Aswellle/Clothesline/releases/latest)
[![Platform](https://img.shields.io/badge/Platform-Windows%2011%20x64-0078D4?style=flat-square)](https://github.com/Aswellle/Clothesline/releases)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com)
[![License](https://img.shields.io/badge/License-MIT-brightgreen?style=flat-square)](LICENSE)
[![English](https://img.shields.io/badge/Language-English-2f81f7?style=flat-square)](README.en.md)

</div>

![Clothesline 界面](assets/hero.png)

> A native clipboard clothesline for Windows — keep useful copies within reach,
> without turning your desktop into a clipboard database.

Clothesline 把你最近复制的文本、链接、图片和文件列表变成挂在桌面顶部晾衣绳上的卡片。
按 `Ctrl+Alt+V` 呼出，点击卡片即可把原始内容复制回剪贴板；所有数据只保存在本机。

## 🤔 解决什么问题

在浏览器、聊天、办公软件和 IDE 之间频繁复制内容时，Windows 剪贴板一次只保留一条。
Clothesline 用一条非激活的顶部晾衣绳展示最近的复制历史：可搜索、可置顶、可删除、
可一键取回，不需要账号、不联网、不上传。

## 🎬 宣传短片

https://github.com/user-attachments/assets/f1a95488-c344-414e-87dd-4f7535e9ec72

如果上方播放器未显示，可前往 [Release](https://github.com/Aswellle/Clothesline/releases/tag/v0.2.1) 下载 1080p 完整短片（MP4，64 秒）。

## 📋 支持的剪贴板内容

下表按「你平时怎么复制」来说明，而不是按 Windows 内部的格式名；下面列出的格式名仅供对照，日常使用不需要关心。

| 类型 | 你平时怎么复制 | 上绳后能做什么 |
|---|---|---|
| 文本 | 在记事本、浏览器、聊天窗口、终端或 IDE 里选中并复制任意纯文本 | 显示文本卡片；点击即按原样写回剪贴板，可粘贴到任何输入框；空白内容不采集 |
| 链接 | 复制一段完整的 `http://` 或 `https://` 网址 | 显示为链接卡（标题是域名）；点击写回原始网址，可直接粘贴到浏览器 |
| 图片 | 截图，或在浏览器、看图软件里复制 PNG、JPEG、BMP 等常见静态图片 | 显示图片卡与缩略图；点击写回图片，可粘贴到支持图片的应用；还可查看原图、复制为 PNG、另存为 PNG、拖出为 PNG 文件；像素上限 80MP，缩略图最长边 420px |
| 文件列表 | 在资源管理器里复制一个或多个文件、文件夹 | 显示「N 个文件」卡片；点击写回文件路径列表，可粘贴回资源管理器；拖出即按原路径复制；只保存路径，不复制文件内容，源文件被移动或删除后卡片会提示部分文件已不存在 |
| 富文本 | 从 Word、Outlook、网页等复制带格式的文字 | 同时保存纯文本与 HTML / RTF：粘贴回 Word、邮件等应用可保留加粗、颜色、超链接、列表等格式；粘贴到记事本等纯文本环境会自动退化为纯文本 |

> 下面列出的 `CF_UNICODETEXT`、`PNG / CF_DIB / CF_DIBV5`、`CF_HDROP`、`HTML Format / Rich Text Format` 是 Windows 剪贴板内部的格式名，只用于说明采集范围。文件列表最多 100 条路径、每条最长 4096 字符。

点击卡片会把**受支持的原始格式**写回系统剪贴板，随后在目标应用 `Ctrl+V` 粘贴。
自动粘贴**默认关闭**：设置开启后，点击卡片会校验原前台目标（窗口存在、PID 未变、
非密码框）并尝试恢复前台后注入 Ctrl+V；任何一步失败都只回写剪贴板并如实提示。

### 🔎 图片文字识别（可选，PaddleOCR）

图片卡片内置本机文字识别：随应用分发百度开源的 PaddleOCR PP-OCR 模型与 CPU 推理运行时（`PaddleOCRSharp` + `Paddle.Runtime.win_x64`），引擎与模型都在安装包 / 便携包内，无需联网下载，像素不出本机。

- 默认关闭。在设置中勾选「图片文字识别（本地 OCR，供搜索使用）」后，新采集的图片会在后台识别；开启时还会为最多 200 张历史图片补做识别。
- 识别出的文字写入本地历史库并参与搜索；搜索命中图片时，结果行会显示「文字识别」徽标。
- 随时可以右键图片卡「识别图中文字」，不需要先开启设置；识别后可「复制识别文字」。
- 首次识别需要加载模型（数秒）。若本机初始化失败，OCR 自动停用，采集、复制、搜索等其余功能不受影响。

## 🖱️ 使用

- `Ctrl+Alt+V`：呼出 / 收起晾衣绳（可在设置中更换；冲突时会提示并保留旧键）。
- 点击卡片：复制回剪贴板；右键卡片：置顶 / 删除 / 清空未置顶历史 / 查看原图（图片卡）。
- 按住卡片拖动：拖出到文件夹或应用（文本/链接拖文本，文件拖文件，图片拖临时 PNG）；也可把文件或文本拖入晾衣绳直接采集。
- 双击图片卡或右键「查看原图」：打开内置图片查看器——能完整显示时默认按物理像素 1:1
  打开，适应窗口、缩放（Ctrl+滚轮 / +−）、拖拽平移、顺/逆时针旋转、水平/垂直翻转、
  复制为 PNG、另存为 PNG。
- 卡片用拟物图钉钉在绳线上；绳线以滑入淡入出现、150ms 收起，并可设置 3/5/8/15 秒自动收起。
- 设置里的「隐私显示」可分别关闭来源应用、内容预览、图片缩略图，隐藏 URL 查询参数与文件路径；
  只影响显示，复制和拖出始终使用原始数据。
- 右键图片卡：复制为 PNG。
- 右键图片卡还可「识别图中文字」；识别过的卡片会多出「复制识别文字」。
- 删除后可在托盘菜单"撤销最近移除"恢复一次。
- 点击绳线空白处：收起。托盘菜单：显示、暂停采集、搜索历史、设置、撤销移除、退出。
- 搜索：点击绳线上的"搜索"或托盘菜单，独立窗口内输入即可实时过滤
  （文本、URL、文件名、来源名、图片内识别出的文字；类型与时间范围筛选；Unicode NFC、大小写不敏感）。
- 有全屏前台（游戏/演示）时，"新复制自动弹出"会让位，热键仍可用。
- 首次运行不会自动开机启动、不会自动粘贴；两者均为显式开关。

## ⬇️ 下载

- [最新 Release](https://github.com/Aswellle/Clothesline/releases/latest)：便携 ZIP 与安装包两种形式。
- 便携 ZIP 解压即用；安装包提供中文向导、可选安装目录、开始菜单快捷方式与标准卸载。
- 首次运行 SmartScreen 可能提示「未知发布者」（当前使用项目自签名证书），
  选择「仍要运行」即可；原因与后续计划见下方「平台与安装」。

## 🪟 平台与安装

- Windows 11 x64（在 Windows 11 23H2 实测开发；按 [Microsoft .NET 支持矩阵](https://learn.microsoft.com/en-us/dotnet/core/install/windows) 选择受支持的 Windows 版本）。
- 提供 **self-contained portable ZIP**：解压即运行，无需安装 .NET 或任何开发工具。
- 提供 **Windows 安装包**（Inno Setup）：中文向导、可自选安装目录、开始菜单快捷方式、
  可选桌面快捷方式、标准卸载；默认全用户安装，普通用户也可选择仅为自己安装。
  构建与签名见 [installer/README.md](installer/README.md)。
- 当前 exe 与安装包使用项目自签名证书签名：签名与时间戳有效，但证书不受公共信任，
  首次运行 Windows SmartScreen 仍可能提示"未知发布者"，选择"仍要运行"即可；
  正式公开分发需替换为 OV/EV 代码签名证书（脚本已支持，无需改代码）。
  请不要为此关闭 Defender 或 SmartScreen。

## 🗄️ 数据保存在哪里

```
%LOCALAPPDATA%\ClotheslineDev\
  history.sqlite        # 卡片元数据（WAL 模式）
  payloads\<card-id>\   # 原始格式字节（SHA-256 校验）
  thumbnails\           # 图片缩略图
  staging\ logs\        # 暂存与隐私安全日志
```

- 默认保留最近 300 条 / 总 payload 256 MiB / 单条 32 MiB / 置顶上限 100 条，均可在设置中调整。
- 卸载（删除便携目录）不会删除以上数据目录；手动删除该目录即彻底移除历史。

## 🔒 隐私模型（务必阅读）

Clothesline 是**本地**应用：无账号、无服务端、无遥测、不主动发起网络连接。

可选的图片文字识别同样只在本机运行：模型随应用分发，图片像素不离开设备，识别出的文字只写入本地历史库。

采集前会先检查系统公开的隐私标记，命中任何一条则**整代内容不读取、不保存、不留日志正文**：

- `ExcludeClipboardContentFromMonitorProcessing`
- `CanIncludeInClipboardHistory`（DWORD=0 拒绝；负载不可读时按"拒绝"处理）
- `org.nspasteboard.ConcealedType` / `TransientType` / `AutoGeneratedType`
- 本应用自身的写回标记 `Clothesline.Internal.v1`（避免自我采集）
- 保守关键词规则（password、concealed、transient、secret）

同时提供：全局暂停采集、按类型开关（文本/图片/文件）、按进程名排除名单。

**必须如实说明的边界：**

- Windows 没有能识别所有密码字段的万能标记。Clothesline 只能遵守上述公开标记和
  用户设置，**不能承诺"绝不采集任何密码"**。在密码管理器中复制敏感内容时，请确认
  其设置了隐私标记，或使用排除名单 / 临时暂停。
- 清空历史与文件删除受 SQLite WAL、文件系统与 SSD wear-leveling 影响，
  **不等同于取证级安全擦除**。
- 剪贴板来源识别是 best-effort：失败时显示"Unknown"，不编造名称。
- 并非所有应用的任意私有格式都能 100% 还原；应用只保存并回写上表所列格式。

## 🛠️ 从源码构建

```powershell
dotnet restore
dotnet build -c Release
dotnet test  -c Release
dotnet publish src/Clothesline.App/Clothesline.App.csproj -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -o artifacts/portable/win-x64

# 安装包（需要 Inno Setup 6；详见 installer/README.md）
powershell -ExecutionPolicy Bypass -File installer\build-installer.ps1
```

技术栈：C# / WPF / .NET 10 / Win32 P/Invoke / SQLite（`Microsoft.Data.Sqlite`）。

## 🚦 项目状态

- 当前版本与变更历史见 [CHANGELOG.md](CHANGELOG.md) 和 Releases 页面。
- 桌面行为只有拿到实测证据才算通过；未实测项不会写成已通过。
- 当前由个人维护，不承诺固定发布节奏。

## 🤝 参与

- 构建、测试与提交约定见 [CONTRIBUTING.md](CONTRIBUTING.md)。
- 版本提升规则见 [VERSIONING.md](VERSIONING.md)，发布步骤见 [RELEASING.md](RELEASING.md)。
- 安全问题请走私密报告，见 [SECURITY.md](SECURITY.md)。
- 参与即表示遵守 [行为准则](CODE_OF_CONDUCT.md)。

## ⭐ 支持项目

如果 Clothesline 对你有帮助，欢迎点一个 ⭐ Star——这是让更多人发现它最直接的方式。

## ⚖️ License

MIT，见 [LICENSE](LICENSE)。第三方组件与 PaddleOCR 模型来源见 [NOTICE.md](NOTICE.md)。
