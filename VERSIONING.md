# 版本管理规范

本项目遵循 [语义化版本 2.0.0](https://semver.org/lang/zh-CN/)：`MAJOR.MINOR.PATCH`，
必要时附加预发布标识（`-beta.1`、`-rc.1`）。版本号表达兼容性承诺，不表达开发进度或优先级。

## 唯一版本源

`Directory.Build.props` 中的 `<Version>` 是唯一版本源：程序集版本、文件版本、
`InformationalVersion`、安装包文件名与发布 tag 全部由它派生。修改版本只通过：

```powershell
powershell -ExecutionPolicy Bypass -File build\bump-version.ps1 -Version 0.3.0
```

不要手改 `.csproj`、安装脚本或 tag 中的版本号。

## 提升规则

| 变更性质 | 提升位 | 说明 |
|---|---|---|
| 破坏兼容：数据格式或 schema 不兼容迁移、设置格式不兼容、移除功能、改变已公开的行为约定 | MAJOR（1.0 之后） | 必须提供迁移或明确回退说明 |
| 新增用户可见功能、新增设置项、向后兼容的 schema 变更 | MINOR | 1.0 之前 MINOR 也可包含破坏性变更，但必须在 CHANGELOG 标注 |
| 缺陷修复、性能改进、不改变契约的内部重构 | PATCH | 不改变用户可用行为 |
| 安全修复 | PATCH（必要时 MINOR） | 优先发布 |
| 纯文档、测试、CI 或构建调整 | 不单独发版 | 随下一次发布一同进入 |

补充规则：

- 没有发布出去的内部提交不单独占用版本号；版本号只在准备发布时提升。
- 同一个版本不重复发布；已发布的 tag 不移动、不删除、不强制覆盖。
- 不在补丁版本中加入新功能或行为变更；需要新功能就提升 MINOR。
- 预发布版本不承诺数据兼容，仅用于验证。
- 一次发布包含多类变更时，取最高提升位。

## 0.x 阶段的约定

1.0.0 之前接口与数据结构仍可能调整：

- MINOR 提升允许包含破坏性变更，但必须在 CHANGELOG 中写明 `BREAKING`。
- PATCH 只包含修复与内部改动，不得破坏兼容性。
- 达到 1.0.0 的条件：数据模型、设置格式与剪贴板契约稳定，验收矩阵在真实桌面通过，
  且不再需要为已有用户数据做一次性迁移。

## 提交类型与版本提升

提交遵循 Conventional Commits（`feat` / `fix` / `perf` / `refactor` / `docs` / `test` /
`chore` / `ci` / `build`）。

| 提交或变更 | 发布时提升 |
|---|---|
| `feat` | MINOR |
| `fix` / `perf` | PATCH |
| `BREAKING CHANGE:` 脚注 | MAJOR（0.x 阶段为 MINOR） |
| `docs` / `test` / `refactor` / `chore` / `ci` / `build` | 不单独提升，随下一次发布 |

## Tag 与版本一致性

- tag 格式固定为 `vMAJOR.MINOR.PATCH`，例如 `v0.2.0`。
- tag 必须指向准备发布的提交，且与 `Directory.Build.props` 的 `<Version>` 完全一致。
- 仓库规则集已对 `v*` tag 启用删除与移动保护，已推送的 tag 无法被覆盖或删除。
- `main` 分支规则集禁止强推与删除，并要求 `build-and-test` 检查通过后才能合并。
- 推送 tag 后，CI 会校验：tag 与版本号一致、`CHANGELOG.md` 存在对应版本小节。
  校验失败视为发布失败，修复后以新版本重新发布，不要移动已推送的 tag。
- 发布说明从 `CHANGELOG.md` 的对应小节整理，不另行编造内容。

## 支持策略

- 只维护最新发布版本；旧版本不单独回补修复。
- 安全修复进入 `main` 后尽快发布 PATCH。
- 破坏性变更在 CHANGELOG 中单列 `BREAKING`，并在发布说明中置顶。

## 相关文档

- 发布操作步骤见 [RELEASING.md](RELEASING.md)。
- 面向用户的变更记录见 [CHANGELOG.md](CHANGELOG.md)。
