<a id="chap-platform-capabilities"></a>

# Avalonia 平台接口对照表

[返回目录](../../README.zh-CN.md#contents)

本表描述 Avalonia 12.2.1 在 HarmonyOS API 26 上的后端。默认宿主嵌入一个 XComponent。可选的窗口化宿主在 `WindowStage` 中提供 Avalonia 主窗口及原生从属窗口。部分既有设备检查使用 Avalonia 12.1.6。

| 接口 | 已实现的功能 | 适用范围与限制 |
| --- | --- | --- |
| `IRenderTimer` | 可用时，由 HarmonyOS NativeVSync 驱动共享的 Avalonia 渲染循环。 | 原生时钟不可用、申请下一帧失败或不再送达帧回调时，回退到托管计时器。[NativeVSync API](https://developer.huawei.com/consumer/en/doc/harmonyos-references-V14/_native_vsync-V14/) |
| `IDispatcherImpl` | `ManagedDispatcherImpl` 在宿主专用线程上提供 Avalonia UI 调度器。 | 原生和 ArkTS 回调将任务投递到该调度器；ArkUI 操作仍在 ArkUI 线程执行。 |
| `IPlatformGraphics` | 嵌入视图、窗口化主窗口和从属窗口可选用 Skia EGL。 | 单个窗口 EGL 失败时保留该 `Window` 并切回软件渲染。[渲染接入](integration.md#chap-integration--skia-egl-rendering) |
| `IPlatformSettings` | 提供系统深浅色模式和强调色。 | SDK 手势阈值与 Avalonia 平台指标并不一一对应，交互参数沿用 Avalonia 默认值。 |
| `ICursorFactory` | 按 HarmonyOS 窗口应用标准光标，或带像素热点的自定义位图光标。 | 标准样式映射为系统最接近的形状；自定义和隐藏光标依赖原生输入支持。 |
| `IPlatformIconLoader` | 从文件、流或位图读取 Avalonia 窗口图标数据。 | 应用图标仍由 HAP 资源提供；窗口适配器没有动态设置标题栏图标的接口。 |
| `INativeControlHostImpl` | 通过 `NativeControlHost` 和 `OpenHarmonyNativeControlHandle` 嵌入 ArkUI NDK 控件。 | 原生控件位于 Avalonia 表面上方，裁剪与合成依赖 ArkUI 布局。[原生 ArkUI 控件](native-controls.md#chap-native-controls) |
| `IPlatformHandle` | 确定对应的窗口后，可取得其原生 WindowManager ID。 | 描述符 `OH_WindowManager window ID` 是供 WindowManager API 使用的整数；它与 XComponent 表面令牌和图形指针生命周期各自独立。 |
| `IPlatformDragSource` | 可启用鼠标或触摸，把文本、HTML 和网页链接从 Avalonia 控件拖出。 | 文件拖出返回 `None`，因为在当前 PC 环境中即使只授予 READ，接收方仍可能获得写入能力。接收文件按系统 READ/WRITE 授权处理。[拖入](drag-and-drop.md#chap-drag-and-drop) · [拖出](text-drag-source.md#chap-text-drag-source) |
| `IActivatableLifetime` | 以 `ActivationKind.Background` 报告应用前后台事件。 | 窗口焦点与应用激活状态分别跟踪。UIAbility 后台请求异步执行且 Stage 恢复前台受限，`TryEnterBackground` 和 `TryLeaveBackground` 均返回 `false`。[UIAbilityContext](https://developer.huawei.com/consumer/en/doc/harmonyos-references/js-apis-inner-application-uiabilitycontext/) |
| `IScreenImpl` | 枚举显示器边界、缩放、方向、主屏标记和工作区。 | 无法取得工作区时使用显示器边界；无法确定位置的非主显示器不列出。[Display Manager API](https://developer.huawei.com/consumer/en/doc/harmonyos-references/capi-oh-display-manager-h/) |
| `IWindowImpl` | 支持自由窗口模式的主窗口操作、扩展标题栏、原生从属与嵌套窗口，以及同一 Stage 内的独立辅助窗口。 | 不支持动态设置单个窗口的位图图标或 Dock 任务可见性。辅助窗口共享 Stage 的任务。[窗口接入](owned-windows.md#chap-owned-windows) |
| `ITrayIconImpl` | 通过华为 Desktop Extension Kit 按需提供 `TrayIcon`。 | 每个应用只有一个系统状态栏位置，并须先查询设备支持情况。[状态栏](status-bar.md#chap-status-bar) |
| `INativeMenuExporter` | 将 `TrayIcon.Menu` 及位图图标导出到原生状态栏右键菜单。 | 支持根级分组和一级子菜单，每级最多 20 项；不提供窗口菜单、禁用项、快捷键或菜单打开事件字段。窗口内菜单可用 `NativeMenuBar` 绘制。[状态栏](status-bar.md#chap-status-bar) |
| `ITopLevelImpl` | 在 Avalonia 覆盖层中显示弹出控件；XComponent 按不透明表面呈现。 | ArkUI 弹窗需要原生构建器。窗口透明度 API 受设备状态和权限限制，当前使用 Avalonia 覆盖层并报告为不透明合成。[弹出控件与透明度](owned-windows.md#chap-owned-windows--popup-and-transparency) |
| `ITextInputMethodImpl` | 原生文本输入、选区、预编辑，以及全选、剪切、复制、粘贴。 | 系统粘贴需要授权；原生 TextConfig 不提供输入建议、首字母大写、大小写或语言区域偏好。私有命令须与输入法约定协议。[输入法说明](ime-preedit.md#chap-ime-preedit) |
| `IClipboard` | 通过系统剪贴板处理文本、HTML、位图和应用自定义格式。 | 剪贴板读取需要系统授权；文件 URI 的临时授权须单独验证。[剪贴板](clipboard.md#chap-clipboard) |
| `IStorageProvider` | 原生文件和目录选择、MIME 类型筛选、查询已授权的公共目录。 | 打开文件时 SDK 不返回类型索引；直接查询公共目录需要单独授权。[文档存储](storage.md#chap-storage) |
| `ILauncher` | 网页、自定义深度链接、`mailto`，以及文件或目录 URI 处理程序。 | 未注册的链接返回不可用；文件或目录能否打开，取决于系统是否安装对应类型的处理程序。 |
| 硬件输入 | 鼠标、手指触摸、笔尖与悬停、键盘、滚轮、触控板滚动。 | 模拟器注入的笔事件可能以普通触摸送达；真实笔输入与悬停需要相应硬件。[硬件输入](hardware-input.md#chap-hardware-input) |

各接口的设备覆盖与复现方法见[平台验证与复现](platform-validation.md#chap-platform-validation)。
