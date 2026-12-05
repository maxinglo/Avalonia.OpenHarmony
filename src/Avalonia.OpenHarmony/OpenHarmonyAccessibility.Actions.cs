using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using AccessibilityAction = Avalonia.OpenHarmony.OpenHarmonyAccessibilityAction;
using AccessibilityState = Avalonia.OpenHarmony.OpenHarmonyAccessibilityState;

namespace Avalonia.OpenHarmony;

internal sealed partial class OpenHarmonyAccessibilityTree
{
    private static bool PerformAction(AutomationPeer peer, OpenHarmonyAccessibilityActionRequest request)
    {
        var owner = (peer as ControlAutomationPeer)?.Owner;
        switch (request.Action)
        {
            case AccessibilityAction.Invoke:
                return Activate(peer, owner);
            case AccessibilityAction.LongClick:
                var expand = GetExpandCollapse(peer);
                if (expand is not null && HasSecondaryExpand(peer, owner, expand))
                    return ChangeExpansion(expand);
                if (peer.ShowContextMenu())
                    return true;
                if (FindContextControl(owner, flyoutOnly: true) is { ContextFlyout: { } flyout } target)
                {
                    flyout.ShowAt(target);
                    return true;
                }
                return false;
            case AccessibilityAction.ScrollForward:
            case AccessibilityAction.ScrollBackward:
                return Scroll(peer, request.Action == AccessibilityAction.ScrollForward);
            case AccessibilityAction.SetText:
                if (request.Text is null || peer.GetProvider<IValueProvider>() is not { IsReadOnly: false } provider)
                    return false;
                provider.SetValue(request.Text);
                return true;
            default:
                return PerformTextAction(owner, request);
        }
    }

    private static PrimaryActivation GetPrimaryActivation(AutomationPeer peer, Control? owner,
        ISelectionItemProvider? selection, IExpandCollapseProvider? expand)
    {
        if (owner is RadioButton && selection is not null)
            return PrimaryActivation.Selection;
        if (peer.GetProvider<IInvokeProvider>() is not null)
            return PrimaryActivation.Invoke;
        if (peer.GetProvider<IToggleProvider>() is not null)
            return PrimaryActivation.Toggle;
        if (selection is not null)
            return PrimaryActivation.Selection;
        if (expand is not null)
            return PrimaryActivation.Expand;
        return owner is TextBox or SelectableTextBlock && peer.IsKeyboardFocusable()
            ? PrimaryActivation.Focus : PrimaryActivation.None;
    }

    private static IExpandCollapseProvider? GetExpandCollapse(AutomationPeer peer) =>
        peer.GetProvider<IExpandCollapseProvider>() is { ExpandCollapseState: not ExpandCollapseState.LeafNode } expand
            ? expand : null;

    private static bool Activate(AutomationPeer peer, Control? owner)
    {
        var selection = peer.GetProvider<ISelectionItemProvider>();
        var expand = GetExpandCollapse(peer);
        switch (GetPrimaryActivation(peer, owner, selection, expand))
        {
            case PrimaryActivation.Invoke:
                peer.GetProvider<IInvokeProvider>()!.Invoke();
                return true;
            case PrimaryActivation.Toggle:
                peer.GetProvider<IToggleProvider>()!.Toggle();
                return true;
            case PrimaryActivation.Selection:
                Select(selection!);
                return true;
            case PrimaryActivation.Expand:
                return ChangeExpansion(expand!);
            case PrimaryActivation.Focus:
                peer.SetFocus();
                return peer.HasKeyboardFocus();
            default:
                return false;
        }
    }

    private static void Select(ISelectionItemProvider selection)
    {
        if (selection.SelectionContainer is not { CanSelectMultiple: true } container)
        {
            selection.Select();
            return;
        }

        if (!selection.IsSelected)
            selection.AddToSelection();
        else if (!container.IsSelectionRequired || container.GetSelection().Count > 1)
            selection.RemoveFromSelection();
    }

    private static bool CanLongClick(AutomationPeer peer, Control? owner, IExpandCollapseProvider? expand)
    {
        return (expand is not null && HasSecondaryExpand(peer, owner, expand)) || FindContextControl(owner) is not null;
    }

    private static Control? FindContextControl(Control? owner, bool flyoutOnly = false)
    {
        for (var control = owner; control is not null; control = control.Parent as Control)
            if (control.ContextFlyout is not null || (!flyoutOnly && control.ContextMenu is not null))
                return control;
        return null;
    }

    private static bool HasSecondaryExpand(AutomationPeer peer, Control? owner, IExpandCollapseProvider expand) =>
        GetPrimaryActivation(peer, owner, peer.GetProvider<ISelectionItemProvider>(), expand) is
            PrimaryActivation.Invoke or PrimaryActivation.Toggle or PrimaryActivation.Selection;

    private static bool ChangeExpansion(IExpandCollapseProvider provider)
    {
        if (provider.ExpandCollapseState == ExpandCollapseState.Collapsed)
            provider.Expand();
        else if (provider.ExpandCollapseState is ExpandCollapseState.Expanded or ExpandCollapseState.PartiallyExpanded)
            provider.Collapse();
        else
            return false;
        return true;
    }

    private static bool Scroll(AutomationPeer peer, bool forward)
    {
        var direction = forward ? AccessibilityState.ScrollForward : AccessibilityState.ScrollBackward;
        if (GetScrollPosition(peer) is { } scroll)
        {
            if ((scroll.Directions & direction) == 0)
                return false;
            var amount = forward ? ScrollAmount.LargeIncrement : ScrollAmount.LargeDecrement;
            scroll.Provider.Scroll(scroll.Vertical ? ScrollAmount.NoAmount : amount,
                scroll.Vertical ? amount : ScrollAmount.NoAmount);
            return true;
        }
        if (GetRangeAdjustment(peer) is not { } adjustment || (RangeDirections(adjustment) & direction) == 0)
            return false;
        var proposed = adjustment.Value + (forward ? adjustment.Step : -adjustment.Step);
        adjustment.Provider.SetValue(Math.Clamp(proposed, adjustment.Minimum, adjustment.Maximum));
        return true;
    }

    private static ScrollPosition? GetScrollPosition(AutomationPeer peer)
    {
        var owner = (peer as ControlAutomationPeer)?.Owner;
        var viewer = owner switch
        {
            ScrollViewer direct => direct,
            ListBox { Scroll: ScrollViewer list } => list,
            ItemsControl items => items.GetTemplateDescendants().OfType<ScrollViewer>().FirstOrDefault(),
            _ => null
        };
        var provider = peer.GetProvider<IScrollProvider>();
        if (provider is not { VerticallyScrollable: true } and not { HorizontallyScrollable: true } &&
            viewer is not null)
            provider = ControlAutomationPeer.CreatePeerForElement(viewer).GetProvider<IScrollProvider>();
        if (provider is null)
            return null;

        var presenter = viewer?.Presenter as ScrollContentPresenter;
        var vertical = provider.VerticallyScrollable && presenter?.CanVerticallyScroll != false;
        if (!vertical && (!provider.HorizontallyScrollable || presenter?.CanHorizontallyScroll == false))
            return null;

        var percent = vertical ? provider.VerticalScrollPercent : provider.HorizontalScrollPercent;
        var directions = percent < 100 ? AccessibilityState.ScrollForward : 0;
        if (percent > 0)
            directions |= AccessibilityState.ScrollBackward;

        double? pixels = null;
        if (viewer is not null && presenter is not null &&
            presenter.Child is not ILogicalScrollable { IsLogicalScrollEnabled: true })
        {
            var maximum = vertical ? viewer.Extent.Height - viewer.Viewport.Height : viewer.Extent.Width - viewer.Viewport.Width;
            var offset = vertical ? viewer.Offset.Y : viewer.Offset.X;
            if (maximum > 0 && double.IsFinite(maximum) && double.IsFinite(offset))
                pixels = Math.Clamp(offset, 0, maximum);
        }
        return new(provider, vertical, pixels, directions);
    }

    private static OpenHarmonyAccessibilityRange? GetRange(IRangeValueProvider? provider)
    {
        if (provider is null)
            return null;
        var minimum = provider.Minimum;
        var maximum = provider.Maximum;
        var value = provider.Value;
        return double.IsFinite(minimum) && double.IsFinite(maximum) && minimum <= maximum && double.IsFinite(value)
            ? new(minimum, maximum, Math.Clamp(value, minimum, maximum)) : null;
    }

    private static RangeAdjustment? GetRangeAdjustment(AutomationPeer peer)
    {
        if (peer.GetProvider<IRangeValueProvider>() is not { IsReadOnly: false } provider ||
            GetRange(provider) is not { } range || range.Minimum == range.Maximum)
            return null;
        var step = provider.SmallChange;
        if (!double.IsFinite(step) || step <= 0)
            step = provider.LargeChange;
        return double.IsFinite(step) && step > 0
            ? new(provider, range.Minimum, range.Maximum, range.Value, step) : null;
    }

    private static AccessibilityState RangeDirections(RangeAdjustment range) =>
        (range.Value < range.Maximum ? AccessibilityState.ScrollForward : 0) |
        (range.Value > range.Minimum ? AccessibilityState.ScrollBackward : 0);

    private static uint TextActions(Control? owner, bool password)
    {
        var clipboard = owner is not null && TopLevel.GetTopLevel(owner)?.Clipboard is not null;
        var actions = 0u;
        if (owner is TextBox text)
        {
            if (clipboard && text.CanPaste && !text.IsReadOnly) actions |= ActionFlag(AccessibilityAction.Paste);
            if (!password)
            {
                actions |= ActionFlag(AccessibilityAction.SelectText) | ActionFlag(AccessibilityAction.SetCursorPosition);
                if (clipboard && text.CanCopy) actions |= ActionFlag(AccessibilityAction.Copy);
                if (clipboard && text.CanCut && !text.IsReadOnly) actions |= ActionFlag(AccessibilityAction.Cut);
            }
        }
        else if (owner is SelectableTextBlock selectable)
        {
            actions |= ActionFlag(AccessibilityAction.SelectText);
            if (clipboard && selectable.CanCopy) actions |= ActionFlag(AccessibilityAction.Copy);
        }
        return actions;
    }

    private static bool PerformTextAction(Control? owner, OpenHarmonyAccessibilityActionRequest request)
    {
        if (owner is SelectableTextBlock selectable)
        {
            if (request.Action == AccessibilityAction.Copy)
            {
                selectable.Copy();
                return false;
            }
            if (request.Action != AccessibilityAction.SelectText ||
                !TryGetSelection(selectable.Text ?? selectable.Inlines?.Text,
                    request, out var anchor, out var caret))
                return false;
            selectable.SetCurrentValue(SelectableTextBlock.SelectionStartProperty, anchor);
            selectable.SetCurrentValue(SelectableTextBlock.SelectionEndProperty, caret);
            return true;
        }
        if (owner is not TextBox text)
            return false;
        if (request.Action == AccessibilityAction.Paste)
        {
            text.Paste();
            // Only the resulting text snapshot confirms an asynchronous clipboard edit.
            return false;
        }
        if (text.PasswordChar != '\0')
            return false;

        switch (request.Action)
        {
            case AccessibilityAction.Copy:
                text.Copy();
                return false;
            case AccessibilityAction.Cut:
                text.Cut();
                return false;
            case AccessibilityAction.SelectText:
                if (!TryGetSelection(text.Text, request, out var anchor, out var caret))
                    return false;
                SetSelection(text, anchor, caret);
                return true;
            case AccessibilityAction.SetCursorPosition:
                if (!IsTextBoundary(text.Text, request.Start))
                    return false;
                SetSelection(text, request.Start, request.Start);
                return true;
            default:
                return false;
        }
    }

    private static bool TryGetSelection(string? text, OpenHarmonyAccessibilityActionRequest request,
        out int anchor, out int caret)
    {
        anchor = request.Forward ? request.Start : request.End;
        caret = request.Forward ? request.End : request.Start;
        return request.Start <= request.End && IsTextBoundary(text, anchor) && IsTextBoundary(text, caret);
    }

    private static bool IsTextBoundary(string? text, int index) =>
        index >= 0 && index <= (text?.Length ?? 0) &&
        (text is null || index == 0 || index == text.Length ||
            !(char.IsHighSurrogate(text[index - 1]) && char.IsLowSurrogate(text[index])));

    private static void SetSelection(TextBox text, int anchor, int caret)
    {
        // Moving the caret collapses Avalonia's selection. Restore the requested anchor afterward.
        text.SetCurrentValue(TextBox.CaretIndexProperty, caret);
        text.SetCurrentValue(TextBox.SelectionStartProperty, anchor);
        text.SetCurrentValue(TextBox.SelectionEndProperty, caret);
    }

    private enum PrimaryActivation { None, Invoke, Toggle, Selection, Expand, Focus }

    private readonly record struct ScrollPosition(IScrollProvider Provider, bool Vertical, double? PixelOffset,
        AccessibilityState Directions);

    private readonly record struct RangeAdjustment(IRangeValueProvider Provider, double Minimum, double Maximum,
        double Value, double Step);
}
