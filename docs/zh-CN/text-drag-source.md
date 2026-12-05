<a id="chap-text-drag-source"></a>

# 发起系统拖放

[返回目录](../../README.zh-CN.md#contents)

在应用侧使用 `AppBuilder.With(new OpenHarmonyTextDragOptions())`，在表面上设置 `AvaloniaSurfaceHost({ enableTextDragSource: true })`，并注册共享的 ArkTS 系统请求处理器。原生从属窗口还要将第 6 个参数设为 `true`：`registerSystemRequests(context, mainWindow, windowStage, enableChildAccessibility, enableChildInboundDrop, true)`。

调用 `DragDrop.DoDragDropAsync`，传入 Avalonia 控件收到的**原始** `PointerPressedEventArgs`、一个 `DataTransfer` 对象及允许的操作。Platform Showcase 给仅用于拖出的 Avalonia `Button` 注册隧道路由处理函数，使普通点击处理不会先消耗手势。ArkUI 表面按对应的按下事件启动系统拖动；触摸路径通过 `DragController` 使用原始 ArkUI 触点 ID。

鼠标与触摸路径都根据待传数据生成尺寸受限的预览。鼠标原生拖动检测若早于数据到达，ArkUI 会短暂等待，并使用紧凑的文本类型卡片。窗口和其他控件不会出现在预览里。见 [HarmonyOS 拖放指南](https://developer.huawei.com/consumer/en/doc/harmonyos-guides/arkts-common-events-drag-event/)。

拖动源支持标准文本、`text/html`，以及通过 `text/uri-list` 表示的 HTTP(S) 链接。单次最多 32 条记录，UTF-8 数据最多 64 KiB。接收方可选择 Copy 或 Move；只有发送方声明支持该操作时，才能收到相应结果。拒绝或取消返回 `None`。松开指针、失焦或销毁表面，也会使尚未处理的手势失效。

<a id="chap-text-drag-source--outbound-file-scope"></a>

## 文件拖出的限制

凡声明了 `DataFormat.File` 的数据一律拒绝，包括文件与文本混合的情况。在 API 26 PC 测试中，即使发送方在 ArkUI 拖放记录上声明一次性 READ 策略，独立接收方仍能通过 FileKit 以读写模式打开一个应用私有的测试文件。因此，源端会**先检查格式，再读取任何数据**。接收拖入文件是另一条路径，使用接收方检查过的显式授权策略。见 [UDMF URI 授权](https://developer.huawei.com/consumer/en/doc/harmonyos-references/js-apis-data-unifieddatachannel/)。

**复测方法：** 在具有系统拖放服务的 API 26 设备或模拟器上，将 Platform Showcase 与具有纯文本接收目标的 ArkUI 应用并排或分屏打开。把 **Drag Avalonia sample text** 拖到目标上，确认对方收到 `Avalonia — 中文 🎧`，并且 Platform Showcase 报告 **Sample text dragged: Copy**。再次拖动，在目标外松开，应看到 **Sample text drag canceled**。Platform Showcase 的 **Drag source** 日志给出物理坐标；从属窗口中查找 **Child drag source** 及带 **Child** 前缀的完成日志。
