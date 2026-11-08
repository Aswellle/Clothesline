# AI Agent 启动流程

## 推荐流程（简单版）

1. **解压文档包。** 将 `Windows-Clipboard-Clothesline-DevDocs` 整个文件夹内容复制到新 Git 仓库根目录。不要在下载包本身长期开发。
2. **创建 GitHub 仓库。** 新建空仓库，建议先 Private，稳定后再公开；本阶段正式产品名仍为工作名称，最终名称之后再定。
3. **在 Windows 上打开仓库。** 用 Claude Code、Codex 或其他本地 coding agent 打开仓库根目录。
4. **确认环境。** 在 PowerShell 执行：

   ```powershell
   dotnet --info
   dotnet --list-sdks
   git status --short
   ```

   使用 .NET 10 SDK，并按 Microsoft Learn 检查 Windows 版本是否在该 SDK 支持范围内。若系统不满足，不要尝试绕过兼容性检查，先更新 Windows。

5. **启动 Goal 模式。** 将 `prompts/GOAL_PROMPT.md` 的全文复制进 Agent 的 Goal / 长程任务模式。工作目录必须是 Git 仓库根目录。
6. **首次运行允许创建工程骨架。** Agent 应先建立 solution、项目、测试和状态文件，再实现最小垂直切片；不要一开始生成完整应用的大批文件。
7. **日常监督。** 主要检查 Agent 是否按文档逐步推进、每次是否 build/test、是否小步提交，以及 `IMPLEMENTATION_STATUS.md` 是否真实。
8. **真实剪贴板测试。** 只有在你不介意测试临时覆盖系统剪贴板、且 Agent 说明具体测试内容后，才允许它执行桌面 acceptance。单元测试不需要真实剪贴板。
9. **上下文续接。** Agent 快到上下文上限时，让它先更新 `docs/NEXT_SESSION.md`、`docs/IMPLEMENTATION_STATUS.md` 和 Git commit，再开启新会话并要求先读取这几个文件。

## 首轮让 Agent 执行的命令

```powershell
git status --short
dotnet --info
dotnet --list-sdks
```

## 最重要的监督点

- 是否真用 Win32 clipboard format listener，而非 timer polling。
- 是否在读取 payload 前检查私密格式 marker。
- 是否所有剪贴板读取在后台/专用线程完成。
- 是否确保非激活 overlay 不抢焦点。
- 是否先可靠完成纯文本，再拓展图片、文件和 UI。
- 是否避免自动粘贴和未经授权的真实剪贴板测试。
- 是否每个小改动独立提交，且提交信息只描述实际改动。

## 最简启动说法

> 请读取 `prompts/GOAL_PROMPT.md` 并严格按其中规范，在当前仓库直接开始实现；不要只输出计划。按最小垂直切片持续编码、测试、更新状态和小步提交，直到 MVP 达到 DoD。涉及真实系统剪贴板覆盖、用户数据删除、管理员权限或系统级安装时先暂停征求授权。
