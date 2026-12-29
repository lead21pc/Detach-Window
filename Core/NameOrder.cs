using System.Globalization;

namespace FoldCall.Core;

/// <summary>
/// Names in the order people read them: a number by its value, so scan2 comes before scan10, with capitals and accents
/// aside, in the language of Windows. Names that read the same, as scan1 and scan01, are put in one fixed order by their
/// characters, so the list never changes between two readings of the folder.
/// </summary>
public sealed class NameOrder : IComparer<string>
{
    public static NameOrder Instance { get; } = new();

    private static readonly CompareOptions Options = NumbersSupported() ? CompareOptions.IgnoreCase | CompareOptions.NumericOrdering : CompareOptions.IgnoreCase;

    public int Compare(string? x, string? y)
    {
        var order = CultureInfo.CurrentCulture.CompareInfo.Compare(x, y, Options);
        if (order == 0)
            order = string.Compare(x, y, StringComparison.OrdinalIgnoreCase);
        return order != 0 ? order : string.CompareOrdinal(x, y);
    }

    /// <summary>Where the system's text library cannot order numbers, names are ordered as text, as before.</summary>
    private static bool NumbersSupported()
    {
        try
        {
            return CultureInfo.InvariantCulture.CompareInfo.Compare("a2", "a10", CompareOptions.IgnoreCase | CompareOptions.NumericOrdering) < 0;
        }
        catch (Exception ex) when (ex is ArgumentException or PlatformNotSupportedException)
        {
            return false;
        }
    }
}
