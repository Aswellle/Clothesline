# 08 · 测试策略与验收标准

## 1. 测试分层

| 类型 | 目标 | 是否需要操作真实桌面 |
|---|---|---|
| Core unit tests | 分类、隐私纯策略、指纹、搜索、限额 | 否 |
| Storage integration tests | SQLite、事务、payload、迁移、清理 | 否，使用临时目录 |
| Windows API tests | P/Invoke 封装、格式解码、窗口状态 | 视测试而定 |
| Windows desktop acceptance | 真实 clipboard owner、焦点、DPI、拖放、目标程序行为 | 是 |
| Release smoke tests | 便携包/安装包启动、数据目录、卸载和保留数据 | 是 |

常规 CI 不得覆盖用户当前真实 clipboard。桌面验收测试需明确标记为 destructive-to-clipboard 的测试步骤，并在测试专用桌面会话执行。

## 2. Core 单元测试

### ClipboardPolicy

- [ ] 每个私密 marker 名称均拒绝。
- [ ] marker 在多个 clipboard item / 多格式任一位置出现时拒绝整个 generation。
- [ ] CanIncludeInClipboardHistory DWORD 0 拒绝，DWORD 1 允许，长度不足/超长时 fail-closed。
- [ ] internal marker 命中时拒绝。
- [ ] 未知自定义格式不读取。
- [ ] 暂停捕获和排除应用规则生效。
- [ ] 日志诊断对象不含正文。

### ClipClassifier

- [ ] 独立 http/https URL 分类 Link。
- [ ] 含 URL 的普通段落仍分类 Text。
- [ ] `javascript:`、`file:`、带用户名密码的 URL 不分类 Link。
- [ ] 空白文本拒绝。
- [ ] Unicode 组合字符和全角符号保持稳定。
- [ ] 文件列表、多项、空路径及畸形 JSON 处理正确。

### Fingerprint / Retention

- [ ] 输入格式排序不影响 fingerprint。
- [ ] payload 或 format name 变化产生不同 fingerprint。
- [ ] 同内容新 generation 更新最近时间，不插入重复项。
- [ ] 置顶条目不被普通淘汰。
- [ ] 条数预算与字节预算都能触发淘汰。
- [ ] 置顶上限阻止继续 pin。

## 3. Storage 集成测试

- [ ] 首次启动创建目录、DB、schema version。
- [ ] 数据库外键启用，WAL 模式正确。
- [ ] 正常写入与读回 payload SHA-256 一致。
- [ ] 事务失败时不会留下有效卡片元数据。
- [ ] crash simulation：staging 孤儿、payload 已 rename 但无 DB 行、DB 行指向缺失文件。
- [ ] 旧 schema 迁移成功。
- [ ] 未知更高版本 schema 不被写入或自动重建。
- [ ] 清空历史保留置顶项。
- [ ] 清理只删除本应用目录，不碰源文件。
- [ ] 缺失 payload 不崩溃，显示“内容不可用”。

## 4. Windows Clipboard 测试

### Listener

- [ ] AddClipboardFormatListener 成功。
- [ ] WM_CLIPBOARDUPDATE 到达。
- [ ] RemoveClipboardFormatListener 在 shutdown 执行。
- [ ] 同一个 sequence 只捕获一次。
- [ ] 新 generation 的相同文本可更新已有记录。
- [ ] 短时间大量更新不会无限堆队列。

### Reader

- [ ] Clipboard busy 有限重试，最终返回可诊断失败。
- [ ] GlobalSize=0 / 超限 / GlobalLock 失败安全退出。
- [ ] 读取过程中 sequence 改变，整个 snapshot 被丢弃。
- [ ] 只读取 whitelist。
- [ ] malformed UTF-16 不崩溃。
- [ ] DIB 宽高、stride、bit depth、pixel count 溢出被拒绝。
- [ ] CF_HDROP 多文件路径读取无越界。
- [ ] owner HWND / PID 无效时 source=Unknown。

### Writer

- [ ] 所有 payload 在 EmptyClipboard 前完成校验和必要分配。
- [ ] 写失败不造成异常内存泄漏。
- [ ] SetClipboardData 成功后的 HGLOBAL 归系统所有，不二次释放。
- [ ] internal marker 写入并使 listener 忽略自我捕获。
- [ ] 文本、URL、PNG、DIB、CF_HDROP 分别能被测试 consumer 读出。

## 5. 桌面验收用例

需在 Windows 11 实机执行，建议测试 Notepad、Edge/Chrome、VS Code、Office（如具备）、文件资源管理器和一个常用聊天工具。不要把单个第三方应用行为当成所有应用通用保证。

| ID | 场景 | 通过条件 |
|---|---|---|
| DA-001 | Notepad 复制多行 Unicode 文本 | 卡片正确显示，回写后无乱码 |
| DA-002 | 浏览器复制独立 URL | 显示 Link 卡，回写仍可粘贴 URL |
| DA-003 | 浏览器复制带格式文本 | 至少保留受支持的文本/HTML 表示；不支持格式需说明 |
| DA-004 | 截图工具复制 PNG/DIB | 生成正确比例缩略图，复制回去不透明、不失真 |
| DA-005 | Explorer 复制多个文件 | 文件名数量正确，重新复制产生可接收 CF_HDROP |
| DA-006 | 快速连续复制 20 次 | 顺序正确，不漏掉稳定 generation；UI 不冻结 |
| DA-007 | 同一内容再次复制 | 旧卡片移到最近位置，不产生重复堆积 |
| DA-008 | 热键呼出 overlay | 原 foreground HWND 未被 overlay 替换 |
| DA-009 | 鼠标点击卡片 | 剪贴板更新，未自动在原应用中误输入 |
| DA-010 | 暂停捕获 | 后续复制不新增历史 |
| DA-011 | 密码管理器私密 marker fixture | 不读取 payload、不写入 DB、不记录正文日志 |
| DA-012 | 切换显示器/缩放比 | 无错位、裁切、模糊、越界 |
| DA-013 | 热键冲突 | 旧快捷键保持工作，新快捷键显示冲突 |
| DA-014 | 重启应用 | 历史和设置恢复 |
| DA-015 | 删除/清空历史 | 只删除本应用数据，不触碰源文件 |

## 6. 性能门槛（目标，不是既成事实）

- 常驻空闲 CPU 接近 0%，无固定高频轮询。
- 文本捕获通知到卡片可见 P95 < 500ms；存储完成 P95 < 1s。
- 32 MiB payload 的读取/解码不阻塞 UI thread。
- 展开绳线 P95 < 250ms（目标机器）。
- 300 条历史下本地搜索 P95 < 100ms。
- 连续 20 次 clipboard 更新无 UI hang / crash。

## 7. 测试 clipboard 的安全规则

- 单元测试使用 fake reader 和合成 payload。
- Windows API 测试创建测试专用 clipboard owner / hidden test window，并且只在专用测试会话运行。
- 真实桌面测试开始前提醒用户：系统剪贴板会短暂被测试内容覆盖。
- 若测试期间发现 sequence 不属于测试进程预期、用户手工复制了新内容，立即终止恢复操作；不能把测试开始前的 clipboard 快照盲目写回，覆盖用户新复制内容。
- 自动 Agent 不得在用户日常桌面会话中无人确认地执行覆盖真实剪贴板的测试。

## 8. CI

```powershell
dotnet restore
dotnet build -c Release
dotnet test -c Release
```

真实 Windows GUI acceptance 放在自托管 Windows 11 runner 或单独手动 workflow；必须区分“CI unit tests passed”和“真实桌面验收通过”。
