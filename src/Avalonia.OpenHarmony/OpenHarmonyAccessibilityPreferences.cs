namespace Avalonia.OpenHarmony;

/// <summary>System accessibility preferences reported to the application by HarmonyOS.</summary>
/// <remarks>Null values indicate that the system or host did not report a preference.</remarks>
public sealed record OpenHarmonyAccessibilityPreferences(
    double? FontSizeScale = null,
    double? FontWeightScale = null,
    bool? ReducedAnimations = null,
    bool? ScreenReaderEnabled = null,
    bool? TouchGuideEnabled = null,
    string? Language = null);

/// <summary>App-facing accessibility settings on the HarmonyOS implementation of Avalonia's platform settings.</summary>
public interface IOpenHarmonyAccessibilitySettings
{
    OpenHarmonyAccessibilityPreferences AccessibilityPreferences { get; }

    /// <summary>Raised on the Avalonia dispatcher when a preference changes.</summary>
    event EventHandler<OpenHarmonyAccessibilityPreferences>? AccessibilityPreferencesChanged;
}

public sealed partial class OpenHarmonyHost
{
    public IOpenHarmonyAccessibilitySettings AccessibilitySettings => _settings;

    /// <summary>Applies preferences received from the HarmonyOS ability.</summary>
    public void SetAccessibilityPreferences(OpenHarmonyAccessibilityPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        Post(() =>
        {
            var previousLanguage = _settings.AccessibilityPreferences.Language;
            try
            {
                _settings.SetAccessibilityPreferences(preferences);
            }
            finally
            {
                if (_settings.AccessibilityPreferences.Language != previousLanguage)
                    InvalidateAccessibilitySemantics();
            }
        });
    }
}

internal sealed partial class OpenHarmonyPlatformSettings : IOpenHarmonyAccessibilitySettings
{
    private OpenHarmonyAccessibilityPreferences _accessibilityPreferences = new();

    public OpenHarmonyAccessibilityPreferences AccessibilityPreferences => Volatile.Read(ref _accessibilityPreferences);
    public event EventHandler<OpenHarmonyAccessibilityPreferences>? AccessibilityPreferencesChanged;

    public void SetAccessibilityPreferences(OpenHarmonyAccessibilityPreferences preferences)
    {
        var fontSizeScale = NormalizeScale(preferences.FontSizeScale);
        var fontWeightScale = NormalizeScale(preferences.FontWeightScale);
        var language = NormalizeLanguage(preferences.Language);
        if (fontSizeScale != preferences.FontSizeScale || fontWeightScale != preferences.FontWeightScale ||
            language != preferences.Language)
            preferences = preferences with { FontSizeScale = fontSizeScale, FontWeightScale = fontWeightScale, Language = language };
        if (preferences == _accessibilityPreferences)
            return;

        Volatile.Write(ref _accessibilityPreferences, preferences);
        AccessibilityPreferencesChanged?.Invoke(this, preferences);
    }

    private static double? NormalizeScale(double? scale) =>
        scale is double value && value > 0 && double.IsFinite(value) ? value : null;

    private static string? NormalizeLanguage(string? language)
    {
        var tag = language?.Trim().Replace('_', '-');
        if (tag is not { Length: > 0 and <= 255 } || !char.IsAsciiLetter(tag[0]) ||
            tag.Split('-').Any(part => part.Length is 0 or > 8 || !part.All(char.IsAsciiLetterOrDigit)))
            return null;
        return tag.ToLowerInvariant();
    }
}
