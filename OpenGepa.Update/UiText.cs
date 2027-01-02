using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;

namespace OpenGepa.Update;

public static class UiText
{
    public const string SystemLanguage = "system";
    public const string Japanese = "ja";
    public const string English = "en";
    public const string SimplifiedChinese = "zh-Hans";
    public const string TraditionalChinese = "zh-Hant";

    internal const string PreferenceFile = "ui-language.json";
    private static readonly CultureInfo WindowsUiCulture = CultureInfo.CurrentUICulture;
    private static readonly ConcurrentDictionary<string, Dictionary<string, string>> Catalogs = new(StringComparer.Ordinal);

    public sealed record LanguageOption(string Code, string DisplayName);

    public static IReadOnlyList<LanguageOption> SupportedLanguages { get; } = Array.AsReadOnly<LanguageOption>(
    [
        new(Japanese, "日本語"),
        new(English, "English"),
        new(SimplifiedChinese, "简体中文"),
        new(TraditionalChinese, "繁體中文"),
        new("ko", "한국어"),
        new("de", "Deutsch"),
        new("fr", "Français"),
        new("es", "Español"),
        new("pt-BR", "Português (Brasil)"),
        new("ru", "Русский")
    ]);

    public static string Language { get; private set; } = ResolveLanguage(null, WindowsUiCulture);

    public static string NormalizePreference(string? preference) =>
        SupportedLanguages.FirstOrDefault(option => option.Code.Equals(preference, StringComparison.OrdinalIgnoreCase))?.Code
            ?? SystemLanguage;

    public static string ResolveLanguage(string? preference, CultureInfo windowsUiCulture)
    {
        var selected = NormalizePreference(preference);
        if (selected != SystemLanguage) return selected;
        for (var culture = windowsUiCulture; culture.Name.Length != 0; culture = culture.Parent)
        {
            var supported = NormalizePreference(culture.Name);
            if (supported != SystemLanguage) return supported;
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

    public static string Get(string japanese, string language)
    {
        var code = NormalizePreference(language);
        if (code == Japanese) return japanese;
        if (code != SystemLanguage && GetCatalog(code).TryGetValue(japanese, out var text)) return text;
        return GetCatalog(English).GetValueOrDefault(japanese, japanese);
    }

    private static Dictionary<string, string> GetCatalog(string language) => Catalogs.GetOrAdd(language, static code =>
    {
        using var stream = typeof(UiText).Assembly.GetManifestResourceStream($"OpenGepa.Locales.{code}.json");
        return stream is null ? new(StringComparer.Ordinal) : JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    });

    public static string Format(string japanese, params object?[] arguments) =>
        string.Format(CultureInfo.CurrentCulture, Get(japanese), arguments);

    private sealed record LanguagePreference(string Language);
}
