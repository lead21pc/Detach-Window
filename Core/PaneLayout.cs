namespace FolderWorkspace.Core;

public enum SplitKind
{
    /// <summary>Parts beside each other.</summary>
    Columns,

    /// <summary>Parts on top of each other.</summary>
    Rows
}

public enum Side
{
    /// <summary>Wherever it fits best.</summary>
    Auto,
    Left,
    Right,
    Top,
    Bottom
}

/// <summary>A place inside a window, from 0 to 1 in both directions.</summary>
public readonly record struct PaneRect(double X, double Y, double Width, double Height)
{
    public static readonly PaneRect Whole = new(0, 0, 1, 1);

    public PaneRect Union(PaneRect other)
    {
        var (x, y) = (Math.Min(X, other.X), Math.Min(Y, other.Y));
        return new(x, y, Math.Max(X + Width, other.X + other.Width) - x, Math.Max(Y + Height, other.Y + other.Height) - y);
    }
}

/// <summary>
/// How a window is divided: either one pane, or several parts beside or on top of each other, each of which can be divided
/// again. It holds only the shape. The first pane shows the first folder of the list it is used with, and so on, counted
/// from left to right and top to bottom inside every part.
/// </summary>
public sealed class PaneLayout
{
    /// <summary>No part gets smaller than this share of an average part.</summary>
    public const double MinSize = 0.15;

    public SplitKind Split { get; set; }

    /// <summary>Share of the space of the part around it, compared with the other parts there.</summary>
    public double Size { get; set; } = 1;

    /// <summary>Empty for a single pane.</summary>
    public List<PaneLayout> Parts { get; set; } = new();

    private bool IsPane => Parts.Count == 0;

    public static PaneLayout Columns(int count) => Divide(SplitKind.Columns, Enumerable.Range(0, count).Select(_ => new PaneLayout()));

    public static PaneLayout Rows(int count) => Divide(SplitKind.Rows, Enumerable.Range(0, count).Select(_ => new PaneLayout()));

    public static PaneLayout Divide(SplitKind split, IEnumerable<PaneLayout> parts) => new PaneLayout { Split = split, Parts = parts.ToList() }.Tidy();

    /// <summary>What the app chooses when the user does not: close to square, without a hole.</summary>
    public static PaneLayout Auto(int count)
    {
        if (count == 3)
            return Divide(SplitKind.Columns, [new(), Rows(2)]);

        var columns = (int)Math.Ceiling(Math.Sqrt(count));
        var rows = Enumerable.Range(0, count).Chunk(Math.Max(1, columns)).Select(row => Columns(row.Length));
        return Divide(SplitKind.Rows, rows);
    }

    /// <summary>The shapes offered for this many folders.</summary>
    public static IReadOnlyList<(string Name, PaneLayout Layout)> Choices(int count)
    {
        if (count < 2)
            return [("One", new())];

        var rest = count - 1;
        return new[]
        {
            ("Side by side", Columns(count)), ("Stacked", Rows(count)),
            ("Large on the left", Divide(SplitKind.Columns, [new(), Rows(rest)])), ("Large on the right", Divide(SplitKind.Columns, [Rows(rest), new()])),
            ("Large on top", Divide(SplitKind.Rows, [new(), Columns(rest)])), ("Large at the bottom", Divide(SplitKind.Rows, [Columns(rest), new()])),
            ("Grid", Auto(count))
        }.DistinctBy(s => s.Item2.Describe(sizes: false)).ToList();
    }

    public int Count() => IsPane ? 1 : Parts.Sum(p => p.Count());

    public PaneLayout Clone() => new() { Split = Split, Size = Size, Parts = (Parts ?? new()).Where(p => p is not null).Select(p => p.Clone()).ToList() };

    /// <summary>Two layouts with the same description look the same.</summary>
    public override string ToString() => Describe(sizes: true);

    public bool HasShapeOf(PaneLayout other) => Describe(sizes: false) == other.Describe(sizes: false);

    private string Describe(bool sizes)
    {
        var size = sizes ? FormattableString.Invariant($"{Size:0.###}") : "";
        return IsPane ? size + "." : $"{size}{Split}({string.Join(' ', Parts.Select(p => p.Describe(sizes)))})";
    }

    /// <summary>Where every pane is, in the order of the folders.</summary>
    public IReadOnlyList<PaneRect> Places()
    {
        var places = new List<PaneRect>();
        Place(PaneRect.Whole, places);
        return places;
    }

    private void Place(PaneRect area, List<PaneRect> places)
    {
        if (IsPane)
        {
            places.Add(area);
            return;
        }

        var total = Parts.Sum(p => p.Size);
        var start = 0.0;
        foreach (var part in Parts)
        {
            var share = part.Size / total;
            part.Place(
                Split == SplitKind.Columns
                    ? new(area.X + area.Width * start, area.Y, area.Width * share, area.Height)
                    : new(area.X, area.Y + area.Height * start, area.Width, area.Height * share),
                places);
            start += share;
        }
    }

    /// <summary>
    /// Puts another layout beside one pane, which gives up half of its room, or beside everything if no pane is given.
    /// Returns the new layout and the number of its first added pane.
    /// </summary>
    public (PaneLayout Layout, int First) Insert(PaneLayout added, Side side, int? besidePane)
    {
        var result = Clone();
        added = added.Clone();
        var split = side is Side.Left or Side.Right ? SplitKind.Columns : SplitKind.Rows;
        var before = side is Side.Left or Side.Top;

        if (besidePane is not { } pane)
        {
            // Beside a row of equals the newcomer becomes one more of them, otherwise it gets half.
            var equals = result.Split == split && !result.IsPane ? result.Parts.Count : 1;
            result.Size = equals;
            added.Size = 1;
        }
        else if (!result.IsPane)
        {
            var (parent, index) = result.Find(pane);
            var neighbour = parent.Parts[index];
            var halves = new PaneLayout { Split = split, Size = neighbour.Size, Parts = before ? [added, neighbour] : [neighbour, added] };
            neighbour.Size = added.Size = 1;
            parent.Parts[index] = halves;
            return (result.Tidy(), before ? pane : pane + 1);
        }

        var first = before ? 0 : result.Count();
        return (new PaneLayout { Split = split, Parts = before ? [added, result] : [result, added] }.Tidy(), first);
    }

    /// <summary>Takes one pane out. Its neighbours share the room.</summary>
    public PaneLayout Remove(int pane)
    {
        var result = Clone();
        if (result.IsPane)
            return result;
        var (parent, index) = result.Find(pane);
        parent.Parts.RemoveAt(index);
        return result.Tidy();
    }

    /// <summary>Keeps the shape and makes all parts equal again.</summary>
    public PaneLayout Even()
    {
        var result = Clone();
        result.SetEven();
        return result;
    }

    private void SetEven()
    {
        Size = 1;
        foreach (var part in Parts)
            part.SetEven();
    }

    /// <summary>This layout if it is for that many folders, or else a new one that is.</summary>
    public static PaneLayout For(int count, PaneLayout? layout)
    {
        layout = layout?.Clone().Tidy();
        return layout?.Count() == count ? layout : Auto(count);
    }

    private (PaneLayout Parent, int Index) Find(int pane)
    {
        for (var i = 0; i < Parts.Count; i++)
        {
            var count = Parts[i].Count();
            if (pane < count)
                return Parts[i].IsPane ? (this, i) : Parts[i].Find(pane);
            pane -= count;
        }

        throw new ArgumentOutOfRangeException(nameof(pane));
    }

    /// <summary>
    /// Removes levels that change nothing and brings the sizes to an average of 1. Afterwards no part is divided in the same
    /// direction as the part around it, so a bar always moves exactly the two parts beside it.
    /// </summary>
    public PaneLayout Tidy()
    {
        Tidy(1);
        Size = 1;
        return this;
    }

    private void Tidy(int depth)
    {
        Size = double.IsFinite(Size) && Size > 0 ? Size : 1;
        // Deeper than anyone can see, so somebody has edited the settings by hand.
        Parts = depth > 20 ? new() : (Parts ?? new()).Where(p => p is not null).ToList();
        foreach (var part in Parts)
            part.Tidy(depth + 1);

        if (Parts.Count == 1)
        {
            (Split, Parts) = (Parts[0].Split, Parts[0].Parts);
            return;
        }

        Parts = Parts.SelectMany(part =>
        {
            if (part.IsPane || part.Split != Split)
                return [part];
            var total = part.Parts.Sum(p => p.Size);
            foreach (var inner in part.Parts)
                inner.Size *= part.Size / total;
            return part.Parts;
        }).ToList();
        SetSizes(Parts.Select(p => p.Size).ToList());
    }

    public void SetSizes(IReadOnlyList<double> sizes)
    {
        var average = sizes.Count == 0 ? 1 : sizes.Average();
        for (var i = 0; i < Parts.Count; i++)
            Parts[i].Size = Math.Max(MinSize, Math.Round(sizes[i] / average, 4));
    }
}
