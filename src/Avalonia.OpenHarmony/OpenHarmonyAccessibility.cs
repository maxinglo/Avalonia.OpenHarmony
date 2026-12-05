using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Avalonia.OpenHarmony;

[Flags]
public enum OpenHarmonyAccessibilityState : uint
{
    Enabled = 1,
    Focusable = 2,
    InputFocused = 4,
    Invokable = 8,
    Scrollable = 16,
    ScrollForward = 32,
    ScrollBackward = 64
}

/// <summary>An action requested by the accessibility service.</summary>
public enum OpenHarmonyAccessibilityAction
{
    Invoke = 0,
    ScrollForward = 1,
    ScrollBackward = 2,
    LongClick = 3,
    Copy = 4,
    Paste = 5,
    Cut = 6,
    SelectText = 7,
    SetText = 8,
    SetCursorPosition = 9
}

/// <summary>An accessibility action with optional UTF-16 text positions and replacement text.</summary>
public readonly record struct OpenHarmonyAccessibilityActionRequest(OpenHarmonyAccessibilityAction Action,
    int Start = -1, int End = -1, bool Forward = true, string? Text = null);

/// <summary>One accessible element with bounds relative to the surface, in physical pixels.</summary>
public readonly record struct OpenHarmonyAccessibilityNode(int Id, int ParentId, string Role, string Name,
    PixelRect Bounds, OpenHarmonyAccessibilityState State)
{
    /// <summary>The primary scroll-axis offset in physical pixels, or -1 if unavailable.</summary>
    public int ScrollOffset { get; init; }

    /// <summary>The additional semantics and actions supported by the element.</summary>
    public OpenHarmonyAccessibilityMetadata Metadata { get; init; } = OpenHarmonyAccessibilityMetadata.Empty;
}

/// <summary>The current semantics of an enabled OpenHarmony surface.</summary>
public readonly record struct OpenHarmonyAccessibilitySnapshot(long Surface, long Registration,
    ReadOnlyCollection<OpenHarmonyAccessibilityNode> Nodes);

internal sealed partial class OpenHarmonyAccessibilityTree : IDisposable
{
    private const int MaximumNodes = 4_096;
    private const int MaximumDepth = 128;
    private readonly TopLevel _root;
    private readonly long _surface;
    private readonly Action<OpenHarmonyAccessibilitySnapshot> _publish;
    private readonly Action<string> _reportError;
    private readonly Action<int, OpenHarmonyAccessibilityAction>? _actionCompleted;
    private readonly Func<int>? _allocateId;
    private readonly ConditionalWeakTable<AutomationPeer, NodeIdentity> _identities = new();
    private Dictionary<int, ActionablePeer> _actionable = new();
    private HashSet<AutomationPeer> _observed = new(ReferenceEqualityComparer.Instance);
    private HashSet<AvaloniaObject> _visualDetails = new(ReferenceEqualityComparer.Instance);
    private OpenHarmonyAccessibilityNode[] _latest = [];
    private int _nextId = 1;
    private bool _queued;
    private bool _disposed;

    public OpenHarmonyAccessibilityTree(TopLevel root, long surface, long registration,
        Action<OpenHarmonyAccessibilitySnapshot> publish, Action<string> reportError,
        Action<int, OpenHarmonyAccessibilityAction>? actionCompleted = null, Func<int>? allocateId = null)
    {
        _root = root;
        _surface = surface;
        Registration = registration;
        _publish = publish;
        _reportError = reportError;
        _actionCompleted = actionCompleted;
        _allocateId = allocateId;
        _root.LayoutUpdated += Invalidate;
        Invalidate(null, EventArgs.Empty);
    }

    public long Registration { get; }

    public void Invoke(int id, OpenHarmonyAccessibilityAction action) =>
        Invoke(id, new OpenHarmonyAccessibilityActionRequest(action));

    public void Invoke(int id, OpenHarmonyAccessibilityActionRequest request)
    {
        if (_disposed || !Enum.IsDefined(request.Action))
            return;
        Refresh();
        if (!_actionable.TryGetValue(id, out var target) ||
            (target.Actions & ActionFlag(request.Action)) == 0 || !target.Peer.IsEnabled() || target.Peer.IsOffscreen())
            return;

        try
        {
            if (PerformAction(target.Peer, request))
                _actionCompleted?.Invoke(id, request.Action);
        }
        catch (ElementNotEnabledException)
        {
            // A control can disable itself while the provider is processing the request.
        }
        catch (Exception error)
        {
            _reportError(error.ToString());
        }
        finally
        {
            Invalidate(null, EventArgs.Empty);
        }
    }

    internal void Invalidate() => Invalidate(null, EventArgs.Empty);

    private void Invalidate(object? sender, EventArgs args)
    {
        if (_disposed || _queued)
            return;
        _queued = true;
        Dispatcher.UIThread.Post(Refresh, DispatcherPriority.Background);
    }

    private void Refresh()
    {
        _queued = false;
        if (_disposed)
            return;

        try
        {
            var root = ControlAutomationPeer.CreatePeerForElement(_root);
            var nodes = new List<OpenHarmonyAccessibilityNode>();
            var actionable = new Dictionary<int, ActionablePeer>();
            var visited = new HashSet<AutomationPeer>(ReferenceEqualityComparer.Instance);
            var selected = new HashSet<AutomationPeer>(ReferenceEqualityComparer.Instance);
            var visualDetails = new HashSet<AvaloniaObject>(ReferenceEqualityComparer.Instance);
            var focused = root.GetProvider<IRootProvider>()?.GetFocus() ?? root.GetProvider<IEmbeddedRootProvider>()?.GetFocus();
            Add(root, 0, 0, new Rect(_root.ClientSize), nodes, actionable, visited, selected, focused, visualDetails);
            _actionable = actionable;
            foreach (var peer in _observed)
                if (!visited.Contains(peer)) Observe(peer, false);
            foreach (var peer in visited)
                if (!_observed.Contains(peer)) Observe(peer, true);
            _observed = visited;
            foreach (var detail in _visualDetails)
                if (!visualDetails.Contains(detail)) detail.PropertyChanged -= Invalidate;
            foreach (var detail in visualDetails)
                if (!_visualDetails.Contains(detail)) detail.PropertyChanged += Invalidate;
            _visualDetails = visualDetails;

            if (!nodes.SequenceEqual(_latest))
            {
                var snapshot = nodes.ToArray();
                _publish(new(_surface, Registration, Array.AsReadOnly(snapshot)));
                _latest = snapshot;
            }
        }
        catch (Exception error)
        {
            _actionable.Clear();
            _reportError(error.ToString());
        }
    }

    private void Add(AutomationPeer peer, int parent, int depth, Rect clip,
        List<OpenHarmonyAccessibilityNode> nodes, Dictionary<int, ActionablePeer> actionable,
        HashSet<AutomationPeer> visited, HashSet<AutomationPeer> selected, AutomationPeer? focused,
        HashSet<AvaloniaObject> visualDetails)
    {
        if (visited.Count >= MaximumNodes || depth >= MaximumDepth || !visited.Add(peer))
            return;
        var isRoot = depth == 0;
        var owner = (peer as ControlAutomationPeer)?.Owner;
        var bounds = isRoot ? clip : GetClippedBounds(peer, owner, clip);
        var pixels = PixelRect.FromRect(bounds, _root.RenderScaling);
        if (pixels.Width > 0 && pixels.Height > 0 && (isRoot || (!peer.IsOffscreen() &&
                     (peer.IsControlElement() || peer.IsContentElement()))))
        {
            int id = isRoot ? 1 : GetNodeId(peer, owner, parent);
            var state = peer.IsEnabled() ? OpenHarmonyAccessibilityState.Enabled : 0;
            if (peer.IsKeyboardFocusable()) state |= OpenHarmonyAccessibilityState.Focusable;
            if (ReferenceEquals(peer, focused) || peer.HasKeyboardFocus()) state |= OpenHarmonyAccessibilityState.InputFocused;
            var scrollOffset = 0;
            var metadata = OpenHarmonyAccessibilityMetadata.Empty;
            var name = "";
            var role = "Stack";
            if (!isRoot)
            {
                if (GetBackground(owner) is AvaloniaObject brush) visualDetails.Add(brush);
                if (owner?.Effect is AvaloniaObject effect) visualDetails.Add(effect);
                metadata = GetMetadata(peer, owner, selected.Contains(peer), ref state, out scrollOffset);
                role = Role(peer.GetAutomationControlType(), owner, peer.GetLandmarkType());
                name = GetName(peer, owner, metadata);
                if (metadata.Actions != 0)
                    actionable.Add(id, new(peer, metadata.Actions));
            }
            nodes.Add(new(id, parent, role, name, pixels, state) { ScrollOffset = scrollOffset, Metadata = metadata });
            parent = id;
        }

        // ArkUI owns hosted native controls. A TextBox reports its text itself, including password privacy.
        if (owner is NativeControlHost or TextBox)
            return;
        if (peer.GetProvider<ISelectionProvider>() is { } selection)
            selected.UnionWith(selection.GetSelection());
        foreach (var child in peer.GetChildren())
            Add(child, parent, depth + 1, clip, nodes, actionable, visited, selected, focused, visualDetails);
    }

    private int GetNodeId(AutomationPeer peer, Control? owner, int parent)
    {
        var identity = _identities.GetValue(peer, _ => new NodeIdentity());
        var context = owner?.DataContext;
        // A virtualizing panel can reuse the same peer for a different item.
        if (identity.Value == 0 || identity.Parent != parent || !ReferenceEquals(identity.DataContext, context))
        {
            identity.Value = _allocateId?.Invoke() ?? checked(++_nextId);
            identity.Parent = parent;
            identity.DataContext = context;
        }
        return identity.Value;
    }

    private Rect GetClippedBounds(AutomationPeer peer, Control? owner, Rect clip)
    {
        var bounds = peer.GetBoundingRectangle();
        if (owner?.GetTransformedBounds() is { } transformed)
            bounds = bounds.Intersect(transformed.Clip);
        if (owner is not null && TopLevel.GetTopLevel(owner) is { } topLevel)
        {
            foreach (var visual in owner.GetSelfAndVisualAncestors())
                if (visual.Clip is { } geometry && visual.TransformToVisual(topLevel) is { } transform)
                    bounds = bounds.Intersect(geometry.Bounds.TransformToAABB(transform));
            if (topLevel != _root && peer.ToScreen(bounds) is { } screen)
                bounds = new(_root.PointToClient(new PixelPoint((int)screen.X, (int)screen.Y)),
                    _root.PointToClient(new PixelPoint((int)screen.Right, (int)screen.Bottom)));
        }
        return bounds.Intersect(clip);
    }

    private void Observe(AutomationPeer peer, bool observe)
    {
        if (observe)
        {
            peer.ChildrenChanged += Invalidate;
            peer.PropertyChanged += Invalidate;
            if (peer is ControlAutomationPeer control) control.Owner.PropertyChanged += OwnerChanged;
            if (peer.GetProvider<IRootProvider>() is { } root) root.FocusChanged += Invalidate;
            else if (peer.GetProvider<IEmbeddedRootProvider>() is { } embedded) embedded.FocusChanged += Invalidate;
        }
        else
        {
            peer.ChildrenChanged -= Invalidate;
            peer.PropertyChanged -= Invalidate;
            if (peer is ControlAutomationPeer control) control.Owner.PropertyChanged -= OwnerChanged;
            if (peer.GetProvider<IRootProvider>() is { } root) root.FocusChanged -= Invalidate;
            else if (peer.GetProvider<IEmbeddedRootProvider>() is { } embedded) embedded.FocusChanged -= Invalidate;
        }
    }

    private void OwnerChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (AffectsAccessibility(args.Property))
            Invalidate(sender, args);
    }

    public void Dispose()
    {
        _disposed = true;
        _root.LayoutUpdated -= Invalidate;
        foreach (var peer in _observed)
            Observe(peer, false);
        _observed.Clear();
        foreach (var detail in _visualDetails)
            detail.PropertyChanged -= Invalidate;
        _visualDetails.Clear();
        _actionable.Clear();
        try
        {
            _publish(new(_surface, Registration, Array.AsReadOnly(Array.Empty<OpenHarmonyAccessibilityNode>())));
        }
        catch (Exception error)
        {
            _reportError(error.ToString());
        }
    }

    private sealed class NodeIdentity
    {
        public int Value;
        public int Parent;
        public object? DataContext;
    }
    private readonly record struct ActionablePeer(AutomationPeer Peer, uint Actions);
}
