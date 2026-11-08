# 05 · 数据库、Payload 存储与生命周期

## 1. 存储目录

使用 `%LOCALAPPDATA%\<Vendor>\<Product>`。正式发布前锁定应用名和目录，避免后续改名造成“历史丢失”的错觉。

```text
%LOCALAPPDATA%\ClotheslineDev\
  history.sqlite
  history.sqlite-wal
  history.sqlite-shm
  payloads\<clip-guid>\0001-CF_UNICODETEXT.bin
  thumbnails\<sha256>.png
  staging\
  logs\
```

不要把历史、缓存写到项目目录、桌面、下载目录或用户源文件夹。

## 2. 存储设计

SQLite 保存元数据和 payload 索引；原始二进制格式存到 payload 文件，避免 SQLite/WAL 被连续大图撑大。

### `clips`

| 列 | 类型 | 约束/含义 |
|---|---|---|
| `id` | TEXT | GUID 主键 |
| `fingerprint` | TEXT | SHA-256；唯一索引 |
| `kind` | TEXT | `text` / `link` / `image` / `files` |
| `preview_text` | TEXT NULL | 卡片展示文字，不是原始 payload 的唯一来源 |
| `display_title` | TEXT NULL | URL host / 文件数量等展示信息 |
| `source_name` | TEXT | 来源名称，Unknown 可使用固定值 |
| `source_executable` | TEXT NULL | 可选 exe 标识；需在隐私说明披露 |
| `copied_at_utc` | INTEGER | Unix milliseconds |
| `last_copied_at_utc` | INTEGER | 最近复制时间 |
| `pinned` | INTEGER | 0/1 |
| `payload_bytes` | INTEGER | payload 总大小 |
| `thumbnail_relative_path` | TEXT NULL | 相对 app data 路径 |
| `file_list_json` | TEXT NULL | CF_HDROP 路径列表，严格序列化 |

### `clip_formats`

| 列 | 类型 | 含义 |
|---|---|---|
| `clip_id` | TEXT | FK clips.id，ON DELETE CASCADE |
| `format_id` | INTEGER | 标准/注册格式 ID |
| `format_name` | TEXT | 规范化格式名 |
| `relative_path` | TEXT | payloads 内相对路径 |
| `byte_length` | INTEGER | 文件长度 |
| `sha256` | TEXT | payload 完整性校验 |

主键建议 `(clip_id, format_id, format_name)`。SQLite 只保存允许格式，不保存任意自定义 clipboard formats。

### `settings`

使用轻量 key/value JSON 或单行 preferences 表。仅保存用户选项，不保存秘密。

### Schema version

使用 `PRAGMA user_version`。低版本按顺序迁移；数据库版本高于程序支持版本时只读并提示，不擅自降级或重建。

## 3. SQLite 配置

```sql
PRAGMA foreign_keys = ON;
PRAGMA journal_mode = WAL;
PRAGMA synchronous = NORMAL;
PRAGMA busy_timeout = 3000;
PRAGMA secure_delete = ON;
```

`secure_delete` 不是取证级安全擦除承诺。WAL checkpoint 和数据库备份也需考虑历史数据残留。避免每次采集都执行 VACUUM。

## 4. 原子写入与崩溃恢复

文件与 SQLite 无法组成一个原子事务，因此采取补偿流程：

1. 生成新的 clip GUID。
2. 在 staging 下创建该 GUID 临时目录。
3. 将每个格式写入临时文件，flush 并计算 SHA-256。
4. 校验文件总量与格式 metadata。
5. staging 目录原子 rename 到 `payloads/<guid>`（同卷内）。
6. 开始 SQLite transaction：插入 clips 与 clip_formats。
7. commit。
8. DB 插入失败时删除新 payload 目录；若在 rename 与 commit 之间崩溃，启动时扫描孤儿目录。

不得先插入有效卡片记录，再异步慢慢写完整 payload。

## 5. 读取与回写校验

- 根据 DB 中相对路径解析，禁止绝对路径和 `..` 路径穿越。
- 每次使用前验证文件位于 app data 内、长度与 DB 相符、SHA-256 相符。
- 缺失或损坏时卡片标记不可用；不能回写损坏内容。
- 复制回剪贴板失败时不删除原记录。

## 6. 容量淘汰

默认：300 条、总 payload 256 MiB、单条 32 MiB、最多置顶 100 条。

1. 先统计全部未置顶记录。
2. 计算超限条数和字节数。
3. 按 `last_copied_at_utc ASC` 删除最旧的未置顶记录，直到满足预算。
4. 置顶记录不自动淘汰；置顶达到 100 条时阻止继续置顶并说明原因。
5. DB 事务删除元数据，再由后台清理 payload 目录和无引用 thumbnail。
6. 清理失败登记为待处理，不中断新内容采集。

## 7. 文件清理策略

- 只删除应用自有 payload、thumbnail、staging 和 log。
- 不删除 CF_HDROP 指向的源文件。
- 不删除用户桌面、截图目录、下载目录中的图片。
- 启动时清理过期 staging 项（例如超过 24 小时），并清理孤儿 payload。
- 删除单条记录时确认 FK 级联索引删除，随后删对应 payload 目录。

## 8. 迁移策略

每次 schema 变更新增明确 migration；migration 在 transaction 内修改 schema 并更新 user_version；为旧 schema fixture 写迁移测试；可选择性备份数据库文件；未知的未来 schema 版本拒绝写入，不自动“修复”。
