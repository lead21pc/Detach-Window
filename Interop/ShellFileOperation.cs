using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using FoldCall.Core;
using static FoldCall.Core.Texts;

namespace FoldCall.Interop;

/// <summary>
/// Copies and moves with Windows' own file operation, as Explorer does: its progress window, its question when a name is
/// taken, and its speed. Windows tells, item by item, what it made and under which name, so what is taken back later is
/// exactly that, and never a file that another program put there at the same time.
/// </summary>
[SupportedOSPlatform("windows")]
public static class ShellFileOperation
{
    private const uint FOF_RENAMEONCOLLISION = 0x0008;
    private const uint FOF_NOCONFIRMMKDIR = 0x0200;
    private const uint FOF_ALLOWUNDO = 0x0040;
    private const uint SIGDN_FILESYSPATH = 0x80058000;
    private const int COPYENGINE_S_USER_IGNORED = 0x00270005;
    private const int COPYENGINE_S_MERGE = 0x00270006;
    private const int COPYENGINE_S_DONT_PROCESS_CHILDREN = 0x00270008;
    private const int COPYENGINE_S_PENDING = 0x0027000B;
    private const int COPYENGINE_E_USER_CANCELLED = unchecked((int)0x80270000);
    private const int ERROR_CANCELLED = unchecked((int)0x800704C7);

    private static readonly Guid FileOperationClass = new("3ad05575-8857-4850-9277-11b85bdb8e09");
    private static readonly Guid ShellItemId = new("43826d1e-e718-42ee-bc55-a1e261c37bfe");

    /// <summary>
    /// Copies or moves every source into <paramref name="target"/>; a copy into the folder it comes from gets a new name,
    /// like "a - Copy.txt", and with <paramref name="keepBoth"/> so does every item whose name is taken, without a question.
    /// Returns each item that arrived, with where it arrived, what went wrong, and each source that did not arrive with why.
    /// A folder that arrived only in part, because something in it was skipped, failed or the work was stopped in it, is in
    /// both lists.
    /// </summary>
    public static (IReadOnlyList<TransferredItem> Done, IReadOnlyList<string> Errors, IReadOnlyList<MissedItem> Missed) Transfer(
        IReadOnlyList<string> sources, string target, bool move, IntPtr owner, bool keepBoth = false)
    {
        var errors = new List<string>();
        var missed = new List<MissedItem>();
        if (sources.Count == 0)
            return ([], errors, missed);

        var operation = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(FileOperationClass, throwOnError: true)!)!;
        var sink = new Sink(sources);
        try
        {
            var flags = FOF_ALLOWUNDO | FOF_NOCONFIRMMKDIR;
            // Asked to keep both, into its own folder, or several of the same name, as a search finds them in different folders: none may replace another.
            if (keepBoth || (!move && sources.Any(s => PathResolver.Comparer.Equals(Path.GetDirectoryName(s), target.TrimEnd('\\')))) ||
                sources.GroupBy(s => Path.GetFileName(Path.TrimEndingDirectorySeparator(s)), PathResolver.Comparer).Any(g => g.Count() > 1))
                flags |= FOF_RENAMEONCOLLISION;
            operation.SetOperationFlags(flags);
            if (owner != IntPtr.Zero)
                operation.SetOwnerWindow(owner);

            if (Item(target) is not { } folder)
            {
                errors.Add(Tr("Windows does not know this folder."));
                return ([], errors, sources.Select(s => new MissedItem(s, MissedReason.Failed)).ToList());
            }

            var queued = 0;
            foreach (var source in sources)
            {
                if (Item(source) is not { } item)
                {
                    // One that is gone is told as gone by the report; only one that is there and still unknown is a problem of its own.
                    if (Path.Exists(source))
                    {
                        errors.Add(Tr("Windows does not know '{0}'.", PathResolver.NameOf(source)));
                        missed.Add(new MissedItem(source, MissedReason.Failed));
                    }
                    else
                    {
                        missed.Add(new MissedItem(source, MissedReason.Gone));
                    }

                    continue;
                }

                var hr = move ? operation.MoveItem(item, folder, null, null) : operation.CopyItem(item, folder, null, null);
                if (hr < 0)
                {
                    errors.Add(Tr("Windows could not do it (0x{0:X8}).", hr));
                    missed.Add(new MissedItem(source, MissedReason.Failed, hr));
                }
                else
                    queued++;
            }

            if (queued == 0)
                return ([], errors, missed);

            operation.Advise(sink, out var cookie);
            var result = operation.PerformOperations();
            operation.Unadvise(cookie);
            operation.GetAnyOperationsAborted(out var aborted);
            TraceLog.Line($"file operation finished: 0x{result:X8}, aborted {aborted}, stopped {sink.Stopped}");
            // Windows counts a skip as aborted too; only a stop, by the user or of the whole work, stops what is left.
            var stopped = sink.Stopped || result is COPYENGINE_E_USER_CANCELLED or ERROR_CANCELLED;
            if (stopped)
                errors.Add(Tr("Stopped before everything was done."));
            else if (result < 0)
                // Windows has already shown its own message for most problems.
                errors.Add(Tr("Windows could not finish it (code {0}).", result));
            var done = sink.Done.ToList();
            missed.AddRange(sink.Missed.Values);
            if (move)
            {
                // Windows may say nothing of a move. Only then, a source that is gone, with its name in the target, is
                // taken to have gone there; what Windows did report, under the name it gave, is never guessed over.
                foreach (var source in sources.Where(s => !sink.Reported.Contains(s) && !done.Any(d => PathResolver.Comparer.Equals(d.From, s))))
                {
                    var to = Path.Combine(target, PathResolver.NameOf(source));
                    if (!Path.Exists(source) && Path.Exists(to))
                    {
                        done.Add(new TransferredItem(source, to));
                        missed.RemoveAll(m => PathResolver.Comparer.Equals(m.From, source));
                    }
                }
            }

            if (stopped)
            {
                // Windows reports a folder as made before it goes into it, so the folder it was in when the work was
                // stopped has arrived only in part. It stays among what arrived, for Ctrl+Z, and is told as stopped too.
                if (sink.Current is { } current && Directory.Exists(current) && done.Any(d => PathResolver.Comparer.Equals(d.From, current)) &&
                    !missed.Any(m => PathResolver.Comparer.Equals(m.From, current)))
                    missed.Add(new MissedItem(current, MissedReason.Stopped));

                // What Windows never came to.
                foreach (var source in sources.Where(s => !done.Any(d => PathResolver.Comparer.Equals(d.From, s)) && !missed.Any(m => PathResolver.Comparer.Equals(m.From, s))))
                    missed.Add(new MissedItem(source, MissedReason.Stopped));
            }

            return (done, errors, missed);
        }
        finally
        {
            Marshal.FinalReleaseComObject(operation);
        }
    }

    private static IShellItem? Item(string path)
    {
        var id = ShellItemId;
        return SHCreateItemFromParsingName(path, IntPtr.Zero, ref id, out var item) >= 0 ? item : null;
    }

    private static string? PathOf(IShellItem? item)
    {
        if (item is null || item.GetDisplayName(SIGDN_FILESYSPATH, out var text) < 0 || text == IntPtr.Zero)
            return null;
        try
        {
            return Marshal.PtrToStringUni(text);
        }
        finally
        {
            Marshal.FreeCoTaskMem(text);
        }
    }

    /// <summary>Listens to Windows while it works, and notes what each source became.</summary>
    [ComVisible(true)]
    public sealed class Sink(IReadOnlyList<string> sources) : IFileOperationProgressSink
    {
        private readonly HashSet<string> _sources = sources.ToHashSet(PathResolver.Comparer);

        internal List<TransferredItem> Done { get; } = [];

        /// <summary>The sources that did not arrive, by path, with the last word Windows had on each.</summary>
        internal Dictionary<string, MissedItem> Missed { get; } = new(PathResolver.Comparer);

        /// <summary>The source Windows started on last: the one it was working on if the work was stopped.</summary>
        internal string? Current { get; private set; }

        /// <summary>The sources Windows said something about, whatever it was.</summary>
        internal HashSet<string> Reported { get; } = new(PathResolver.Comparer);

        /// <summary>Whether the user stopped the work, or answered a question with Cancel; a skip does not stop it.</summary>
        internal bool Stopped { get; private set; }

        private void Begin(IShellItem item)
        {
            if (PathOf(item) is { } from && _sources.Contains(from))
                Current = from;
        }

        private void Note(IShellItem item, IShellItem folder, string? newName, int hr, IShellItem? created)
        {
            TraceLog.Line($"file operation: {PathOf(item)} -> {PathOf(created)} ({PathOf(folder)}, {newName}) 0x{hr:X8}");
            if (hr is COPYENGINE_E_USER_CANCELLED or ERROR_CANCELLED)
                Stopped = true;
            if (PathOf(item) is not { } from)
                return;
            // Items inside a folder that is copied are reported too. They count only for the folder that was asked for:
            // one that was skipped or failed leaves that folder there in part.
            if (!_sources.Contains(from))
            {
                if ((hr < 0 || hr == COPYENGINE_S_USER_IGNORED) && SourceAbove(from) is { } above && !Missed.ContainsKey(above))
                    Missed[above] = new MissedItem(above, hr == COPYENGINE_S_USER_IGNORED ? MissedReason.Skipped : hr is COPYENGINE_E_USER_CANCELLED or ERROR_CANCELLED ? MissedReason.Stopped : MissedReason.Failed, hr);
                return;
            }
            // An item whose name is taken is reported once as pending, before Windows asks, and again with what the user chose.
            if (hr == COPYENGINE_S_PENDING)
                return;
            Reported.Add(from);
            if (hr < 0 || hr == COPYENGINE_S_USER_IGNORED)
            {
                Missed[from] = new MissedItem(
                    from,
                    hr == COPYENGINE_S_USER_IGNORED ? MissedReason.Skipped
                    : hr is COPYENGINE_E_USER_CANCELLED or ERROR_CANCELLED ? MissedReason.Stopped
                    : Path.Exists(from) ? MissedReason.Failed : MissedReason.Gone,
                    hr);
                return;
            }

            // Windows does not always hand over the item it made; then it is the folder and the name it was given.
            // A move within one drive is reported as done whole (COPYENGINE_S_DONT_PROCESS_CHILDREN), with where it went.
            var to = PathOf(created) ?? (PathOf(folder) is { } there ? Path.Combine(there, newName is { Length: > 0 } ? newName : PathResolver.NameOf(from)) : null);
            if (to is null)
                return;
            Missed.Remove(from);
            // A folder merged into one of its name that was there arrived, but is not new: Ctrl+Z must never take it.
            Done.Add(new TransferredItem(from, to, Merged: hr == COPYENGINE_S_MERGE));
        }

        /// <summary>The source that an item inside a copied or moved folder belongs to.</summary>
        private string? SourceAbove(string path)
        {
            for (var parent = Path.GetDirectoryName(path); parent is not null; parent = Path.GetDirectoryName(parent))
            {
                if (_sources.Contains(parent))
                    return parent;
            }

            return null;
        }

        public int StartOperations() => 0;
        public int FinishOperations(int hrResult) => 0;
        public int PreRenameItem(uint dwFlags, IShellItem psiItem, string? pszNewName) => 0;
        public int PostRenameItem(uint dwFlags, IShellItem psiItem, string? pszNewName, int hrRename, IShellItem? psiNewlyCreated) => 0;

        public int PreMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, string? pszNewName)
        {
            Begin(psiItem);
            return 0;
        }

        public int PostMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, string? pszNewName, int hrMove, IShellItem? psiNewlyCreated)
        {
            Note(psiItem, psiDestinationFolder, pszNewName, hrMove, psiNewlyCreated);
            return 0;
        }

        public int PreCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, string? pszNewName)
        {
            Begin(psiItem);
            return 0;
        }

        public int PostCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, string? pszNewName, int hrCopy, IShellItem? psiNewlyCreated)
        {
            Note(psiItem, psiDestinationFolder, pszNewName, hrCopy, psiNewlyCreated);
            return 0;
        }

        public int PreDeleteItem(uint dwFlags, IShellItem psiItem) => 0;
        public int PostDeleteItem(uint dwFlags, IShellItem psiItem, int hrDelete, IShellItem? psiNewlyCreated) => 0;
        public int PreNewItem(uint dwFlags, IShellItem psiDestinationFolder, string? pszNewName) => 0;
        public int PostNewItem(uint dwFlags, IShellItem psiDestinationFolder, string? pszNewName, string? pszTemplateName, uint dwFileAttributes, int hrNew, IShellItem? psiNewItem) => 0;
        public int UpdateProgress(uint iWorkTotal, uint iWorkSoFar) => 0;
        public int ResetTimer() => 0;
        public int PauseTimer() => 0;
        public int ResumeTimer() => 0;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(string pszPath, IntPtr pbc, ref Guid riid, out IShellItem ppv);

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItem
    {
        [PreserveSig] int BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int GetParent(out IShellItem ppsi);
        [PreserveSig] int GetDisplayName(uint sigdnName, out IntPtr ppszName);
        [PreserveSig] int GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
        [PreserveSig] int Compare(IShellItem psi, uint hint, out int piOrder);
    }

    [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IFileOperation
    {
        [PreserveSig] int Advise(IFileOperationProgressSink pfops, out uint pdwCookie);
        [PreserveSig] int Unadvise(uint dwCookie);
        [PreserveSig] int SetOperationFlags(uint dwOperationFlags);
        [PreserveSig] int SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string pszMessage);
        [PreserveSig] int SetProgressDialog(IntPtr popd);
        [PreserveSig] int SetProperties(IntPtr pproparray);
        [PreserveSig] int SetOwnerWindow(IntPtr hwndOwner);
        [PreserveSig] int ApplyPropertiesToItem(IShellItem psiItem);
        [PreserveSig] int ApplyPropertiesToItems([MarshalAs(UnmanagedType.IUnknown)] object punkItems);
        [PreserveSig] int RenameItem(IShellItem psiItem, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName, IFileOperationProgressSink? pfopsItem);
        [PreserveSig] int RenameItems([MarshalAs(UnmanagedType.IUnknown)] object pUnkItems, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName);
        [PreserveSig] int MoveItem(IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName, IFileOperationProgressSink? pfopsItem);
        [PreserveSig] int MoveItems([MarshalAs(UnmanagedType.IUnknown)] object punkItems, IShellItem psiDestinationFolder);
        [PreserveSig] int CopyItem(IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string? pszCopyName, IFileOperationProgressSink? pfopsItem);
        [PreserveSig] int CopyItems([MarshalAs(UnmanagedType.IUnknown)] object punkItems, IShellItem psiDestinationFolder);
        [PreserveSig] int DeleteItem(IShellItem psiItem, IFileOperationProgressSink? pfopsItem);
        [PreserveSig] int DeleteItems([MarshalAs(UnmanagedType.IUnknown)] object punkItems);
        [PreserveSig] int NewItem(IShellItem psiDestinationFolder, uint dwFileAttributes, [MarshalAs(UnmanagedType.LPWStr)] string pszName, [MarshalAs(UnmanagedType.LPWStr)] string? pszTemplateName, IFileOperationProgressSink? pfopsItem);
        [PreserveSig] int PerformOperations();
        [PreserveSig] int GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool pfAnyOperationsAborted);
    }

    [ComImport, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IFileOperationProgressSink
    {
        [PreserveSig] int StartOperations();
        [PreserveSig] int FinishOperations(int hrResult);
        [PreserveSig] int PreRenameItem(uint dwFlags, IShellItem psiItem, [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName);
        [PreserveSig] int PostRenameItem(uint dwFlags, IShellItem psiItem, [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName, int hrRename, IShellItem? psiNewlyCreated);
        [PreserveSig] int PreMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName);
        [PreserveSig] int PostMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName, int hrMove, IShellItem? psiNewlyCreated);
        [PreserveSig] int PreCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName);
        [PreserveSig] int PostCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName, int hrCopy, IShellItem? psiNewlyCreated);
        [PreserveSig] int PreDeleteItem(uint dwFlags, IShellItem psiItem);
        [PreserveSig] int PostDeleteItem(uint dwFlags, IShellItem psiItem, int hrDelete, IShellItem? psiNewlyCreated);
        [PreserveSig] int PreNewItem(uint dwFlags, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName);
        [PreserveSig] int PostNewItem(uint dwFlags, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName, [MarshalAs(UnmanagedType.LPWStr)] string? pszTemplateName, uint dwFileAttributes, int hrNew, IShellItem? psiNewItem);
        [PreserveSig] int UpdateProgress(uint iWorkTotal, uint iWorkSoFar);
        [PreserveSig] int ResetTimer();
        [PreserveSig] int PauseTimer();
        [PreserveSig] int ResumeTimer();
    }
}
