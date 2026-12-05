using System.Collections.Concurrent;
using Avalonia;
using Avalonia.OpenHarmony;
using Avalonia.Threading;

sealed partial class AccessibilityProbe
{
    private async Task VerifyPreferences()
    {
        var settings = _host.AccessibilitySettings;
        var received = new ConcurrentQueue<OpenHarmonyAccessibilityPreferences>();
        var initial = new OpenHarmonyAccessibilityPreferences();
        var updated = new OpenHarmonyAccessibilityPreferences(1.45, 1.25, true, false, true, "zh-hans-cn");
        var unsupported = new OpenHarmonyAccessibilityPreferences(null, null, false, true, null);
        void OnChanged(object? sender, OpenHarmonyAccessibilityPreferences preferences)
        {
            Check(Dispatcher.UIThread.CheckAccess() && ReferenceEquals(sender, settings),
                "Accessibility preferences notify on the UI dispatcher");
            received.Enqueue(preferences);
        }

        await OnDispatcher(() =>
        {
            Check(ReferenceEquals(Application.Current?.PlatformSettings, settings),
                "The same accessibility settings are available through Avalonia's application platform settings");
            Check(settings.AccessibilityPreferences == initial, "Unreported preferences start as unknown");
            settings.AccessibilityPreferencesChanged += OnChanged;
        });
        try
        {
            _host.SetAccessibilityPreferences(updated with { Language = " zh_Hans_CN " });
            _host.SetAccessibilityPreferences(updated);
            _host.SetAccessibilityPreferences(unsupported with
            {
                FontSizeScale = double.PositiveInfinity,
                FontWeightScale = -1,
                Language = "not a language"
            });
            await OnDispatcher(() =>
            {
                Check(settings.AccessibilityPreferences == unsupported,
                    "Unavailable scales and invalid language tags remain distinct from reported values");
                Check(received.SequenceEqual(new[] { updated, unsupported }),
                    "Distinct preference updates are delivered in order without duplicate notifications");
            });
        }
        finally
        {
            await OnDispatcher(() => settings.AccessibilityPreferencesChanged -= OnChanged);
        }
    }
}
