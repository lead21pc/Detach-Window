using FoldCall.Core;
using FoldCall.Interop;

namespace FoldCall.Platform;

/// <summary>
/// The file work of this computer for <see cref="FileActions"/>. On Windows it goes through Windows' own file operation,
/// so copies have Explorer's progress window and its question when a name is taken, and through its Recycle Bin.
/// </summary>
public static class DesktopFileShell
{
    public static IFileShell Create() => OperatingSystem.IsWindows()
        ? new WindowsShell()
        : new PlainFileShell(paths => Trash.TryMove(paths, IntPtr.Zero, out var error) ? null : error ?? "", Trash.MayDeleteForGood);

    private sealed class WindowsShell : IFileShell
    {
        public Func<string, string?>? CaptureIdentity => OperatingSystem.IsWindows() ? UndoIdentity.Capture : null;
        public bool CanVerifyMoveBack(MovedItem item) => OperatingSystem.IsWindows() &&
            Path.GetDirectoryName(item.From) is { } parent && UndoIdentity.SameVolume(item.To, parent);
        public bool CanRestore => true;

        public Task<(IReadOnlyList<TransferredItem> Done, IReadOnlyList<string> Errors, IReadOnlyList<MissedItem> Missed)> TransferAsync(IReadOnlyList<string> sources, string target, bool move, nint owner, bool keepBoth = false) =>
            OnStaThread(() => OperatingSystem.IsWindows() ? ShellFileOperation.Transfer(sources, target, move, owner, keepBoth) : ([], [], []));

        public Task<string?> MoveBackAsync(IReadOnlyList<MovedItem> items, nint owner) => OnStaThread(() =>
        {
            string? error = null;
            if (OperatingSystem.IsWindows())
                ShellInterop.Transfer(items.Select(i => i.To).ToList(), items.Select(i => i.From).ToList(), move: true, owner, out error);
            return error;
        });

        public Task<string?> TrashAsync(IReadOnlyList<string> paths, nint owner) =>
            OnStaThread(() => Trash.TryMove(paths, owner, out var error) ? null : error ?? "");

        public bool MayDeleteForGood(string path) => Trash.MayDeleteForGood(path);

        public Task<IReadOnlyList<string>> RestoreAsync(IReadOnlyList<string> paths, DateTime atUtc) => OnStaThread(() =>
            OperatingSystem.IsWindows() ? (IReadOnlyList<string>)RecycleBin.Restore(paths, atUtc, RecycleBin.FolderFor) : []);

        public Task<IReadOnlyList<ItemUser>> WhoUsesAsync(string path) => Task.Run(() =>
            OperatingSystem.IsWindows() ? ItemUsers.Find(path, ItemUsers.DefaultBudget) : []);
    }

    /// <summary>Windows' file operations and their dialogs want a thread of their own that is ready for COM.</summary>
    private static Task<T> OnStaThread<T>(Func<T> work)
    {
        if (!OperatingSystem.IsWindows())
            return Task.Run(work);

        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                done.SetResult(work());
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        }) { IsBackground = true, Name = "File work" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }
}
