using static FoldCall.Core.Texts;

namespace FoldCall.Core;

/// <summary>
/// Saves the windows and settings after each change, and says so when it cannot: a full or locked disk must not take
/// the windows down, but the user must know that what they just set up is not kept. Told once when saving starts to
/// fail, and once when it works again.
/// </summary>
public sealed class StateSaver(Func<WorkspacePersistedState> state, string? path = null)
{
    /// <summary>Why the latest save failed, or null when it worked.</summary>
    public string? Problem { get; private set; }

    /// <summary>Raised with the problem when saving starts to fail, and with null when it works again.</summary>
    public event Action<string?>? ProblemChanged;

    public bool Save()
    {
        string? problem = null;
        try
        {
            WorkspaceStorage.Save(state(), path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException)
        {
            problem = Tr("The windows and settings could not be saved: {0}", ex.Message);
        }

        var changed = (problem is null) != (Problem is null);
        Problem = problem;
        if (changed)
            ProblemChanged?.Invoke(problem);
        return problem is null;
    }
}
