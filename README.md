# Avalonia.OpenHarmony — Avalonia 12 for HarmonyOS NEXT / OpenHarmony

[简体中文](README.zh-CN.md)

Avalonia.OpenHarmony is an independent backend for hosting Avalonia 12.2.1 in a HarmonyOS API 26 ArkUI `XComponent`.

**AI agents write and maintain almost all of this repository's code.**

The backend supports a single embedded view, software rendering, optional Skia EGL, and native owned or modal windows.
It integrates system input, [accessibility](docs/accessibility.md), clipboard, document pickers, drag and drop,
window insets and application lifecycle.
See the [Avalonia interface matrix](docs/platform-capabilities.md) for each interface's scope and the
[platform verification guide](docs/platform-validation.md) for a reproducible API 26 smoke check.

## Run Platform Showcase

Use PowerShell 7, .NET SDK 9.0.321 or later, and DevEco Studio 26.0.0.865 with the HarmonyOS API 26 Release SDK.

```powershell
git clone https://gitcode.com/OpenHarmonyPCDeveloper/ohos_net-opensource ../ohos_net-opensource
git -C ../ohos_net-opensource checkout 9114affc54e9d7d94246708b841ec7f037119ea6
./scripts/Build-PlatformShowcase.ps1 -DevEcoRoot 'C:/Program Files/Huawei/DevEco Studio' -OpenHarmonyNetRoot ../ohos_net-opensource -Abi x86_64
```

The default build writes `artifacts/packages/x86_64/debug/AvaloniaPlatformShowcase-unsigned.hap`. Install it on a local API 26
x86_64 emulator with `hdc install`, open Platform Showcase and tap **Add one**. Use `-Windowed` for native owned windows or
`-UseEgl` for GPU rendering. Use `-Abi arm64-v8a` for an ARM64 build or `-StageOnly` to open the staged project in DevEco
Studio for signing. If OHPM cannot create symlinks on Windows, enable Developer Mode or run with the symlink privilege.

```powershell
dotnet run --project samples/PlatformShowcase/PlatformShowcase.csproj
```

The .NET command runs the sample on Windows without packaging a HAP.

## Integrate

Reference the backend project from a NativeAOT application and stage its C++ bridge and ArkTS components in your HAP.
The guide covers the host callbacks, optional platform services and lifecycle. [HAP integration guide](docs/integration.md)

Develop on feature branches and submit pull requests to `main`. Promote verified commits through `preview` and `stable`.
See [LICENSE](LICENSE) and [THIRD-PARTY.md](THIRD-PARTY.md) for distribution terms and third-party notices.
