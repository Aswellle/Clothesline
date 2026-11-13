# ADR-015 · 全局热键的低级键盘 hook 后备（UWP 前台场景）

日期：2026-11-14 · 状态：已接受

## 背景

第二十二轮全流程走查发现（§15.2-3）：前台是 UWP 应用（新版记事本等
ApplicationFrameWindow）时，`RegisterHotKey` 注册的 Ctrl+Alt+V 组合键被 UWP
输入框架吞掉，晾衣绳无法呼出。传统前台（Explorer、控制台宿主等）一切正常。
这是 `RegisterHotKey` 在 UWP 前台下的已知边界，用户无法自行规避。

## 选项

1. **文档声明限制**：不改代码，README/文档注明"UWP 前台下热键不可用"。用户
   日常高频使用 UWP 记事本/输入面板，等于核心交互在该场景失效，不可接受。
2. **全局低级键盘 hook（WH_KEYBOARD_LL）精确过滤已注册组合键**：hook 在
   `RegisterHotKey` 之前看到每个按键，命中组合键 → 触发晾衣绳并吞掉该键；其它
   一切按键立即 `CallNextHookEx` 放行。
3. **轮询 GetAsyncKeyState**：定时器轮询组合键状态。延迟高、CPU 常耗、仍会
   误触发（多键滚动场景），放弃。

## 决定

选项 2，作为 `RegisterHotKey` 的伴随路径（ADR-014 同思路：机制精确、范围最小）：

- `ChordKeyboardHook` 只匹配**当前注册的组合键**（VK + Ctrl/Alt LL 标志 +
  无额外 Shift/Win，键按下沿），谓词为纯函数并有单测。
- 非 组合键的每个按键原样放行——普通输入永不被截获、检查或延迟（遵守
  docs/10 "不在低级键盘 hook 中截获其他应用的普通输入"：本 hook 不读取、不
  记录、不延迟任何非组合键输入）。
- 组合键在 hook 中被吞掉（等价于 RegisterHotKey 的所有权），因此两条路径不会
  双触发；hook 安装失败时服务降级回纯 RegisterHotKey（传统前台仍可用）。
- 回调在专用线程的 hook 线程上立即返回：App 侧改为 `Dispatcher.BeginInvoke`
  （禁止同步 Invoke——LL hook 回调超时会被系统静默摘除）。
- 热键换键（`TryChangeCombination`）同步更新 hook 的监听组合。

## 后果

- UWP 前台下热键恢复可用；传统前台行为不变（hook 吞键 = RegisterHotKey 语义）。
- 系统全局多了一个 LL 键盘 hook：回调路径保持最小（一次谓词判断），并接受
  被系统摘除的降级（hook 失败仅记日志，热键主体不受影响）。
- hook 触发路径的 UI 编组必须异步（BeginInvoke），写死在 App 接线处并有注释。
