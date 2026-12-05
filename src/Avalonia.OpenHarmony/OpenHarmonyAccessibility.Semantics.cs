using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using AccessibilityAction = Avalonia.OpenHarmony.OpenHarmonyAccessibilityAction;
using static Avalonia.OpenHarmony.OpenHarmonyAccessibilityMetadataFlags;

namespace Avalonia.OpenHarmony;

internal sealed partial class OpenHarmonyAccessibilityTree
{
    private static uint ActionFlag(OpenHarmonyAccessibilityAction action) => 1u << (int)action;

    private OpenHarmonyAccessibilityMetadata GetMetadata(AutomationPeer peer, Control? owner, bool selected,
        ref OpenHarmonyAccessibilityState state, out int scrollOffset)
    {
        var flags = (OpenHarmonyAccessibilityMetadataFlags)0;
        var actions = 0u;
        var value = peer.GetProvider<IValueProvider>();
        var range = GetRange(peer.GetProvider<IRangeValueProvider>());
        var selection = peer.GetProvider<ISelectionProvider>();
        var selectionItem = peer.GetProvider<ISelectionItemProvider>();
        var expand = GetExpandCollapse(peer);
        var toggle = peer.GetProvider<IToggleProvider>()?.ToggleState;
        var password = owner is TextBox { PasswordChar: not '\0' };
        var hint = Optional(peer.GetPlaceholderText());
        var contents = password ? null : value?.Value;

        if (owner is SelectableTextBlock selectable)
            contents = selectable.Text ?? selectable.Inlines?.Text;

        if (toggle.HasValue)
            flags |= Checkable | (toggle == ToggleState.On ? Checked : 0) |
                     (toggle == ToggleState.Indeterminate ? Indeterminate : 0);
        if (selected || selectionItem?.IsSelected == true) flags |= Selected;
        if (selection?.CanSelectMultiple == true) flags |= MultipleSelection;
        if (expand is not null)
            flags |= expand.ExpandCollapseState == ExpandCollapseState.Collapsed ? Collapsed : Expanded;
        if (value is { IsReadOnly: false }) flags |= Editable;
        if (password) flags |= Password;
        if (owner is not null && owner.GetSelfAndVisualAncestors().OfType<InputElement>()
            .Any(element => !element.IsHitTestVisible)) flags |= HitTestInvisible;
        if (string.IsNullOrEmpty(contents) && hint is not null && !password) flags |= IsHint;
        if (peer.GetHeadingLevel() > 0 || peer.GetAutomationControlType() is AutomationControlType.Header or
            AutomationControlType.HeaderItem || owner is TableViewColumnHeader ||
            (owner is not null && (AutomationProperties.GetIsColumnHeader(owner) ||
                AutomationProperties.GetIsRowHeader(owner))))
            flags |= Heading;

        scrollOffset = 0;
        if ((state & OpenHarmonyAccessibilityState.Enabled) != 0)
        {
            if (GetPrimaryActivation(peer, owner, selectionItem, expand) != PrimaryActivation.None)
            {
                actions |= ActionFlag(AccessibilityAction.Invoke);
                state |= OpenHarmonyAccessibilityState.Invokable;
            }
            if (CanLongClick(peer, owner, expand))
                actions |= ActionFlag(AccessibilityAction.LongClick);
            if (value is { IsReadOnly: false })
                actions |= ActionFlag(AccessibilityAction.SetText);

            actions |= TextActions(owner, password);
            if (GetScrollPosition(peer) is { } scroll)
            {
                state |= OpenHarmonyAccessibilityState.Scrollable | scroll.Directions;
                scrollOffset = scroll.PixelOffset is double offset
                    ? (int)Math.Clamp(Math.Round(offset * _root.RenderScaling), 0, int.MaxValue)
                    : -1;
            }
            else if (range.HasValue && GetRangeAdjustment(peer) is { } adjustment)
            {
                state |= OpenHarmonyAccessibilityState.Scrollable | RangeDirections(adjustment);
                scrollOffset = -1;
            }

            if ((state & OpenHarmonyAccessibilityState.ScrollForward) != 0)
                actions |= ActionFlag(AccessibilityAction.ScrollForward);
            if ((state & OpenHarmonyAccessibilityState.ScrollBackward) != 0)
                actions |= ActionFlag(AccessibilityAction.ScrollBackward);
        }

        var details = new OpenHarmonyAccessibilityMetadata
        {
            Actions = actions,
            Flags = flags,
            Text = contents,
            Hint = hint,
            Description = password ? Optional(AutomationProperties.GetHelpText(owner!)) :
                GetDescription(peer, owner, hint, flags, expand?.ExpandCollapseState),
            Identifier = Optional(peer.GetAutomationId()),
            Range = range,
            ZIndex = owner?.ZIndex ?? 0,
            Opacity = (float)(owner?.Opacity ?? 1),
            BackgroundColor = GetBackgroundColor(owner),
            BlurRadius = owner?.Effect is IBlurEffect { Radius: >= 0 and <= float.MaxValue } blur ? (float)blur.Radius : null,
            LiveSetting = password ? AutomationLiveSetting.Off : peer.GetLiveSetting()
        };
        if (!password)
        {
            details = owner switch
            {
                TextBox text => details with
                {
                    SelectionStart = Math.Min(text.SelectionStart, text.SelectionEnd),
                    SelectionEnd = Math.Max(text.SelectionStart, text.SelectionEnd),
                    Caret = text.CaretIndex
                },
                SelectableTextBlock text => details with
                {
                    SelectionStart = Math.Min(text.SelectionStart, text.SelectionEnd),
                    SelectionEnd = Math.Max(text.SelectionStart, text.SelectionEnd)
                },
                _ => details
            };
        }

        return owner is null ? details : AddCollectionMetadata(owner, details);
    }

    private static string GetName(AutomationPeer peer, Control? owner, OpenHarmonyAccessibilityMetadata metadata)
    {
        if ((metadata.Flags & Password) != 0 && owner is not null)
            return AutomationProperties.GetName(owner) ?? peer.GetLabeledBy()?.GetName() ?? "";
        // Avalonia derives a TableView row name from its cells, including their IValueProvider values.
        if (owner is TableViewRow row && row.GetVisualDescendants().OfType<TextBox>().Any(text => text.PasswordChar != '\0'))
            return AutomationProperties.GetName(row) ?? peer.GetLabeledBy()?.GetName() ?? "";
        return Optional(peer.GetName()) ?? peer.GetLabeledBy()?.GetName() ?? "";
    }

    private static string? GetDescription(AutomationPeer peer, Control? owner, string? hint,
        OpenHarmonyAccessibilityMetadataFlags flags, ExpandCollapseState? expansion)
    {
        var help = Optional(peer.GetHelpText());
        var status = Optional(peer.GetItemStatus());
        var settings = Application.Current?.PlatformSettings as IOpenHarmonyAccessibilitySettings;
        var language = settings?.AccessibilityPreferences.Language ?? System.Globalization.CultureInfo.CurrentUICulture.Name;
        var chinese = language.Equals("zh", StringComparison.OrdinalIgnoreCase) ||
                      language.StartsWith("zh-", StringComparison.OrdinalIgnoreCase);
        var traditional = chinese && (language.StartsWith("zh-Hant", StringComparison.OrdinalIgnoreCase) ||
            language.Equals("zh-TW", StringComparison.OrdinalIgnoreCase) ||
            language.Equals("zh-HK", StringComparison.OrdinalIgnoreCase) ||
            language.Equals("zh-MO", StringComparison.OrdinalIgnoreCase));
        string Localize(string english, string simplified, string traditionalChinese) =>
            traditional ? traditionalChinese : chinese ? simplified : english;

        var expansionText = expansion switch
        {
            ExpandCollapseState.Expanded => Localize("Expanded", "已展开", "已展開"),
            ExpandCollapseState.Collapsed => Localize("Collapsed", "已折叠", "已摺疊"),
            ExpandCollapseState.PartiallyExpanded => Localize("Partially expanded", "部分展开", "部分展開"),
            _ => null
        };
        var mixed = (flags & Indeterminate) != 0 ? Localize("Partially checked", "部分选中", "部分選取") : null;
        var required = owner is not null && AutomationProperties.GetIsRequiredForForm(owner)
            ? Localize("Required", "必填", "必填") : null;
        var level = peer.GetHeadingLevel();
        var heading = level > 0
            ? Localize($"Heading level {level}", $"{level} 级标题", $"{level} 級標題") : null;
        var details = new[]
        {
            help == hint ? null : help, status, status is null ? expansionText : null, status is null ? mixed : null,
            required, heading, Optional(peer.GetItemType()), Optional(peer.GetLocalizedControlType()),
            Optional(peer.GetAcceleratorKey()), Optional(peer.GetAccessKey())
        };
        return Optional(string.Join("\n", details.Where(value => value is not null).Distinct(StringComparer.Ordinal)));
    }

    private static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static IBrush? GetBackground(Control? owner) => owner switch
    {
        TemplatedControl templated => templated.Background,
        Panel panel => panel.Background,
        Border border => border.Background,
        TextBlock text => text.Background,
        ContentPresenter presenter => presenter.Background,
        _ => null
    };

    private static uint? GetBackgroundColor(Control? owner)
    {
        if (GetBackground(owner) is not ISolidColorBrush brush)
            return null;
        var color = brush.Color;
        var alpha = (byte)Math.Round(color.A * brush.Opacity);
        return Color.FromArgb(alpha, color.R, color.G, color.B).ToUInt32();
    }

    private static OpenHarmonyAccessibilityMetadata AddCollectionMetadata(Control owner,
        OpenHarmonyAccessibilityMetadata metadata)
    {
        var position = AutomationProperties.GetPositionInSet(owner);
        var size = AutomationProperties.GetSizeOfSet(owner);
        var index = position > 0 ? position - 1 : -1;
        var row = -1;
        var column = -1;
        var columns = -1;
        var rows = -1;
        var first = -1;
        var last = -1;
        if (owner is ItemsControl items)
        {
            if (size <= 0) size = items.ItemCount;
            if (index < 0 && owner is SelectingItemsControl selecting) index = selecting.SelectedIndex;

            foreach (var container in items.GetRealizedContainers())
            {
                if (!container.IsEffectivelyVisible || container.GetTransformedBounds() is not { } bounds)
                    continue;
                var visible = bounds.Bounds.TransformToAABB(bounds.Transform).Intersect(bounds.Clip);
                if (visible.Width <= 0 || visible.Height <= 0)
                    continue;
                var observed = items.IndexFromContainer(container);
                if (observed < 0)
                    continue;
                first = first < 0 ? observed : Math.Min(first, observed);
                last = Math.Max(last, observed);
            }
            if (owner is TableView table && table.Columns is { } tableColumns)
            {
                rows = table.ItemCount;
                columns = tableColumns.Count(candidate => candidate.IsVisible);
            }
        }
        if (owner is ListBoxItem or TabItem or TreeViewItem or ComboBoxItem && owner.Parent is ItemsControl containerOwner)
        {
            if (index < 0) index = containerOwner.IndexFromContainer(owner);
            if (size <= 0) size = containerOwner.ItemCount;
            if (owner is TableViewRow) row = index;
        }
        if (owner is TableViewCell or TableViewColumnHeader)
        {
            var table = owner.FindAncestorOfType<TableView>();
            var tableColumn = owner is TableViewCell cell ? cell.Column : ((TableViewColumnHeader)owner).Column;
            if (table?.Columns is { } visibleColumns && tableColumn is not null)
                column = visibleColumns.Where(candidate => candidate.IsVisible).ToList().IndexOf(tableColumn);
            if (table is not null && owner.FindAncestorOfType<TableViewRow>() is { } tableRow)
                row = table.IndexFromContainer(tableRow);
        }
        if (owner.GetVisualParent() is Grid grid && AutomationProperties.GetControlTypeOverride(grid) is
            AutomationControlType.DataGrid or AutomationControlType.Table)
        {
            row = Grid.GetRow(owner);
            column = Grid.GetColumn(owner);
            return metadata with
            {
                ItemIndex = index, ItemCount = size, FirstItemIndex = first, LastItemIndex = last,
                Rows = rows, Columns = columns, Row = row, Column = column,
                RowSpan = Grid.GetRowSpan(owner), ColumnSpan = Grid.GetColumnSpan(owner)
            };
        }

        if (owner is Grid gridOwner && AutomationProperties.GetControlTypeOverride(owner) is
            AutomationControlType.DataGrid or AutomationControlType.Table)
        {
            rows = Math.Max(gridOwner.RowDefinitions.Count, 1);
            columns = Math.Max(gridOwner.ColumnDefinitions.Count, 1);
        }
        return metadata with
        {
            ItemIndex = index, ItemCount = size, FirstItemIndex = first, LastItemIndex = last,
            Rows = rows, Columns = columns, Row = row, Column = column,
            RowSpan = row >= 0 ? 1 : -1, ColumnSpan = column >= 0 ? 1 : -1
        };
    }

    private static string Role(AutomationControlType type, Control? owner, AutomationLandmarkType? landmark)
    {
        if (owner is TableView && type == AutomationControlType.List)
            return "Grid";
        if (owner is TableViewColumnHeader)
            return "Text";
        if (owner is ToggleSwitch && type == AutomationControlType.Button)
            return "Toggle";
        return type switch
        {
            AutomationControlType.Button or AutomationControlType.SplitButton => "Button",
            AutomationControlType.Calendar => "Calendar",
            AutomationControlType.CheckBox => "Checkbox",
            AutomationControlType.ComboBox => "Select",
            AutomationControlType.ComboBoxItem => "Option",
            AutomationControlType.Edit when owner is TextBox { AcceptsReturn: true } => "TextArea",
            AutomationControlType.Edit => "TextInput",
            AutomationControlType.Hyperlink => "Hyperlink",
            AutomationControlType.Image => "Image",
            AutomationControlType.List or AutomationControlType.Tree => "List",
            AutomationControlType.ListItem or AutomationControlType.TreeItem => "ListItem",
            AutomationControlType.Menu or AutomationControlType.MenuBar => "Menu",
            AutomationControlType.MenuItem => "MenuItem",
            AutomationControlType.ProgressBar => "Progress",
            AutomationControlType.RadioButton => "Radio",
            AutomationControlType.ScrollBar => "ScrollBar",
            AutomationControlType.ScrollViewer => "Scroll",
            AutomationControlType.Slider or AutomationControlType.Thumb => "Slider",
            AutomationControlType.Spinner => "Counter",
            AutomationControlType.Tab => "Tabs",
            AutomationControlType.TabItem => "TabContent",
            AutomationControlType.Text or AutomationControlType.Header or AutomationControlType.HeaderItem => "Text",
            AutomationControlType.ToolBar => "ToolBar",
            AutomationControlType.ToolTip => "Popup",
            AutomationControlType.DataGrid or AutomationControlType.Table => "Grid",
            AutomationControlType.DataItem => "GridItem",
            AutomationControlType.Document => "RichText",
            AutomationControlType.Window => "Dialog",
            AutomationControlType.TitleBar => "TitleBar",
            AutomationControlType.Separator => "Divider",
            AutomationControlType.Expander => "Button",
            _ when landmark == AutomationLandmarkType.Navigation => "Navigation",
            _ when landmark == AutomationLandmarkType.Search => "Search",
            _ => "Stack"
        };
    }

    private static bool AffectsAccessibility(AvaloniaProperty property) =>
        property.OwnerType == typeof(AutomationProperties) || property == StyledElement.DataContextProperty ||
        property == InputElement.IsFocusedProperty || property == InputElement.IsEffectivelyEnabledProperty ||
        property == InputElement.FocusableProperty || property == Visual.BoundsProperty ||
        property == Visual.IsVisibleProperty || property == Visual.ClipToBoundsProperty ||
        property == Visual.RenderTransformProperty || property == Visual.ZIndexProperty || property == Visual.OpacityProperty ||
        property == Visual.ClipProperty || property == Visual.EffectProperty || property == InputElement.IsHitTestVisibleProperty ||
        property == TemplatedControl.BackgroundProperty || property == Panel.BackgroundProperty ||
        property == Border.BackgroundProperty || property == TextBlock.BackgroundProperty || property == ContentPresenter.BackgroundProperty ||
        property == Control.ContextMenuProperty || property == Control.ContextFlyoutProperty || property == ContentControl.ContentProperty ||
        property == TextBlock.TextProperty || property == TextBox.TextProperty || property == TextBox.IsReadOnlyProperty ||
        property == TextBox.PasswordCharProperty || property == TextBox.PlaceholderTextProperty ||
        property == TextBox.SelectionStartProperty || property == TextBox.SelectionEndProperty ||
        property == TextBox.CaretIndexProperty || property == SelectableTextBlock.SelectionStartProperty ||
        property == SelectableTextBlock.SelectionEndProperty || property == ScrollViewer.OffsetProperty ||
        property == ScrollViewer.ExtentProperty || property == ScrollViewer.ViewportProperty ||
        property == SelectingItemsControl.SelectedIndexProperty || property == ItemsControl.ItemCountProperty ||
        property == ListBoxItem.IsSelectedProperty || property == ListBox.SelectionModeProperty ||
        property == TreeView.SelectionModeProperty;
}
