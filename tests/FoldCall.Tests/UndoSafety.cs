using FoldCall.Core;
using FoldCall.Interop;

internal static class UndoSafety
{
    public static IEnumerable<(string Name, Func<Task> Run)> Cases => OperatingSystem.IsWindows() ? CasesFor(null) : [];

    public static (string Name, Func<Task> Run)[] CasesFor(Func<IFileShell>? create)
    {
        Task Run(Func<Fixture, Task> test) => RunInTemp(test, create);
        return
    [
        ("FC-07: an unchanged move goes home", () => Run(async s =>
        {
            var source = s.File("src/a", "ORIG");
            await s.Move(source);
            Check((await s.Actions.UndoAsync(0)).Error is null && System.IO.File.ReadAllText(source) == "ORIG", "Normal move must undo");
        })),
        ("FC-07: a replacement file at the move destination stays", () => Run(async s =>
        {
            var source = s.File("src/a", "ORIG");
            await s.Move(source);
            System.IO.File.Delete(s.Path("dst/a"));
            s.File("dst/a", "FOREIGN");
            Check((await s.Actions.UndoAsync(0)).Error is not null, "Replacement must be reported");
            Check(System.IO.File.ReadAllText(s.Path("dst/a")) == "FOREIGN" && !System.IO.File.Exists(source), "Replacement must stay");
        })),
        ("FC-07: a replacement directory at the move destination stays", () => Run(async s =>
        {
            var source = s.Dir("src/tree");
            await s.Move(source);
            Directory.Delete(s.Path("dst/tree"));
            s.Dir("dst/tree");
            Check((await s.Actions.UndoAsync(0)).Error is not null && Directory.Exists(s.Path("dst/tree")), "Replacement directory must stay");
        })),
        ("FC-07: into-new-folder keeps a replaced child and retries only the rest", () => Run(async s =>
        {
            var a = s.File("src/a", "a");
            var b = s.File("src/b", "b");
            await s.Actions.MoveIntoNewFolderAsync([a, b], "box", 0);
            System.IO.File.Delete(s.Path("src/box/b"));
            s.File("src/box/b", "FOREIGN");
            Check((await s.Actions.UndoAsync(0)).Error is not null, "Partial undo must be reported");
            Check(System.IO.File.ReadAllText(a) == "a" && System.IO.File.ReadAllText(s.Path("src/box/b")) == "FOREIGN", "Only original a goes home");
            Check((await s.Actions.UndoAsync(0)).Error is not null && s.Actions.History.Count == 1, "Replacement remains pending");
        })),
        ("FC-08: same-size content with restored timestamps stays", () => Run(async s =>
        {
            var source = s.File("src/a", "ORIG");
            await s.Actions.TransferAsync([source], s.Path("dst"), false, "", 0);
            var path = s.Path("dst/a");
            var created = System.IO.File.GetCreationTimeUtc(path);
            var written = System.IO.File.GetLastWriteTimeUtc(path);
            System.IO.File.WriteAllText(path, "NEWW");
            System.IO.File.SetCreationTimeUtc(path, created);
            System.IO.File.SetLastWriteTimeUtc(path, written);
            Check((await s.Actions.UndoAsync(0)).Error is not null && System.IO.File.ReadAllText(path) == "NEWW", "Changed content must stay");
        })),
        ("FC-08: a replacement empty created directory stays", () => Run(async s =>
        {
            var report = await s.Actions.CreateFolderAsync(s.Path("dst"));
            var path = report!.Select!;
            var created = Directory.GetCreationTimeUtc(path);
            Directory.Delete(path);
            Directory.CreateDirectory(path);
            Directory.SetCreationTimeUtc(path, created);
            Check((await s.Actions.UndoAsync(0)).Error is not null && Directory.Exists(path), "Replacement empty folder must stay");
        })),
        ("FC-08: added and modified children survive a copy undo", () => Run(async s =>
        {
            s.File("src/tree/a", "a");
            s.File("src/tree/b", "b");
            await s.Actions.TransferAsync([s.Path("src/tree")], s.Path("dst"), false, "", 0);
            s.File("dst/tree/b", "changed");
            s.File("dst/tree/new", "new");
            Check((await s.Actions.UndoAsync(0)).Error is not null, "Kept files must be reported");
            Check(!System.IO.File.Exists(s.Path("dst/tree/a")) && System.IO.File.ReadAllText(s.Path("dst/tree/b")) == "changed" && System.IO.File.ReadAllText(s.Path("dst/tree/new")) == "new", "Only unchanged child is removed");
        })),
        ("FC-09: a blocked move can be retried", () => Run(async s =>
        {
            var source = s.File("src/a", "a");
            await s.Move(source);
            s.File("src/a", "blocker");
            Check((await s.Actions.UndoAsync(0)).Error is not null, "Blocked move is reported");
            System.IO.File.Delete(source);
            Check((await s.Actions.UndoAsync(0)).Error is null && System.IO.File.Exists(source), "Retry returns original home");
        })),
        ("FC-09: partial move undo retries only the failed item", () => Run(async s =>
        {
            var a = s.File("src/a", "a");
            var b = s.File("src/b", "b");
            await s.Move(a, b);
            s.File("src/b", "blocker");
            Check((await s.Actions.UndoAsync(0)).Error is not null && System.IO.File.Exists(a), "a succeeds while b stays pending");
            s.File("dst/a", "FOREIGN");
            System.IO.File.Delete(b);
            Check((await s.Actions.UndoAsync(0)).Error is null && System.IO.File.ReadAllText(b) == "b", "Retry returns only b");
            Check(System.IO.File.ReadAllText(s.Path("dst/a")) == "FOREIGN", "Completed item is never retried");
        })),
        ("FC-07: an unchanged directory move goes home", () => Run(async s =>
        {
            s.File("src/tree/sub/a", "a");
            await s.Move(s.Path("src/tree"));
            var report = await s.Actions.UndoAsync(0);
            Check(report.Error is null && System.IO.File.ReadAllText(s.Path("src/tree/sub/a")) == "a", "Directory goes home whole: " + report.Error);
        })),
        ("FC-07: a modified moved directory is kept whole", () => Run(async s =>
        {
            s.File("src/tree/sub/a", "a");
            await s.Move(s.Path("src/tree"));
            s.File("dst/tree/sub/a", "changed");
            Check((await s.Actions.UndoAsync(0)).Error is not null && System.IO.File.ReadAllText(s.Path("dst/tree/sub/a")) == "changed", "Modified tree stays");
        })),
        ("FC-08: an unreadable copy is kept and can be retried after release", () => Run(async s =>
        {
            var source = s.File("src/a", "a");
            await s.Actions.TransferAsync([source], s.Path("dst"), false, "", 0);
            using (var locked = new FileStream(s.Path("dst/a"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Check((await s.Actions.UndoAsync(0)).Error is not null && System.IO.File.Exists(s.Path("dst/a")), "Unreadable file stays");
            Check((await s.Actions.UndoAsync(0)).Error is null && !System.IO.File.Exists(s.Path("dst/a")), "Unlocked original can undo");
        })),
        ("FC-08: failed identity capture at recording and undo never falls back to metadata", () => Run(async s =>
        {
            var source = s.File("src/a", "a");
            s.Shell.DenyIdentity = true;
            await s.Actions.TransferAsync([source], s.Path("dst"), false, "", 0);
            Check((await s.Actions.UndoAsync(0)).Error is not null && System.IO.File.Exists(s.Path("dst/a")), "No identity at capture stays pending");
            s.Shell.DenyIdentity = false;
            Check((await s.Actions.UndoAsync(0)).Error is not null, "A later capture cannot replace missing original evidence");
            var moved = s.File("src/b", "b");
            await s.Move(moved);
            s.Shell.DenyIdentity = true;
            Check((await s.Actions.UndoAsync(0)).Error is not null && s.Shell.MoveCalls == 0, "No identity at undo prevents movement");
            s.Shell.DenyIdentity = false;
            Check((await s.Actions.UndoAsync(0)).Error is null && System.IO.File.Exists(moved), "Can retry when identity becomes readable");
        })),
        ("FC-09: partial trash failure retries only the failed original", () => Run(async s =>
        {
            var a = s.File("src/a", "a");
            var b = s.File("src/b", "b");
            await s.Actions.TransferAsync([a, b], s.Path("dst"), false, "", 0);
            s.Shell.RefuseTrash.Add(s.Path("dst/b"));
            var report = await s.Actions.UndoAsync(0);
            Check(report.Error?.Contains("Kept: 1 item", StringComparison.Ordinal) == true && !System.IO.File.Exists(s.Path("dst/a")), "First original is undone and only the refused one is counted as kept");
            s.File("dst/a", "FOREIGN");
            s.Shell.RefuseTrash.Clear();
            Check((await s.Actions.UndoAsync(0)).Error is null && !System.IO.File.Exists(s.Path("dst/b")), "Only refused original is retried");
            Check(System.IO.File.ReadAllText(s.Path("dst/a")) == "FOREIGN", "New occupant of completed path is untouched");
        })),
        ("FC-08: a mixed capture retains the unverified root after undoing the verified one", () => Run(async s =>
        {
            var a = s.File("src/a", "a");
            var b = s.File("src/b", "b");
            s.Shell.Unidentified.Add(s.Path("dst/b"));
            await s.Actions.TransferAsync([a, b], s.Path("dst"), false, "", 0);
            Check((await s.Actions.UndoAsync(0)).Error is not null && !System.IO.File.Exists(s.Path("dst/a")) && System.IO.File.Exists(s.Path("dst/b")), "Only verified root is undone");
            s.Shell.Unidentified.Clear();
            Check((await s.Actions.UndoAsync(0)).Error is not null && s.Actions.History.Latest is CreatedStep, "Missing evidence remains pending");
        })),
        ("FC-07: an unverifiable return between volumes is refused before moving", () => Run(async s =>
        {
            var source = s.File("src/a", "a");
            await s.Move(source);
            s.Shell.RefuseReturn = true;
            Check((await s.Actions.UndoAsync(0)).Error is not null && s.Shell.MoveCalls == 0 && System.IO.File.Exists(s.Path("dst/a")), "Unverifiable return is refused with original intact");
        })),
        ("FC-09: a moved directory blocked by a file at home can be retried", () => Run(async s =>
        {
            s.File("src/tree/a", "a");
            await s.Move(s.Path("src/tree"));
            s.File("src/tree", "blocker");
            Check((await s.Actions.UndoAsync(0)).Error is not null && System.IO.File.ReadAllText(s.Path("src/tree")) == "blocker", "Source file blocks directory return without being touched");
            System.IO.File.Delete(s.Path("src/tree"));
            Check((await s.Actions.UndoAsync(0)).Error is null && System.IO.File.ReadAllText(s.Path("src/tree/a")) == "a", "Directory returns after blocker is released");
        })),
        ("FC-09: concurrent Ctrl+Z is refused and completion preserves a newer step", () => Run(async s =>
        {
            var source = s.File("src/a", "a");
            await s.Move(source);
            s.Shell.PauseMove = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var undo = s.Actions.UndoAsync(0);
            await s.Shell.MoveEntered.Task;
            Check((await s.Actions.UndoAsync(0)).Error is not null && s.Shell.MoveCalls == 1, "A second undo cannot replay the in-flight item");
            var later = new RenamedStep("later", "later2", "Later test step");
            s.Actions.History.Push(later);
            s.Shell.PauseMove.SetResult();
            Check((await undo).Error is null && ReferenceEquals(s.Actions.History.Latest, later) && s.Actions.History.Count == 1, "Completion removes only its own step");
        })),
        ("FC-09: an ambiguous return is a barrier and never runs twice", () => Run(async s =>
        {
            var source = s.File("src/a", "a");
            await s.Move(source);
            s.Shell.AmbiguousMove = true;
            Check((await s.Actions.UndoAsync(0)).Error is not null && s.Actions.History.Latest is UncertainStep, "Ambiguous result stays as a barrier");
            var calls = s.Shell.MoveCalls;
            Check((await s.Actions.UndoAsync(0)).Error is not null && s.Shell.MoveCalls == calls, "Ambiguous work is never repeated");
        }))
    ];
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    public static async Task<bool> CrossVolumeAsync(Func<IFileShell> create)
    {
        if (!OperatingSystem.IsWindows()) return false;
        var root = Directory.CreateTempSubdirectory("foldcall-cross-volume-").FullName;
        string? other = null;
        try
        {
            var drive = DriveInfo.GetDrives().FirstOrDefault(d => OperatingSystem.IsWindows() && d.IsReady && d.DriveType == DriveType.Fixed &&
                UndoIdentity.Capture(d.RootDirectory.FullName) is not null && !UndoIdentity.SameVolume(root, d.RootDirectory.FullName));
            if (drive is null) return false;
            other = Directory.CreateDirectory(System.IO.Path.Combine(drive.RootDirectory.FullName, "foldcall-cross-volume-" + Guid.NewGuid().ToString("N"))).FullName;
            var file = System.IO.Path.Combine(root, "a.txt");
            var folder = Directory.CreateDirectory(System.IO.Path.Combine(root, "tree")).FullName;
            System.IO.File.WriteAllText(file, "ORIG");
            System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "child"), "CHILD");
            var actions = new FileActions(new UndoHistory(), create());
            Check((await actions.TransferAsync([file, folder], other, true, "", 0)).Error is null, "Actual cross-volume move failed");
            Check(!System.IO.File.Exists(file) && !Directory.Exists(folder), "Both originals moved across volumes");
            var report = await actions.UndoAsync(0);
            Check(report.Error is not null && actions.History.Latest is MovedStep { Items.Count: 2 }, "Unverifiable cross-volume return stays pending");
            Check(System.IO.File.ReadAllText(System.IO.Path.Combine(other, "a.txt")) == "ORIG" &&
                System.IO.File.ReadAllText(System.IO.Path.Combine(other, "tree", "child")) == "CHILD" &&
                !System.IO.File.Exists(file) && !Directory.Exists(folder), "Undo refused before touching either destination");
            return true;
        }
        finally
        {
            Directory.Delete(root, true);
            if (other is not null) Directory.Delete(other, true);
        }
    }

    private static async Task RunInTemp(Func<Fixture, Task> test, Func<IFileShell>? create)
    {
        var root = Directory.CreateTempSubdirectory("foldcall-safety-").FullName;
        var fixture = new Fixture(root, create);
        try { await test(fixture); }
        finally
        {
            while (fixture.Actions.History.Latest is { } step) fixture.Actions.History.Complete(step, null);
            Directory.Delete(root, true);
        }
    }

    private sealed class FaultShell(IFileShell inner, Func<IReadOnlyList<string>, Task<string?>> trash) : IFileShell
    {
        public bool DenyIdentity { get; set; }
        public HashSet<string> RefuseTrash { get; } = new(PathResolver.Comparer);
        public HashSet<string> Unidentified { get; } = new(PathResolver.Comparer);
        public bool AmbiguousMove { get; set; }
        public bool RefuseReturn { get; set; }
        public int MoveCalls { get; private set; }
        public TaskCompletionSource? PauseMove { get; set; }
        public TaskCompletionSource MoveEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Func<string, string?>? CaptureIdentity => inner.CaptureIdentity is { } capture ? p => DenyIdentity || Unidentified.Contains(p) ? null : capture(p) : null;
        public bool CanRestore => false;
        public bool CanVerifyMoveBack(MovedItem item) => !RefuseReturn && inner.CanVerifyMoveBack(item);
        public Task<(IReadOnlyList<TransferredItem> Done, IReadOnlyList<string> Errors, IReadOnlyList<MissedItem> Missed)> TransferAsync(
            IReadOnlyList<string> sources, string target, bool move, nint owner, bool keepBoth = false) => inner.TransferAsync(sources, target, move, owner, keepBoth);
        public async Task<string?> MoveBackAsync(IReadOnlyList<MovedItem> items, nint owner)
        {
            MoveCalls++;
            if (PauseMove is { } pause)
            {
                MoveEntered.TrySetResult();
                await pause.Task;
            }
            if (AmbiguousMove)
            {
                // Simulate a partial cross-volume return: neither path has the captured identity afterwards.
                foreach (var item in items)
                {
                    System.IO.File.Copy(item.To, item.From);
                    System.IO.File.Delete(item.To);
                }
                return "Ambiguous result for test";
            }
            return await inner.MoveBackAsync(items, owner);
        }
        public Task<string?> TrashAsync(IReadOnlyList<string> paths, nint owner) => paths.Any(RefuseTrash.Contains)
            ? Task.FromResult<string?>("Refused for test") : trash(paths);
        public bool MayDeleteForGood(string path) => false;
        public Task<IReadOnlyList<string>> RestoreAsync(IReadOnlyList<string> paths, DateTime atUtc) => Task.FromResult<IReadOnlyList<string>>([]);
    }

    private sealed class Fixture
    {
        private readonly string _root;
        public FileActions Actions { get; }
        public FaultShell Shell { get; }
        public Fixture(string root, Func<IFileShell>? create)
        {
            _root = root;
            Dir("src"); Dir("dst"); Dir("bin");
            string? Trash(IReadOnlyList<string> paths)
            {
                foreach (var path in paths)
                {
                    var target = Path("bin/" + Guid.NewGuid().ToString("N"));
                    if (Directory.Exists(path)) Directory.Move(path, target);
                    else System.IO.File.Move(path, target);
                }
                return null;
            }
            var plain = new PlainFileShell(Trash, identity: OperatingSystem.IsWindows() ? UndoIdentity.Capture : null);
            Shell = new FaultShell(create?.Invoke() ?? plain, paths => Task.Run(() => Trash(paths)));
            Actions = new FileActions(new UndoHistory(), Shell);
        }
        public string Path(string relative) => System.IO.Path.Combine(_root, relative.Replace('/', System.IO.Path.DirectorySeparatorChar));
        public string Dir(string relative) => Directory.CreateDirectory(Path(relative)).FullName;
        public string File(string relative, string content)
        {
            var path = Path(relative);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            System.IO.File.WriteAllText(path, content);
            return path;
        }
        public Task<FileReport> Move(params string[] paths) => Actions.TransferAsync(paths, Path("dst"), true, "", 0);
    }
}
