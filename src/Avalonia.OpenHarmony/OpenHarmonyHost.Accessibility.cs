namespace Avalonia.OpenHarmony;

public sealed partial class OpenHarmonyHost
{
    private readonly Dictionary<long, AccessibilityRegistration> _accessibility = new();

    /// <summary>Starts or stops publishing semantics for one registration of a hosted surface.</summary>
    public void SetAccessibility(long surface, long registration, bool enabled,
        Action<OpenHarmonyAccessibilitySnapshot>? publish = null) => Post(() =>
    {
        if (surface <= 0 || registration <= 0)
            return;
        _accessibility.TryGetValue(surface, out var previous);
        if (!enabled)
        {
            if (previous?.Generation == registration)
            {
                previous.Tree?.Dispose();
                previous.Tree = null;
                previous.Enabled = false;
            }
            return;
        }
        if (previous?.Generation >= registration || FindHostedSurface(surface) is null)
            return;

        previous?.Tree?.Dispose();
        _accessibility[surface] = new(registration, publish);
        RefreshAccessibility(surface);
    });

    /// <summary>Invokes an enabled semantic node on the Avalonia UI dispatcher.</summary>
    public void InvokeAccessibility(long surface, long registration, int id) =>
        InvokeAccessibility(surface, registration, id, OpenHarmonyAccessibilityAction.Invoke);

    /// <summary>Performs a supported action on an enabled semantic node on the Avalonia UI dispatcher.</summary>
    public void InvokeAccessibility(long surface, long registration, int id, OpenHarmonyAccessibilityAction action) =>
        InvokeAccessibility(surface, registration, id, new OpenHarmonyAccessibilityActionRequest(action));

    /// <summary>Performs an accessibility action with arguments copied from the requesting service.</summary>
    public void InvokeAccessibility(long surface, long registration, int id, OpenHarmonyAccessibilityActionRequest request) => Post(() =>
    {
        if (_applicationForeground && (_stageRoute is not null || _windowVisible) &&
            FindInputSurface(surface) is not null && _accessibility.TryGetValue(surface, out var state) &&
            state.Generation == registration)
            state.Tree?.Invoke(id, request);
    });

    private void RefreshAccessibility(long surface)
    {
        if (!_accessibility.TryGetValue(surface, out var state) || !state.Enabled || state.Tree is not null ||
            FindHostedSurface(surface)?.ControlRoot is not { } root)
            return;
        var native = state.Publish is null ? new OpenHarmonyAccessibilityBridge.Publisher(surface, state.Generation) : null;
        Action<int, OpenHarmonyAccessibilityAction>? actionCompleted = native is null ? null : native.ActionCompleted;
        state.Tree = new(root, surface, state.Generation, state.Publish ?? native!.PublishSnapshot,
            _reportError, actionCompleted, state.AllocateId);
    }

    private void SuspendAccessibility(long surface)
    {
        if (_accessibility.TryGetValue(surface, out var state))
        {
            state.Tree?.Dispose();
            state.Tree = null;
        }
    }

    private void InvalidateAccessibilitySemantics()
    {
        foreach (var registration in _accessibility.Values)
            registration.Tree?.Invalidate();
    }

    private void CloseAccessibility(long surface)
    {
        if (_accessibility.Remove(surface, out var registration))
            registration.Tree?.Dispose();
    }

    private sealed class AccessibilityRegistration(long generation, Action<OpenHarmonyAccessibilitySnapshot>? publish)
    {
        private int _lastId = 1;

        public long Generation { get; } = generation;
        public Action<OpenHarmonyAccessibilitySnapshot>? Publish { get; } = publish;
        public bool Enabled { get; set; } = true;
        public OpenHarmonyAccessibilityTree? Tree { get; set; }

        public int AllocateId() => checked(++_lastId);
    }
}
