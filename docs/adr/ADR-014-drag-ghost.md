# ADR-014 · 拖出过程的粘连预览（drag ghost）用自绘窗口实现

日期：2026-11-14 · 状态：已接受

## 背景

OLE 拖出（`DragDrop.DoDragDrop`）本身不产生任何跟随光标的预览：非 shell 拖拽源
默认"无图拖动"，用户把一张图片卡拖向聊天输入框时，从按下到松手之间只看到
D&D 光标，不知道自己正在搬运什么。Windows 资源管理器对 shell 项拖拽会显示
半透明缩略图 + 名称 + 数量的"拖拽图像"，这是用户对文件拖拽的心理模型。

## 选项

1. **IDragSourceHelper（shell 拖拽图像管理器）**：把一张位图挂到 data object
   （`DragImageBits`/`DragContext` 私有格式）。只有实现了 `IDropTargetHelper`
   的放目标（Explorer、桌面、Office 等）才会把图画出来；记事本、多数 Qt/聊天
   窗口不画 —— 恰恰错过了"拖进聊天输入框"这个主要场景。
2. **自绘置顶窗口跟随光标**：拖拽期间用一个无边框、置顶、点击穿透
   （`WS_EX_TRANSPARENT|WS_EX_NOACTIVATE|WS_EX_TOOLWINDOW`）的 WPF 窗口显示
   预览，用 `DispatcherTimer` 轮询 `GetCursorPos` 移动。OLE 模态循环泵消息，
   DispatcherTimer 在其中持续触发，因此无需 hook 输入、无需实现自定义
   `IDropSource`。任何目标窗口上方都能看到。
3. **两者都做**：shell 图 + 自绘窗口，重叠处出现双重预览。

## 决定

选项 2。理由：

- 用户点名的主要场景（拖到聊天/输入框）在选项 1 下不可见。
- 放目标因 data object 不含 `DragImageBits` 而不画默认拖拽图像，自绘窗口
  是唯一图像，不会出现双重预览（Explorer 仅在数据对象携带 shell 拖拽图像时
  才接管渲染）。
- 预览内容与隐私投影（`ClipProjection`）一致比"位图快照"更重要：文件名隐藏、
  缩略图隐藏、预览隐藏时，ghost 必须同步脱敏 —— 这要求内容用 ViewModel
  渲染，shell helper 只能给一张位图。
- 放置算法（光标右下偏好 + 越界翻转 + 夹取）是纯函数 `DragGhostPlacement`，
  有单元测试；多显示器 DPI 换算经 `MonitorGeometry.FromPoint`。

## 后果

- ghost 与卡片视觉共享 `ThemeTokens`（明暗主题跟随晾衣绳设置）。
- ghost 只在 `BuildDragData` 成功后才出现，拖拽结束（成功/取消/异常）由
  `finally` 统一 `End()`；`End` 幂等。
- 轮询 15ms 一次 `GetCursorPos`：CPU 占用可忽略；若未来发现 DispatcherTimer
  在某些宿主下不触发，退路是同线程 `SetWindowPos` 的工作线程循环，接口不变。
- 实机验收项：OLE 拖出本身合成注入无法触发（DoDragDrop 模态循环限制），
  ghost 的可见性/跟随/翻转与卡 kinds 归入实机走查（验收清单 G 组）。
