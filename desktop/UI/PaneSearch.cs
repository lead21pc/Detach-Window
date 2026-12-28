using FoldCall.Core;

namespace FoldCall.UI;

/// <summary>
/// Searches the subfolders of a pane's folder while the user types, and decides which search may change the list: only the
/// latest. Every search has a number; what an older one finds or reports after a newer one has started is dropped, whenever
/// it arrives. Cancelling only saves the work.
/// </summary>
public sealed class PaneSearch
{
    public delegate SearchSummary Searcher(string root, SearchQuery query, bool showHidden, Action<IReadOnlyList<FileEntry>> onFound, CancellationToken ct);

    private readonly Searcher _search;
    private readonly Action<Action> _post;
    private readonly TimeSpan _wait;
    private readonly List<FileEntry> _found = new();
    private CancellationTokenSource? _cancel;
    private int _round;

    /// <param name="post">Runs an action on the thread of the list.</param>
    /// <param name="wait">How long typing may pause before the search starts.</param>
    public PaneSearch(Action<Action> post, Searcher? search = null, TimeSpan? wait = null)
    {
        _post = post;
        _search = search ?? ((root, query, hidden, found, ct) => FolderSearch.Run(root, query, hidden, found, ct));
        _wait = wait ?? TimeSpan.FromMilliseconds(250);
    }

    /// <summary>The list shows what was found, not the folder.</summary>
    public bool IsOn { get; private set; }

    public bool IsSearching { get; private set; }
    public IReadOnlyList<FileEntry> Found => _found;

    /// <summary>How the search that is done went; null while it runs.</summary>
    public SearchSummary? Summary { get; private set; }

    /// <summary>More was found, or the search is done, started or stopped.</summary>
    public event Action? Changed;

    /// <summary>Searches again, for this folder and text; stops when it is off, nothing is typed or the folder is This PC.</summary>
    public void Restart(string folder, string? text, bool showHidden, bool on)
    {
        var round = ++_round;
        _cancel?.Cancel();
        _cancel = null;
        _found.Clear();
        Summary = null;
        IsOn = on && !string.IsNullOrWhiteSpace(text) && !PathResolver.IsThisPc(folder);
        IsSearching = IsOn;
        Changed?.Invoke();
        if (!IsOn)
            return;

        var cancel = _cancel = new CancellationTokenSource();
        var query = SearchQuery.Parse(text);
        _ = Task.Run(async () =>
        {
            SearchSummary summary;
            try
            {
                if (_wait > TimeSpan.Zero)
                    await Task.Delay(_wait, cancel.Token);
                summary = _search(folder, query, showHidden, batch => _post(() => Take(round, batch)), cancel.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                summary = new SearchSummary(0, 0, 1, folder, false, false);
            }

            _post(() => Finish(round, summary));
        });
    }

    public void Stop() => Restart("", null, false, false);

    private void Take(int round, IReadOnlyList<FileEntry> batch)
    {
        if (round != _round)
            return;
        _found.AddRange(batch);
        Changed?.Invoke();
    }

    private void Finish(int round, SearchSummary summary)
    {
        if (round != _round)
            return;
        IsSearching = false;
        Summary = summary;
        Changed?.Invoke();
    }
}
