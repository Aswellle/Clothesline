# Security Policy

## 报告安全问题

**请勿在公开 issue 中披露漏洞细节或粘贴日志。**

- 隐私泄漏、剪贴板内容被意外采集/落盘、日志泄漏正文等敏感问题，请通过
  GitHub 私密报告提交：
  <https://github.com/Aswellle/Clothesline/security/advisories/new>
  （仓库 Security 标签页 → Report a vulnerability）
- 其余非敏感问题（构建失败、界面异常）按普通 issue 提交。

收到报告后，维护者会先确认影响范围，再在私密 advisory 中讨论修复与披露时间。

## 安全边界

- Clothesline 是本地桌面应用：无网络连接、无账号体系、无遥测。
- 采集前检查系统公开的隐私标记；命中时整代内容不读取、不落盘、日志不含正文。
  但 Windows 没有能识别所有密码框的万能标记，详见 README 的「隐私模型」。
- 剪贴板 payload 以明文存放于 `%LOCALAPPDATA%\ClotheslineDev`；「清空历史」
  受 WAL 与 SSD wear-leveling 影响，不等同于取证级安全擦除。
- 日志只含决策码与错误串，不含剪贴板正文、URL token、文件路径或窗口标题。
- 安装包与 exe 目前使用项目自签名证书：签名与时间戳有效，但证书不受公共信任。

## 支持范围

安全修复只针对 `main` 分支与最新 release。
