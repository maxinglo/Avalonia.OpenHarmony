<a id="chap-platform-validation"></a>

# 平台验证与复现

[返回目录](../../README.zh-CN.md#contents)

此页汇总当前公开的设备覆盖、实际边界和基本复现步骤。各功能的实现范围见[平台接口对照表](platform-capabilities.md#chap-platform-capabilities)，接入细节见对应主题文档。

DevEco 模拟器使用 **Cold Boot（冷启动）**，不从快照恢复，以避免沿用旧的系统状态。

## 可复现的示例

构建环境为 PowerShell 7、.NET SDK 9.0.321 或更高版本，以及安装 HarmonyOS API 26 Release SDK 的 DevEco Studio 26.0.0.865。Platform Showcase 使用同一 OpenHarmony .NET 运行时源码：

```powershell
git clone https://gitcode.com/OpenHarmonyPCDeveloper/ohos_net-opensource ../ohos_net-opensource
git -C ../ohos_net-opensource checkout 9114affc54e9d7d94246708b841ec7f037119ea6
./scripts/Build-PlatformShowcase.ps1 -DevEcoRoot 'C:/Program Files/Huawei/DevEco Studio' -OpenHarmonyNetRoot ../ohos_net-opensource -Abi x86_64
```

将生成的未签名 HAP 安装到本地 API 26 x86_64 模拟器：

```powershell
hdc install artifacts/packages/x86_64/debug/AvaloniaPlatformShowcase-unsigned.hap
```

Platform Showcase 提供计数器、输入、窗口、系统服务与控件示例，可用于手动检查宿主能力。签名分发前，使用对应脚本的 `-StageOnly` 准备工程并在 DevEco Studio 中签名；在 Windows 上如 OHPM 无法创建符号链接，请启用开发者模式或使用具有符号链接权限的终端。Windows 帧缓冲区和触摸冒烟运行方式为 `dotnet run --project samples/PlatformShowcase/PlatformShowcase.csproj`。

## 当前覆盖与限制

- API 26 x86_64 的 PC 模拟器已运行 Platform Showcase 的软件渲染、EGL、窗口化宿主、子窗口、输入、剪贴板、文件选择及文本拖放示例；Huawei_TripleFold API 26 x86_64 模拟器已检查嵌入式渲染、触摸、系统输入法、拖放、存储与无障碍的部分路径。
- ARM64 已验证构建链可生成 HAP；实际输入、窗口、EGL、拖放及系统服务行为仍应在目标 ARM64 设备上逐项确认。
- 输入法的系统候选与选词可用；是否显示 Avalonia 行内预编辑内容，取决于输入法是否发送对应预览回调。参见[组合输入](ime-preedit.md#chap-ime-preedit)。
- 文件拖入受系统授权范围限制。为避免只读授权被目标系统或应用错误提升为可写权限，当前拒绝所有文件拖出；文本、HTML 与网页链接可按[拖出说明](text-drag-source.md#chap-text-drag-source)操作。
- 持久目录授权及撤销、目录移动与删除需要在目标设备验证。第三方应用链接能否启动，取决于设备上是否安装并注册相应处理程序。
- 模拟器中的笔事件可能以普通触摸送达；真实笔、悬停、多显示器热插拔和设备特定的系统栏行为需要相应硬件。
- 系统 ScreenReader 的节点与基础操作已有设备覆盖；滚动动作在不同设备和手势配置下仍需复核。详见[无障碍接口](accessibility.md)及其设备限制。

使用 Platform Showcase 页面中的提示、日志关键字和[对应主题的复现步骤](hardware-input.md#chap-hardware-input)、[存储](storage.md#chap-storage)、[剪贴板](clipboard.md#chap-clipboard)、[拖入](drag-and-drop.md#chap-drag-and-drop)、[拖出](text-drag-source.md#chap-text-drag-source)可以逐项复测。API/设备覆盖的变化应以目标系统实际结果为准。
