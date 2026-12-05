using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;

namespace PlatformShowcase;

public sealed partial class ShowcaseApp
{
    private static Control CreateAccessibilityCoverage(Action back)
    {
        var close = new Button { Content = "Back to Showcase" };
        close.Click += (_, _) => back();
        var heading = new TextBlock { Text = "Accessibility checks", FontSize = 24 };
        AutomationProperties.SetHeadingLevel(heading, 1);

        var toggle = Identify(new CheckBox { Content = "Three-state checkbox", IsThreeState = true },
            "checkbox", "Three-state checkbox");
        toggle.IsCheckedChanged += (_, _) => Report($"Checkbox {toggle.IsChecked?.ToString() ?? "indeterminate"}");
        var expander = Identify(new Expander { Header = "Show details", Content = new TextBlock { Text = "Expanded detail" } },
            "expander", "Show details");
        expander.Expanded += (_, _) => Report("Expanded");
        expander.Collapsed += (_, _) => Report("Collapsed");

        var slider = Identify(new Slider { Minimum = 0, Maximum = 10, Value = 5, SmallChange = 1, LargeChange = 2 },
            "slider", "Test level");
        slider.ValueChanged += (_, _) => Report(FormattableString.Invariant($"Level {slider.Value:G}"));

        var editor = Identify(new TextBox { Text = "Alpha 中文 🎧" }, "editor", "Editable sample text");
        editor.TextChanged += (_, _) => Report($"Editor length {editor.Text?.Length ?? 0}");
        editor.PropertyChanged += (_, args) =>
        {
            if (args.Property == TextBox.SelectionStartProperty || args.Property == TextBox.SelectionEndProperty ||
                args.Property == TextBox.CaretIndexProperty)
                Report($"Editor selection {editor.SelectionStart}..{editor.SelectionEnd}, caret {editor.CaretIndex}");
        };
        var readOnly = Identify(new TextBox { Text = "Read-only sample", IsReadOnly = true }, "readonly", "Read-only sample text");
        var password = Identify(new TextBox { Text = "fixture-passcode", PasswordChar = '●' }, "password", "Password sample");

        var table = Identify(new TableView
        {
            Height = 135,
            SelectionMode = SelectionMode.Multiple,
            ItemsSource = new AccessibilityRow[] { new("Alpha", "Ready"), new("Beta", "Waiting"), new("Gamma", "Ready") }
        }, "table", "Sample table");
        table.Columns.Add(new TableViewColumn
        {
            Header = "Item",
            CellTemplate = new FuncDataTemplate<AccessibilityRow>((row, _) => new TextBlock { Text = row?.Name })
        });
        table.Columns.Add(new TableViewColumn
        {
            Header = "Status",
            CellTemplate = new FuncDataTemplate<AccessibilityRow>((row, _) => new TextBlock { Text = row?.Status })
        });
        table.SelectionChanged += (_, _) => Report($"Table selected {table.SelectedIndex}, count {table.Selection.Count}");

        var menuItem = new MenuItem { Header = "Report menu selection" };
        menuItem.Click += (_, _) => Report("Context menu selection");
        var menu = new ContextMenu { Items = { menuItem } };
        menu.Opened += (_, _) => Report("Context menu opened");
        var context = Identify(new Button { Content = "Hold for context menu", ContextMenu = menu }, "menu", "Hold for context menu");
        context.Click += (_, _) => Report("Context target clicked");

        var live = new TextBlock { Text = "Live status ready" };
        AutomationProperties.SetAutomationId(live, "showcase-a11y-live-status");
        AutomationProperties.SetLiveSetting(live, AutomationLiveSetting.Polite);
        var announcement = Identify(new Button { Content = "Update live status" }, "announce", "Update live status");
        var updates = 0;
        announcement.Click += (_, _) =>
        {
            live.Text = $"Live status update {++updates}";
            Report(live.Text);
        };

        var page = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                close, heading, toggle, expander, Labeled("Test level", slider),
                Labeled("Editable sample text", editor), Labeled("Read-only sample text", readOnly),
                Labeled("Password sample", password), table, context, announcement, live
            }
        };
        ObserveTopLevel(page, ("Accessibility back", close), ("Accessibility checkbox", toggle), ("Accessibility expander", expander),
            ("Accessibility slider", slider), ("Accessibility editor", editor), ("Accessibility readonly", readOnly),
            ("Accessibility password", password), ("Accessibility table", table), ("Accessibility context menu", context),
            ("Accessibility announcement", announcement));
        page.AttachedToVisualTree += (_, _) => Report("Checks opened");
        return page;

        static void Report(string result) => Trace($"Accessibility sample: {result}");

        static T Identify<T>(T control, string id, string name) where T : Control
        {
            AutomationProperties.SetName(control, name);
            AutomationProperties.SetAutomationId(control, $"showcase-a11y-{id}");
            return control;
        }

        static Control Labeled(string title, Control target) => new StackPanel
        {
            Children = { new Label { Content = title, Target = target }, target }
        };
    }

    private sealed record AccessibilityRow(string Name, string Status);
}
