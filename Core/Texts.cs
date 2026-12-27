using System.Globalization;
using System.Text.Json;

namespace FoldCall.Core;

/// <summary>A language the app can speak: its own name, and English texts with what to show instead.</summary>
public sealed class Language
{
    /// <summary>As the speakers of the language write it, such as "Tiếng Việt".</summary>
    public string Name { get; set; } = "";

    public Dictionary<string, string> Texts { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>
/// The texts the user reads. The app is written in English; every text goes through <see cref="Tr(string)"/>, which looks it up in
/// the chosen language and keeps the English one where the language has none. Texts with {0}, {1} get their values after
/// they are translated, so a language may put them in another order.
/// </summary>
public static class Texts
{
    public const string English = "en";

    private static Dictionary<string, string> _current = new(StringComparer.Ordinal);

    /// <summary>The code of the language in use, such as "vi"; <see cref="English"/> when nothing is translated.</summary>
    public static string Code { get; private set; } = English;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> _missed = new(StringComparer.Ordinal);

    /// <summary>The texts asked for that the language in use has no translation of, for tests and translators.</summary>
    public static IReadOnlyCollection<string> Missed => _missed.Keys.ToList();

    public static string Tr(string english)
    {
        if (_current.TryGetValue(english, out var translated) && translated.Length > 0)
            return translated;
        if (Code != English)
            _missed.TryAdd(english, 0);
        return english;
    }

    public static string Tr(string english, params object?[] values)
    {
        var text = Tr(english);
        try
        {
            return string.Format(CultureInfo.CurrentCulture, text, values);
        }
        catch (FormatException)
        {
            // A translation with a broken {0} must not take the app down; the English one is right.
            return string.Format(CultureInfo.CurrentCulture, english, values);
        }
    }

    /// <summary>Speaks this language from now on, or English for null.</summary>
    public static void Use(string code, Language? language)
    {
        Code = language is null ? English : code;
        _current = language is null ? new(StringComparer.Ordinal) : new Dictionary<string, string>(language.Texts, StringComparer.Ordinal);
        _missed.Clear();
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string FileFor(string directory, string code) => Path.Combine(directory, $"{code}.json");

    public static string Write(Language language) => JsonSerializer.Serialize(language, Options);

    public static Language? Read(string json) => JsonSerializer.Deserialize<Language>(json, Options);

    /// <summary>
    /// The languages in the folder, by their code, and what was wrong with a file that could not be read. A file that the
    /// app came with is written there once, and left alone after that, so that the user may change it.
    /// </summary>
    public static Dictionary<string, Language> Load(string directory, IReadOnlyDictionary<string, string> shipped, out List<string> errors)
    {
        errors = [];
        var found = new Dictionary<string, Language>(StringComparer.OrdinalIgnoreCase);
        try
        {
            Directory.CreateDirectory(directory);
            foreach (var (code, json) in shipped)
            {
                if (!File.Exists(FileFor(directory, code)))
                    File.WriteAllText(FileFor(directory, code), json);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Then only what the app came with can be used.
        }

        foreach (var (code, json) in shipped)
        {
            if (Read(json) is { } language)
                found[code] = language;
        }

        var shippedCodes = found.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);

        IEnumerable<string> files;
        try
        {
            files = Directory.Exists(directory) ? Directory.GetFiles(directory, "*.json") : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            files = [];
        }

        foreach (var file in files)
        {
            var code = Path.GetFileNameWithoutExtension(file);
            try
            {
                if (Read(File.ReadAllText(file)) is { Name.Length: > 0 } language)
                {
                    // A file the app came with was written by an older version maybe: its new texts are added to it.
                    if (shippedCodes.Contains(code) && found.TryGetValue(code, out var shippedLanguage))
                    {
                        var missing = shippedLanguage.Texts.Where(t => !language.Texts.ContainsKey(t.Key)).ToList();
                        foreach (var (english, text) in missing)
                            language.Texts[english] = text;
                        if (missing.Count > 0)
                            TryWrite(file, language);
                    }

                    found[code] = language;
                }
                else
                    errors.Add(Tr("{0} has no name for its language.", Path.GetFileName(file)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                errors.Add(Tr("{0} could not be read: {1}", Path.GetFileName(file), ex.Message));
            }
        }

        found.Remove(English);
        return found;
    }

    private static void TryWrite(string file, Language language)
    {
        try
        {
            File.WriteAllText(file, Write(language));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // It is used as it is; the texts it lacks stay in English.
        }
    }

    /// <summary>
    /// The language to speak: the one chosen in the settings, or with none chosen that of Windows when there is a file for
    /// it, else English.
    /// </summary>
    public static string Pick(string chosen, IReadOnlyDictionary<string, Language> available, CultureInfo system)
    {
        if (string.Equals(chosen, English, StringComparison.OrdinalIgnoreCase))
            return English;
        if (chosen.Length > 0)
            return available.Keys.FirstOrDefault(k => string.Equals(k, chosen, StringComparison.OrdinalIgnoreCase)) ?? English;
        foreach (var name in new[] { system.Name, system.TwoLetterISOLanguageName })
        {
            if (available.Keys.FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase)) is { } code)
                return code;
        }

        return English;
    }
}
