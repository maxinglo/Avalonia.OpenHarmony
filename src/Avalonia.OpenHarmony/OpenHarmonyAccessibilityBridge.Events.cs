using Avalonia.Automation;

namespace Avalonia.OpenHarmony;

internal static partial class OpenHarmonyAccessibilityBridge
{
    private enum EventType
    {
        Clicked = 0x00000001,
        LongClicked = 0x00000002,
        Selected = 0x00000004,
        TextUpdated = 0x00000010,
        PageStateUpdated = 0x00000020,
        PageContentUpdated = 0x00000800,
        Scrolled = 0x00001000,
        Announce = 0x10000000,
        PageOpened = 0x20000000
    }

    internal sealed class Publisher(long surface, long registration)
    {
        private Dictionary<int, OpenHarmonyAccessibilityNode> _previous = new();
        private bool _extended;

        public void PublishSnapshot(OpenHarmonyAccessibilitySnapshot snapshot)
        {
            _extended = Publish(snapshot);
            var next = snapshot.Nodes.ToDictionary(node => node.Id);
            var previous = _previous;
            _previous = next;
            if (!_extended || next.Count == 0)
                return;
            if (previous.Count == 0)
            {
                Send(1, EventType.PageOpened);
                return;
            }

            var contentChanged = !previous.Keys.SequenceEqual(next.Keys);
            foreach (var pair in next)
            {
                var node = pair.Value;
                if (!previous.TryGetValue(pair.Key, out var old))
                    continue;
                var metadata = node.Metadata;
                var prior = old.Metadata;
                var isPassword = HasFlag(metadata, OpenHarmonyAccessibilityMetadataFlags.Password);
                var textChanged = node.Name != old.Name || metadata.Text != prior.Text;

                if (node.Id == 1 && node.Bounds != old.Bounds)
                    Send(node.Id, EventType.PageStateUpdated);
                if (HasFlag(metadata, OpenHarmonyAccessibilityMetadataFlags.Selected) &&
                    !HasFlag(prior, OpenHarmonyAccessibilityMetadataFlags.Selected))
                    Send(node.Id, EventType.Selected);
                if (node.State.HasFlag(OpenHarmonyAccessibilityState.Scrollable) &&
                    (node.ScrollOffset != old.ScrollOffset || metadata.FirstItemIndex != prior.FirstItemIndex ||
                     metadata.LastItemIndex != prior.LastItemIndex))
                    Send(node.Id, EventType.Scrolled);
                if (!isPassword && (textChanged || metadata.SelectionStart != prior.SelectionStart ||
                    metadata.SelectionEnd != prior.SelectionEnd || metadata.Caret != prior.Caret))
                    Send(node.Id, EventType.TextUpdated);
                if (textChanged && !isPassword && metadata.LiveSetting != AutomationLiveSetting.Off)
                    Announce(node.Id, metadata.Text ?? node.Name);

                const OpenHarmonyAccessibilityState structuralState = OpenHarmonyAccessibilityState.Enabled |
                    OpenHarmonyAccessibilityState.Focusable | OpenHarmonyAccessibilityState.Invokable |
                    OpenHarmonyAccessibilityState.InputFocused;
                contentChanged |= node.ParentId != old.ParentId || node.Role != old.Role ||
                    ((node.State ^ old.State) & structuralState) != 0 || metadata.Flags != prior.Flags ||
                    metadata.Actions != prior.Actions || metadata.Description != prior.Description ||
                    metadata.Hint != prior.Hint || metadata.Range != prior.Range || metadata.ItemCount != prior.ItemCount;
            }
            if (contentChanged)
                Send(1, EventType.PageContentUpdated);
        }

        public void ActionCompleted(int id, OpenHarmonyAccessibilityAction action)
        {
            if (!_previous.ContainsKey(id))
                return;
            if (action == OpenHarmonyAccessibilityAction.Invoke)
                Send(id, EventType.Clicked);
            else if (action == OpenHarmonyAccessibilityAction.LongClick)
                Send(id, EventType.LongClicked);
        }

        private void Announce(int id, string text)
        {
            if (!string.IsNullOrWhiteSpace(text))
                Send(id, EventType.Announce, text);
        }

        private void Send(int id, EventType type, string? text = null)
        {
            if (_extended)
                SendEvent(surface, registration, id, type, text);
        }

        private static bool HasFlag(OpenHarmonyAccessibilityMetadata metadata, OpenHarmonyAccessibilityMetadataFlags flag) =>
            (metadata.Flags & flag) != 0;
    }
}
