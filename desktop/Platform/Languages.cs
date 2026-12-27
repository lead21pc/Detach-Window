using System.Globalization;
using System.Reflection;
using FoldCall.Core;

namespace FoldCall.Platform;

/// <summary>The language files beside state.json, with those the app came with, and the one in use.</summary>
public static class Languages
{
    public static IReadOnlyDictionary<string, Language> Available { get; private set; } = new Dictionary<string, Language>();

    /// <summary>What was wrong with a language file, for the settings to show.</summary>
    public static string? Error { get; private set; }

    /// <summary>The files in the app, by their code: languages/vi.json is "vi".</summary>
    public static Dictionary<string, string> Shipped()
    {
        var assembly = typeof(Languages).Assembly;
        var shipped = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith("languages.", StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal)))
        {
            using var stream = assembly.GetManifestResourceStream(name);
            if (stream is null)
                continue;
            using var reader = new StreamReader(stream);
            shipped[name["languages.".Length..^".json".Length]] = reader.ReadToEnd();
        }

        return shipped;
    }

    /// <summary>Speaks the chosen language, before any window is made.</summary>
    public static void Start(string chosen)
    {
        Available = Texts.Load(WorkspaceStorage.LanguagesDirectory, Shipped(), out var errors);
        Error = errors.Count == 0 ? null : string.Join(Environment.NewLine, errors);
        var code = Texts.Pick(chosen, Available, CultureInfo.CurrentUICulture);
        Texts.Use(code, Available.GetValueOrDefault(code));
    }
}
