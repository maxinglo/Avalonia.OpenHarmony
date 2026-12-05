# Windows accessibility regression probe

Run from the standalone repository root with the .NET 9 SDK or later. The two invocations exercise the real OpenHarmony backend with a windowed stage and an embedded root.

```powershell
dotnet run --project tests/AccessibilityProbe/AccessibilityProbe.csproj
dotnet run --project tests/AccessibilityProbe/AccessibilityProbe.csproj -- --embedded
```

The probe checks accessible metadata and actions on real Avalonia controls, text selection and caret offsets in UTF-16, password isolation, dynamic action permissions, scroll extents, recycled item identity, and window and surface lifecycle. The windowed run also checks separate owner and child trees and ensures modal blocking and stale registration cannot mutate live controls.

For clipboard action checks, build the same x64 mock used by `ClipboardProbe` with the Windows DevEco LLVM tools on PATH. The optional argument installs the mock in the probe process so Copy, Cut, and Paste exercise the actual Avalonia and OpenHarmony clipboard code.

```powershell
$out = 'artifacts/build/accessibility-clipboard-mock'
New-Item -ItemType Directory -Path $out -Force | Out-Null
clang.exe --target=x86_64-pc-windows-msvc -std=c11 -c tests/ClipboardProbe/mock.c -o "$out/mock.obj"
lld-link.exe /dll /noentry /nodefaultlib "/out:$out/mock.dll" "$out/mock.obj"
dotnet run --project tests/AccessibilityProbe/AccessibilityProbe.csproj -- "--clipboard-mock=$out/mock.dll"
dotnet run --project tests/AccessibilityProbe/AccessibilityProbe.csproj -- --embedded "--clipboard-mock=$out/mock.dll"
```

The snapshot sink runs on Windows and bypasses the native ArkUI provider. The ABI mock below instead exercises the production publisher and marshalling code, including its fallback to the original snapshot export. Run the two ABI variants in separate processes.

```powershell
$out = 'artifacts/build/accessibility-abi-mock'
New-Item -ItemType Directory -Path $out -Force | Out-Null
clang.exe --target=x86_64-pc-windows-msvc -std=c11 -c tests/AccessibilityProbe/abi_mock.c -o "$out/v2.obj"
lld-link.exe /dll /noentry /nodefaultlib "/out:$out/v2.dll" "$out/v2.obj"
clang.exe --target=x86_64-pc-windows-msvc -std=c11 -DLEGACY_ONLY -c tests/AccessibilityProbe/abi_mock.c -o "$out/legacy.obj"
lld-link.exe /dll /noentry /nodefaultlib "/out:$out/legacy.dll" "$out/legacy.obj"
dotnet run --project tests/AccessibilityProbe/AccessibilityProbe.csproj -- "--abi-mock=$out/v2.dll"
dotnet run --project tests/AccessibilityProbe/AccessibilityProbe.csproj -- --embedded --legacy-abi "--abi-mock=$out/legacy.dll"
```

Device checks use the Platform Showcase HAP and the HarmonyOS accessibility service.
