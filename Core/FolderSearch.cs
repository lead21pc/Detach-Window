using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace FoldCall.Core;

/// <summary>
/// What is typed in the filter box, read as Everything reads it: every word must be in the name, in any case, and a word
/// with <c>*</c> or <c>?</c> must match the whole name, so <c>*.pdf</c> finds only PDF files.
/// </summary>
public sealed class SearchQuery
{
    private readonly List<Func<string, bool>> _words;

    private SearchQuery(List<Func<string, bool>> words) => _words = words;

    public bool IsEmpty => _words.Count == 0;

    public static SearchQuery Parse(string? text)
    {
        var words = new List<Func<string, bool>>();
        foreach (var word in (text ?? "").Normalize(NormalizationForm.FormC).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (word.AsSpan().IndexOfAny('*', '?') < 0)
            {
                words.Add(name => name.Contains(word, StringComparison.OrdinalIgnoreCase));
                continue;
            }

            // Without backtracking, so that no name can make a pattern slow.
            var pattern = new Regex("^" + Regex.Escape(word).Replace(@"\*", ".*").Replace(@"\?", ".") + "$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking | RegexOptions.Singleline);
            words.Add(pattern.IsMatch);
        }

        return new SearchQuery(words);
    }

    public bool Matches(string name)
    {
        // A name written with separate accents, as some file systems keep them, still matches what was typed.
        if (!name.IsNormalized(NormalizationForm.FormC))
            name = name.Normalize(NormalizationForm.FormC);
        foreach (var word in _words)
        {
            if (!word(name))
                return false;
        }

        return true;
    }
}

/// <summary>How a search went.</summary>
/// <param name="Unreadable">Folders that could not be read, which may hold more.</param>
/// <param name="Truncated">It stopped at the limit; there may be more.</param>
public sealed record SearchSummary(int Found, int FoldersSearched, int Unreadable, string? FirstUnreadable, bool Truncated, bool Cancelled);

/// <summary>
/// Looks for names in a folder and every folder below it, the way the list shows them. Nothing is indexed and no content is
/// read: it is the folder the user works in, read now. Links and junctions are found but not entered, so a link back up
/// cannot make it go round.
/// </summary>
public static class FolderSearch
{
    public const int DefaultLimit = 10_000;

    // As the list reads a folder: nothing is skipped by its attributes, and hidden items are left out by IsHidden.
    private static readonly EnumerationOptions Options = new()
    {
        AttributesToSkip = 0,
        IgnoreInaccessible = false,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false
    };

    /// <param name="onFound">Gets what is found in batches, on the searching thread, never after a cancel.</param>
    public static SearchSummary Run(string root, SearchQuery query, bool showHidden, Action<IReadOnlyList<FileEntry>> onFound, CancellationToken ct,
        int limit = DefaultLimit)
    {
        if (PathResolver.IsThisPc(root) || string.IsNullOrWhiteSpace(root))
            throw new ArgumentException("A search needs a folder, not This PC.", nameof(root));

        var batch = new List<FileEntry>();
        var sinceBatch = Stopwatch.StartNew();
        var (found, searched, unreadable) = (0, 0, 0);
        string? firstUnreadable = null;
        var folders = new Queue<string>([root]);

        bool Flush()
        {
            if (ct.IsCancellationRequested)
                return false;
            if (batch.Count > 0)
            {
                onFound(batch.ToList());
                batch.Clear();
            }

            sinceBatch.Restart();
            return true;
        }

        while (folders.TryDequeue(out var folder))
        {
            if (ct.IsCancellationRequested)
                return new SearchSummary(found, searched, unreadable, firstUnreadable, false, true);

            searched++;
            var within = folder == root ? "" : Path.GetRelativePath(root, folder);
            try
            {
                foreach (var item in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", Options))
                {
                    if (ct.IsCancellationRequested)
                        return new SearchSummary(found, searched, unreadable, firstUnreadable, false, true);

                    FileEntry entry;
                    try
                    {
                        if (!showHidden && FileOperationService.IsHidden(item))
                            continue;
                        entry = FileOperationService.ToEntry(item, within);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        continue; // Gone or locked meanwhile.
                    }

                    if (item is DirectoryInfo && (item.Attributes & FileAttributes.ReparsePoint) == 0)
                        folders.Enqueue(item.FullName);
                    if (!query.Matches(item.Name))
                        continue;

                    batch.Add(entry);
                    if (++found >= limit)
                    {
                        var done = Flush();
                        return new SearchSummary(found, searched, unreadable, firstUnreadable, done, !done);
                    }

                    if ((batch.Count >= 200 || sinceBatch.ElapsedMilliseconds > 150) && !Flush())
                        return new SearchSummary(found, searched, unreadable, firstUnreadable, false, true);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                // This folder, or the rest of it, cannot be read; the others still can.
                unreadable++;
                firstUnreadable ??= folder;
            }

            if (sinceBatch.ElapsedMilliseconds > 150 && !Flush())
                return new SearchSummary(found, searched, unreadable, firstUnreadable, false, true);
        }

        var finished = Flush();
        return new SearchSummary(found, searched, unreadable, firstUnreadable, false, !finished);
    }
}
