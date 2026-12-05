# Avalonia 与 HarmonyOS 无障碍接口对照

开发基线为 Avalonia 12.2.1 和 HarmonyOS API 26。Avalonia 的控件语义在 UI 线程生成快照，每个嵌入表面或原生窗口通过自己的 ArkUI CustomNode 提供节点。SDK 中标为 `@systemapi` 的接口需要系统应用权限，普通 HAP 的适配范围以公开接口为准。

## Avalonia API

| 接口或类 | 提供的能力 |
| --- | --- |
| `AutomationPeer`、`ControlAutomationPeer` | 获取父子、根、控件类型、名称、标签来源、帮助、占位符、标识、状态、屏幕位置、标题级别、地标、实时区域、焦点和可见性。提供 `SetFocus`、`BringIntoView`、`ShowContextMenu`，并通知 `ChildrenChanged` 和 `PropertyChanged`。 |
| `IRootProvider`、`IEmbeddedRootProvider` | 根级焦点查询、按位置查找元素和焦点变化通知。窗口根还提供平台实现。 |
| `IInvokeProvider` | 执行控件的主要操作。 |
| `IToggleProvider` | 切换，读取 `Off`、`On`、`Indeterminate`。 |
| `IExpandCollapseProvider` | 展开、折叠、读取状态及判断是否为菜单。 |
| `ISelectionProvider`、`ISelectionItemProvider` | 查询选择、单选或多选、必选，以及选择、添加、移除项目。 |
| `IScrollProvider` | 查询两个轴的滚动性、百分比和视口比例，按步长滚动或设定百分比。具体滚动控件也可提供物理偏移。 |
| `IRangeValueProvider` | 读取最小、最大、当前值和变化步长，设置可写数值。 |
| `IValueProvider` | 读取和设置文本值，判断只读。Avalonia 12.2.1 没有公共 `ITextProvider`。`TextBox` 另外提供选择端点、插入点和编辑操作。 |
| `AutomationProperties` | 附加名称、标识、帮助、标签、标题级别、行列标题、集合项位置、实时区域、无障碍视图、屏幕外行为、地标、快捷键和表单状态等信息。 |
| `IPlatformSettings`、`PlatformColorValues` | 主题颜色及对比度偏好。没有统一的字体倍率、减少动画、字幕或屏幕朗读设置。 |

来源为 [Avalonia 12.2.1 Automation 源码](https://github.com/AvaloniaUI/Avalonia/tree/12.2.1/src/Avalonia.Controls/Automation) 和 [PlatformColorValues](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Avalonia.Base/Platform/PlatformColorValues.cs)。

## HarmonyOS API

| 接口或类型 | 提供的能力 |
| --- | --- |
| `OH_ArkUI_NativeModule_GetNativeAccessibilityProvider`、`OH_NativeXComponent_GetNativeAccessibilityProvider` | 为自绘 CustomNode 或 XComponent 获取提供程序。此后端选用和绘制表面处于同一坐标系的 CustomNode。 |
| `OH_ArkUI_AccessibilityProviderRegisterCallbackWithInstance` | 为每个实例分别注册七类回调。支持按 ID、文本和焦点查询，按六个方向移动，执行动作、清除焦点和读取文本插入点。 |
| `ArkUI_AccessibilitySearchMode` | 查询当前节点，可预取祖先、同级、子节点或递归后代。 |
| `ArkUI_Accessibility_ActionType` | 点击、长按、获取或清除无障碍焦点、前后滚动、复制粘贴剪切、文本选区、替换文本、设置插入点，以及网页式前后项目导航。编辑参数由 `OH_ArkUI_FindAccessibilityActionArgumentByKey` 读取。 |
| `ArkUI_AccessibilityElementInfo` | ID、父子、角色、内容、占位、名称、说明、坐标、可见、焦点、选中、可选中、启用、密码、可编辑、滚动、范围、集合、行列、文本选区、层级、透明度、命中测试、颜色、背景图、模糊及组件标识。 |
| `OH_ArkUI_SendAccessibilityAsyncEvent` | 点击、长按、选择、内容、文本、滚动、页面、焦点和主动播报事件。 |
| `accessibility`、`Configuration` | 公开查询及订阅无障碍服务状态、屏幕朗读、触控引导、减少动画、字体大小和字重。HarmonyOS 的高对比文字查询为系统接口。 |

来源为 [API 26 Native Accessibility Reference](https://developer.huawei.com/consumer/en/doc/harmonyos-references/capi-native-interface-accessibility-h/)、[自绘无障碍接入指南](https://developer.huawei.com/consumer/en/doc/harmonyos-guides/ndk-accessibility-xcomponent/) 和 [AccessibilityKit API](https://developer.huawei.com/consumer/en/doc/harmonyos-references/js-apis-accessibility/)。

## 映射与验证

| 能力 | 对接方式 | 验证记录 |
| --- | --- | --- |
| 多窗口节点树 | 每块表面独立注册，分别追踪输入焦点和无障碍焦点。节点范围用 CustomNode 局部物理像素。ArkUI 原生控件通过自己的提供程序参与。 | Windows 嵌入式与窗口化探针覆盖焦点、模态、替换和过期代次。PC 模拟器创建了主、子 EGL 表面。 |
| 名称、结构与控件状态 | 按 ID、文本、焦点查询，支持层级预取和六方向导航。公布名称、描述、角色、状态、位置、层级、透明度、命中测试、纯色背景和模糊。窗口代次或节点失效后拒绝旧操作。 | Windows 语义和 ABI 探针通过。手机 ScreenReader 显示了正确的按钮焦点框。 |
| 调用、切换、展开折叠、长按 | 使用 Avalonia provider 或控件公开行为。点击按角色执行主操作，支持独立的长按语义。 | Windows 探针覆盖调用、切换、展开折叠和上下文菜单。手机 ScreenReader 实际调用了按钮、选中复选框、展开和折叠 Expander。 |
| 选择、集合与数值 | 公开选择、选中、范围、表格和集合元数据。单选和多选项目依靠点击选择，数值随向前或向后操作调整。 | Windows 探针覆盖单选、多选、必选、范围、只读进度和表格元数据。手机收到针对 Slider 的原生动作，数值从 5 调到 4。 |
| 滚动 | 适配物理和逻辑视口。仅有百分比或项目计量时仍公布动作，物理偏移留空。 | Windows 探针覆盖两个轴、边界和物理偏移。手机实测收到 ScreenReader 的前后翻页请求，同一节点偏移从 0 到 667 像素，再回到 0。 |
| 文本操作 | 支持可写值、选区、光标、复制、粘贴和剪切。遵守只读状态和系统剪贴板授权。光标和选择使用 UTF-16，密码内容及选区不进入快照。 | Windows 探针覆盖这些操作、代理对边界和密码遮蔽。ABI 探针核对 UTF-8 与 UTF-16 边界。 |
| 事件与设置 | 向系统发出页面、选择、文本、滚动、点击和公告事件。应用可订阅字体、字重、减少动画、ScreenReader、触控引导和语言偏好。 | Windows ABI 探针验证事件与内容。手机实测 `screenReader=True`、`touchGuide=True` 和 `zh-hans` 到达托管宿主。 |

见 [Windows 回归探针](../../tests/AccessibilityProbe/README.md) 与 [设备验证记录](platform-validation.md#chap-platform-validation)。

## 公开 API 的边界

- 鸿蒙官方节点字段只提供布尔勾选与选择。没有独立的三态勾选、展开状态、标题层级、必填状态或快捷键字段。桥接将应用提供的状态及快捷键信息放入描述，并为混合勾选、展开折叠、标题层级和必填提供英文、简体中文和繁体中文描述。
- 鸿蒙第三方提供程序的动作集合固定。任意数值写入、任意滚动百分比、指定滚动轴、独立的添加或移除选择、把指定节点滚入视口和按坐标访问任意表格单元都缺少对应的原生动作。可用的行为通过点击、长按、前后滚动和现有的文本动作提供。
- Avalonia 12.2.1 没有面向任意富文档的公共 `ITextProvider`，也没有通用 `IGridProvider` 或 `ITableProvider`。已知文本控件和表格提供相应的选区、行列及项目数据。任意 Avalonia 图像画刷没有可传给 ArkUI 的原生背景图标识。
- 普通 HAP 的公开 API 无法读取系统高对比文字偏好。Avalonia 没有统一的系统字幕、单声道或闪光提示设置接口。鸿蒙的主动播报事件没有 Avalonia 礼貌或强制播报的优先级字段。
