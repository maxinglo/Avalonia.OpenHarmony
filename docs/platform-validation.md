# Platform verification

Use the [capability matrix](platform-capabilities.md) to review the API surface. The following smoke procedure uses the Platform Showcase on HarmonyOS API 26. Results vary with device profile, system services, permissions and window mode; record the target used for any acceptance result.

## Build and install

From the repository root, build an x86_64 package with the API 26 Release SDK:

```powershell
./scripts/Build-PlatformShowcase.ps1 -DevEcoRoot 'C:/Program Files/Huawei/DevEco Studio' -OpenHarmonyNetRoot ../ohos_net-opensource -Abi x86_64
```

Cold-boot the API 26 x86_64 emulator instead of restoring a saved snapshot, then install `artifacts/packages/x86_64/debug/AvaloniaPlatformShowcase-unsigned.hap` with `hdc install`. Sign the package first if the target requires a signed HAP. Add `-Windowed` to exercise native owned windows, `-UseEgl` for GPU rendering, or use `-Abi arm64-v8a` to build for ARM64.

## Smoke checks

- Open the app, tap **Add one**, and confirm the displayed count changes.
- Focus the text field and type with the system keyboard. Confirm committed text appears. To check preedit, use an input method that supports composing text.
- Open a file with the system picker and save to a user-selected destination. File access is limited to items granted by the picker.
- Exercise clipboard paste, drag and drop, and accessibility when the corresponding system service and sample controls are available.
- With `-Windowed`, open and close an owned window, then open a modal dialog. Confirm the owner is blocked while the dialog is modal and accepts input after it closes.
- With `-UseEgl`, confirm rendering and input continue after minimizing and restoring the app.

Follow the feature-specific setup and limitations in [owned windows](owned-windows.md), [storage](storage.md), [drag and drop](drag-and-drop.md), [text drag source](text-drag-source.md), [accessibility](accessibility.md), and [status bar](status-bar.md). Emulator results do not establish physical-device behavior.
