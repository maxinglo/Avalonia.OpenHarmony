using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.OpenHarmony;
using Avalonia.Themes.Simple;
using Avalonia.Threading;
using static Avalonia.OpenHarmony.OpenHarmonyAccessibilityState;

const string clipboardOption = "--clipboard-mock=";
const string accessibilityOption = "--abi-mock=";
var clipboardPath = args.SingleOrDefault(arg => arg.StartsWith(clipboardOption, StringComparison.Ordinal));
var accessibilityPath = args.SingleOrDefault(arg => arg.StartsWith(accessibilityOption, StringComparison.Ordinal));
nint clipboardLibrary = clipboardPath is null ? 0 : NativeLibrary.Load(Path.GetFullPath(clipboardPath[clipboardOption.Length..]));
nint accessibilityLibrary = accessibilityPath is null ? 0 : NativeLibrary.Load(Path.GetFullPath(accessibilityPath[accessibilityOption.Length..]));
if (clipboardLibrary != 0 || accessibilityLibrary != 0)
{
    NativeLibrary.SetDllImportResolver(typeof(OpenHarmonyHost).Assembly, (name, _, _) => name switch
    {
        "libpasteboard.so" or "libudmf.so" => clipboardLibrary,
        "libavalonia_ohos_bridge.so" => accessibilityLibrary,
        _ => 0
    });
}
var probe = new AccessibilityProbe(clipboardLibrary != 0);
var embedded = args.Contains("--embedded", StringComparer.Ordinal);
if (accessibilityLibrary != 0)
    await probe.RunAbiAsync(accessibilityLibrary, args.Contains("--legacy-abi", StringComparer.Ordinal), embedded);
else
    await probe.RunAsync(embedded);

sealed partial class AccessibilityProbe(bool clipboardMockLoaded)
{
    private const long MainSurface = 101;
    private const long ChildSurface = 202;
    private const long Replacement = 303;
    private const long MainGeneration = 701;
    private const long ChildGeneration = 702;
    private const long ReplacementGeneration = 703;
    private const double Scaling = 1.5;
    private readonly bool _clipboardMockLoaded = clipboardMockLoaded;
    private readonly ConcurrentDictionary<long, OpenHarmonyAccessibilitySnapshot> _snapshots = new();
    private readonly ConcurrentDictionary<long, byte> _frames = new();
    private readonly ConcurrentQueue<(int Id, string Operation)> _requests = new();
    private readonly ConcurrentQueue<string> _errors = new();
    private OpenHarmonyHost _host = null!;

    public async Task RunAsync(bool embedded)
    {
        await Start(embedded);
        await VerifyPreferences();
        _host.SetAccessibility(MainSurface, MainGeneration, true, Publish);
        await WaitFor(() => Find(MainSurface, "Invoke probe") is not null, "Main snapshot is available");

        await VerifyInvokeAndRefresh();
        await VerifyRecycledPeer();
        await VerifyScroll();
        await VerifyProviderMetadataAndActions();
        if (!embedded)
            await VerifyModalityAndSurfaceReplacement();
        await VerifyRegistrationLifecycle();
        Check(_errors.IsEmpty, string.Join(Environment.NewLine, _errors));
        Console.WriteLine(embedded ? "PASS embedded accessibility" : "PASS windowed accessibility");
    }

    private async Task Start(bool embedded)
    {
        _host = new OpenHarmonyHost(() =>
        {
            var builder = AppBuilder.Configure<ProbeApp>();
            return embedded ? builder : builder.With(new OpenHarmonyWindowOptions { Request = RecordWindowRequest });
        }, (surface, _, _, _, _) => _frames[surface] = 0, _errors.Enqueue);
        await _host.Ready.WaitAsync(TimeSpan.FromSeconds(10));
        _host.UpdateSurface(MainSurface, 1200, 1000, Scaling);
        await WaitFor(() => _frames.ContainsKey(MainSurface), "Main surface presented a frame");
        await OnDispatcher(() => Check((TopLevel.GetTopLevel(ProbeApp.Main) is Window) != embedded,
            "Controls are hosted under the selected root"));
    }

    private async Task VerifyInvokeAndRefresh()
    {
        var original = Node(MainSurface, "Invoke probe");
        Check(original.Role == "Button" && original.Bounds.Width > 0 && original.Bounds.Height > 0 &&
            Has(original, Enabled | Invokable), "A real button publishes role, geometry, and invoke capability");
        Invoke(MainSurface, MainGeneration + 1, original);
        await OnDispatcher(() => Check(ProbeApp.Invocations == 0, "A stale generation cannot invoke"));
        _host.SetLifecycle(OpenHarmonyLifecycleEvent.ApplicationBackground);
        Invoke(MainSurface, MainGeneration, original);
        await OnDispatcher(() => Check(ProbeApp.Invocations == 0, "A background surface cannot invoke"));
        _host.SetLifecycle(OpenHarmonyLifecycleEvent.ApplicationForeground);
        Invoke(MainSurface, MainGeneration, original);
        await WaitFor(() => ProbeApp.Invocations == 1, "Legacy invoke reaches the real control");

        await OnDispatcher(() => AutomationProperties.SetName(ProbeApp.InvokeButton, "Renamed button"));
        await WaitFor(() => Find(MainSurface, "Renamed button")?.Id == original.Id,
            "An automation name update preserves node identity");
        await OnDispatcher(() => ProbeApp.InvokeButton.IsEnabled = false);
        await WaitFor(() => !Has(Node(MainSurface, "Renamed button"), Enabled), "Disabled state is republished");
        Invoke(MainSurface, MainGeneration, original);
        await OnDispatcher(() => Check(ProbeApp.Invocations == 1, "A disabled control cannot be invoked"));
    }

    private async Task VerifyScroll()
    {
        var vertical = Node(MainSurface, "Vertical scroll");
        var horizontal = Node(MainSurface, "Horizontal scroll");
        Check(Has(vertical, Scrollable | ScrollForward) && !Has(vertical, ScrollBackward) && vertical.ScrollOffset == 0,
            "Vertical scrolling starts at the leading edge");
        Check(Has(horizontal, Scrollable | ScrollForward), "Horizontal-only scrolling exposes forward paging");
        Check(!Has(Node(MainSurface, "Content fits"), Scrollable), "Content fitting in its viewport cannot scroll");

        Scroll(MainSurface, MainGeneration, vertical, forward: true);
        await WaitFor(() => Find(MainSurface, "Vertical scroll") is { ScrollOffset: > 0 } position &&
            position.Id == vertical.Id && Has(position, ScrollBackward), "Vertical paging republishes the same node");
        await OnDispatcher(() =>
        {
            Check(Near(ProbeApp.Vertical.Offset.Y, ProbeApp.Vertical.Viewport.Height), "Forward advances one viewport");
            Check(Near(Node(MainSurface, "Vertical scroll").ScrollOffset, ProbeApp.Vertical.Offset.Y * Scaling),
                "The offset uses physical pixels");
        });
        Scroll(MainSurface, MainGeneration, vertical, forward: false);
        await WaitFor(() => Node(MainSurface, "Vertical scroll").ScrollOffset == 0, "Backward returns to the leading edge");

        Scroll(MainSurface, MainGeneration, horizontal, forward: true);
        await WaitFor(() => Node(MainSurface, "Horizontal scroll").ScrollOffset > 0,
            "Forward falls back to a horizontal-only viewport");
        await OnDispatcher(() => Check(Near(ProbeApp.Horizontal.Offset.X, ProbeApp.Horizontal.Viewport.Width) &&
            ProbeApp.Horizontal.Offset.Y == 0, "Horizontal forwarding leaves the Y offset alone"));
        await OnDispatcher(() =>
        {
            var end = ProbeApp.Vertical.Extent.Height - ProbeApp.Vertical.Viewport.Height;
            ProbeApp.Vertical.Offset = new Vector(0, end);
        });
        await WaitFor(() => Node(MainSurface, "Vertical scroll") is var position &&
            Has(position, ScrollBackward) && !Has(position, ScrollForward), "The trailing edge exposes only backward");
        await OnDispatcher(() => ProbeApp.Vertical.Offset = default);
        await WaitFor(() => Node(MainSurface, "Vertical scroll").ScrollOffset == 0, "External scroll changes republish state");
    }

    private async Task VerifyRecycledPeer()
    {
        var old = Node(MainSurface, "Recycled control");
        await OnDispatcher(() => ProbeApp.RecycledContainer.DataContext = new object());
        await WaitFor(() => Find(MainSurface, "Recycled control") is { } current && current.Id != old.Id,
            "Reusing a visual under a new data context retires the previous semantic ID");
        Invoke(MainSurface, MainGeneration, old);
        await OnDispatcher(() => Check(ProbeApp.RecycledInvocations == 0, "An action for the previous item cannot invoke the recycled control"));
        Invoke(MainSurface, MainGeneration, Node(MainSurface, "Recycled control"));
        await WaitFor(() => ProbeApp.RecycledInvocations == 1, "The updated item receives actions through its new ID");
    }

    private async Task VerifyModalityAndSurfaceReplacement()
    {
        Task<int>? dismissed = null;
        await OnDispatcher(() =>
        {
            var dialog = new Window { Width = 360, Height = 260 };
            var close = new Button { Content = "Close test dialog" };
            close.Click += (_, _) => dialog.Close(73);
            dialog.Content = new StackPanel { Children = { ProbeApp.CreateVertical("Child scroll"), close } };
            dismissed = dialog.ShowDialog<int>((Window)TopLevel.GetTopLevel(ProbeApp.Main)!);
        });
        await WaitFor(() => _requests.Any(request => request.Operation == "show"), "Modal window requested a native surface");
        var childId = _requests.First(request => request.Operation == "show").Id;
        _host.ReportChildFrame(childId, 73, 0, new PixelRect(920, 405, 540, 390));
        _host.UpdateChildSurface(childId, ChildSurface, 540, 390, Scaling);
        _host.ReportChildEvent(childId, OpenHarmonyChildWindowEvent.Shown);
        _host.ReportChildEvent(childId, OpenHarmonyChildWindowEvent.Focused);
        await WaitFor(() => _frames.ContainsKey(ChildSurface), "Modal child presented its own frame");
        _host.SetAccessibility(ChildSurface, ChildGeneration, true, Publish);
        await WaitFor(() => Find(ChildSurface, "Child scroll") is not null, "Modal child exposes its own semantics");
        Check(Find(MainSurface, "Child scroll") is null && Find(ChildSurface, "Vertical scroll") is null,
            "The owner and modal child have separate trees");

        var main = Node(MainSurface, "Vertical scroll");
        var child = Node(ChildSurface, "Child scroll");
        Check(child.Bounds.X >= 0 && child.Bounds.Y >= 0 && child.Bounds.Right <= 540 && child.Bounds.Bottom <= 390,
            "A moved child publishes physical bounds local to its own surface");
        Scroll(MainSurface, MainGeneration, main, forward: true);
        Scroll(ChildSurface, ChildGeneration, child, forward: true);
        await WaitFor(() => Node(ChildSurface, "Child scroll").ScrollOffset > 0, "Modal child accepts actions");
        await OnDispatcher(() => Check(ProbeApp.Vertical.Offset == default, "Modal owner rejects actions"));

        _host.CloseChildSurface(childId, ChildSurface);
        _host.UpdateChildSurface(childId, Replacement, 540, 390, Scaling);
        _host.SetAccessibility(Replacement, ReplacementGeneration, true, Publish);
        await WaitFor(() => Find(Replacement, "Child scroll") is { ScrollOffset: > 0 }, "Replacement surface exposes the existing child");
        var replacement = Node(Replacement, "Child scroll");
        Scroll(ChildSurface, ChildGeneration, child, forward: false);
        Scroll(Replacement, ChildGeneration, replacement, forward: false);
        await OnDispatcher(() => Check(Node(Replacement, "Child scroll").ScrollOffset == replacement.ScrollOffset,
            "Retired surface and stale generation cannot change the replacement"));
        Scroll(Replacement, ReplacementGeneration, replacement, forward: false);
        await WaitFor(() => Node(Replacement, "Child scroll").ScrollOffset == 0, "Replacement accepts its own generation");
        Invoke(Replacement, ReplacementGeneration, Node(Replacement, "Close test dialog"));
        await WaitFor(() => _requests.Contains((childId, "close")), "Accessibility requests modal closure");
        _host.ReportChildEvent(childId, OpenHarmonyChildWindowEvent.Destroyed);
        Check(await dismissed!.WaitAsync(TimeSpan.FromSeconds(8)) == 73, "Modal closure returns the correct result");

        Scroll(MainSurface, MainGeneration, main, forward: true);
        await WaitFor(() => Node(MainSurface, "Vertical scroll").ScrollOffset > 0, "Owner actions resume after modal closure");
    }

    private async Task VerifyRegistrationLifecycle()
    {
        _host.SetAccessibility(MainSurface, MainGeneration, false);
        await WaitFor(() => _snapshots[MainSurface].Nodes.Count == 0, "Disabled registration clears its tree");
        _host.SetAccessibility(MainSurface, MainGeneration, true, Publish);
        await OnDispatcher(() => Check(_snapshots[MainSurface].Nodes.Count == 0, "A retired generation cannot reopen"));
        _host.SetAccessibility(MainSurface, MainGeneration + 1, true, Publish);
        await WaitFor(() => _snapshots[MainSurface].Registration == MainGeneration + 1 && _snapshots[MainSurface].Nodes.Count > 0,
            "A fresh registration republishes a previously disabled surface");
        _host.SetAccessibility(MainSurface, MainGeneration, false);
        await OnDispatcher(() => Check(_snapshots[MainSurface].Nodes.Count > 0, "A late disable does not clear a fresh registration"));
        _host.SetAccessibility(MainSurface, MainGeneration + 1, false);
        await WaitFor(() => _snapshots[MainSurface].Nodes.Count == 0, "The second registration removes its snapshot on exit");
    }

    private Task<OpenHarmonySystemResult> RecordWindowRequest(string type, string body)
    {
        Check(type == "window.child", $"Unexpected request: {type}");
        using var request = JsonDocument.Parse(body);
        _requests.Enqueue((request.RootElement.GetProperty("id").GetInt32(),
            request.RootElement.GetProperty("operation").GetString()!));
        return Task.FromResult(new OpenHarmonySystemResult(string.Empty, null));
    }

    private void Publish(OpenHarmonyAccessibilitySnapshot snapshot) => _snapshots[snapshot.Surface] = snapshot;

    private OpenHarmonyAccessibilityNode? Find(long surface, string name) =>
        _snapshots.TryGetValue(surface, out var snapshot) &&
        snapshot.Nodes.FirstOrDefault(node => node.Name == name) is { Id: > 0 } node ? node : null;

    private OpenHarmonyAccessibilityNode Node(long surface, string name) =>
        Find(surface, name) ?? throw new InvalidOperationException($"No node named '{name}' on surface {surface}.");

    private void Invoke(long surface, long generation, OpenHarmonyAccessibilityNode node) =>
        _host.InvokeAccessibility(surface, generation, node.Id);

    private void Scroll(long surface, long generation, OpenHarmonyAccessibilityNode node, bool forward) =>
        _host.InvokeAccessibility(surface, generation, node.Id, forward
            ? OpenHarmonyAccessibilityAction.ScrollForward : OpenHarmonyAccessibilityAction.ScrollBackward);

    private static bool Has(OpenHarmonyAccessibilityNode node, OpenHarmonyAccessibilityState flags) =>
        (node.State & flags) == flags;

    private static bool Near(double actual, double expected) => Math.Abs(actual - expected) < 0.75;

    private static Task OnDispatcher(Action action) => Dispatcher.UIThread.InvokeAsync(action, DispatcherPriority.Background).GetTask();

    private static async Task WaitFor(Func<bool> condition, string description)
    {
        for (var attempt = 0; attempt < 240 && !condition(); attempt++)
            await Task.Delay(25);
        Check(condition(), description);
    }

    private static void Check(bool condition, string description)
    {
        if (!condition)
            throw new InvalidOperationException(description);
    }

}

sealed partial class ProbeApp : Application
{
    public static Control Main { get; private set; } = null!;
    public static ScrollViewer Vertical { get; private set; } = null!;
    public static ScrollViewer Horizontal { get; private set; } = null!;
    public static Button InvokeButton { get; private set; } = null!;
    public static StackPanel RecycledContainer { get; private set; } = null!;
    private static int _invocations;
    private static int _recycledInvocations;
    public static int Invocations => Volatile.Read(ref _invocations);
    public static int RecycledInvocations => Volatile.Read(ref _recycledInvocations);

    public override void Initialize() => Styles.Add(new SimpleTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        Vertical = CreateVertical("Vertical scroll");
        Horizontal = new ScrollViewer
        {
            Width = 240, Height = 70,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new TextBlock { Text = "Horizontal content", Width = 900, Height = 26 }
        };
        AutomationProperties.SetName(Horizontal, "Horizontal scroll");
        var fits = new ScrollViewer { Height = 35, Content = new TextBlock { Text = "Fits" } };
        AutomationProperties.SetName(fits, "Content fits");
        InvokeButton = new Button { Content = "Invoke probe" };
        InvokeButton.Click += (_, _) => Interlocked.Increment(ref _invocations);
        var recycledButton = new Button { Content = "Recycled control" };
        recycledButton.Click += (_, _) => Interlocked.Increment(ref _recycledInvocations);
        RecycledContainer = new StackPanel { DataContext = new object(), Children = { recycledButton } };
        var panel = new StackPanel { Spacing = 6 };
        panel.Children.AddRange([InvokeButton, Vertical, Horizontal, fits, RecycledContainer]);
        var providers = CreateProviderControls();
        var layout = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), Margin = new Thickness(10) };
        Grid.SetColumn(providers, 1);
        layout.Children.AddRange([panel, providers]);
        Main = layout;
        if (ApplicationLifetime is ISingleViewApplicationLifetime lifetime)
            lifetime.MainView = Main;
        else
            throw new InvalidOperationException("The probe requires the OpenHarmony single-view lifetime.");
        base.OnFrameworkInitializationCompleted();
    }

    public static ScrollViewer CreateVertical(string name)
    {
        var scroll = new ScrollViewer
        {
            Width = 240, Height = 118,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new TextBlock { Text = "Vertical content", Width = 120, Height = 900 }
        };
        AutomationProperties.SetName(scroll, name);
        return scroll;
    }
}
