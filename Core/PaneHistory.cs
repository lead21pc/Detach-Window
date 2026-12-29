namespace FoldCall.Core;

/// <summary>
/// The folders a pane has been in, for Back and Forward. The place in the list moves as soon as the user asks, not when
/// the folder has been read, so two quick presses of Back go back two folders, and a choice in the list of Back goes
/// straight there. What is shown stays the folder that was last reached, until the next one is.
/// </summary>
public sealed class PaneHistory
{
    private readonly List<string> _folders;

    // Where the user asked to be, and where the pane really is.
    private int _at;
    private int _shown;

    public PaneHistory(string folder)
    {
        _folders = [folder];
    }

    /// <summary>The folders Back goes to, the nearest first.</summary>
    public IReadOnlyList<string> Behind => Enumerable.Range(0, _at).Select(i => _folders[_at - 1 - i]).ToList();

    /// <summary>The folders Forward goes to, the nearest first.</summary>
    public IReadOnlyList<string> Ahead => _folders.Skip(_at + 1).ToList();

    public bool CanGoBack => _at > 0;

    public bool CanGoForward => _at < _folders.Count - 1;

    /// <summary>
    /// Moves <paramref name="by"/> folders, back when it is below zero, and gives the folder to go to; null when there
    /// are not so many.
    /// </summary>
    public string? Step(int by)
    {
        var to = _at + by;
        if (by == 0 || to < 0 || to >= _folders.Count)
            return null;
        _at = to;
        return _folders[_at];
    }

    /// <summary>
    /// The pane reached <paramref name="folder"/>: by the latest <see cref="Step"/> when <paramref name="stepped"/>,
    /// else as a new folder, which ends what Forward had.
    /// </summary>
    public void Reached(string folder, bool stepped)
    {
        if (!stepped)
        {
            // A step that this folder overtook was never reached, so the new folder comes after the one shown.
            _at = _shown;
            if (WorkspaceCoordinator.PathsEqual(_folders[_at], folder))
                return;

            _folders.RemoveRange(_at + 1, _folders.Count - _at - 1);
            _folders.Add(folder);
            _at = _folders.Count - 1;
        }

        _shown = _at;
    }

    /// <summary>
    /// The folder asked for is not there. A step to it drops it from the list, so Back and Forward do not stay stuck on
    /// it; either way the pane stays where it is, and so does its place in the list.
    /// </summary>
    public void NotThere(bool stepped)
    {
        if (stepped && _at != _shown)
        {
            _folders.RemoveAt(_at);
            if (_shown > _at)
                _shown--;
        }

        _at = _shown;
    }
}
