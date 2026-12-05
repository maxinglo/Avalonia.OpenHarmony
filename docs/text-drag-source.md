# Starting a system drag

Opt in with `AppBuilder.With(new OpenHarmonyTextDragOptions())` and
`AvaloniaSurfaceHost({ enableTextDragSource: true })`. Register the shared ArkTS system request handler.
For native owned windows, also set the sixth argument of
`registerSystemRequests(context, mainWindow, windowStage, enableChildAccessibility, enableChildInboundDrop, true)`.

Call `DragDrop.DoDragDropAsync` with the original `PointerPressedEventArgs` from an Avalonia control,
a `DataTransfer`, and the allowed effects. Platform Showcase uses a routed tunnel handler on a drag-only Avalonia
`Button` so its normal click handler does not consume the gesture. The ArkUI surface starts the system
drag using the matching press. Touch uses `DragController` with the original ArkUI touch ID. Both
paths use a bounded preview generated from the offered payload. If mouse drag detection starts
before the offer arrives, ArkUI waits briefly and uses a compact text-type card. The window and
other controls stay out of the preview. [HarmonyOS drag guide](https://developer.huawei.com/consumer/en/doc/harmonyos-guides/arkts-common-events-drag-event/)

The source supports standard text, `text/html` and HTTP(S) links via `text/uri-list`. Its limit is
32 records and 64 KiB of UTF-8 data. Copy and Move are available to the receiving app. The sender
receives the selected effect only if it offered that effect. A rejected or canceled drag returns
`None`. Releasing the press, losing focus, or destroying the surface also invalidates pending gestures.

## Outbound file scope

The source rejects every offer that declares `DataFormat.File`, including mixed offers. In the API 26
PC check, an independent receiver opened a synthetic app-private file in read-write mode through
FileKit despite the sender declaring a one-time READ policy on the ArkUI drag record. The source
checks the formats before reading any payload. Inbound file access uses the receiver's explicit
grant policy. [HarmonyOS UDMF URI authorization](https://developer.huawei.com/consumer/en/doc/harmonyos-references/js-apis-data-unifieddatachannel/)

For an on-device check, run Platform Showcase and a second ArkUI app with a plain-text drop target in adjacent windows
or split screen.
Drag Platform Showcase's **Drag Avalonia sample text** into the destination. Confirm that the receiver sees
`Avalonia — 中文 🎧` and Platform Showcase reports **Sample text dragged: Copy**. Release the next drag outside the
target and check that Platform Showcase reports **Sample text drag canceled**. The cross-application result requires an
API 26 device or emulator with the system drag service. Platform Showcase logs the physical **Drag source** coordinates.
In an owned window, look for **Child drag source** and the **Child** prefix on the completion log.
