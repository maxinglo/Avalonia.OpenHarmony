using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.OpenHarmony;
using Avalonia.Threading;
using Avalonia.VisualTree;
using System.Runtime.InteropServices;

namespace PlatformShowcase;

public static partial class Program
{
    private static AppBuilder ConfigureApp()
    {
        var builder = AppBuilder.Configure<ShowcaseApp>();
        var diagnostics = new OpenHarmonyInputDiagnostics(ShowcaseApp.Trace)
        {
#if OHOS_SHOWCASE_IME_PREVIEW
            TraceImePreview = true
#endif
        };
        builder.With(diagnostics);
#if OHOS_SHOWCASE_EGL
        builder.With(new OpenHarmonyRenderingOptions { UseEgl = true });
#endif
#if OHOS_SHOWCASE_WINDOWS
        builder.With(new OpenHarmonyWindowOptions());
#endif
#if OHOS
        builder.With(new OpenHarmonyTextDragOptions());
        builder.With(TrayOptions);
#endif
        return builder;
    }

#if OHOS
    private static readonly Lazy<OpenHarmonyHost> Host = new(() =>
    {
        ShowcaseApp.Trace = Report;
        var host = new OpenHarmonyHost(ConfigureApp, Present, Report, GetInputWindowId, _initialTheme,
            new OpenHarmonyLauncher(OpenHarmonySystemRequests.RequestAsync),
            new OpenHarmonyStorageProvider(OpenHarmonySystemRequests.RequestAsync, CanPickFolders() != 0), _initialAccent);
        host.UseInsetsCommands(OpenHarmonySystemRequests.RequestAsync);
        host.AccessibilitySettings.AccessibilityPreferencesChanged += (_, settings) => Report(
            $"Accessibility preferences: font={settings.FontSizeScale}, weight={settings.FontWeightScale}, " +
            $"reducedAnimations={settings.ReducedAnimations}, screenReader={settings.ScreenReaderEnabled}, " +
            $"touchGuide={settings.TouchGuideEnabled}, language={settings.Language}");
        return host;
    });

    [UnmanagedCallersOnly(EntryPoint = "avaoh_resize")]
    public static void Resize(long surface, int width, int height, double scaling) =>
        Host.Value.UpdateSurface(surface, width, height, scaling);

    [UnmanagedCallersOnly(EntryPoint = "avaoh_destroy")]
    public static void Destroy(long surface)
    {
        if (Host.IsValueCreated)
            Host.Value.DestroySurface(surface);
    }

    [UnmanagedCallersOnly(EntryPoint = "avaoh_touch")]
    public static void Touch(long surface, long contact, int phase, double x, double y)
    {
        if (Host.IsValueCreated)
            Host.Value.Touch(surface, contact, (TouchPhase)phase, x, y);
    }

    [UnmanagedCallersOnly(EntryPoint = "avaoh_touch_with_details")]
    public static void TouchWithDetails(long surface, long contact, int phase, double x, double y, int pen,
        int modifiers, double pressure, double tiltX, double tiltY)
    {
        if (Host.IsValueCreated)
            Host.Value.Touch(surface, contact, (TouchPhase)phase, x, y, pen != 0, modifiers, pressure, tiltX, tiltY);
    }

    [UnmanagedCallersOnly(EntryPoint = "avaoh_pointer")]
    public static void Pointer(long surface, int phase, int button, double x, double y, double wheelX, double wheelY,
        int modifiers)
    {
        if (Host.IsValueCreated)
            Host.Value.HardwarePointer(surface, phase, button, x, y, wheelX, wheelY, modifiers);
    }

    [UnmanagedCallersOnly(EntryPoint = "avaoh_pointer_with_gesture")]
    public static void PointerWithGesture(long surface, int phase, int button, double x, double y, double wheelX,
        double wheelY, int modifiers, long dragGesture)
    {
        if (Host.IsValueCreated)
            Host.Value.HardwarePointer(surface, phase, button, x, y, wheelX, wheelY, modifiers, dragGesture);
    }

    [UnmanagedCallersOnly(EntryPoint = "avaoh_key")]
    public static int Key(long surface, int down, int code, int modifiers, int unicode, int locks) =>
        Host.IsValueCreated && Host.Value.HardwareKey(surface, down != 0, code, modifiers, unicode, locks) ? 1 : 0;

    [UnmanagedCallersOnly(EntryPoint = "avaoh_input_blur")]
    public static void InputBlur(long surface)
    {
        if (Host.IsValueCreated)
            Host.Value.HardwareInputBlur(surface);
    }

    [UnmanagedCallersOnly(EntryPoint = "avaoh_drag")]
    public static unsafe int ReceiveDrag(long surface, int phase, double x, double y, int modifiers, int formats,
        byte* payload, int length)
    {
        if (!Host.IsValueCreated || length is < 0 or > 1_048_576 || (length != 0 && payload == null))
            return 0;
        var data = System.Text.Encoding.UTF8.GetString(new ReadOnlySpan<byte>(payload, length));
        return (int)Host.Value.ReceiveDragEffect(surface, phase, x, y, modifiers, formats, data);
    }

    [UnmanagedCallersOnly(EntryPoint = "avaoh_accessibility_configure")]
    public static void ConfigureAccessibility(long surface, long registration, int enabled)
    {
        if (Host.IsValueCreated)
            Host.Value.SetAccessibility(surface, registration, enabled != 0);
    }

    [UnmanagedCallersOnly(EntryPoint = "avaoh_accessibility_invoke")]
    public static void InvokeAccessibility(long surface, long registration, int id)
    {
        if (Host.IsValueCreated)
            Host.Value.InvokeAccessibility(surface, registration, id);
    }

    [UnmanagedCallersOnly(EntryPoint = "avaoh_accessibility_action")]
    public static void AccessibilityAction(long surface, long registration, int id, OpenHarmonyAccessibilityAction action)
    {
        if (Host.IsValueCreated)
            Host.Value.InvokeAccessibility(surface, registration, id, action);
    }

    [UnmanagedCallersOnly(EntryPoint = "avaoh_accessibility_action_v2")]
    public static void AccessibilityActionV2(long surface, long registration, int id,
        OpenHarmonyAccessibilityAction action, int start, int end, int forward, IntPtr text)
    {
        if (Host.IsValueCreated)
            Host.Value.InvokeAccessibility(surface, registration, id,
                new OpenHarmonyAccessibilityActionRequest(action, start, end, forward != 0,
                    Marshal.PtrToStringUTF8(text)));
    }

    [UnmanagedCallersOnly(EntryPoint = "avaoh_set_accessibility_preferences")]
    public static void SetAccessibilityPreferences(double fontSize, double fontWeight, int reducedAnimations,
        int screenReader, int touchGuide, IntPtr language)
    {
        Host.Value.SetAccessibilityPreferences(new(fontSize > 0 ? fontSize : null,
            fontWeight > 0 ? fontWeight : null, ReadPreference(reducedAnimations), ReadPreference(screenReader),
            ReadPreference(touchGuide), Marshal.PtrToStringUTF8(language)));
    }

    private static bool? ReadPreference(int state) => state >= 0 ? state != 0 : null;

    [LibraryImport("libavalonia_ohos_bridge.so", EntryPoint = "avaoh_present")]
    private static partial void Present(long surface, IntPtr pixels, int width, int height, int rowBytes);

    [LibraryImport("libavalonia_ohos_bridge.so", EntryPoint = "avaoh_report", StringMarshalling = StringMarshalling.Utf8)]
    private static partial void Report(string message);

    [LibraryImport("libavalonia_ohos_bridge.so", EntryPoint = "avaoh_ime_window_id")]
    private static partial int GetInputWindowId();

    [LibraryImport("libavalonia_ohos_bridge.so", EntryPoint = "avaoh_can_pick_folders")]
    private static partial int CanPickFolders();

    [UnmanagedCallersOnly(EntryPoint = "avaoh_paste")]
    public static void Paste()
    {
        if (Host.IsValueCreated)
            Host.Value.PasteToFocusedTextBox();
    }
#else
    public static async Task Main()
    {
        var rendered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var clicked = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        ShowcaseApp.Trace = message =>
        {
            Console.WriteLine(message);
            if (message == "Count: 1")
                clicked.TrySetResult(true);
        };
        var launchRequests = 0;
        var launcher = new OpenHarmonyLauncher((operation, argument) =>
        {
            if (operation != "launcher.uri" || argument != "https://avaloniaui.net/")
                throw new InvalidOperationException("Unexpected launcher request.");
            launchRequests++;
            return Task.FromResult(new OpenHarmonySystemResult(string.Empty, null));
        });
        var host = new OpenHarmonyHost(ConfigureApp,
            (_, pixels, width, height, rowBytes) =>
            {
                if (pixels != IntPtr.Zero && width == 480 && height == 300 && rowBytes == 1920)
                    rendered.TrySetResult(true);
            }, Console.Error.WriteLine, null, launcher, null);
        host.UpdateSurface(1, 480, 300, 1);
        await rendered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        host.Touch(1, 0, TouchPhase.Begin, 60, 85);
        host.Touch(1, 0, TouchPhase.End, 60, 85);
        if (!await clicked.Task.WaitAsync(TimeSpan.FromSeconds(10)))
            throw new InvalidOperationException("Touch did not activate the Avalonia button.");
        var penPressed = new TaskCompletionSource<PointerPointProperties>(TaskCreationOptions.RunContinuationsAsynchronously);
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            TopLevel.GetTopLevel(ShowcaseApp.PopupSelector)!.AddHandler(InputElement.PointerPressedEvent, (_, args) =>
            {
                if (args.Pointer.Type == PointerType.Pen && args.KeyModifiers == KeyModifiers.Shift)
                    penPressed.TrySetResult(args.GetCurrentPoint(null).Properties);
            }, RoutingStrategies.Tunnel, handledEventsToo: true);
        });
        host.Touch(1, 7, TouchPhase.Begin, 60, 85, true, (int)RawInputModifiers.Shift, 0.42, -17, 29);
        host.Touch(1, 7, TouchPhase.End, 60, 85, true, (int)RawInputModifiers.Shift, 0, -17, 29);
        var tip = await penPressed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        if (tip.Pressure != 0.42f || tip.XTilt != -17 || tip.YTilt != 29)
            throw new InvalidOperationException("The pen did not retain pressure or tilt through Avalonia hit testing.");
        Console.WriteLine("Avalonia recognized the pen and retained pressure, tilt and the Shift modifier.");
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var comboBox = ShowcaseApp.PopupSelector
                ?? throw new InvalidOperationException("The showcase view did not create its ComboBox.");
            comboBox.IsDropDownOpen = true;
            var root = TopLevel.GetTopLevel(comboBox)
                ?? throw new InvalidOperationException("The ComboBox is not attached to the surface.");
            if (!root.GetVisualDescendants().OfType<OverlayPopupHost>().Any())
                throw new InvalidOperationException("The ComboBox has no in-surface popup host.");
            comboBox.IsDropDownOpen = false;
        });
        var actualLauncher = await Dispatcher.UIThread.InvokeAsync(() =>
            TopLevel.GetTopLevel(ShowcaseApp.PopupSelector)!.Launcher);
        if (!await actualLauncher.LaunchUriAsync(new Uri("https://avaloniaui.net/")) ||
            await actualLauncher.LaunchUriAsync(new Uri("/relative", UriKind.Relative)) ||
            launchRequests != 1)
            throw new InvalidOperationException("The launcher did not handle supported and relative URIs correctly.");
        host.DestroySurface(1);
        Console.WriteLine("An Avalonia surface rendered, received touch, opened an overlay popup, and routed a launcher request.");
    }
#endif
}
