using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using FoldCall.Core;

namespace FoldCall.UI;

/// <summary>
/// Puts the chosen <see cref="LookStyle"/> into the resources of the app, so every window follows at once, and applies
/// its file again whenever the user saves it.
/// </summary>
internal static class Looks
{
    private static FileSystemWatcher? _watcher;
    private static DispatcherTimer? _reload;

    public static LookStyle Current { get; private set; } = LookStyle.Default(LookStyle.Glass);

    /// <summary>What was wrong with the style's file the last time it was read, if anything.</summary>
    public static string? Error { get; private set; }

    /// <summary>Raised after a style was applied, for what resources cannot do: transparency, corners, titles.</summary>
    public static event Action? Changed;

    public static string Directory => WorkspaceStorage.StylesDirectory;

    public static string FileOf(string name) => LookStyle.FileFor(Directory, name);

    public static void Apply(string name)
    {
        LookStyle.WriteMissing(Directory);
        Current = LookStyle.Load(Directory, name, out var error);
        Error = error;
        if (Application.Current is { } app)
            Fill(app.Resources, Current);
        Watch();
        Changed?.Invoke();
    }

    private static void Fill(IResourceDictionary resources, LookStyle style)
    {
        foreach (var (variant, colors) in new[] { (ThemeVariant.Light, style.Light), (ThemeVariant.Dark, style.Dark) })
        {
            if (!resources.ThemeDictionaries.TryGetValue(variant, out var provider) || provider is not IResourceDictionary d)
            {
                d = new ResourceDictionary();
                resources.ThemeDictionaries[variant] = (IThemeVariantProvider)d;
            }

            d["GlassColor"] = Color.Parse(colors.Surface);
            d["GlassEdgeBrush"] = Brush(colors.Edge);
            d["PaneBrush"] = Brush(colors.Pane);
            d["TextBrush"] = Brush(colors.Text);
            d["SubtleTextBrush"] = Brush(colors.SubtleText);
            d["LineBrush"] = Brush(colors.Line);
            d["FieldBrush"] = Brush(colors.Field);
            d["FieldBorderBrush"] = Brush(colors.Edge);
            // What Fluent writes and draws with.
            d["SystemControlForegroundBaseHighBrush"] = Brush(colors.Text);
            d["PopupBrush"] = Brush(colors.Popup);
            d["TitleBarBrush"] = Brush(colors.TitleBar);
            d["TitleTextBrush"] = Brush(colors.TitleText);
            d["TitleChipBrush"] = Brush(colors.TitleChip);
            d["StripeBrush"] = Brush(colors.Stripe);
            d["SelectionTextBrush"] = Brush(colors.SelectionText.Length > 0 ? colors.SelectionText : colors.Text);

            // The accent and the chosen rows of Fluent, set only where the style has its own.
            string[] accents = ["SystemAccentColor", "SystemAccentColorLight1", "SystemAccentColorLight2", "SystemAccentColorLight3",
                "SystemAccentColorDark1", "SystemAccentColorDark2", "SystemAccentColorDark3"];
            if (colors.Accent.Length > 0)
            {
                var accent = Color.Parse(colors.Accent);
                d[accents[0]] = accent;
                for (var i = 1; i <= 3; i++)
                {
                    d[accents[i]] = Mix(accent, Colors.White, i * 0.15);
                    d[accents[i + 3]] = Mix(accent, Colors.Black, i * 0.15);
                }
            }
            else
            {
                foreach (var key in accents)
                    d.Remove(key);
            }

            string[] rows = ["SystemControlHighlightListAccentLowBrush", "SystemControlHighlightListAccentMediumBrush", "SystemControlHighlightListAccentHighBrush"];
            if (colors.Selection.Length > 0)
            {
                var selection = Color.Parse(colors.Selection);
                var toward = variant == ThemeVariant.Dark ? Colors.White : Colors.Black;
                d[rows[0]] = new SolidColorBrush(selection);
                d[rows[1]] = new SolidColorBrush(Mix(selection, toward, 0.06));
                d[rows[2]] = new SolidColorBrush(Mix(selection, toward, 0.12));
            }
            else
            {
                foreach (var key in rows)
                    d.Remove(key);
            }
        }

        resources["StyleCorner"] = new CornerRadius(style.Corner);
        resources["ControlCornerRadius"] = new CornerRadius(style.Corner);
        resources["OverlayCornerRadius"] = new CornerRadius(style.Corner == 0 ? 0 : style.Corner + 2);
        resources["PopupCorner"] = new CornerRadius(style.Corner == 0 ? 0 : style.Corner + 4);
        resources["PresetCorner"] = new CornerRadius(style.Corner * 2);
        resources["PaneCorner"] = new CornerRadius(style.PaneCorner);
        resources["BaseFontSize"] = style.FontSize;
        resources["SmallFontSize"] = style.SmallFontSize;
        resources["RowHeight"] = style.RowHeight;
        resources["FieldBorderThickness"] = new Thickness(style.FieldBorderWidth);

        var font = Font(style.Font);
        if (font is null)
            resources.Remove("ContentControlThemeFontFamily");
        else
            resources["ContentControlThemeFontFamily"] = font;
        resources["NameFont"] = Font(style.NameFont) ?? font ?? FontFamily.Default;
        resources["PathFont"] = Font(style.PathFont) ?? font ?? FontFamily.Default;
        resources["TitleFont"] = Font(style.TitleFont) ?? font ?? FontFamily.Default;
    }

    private static SolidColorBrush Brush(string color) => new(Color.Parse(color));

    private static FontFamily? Font(string names) => string.IsNullOrWhiteSpace(names) ? null : FontFamily.Parse(names);

    private static Color Mix(Color a, Color b, double amount) => Color.FromArgb(
        a.A,
        (byte)(a.R + (b.R - a.R) * amount),
        (byte)(a.G + (b.G - a.G) * amount),
        (byte)(a.B + (b.B - a.B) * amount));

    /// <summary>A style file saved by the user is applied a moment later, without a restart.</summary>
    private static void Watch()
    {
        if (_watcher is not null || !System.IO.Directory.Exists(Directory))
            return;
        try
        {
            var reload = new DispatcherTimer(TimeSpan.FromMilliseconds(300), DispatcherPriority.Normal, (sender, _) =>
            {
                ((DispatcherTimer)sender!).Stop();
                Apply(Current.Name);
            });
            reload.Stop();
            _reload = reload;
            _watcher = new FileSystemWatcher(Directory, "*.json") { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
            void Again(object? sender, FileSystemEventArgs e)
            {
                if (string.Equals(e.FullPath, FileOf(Current.Name), StringComparison.OrdinalIgnoreCase))
                    Dispatcher.UIThread.Post(() => { reload.Stop(); reload.Start(); });
            }

            _watcher.Changed += Again;
            _watcher.Created += Again;
            _watcher.Renamed += (s, e) => Again(s, e);
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            _watcher = null; // Then a change shows at the next start.
        }
    }
}
