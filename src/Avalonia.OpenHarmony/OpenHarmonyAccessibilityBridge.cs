using System.Runtime.InteropServices;

namespace Avalonia.OpenHarmony;

internal static unsafe partial class OpenHarmonyAccessibilityBridge
{
    private static bool s_supportsExtendedSnapshot = true;

    private static bool Publish(OpenHarmonyAccessibilitySnapshot snapshot)
    {
        var nodes = new NativeNodeV2[snapshot.Nodes.Count];
        try
        {
            for (int index = 0; index < nodes.Length; index++)
            {
                var source = snapshot.Nodes[index];
                ref var extended = ref nodes[index];
                ref var node = ref extended.Legacy;
                node.Id = source.Id;
                node.Parent = source.ParentId;
                node.State = source.State;
                node.Left = source.Bounds.X;
                node.Top = source.Bounds.Y;
                node.Right = source.Bounds.Right;
                node.Bottom = source.Bounds.Bottom;
                node.ScrollOffset = source.ScrollOffset;
                node.Role = CopyText(source.Role);
                node.Name = CopyText(source.Name);

                var metadata = source.Metadata;
                extended.Actions = metadata.Actions;
                extended.Flags = metadata.Flags;
                if (metadata.Range is { } range)
                {
                    extended.Minimum = range.Minimum;
                    extended.Maximum = range.Maximum;
                    extended.Value = range.Value;
                    extended.Flags |= OpenHarmonyAccessibilityMetadataFlags.HasRange;
                }
                extended.SelectionStart = metadata.SelectionStart;
                extended.SelectionEnd = metadata.SelectionEnd;
                extended.Caret = metadata.Caret;
                extended.ItemIndex = metadata.ItemIndex;
                extended.FirstItemIndex = metadata.FirstItemIndex;
                extended.LastItemIndex = metadata.LastItemIndex;
                extended.ItemCount = metadata.ItemCount;
                extended.Rows = metadata.Rows;
                extended.Columns = metadata.Columns;
                extended.Row = metadata.Row;
                extended.Column = metadata.Column;
                extended.RowSpan = metadata.RowSpan;
                extended.ColumnSpan = metadata.ColumnSpan;
                extended.ZIndex = metadata.ZIndex;
                extended.LiveSetting = (int)metadata.LiveSetting;
                extended.Opacity = metadata.Opacity;
                extended.Text = CopyText(metadata.Text);
                extended.Hint = CopyText(metadata.Hint);
                extended.Description = CopyText(metadata.Description);
                extended.Identifier = CopyText(metadata.Identifier, 255);
                if (metadata.BackgroundColor is { } color)
                {
                    extended.BackgroundArgb = color;
                    extended.Flags |= OpenHarmonyAccessibilityMetadataFlags.HasBackgroundColor;
                }
                extended.BlurRadius = metadata.BlurRadius ?? -1;
            }
            if (s_supportsExtendedSnapshot)
            {
                try
                {
                    fixed (NativeNodeV2* pointer = nodes)
                        SubmitV2(snapshot.Surface, snapshot.Registration, pointer, nodes.Length);
                    return true;
                }
                catch (EntryPointNotFoundException)
                {
                    s_supportsExtendedSnapshot = false;
                }
            }

            var legacy = new NativeNode[nodes.Length];
            for (var i = 0; i < nodes.Length; i++)
            {
                legacy[i] = nodes[i].Legacy;
                legacy[i].ScrollOffset = Math.Max(0, legacy[i].ScrollOffset);
            }
            fixed (NativeNode* pointer = legacy)
                Submit(snapshot.Surface, snapshot.Registration, pointer, legacy.Length);
            return false;
        }
        finally
        {
            foreach (var node in nodes)
            {
                Marshal.FreeCoTaskMem(node.Legacy.Role);
                Marshal.FreeCoTaskMem(node.Legacy.Name);
                Marshal.FreeCoTaskMem(node.Text);
                Marshal.FreeCoTaskMem(node.Hint);
                Marshal.FreeCoTaskMem(node.Description);
                Marshal.FreeCoTaskMem(node.Identifier);
            }
        }
    }

    private static nint CopyText(string? text, int maxCharacters = 8_192)
    {
        if (text is null)
            return IntPtr.Zero;
        if (text.Length > maxCharacters)
        {
            if (char.IsHighSurrogate(text[maxCharacters - 1]))
                maxCharacters--;
            text = text[..maxCharacters];
        }
        return Marshal.StringToCoTaskMemUTF8(text);
    }

    [LibraryImport("libavalonia_ohos_bridge.so", EntryPoint = "avaoh_submit_accessibility")]
    private static partial void Submit(long surface, long registration, NativeNode* nodes, int count);

    [LibraryImport("libavalonia_ohos_bridge.so", EntryPoint = "avaoh_submit_accessibility_v2")]
    private static partial void SubmitV2(long surface, long registration, NativeNodeV2* nodes, int count);

    [LibraryImport("libavalonia_ohos_bridge.so", EntryPoint = "avaoh_send_accessibility_event",
        StringMarshalling = StringMarshalling.Utf8)]
    private static partial void SendEvent(long surface, long registration, int node, EventType type,
        string? announcement);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeNode
    {
        public int Id;
        public int Parent;
        public OpenHarmonyAccessibilityState State;
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public int ScrollOffset;
        public nint Role;
        public nint Name;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeNodeV2
    {
        public NativeNode Legacy;
        public uint Actions;
        public OpenHarmonyAccessibilityMetadataFlags Flags;
        public double Minimum, Maximum, Value;
        public int SelectionStart, SelectionEnd, Caret;
        public int ItemIndex, FirstItemIndex, LastItemIndex, ItemCount;
        public int Rows, Columns, Row, Column, RowSpan, ColumnSpan;
        public int ZIndex, LiveSetting;
        public float Opacity;
        public nint Text, Hint, Description, Identifier;
        public uint BackgroundArgb;
        public float BlurRadius;
    }
}
