# Owned HarmonyOS windows

An application can opt into a managed Avalonia `Window` for its main `WindowStage` with
`AppBuilder.With(new OpenHarmonyWindowOptions())`. Its existing
`ISingleViewApplicationLifetime.MainView` becomes the content of the stage window.
Call `TopLevel.GetTopLevel(control)` on an attached control to get that owner. A standard
Avalonia `Window` can call `Show(owner)` or `ShowDialog<TResult>(owner)`. API 26 can nest
a native child below an owned window. In freeform mode, `Window.Show()` without an owner
creates an independent auxiliary window within the same stage. The system closes it with
the stage and groups it into the same Dock task.
[HarmonyOS window types](https://developer.huawei.com/consumer/en/doc/HarmonyOS-Guides/window-type-overview/)

The stage and its child windows have separate XComponent framebuffers, input routes, and
HarmonyOS window IDs for the system keyboard. A child surface can detach and attach again
while preserving its managed window. The owner stays alive across replacement of the
stage's XComponent surface. HarmonyOS handles native window modality; Avalonia also
disables its owner's input while the dialog is open.

## HAP integration

- Call `registerSystemRequests(context, mainWindow, windowStage)` and dispose the returned
  registration in `onWindowStageWillDestroy`. Call `reportStageDestroyed()` from the shared
  `ChildWindows.ets` module in the subsequent `onWindowStageDestroy` callback.
- Pass `true` as the optional fourth argument to publish child window accessibility while
  a HarmonyOS accessibility service is active. Each surface has its own registration.
- Include `pages/AvaloniaChildWindow` in the module's `main_pages.json`. The reusable ArkTS
  tree includes this page and transfers the generated window key using local storage.
- Export `avaoh_update_child_surface`, `avaoh_close_child_surface`, `avaoh_report_child_frame`,
  `avaoh_report_child_event`, and `avaoh_request_child_close` from the NativeAOT application.
  Key `0` carries stage notifications and geometry, including events before the first
  XComponent surface is created. The NativeAOT entry points are in `samples/PlatformShowcase/Program.Windows.cs`; the window UI is in `samples/PlatformShowcase/ShowcaseApp.Windows.cs`.
- For extended stage title bars, also export `avaoh_report_title_bar` and `avaoh_title_bar_press`
  as in `samples/PlatformShowcase/Program.Windows.cs`. These two exports are optional for existing hosts.
- To provide child safe area and fixed-keyboard occlusion, export `avaoh_set_child_avoid_area`
  as in `samples/PlatformShowcase/Program.Insets.cs`.
- Run the Platform Showcase build with `-Windowed`. The HAP is placed in the `windowed` subdirectory
  for its ABI and build mode. Use the sample and move/resize commands in the modal dialog,
  then select **Return dialog result** and check the main window remains interactive.

The windowed host uses software framebuffers by default and can opt into EGL per XComponent.
Window decorations and availability depend on the device's window mode. A device that
rejects a frame at creation can create a child with platform-default geometry.
[EGL options](integration.md#skia-egl-rendering)

## Desktop stage window state

In HarmonyOS freeform window mode, the managed stage supports `WindowState.Normal`,
`Maximized`, `Minimized`, and `FullScreen`. Assigning `WindowState` queues a native request.
The getter and property notifications follow the window manager’s observed state, including
changes made with the native title bar and Dock. The two expanded states use the normal maximized
layout and the immersive full-screen layout respectively. HarmonyOS `recover()` restores its saved
floating size and position. A minimized stage can return from the Dock. HarmonyOS restricts
programmatic restoration from minimization to a foreground UIAbility.
[HarmonyOS Window API](https://developer.huawei.com/consumer/en/doc/harmonyos-references/arkts-apis-window-window/)

Stage width and height in DIP can request a new client size when the stage is floating. The window
manager applies the native frame and size restrictions. `CanResize` controls native edge dragging.
`CanMinimize` and `CanMaximize` control the corresponding native caption buttons. The stage and its
managed content remain attached across a minimize or a new XComponent surface. These state and
caption controls apply to the main stage in freeform window mode. Child windows continue to follow
the dedicated child-window visibility, geometry and close APIs.

The freeform stage supports programmatic position, title, decoration and size limit changes.
`Topmost` forwards to the native setting on devices and hosts with
`ohos.permission.WINDOW_TOPMOST`. `BeginResizeDrag` drives floating window geometry from
an Avalonia grip using the SDK resize and move calls. System edge dragging uses its native path.
The public window API provides no per-window Dock visibility or dynamic bitmap icon setter.
[Window API](https://developer.huawei.com/consumer/en/doc/harmonyos-references/arkts-apis-window-window/)
· [Topmost permission](https://developer.huawei.com/consumer/en/doc/HarmonyOS-Guides/permissions-for-all/#ohospermissionwindow_topmost)

## Popup and transparency

Avalonia ComboBox and similar popups use the owner surface's overlay. The native ArkUI
popup API takes an ArkUI builder and provides its own focus, dismissal and window scope.
The owner overlay keeps Avalonia hit testing and focus in the same window.
[ArkUI popup API](https://developer.huawei.com/consumer/en/doc/harmonyos-references/ts-universal-attributes-popup/)

XComponent composition reports opaque. Window background color affects the content area.
On PC, `setWindowContainerColor` targets the main window container and fixes inactive
opacity. API 26 `setWindowContainerModalColor` requires the restricted
`ohos.permission.SET_WINDOW_ALPHA` permission. Subwindow shape masks use fixed window
dimensions. These APIs cannot provide a consistent live alpha channel across the hosted
window and its system container.
[Window API](https://developer.huawei.com/consumer/en/doc/harmonyos-references/arkts-apis-window-window/)
· [Restricted permissions](https://developer.huawei.com/consumer/en/doc/doccenter-capabilities/restricted-permissions/)

## Extended stage title bar

In freeform window mode, set `Window.ExtendClientAreaToDecorationsHint = true` on the
stage's Avalonia window to draw into the title area. HarmonyOS keeps the native minimize,
maximize, restore, and close controls over the Avalonia surface. The native caption
controls follow the window's existing policy.
[HarmonyOS freeform window guide](https://developer.huawei.com/consumer/en/doc/harmonyos-guides/application-adaptation-freeform-window/)

Use `IsExtendedIntoWindowDecorations` to detect whether extension took effect. In the
custom title area, `WindowDecorationMargin.Top` gives the title height and
`WindowDecorationMargin.Right` gives the width to reserve for the native controls,
both in DIP. Set `ExtendClientAreaTitleBarHeightHint` to request a custom title height.
The backend keeps enough height for the system button rectangle. The default height
uses the native title row. Observe margin changes to keep the layout aligned with the
system controls.

The caption buttons follow the stage's actual Avalonia theme while the title bar is
extended. Turning the extension off restores the native button color mode.
[HarmonyOS caption button style](https://developer.huawei.com/consumer/cn/doc/harmonyos-references/arkts-apis-window-i/)

Call `Window.BeginMoveDrag(args)` from the primary `PointerPressed` handler of a drag
region inside the extended title area of a floating stage. Keep interactive controls
outside that region. HarmonyOS takes over the window move. In Platform Showcase, **Toggle title
bar extension** enables the custom title and **Title action** demonstrates an interactive
Avalonia control beside the drag region. Toggling the hint off restores the ordinary
system title bar.
[HarmonyOS window layout guide](https://developer.huawei.com/consumer/en/doc/harmonyos-guides/window-layout/)

## Child window policies and interop

An owned `Window` can set `MinWidth`, `MinHeight`, `MaxWidth`, and `MaxHeight`.
The backend converts those client dimensions to physical pixels and adds the native
frame decoration size before calling `setWindowLimits`. The native window manager
applies its own limits as well. `CanResize` controls native edge dragging.
`WindowDecorations` selects the title bar at creation. When the window has a native
title bar, changes to this property call `setWindowDecorVisible` and reapply the
current resizing policy. These operations depend on the device and window mode.
The Platform Showcase's **Open constrained window** fixture starts with minimum and maximum
dimensions and edge dragging disabled. Its buttons toggle the resize policy and the title bar.
**Focus owner** requests focus for the main stage while the owned window is active.
[HarmonyOS Window API](https://developer.huawei.com/consumer/en/doc/harmonyos-references/arkts-apis-window-window/)

When the stage already has focus, `Activate()` needs no new focus operation. A visible stage can
request focus from a modeless child that currently holds it through `WindowStage.shiftAppWindowFocus`.
Pending modal windows keep focus in the modal route. [HarmonyOS WindowStage API](https://developer.huawei.com/consumer/en/doc/harmonyos-references/arkts-apis-window-windowstage/)

`TryGetPlatformHandle()` exposes the WindowManager ID after the host supplies it, with
the descriptor `OH_WindowManager window ID`. Its value is an integer identifier for
OpenHarmony `OH_WindowManager_*` APIs that accept a window ID. The ID survives replacement
of the XComponent surface. Reacquire it from the top level when needed and use it only
while that window remains live.

`WindowIcon` accepts Avalonia bitmaps, streams, and paths and saves a PNG snapshot.
HarmonyOS supplies the native window icon from the application configuration.

## Child safe areas and keyboard occlusion

Each child observes the avoid areas of its own native window. The backend intersects those
rectangles with the active XComponent and reports the result in surface-local DIP through
`Window.InsetsManager` and `Window.InputPane`. The input pane closes when the child loses
focus. Surface replacement clears both features until fresh geometry arrives.

HarmonyOS availability depends on the device and native window mode. In free-floating
mode under a freeform window, the OS reports the fixed soft keyboard area. For some other
modes, a child must match the main window's frame for the OS to supply areas. The backend
asks modal windows to enable avoidance and continues opening the window if HarmonyOS
rejects that request. [HarmonyOS Window API](https://developer.huawei.com/consumer/en/doc/harmonyos-references/arkts-apis-window-window/)

## On-device checks

Build with `-Windowed`. Open an owned window and focus its text field; confirm the system keyboard attaches while that child has focus. Open a modal dialog and confirm owner input is blocked until the dialog closes. Then close a modeless child and confirm the owner remains usable. ScreenReader behavior depends on an enabled system accessibility service.

## Window closure

A child stops accepting input as soon as its managed window requests closure. The
backend keeps its native handle and surface routing until HarmonyOS confirms destruction.
If destruction fails, it can release native modality, hide the window and retry.
A typed dialog result completes after destruction is confirmed. If the system confirms
the child is hidden or no longer modal, the owner can accept input while cleanup
continues. The Stage itself belongs to UIAbility. Closing its managed Window prevents
that same stage from reopening during a surface resize. A new WindowStage starts a
new managed owner.

[HarmonyOS WindowStage API](https://developer.huawei.com/consumer/en/doc/harmonyos-references/arkts-apis-window-windowstage/)
