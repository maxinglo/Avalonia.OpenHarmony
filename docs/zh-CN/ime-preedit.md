<a id="chap-ime-preedit"></a>

# 输入法组合输入与行内预览

[返回目录](../../README.zh-CN.md#contents)

HarmonyOS 的 `OH_TextEditorProxy` 通过 `SetPreviewText` 回调发送尚未提交的文本。后端用当前获得焦点的 Avalonia 文本客户端的预编辑 API 显示它。向 HarmonyOS 报告临时选区、插入点和周围文本时，偏移量以 UTF-16 代码单元计。标准 Avalonia `TextBox` 会在选中区域或显式指定的替换范围上显示候选文本。**组合输入期间，已提交的 `TextBox.Text` 和对应的数据绑定仍保持原值。**

- **范围。** 首次收到 `-1, -1` 时，使用当前选区或插入点。预编辑进行中再次收到 `-1, -1` 时，替换全部预编辑文本。显式范围使用绝对 UTF-16 偏移；预编辑期间，显式范围必须位于当前预览内。起止偏移相同表示在该位置插入。
- **提交与取消。** `FinishTextPreview` 将当前候选文本作为一次 Avalonia 编辑提交。预编辑期间收到 `InsertText` 时，改为用传入的最终文本替换候选文本并提交。空候选文本清除临时文本；重置、失焦或外部修改也会清除临时显示。密码框和没有 Avalonia `TextPresenter` 的客户端会报告预览不可用。
- **数据绑定。** Avalonia 12.2.1 自带模板对 presenter 的文本使用双向绑定。显示临时值时，后端短暂暂停绑定；结束临时显示时，恢复当前数据源的值。后端使用 .NET 9 的 `UnsafeAccessor` 调用 Avalonia 绑定方法 `Stop()` 和 `Start(bool)`。

原生编辑器将全选、剪切、复制、粘贴命令路由给获得焦点的 Avalonia 客户端。剪切要求控件可编辑且有选区；复制和剪切会遵守密码与 PIN 的隐私限制。粘贴使用 HarmonyOS 剪贴板授权。输入类型、回车动作及占位提示经原生文本配置传递。HarmonyOS 没有与 Avalonia 的输入建议、大小写、首字母大写或语言区域偏好相对应的设置方法。私有命令需要输入法与应用约定协议。

[文本编辑器回调 API](https://developer.huawei.com/consumer/en/doc/harmonyos-references/capi-inputmethod-text-editor-proxy-capi-h/)定义原生接口；[输入法引擎 API](https://developer.huawei.com/consumer/en/doc/harmonyos-references/js-apis-inputmethodengine/)定义范围规则；[ArkUI 文本框实现](https://github.com/openharmony/arkui_ace_engine/blob/master/frameworks/core/components_ng/pattern/text_field/text_field_pattern.cpp)展示 Finish 和 Insert 如何处理已有预览。

## HarmonyOS 设备检查

启用中文软键盘，点击 Platform Showcase 的 **Type here** 输入框，输入一个音节。选词前观察是否有行内预览；接受候选词后，示例日志中的文本长度应有变化。选中已有文本后再试一次，检查替换；再重复一次并移走焦点，检查临时显示是否清除。

API 26 Huawei_TripleFold 上，小艺输入法能显示候选词并提交选词，但没有观察到 `SetPreviewText` 或 `FinishTextPreview` 回调。因此，行内预览、选区替换与失焦取消仍需使用会发送预览回调的输入法在设备上验证。

#### 可选的回调诊断

构建 Platform Showcase HAP 时加入 `-TraceImePreview` 可启用 `OpenHarmonyInputDiagnostics.TraceImePreview`。常规构建目录和打包目录下会增加 `ime-preview` 子目录。该变体使用 Platform Showcase 的包标识和编辑器，支持相同的渲染选项。

将 `AvaloniaOHOS` 日志过滤到当前 Platform Showcase 进程。`IME preview config` 显示声明的支持标志与 SDK 设置结果；`IME preview set` 显示 UTF-16 长度、请求范围和返回状态；`IME preview finish` 显示调度器处理时待提交预编辑文本的长度和范围。`IME commit` 和示例的 `Text length` 记录已接受的编辑。预览诊断不记录文本内容，敏感字段也不记录预览和文本长度。
