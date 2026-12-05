using System.Runtime.InteropServices;
using Avalonia.OpenHarmony;
using ActionKind = Avalonia.OpenHarmony.OpenHarmonyAccessibilityAction;

sealed partial class AccessibilityProbe
{
    public async Task RunAbiAsync(nint library, bool legacy, bool embedded)
    {
        var nodeId = Marshal.GetDelegateForFunctionPointer<GetIndexedResult>(NativeLibrary.GetExport(library, "GetProbeNodeId"));
        var nodeCount = Marshal.GetDelegateForFunctionPointer<GetResult>(NativeLibrary.GetExport(library, "GetProbeNodeCount"));
        var observed = Marshal.GetDelegateForFunctionPointer<GetResult>(NativeLibrary.GetExport(library, "GetProbeObservations"));
        var events = Marshal.GetDelegateForFunctionPointer<GetIndexedResult>(NativeLibrary.GetExport(library, "GetProbeEventCount"));
        await Start(embedded);
        _host.SetAccessibility(MainSurface, MainGeneration, true);
        await WaitAbi(() => nodeCount() > 1 && nodeId(0) > 1 && nodeId(3) > 1, "A real host publishes to the native ABI");
        var invokeId = 0;
        var scrollId = 0;
        await OnDispatcher(() =>
        {
            var flags = observed();
            var version = legacy ? 1 : 2;
            Check((flags & 3) == version && (flags & (1 << 2)) != 0, "The ABI supplies the selected layout and interoperable button metadata");
            invokeId = nodeId(0);
            scrollId = nodeId(3);
            if (!legacy)
                Check((flags & TestFlags.BaseMetadata) == TestFlags.BaseMetadata && events((int)AbiEvent.PageOpened) == 1,
                    "The extended ABI encodes UTF-8, edit state, range, password redaction, and page-open");
        });

        _host.InvokeAccessibility(MainSurface, MainGeneration, invokeId);
        await WaitAbi(() => ProbeApp.Invocations == 1 && (legacy || events((int)AbiEvent.Clicked) == 1),
            "A published button ID reaches the real control and produces an extended click event");
        _host.InvokeAccessibility(MainSurface, MainGeneration, scrollId, ActionKind.ScrollForward);
        await WaitAbi(() => (observed() & TestFlags.ScrolledPixels) != 0 && (legacy || events((int)AbiEvent.Scrolled) > 0),
            "The native snapshot receives a changed physical offset and scrolling event");
        if (!legacy)
        {
            var editor = 0;
            var item = 0;
            await OnDispatcher(() =>
            {
                editor = nodeId(2);
                item = nodeId(1);
                Check(editor > 1 && item > 1, "Editable and selectable controls have native IDs");
            });
            _host.InvokeAccessibility(MainSurface, MainGeneration, editor,
                new OpenHarmonyAccessibilityActionRequest(ActionKind.SelectText, Start: 1, End: 3));
            await WaitAbi(() => (observed() & TestFlags.SelectionUtf16) != 0 && events((int)AbiEvent.TextUpdated) > 0,
                "UTF-16 selection is published with a text-update event");
            _host.InvokeAccessibility(MainSurface, MainGeneration, item);
            await WaitAbi(() => (observed() & TestFlags.SelectionFlag) != 0 && events((int)AbiEvent.Selected) == 1,
                "A selected flag is published with its event and item ID");
            var contentEvents = 0;
            await OnDispatcher(() =>
            {
                contentEvents = events((int)AbiEvent.PageContent);
                ProbeApp.Range.Value = 64;
                ProbeApp.LiveStatus.Text = "Ready 中 🎧";
            });
            await WaitAbi(() => (observed() & TestFlags.ChangedSemantics) == TestFlags.ChangedSemantics &&
                events((int)AbiEvent.Announcement) == 1 && events((int)AbiEvent.PageContent) > contentEvents,
                "The range update and UTF-8 announcement pass through production ABI");
            _host.UpdateSurface(MainSurface, 1240, 1000, Scaling);
            await WaitAbi(() => events((int)AbiEvent.PageState) > 0, "Surface changes publish a page state event");
        }

        await OnDispatcher(() => ProbeApp.InvokeButton.IsVisible = false);
        await WaitAbi(() => nodeId(0) == 0, "Removing the button retires its ID from the snapshot");
        _host.InvokeAccessibility(MainSurface, MainGeneration, invokeId);
        await OnDispatcher(() => Check(ProbeApp.Invocations == 1 && (legacy || events((int)AbiEvent.Clicked) == 1),
            "A retired ID cannot invoke or emit further events"));
        _host.SetAccessibility(MainSurface, MainGeneration, false);
        await WaitAbi(() => nodeCount() == 0, "Disabling clears the production ABI snapshot");
        await OnDispatcher(() => Check((observed() & TestFlags.PasswordLeaked) == 0, "No native string or announcement exposed the password"));
        Check(_errors.IsEmpty, string.Join(Environment.NewLine, _errors));
        Console.WriteLine(legacy ? "PASS legacy accessibility ABI" : "PASS extended accessibility ABI and events");
    }

    private static async Task WaitAbi(Func<bool> matches, string description)
    {
        // The synchronous native snapshot and event callbacks and their observations share the UI dispatcher.
        for (var attempt = 0; attempt < 240; attempt++)
        {
            var matched = false;
            await OnDispatcher(() => matched = matches());
            if (matched) return;
            await Task.Delay(25);
        }
        throw new InvalidOperationException(description);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GetResult();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GetIndexedResult(int kind);

    private enum AbiEvent { PageOpened, Clicked, Selected, TextUpdated, Scrolled, PageContent, PageState, Announcement }

    private static class TestFlags
    {
        public const int BaseMetadata = 1 << 3 | 1 << 4 | 1 << 6 | 1 << 8;
        public const int SelectionUtf16 = 1 << 5;
        public const int SelectionFlag = 1 << 7;
        public const int PasswordLeaked = 1 << 9;
        public const int ChangedSemantics = 1 << 10 | 1 << 11;
        public const int ScrolledPixels = 1 << 12;
    }
}
