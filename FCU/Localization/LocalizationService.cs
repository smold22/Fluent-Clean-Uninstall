using System.Globalization;

namespace BCU.WinUI.Localization;

/// <summary>
/// Very small localization layer. The Russian text remains the key, so the original
/// interface is unchanged; English strings are looked up in a generated dictionary.
/// Language is applied before any window is created, so a restart is required after
/// changing it (the settings UI already asks for that).
/// </summary>
public static partial class LocalizationService
{
    public const string Russian = "ru";
    public const string English = "en";

    public static string Language { get; private set; } = Russian;

    public static IReadOnlyList<string> SupportedLanguages { get; } = [Russian, English];

    public static void Apply(string? setting)
    {
        Language = Resolve(setting) == English ? English : Russian;

        try
        {
            var culture = CultureInfo.GetCultureInfo(Language == English ? "en-US" : "ru-RU");
            CultureInfo.DefaultThreadCurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
        }
        catch
        {
            // Culture is cosmetic; localized strings still work from the dictionary.
        }
    }

    private static string Resolve(string? setting)
    {
        if (string.Equals(setting, English, StringComparison.OrdinalIgnoreCase)) return English;
        if (string.Equals(setting, Russian, StringComparison.OrdinalIgnoreCase)) return Russian;

        if (string.Equals(setting, "system", StringComparison.OrdinalIgnoreCase))
        {
            var ui = CultureInfo.CurrentUICulture?.Name ?? string.Empty;
            if (ui.StartsWith("en", StringComparison.OrdinalIgnoreCase)) return English;
        }

        return Russian;
    }

    /// <summary>Fills a resource dictionary with localized values for XAML StaticResource keys.</summary>
    public static void ApplyResources(Microsoft.UI.Xaml.ResourceDictionary resources)
    {
        foreach (var key in RussianStrings.Keys)
            resources[key] = Get(key);
    }

    /// <summary>Translates a resource key used by the interface.</summary>
    public static string Get(string key)
    {
        if (Language == Russian || !EnglishStrings.TryGetValue(key, out var translated)) return RussianStrings.TryGetValue(key, out var original) ? original : key;
        return translated;
    }

    /// <summary>Translates a format template key and applies the given arguments.</summary>
    public static string Format(string key, params object?[] args)
    {
        var template = Get(key);
        return string.Format(CultureInfo.CurrentCulture, template, args);
    }

    /// <summary>Translates a literal string used by the interface.</summary>
    public static string T(string text) => Get(text.Length == 9 && text.StartsWith('L') ? text : KeyOf(text));

    /// <summary>Translates a format template and applies the given arguments.</summary>
    public static string T(string template, params object?[] args) => Format(KeyOf(template), args);

    private static string KeyOf(string text)
    {
        if (RussianStrings.TryGetValue(text, out _)) return text;
        var bytes = System.Text.Encoding.UTF8.GetBytes(text);
        var hash = System.Security.Cryptography.SHA1.HashData(bytes);
        return "L" + Convert.ToHexString(hash.AsSpan(0, 4));
    }
}
