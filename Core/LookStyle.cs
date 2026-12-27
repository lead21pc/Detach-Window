using System.Text.Json;
using System.Text.Json.Nodes;
using static FoldCall.Core.Texts;

namespace FoldCall.Core;

/// <summary>The colours of one style in light or dark. Colours are written #RRGGBB or #AARRGGBB.</summary>
public sealed class LookColors
{
    /// <summary>The window behind everything; in Glass the slider decides how much of it is see-through.</summary>
    public string Surface { get; set; } = "#FFFFFF";
    public string Edge { get; set; } = "#B0FFFFFF";
    public string Pane { get; set; } = "#59FFFFFF";
    public string Text { get; set; } = "#000000";
    public string SubtleText { get; set; } = "#B8000000";
    public string Line { get; set; } = "#24000000";
    public string Field { get; set; } = "#73FFFFFF";
    public string Popup { get; set; } = "#F7F7F9";

    /// <summary>Buttons that are on, numbers of panes, chosen choices. Empty: the accent colour of the system.</summary>
    public string Accent { get; set; } = "";

    /// <summary>Behind chosen files. Empty: made from the accent colour.</summary>
    public string Selection { get; set; } = "";

    /// <summary>The text of chosen files. Empty: as other text.</summary>
    public string SelectionText { get; set; } = "";

    public string TitleBar { get; set; } = "#00000000";
    public string TitleText { get; set; } = "#000000";

    /// <summary>Behind the presets on the title bar.</summary>
    public string TitleChip { get; set; } = "#24000000";

    /// <summary>Behind every other row, where the style marks them.</summary>
    public string Stripe { get; set; } = "#00000000";
}

/// <summary>
/// How the windows look: Glass, Paper or Ink, each in light and dark. Kept in a file of its own that the user may edit;
/// whatever is left out of it comes from the defaults here.
/// </summary>
public sealed class LookStyle
{
    public const string Glass = "Glass";
    public const string Paper = "Paper";
    public const string Ink = "Ink";

    public static readonly IReadOnlyList<string> Names = [Glass, Paper, Ink];

    public string Name { get; set; } = Glass;

    /// <summary>Whether the desktop may show through. Only then do the background choice and the slider apply.</summary>
    public bool SeeThrough { get; set; } = true;

    /// <summary>Font names, the first one installed wins; empty for the font of the system.</summary>
    public string Font { get; set; } = "";
    public string NameFont { get; set; } = "";
    public string PathFont { get; set; } = "";
    public string TitleFont { get; set; } = "";
    public bool CapitalTitle { get; set; }

    public double FontSize { get; set; } = 13;
    public double SmallFontSize { get; set; } = 12;
    public double RowHeight { get; set; } = 28;

    /// <summary>Corners of buttons and boxes, of panes, and of the window: 0 is square.</summary>
    public double Corner { get; set; } = 6;
    public double PaneCorner { get; set; } = 8;
    public double WindowCorner { get; set; } = 8;

    public double EdgeWidth { get; set; } = 1;
    public double FieldBorderWidth { get; set; }

    public LookColors Light { get; set; } = new();
    public LookColors Dark { get; set; } = new();

    public static bool IsName(string? name) => name is not null && Names.Contains(name);

    public static LookStyle Default(string name) => name switch
    {
        Paper => new LookStyle
        {
            Name = Paper,
            SeeThrough = false,
            NameFont = "Georgia, DejaVu Serif, serif",
            TitleFont = "Georgia, DejaVu Serif, serif",
            Corner = 3,
            PaneCorner = 3,
            WindowCorner = 4,
            Light = new LookColors
            {
                Surface = "#F7F2E8", Edge = "#D9CFBD", Pane = "#00000000", Stripe = "#0D785A28", Text = "#2B2620", SubtleText = "#B32B2620",
                Line = "#2E5A3C14", Field = "#FFFDF8", Popup = "#FBF7EF", Accent = "#8A3B2A", Selection = "#EFE0C2",
                SelectionText = "#2B2620", TitleBar = "#00000000", TitleText = "#2B2620", TitleChip = "#1F5A3C14"
            },
            Dark = new LookColors
            {
                Surface = "#24211C", Edge = "#3D372E", Pane = "#00000000", Stripe = "#0AFFF0D2", Text = "#ECE3D2", SubtleText = "#B3ECE3D2",
                Line = "#33FFF0D2", Field = "#2E2A23", Popup = "#2B2822", Accent = "#D98C6C", Selection = "#3A3125",
                SelectionText = "#ECE3D2", TitleBar = "#00000000", TitleText = "#ECE3D2", TitleChip = "#26FFF0D2"
            }
        },
        Ink => new LookStyle
        {
            Name = Ink,
            SeeThrough = false,
            PathFont = "Cascadia Mono, Consolas, DejaVu Sans Mono, monospace",
            CapitalTitle = true,
            FontSize = 12.5,
            SmallFontSize = 11,
            RowHeight = 24,
            Corner = 0,
            PaneCorner = 0,
            WindowCorner = 0,
            EdgeWidth = 2,
            FieldBorderWidth = 1.5,
            Light = new LookColors
            {
                Surface = "#FFFFFF", Edge = "#000000", Pane = "#00000000", Text = "#000000", SubtleText = "#CC000000",
                Line = "#40000000", Field = "#FFFFFF", Popup = "#FFFFFF", Accent = "#E4572E", Selection = "#E4572E",
                SelectionText = "#FFFFFF", TitleBar = "#000000", TitleText = "#FFFFFF", TitleChip = "#40FFFFFF"
            },
            Dark = new LookColors
            {
                Surface = "#0B0B0B", Edge = "#FFFFFF", Pane = "#00000000", Text = "#FFFFFF", SubtleText = "#CCFFFFFF",
                Line = "#40FFFFFF", Field = "#0B0B0B", Popup = "#141414", Accent = "#E4572E", Selection = "#E4572E",
                SelectionText = "#FFFFFF", TitleBar = "#FFFFFF", TitleText = "#000000", TitleChip = "#40000000"
            }
        },
        _ => new LookStyle
        {
            Name = Glass,
            Dark = new LookColors
            {
                Surface = "#1B1D22", Edge = "#40FFFFFF", Pane = "#40000000", Text = "#FFFFFF", SubtleText = "#C8FFFFFF",
                Line = "#2EFFFFFF", Field = "#33000000", Popup = "#2A2C32", TitleText = "#FFFFFF", TitleChip = "#2EFFFFFF"
            }
        }
    };

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true
    };

    public static string FileFor(string directory, string name) => Path.Combine(directory, $"{name.ToLowerInvariant()}.json");

    /// <summary>Writes the default file of every style that has none, so that there is something to edit.</summary>
    public static void WriteMissing(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            foreach (var name in Names.Where(n => !File.Exists(FileFor(directory, n))))
                File.WriteAllText(FileFor(directory, name), JsonSerializer.Serialize(Default(name), Options));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Then the defaults are used; nothing to edit yet.
        }
    }

    /// <summary>
    /// The style as its file has it, on top of the defaults. A file that cannot be read gives the defaults and an error,
    /// and stays as it is for the user to repair.
    /// </summary>
    public static LookStyle Load(string directory, string name, out string? error)
    {
        error = null;
        var fallback = Default(name);
        var path = FileFor(directory, name);
        if (!File.Exists(path))
            return fallback;

        try
        {
            var merged = JsonSerializer.SerializeToNode(fallback, Options)!.AsObject();
            if (JsonNode.Parse(File.ReadAllText(path), documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) is JsonObject own)
                Overlay(merged, own);
            var style = merged.Deserialize<LookStyle>(Options) ?? fallback;
            style.Name = name;
            if (style.BadColor() is { } bad)
            {
                error = Tr("{0}: '{1}' is not a colour. Write it as #RRGGBB or #AARRGGBB.", Path.GetFileName(path), bad);
                return fallback;
            }

            return style;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException)
        {
            error = Tr("{0} could not be read: {1}", Path.GetFileName(path), ex.Message);
            return fallback;
        }
    }

    private static void Overlay(JsonObject target, JsonObject source)
    {
        foreach (var (key, value) in source)
        {
            var existing = target.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));
            if (existing.Value is JsonObject inner && value is JsonObject innerSource)
                Overlay(inner, innerSource);
            else
                target[existing.Key ?? key] = value?.DeepClone();
        }
    }

    /// <summary>The first colour that is not written as one, if any. Empty is allowed where it means "the default".</summary>
    public string? BadColor()
    {
        foreach (var colors in new[] { Light, Dark })
        {
            foreach (var value in new[]
                     {
                         colors.Surface, colors.Edge, colors.Pane, colors.Text, colors.SubtleText, colors.Line, colors.Field, colors.Popup,
                         colors.Accent, colors.Selection, colors.SelectionText, colors.TitleBar, colors.TitleText, colors.TitleChip, colors.Stripe
                     })
            {
                if (value.Length > 0 && !IsColor(value))
                    return value;
            }
        }

        return null;
    }

    public static bool IsColor(string value) =>
        value.Length is 7 or 9 && value[0] == '#' && value.Skip(1).All(Uri.IsHexDigit);
}
