using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.OpenHarmony;
using Avalonia.Threading;
using ActionKind = Avalonia.OpenHarmony.OpenHarmonyAccessibilityAction;
using static Avalonia.OpenHarmony.OpenHarmonyAccessibilityMetadataFlags;
using static Avalonia.OpenHarmony.OpenHarmonyAccessibilityState;

sealed partial class AccessibilityProbe
{
    private async Task VerifyProviderMetadataAndActions()
    {
        await VerifyTextActions();
        if (_clipboardMockLoaded)
            await VerifyClipboardActions();
        await VerifySelectionAndToggle();
        await VerifyOtherMetadata();
        await VerifyDescriptionLanguage();
    }

    private async Task VerifyTextActions()
    {
        var edit = Node(MainSurface, "Editable text");
        Check(edit.Role == "TextInput" && edit.Metadata.Text == "A🎧B中" && edit.Metadata.Hint == "Enter test text" &&
            edit.Metadata.Description?.Contains("Unicode edit description", StringComparison.Ordinal) == true &&
            edit.Metadata.Identifier == "test-editor" &&
            Includes(edit, Editable) && HasAction(edit, ActionKind.SetText) && HasAction(edit, ActionKind.SelectText) &&
            HasAction(edit, ActionKind.SetCursorPosition), $"Editable text metadata is incomplete: {edit}");
        Invoke(MainSurface, MainGeneration, edit);
        await WaitFor(() => Has(Node(MainSurface, "Editable text"), InputFocused),
            "Activating an editor moves the Avalonia input focus and republishes its state");
        Apply(edit, new(ActionKind.SelectText, Start: 1, End: 3));
        await WaitFor(() => Node(MainSurface, "Editable text").Metadata is { SelectionStart: 1, SelectionEnd: 3 },
            "The published selection uses UTF-16 offsets");
        await OnDispatcher(() => Check(ProbeApp.Editor.SelectedText == "🎧", "Selection spans exactly one surrogate pair"));

        Apply(edit, new(ActionKind.SetCursorPosition, Start: 2));
        await OnDispatcher(() => Check(ProbeApp.Editor.SelectedText == "🎧", "A caret inside a surrogate pair cannot split the selection"));

        Apply(edit, new(ActionKind.SetCursorPosition, Start: 3));
        await WaitFor(() => Node(MainSurface, "Editable text").Metadata is { SelectionStart: 3, SelectionEnd: 3, Caret: 3 },
            "Setting the caret clears the previous selection and republishes it");
        Apply(edit, new(ActionKind.SetText, Text: "更新🎧"));
        await WaitFor(() => Node(MainSurface, "Editable text").Metadata.Text == "更新🎧", "Unicode text replacement is republished");
        await OnDispatcher(() => Check(ProbeApp.Editor.Text == "更新🎧", "SetText edits the actual text box"));

        var readOnly = Node(MainSurface, "Read-only text");
        Check(readOnly.Metadata.Text == "Read only" && !Includes(readOnly, Editable) &&
            !HasAction(readOnly, ActionKind.SetText) && !HasAction(readOnly, ActionKind.Cut) &&
            !HasAction(readOnly, ActionKind.Paste), "Read-only text does not advertise mutations");
        Apply(readOnly, new(ActionKind.SetText, Text: "Forbidden update"));
        await OnDispatcher(() => Check(ProbeApp.ReadOnlyEditor.Text == "Read only", "Read-only text also rejects a direct mutation"));

        var secret = Node(MainSurface, "Password editor");
        Check(Includes(secret, Password) && secret.Metadata.Text is null && !HasAction(secret, ActionKind.Copy) &&
            !HasAction(secret, ActionKind.Cut) && secret.Metadata.Caret < 0 && secret.Metadata.SelectionStart < 0 &&
            secret.Metadata.SelectionEnd < 0, "Password nodes conceal value, caret, selection, and outbound clipboard actions");
        Check(_snapshots[MainSurface].Nodes.All(node => node.Name != ProbeApp.PasswordSecret &&
            node.Metadata.Text != ProbeApp.PasswordSecret), "No descendant or separate node exposes the password");
        await OnDispatcher(() =>
        {
            ProbeApp.PasswordEditor.RevealPassword = true;
            AutomationProperties.SetName(ProbeApp.PasswordEditor, "Revealed password editor");
        });
        await WaitFor(() => Find(MainSurface, "Revealed password editor") is { } revealed &&
            revealed.Metadata.Text is null && Includes(revealed, Password),
            "Revealing password glyphs does not publish a value to the accessibility provider");
        await OnDispatcher(() =>
        {
            ProbeApp.PasswordEditor.RevealPassword = false;
            AutomationProperties.SetName(ProbeApp.PasswordEditor, "Password editor");
        });
        await WaitFor(() => Find(MainSurface, "Password editor") is not null, "Password remains addressable by its original label");

        await OnDispatcher(() => ProbeApp.Editor.IsReadOnly = true);
        await WaitFor(() => !HasAction(Node(MainSurface, "Editable text"), ActionKind.SetText),
            "Changing IsReadOnly withdraws the mutation action for the same node");
        Apply(edit, new(ActionKind.SetText, Text: "Stale action"));
        await OnDispatcher(() => Check(ProbeApp.Editor.Text == "更新🎧", "The dispatcher revalidates stale mutation permissions"));
        await OnDispatcher(() => ProbeApp.Editor.IsReadOnly = false);
        await WaitFor(() => HasAction(Node(MainSurface, "Editable text"), ActionKind.SetText),
            "Restoring editability republishes the action");
    }

    private async Task VerifyClipboardActions()
    {
        var edit = Node(MainSurface, "Editable text");
        Apply(edit, new(ActionKind.SelectText, Start: 2, End: 4));
        await WaitFor(() => Node(MainSurface, "Editable text").Metadata is { SelectionStart: 2, SelectionEnd: 4 },
            "Clipboard actions use the current UTF-16 selection");
        var clipboard = await Dispatcher.UIThread.InvokeAsync(() => TopLevel.GetTopLevel(ProbeApp.Editor)!.Clipboard!);
        await clipboard.ClearAsync();
        Apply(edit, new(ActionKind.Copy));
        await OnDispatcher(() => { });
        Check(await clipboard.TryGetTextAsync() == "🎧", "Copy writes the selected Unicode text to the clipboard");
        Apply(edit, new(ActionKind.Cut));
        await WaitFor(() => Node(MainSurface, "Editable text").Metadata.Text == "更新", "Cut removes the selected text");
        Check(await clipboard.TryGetTextAsync() == "🎧", "Cut writes the removed original to the clipboard");
        Apply(edit, new(ActionKind.Paste));
        await WaitFor(() => Node(MainSurface, "Editable text").Metadata.Text == "更新🎧", "Paste restores clipboard content");

        await clipboard.SetTextAsync("Clipboard sentinel");
        var secret = Node(MainSurface, "Password editor");
        Apply(secret, new(ActionKind.SelectText, Start: 0, End: ProbeApp.PasswordSecret.Length));
        Apply(secret, new(ActionKind.Copy));
        Apply(secret, new(ActionKind.Cut));
        await OnDispatcher(() => Check(ProbeApp.PasswordEditor.Text == ProbeApp.PasswordSecret, "Password cut does not modify the value"));
        Check(await clipboard.TryGetTextAsync() == "Clipboard sentinel", "Password actions cannot leak to the clipboard");
    }

    private async Task VerifySelectionAndToggle()
    {
        var checkBox = Node(MainSurface, "Check probe");
        Check(Includes(checkBox, Checkable) && !Includes(checkBox, Checked) && HasAction(checkBox, ActionKind.Invoke),
            "Checkbox advertises its unchecked state and can be activated");
        Invoke(MainSurface, MainGeneration, checkBox);
        await WaitFor(() => Includes(Node(MainSurface, "Check probe"), Checked), "Checkbox activation republishes checked state");
        await OnDispatcher(() => Check(ProbeApp.Check.IsChecked == true, "Activation toggles the actual checkbox"));
        await OnDispatcher(() => ProbeApp.Check.IsChecked = null);
        await WaitFor(() => Includes(Node(MainSurface, "Check probe"), Indeterminate), "A three-state checkbox reports mixed state");

        var radio = Node(MainSurface, "Radio probe");
        Check(Includes(radio, Checkable) && !Includes(radio, Checked) && HasAction(radio, ActionKind.Invoke),
            "A radio button publishes its state and action");
        Invoke(MainSurface, MainGeneration, radio);
        await WaitFor(() => Includes(Node(MainSurface, "Radio probe"), Checked), "A radio button can be selected");
        Invoke(MainSurface, MainGeneration, radio);
        await OnDispatcher(() => Check(ProbeApp.Radio.IsChecked == true, "Activating a selected radio cannot uncheck it"));

        var expander = Node(MainSurface, "Expander probe");
        Check(Includes(expander, Collapsed) && HasAction(expander, ActionKind.Invoke), "Collapsed expander exposes activation");
        Invoke(MainSurface, MainGeneration, expander);
        await WaitFor(() => Includes(Node(MainSurface, "Expander probe"), Expanded), "Expander activation opens its contents");
        Invoke(MainSurface, MainGeneration, expander);
        await WaitFor(() => Includes(Node(MainSurface, "Expander probe"), Collapsed), "Second activation closes the expander");

        var item = Node(MainSurface, "List first choice");
        Check(Includes(Node(MainSurface, "List probe"), MultipleSelection) && HasAction(item, ActionKind.Invoke),
            "The selection container and its item expose selection capabilities");
        Invoke(MainSurface, MainGeneration, item);
        await WaitFor(() => Includes(Node(MainSurface, "List first choice"), Selected),
            "The item reports selection after being activated");
        Invoke(MainSurface, MainGeneration, item);
        await WaitFor(() => !Includes(Node(MainSurface, "List first choice"), Selected),
            "A multiselect item can be deselected when its selection is optional");
    }

    private async Task VerifyOtherMetadata()
    {
        var slider = Node(MainSurface, "Range probe");
        Check(slider.Metadata.Range is { Minimum: 10, Maximum: 100, Value: 30 },
            "A slider exposes its actual min, max, and value");
        await OnDispatcher(() => ProbeApp.Range.Value = 62);
        await WaitFor(() => Node(MainSurface, "Range probe").Metadata.Range?.Value == 62,
            "A range value change republishes metadata without resizing");
        Check(HasAction(Node(MainSurface, "Range probe"), ActionKind.ScrollForward),
            "Writable range exposes the platform increment gesture");
        Scroll(MainSurface, MainGeneration, slider, forward: true);
        await WaitFor(() => Node(MainSurface, "Range probe").Metadata.Range?.Value > 62,
            "The platform increment gesture adjusts the accessible range");
        Check(!HasAction(Node(MainSurface, "Read-only range"), ActionKind.ScrollForward),
            "Read-only progress does not expose increment");
        Check(Includes(Node(MainSurface, "Heading probe"), Heading), "An Avalonia heading carries the native heading flag");

        var context = Node(MainSurface, "Context probe");
        Check(HasAction(context, ActionKind.LongClick) && !HasAction(Node(MainSurface, "Renamed button"), ActionKind.LongClick),
            "Only the control with a context-menu behavior advertises long click");
        Apply(context, new(ActionKind.LongClick));
        await OnDispatcher(() => Check(ProbeApp.Menu.IsOpen, "Long click opens the existing Avalonia context menu"));
        await OnDispatcher(() => ProbeApp.Menu.Close());
    }

    private async Task VerifyDescriptionLanguage()
    {
        var headingId = Node(MainSurface, "Heading probe").Id;
        _host.SetAccessibilityPreferences(new(Language: "en-US"));
        await WaitFor(() => DescriptionContains("Heading probe", "Heading level 2") &&
            DescriptionContains("Expander probe", "Collapsed") && DescriptionContains("Check probe", "Partially checked"),
            "English uses explicit heading, expansion, and mixed-state descriptions");
        _host.SetAccessibilityPreferences(new(Language: "zh-Hans-CN"));
        await WaitFor(() => DescriptionContains("Heading probe", "2 级标题") &&
            DescriptionContains("Expander probe", "已折叠") && DescriptionContains("Check probe", "部分选中"),
            "Changing the platform language republishes Simplified Chinese descriptions");
        _host.SetAccessibilityPreferences(new(Language: "zh-Hant-HK"));
        await WaitFor(() => DescriptionContains("Heading probe", "2 級標題") &&
            DescriptionContains("Expander probe", "已摺疊") && DescriptionContains("Check probe", "部分選取"),
            "Traditional Chinese descriptions also update while the same surface is registered");
        Check(Node(MainSurface, "Heading probe").Id == headingId, "A language change preserves semantic identity");
    }

    private bool DescriptionContains(string name, string text) =>
        Node(MainSurface, name).Metadata.Description?.Contains(text, StringComparison.Ordinal) == true;

    private void Apply(OpenHarmonyAccessibilityNode node, OpenHarmonyAccessibilityActionRequest request) =>
        _host.InvokeAccessibility(MainSurface, MainGeneration, node.Id, request);

    private static bool Includes(OpenHarmonyAccessibilityNode node, OpenHarmonyAccessibilityMetadataFlags flags) =>
        (node.Metadata.Flags & flags) == flags;

    private static bool HasAction(OpenHarmonyAccessibilityNode node, ActionKind action) =>
        (node.Metadata.Actions & (1u << (int)action)) != 0;
}

sealed partial class ProbeApp
{
    internal const string PasswordSecret = "Never publish this 🎧 password";
    public static TextBox Editor { get; private set; } = null!;
    public static TextBox ReadOnlyEditor { get; private set; } = null!;
    public static TextBox PasswordEditor { get; private set; } = null!;
    public static CheckBox Check { get; private set; } = null!;
    public static RadioButton Radio { get; private set; } = null!;
    public static Slider Range { get; private set; } = null!;
    public static ContextMenu Menu { get; private set; } = null!;
    public static TextBlock LiveStatus { get; private set; } = null!;

    private static Control CreateProviderControls()
    {
        Editor = WithName(new TextBox { Text = "A🎧B中", PlaceholderText = "Enter test text" }, "Editable text");
        AutomationProperties.SetAutomationId(Editor, "test-editor");
        AutomationProperties.SetHelpText(Editor, "Unicode edit description");
        ReadOnlyEditor = WithName(new TextBox { Text = "Read only", IsReadOnly = true }, "Read-only text");
        PasswordEditor = WithName(new TextBox { Text = PasswordSecret, PasswordChar = '●' }, "Password editor");
        Check = WithName(new CheckBox { Content = "Check", IsThreeState = true }, "Check probe");
        Radio = WithName(new RadioButton { Content = "Radio" }, "Radio probe");
        var expander = WithName(new Expander { Header = "Expand", Content = new TextBlock { Text = "Expanded content" } },
            "Expander probe");
        Range = WithName(new Slider { Minimum = 10, Maximum = 100, Value = 30 }, "Range probe");
        var progress = WithName(new ProgressBar { Value = 60 }, "Read-only range");
        var heading = new TextBlock { Text = "Heading probe" };
        AutomationProperties.SetHeadingLevel(heading, 2);
        LiveStatus = new TextBlock { Text = "Initial status" };
        AutomationProperties.SetLiveSetting(LiveStatus, AutomationLiveSetting.Polite);
        Menu = new ContextMenu { Items = { new MenuItem { Header = "Menu item" } } };
        var context = WithName(new Button { Content = "Context trigger", ContextMenu = Menu }, "Context probe");
        var list = WithName(new ListBox { Height = 78, SelectionMode = SelectionMode.Multiple }, "List probe");
        list.Items.Add(WithName(new ListBoxItem { Content = "First choice" }, "List first choice"));
        list.Items.Add(WithName(new ListBoxItem { Content = "Second choice" }, "List second choice"));
        return new StackPanel
        {
            Spacing = 5,
            Children = { Editor, ReadOnlyEditor, PasswordEditor, Check, Radio, expander, Range, progress, heading, context, list, LiveStatus }
        };
    }

    private static T WithName<T>(T element, string name) where T : Control
    {
        AutomationProperties.SetName(element, name);
        return element;
    }
}
