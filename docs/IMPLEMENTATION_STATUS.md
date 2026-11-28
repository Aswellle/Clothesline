# Implementation Status

> Agent 必须按真实结果维护；不得把未实测的桌面行为标为通过。

## 当前状态

- Current milestone: MVP/P1/P2 第一批完成；P2 OCR 已实施（本机 PaddleOCR，默认关闭）；拖出粘连预览已实施并实机验证（第二十一轮，ADR-014）；全流程实机走查 + 五个缺陷修复完成（第二十二/二十三轮，含 ADR-015）；全类型实机演示 + 文件数提示修复完成（第二十四轮）；全仓审查第一轮 20 项修复完成（2026-11-28）；三重视角审查 51 项发现全部修复完成（2026-11-29，见下节）；其余 P2（图片标注/标签板/每屏独立绳线）按 ADR-011/012 暂缓
- Latest commit: (见 git log)
- Git status: clean（tests/TestingFiles/ 为用户二进制，不入库）
- Build: `dotnet build -c Debug` 与 `-c Release` 逐项目（全部 9 个项目）exit 0（TreatWarningsAsErrors）
- Unit tests: Debug 与 Release 均 exit 0 —— Core 320 / App 141 / Storage 40 / Windows 30 = 531（非 opt-in）
- E2E：`CLOTHESLINE_REAL_CLIPBOARD_TESTS=1` 实跑 51/51 通过（2026-11-29，真实剪贴板 opt-in）
- Portable publish: `dotnet publish -c Release -r win-x64 --self-contained -p:PublishReadyToRun=true` exit 0
  - 输出：`artifacts/portable/win-x64/`（约 494.7 MB，self-contained，含裁剪后的 PaddleOCR 原生运行时与模型）
  - ZIP：`artifacts/Clothesline-0.1.0-win-x64-portable.zip`（约 187 MB，2026-11-29 三重视角审查修复后重发布，`--smoke-exit` = 0，含应用图标、版本元数据与设置面板窗口尺寸修复）
  - ZIP SHA-256：`9B8E30879830F415632A22BD51A4E0588854B98323793F4A0D6267833819199F`
  - 全类型实机演示见 ACCEPTANCE_CHECKLIST §17（空状态/18 组文件与内容/组合/粘贴/拖入拖出/动画/设置/持久化）
- UI 视口截断标记：左右两缘绳色虚线裁切线（2.2 DIP @ 0.85）+ 镜像剪刀符，与
  卡面 28..206 DIP 精确同高同位，与两侧箭头同源 `ScrollHints` 判定（右缘
  `d1273d2`、左缘镜像 `0c25cee`、贴合校准 `1a9adf2`、可见性增强 `91fa4f2`）；
- 采集可靠性：启动补采——监听器挂接后同步补读当前剪贴板一次（`5607925`），
  启动前/管线就绪前的复制不再静默丢失；catch-up 已入库内容不刷新时间戳，
  读失败静默，暂停跳过；单测 4 项，全库 497 通过零失败
- Windows 安装包：`artifacts/installer/Clothesline-0.1.0-setup.exe`（134.0 MB，
  Inno Setup 6.7.1，中文向导，安装目录可选，全用户/当前用户二选一），
  SHA-256 `B3889BB0C31BFF3779733E3A6EE5394E0DC8CEA818319AC754720EAAFAACCFCD`
- 应用图标：品牌图左图案生成的十尺寸 ICO（16/20/24/32/40/48/64/96/128/256，
  透明背景），exe、标题栏、任务栏与托盘统一；托盘按系统通知区尺寸取帧

## 三重视角审查修复轮（2026-11-29）

动态工作流审查（7 个模块评审员 × 代码质量/产品 UX/安全三视角，独立复核员
逐条读代码复现）产出 51 条发现：50 条证实、1 条复核未复现（文件卡英文
标题，复核确认标题从不渲染到屏幕；口径仍统一为中文）。全部按"一项一提交"
修复：

1. **崩溃与功能失效**：`)` 结尾散文不再抛异常（`635e279`）；监听器恢复
   死锁改 BeginInvoke（`03cdd91`）；弦键钩子去掉不存在的 LLKHF_CONTROL
   伪常量、Ctrl 改读 GetAsyncKeyState（`b8a64b6`）；热键改绑在热键线程
   注册（`5aaae4a`，设置里改快捷键此前从未生效）；托盘停止信号穿越
   菜单模态循环（`cfe2044`）；最大化窗口不再误判全屏（`6e303ac`）。
2. **数据完整性**：保留上限只治理未置顶历史、杜绝非收敛清空（`90580d7`）；
   共享缩略图按引用保留（`4a2f01a`）；payload 读/删路径均锚定 payloads
   目录并统一校验（`243cc48`、`b8e4ec6`）；孤儿清扫逐项容错（`1758348`）；
   补偿链保留根因（`602e960`）；未知 kind 跳行（`1bcc6de`）；非正保留值
   回落默认（`ea8146c`）。
3. **图像**：V4/V5 头掩码不再重复计数（`f647e39`）、校验器与包装器布局
   一致（`9a60c01`）；PNG 首块必须为 IHDR（`e58f25c`）；预览截断保护
   代理对（`394fd58`）。
4. **线程纪律**：启动追补改为 worker 首个工作项、监听同步挂接（`921df97`，
   取代上一轮的 Task.Run 包装）；OCR backfill/worker 启动/结果写库、
   设置写库、显示器记忆、预览解码编码、拖入位图编码全部离 UI 线程
   （`0ef4c9e`、`55d0a86`、`7baef97`、`123b185`、`554b88f`）。
5. **UX**：搜索空白区点击不再误复制（`faa0a19`）；结果计数跟随数据
   （`af39620`）；置顶拒绝可见（`3d6ea3d`）；三窗口跟随深色主题
   （`02f5d9f`）；预览滚动条不被手势劫持（`233adec`）；快捷键冲突回滚
   UI（`e9acec2`）；手动 OCR 全程粘性反馈（`946954d`）；预览加载提示
   （`d1d4346`）；全文窗按钮文案保留（`a79b597`）；预览信息行与状态行
   分离（`3f9498c`）；保留输入范围可见（`ce5698c`）。
6. **测试与构建**：E2E 固定 Sleep 改为日志决策/FIFO 哨兵等确定性信号，
   宿主禁用启动追补保证隔离（`287dfa1`、`271c6bf`、`bf7e0fa`）；协调器
   单测按事件同步（`25193b1`、`35a2194`）；热键单测改用罕见组合
   （`6e26944`）；空洞测试改写（`7087c54`、`6c3f5ea`）、删除恒真占位
   （`0211d8b`）、永真断言替换（`a3aef92`）；删除/撤销/清空编排提取为
   `CardCleanup` 并配 4 条单测（`942fb5c`）；版本单一来源
   Directory.Build.props（`f7cc0bc`）并驱动安装包命名（`9de27c2`）；
   `.editorconfig` 覆盖 XML 工程文件（`f31b294`）；PFX 缺口令明确失败
   （`76645b5`）。

验证：Debug/Release 逐项目全量重建 exit 0；单测双配置 531 通过零失败；
E2E 真实剪贴板 opt-in 实跑 51/51 通过；新增/改写的测试均在本轮实跑覆盖。
需要用户观感确认的项（深色主题三窗口、搜索空白点击、预览滚动条、OCR
粘性反馈等）标注「待用户实机验收」。

## 全仓审查修复轮（2026-11-28）

三技能联合审查（code-review 双 lane + code-quality 八维清单 + security-audit
边界分析）：App 层由后台代理全量审读 36 个 .cs + 7 个 XAML；Core/Windows/
Storage/安装脚本由主审直接审读；架构契约用 Grep 逐条实证（四项分层契约全部
成立：Core 无 Win32/WPF/SQLite 引用，Windows/Storage 无 WPF，Core 签名无
HWND/WPF 泄漏，ClipProjection 是唯一脱敏源）。共 20 项发现（1 高 / 6 中 /
13 低），全部按"一项一提交"修复：

1. **托盘线程崩溃**（`8b4bcdd`）：ThreadProc 补 catch + `TrayExited` 事件，
   自启动时任务栏未就绪不再终止进程，降级为无托盘运行；热键服务新增
   `ServiceExited`（`7155642`），托盘/热键消息泵异常退出均有诊断
   （`7155642`）。
2. **采集 worker 静默死亡**（`cf68f09`）：外层 catch 的异常类型名经
   Diagnostic 上报，死亡管线可从日志定位。
3. **UI 线程纪律补齐**：OCR 引擎首载移入工作线程（`409cf8a`）；OCR 结果
   写库（`00622ef`）、设置保存与显示器记忆（`7baef97`）移出 UI 线程；图片
   预览窗改为异步工厂，解码/编码在工作线程（`123b185`）；拖入的 OLE 提取
   回到 UI 线程（STA 数据对象不可跨单元），采集 staging 反移入工作线程，
   修复有效拖入被误报"没有可识别的拖入内容"（`66f0114`）；设置保存按钮
   async void 包 try/catch 转错误框（`f6d37d7`）。
4. **架构统一**：全文窗复制改走共享写回路径（marker + 后台线程，不再自家
   重采，`24ffa34`）；七个架子卡片操作统一 GuardAsync 且取消豁免失败提示
   （`5d9906c`）；DIB→BMP 包装提取为 Core 纯函数 `DibWrapper`（消除两份
   漂移实现，`dd6b048`）；架子延后隐藏释放事件由静态改实例（`0ad26bd`）。
5. **数据与健壮性**：未知 kind 跳行不伪装成文本卡（`1bcc6de`）；payload
   路径畸形值归一化为文档声明的拒绝异常（`2eed43c`）；非正保留设置回落
   出厂默认（`ea8146c`，防腐败行清空历史）；SafeLog 任何失败不再外溢
   （`a0d9d11`）；写回句柄交付系统后立即移出清理表（`fc2e23a`）；拖出临时
   目录清理与 OCR worker 失败路径不再滞留状态（`b882e78`）。
6. **UX 修正**：搜索列表选中态随程序化/键盘导航联动（VM 实现 INPC，
   `358d59c`）；源路径探测按搜索会话缓存，死 UNC 不再拖慢每次按键
   （`83c3ff4`）；五窗口元素级颜色字面量全部收编命名画刷（色值不变，
   `630083d`；图钉装饰渐变按约定保留）。

验证：Debug 与 Release 全量单测 502 通过零失败（含 DibWrapper 3 条与
AppSettings 钳制 2 条新测试），Acceptance 51 按设计 opt-in 跳过；应用
`--show-shelf` 实机启动、托盘与架子响应正常。桌面行为修复（托盘降级、
拖入误报、搜索选中态联动、全文复制 marker）标注「待用户实机验收」。

## 发布产物 OCR 模型裁剪（2026-11-19）

1. **体积归因实测**：payload 537 MiB 中 PaddleOCR 原生引擎 DLL 约 310 MiB
   （paddle_inference 89.5 + mklml 88.4 + opencv_world470 60.7 + paddle_yt_phi
   43.7 + mkldnn 26.2 + libiomp5md 1.6）、`inference/` 模型 82.6 MiB、
   自包含 .NET 10 + WPF 运行时约 138 MiB、应用自身代码仅约 1.3 MiB——安装包
   体积与代码规模无关，完全由"内置离线 OCR + self-contained"两个产品决策决定。
2. **实际加载的模型**（两层验证）：
   - 静态：反射读取 `PaddleOCRSharp.OCRModelConfig.Default`（应用唯一使用的
     配置，`PaddleOcrProvider.cs`），只引用 det `PP-OCRv6_small_det_infer`、
     rec `PP-OCRv6_small_rec_infer`、cls `PP-OCRv5_mobile_cls_infer` 与
     `ppocr_keys.txt`；`inference/PaddleOCR.config.json` 中 `cls:false`。
     V5_CN/V5_EN/V6_Tiny 等其余静态配置引用的模型应用从不使用。
   - 行为：把 9 个候选项移出真实构建输出的 `inference/` 后，带
     `CLOTHESLINE_REAL_CLIPBOARD_TESTS=1` 重跑 OcrE2ETests 4/4 通过——引擎
     运行时确实不打开它们（另外实测连 cls 模型删除也通过，但 cls 仍被
     `Default` 配置显式引用，保留作升级保险）。
3. **裁剪实现**（`a2f469f`）：新增 `installer/trim-ocr-models.ps1`，删除
   V5 mobile det/rec、英文 rec、V6 tiny det/rec、SLANet 表格模型与
   `table_structure_dict_ch.txt`/`PaddleOCRStructure.config.json`/`en_dict.txt`
   （约 44 MB）；脚本先校验必需模型在位，PaddleOCRSharp 升级若改变布局会
   报错阻止出包。`build-installer.ps1` 在签名前对 payload 执行裁剪。
4. **体积收益**：setup 178.6 MB → **140.5 MB**（−21%）；便携目录 538 →
   494.7 MB，ZIP 225.4 → 187.8 MB；向导目录页显示的安装占用 541.3 →
   **499.0 MB**（实机截图 `artifacts/installer/evidence/wizard-dirpage.png`）。
   空间提示同步修正为"约 350 MB 来自内置的 PaddleOCR…"（旧文案 220 MB 是
   低估，实测引擎 310 MiB + 保留模型 38.2 MiB ≈ 348 MiB）（`d4a3d62`）。
5. **验证**：裁剪前后 OCR E2E 各 4/4 通过；全库单测 497 通过零失败；便携包
   `--smoke-exit` = 0；安装包与便携 ZIP 重新签名并记录新 SHA-256。

## 设置窗口尺寸与安装包空间说明（2026-11-19）

1. **设置面板窗口不再截断内容**（`0343067`）：隐私显示分区是"开关列 +
   实时预览卡"两列布局，水平最小内容为 滚动内边距 40 + 开关列 284（"隐藏
   文本的呈现"标签 108 + 下拉 176）+ 间隙 10 + 预览卡 238 ≈ 572 client DIP，
   旧的 520 宽（最小 440）必然截断预览卡与开关文案。改为 Width=MinWidth=620：
   默认弹出即完整显示水平内容，且窗口无法被调整到截断尺寸（实测请求
   400 宽仍被夹回 620）；竖向仍可缩小（内容滚动，无截断）。XAML 注释写明
   算术，后续调整两列内容时需同步。
2. **安装包磁盘空间提示详细化**（`672870a`）：payload 共 563 MB，其中
   PaddleOCR 推理引擎 DLL（约 141 MB）与 OCR 模型（约 83 MB）合计约 224 MB
   （40%）。向导目录页的空间提示由一句"至少需要有 541.3 MB 的可用磁盘
   空间"扩展为完整说明这部分来自什么能力：内置 PaddleOCR 本地图片文字
   识别（OCR）推理引擎与模型，离线识别图片中的文字供搜索使用，仅在本机
   运行、默认关闭、不联网上传。实机截图确认两行换行显示无裁切。
   全库 497 项测试通过零失败；安装包重发布并重签名。

## Windows 安装包、代码签名与应用图标（2026-11-18）

### 安装包

- Inno Setup 6 脚本 `installer/Clothesline.iss` + 构建脚本
  `installer/build-installer.ps1`：发布 self-contained payload → 签名 exe →
  编译安装包 → 签名安装包 → 打印 SHA-256。
- 中文向导（`installer/languages/ChineseSimplified.isl`，取自 Inno 官方翻译
  仓库）；许可协议页使用仓库 LICENSE。
- **安装目录可选**：`DisableDirPage=no`，默认 `%ProgramFiles%\Clothesline`，
  可编辑或浏览；默认全用户安装，普通用户可选择仅当前用户
  （`%LocalAppData%\Programs`，`/CURRENTUSER` 免提权）。
- 开始菜单快捷方式；桌面快捷方式为可选任务（默认不勾选）；标准卸载项；
  安装/卸载前检测运行中的实例（`AppMutex`）；卸载保留
  `%LocalAppData%\ClotheslineDev` 用户数据。
- 实测（最终安装包，最终二进制）：静默 `/CURRENTUSER /DIR=<自定义目录>`
  安装 exit 0、468 个文件、`Clothesline.App.exe` 版本 0.1.0.0、开始菜单
  快捷方式与卸载项（0.1.0）建立；从安装目录启动进程正常；静默卸载 exit 0，
  目录、快捷方式、卸载项全部清理。交互向导的中文许可页与“选择目标位置”页
  已实机截图核对（可编辑路径 + 浏览按钮 + 空间提示）。
- 产物：`artifacts/installer/Clothesline-0.1.0-setup.exe`，178,648,488 字节；
  SHA-256 `E7D94FAFE6978E1B7D2780709437D60B71570CD30AA04797006B59D8004AD134`（2026-11-19
  随设置窗口尺寸修复重发布；该节记录的"安装/卸载实机闭环"在同等构建上验证）。

### 代码签名

- `installer/new-dev-cert.ps1` 生成自签名代码签名证书
  （`CN=Clothesline, O=Clothesline contributors`，指纹
  `D608EED1201E8B490E21E3D2E765C4E6FAAAFEB6`，私钥可导出到
  `artifacts/signing/`，已被 .gitignore 覆盖）。
- `build-installer.ps1` 自动发现该证书签名 exe 与安装包；支持
  `-Thumbprint`、`-PfxPath/-PfxPassword`（或对应环境变量）切换到
  CA 签发的正式证书，无需改脚本。摘要 SHA-256，时间戳服务器可达时加
  RFC3161 时间戳（本次安装包已由 DigiCert 时间戳，验签输出可见）。
- **诚实说明**：自签名证书不受公共信任，`Get-AuthenticodeSignature` 返回
  `UnknownError`、`signtool verify /pa` 报告“chain terminated in a root
  certificate which is not trusted”。签名与时间戳本身有效，但 SmartScreen
  仍会提示“未知发布者”；公开分发必须替换为 OV/EV 证书。

### 应用图标

- `build/icons/make-app-icon.py` 从 `assets/brand/app-icon-source.png` 的
  **左图案**生成图标：蓝色圆角方形为凸形，用蓝色像素凸包得到精确剪影，
  边缘内缩 1px 去掉白边毛边，外部透明（原图白底与淡阴影不参与合成），
  超采样到 1024 后输出十种尺寸 PNG 帧的 ICO，另存 512 PNG 预览。
- 接线：csproj `ApplicationIcon`（exe 资源 ID 32512，Explorer/任务栏/标题栏）；
  托盘 `TrayIconService.LoadAppIcon` 用 `LoadImageW` 按
  `SM_CXSMICON/SM_CYSMICON` 取最匹配帧（150% DPI 下为 24px），失败回退
  `ExtractIconExW`，退出时 `DestroyIcon`。
- 实机验证：从安装后的 exe 加载 16/24/32/48/256 帧逐一渲染正确；标题栏与
  任务栏按钮显示新图标；系统托盘溢出面板中图标清晰（24px）；安装向导标题栏
  与 setup.exe 文件图标同为该图标。

## 全类型实机走查与文件数提示（2026-11-16 第二十四轮）

用户要求再次覆盖全部文件类型、组合、复制粘贴与拖入拖出，并全程实机演示。
本轮使用隔离数据根与一次性脚本（seed/clip/shot/mouse/drag/hotkey/traymenu/
anim）；演示结束后已按用户要求清理这些数据、截图与脚本，结果与截图编号
仅保留在本节和 `ACCEPTANCE_CHECKLIST` §17 的记录中。

- **内容与文件类型**：文本/多行/中文 emoji/URL/颜色/JSON/PNG 全部上绳；15 组
  文件类型 + 未知扩展名 + 无扩展名 + 文件夹 + 中文文件名逐组上绳，徽章/封面/
  数量/路径预览逐卡核对；横向滚动与两缘裁切线正常。
- **组合**：text+HTML+RTF → 文本卡（富文本徽章，粘贴到写字板保留加粗）；
  text+PNG → 图片卡；text+文件 → 文件卡；text+PNG+文件 → 文件卡。
- **复制/粘贴**：中文文本逐字粘贴到写字板；颜色卡还原 `#FF7F50`；文件卡
  粘贴到资源管理器生成 clip.mp4；图片卡粘贴到画图（720×450）。
- **拖入**：从资源管理器把 clip.mp4 拖到架子，生成 `来源 · 拖入` 文件卡，
  DB 记录绝对路径；拖拽 ghost 全程跟随（图片/文本两种）。
- **拖出**：图片卡拖到资源管理器落地 `图片_20261116_160915_b84f.png`（51 KB，
  拖拽时刻 + 每拖随机后缀）；文本卡拖到写字板在光标处插入原文。
- **搜索/置顶**：`clip.mp4` 两条结果、Enter 复制、Ctrl+P 置顶后架子置顶区
  首位；搜索行不向用户渲染无关的 OCR 徽标。
- **设置/隐私**：自动收起改为 0（DB 核验）；隐私预览四开关 + remove 样式
  实时反映（来源行消失、文本装饰条/内容已隐藏、媒体占位、仅文件数）；取消
  不写库；主题深色 + 靛蓝绳保存后架子即时换肤，重启保持。
- **边界/稳定**：暂停采集期间复制不入库（DB 核验）；删除→托盘撤销恢复；
  重启后 30 张卡与设置全部恢复；连按 10 次热键进程仍响应；20 次快速复制
  全部入库；101 个文件拒收并上屏常驻提示。
- **本轮修复**（`23307fd`）：101 文件拒收提示原为"内容过大"，与真实原因
  （路径数上限）不符；新增 Core `CaptureFailureText` 区分路径数超限/超大
  payload/读取失败，3 项单测，实机复核提示为"一次复制的文件超过 100 个，未采集"。

未纳入自动化结论：动画只以 35–50ms 帧序列捕获到淡入中间帧（精确时长未插桩）；
删除确认仍是系统 MessageBox，深色主题下保持系统浅色；合成环境里无 owner 的
OLE 复制会回退到前台进程，曾把来源显示为 Clothesline.App（真实用户复制时前台
是来源应用，不构成日常路径）。混合 DPI/任务栏四边/200%/减少动效/提权与 UWP
自动粘贴仍待用户实机验收。

## 设置隐私显示分区重构（2026-11-14）

用户指出隐私显示分区的 UI/UX 有问题，且"可见/不可见切换前后"缺少效果预览。
重构（`6a02d16`）：
- **两列布局**：左侧开关组（始终可见说明 + 5 项可隐藏字段 + 呈现方式），右侧
  **实时示例预览卡**——一个聚合样例卡同时含来源、图片画面、预览文本、链接
  （带 query）、文件行，切换任一开关即时反映效果，无需离开设置窗去架子核对；
- 预览卡复刻架子的真实呈现规则：模糊 = 装饰色条（原文从不渲染）、移除 =
  "内容已隐藏"占位、URL 遮罩 = 截断 ?/# 之后、文件隐藏 = "N 个文件"、来源
  隐藏 = 整行消失；链接行随预览呈现联动（隐藏时不存在泄露 query 的旁路）；
- 呈现映射抽为 Core 纯函数 `PrivacyPreviewState.From(DisplayOptions)`，单测
  6 项（全显/全隐/remove/URL 截断/联动忽略/文件计数防泄露）。

**实机验证**（UIA Toggle + 截图三态）：默认全显 → 四开关勾选（来源行消失、
文本变装饰条、文件行只剩计数）→ remove 样式（"内容已隐藏"占位）。过程中
   发现并修复一个启动崩溃：ComboBox 的 IsSelected 在 XAML 解析期触发
   SelectionChanged，而此时预览元素尚未创建（NullReference）——移除 XAML 级
   IsSelected（LoadSettings 的 SelectedValue 赋值负责初始选中）并在预览更新
   入口加元素就绪防御。全库 494 通过零失败。

## 设置面板滚动改用惯性模型（2026-11-14）



用户实测"叠加目标 + 指数趋近"后仍感僵硬：本质是固定步长分节接驳——几个
等尺寸滑行段拼出一整个滚动空间，分节感无法消除。按用户要求改用**惯性模型**
（`e5b251e`，手机/现代桌面同款）：
- 一格滚轮 = **一次速度脉冲**（900 DIP/s），视口按速度滑行、以指数摩擦
  （6/s）衰减——一格总行程 ≈150 DIP，快速连发时速度累积，一次连续滑行扫过
  大半面板，**扫过范围与输入节奏自然匹配**，不再有分节拼接感；
- 帧率无关（所有项乘 dt），撞上下边缘 velocity 清零干净停住，低速阈值
  （25 DIP/s）以下平稳落地；鼠标按下/关闭立即停；
- `FineScrollMath`（目标叠加模型）整体移除，新增 `WheelGlideMath`（纯函数：
  Pulse/Advance），单测 6 项（单格行程≈150、指数衰减、burst 积分、边缘
  清零、零 dt）。
实机录屏核验（MP4 交用户回放与亲手体验）：慢滚两格短滑行、五连发一口气
扫过大半面板、滚回顶部精确复位。全库 488 通过零失败。



用户反馈设置面板滚动"沉重缓慢"。实测定位：一格滚轮仅 30 DIP（比平台默认
还小）且每次滚轮重启一段 160ms 动画 —— 连续滚动被锁死在约 190 DIP/s，
1500 DIP 的面板要滚 8 秒。重做（`2c93b46`）：
- 一格步长 30 → **150 DIP**（约三行半设置行，整个面板几次滚动即可走完）；
- 连续格**叠加到动画目标**（NextTarget 基于目标而非半途 offset），不再互相
  重启；
- 动画改为**帧率无关的指数趋近**（k=0.018/ms，60fps 下约 130ms 到位 90%），
  快速连发读作一次轻快的连续滑行；
- 滚动条拖动/分区跳转仍可随时接管（鼠标按下即停动画），分区导航改用同
  一滑行动画。
   实机量化：一格精确 150 DIP（2 格位移 450 物理 px）、5 格直达面板底部区段
   （clamp 生效）、滚回顶部精确复位（无漂移）。单测更新（步长/叠加/clamp），
   全库 486 通过零失败。（已被惯性模型取代，见上一节。）

## 启动补采设置开关（2026-11-14 方案 C）



用户决策：启动补采保留为默认行为，但加一个设置开关（默认开）。实现：
- `AppSettings.StartupCatchUpEnabled`（默认 true；旧配置文件缺键反序列化
  为 ON，roundtrip 单测覆盖显式 OFF/缺键/全新三种情形）。
- 设置窗"采集与隐私"分区新增"启动时捕获当前剪贴板"开关 + 说明文案，
  加载/保存与既有开关同模式。
- 启动接线改为 `runStartupCatchUp: _settings.StartupCatchUpEnabled`。
- 实机验证闭环：默认 ON（启动前复制 → 补采入库，payloads 2→3）；持久层
  写入 OFF（走真实 SettingsStore 管线）→ 启动前复制 → 不捕获（4→4）；
   设置窗 UIA 树 13 个 CheckBox 全部可访问（新开关 index 3）。

## 全量实机走查回归与文件夹误报修复（2026-11-14）



最新构建（裁切线可见性 + 启动补采）上的全量走查回归：启动/首启补采（用户
剪贴板内容作为首卡入库，行为符合设计）、七类内容上绳、组合优先级（text+PNG
→ image）、点击复制（颜色 token / 链接完整 URL / 文件卡回传 FileDropList 含
目录路径 / 图片卡 ContainsImage）、WordPad 粘贴（混合格式剪贴板时目标自选
格式，ride-along 文本被选中——目标侧行为，非缺陷）、拖出 ghost + Explorer
落地 + 持续 ESC 取消、101 拒收与超长拒收 sticky toast、空白不入库、搜索窗
"walk" 过滤命中文件卡与文本卡、10 连复制 + 10 次热键开关后进程存活且架子
响应、裁切线三态（front 右线 / 双线同框 / 尽头左线）全部复核通过。

**走查发现并修复**：`ebd0df7` —— 文件卡的存在性探针只用了 `File.Exists`，
**真实存在的文件夹被误报"文件已不存在"**（实机：新建文件夹上绳即带警示
徽标）。探针改为 `File.Exists || Directory.Exists`（架子卡与搜索行两处），
单测 2 项（投影层目录判定 + ClipCardViewModel 真实临时目录回归），全库
484 通过零失败；修复发布后实机复验：误报徽标消失。

环境教训：Windows.Tests 在应用实例运行时存在计时敏感瞬态（复跑全绿）——
跑该套件前先停应用实例；中文 IME 前台下 SendKeys 会被组词拦截（Ctrl+Space
切英文后正常）；UIA 点击架子卡片必须确认目标在视口内（视口外卡片的
BoundingRectangle 为负/超界坐标）。

## 裁切线可见性与启动补采（2026-11-14）


1. **虚线可见性增强**（`91fa4f2`）：用户反馈 1.6 DIP @ 0.6 的细虚线需仔细辨认；
   加粗至 2.2 DIP、透明度 0.85、剪刀符 0.95。右缘特写实测清晰可辨（E17）。
2. **启动剪贴板补采**（`5607925`）：应用启动后采集管线就绪前发生的复制
   （自动启动后立即复制）此前会静默丢失。现在监听器挂接后、worker 启动前
   同步补采一次当前剪贴板状态：走正常生成路径（隐私过滤、指纹去重、格式
   白名单全部生效），catch-up 生成带标志——已入库的卡保持原时间戳与来源
   （不虚构"刚刚复制"），读失败静默（启动时无用户动作可报告），暂停状态
   跳过。单测 4 项（读取、静默失败、暂停跳过、时间戳保持），全库 482 通过
   零失败。实机验证：启动前复制 → 启动 → 卡片入库（日志 startup catch-up）；
   重启未复制 → 库不变（catch-up 与存储指纹去重，不产生虚假更新）。

## 全流程实机走查与缺陷修复（2026-11-14 第二十二/二十三轮）


用户要求覆盖全部基本/复杂/边界流程的演示式走查（清单见 ACCEPTANCE_CHECKLIST
§15），过程中发现并修复五个缺陷，全部有提交、测试与实机复验：

1. **101 文件拒收完全静默**（`875dd7e`）：读取层把 over-limit HDROP 转为
   `RejectedTooLarge`（code=file-list-too-many-paths）→ 用户可见 toast + 日志；
   E2E 升级为断言日志行（`WaitForLogLine` helper）。
2. **同一卡重复拖出必同名冲突**（`79bbaca`）：导出名改为"拖拽时刻 + 每拖随机
   后缀"，复用逻辑随之移除（唯一名下不存在重写）；实机两次拖出落地
   `…032319_798d.png` / `…032338_702f.png` / `…033106_cb01.png` 三个不同名。
3. **UWP 前台热键被吞**（`a53cdd1` + ADR-015）：`ChordKeyboardHook` 精确过滤
   已注册组合键（其余按键原样放行），hook 吞键 = RegisterHotKey 语义不双触发；
   App 接线改 BeginInvoke（LL hook 回调禁止同步等 UI）。
4. **hook 回调委托被 GC 回收 → FailFast 崩溃**（`1a231ab`，修复 3 引入的缺陷，
   事件日志 FailFast 栈定位）：委托改 static readonly 保活 + 静态实例引用；
   GC 压力实机复验（8 张大图采集触发 GC 后热键仍正常、进程存活）。
5. **卡片 UIA 名是类型名**（`13663ae`）：ContentPresenter 层补
   AutomationProperties.Name 绑定 AccessibleName——读屏用户此前听到的是
   "ClipCardViewModel"。

实机走查通过项（本轮）：空状态、五类内容卡、15 组文件类型徽章、text+PNG
优先级、指纹去重、超长文本拒收 toast、100 文件一张卡、101 拒收、点击复制→
UWP 记事本逐字一致、10 次快速复制压力（DB 核验）、重启持久化、深色主题晾衣绳
与 ghost、隐私脱敏 ghost（锁图标占位，无像素泄露）、Esc 取消拖拽（无残影）、
G15–G23 拖拽粘连预览全项（第二十一轮）。

遗留（如实标注）：
- **Explorer 预览窗格 drop 挂起**（第二十一轮发现）——待用户真实鼠标复验。
- H 查看器本轮双击注入未打开（ClickCount 判定对注入事件的边界），沿用 §13
  H01/H03/H07 实测记录。
- 演示环境干扰记录：Magpie 虚拟缩放摇摆（1920↔1280 坐标系）、外部剪贴板写方
  竞态、UWP 记事本自动化陷阱——均为工具/环境问题，非产品缺陷。

## 拖出粘连预览（2026-11-14 第二十一轮）

按用户需求实施"拖出卡片的鼠标粘连预览"（Explorer 式拖拽图像，ADR-014），并完成
端到端实机验证。此前轮次记录的"合成注入无法触发 DoDragDrop"结论被推翻：注入按下
前补一次 1px 鼠标晃动并按住 250ms 即可稳定触发 OLE 拖出循环。

- **实现切片**（各有独立提交与测试）：
  - `DragGhostPlacement`（Core 纯数学）：光标右下偏好放置 + 越界翻转到对侧 +
    夹取在所在显示器内；物理像素计算，8 项单测。
  - `DragGhostContent`（App 投影）：从 `ClipCardViewModel` 投影 ghost 内容，隐私
    规则与卡片完全一致——隐藏缩略图 → 占位、隐藏路径 → 仅"N 个文件"、隐藏预览
    → 不渲染正文；14 项单测。
  - `DragGhostWindow`（App）：无边框置顶点击穿透窗口
    （`WS_EX_TRANSPARENT|WS_EX_NOACTIVATE|WS_EX_TOOLWINDOW`），15ms DispatcherTimer
    轮询 `GetCursorPos` 跟随（OLE 模态循环泵消息期间 DispatcherTimer 正常触发），
    `MonitorGeometry.FromPoint` 提供光标所在显示器全矩形与 DPI 换算；
    `ThemeTokens` 抽取共享明暗画刷映射（晾衣绳与 ghost 同源）；STA 冒烟 4 项。
  - 接线：`Card_PreviewMouseMove` 在拖拽数据构建成功后 Begin/End ghost。
- **实机验证**（ACCEPTANCE_CHECKLIST §14，证据 `artifacts/evidence/drag-ghost/`）：
  四类卡 ghost（图片/文件/文本/颜色）全部按设计渲染并跟随；图片落地资源管理器
  （友好命名 PNG）、文件卡复制落地、文本卡拖入记事本插入 29 字符；边缘翻转、
  松手即收、连续拖拽回归通过。
- **实机发现并修复**：第一次拖出后所有后续拖拽静默失效——OLE 循环吞掉鼠标松开
  导致 `_dragInProgress` 永不复位；改为拖拽 `finally` 中后台优先级延迟复位
  （`b136c10`）。
- **新风险（待用户真实鼠标复验）**：拖到资源管理器预览窗格松手，Explorer 侧挂起
  整个拖拽（UI 线程栈证据 `DoDragDrop` 未返回，dump 提取后已删除），ghost 冻结、
  自动收起停摆；三次正常 drop 的拖拽无此现象，仅该目标复现一次。Esc 取消路径、
  隐私脱敏 ghost、深色主题 ghost 本轮未注入验证（G21/G22/G23），待用户复验。

## 实机验收清单与第二轮走查（2026-11-13 第二十轮）

新增 `docs/ACCEPTANCE_CHECKLIST.md`：把「场景 · 用例 · 边界」一次列全（启动/托盘/
热键、内容类型采集矩阵、15 组文件类型徽章、组合优先级、浏览视觉、复制粘贴、拖拽、
查看器、搜索、设置、持久化/撤销、隐私边界、动效稳定性，共 13 组），并记录本轮
computer-use + UIA + 坐标注入的逐组实机结果与截图
（`artifacts/evidence/live-check/`，隔离数据根 `artifacts/live-check`）。

本轮实测新覆盖：101 文件列表拒收、1.2 MiB 文本拒收提示上屏、三格式（Unicode+HTML+
RTF）同库、text+PNG 优先级、15 组文件徽章逐卡核对、托盘菜单暂停/恢复采集（暂停期间
复制不入库、恢复后入库，DB 核验）、连续删除 + 托盘撤销（DB 核验）、深色/浅色主题与
靛蓝绳色、OCR 开关保存→存量回填→真实引擎识别（`ocr: done chars=15`）、OCR 文本命中
搜索、搜索窗 Ctrl+P 置顶（DB 核验）、删除确认框/清空确认框归属与取消两路。

走查中发现并修复（各有提交与测试）：

- 深色主题下图片缩略图外框是硬编码白色 → 跟随 `SurfaceBrush`。
- 卡片头部徽章行会顶到时间文本下方 → 两列 Grid，徽章列受限。
- 连续删除时被取代的撤销槽位泄漏缩略图文件（整个会话）→ 撤销取代路径与
  "撤销时同内容已再采集"路径同步删除缩略图。
- 搜索行不显示图片为何命中 → 新增"文字识别"徽标（投影层单测：仅带 OCR 文本的图片）。

受限未自动化（待用户实机验收）：OLE 拖出（合成注入无法触发 DoDragDrop，代码路径有
单测）、多显示器混合 DPI、任务栏四周停靠、200% 缩放、减少动态效果、自动粘贴在提权/
UWP/RDP 目标下的行为、锁屏/RDP 恢复。

验证：Core 272 / App 113 / Storage 35 / Windows 19 = 439 全绿（Debug 与 Release），
E2E 51 项 opt-in 跳过；便携包重发布 + 重打包，`--smoke-exit` = 0，
新 ZIP SHA-256 见"当前状态"。

## 测试架构改进（2026-11-13 第十九轮）

评审中标记为"记录取舍"的三项测试架构债已清偿：

- **验收测试不再自带 UI 栈**：OCR fixture 由"测试内用 WPF 渲染"改为仓库内置
  4.7 KB PNG（`Fixtures/ocr-token.png`，`EmbeddedResource`），验收项目删除
  `UseWpf`。收益：fixture 不再依赖已装字体与 DPI，验收项目回归"只驱动出货
  二进制"；测试框架升级也不会波及输入生成。
- **设置种子走真实序列化路径**：改用 `SqliteDatabase.Initialize()` +
  `SettingsStore.SaveApp(new AppSettings{...})`，删掉手写 DDL 与第二份 JSON
  字面量——`AppSettings` 字段或序列化变更现在会在编译期/测试期失败而不是静默
  漂移。
- **OCR 失败快速定位**：等待识别文本时同时读宿主日志，出现 `ocr: skip` /
  `ocr: failed` 立即以该行失败，不再把"原生运行时或模型缺失"读成 120 秒超时。
- **共享 STA 辅助类**：`StaHarness`（STA 线程 + `DispatcherTimer` 泵 + Join
  超时 + `ExceptionDispatchInfo`），presenter 测试改为委托，避免第二个 UI
  测试复制泵实现。
- **计数语义**：`ClearUnpinned` 返回的首元素更名为 `PayloadCount`（它数的是
  payload 文件数，多格式卡片会贡献多个），契约、实现与测试同步；新增双格式
  卡片用例证明计数与返回路径一致。

验证：Core 272 / App 112 / Storage 34 / Windows 19 / E2E 51 = **488**，
Debug 与 Release 均 exit 0；便携包重发布 `--smoke-exit` = 0。

## 代码评审批次（2026-11-13 第十八轮）

两路评审（code-reviewer 规范/安全 + architect 权衡）对第十七轮改动给出
REQUEST CHANGES / WATCH，核心结论一致：保持机制用布尔旗标表达不了实测出的
事件顺序，且修复本身没有接线级测试。已逐项修复：

- **保持改为状态机**（`ShelfHoldState`）：菜单保持做身份校验（`x:Shared="False"`
  每次新建实例，迟到的 `Closed` 不得释放当前菜单的保持）；模态保持改为深度计数
  的可释放作用域（嵌套确认按序释放）；保持期间 `TryHide` 暂存隐藏请求并在最后一
  个保持释放后重放；真正隐藏时重置指针旗标（隐藏窗口收不到 `MouseLeave`）。
  测试从"真值表"升级为**事件序列**（菜单打开→指针离开、嵌套模态、迟到 Closed、
  延迟隐藏重放），共 17 项。写测试时立刻抓到 `BeginModal` 忘记自增的实现缺陷。
- **确认框 owner 抽为纯决策**（`ChooseConfirmOwner`）：搜索窗优先、退场淡出中
  的窗口不参与、无 owner 可表达；配 7 项测试。
- **Toast 单一权威**：`ToastPolicy.For` 一次决定时长/是否保持/提示文案，presenter
  只读结果；清掉 6 处对 Warning 传入 `sticky: true` 的死旗标（策略本就会丢弃，
  API 一直在说谎）。
- **异步失败可见**：OCR 识别/复制两条 fire-and-forget 链路用 `GuardAsync` 包裹，
  异常变失败 toast 而不是未观察任务。
- **测试可靠性**：STA 泵改为 `DispatcherTimer` 驱动（不再占满一个核）、`Join`
  带超时、`ExceptionDispatchInfo` 保留原始栈、退出时 `InvokeShutdown`；重复复制
  的 E2E 改为等 `last_copied_at_utc` 真正前进而非固定 sleep；OCR 关闭态改为断言
  日志里根本没有 `ocr:` 类别行；OCR 断言覆盖两个词（含唯一数字）；fixture 渲染
  异常不再拖垮测试宿主。
- **文档**：新增 ADR-013（为何确认框必须 owner、保持语义），docs/06 §9.1 记录
  toast 与保持规则，docs/03 记录 tool window 的对话框陷阱；CHANGELOG 去重分组。

实机复验（重构后）：菜单打开 11s（超过 8s 自动收起）晾衣绳仍在位；删除确认框
在晾衣绳之上可见，取消不删除。

## 实机联调修复（2026-11-13 第十七轮）

用 computer use 驱动真实桌面走查，发现并修复两个只有实机才暴露的缺陷：

- **弹窗把晾衣绳顶掉**：打开卡片右键菜单会触发 `MouseLeave`，倒计时在菜单
  下方重新启动，晾衣绳连菜单一起消失；且 WPF 的 `Closed` 事件在 popup 窗口
  内触发，窗口级处理器收不到。改为把"是否允许倒计时"抽成纯规则
  `ShelfHoldPolicy`（悬停/sticky toast/菜单打开/模态框四个保持条件），由菜单
  自身在 `Closed` 里释放保持。
- **确认框跑到别的窗口后面**：删除与"清空未置顶历史"用的是无 owner 的
  `MessageBox`；从置顶且不激活的晾衣绳弹出时会落在前台程序之后，用户根本看
  不到，于是"清空"静默不执行。改为统一 `ShowConfirm`：owner 指向前台可见的
  搜索窗或晾衣绳（被拥有者永远在其 owner 之上并继承 Topmost），并在框存续期
  间对晾衣绳调用 `BeginModalHold`——`MessageBox.Show` 期间调度器仍在跑计时
  器，否则晾衣绳会在框下自行收起，框随之失去 owner 再次下沉。

实机走查覆盖（截图 `artifacts/evidence/ux-check/cua-*`）：托盘左键显示晾衣绳 /
右键菜单（含"撤销最近移除"置灰与可用两态）、暂停采集与恢复（暂停期间复制不
入库、恢复后入库）、置顶、查看全文窗口、图片预览窗（缩放 −/+/重置）、搜索窗
（OCR 文本命中图片卡、Enter 复制出 DIB/DIBV5、Delete 确认框删除）、设置面板
（OCR 开关保存 → 自动回填存量图片 → 真实引擎识别成功）、复制识别文字（剪贴
板逐字一致）、清空未置顶历史（仅留置顶卡）、删除确认的"确定/取消"两路。

新增测试：`ShelfHoldPolicyTests` 8 项（含菜单保持与模态保持）、
`ClearUnpinnedTests` 3 项（置顶行保留、payload/缩略图路径上报）、OCR E2E 2 项
（重复复制同图仍单卡且保留 OCR 文本、识别不改变 payload 字节/指纹/缩略图）。

## OCR 拓展与 Toast 生命周期（2026-11-13 第十六轮）

- **OCR 能力拓展**：图片卡右键新增"识别图中文字"（按需单卡识别，未开启后台
  OCR 也可用，结果进入搜索）与"复制识别文字"（有识别文本时显示，复制到剪贴
  板并显示成功/失败提示）；开启 OCR 设置时自动回填存量图片卡（上限 200 张，
  提示"已开始为 N 张历史图片识别文字"）。实机链路验证：识别 → 菜单切换 →
  复制文本（剪贴板内容与画面一致）。
- **Toast 生命周期重构**：新增 `ToastCategory`（Success/Info/Warning/Failure）
  与 `ToastPolicy` 纯规则——分类时长（成功 2.4s / 信息 3.2s / 警告 5s /
  失败 sticky），失败类持续存在但受 30 秒上限（不会永久钉住晾衣绳）；
  所有提示可点击关闭（"点击关闭"提示只在持久性提示上显示）；toast 为纯文
  本条，无左侧严重级别色条（级别由时长与提示表达）；toast 关闭后恢复自动
  收起倒计时。全部状态调用点按语义归类（复制/撤销=Success、暂停/恢复=
  Info、上限/不可用=Warning、采集失败/快捷键冲突/监听失效=Failure）；
  UIA 可访问名随消息更新。
- **右键菜单期间保持晾衣绳**：弹出卡片菜单会夺走指针悬停状态导致自动收起
  倒计时在菜单打开时触发、晾衣绳从菜单下方消失；现在菜单打开期间暂停倒计
  时，菜单关闭后重新计时（实机发现并修复）。
- 验证：Core 272 / App 95（+ToastPolicy 4 项、Toast presenter 8 项、回填
  1 项、拖入类别断言）/ Storage 30 / Windows 19 + E2E 49（新增 OCR 回填
  启用/默认关闭门控 + 日志隐私断言）全部通过；实机截图
  `artifacts/evidence/ux-check/live-07–13`（成功提示无色条、失败 sticky
  "点击关闭"、点击消失、图片卡 OCR 菜单两项切换、识别进行中、复制识别文
  字剪贴板校验）。

## OCR 实施（2026-11-13 第十五轮）

按 ADR-011 的暂缓项与用户指示（采用 Baidu 开源 OCR）实施图片文字搜索：

- **技术定案（ADR-012）**：选 PaddleOCRSharp 6.2.0（Baidu PaddleOCR PP-OCR
  中文模型 + CPU 推理，Apache-2.0，离线本机）替代 Windows.Media.Ocr——无需
  TFM 升级、不依赖 OS 语言包，中英模型随包分发；已回退此前为 WinRT 做的
  TFM 变更。关键坑：PaddleOCRSharp 对 Paddle.Runtime.win_x64 声明了
  `exclude="Build"`，原生 paddle 运行时 DLL 不会随包复制，必须直接引用
  `Paddle.Runtime.win_x64` 才能让 `paddle_inference.dll` 等进入输出目录。
- **契约与存储**：Core 新增 `IOcrProvider`/`OcrRecognition`；schema 升级
  v1→v2（`clips.ocr_text` 可空列，迁移保留全部数据并测试锁定）；
  `IClipRepository.SetOcrText` 只更新该列；Upsert 刷新不覆盖既有 OCR 文本。
- **引擎封装**：`PaddleOcrProvider` 懒加载模型（首次数秒）、引擎级串行化、
  原生初始化失败标记进程内不可用并优雅停用（不影响采集）；识别结果聚合
  TextBlocks，上限 8000 字符。
- **后台 worker**：`ImageOcrWorker` 独立队列（不阻塞采集链），设置门控
  （`OcrSearchEnabled`，默认关闭），pending 去重含"处理中"竞态，已完成卡片
  不重跑；日志只记耗时/字数，绝不记录识别内容。
- **搜索接入**：`SearchQuery.Matches` 纳入 `OcrText`，参与类型/时间筛选；
  图片卡可按画面里的文字命中。
- **验证**：Core 272 / Storage 30 / App 79（含 worker 门控、去重、降级 7 项
  新测）；实机全链路通过——开启设置 → 采集 dibgen 图片 → 后台识别
  （`ocr: done chars=44 elapsed=4617ms`，首次含模型加载）→ `ocr_text` 落库
  → 搜索"画质"命中图片卡（证据 `artifacts/evidence/ocr-check/01–02`）。
  全量 398 项非 opt-in 测试 + 47 项真实剪贴板 E2E 通过（共 445）。
- NOTICE.md 已登记 PaddleOCRSharp/Paddle.Runtime（Apache-2.0）；便携包体积
  因内置模型显著增大；多语言/手写体精度属上游模型能力，需实机评估。

## 文件类型覆盖与联调扩充（2026-11-13 第十四轮）

针对"用例/场景不够全面、文件类型未完全覆盖、不同类型在不同操作下的展示需补全"
的反馈，本轮完成：

- **文件类型覆盖扩展**：`FileKindInfo` 从 9 组 60+ 扩展名扩展到 15 组 130+
  扩展名（新增电子书/设计/字体/数据/镜像/3D 六组，补齐 log/toml/avif/nef/
  m4v/opus/tgz/zst/jar/deb/php/swift/gradle/ipynb/bat 等常见类型）；封面
  调色板同步 15 组专属配色，并有"每组配色存在且互异"的测试锁定。
- **溢出徽章**：文件列表超过 3 种类型时显示"…更多"标记（16 类列表实测），
  不再静默丢弃其余类型信息。
- **拖拽按类型补全**：`CardDragService` 改为依赖存储契约并补齐每类型单测
  （文本/颜色/文件/图片/缺失/载荷损坏/降级路径）；颜色卡现在可以拖拽为
  文本（此前不可拖）。
- **E2E 扩充 5 项**（42 → 47）：整段颜色值采集、文本+PNG+文件三者同时存在
  的优先级、文件夹路径 HDROP、100 文件上限采集、101 文件超限拒绝。
- **实机联调流程**（证据 `artifacts/evidence/ft-check/01–06`）：16 种真实
  类型文件列表的徽章/封面/路径；3D/电子书/镜像新封面实机；颜色卡右键菜单
  （仅基础项）；颜色卡点击还原原始 token（剪贴板校验）；搜索"颜色"筛选
  精确到 1 条结果。
- 验收：Debug/Release 全量 388 项非 opt-in 测试 + 47 项真实剪贴板 E2E 全部
  通过（共 435）。

## P2 实施第一批（2026-11-12 第十三轮）

对照 PRD（docs/01 §5）与 ADR-010：MVP 与 P1 已全部落地；应用户"继续实施开发
计划"的指示，P2 中可行、可验证的三项本轮完成，其余保持暂缓并更新决策记录。

- **颜色卡片**（新 `ClipKind.Color`）：整段文本是单一颜色值（`#RGB/#RGBA/
  #RRGGBB/#RRGGBBAA`、`rgb()/rgba()`、`hsl()/hsla()`、27 个常见 CSS 颜色名、
  transparent）时采集为颜色卡，`DisplayTitle` 存规范形式（`#RRGGBB[AA]`）。
  卡片显示真实色块；隐私上色块即内容——隐藏预览时色块退为中性灰，不泄露
  颜色。点击复制原始文本，搜索筛选新增"颜色"。
- **代码分类呈现**：`CodeSnippet` 双信号启发式（括号/分号/关键字/标签/箭头/
  注释/SQL/缩进，另加开头花括号与 shebang 强信号）识别代码片段并猜测语言
  （JSON/HTML/XML/SQL/C#/Python/JavaScript/CSS/Shell），文本卡显示"代码 ·
  语言"徽章与等宽字体预览。仅影响呈现，存储仍是 Text；隐藏预览时语言徽章
  一并隐藏（不泄露"这是 C#"）。
- **显示器布局记忆**：托盘"显示晾衣绳"记录用户选择的显示器设备名到
  `LastManualMonitor`（持久化），下次手动呼出优先回到该显示器；显示器拔除
  时回退跟随前台。复制触发的显示仍跟随前台。
- 暂缓并记录理由（ADR-011）：OCR 搜索需 WinRT/TFM 表面变更；图片标注与
  标签板/收藏板为大型 UI 且需求未验证；每屏独立晾衣绳涉及窗口模型重构。
- 验证：Debug/Release 全量 350 项非 opt-in 测试 + 42 项真实剪贴板 E2E 全部
  通过（共 392）；实机截图 `artifacts/evidence/p2-check/01–02`（三种颜色卡
  色块、C#/JSON 代码徽章与等宽预览）。多显示器记忆行为与 OCR 语言包依赖
  需用户实机验收。

## E2E 补充与实机回归（2026-11-12 第十二轮）

按要求完成一轮全量 E2E 与联调，并补齐未覆盖的场景与边界用例：

- 新增 E2E 7 项（Acceptance 35 → 42）：文本+PNG / 文本+文件列表同时存在时的
  分类优先级、超 1 MiB 文本拒绝且 0 卡片、空 CF_HDROP 拒绝、30 个文件列表
  完整保留路径、同一文件列表去重、CF_DIB 写回字节原样。
- 新增单元/集成测试：`SettingsStore` 持久化往返/缺省/覆盖（Storage 23 → 26）；
  `MaskUrl` 边界（空串、仅 `?`、仅 `#`）与 `HiddenContentStyle` 宽松解析
  （Core 179 → 189）；脱敏边界用例（App 51 → 55）。
- 实机发现并修复真实缺陷：采集失败提示绕过了"sticky 先上屏"包装器，写在
  隐藏窗口上（超限文本被拒后用户看不到原因）。现在所有采集失败统一走
  `App.ShowStatus`；实机复测晾衣绳自动带出并显示"有一条内容过大，未采集"。
- 修复脱敏呈现边界：载荷不可用时不再显示"内容已模糊"色块（避免承诺一个
  模糊原文，实际却不可复制），只显示不可用警示与已脱敏徽章。
- 实机走查（证据 `artifacts/evidence/e2e-check/`）：排除列表文本框保留自己的
  滚轮（UIA 实测文本框 48 / 页面 0）；隐藏文件名 + 缺失文件只显示数量与
  "文件已不存在"，不泄露文件名与类型；30 个文件卡片数量汇总与类型徽章正确。
- 验收：Debug/Release 全量 286 项非 opt-in 测试 + 42 项真实剪贴板 E2E 全部
  通过（共 328）。

## 设置滚动与隐私边界（2026-11-12 第十一轮）

- 设置面板滚动：新增 Core `FineScrollMath`（一格 30 DIP，平台默认约 48）与
  160ms 三次缓出动画；`PreviewMouseWheel` 挂在 `SectionScroll` 上，既让滚轮
  变细，也阻止指针停在主题/自动收起下拉框上时滚轮改掉选项（这是表单里常见
  的误操作）。分区跳转、拖动滚动条会取消进行中的缓动。
- 隐私契约：`DisplayOptions` 明确区分"始终可见"的结构信息（卡片类型、时间、
  置顶/可用状态、文件数量、富文本标记）与可隐藏的内容（来源应用、文本与链接
  正文/域名、文件名称与路径、图片/视频画面、链接查询参数）。设置面板按这两组
  分开展示，只有常见的隐私顾虑才提供开关。
- 脱敏呈现：新增 `RedactionStyle.Blur`（默认，只绘制装饰性模糊色块与锁提示，
  不渲染也不向 UIA 暴露原文）与 `RedactionStyle.Remove`（连占位一起省略）；
  设置中可选择，保存到 `AppSettings.HiddenContentStyle`。
- 精确边界：隐藏来源时来源行整体消失（不再显示"来源已隐藏"占位）；隐藏链接
  内容时域名也一并隐藏；文件名称隐藏时只保留数量、通用封面与"文件名已隐藏"
  提示；图片/视频隐藏时使用抽象渐变占位，不加载真实像素。
- 脱敏徽章按卡片类型判断：只有该卡片确实隐藏了内容才显示"已脱敏"；只隐藏
  图片画面不会再给文本/文件/链接卡误加徽章。隐藏查询参数的链接会显示徽章。
- 文件卡空态封面：用类型色（PDF/文档/表格/演示/图片/音视频/压缩包/安装包/
  代码）绘制带折角的文件封面，多文件时叠一张背板；文件名称隐藏时退回中性
  "文件"封面，不泄露类型。封面不读取源文件，只是代表性占位。
- 验证：Debug/Release 全量 269 项非 opt-in 测试 + 35 项真实剪贴板 E2E 全部
  通过（共 304）；实机截图 `artifacts/evidence/privacy-check/01–08b` 覆盖设置
  分区、滚轮一格 30 DIP、滚轮悬停下拉框不改值、Blur/Remove 两种脱敏、文件
  封面与按卡片类型的脱敏徽章。

## 架构 WATCH 收尾（2026-11-12 第十轮）

第九轮记录的四项遗留已全部完成，仍按"小切片、可回退、先测试后提交"处理：

- `CardCopyService` 改为依赖 `IClipRepository`/`IPayloadStore` 契约，新增
  `CardCopyServiceTests` 9 项：有效/损坏载荷、删除卡片、写入失败、PNG 导出、
  文本读取与预览回退。`TextPayloadReader` 同步改用 `IPayloadStore`。
  `GetPreviewPngAsync` 现在只接受 PNG 或 DIB/DIBV5，文本等其它格式不会再被
  当成 PNG 字节导出。
- 新增 `ShelfToastPresenter` 持有提示文本、可见性、单一计时器与 sticky 标志；
  窗口只负责"提示后重新计算自动收起"，`_toastTimer`/`_stickyStatus` 从窗口移除。
- 卡片右键菜单移入 `Window.Resources`（`x:Shared="False"`），菜单项用稳定的
  Tag 分组，文本卡显示"查看全文"，图片卡显示"查看原图/复制为 PNG"，置顶标题
  随状态翻转；窗口代码只负责设置 DataContext 与显隐。
- 新增 `ShelfDropIngestion`：空拖入、采集拒绝、存储异常都落到 sticky 提示，
  取消不误报为失败；App 只负责构造与事件接线。新增 5 项单测（用假
  `IClipHistorySink`，不碰真实剪贴板/数据库）。
- 验证：Debug 与 Release 全量 255 项非 opt-in 测试 + 35 项真实剪贴板 E2E
  全部通过（共 290）；实机截图 `artifacts/evidence/watch-check/01–14` 覆盖
  三类卡片菜单、置顶标题翻转、成功提示自动消失、失败提示在 8 秒自动收起
  阈值后仍保持晾衣绳可见。拖入的真实鼠标拖放路径沿用此前实机验证，本轮
  以单测锁定逻辑。
- 至此第九轮记录的"仍留待后续"清单已清空；剩余待办仅为用户实机验收项
  （自动粘贴焦点/提权窗口、具体聊天软件拖入、托盘鼠标交互、混合 DPI）。

## 架构 WATCH 清理记录（2026-11-12 第九轮）

按"小切片、可回退、先测试后提交"的方式处理审查遗留的架构 WATCH 项：

- 统一隐私投影：新增 `ViewModels/ClipProjection`，卡片与搜索行共用同一套
  脱敏/文件汇总/徽章规则；文件列表 JSON 由两次解析降为一次；Discreet 模式
  （隐藏文件路径）下不再显示"PDF/音视频"等内容元数据徽章（隐私契约补洞）。
  App.Tests 新增 10 项投影测试（掩码、来源隐藏、Idle 归一、徽章上限、探测上限、
  占位图、两个 VM 结果一致）。
- 抽出 `ShelfDropPayloads`：原先 App 中零测试的私有静态拖入构造器独立成类，
  App.Tests 用真实 `DataObject` 覆盖文件/文本/两者并存/位图降级/忽略规则共 6 项。
- 类型化复制结果 `CopyResult`：`CardCopyService`、`AutoPasteService`、搜索窗口与
  窗口状态提示全部改走 `Succeeded`，删除 `IsFailureStatus` 字符串白名单与
  自动粘贴前的字符串比较；"复制成功但跳过自动粘贴"归为成功（剪贴板已有内容）。
  新增 3 项测试（失败透传、目标失效降级、成功/失败构造）。
- 抽出 `ShelfScrollController`：三条滚动输入（箭头/wheel/触控板横滑）共用一套
  缓动与取消语义，步进宽度由已实化卡片容器推导（不再硬编码 268），窗口
  735→658 行；纯数学抽为 Core `ShelfScrollMath`，6 项单测。
- 常驻提示契约：sticky 状态会暂停自动收起（直到下一次状态或手动收起），
  并统一经 App 包装器先上屏再提示——用户不会在 3 秒自动收起时错过失败原因。
- 验收：全量单元 241（Core 176 / App 26 / Storage 23 / Windows 16）与真实剪贴板
  E2E 35 项全部通过（共 276）；App.Tests 已加入解决方案，根目录 `dotnet test` 一次跑全。
- 当时留待后续、已在第十轮补齐：`ClotheslineWindow`/`App` 的进一步拆分
  （Toast presenter、右键菜单移入 XAML）；拖入管线独立为 `ShelfDropIngestion`；
  `CardCopyService` 改依赖存储契约并补齐直接单测。

## UX 补全轮记录（2026-11-12 第八轮）

- 新功能"查看全文"：文本/链接卡右键 → 查看全文，只读窗口显示完整内容、字符数与
  "复制全文"按钮（Esc 关闭、Ctrl+C 复制选中）；文本读取抽为共享的
  `TextPayloadReader`，复制/拖拽/查看三条路径共用（消除三份重复逻辑）。
- 修复：图片卡双击不再"先复制一次再打开预览"（首次点击的复制延迟到双击窗口之后，
  第二击取消并打开预览，剪贴板不再被意外改写）。
- 修复：采集失败与快捷键注册失败等 sticky 提示现在会把晾衣绳带上屏（此前显示在
  隐藏窗口上，用户永远看不到）；空状态的快捷键提示跟随设置动态生成。
- 修复：搜索窗口置顶/删除后的刷新按 Id 保持选中行（原先按序号，重排后选错行）。
- UX：设置窗口顶部"跳转到"分区锚点（采集/排除/快捷键/容量/隐私显示/外观）；
  查看器变换按钮加文字标签（左转/右转/横翻/竖翻，镜像只作用于图标）。
- 测试：Core 168 / App 7 / Storage 23 / Windows 16 / Acceptance 35 共 249 项通过；
  实机证据 `64–70`（全文窗口、复制校验 285 字符、设置导航、查看器标签）。

## 代码审查修复记录（2026-11-12 第七轮，范围 5ce1051..1fa64e1）

双 lane 审查（质量/安全 + 架构反面视角）结论为 REQUEST CHANGES / WATCH，全部 HIGH 与
MEDIUM 已按序修复，架构 WATCH 项一并落实：

- HIGH 可见窗口（60 张）填满后新采集被"手术式插入"的边界守卫吞掉：改为按 Cards 中的
  槽位判定可见性并淘汰最旧卡；移除可见卡时提升首张隐藏卡。新增
  `tests/Clothesline.App.Tests`（7 项 VM 测试，无 WPF 依赖）锁定窗口边界。
- HIGH 触控板横滑从 lParam 高位字（光标 Y）读取 delta：WM_MOUSEHWHEEL 的 delta 在
  wParam 高位字，已修正。
- 自动粘贴成功（"已粘贴到 {target}"）被误判为失败而常驻：成功分类纳入该前缀。
- 搜索框有文字时 Delete 键只编辑文本，不再误触发行删除；删除确认框默认按钮改为
  "取消"；陈旧卡片（已被删除）先早退，不再弹确认框或覆盖待撤销槽位。
- 状态 toast 改为单计时器：陈旧的成功计时器不再隐藏新的常驻失败提示。
- 托盘"显示晾衣绳"与采集 burst 分离：`ShowShelfHere` 总是重定位到当前显示器；
  搜索交接等待时长改用共享常量 `ClotheslineWindow.FadeOutMilliseconds`。
- 置顶切换改为单卡手术式更新（不再整列重建导致滚动跳变）；RopeThemes 预设顺序
  改为显式数组；拖出导出名参数语义（lastCopiedAtUtcMs）与注释对齐。
- 架构 WATCH 中记录的方向（ClotheslineWindow/App 拆分、DisplayOptions 投影统一、
  OLE 拖拽预览图）留待后续轮次；另清理由本轮修复引入的重复确认块。
- 测试：Core 168 / App 7 / Storage 23 / Windows 16 / Acceptance 35 共 249 项通过。

## 触控板手势、小步进与稳定性记录（2026-11-12 第六轮）

- 触控板双指左右滑动：WndProc 处理 `WM_MOUSEHWHEEL`（WPF 无对应的路由事件），
  挂件按手势增量横向移动，滚动提示箭头实时联动。
- 左右箭头单次步进从"约一屏"改为**一张卡位**（268 DIP），多次点击可逐张细看。
- 复制时晾衣绳抖动根因修复：每次采集都 Clear+Refill 可见集合，导致 ScrollViewer
  重建与滚动位置漂移；`ApplyCaptured`/`Remove` 改为对可见列表的单卡插入/移除，
  整列重建只保留给置顶、刷新与设置变更；已展开时收到新复制不再重播入场动画、
  不再把滚动位置拉回最新卡。
- 出现/消失动效打磨：入场 200ms 从 -12px 上滑淡入，退场 140ms 淡出上移 8px，
  均带缓动且尊重系统动画设置。
- 用 `tests/TestingFiles/` 的 10 个真实文件（exe/jpg/zip/pptx/mp4/pdf/docx/xlsx/html/md）
  验收：一次采集一张卡、徽章正确（安装包/压缩包/图片 + 单类型 演示/代码/音视频），
  截图 `58–63`；用户自行复制的 mp4 也被正确采集。
- 测试：Core 168 / Storage 23 / Windows 16 / Acceptance 35（真实剪贴板）共 242 项通过。

## 媒体拖拽、占位预览与换色记录（2026-11-12 第五轮）

- 媒体拖拽出架：图片卡导出为友好命名的临时 PNG（`图片_yyyyMMdd_HHmmss_xxxx.png`，
  `DragExportNames` 单测），拖拽数据同时携带 CF_HDROP 与位图格式（聊天窗口收文件、
  画图等编辑器收像素）；文件卡（含 mp4 等视频）以原始路径 HDROP 拖出；拖拽期间
  卡片半透明缩小、结束恢复（"从绳上取下"的触感）。实机验证：拖入资源管理器成功落地
  （`56b-drag-to-explorer.png`）；微信/QQ 等具体聊天目标的验收属待用户实机项。
- 媒体占位预览：关闭"显示图片缩略图"后图片卡显示"媒体预览已隐藏"占位图形而非空白
  （`ShowMediaPlaceholder` 属性 + 模板），复制与拖出始终使用原始数据。
- 晾衣绳颜色预设：胡桃棕（默认）/靛蓝/松绿/酒红/藕紫/石墨（`RopeThemes`，
  低饱和双色板，跟随明暗主题），设置窗口可切换并即时生效（`54b/55b` 截图）。
- 文件类型徽章：`FileKindInfo` 按扩展名分类 9 组（PDF/文档/表格/演示/图片/音视频/
  压缩包/安装包/代码），文件卡显示最多 3 个去重徽章；未知扩展名回退通用徽章；
  17 个典型扩展名 + 未知回退有单测，混合媒体文件采集有真实剪贴板 E2E
  （`Mixed_media_file_list_is_captured_with_every_name`）。
- 测试：Core 168 / Storage 23 / Windows 16 / Acceptance 35（真实剪贴板）共 242 项通过。

## 溢出可发现性与搜索交接记录（2026-11-12 第四轮）

- 晾衣绳溢出可发现：两端圆形箭头（仅在对应方向有内容时出现，带 UIA 名称与悬停提示），
  滚轮在晾衣绳任意位置横向平滑滚动，每次呼出从最新卡片开始；判定逻辑抽为
  `Core/ScrollHints`（9 项单测）。
- 悬停晾衣绳暂停自动收起，移开后恢复倒计时（阅读不再被打断）。
- 搜索交接：晾衣绳先完成退场动画再弹出搜索面板（180ms 上浮淡入）；修复新建搜索窗口
  因 `IsLoaded` 误判而永不显示的问题。
- 搜索窗口键盘管理：`Ctrl+P` 置顶 / `Delete` 删除（确认框归属搜索窗口），刷新后保持
  选中行；行内新增置顶徽标、缺失文件徽标与全文悬浮提示；页脚文案改为用户语言。
- 失败类提示常驻（复制失败、置顶上限、监听停止、恢复失败等），下一次操作或收起才消失；
  托盘菜单显示当前快捷键；空状态补充滚轮/右键提示。
- Retention 验收用例改为逐条等待采集完成，消除负载下的时序脆弱。
- 实机验证截图：`44-scroll-affordance.png`（右箭头出现）、`45b-strip.png`（滚轮滚动后
  双箭头）、`47-chip-to-search.png`（搜索芯片交接）、`48–50`（键盘置顶/删除/全文提示）、
  `51-tray-hotkey-hint.png`（托盘快捷键提示）。
- 测试：Core 140 / Storage 23 / Windows 16 / Acceptance 34（真实剪贴板）共 213 项通过。

## 全流程实机演示记录（2026-11-12 第三轮）

- computer-use 实机全流程演示：采集（文本/链接/图片/文件）、去重、点击复制、置顶、
  删除+托盘撤销、搜索过滤、图片查看器、托盘菜单、暂停/恢复、排除应用、自动收起、
  缺失文件降级、重启持久化；截图存证于 `artifacts/evidence/demo/`，
  场景与结论见 `docs/DEMO_WALKTHROUGH.md`。
- 演示发现并修复：删除卡片时立即删除 payload，导致托盘"撤销最近移除"只能恢复
  元数据（卡片显示"原始内容不可用"）；现保留最近一次移除的 payload 供撤销，
  更早移除仍按原逻辑清理。
- 设置窗口经 UIA 无障碍树全程驱动（读控件/开关/下拉/保存），键盘与读屏路径可用。
- 注入式拖拽无法触发 OLE 拖出循环，拖出仍为待用户实机验收（工具限制，非产品缺陷）。

## 卡片视觉、隐私显示与流畅度记录（2026-11-11 第二轮）

- 修复缩略图从不显示（`thumbnails\<hash>.png` 相对路径解析错误，含 Storage 单测）。
- 查看器改为「能 1:1 就按物理像素 100% 打开」，避免默认缩放导致发虚。
- 圆环替换为拟物图钉（金属球头/高光/领口/针尖），并加入滑入淡入与 150ms 收起动画。
- 新增自动收起（0/3/5/8/15 秒）与隐私显示开关（来源/预览/缩略图/URL 查询参数/文件路径）。
- 来源识别回退到捕获时前台进程；历史 `Idle` 显示为「未知来源」。
- 新增 `docs/UX_AUDIT.md`：键盘可达性 HIGH 1 项、MEDIUM 6 项、LOW 4 项，按你的要求留待后续修复。
- 实机证据：`final-shelf.png`、`viewer-100b.png`、`privacy-masked.png`、`autohide-after.png`。

## 图片查看器与 UI/UX 优化记录（2026-11-11）

- 图片查看器：物理像素 1:1 / 适应窗口 / Ctrl+滚轮缩放 / 拖拽平移 / 旋转 / 翻转 /
  复制 PNG / 另存为 PNG / 棋盘透明底 / 键盘快捷键；`ZoomPolicy` 有单测。
- 卡片：金属挂接圆环 + 衣夹 + 绳的连接链；四类内容各自的高辨识预览；
  文件卡显示缺失文件警告；富文本徽标；可访问名称（AccessibleName）。
- 搜索：带类型/来源/时间的行、实时结果计数、复制结果走非阻塞 toast。
- 设置：分组与帮助文案、主操作按钮、数值夹取、打开数据目录。
- 实机缺陷：查看器 100% 未按 DPI 换算、后台线程取 HWND 导致复制失败、
  挂环被 ScrollViewer 裁剪（均已修复并复验）。
- 实机证据：`artifacts/evidence/ui-v3.png`、`ring-zoom.png`、`viewer-v3.png`、
  `files-missing.png`。

## E2E 联调记录（2026-11-11）

详见 `docs/E2E_TEST_PLAN.md`。真实剪贴板 E2E 34 项 + 实机 GUI 10 条流程，发现并修复 5 个仅在真实环境暴露的缺陷：
外部多格式复制被误判 stale 丢弃；搜索窗口初始化崩溃；卡片文字重叠/链接卡空白；深色主题不生效；
置顶排序被新卡覆盖且子窗口被置顶晾衣绳遮挡。

## 完全体扩展记录（2026-11-11）

| 功能 | 说明 | 提交 |
|---|---|---|
| 自动粘贴（ADR-009，默认关） | 目标校验（IsWindow/PID/自身窗口/UIA 密码框）→ SetForegroundWindow → SendInput Ctrl+V；失败降级 copy-only，状态不虚报 | feat(paste) |
| OLE 拖出 | 文本/链接拖文本；文件拖 FileDropList（存在文件）；图片拖临时 PNG（按期限清理）；拖后不触发复制 | feat(ui) drag |
| 撤销最近移除 | 删除保留载荷供一次撤销；托盘入口；同内容重拍时刷新并清理旧载荷 | feat(app) undo |
| 搜索筛选 | Core `SearchQuery.Filter`（类型 + 时间范围，含测试）+ SearchWindow 下拉 | feat(search) |
| 图片预览/复制为 PNG | 双击或右键全尺寸滚动预览；DIB/DIBV5 转 PNG 回写 | feat(ui) preview |
| 全屏防护 | 前台独占全屏时抑制自动弹出，热键不受影响 | feat(ui) fullscreen |
| 拖入晾衣绳 | 文件/文本/位图拖入直接走同一验证管线（来源"拖入"） | feat(ui) drop |

## 代码评审修复记录（2026-11-11）

双通道代码评审（质量/安全 + 架构）发现并修复：
- 图片安全：PNG IHDR 像素上限（防 PNG bomb）；缩略图解码级 420px 限宽（不再全尺寸解码）
- UI 响应：可用性检查不再全量哈希；pin/delete/clear/搜索/复制准备全部移出 UI 线程
- 采集正确性：每代总 payload 32 MiB 预算；DIB stride long 运算防溢出
- 存储：缩略图垃圾回收（启动扫描 + 删除/淘汰联动）；staging fsync；retention 同事务计算+删除；格式行只按返回 clip 加载
- Windows 契约：剪贴板锁释放后才解析进程名；EmptyClipboard 结果检查 + 以监听窗口为 owner；Stop 信号等待线程 id 发布
- 生命周期：采集 worker 改为阻塞循环（Dispose 真正等待在途项）；监听器退出诊断 + 有界自动恢复；采集失败用户可见提示
- 结构：CapturePipeline 移入 Core（IClipRepository/IPayloadStore/IThumbnailProvider 接口）+ 14 个管线单元测试；排除名单进程名规范化；命名空间归位

- [x] Roadmap G 补齐：hover 抬升（IsMouseOver trigger）、卡片落绳淡入动画（尊重减少动态效果）、暂停横幅
- [x] Roadmap H 补齐：数据层启动失败兜底（损坏库/无权限 → 明确报错而非崩溃）

## 已实现功能（对照 FR 清单）

| FR | 需求 | 状态 | 实现位置 |
|---|---|---|---|
| FR-001 | 后台常驻/单实例/托盘 | 实现 | App.xaml.cs（Mutex 单实例）、TrayIconService |
| FR-002 | 全局快捷键+冲突提示 | 实现 | GlobalHotkeyService（冲突事件、换键保留旧键） |
| FR-003 | format listener 非轮询 | 实现 | Win32ClipboardListener + NativeClipboardReader |
| FR-004 | 文本/URL/图片/文件 | 实现 | NativeClipboardReader + CapturePipeline + FileDropParser/DibValidator |
| FR-005 | 来源应用识别 | 实现 | ClipboardOwnerResolver（best-effort，失败 Unknown） |
| FR-006 | SQLite 持久化+迁移 | 实现 | SqliteDatabase（user_version、WAL、未来版本拒绝） |
| FR-007 | 复制还原（不自动粘贴） | 实现 | NativeClipboardWriter + CardCopyService |
| FR-008 | 本地搜索 | 实现 | SearchWindow + SearchQuery（NFC、大小写） |
| FR-009 | 置顶+上限 | 实现 | RetentionPolicy.CanPin + repo.SetPinned |
| FR-010 | 删除/清空确认 | 实现 | App.DeleteCard/ClearUnpinned（MessageBox 确认） |
| FR-011 | 容量限制 | 实现 | CapturePipeline.ApplyRetention（双限制） |
| FR-012 | 隐私策略 | 实现 | ClipboardPolicy + coordinator.Diagnostic + SafeLog |
| FR-013 | 非激活窗口 | 实现 | ClotheslineWindow（WS_EX_NOACTIVATE/MA_NOACTIVATE） |
| FR-014 | 设置 | 实现 | SettingsWindow + AppSettings + SettingsStore |
| FR-015 | 可访问性 | 基本实现 | AutomationProperties、SearchWindow 键盘导航（Tab/上下/Enter/Esc）、减少动态效果生效（ClientAreaAnimation）、hover/落绳动效；shelf 本体不获取键盘焦点（非激活设计，键盘操作走 SearchWindow） |

## 发布前检查清单（docs/09 §6）

| 项 | 结果 |
|---|---|
| Release build / unit tests 全过 | ✅ exit 0，116/116 |
| Windows 桌面验收完成并记录系统版本 | ⚠️ 部分：代码路径与冒烟已验证；DA 交互项**待用户实机**（下表） |
| x64 portable 在干净 Windows 用户环境启动 | ✅ 本机启动+退出冒烟通过；"干净环境"需用户复验 |
| 关闭应用后 payload / SQLite 数据完整 | ✅ staging→promote→事务插入；补偿删除已测试 |
| 升级安装保留历史 | ➖ 无安装器（便携目录覆盖即升级，schema 迁移已测） |
| 卸载不误删用户源文件 | ✅ 清理只删自有目录（含测试覆盖） |
| 依赖清单与许可证文件齐全 | ✅ NOTICE.md（MIT/Apache/公共域） |
| README 截图自制素材 | ➖ 暂无截图 |
| 隐私说明无过度承诺 | ✅ README 明确"不能承诺绝不采集密码" |
| 不含开发日志/用户剪贴板/绝对路径/个人信息 | ✅ 日志仅决策码；仓库内无用户数据 |
| Release ZIP SHA-256 公布 | ✅ 见上 |

| 2026-11-11 | E2E 联调（真实剪贴板 + 真实进程，`CLOTHESLINE_REAL_CLIPBOARD_TESTS=1`） | exit 0，204 通过（Core 131 / Storage 23 / Windows 16 / Acceptance 34） | Win11 23H2 (22631), .NET SDK 10.0.403 |
| 2026-11-11 | 实机 GUI 走查（computer-use + 截图证据，见 docs/E2E_TEST_PLAN.md §4） | 10 条流程通过；发现并修复 5 个真实缺陷 | 同上（1920×1080 @150%） |
| 2026-11-11 | `dotnet build -c Release` + `dotnet test -c Release --no-build`（完全体扩展后） | exit 0，147 通过 | Win11 23H2 (22631), .NET SDK 10.0.403 |
| 2026-11-11 | `dotnet publish` + 发布包 `--smoke-start` | exit 0 | 同上 |
| 2026-11-11 | ADR-009 自动粘贴真实桌面焦点恢复/注入 | **待用户实机验收** | - | 服务在设置开启后生效；密码框/前台恢复/UWP 场景需实测 |

## 真实 Windows 桌面验收（待用户实机执行）

环境：Windows 11 23H2 (22631, CoreCountrySpecific) —— 不在 .NET 10 官方支持矩阵（仅 Enterprise/Education），正式发布声明需在受支持系统复验（DECISIONS.md ENV-001）。

| ID | 场景 | 状态 | 说明 |
|---|---|---|---|
| DA-001 | Notepad 多行 Unicode 复制→卡片→回写粘贴 | **待实机** | 采集/回写代码已按契约实现并有单元覆盖 |
| DA-002 | 浏览器复制独立 URL → Link 卡 | **待实机** | 分类逻辑已单测 |
| DA-003 | 带格式文本（HTML/RTF）保留 | **待实机** | whitelist 含两格式 |
| DA-004 | 截图 PNG/DIB 缩略图与回写 | **待实机** | 校验器+缩略图已单测 |
| DA-005 | Explorer 多文件复制 | **待实机** | HDrop 解析/构建已单测 |
| DA-006 | 快速连续复制 20 次 | **待实机** | 有界通道+去重已测 |
| DA-007 | 同内容再次复制 → 刷新不重复 | **待实机** | fingerprint upsert 已单测 |
| DA-008 | 热键呼出不改前台 | **待实机** | WS_EX_NOACTIVATE/MA_NOACTIVATE 已实现 |
| DA-009 | 点击卡片→剪贴板更新、无误输入 | **待实机** | Writer 先分配后 EmptyClipboard |
| DA-010 | 暂停采集 | **待实机**（托盘路径） | coordinator.Paused 已单测 |
| DA-011 | 密码管理器 marker fixture | **待实机** | 策略单测覆盖所有 marker |
| DA-012 | 切换显示器/缩放 | **待实机** | Per-MonitorV2 manifest + GetDpiForMonitor 定位 |
| DA-013 | 热键冲突 | 部分验证 | 服务层冲突测试已过（注册层）；托盘/实机按键待验 |
| DA-014 | 重启应用恢复历史 | **待实机** | GetRecent 加载路径存在 |
| DA-015 | 删除/清空不碰源文件 | **待实机** | 清理范围有单测 |

## 测试记录

| Date | Command | Result | Environment |
|---|---|---|---|
| 2026-11-11 | `dotnet build -c Debug` / `-c Release` | exit 0 | Win11 23H2 (22631), .NET SDK 10.0.403（D:\AI\Prod\PasteLine\tools\dotnet-sdk） |
| 2026-11-11 | `dotnet test -c Debug` / `-c Release` | exit 0，139 通过 | 同上 |
| 2026-11-11 | `dotnet publish -c Release -r win-x64 --self-contained -p:PublishReadyToRun=true` | exit 0 | 同上 |
| 2026-11-11 | 发布包 `--smoke-start` | exit 0 | 同上 |
| 2026-11-09 | 热键注册/冲突/换键（服务层） | 通过 | 同上（未发送按键） |

## Blockers / Risks

- 见"真实 Windows 桌面验收"表 —— 全部 DA 交互项需用户实机确认后方可宣称"真实桌面验收通过"。
- OS 支持矩阵注意事项（ENV-001）。

## Next smallest task

- 用户实机执行 DA-001…DA-015（工具：Release 便携包），把结果回填本文件；随后按反馈修复。
