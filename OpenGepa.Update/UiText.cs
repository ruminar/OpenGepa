using System.Globalization;
using System.Text.Json;

namespace OpenGepa.Update;

public static class UiText
{
    public const string SystemLanguage = "system";
    public const string Japanese = "ja";
    public const string English = "en";
    public const string SimplifiedChinese = "zh-Hans";

    internal const string PreferenceFile = "ui-language.json";
    private static readonly CultureInfo WindowsUiCulture = CultureInfo.CurrentUICulture;
    private static readonly Lazy<Dictionary<string, string[]>> Translations = new(() =>
    {
        using var stream = typeof(UiText).Assembly.GetManifestResourceStream("OpenGepa.Strings.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, string[]>>(stream)!;
    });

    public static string Language { get; private set; } = ResolveLanguage(null, WindowsUiCulture);

    public static string NormalizePreference(string? preference) =>
        preference is Japanese or English or SimplifiedChinese ? preference : SystemLanguage;

    public static string ResolveLanguage(string? preference, CultureInfo windowsUiCulture)
    {
        var selected = NormalizePreference(preference);
        if (selected != SystemLanguage) return selected;
        for (var culture = windowsUiCulture; culture.Name.Length != 0; culture = culture.Parent)
        {
            if (culture.Name is Japanese or SimplifiedChinese) return culture.Name;
        }
        return English;
    }

    public static string ReadPreference(string dataDirectory)
    {
        try
        {
            var preference = UpdateLayout.Read<LanguagePreference>(Path.Combine(dataDirectory, PreferenceFile));
            return NormalizePreference(preference?.Language);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return SystemLanguage;
        }
    }

    public static void SavePreference(string dataDirectory, string? preference)
    {
        Directory.CreateDirectory(dataDirectory);
        UpdateLayout.WriteAtomic(Path.Combine(dataDirectory, PreferenceFile), new LanguagePreference(NormalizePreference(preference)));
    }

    public static void LoadPreference(string dataDirectory)
    {
        Language = ResolveLanguage(ReadPreference(dataDirectory), WindowsUiCulture);
        var culture = CultureInfo.GetCultureInfo(Language);
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
    }

    public static string Get(string japanese) => Get(japanese, Language);

    public static string Get(string japanese, string language) =>
        language != Japanese && Translations.Value.TryGetValue(japanese, out var text)
            ? language == SimplifiedChinese ? text[1] : text[0]
            : japanese;

    public static string Format(string japanese, params object?[] arguments) =>
        string.Format(CultureInfo.CurrentCulture, Get(japanese), arguments);

    private sealed record LanguagePreference(string Language);
}
