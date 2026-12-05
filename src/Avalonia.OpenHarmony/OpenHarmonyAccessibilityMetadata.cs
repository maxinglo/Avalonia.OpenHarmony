using Avalonia.Automation;

namespace Avalonia.OpenHarmony;

[Flags]
public enum OpenHarmonyAccessibilityMetadataFlags : uint
{
    Checkable = 1 << 0,
    Checked = 1 << 1,
    Selected = 1 << 2,
    Editable = 1 << 3,
    Password = 1 << 4,
    IsHint = 1 << 5,
    Heading = 1 << 6,
    MultipleSelection = 1 << 7,
    Expanded = 1 << 8,
    Collapsed = 1 << 9,
    Indeterminate = 1 << 10,
    HasRange = 1 << 11,
    HasBackgroundColor = 1 << 12,
    HitTestInvisible = 1 << 13
}

public readonly record struct OpenHarmonyAccessibilityRange(double Minimum, double Maximum, double Value);

/// <summary>Semantic properties beyond the node's name, role, and bounds.</summary>
public sealed record OpenHarmonyAccessibilityMetadata
{
    public static OpenHarmonyAccessibilityMetadata Empty { get; } = new();

    public string? Text { get; init; }
    public string? Hint { get; init; }
    public string? Description { get; init; }
    public string? Identifier { get; init; }
    public uint Actions { get; init; }
    public OpenHarmonyAccessibilityMetadataFlags Flags { get; init; }
    public OpenHarmonyAccessibilityRange? Range { get; init; }
    public int SelectionStart { get; init; } = -1;
    public int SelectionEnd { get; init; } = -1;
    public int Caret { get; init; } = -1;
    public int ItemIndex { get; init; } = -1;
    public int FirstItemIndex { get; init; } = -1;
    public int LastItemIndex { get; init; } = -1;
    public int ItemCount { get; init; } = -1;
    public int Rows { get; init; } = -1;
    public int Columns { get; init; } = -1;
    public int Row { get; init; } = -1;
    public int Column { get; init; } = -1;
    public int RowSpan { get; init; } = -1;
    public int ColumnSpan { get; init; } = -1;
    public int ZIndex { get; init; }
    public AutomationLiveSetting LiveSetting { get; init; }
    public float Opacity { get; init; } = 1;
    public uint? BackgroundColor { get; init; }
    public float? BlurRadius { get; init; }
}
