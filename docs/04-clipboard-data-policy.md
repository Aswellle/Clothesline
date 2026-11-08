# 04 · 剪贴板内容准入、分类与隐私策略

## 1. 设计目标

剪贴板采集是高风险输入边界。必须默认最小化采集、严格限制格式、大小和生命周期；私密标记处理不确定时拒绝采集，而不是尝试“尽量读出来”。

## 2. 准入状态机

```text
Clipboard notification
  → sequence is current?
  → enumerate format IDs/names
  → private marker present?
  → user capture enabled?
  → owner app excluded?
  → formats intersect whitelist?
  → size metadata within limits?
  → read whitelisted payloads
  → clipboard sequence unchanged?
  → validate/decode safe preview
  → persist
```

任何一步拒绝都不得进入存储层。错误状态可写 diagnostics，但不能保存被拒绝内容的正文。

## 3. 隐私策略优先级

1. 用户全局暂停采集：拒绝所有 generation。
2. 格式 marker 命中：拒绝整次 clipboard generation，而非只过滤某个格式。
3. 应用排除名单命中：拒绝整次 generation。
4. `CanIncludeInClipboardHistory` 为 0：拒绝整次 generation。
5. 本应用 internal marker 命中：拒绝本应用写回 generation。
6. 格式不在 whitelist：不读取该格式；没有可支持格式则拒绝。
7. 读取中 sequence 改变：丢弃整次读取，不保存局部 snapshot。
8. 长度、维度、路径数量异常：拒绝或按策略拒绝单格式；绝不无上限分配内存。

## 4. 格式准入清单

核心支持格式见 `03-windows-native-contracts.md`。MVP 不实现任意格式透传，因为自定义格式可能包含敏感对象、跨进程句柄、任意大型二进制或需要 owner 延迟渲染。

每个 format 保存：Format ID / 注册格式名称、数据长度、SHA-256、payload 相对路径、解码结果和是否可预览状态。不得记录未经验证的任意自定义格式数据。

## 5. 类型分类

### Text

- 来源包含 `CF_UNICODETEXT`。
- 严格 UTF-16 解码；异常 surrogate 不得导致崩溃。
- 空白-only 内容不创建卡片。
- 卡片 preview 截断显示，完整内容保留在 payload。

### Link

- 仅当文本去除首尾空白后整体为合法 URL 时分类。
- 只允许 http / https，拒绝用户名/密码嵌入 URL。
- 采集时不访问网络，不下载 favicon，不抓取网页标题。
- 复制回去保留原始 text/url format；Link 类型只影响视觉展示。

### Image

- 支持 PNG、DIB、DIBV5。
- 原始允许格式保存为 payload；另生成受限像素缩略图。
- 原图最大边长建议 1600 px，卡片 thumbnail 最大边长 420 px。
- 像素上限建议 80 MP；超出拒绝解码并显示“图片过大，未预览”。
- 不能因预览失败就读取/缓存其他未授权格式。

### Files

- 解析 CF_HDROP 路径列表；最多 100 个路径，每路径最多 4096 字符。
- 只保存路径，不复制源文件内容。
- 重新复制时重新生成 DROPFILES/CF_HDROP；文件已不存在也允许复制路径，但 UI 明确标示。
- 不自动打开路径、不递归扫描、不跟随目录链接。

## 6. 大小与容量限制

| 限制 | 默认值 |
|---|---:|
| 文本单格式 | 1 MiB |
| HTML | 2 MiB |
| RTF | 4 MiB |
| 图片单格式 | 32 MiB |
| 单条总 payload | 32 MiB |
| 单条文件路径数 | 100 |
| 单路径长度 | 4096 chars |
| 图像最大像素 | 80 megapixels |
| 历史条数 | 300 |
| 历史 payload 总预算 | 256 MiB |
| 置顶数量 | 100 |

超限处理必须可预测、可测试。不能为了满足限额，把图片不安全地降采样后当原始图片写回。

## 7. 指纹、去重和顺序

- Generation identity：clipboard sequence number，用于一次通知周期去重与竞态判断。
- Content fingerprint：按 kind + whitelist format names + payload bytes 做 SHA-256；格式排序必须确定。
- 内容相同但 generation 不同：默认更新旧条目的 `last_copied_at`、来源元数据（若有）并移动到最近位置；不插入重复卡片。
- 指纹计算失败时不能用空 hash 作为唯一键；使用新 GUID 并标记不可去重状态。
- 不在 UI thread 对大 payload 计算 hash。

## 8. 图片安全

- 使用受限解码路径；对宽、高、stride、bit depth、pixel count 和内存估算作上限检查。
- 不直接把剪贴板给出的任意字符串作为文件系统路径打开；只处理明确的 CF_HDROP。
- 缩略图写到应用专属目录，使用随机或内容 hash 文件名，不用外部文件名拼接存储路径。
- 预览失败不崩溃；原始数据不得写进日志。

## 9. 日志与诊断

允许记录：timestamp、sequence、format IDs/names、payload byte count、拒绝原因 code、异常类型、耗时、线程名称、应用版本。

禁止记录：剪贴板正文、URL query/token、文件完整路径（正常运行日志）、图片 bytes、窗口标题、输入框文字。

诊断日志默认关闭详细模式，单文件大小和滚动数量固定。Debug build 也不得输出 clipboard body。

## 10. 本地隐私说明（README 必须准确）

可以声明：无账号、不主动连接服务端、不上传剪贴板内容、默认只捕获明确支持的格式、提供暂停捕获/类型开关/应用排除名单。

不可声明：
- “绝对不会采集任何密码”或“所有密码管理器都自动识别”。
- “安全删除后无法恢复”或“SSD 上彻底擦除”。
- “兼容任意格式、任何应用都 100% 还原”。

SQLite WAL / 文件系统 / SSD wear-leveling 下的删除不等同于取证级安全擦除。用户可清空历史，但产品不应作超出事实的安全保证。
