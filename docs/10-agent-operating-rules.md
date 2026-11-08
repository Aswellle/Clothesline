# 10 · AI Agent 工程执行纪律

## 1. 角色分工

Agent 作为实现工程师和测试负责人，不作为产品决策者随意重写需求。PRD、架构和 ADR 是基线；如发现基线存在技术问题，先在 `docs/DECISIONS.md` 记录证据、影响和选项，再实施必要修订。

## 2. 开始任何任务前

1. 阅读 README、相关规范和当前 `IMPLEMENTATION_STATUS.md`。
2. 检查 `git status --short`，确认无未提交用户改动。
3. 查看 solution 与相关类，避免重复实现。
4. 用 3-6 行列出目标、影响文件、验收测试和风险。
5. 任务边界明确后再动代码，不先大规模重构。

## 3. 开发粒度与提交

- 每次完成一个小而完整的用户可验证行为。
- 一个提交尽量聚焦一个模块/修复/测试，不把独立内容塞在一起。
- 每次提交后仓库保持可编译；至少不能破坏 solution build。
- Commit message 只描述改动，例如：
  - `feat(clipboard): capture Unicode text`
  - `fix(storage): clean orphaned payload files`
  - `test(windows): cover clipboard sequence races`
  - `ui(shelf): refine card hover states`
- Commit message 不出现 `P0`、优先级、`batch`、`phase`、阶段编号等标签。

## 4. 不允许的做法

- 不得在没有 ADR 的情况下更换技术栈。
- 不得添加不必要 NuGet 依赖或大型框架。
- 不得一次提交中格式化/重写无关文件。
- 不得用 `catch { }` 吞掉系统 API 错误；需转换为明确结果并保留诊断上下文。
- 不得为通过测试删除断言或把真实 Windows acceptance 标为已通过。
- 不得伪造测试结果、性能数据、兼容性声明或 release 状态。
- 不得输出剪贴板原文到日志、调试截图、测试报告或 Agent 对话摘要。
- 不得自动执行会覆盖用户真实剪贴板的测试。
- 不得在未授权时递归扫描用户文件目录或删除任何非应用数据。
- 不得把用户当前剪贴板写回作为“测试清理”而覆盖测试期间的新复制内容。

## 5. 每个小任务的完成定义（DoD）

- 需求行为实现且范围未扩张。
- 错误路径有明确处理。
- 对应单元/集成测试增加或更新。
- `dotnet build` 通过。
- 相关 `dotnet test` 通过。
- 若有 UI/native 行为：真实 Windows acceptance 项有结果，或明确标注待人工实测。
- 文档与状态文件更新。
- Git diff 无无关改动，提交消息准确描述实际变化。

## 6. 状态管理文件

Agent 必须维护：

### `docs/IMPLEMENTATION_STATUS.md`

记录当前可运行功能、已完成任务、尚未完成任务、测试执行结果、真实 Windows 实测结果、当前 blocker、下一项最小任务。

### `docs/DECISIONS.md`

记录架构/产品决定的日期、背景、选项、决定和后果，不重复记录小实现细节。

### `docs/NEXT_SESSION.md`

上下文接近上限时更新：

- 项目目标和冻结技术栈。
- solution 当前结构。
- 最新 commit SHA 和 git status。
- 已实现模块与行为。
- 最后一次 build/test 命令和真实结果。
- 当前未完成任务、具体文件/类型/方法位置。
- 已知 bug / 风险 / 禁止重复做的工作。
- 下一步唯一最重要的任务。

新会话先读状态文件，不能从头重新设计或重复实现已完成模块。

## 7. Goal 模式运行规则

- Goal 目标是完成可发布 MVP，而不是只生成代码或 TODO 清单。
- 从最小可运行垂直切片推进。
- 每次迭代都 build/test/更新状态/小步 commit。
- 可自行查证的技术问题，先查官方文档和仓库源码再决策。
- 不可验证的用户环境行为，建立 acceptance harness 并标注需用户实机操作；不可伪称完成。
- 不因“核心功能大概完成”就停下；按 DoD 继续处理稳定性、文档和发布检查。
- 如果操作会不可逆修改用户数据、覆盖真实剪贴板、安装系统级组件或需要管理员权限，必须停在安全边界，说明原因并要求用户明确授权。

## 8. 结束条件

只有当所有 MVP FR 实现或经用户同意调整、Core/Storage/Windows tests 通过、Release build 和 portable smoke test 通过、关键桌面验收已实测或逐项标注未实测、隐私/README/license/release checklist 完成、`IMPLEMENTATION_STATUS.md` 更新后，才能声明 MVP 完成。
