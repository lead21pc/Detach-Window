namespace FoldCall.Core;

/// <summary>
/// Two panes that go together. The folders open when they were linked are the anchors: when one pane reaches a folder
/// below its anchor, the other goes to the same way below its own. The anchors never move, so the panes line up again
/// after a folder that one side lacks. A link lives only while the app runs and both panes are in one group.
/// </summary>
public sealed record PaneLink(Guid First, string FirstAnchor, Guid Second, string SecondAnchor)
{
    public bool Has(Guid pane) => pane == First || pane == Second;

    public Guid Other(Guid pane) => pane == First ? Second : First;

    /// <summary>Where the other pane goes now that <paramref name="pane"/> reached <paramref name="reached"/>; null when that is outside its anchor.</summary>
    public string? TargetFor(Guid pane, string reached)
    {
        var (from, to) = pane == First ? (FirstAnchor, SecondAnchor) : (SecondAnchor, FirstAnchor);
        return PathResolver.RelativeWithin(from, reached) switch
        {
            null => null,
            "" => to,
            var way => Path.Combine(to, way)
        };
    }
}
