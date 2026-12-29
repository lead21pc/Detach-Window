using System.Diagnostics;
using static FoldCall.Core.Texts;

namespace FoldCall.Core;

public sealed record DirectoryLoadResult(
    string Directory,
    IReadOnlyList<FileEntry> Entries,
    string? ErrorMessage);

public sealed record FileOperationResult(
    int SucceededCount,
    IReadOnlyList<string> Errors,
    IReadOnlyList<TransferredItem> Transferred)
{
    /// <summary>Where the items arrived, a folder that was only partly copied too.</summary>
    public IReadOnlyList<string> CreatedPaths => Transferred.Select(t => t.To).ToList();
}

public static class FileOperationService
{
    public static Task<DirectoryLoadResult> EnumerateDirectoryAsync(string directory, CancellationToken ct)
    {
        return Task.Run(() =>
        {
            if (PathResolver.IsThisPc(directory))
                return new DirectoryLoadResult(directory, Drives(), null);
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                return new DirectoryLoadResult(directory, Array.Empty<FileEntry>(), Tr("Directory not found: {0}", directory));

            try
            {
                var info = new DirectoryInfo(directory);
                var list = new List<FileEntry>();

                foreach (var item in info.EnumerateFileSystemInfos("*", SearchOption.TopDirectoryOnly))
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        list.Add(ToEntry(item));
                    }
                    catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                    {
                        // Skip inaccessible individual entries without failing the entire folder.
                    }
                }

                return new DirectoryLoadResult(directory, list, ErrorMessage: null);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or ArgumentException)
            {
                return new DirectoryLoadResult(directory, Array.Empty<FileEntry>(), ex.Message);
            }
        }, ct);
    }

    internal static bool IsHidden(FileSystemInfo item) => (item.Attributes & FileAttributes.Hidden) != 0;

    /// <summary>A file or folder as a list shows it. A file that is gone meanwhile throws.</summary>
    internal static FileEntry ToEntry(FileSystemInfo item, string? within = null)
    {
        if (item is DirectoryInfo dir)
            return new FileEntry(dir.FullName, dir.Name, IsDirectory: true, SizeBytes: 0, ModifiedUtc: dir.LastWriteTimeUtc,
                TypeLabel: Tr("File folder"), Extension: string.Empty, IsHidden: IsHidden(dir), Within: within);

        var file = (FileInfo)item;
        var ext = file.Extension;
        var typeLabel = string.IsNullOrEmpty(ext) ? Tr("File") : Tr("{0} File", ext.TrimStart('.').ToUpperInvariant());
        return new FileEntry(file.FullName, file.Name, IsDirectory: false, SizeBytes: file.Length, ModifiedUtc: file.LastWriteTimeUtc,
            TypeLabel: typeLabel, Extension: ext, IsHidden: IsHidden(file), Within: within);
    }

    /// <summary>The drives that are ready, named as Explorer names them, with the space that is left.</summary>
    public static List<FileEntry> Drives()
    {
        var drives = new List<FileEntry>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady)
                    continue;
                var letter = drive.Name.Length > 1 ? drive.Name.TrimEnd('\\', '/') : drive.Name;
                var kind = drive.DriveType switch
                {
                    DriveType.Removable => Tr("USB Drive"),
                    DriveType.Network => Tr("Network Drive"),
                    DriveType.CDRom => Tr("CD Drive"),
                    _ => Tr("Local Disk")
                };
                var label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? kind : drive.VolumeLabel;
                var name = OperatingSystem.IsWindows() ? $"{label} ({letter})" : drive.Name;
                var space = Tr("{0} free of {1}", FormatBytes(drive.AvailableFreeSpace), FormatBytes(drive.TotalSize));
                drives.Add(new FileEntry(drive.Name, name, IsDirectory: true, 0, DateTime.MinValue, kind, string.Empty, Note: space));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A drive that is going away, or that the user may not read.
            }
        }

        return drives;
    }

    private static string FormatBytes(long bytes) =>
        bytes >= 1L << 40 ? $"{bytes / (double)(1L << 40):0.#} TB" : bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.#} GB" : $"{bytes / (double)(1L << 20):0} MB";

    public static List<FileEntry> FilterAndSort(
        IEnumerable<FileEntry> entries,
        string? filter,
        SortField sortField,
        bool ascending,
        bool showHidden = true)
    {
        var query = showHidden ? entries : entries.Where(e => !e.IsHidden);
        if (!string.IsNullOrWhiteSpace(filter))
        {
            var search = SearchQuery.Parse(filter);
            query = query.Where(e => search.Matches(e.Name));
        }

        IOrderedEnumerable<FileEntry> ordered = query.OrderByDescending(e => e.IsDirectory);
        ordered = (sortField, ascending) switch
        {
            (SortField.Name, true) => ordered.ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase),
            (SortField.Name, false) => ordered.ThenByDescending(e => e.Name, StringComparer.CurrentCultureIgnoreCase),
            (SortField.ModifiedUtc, true) => ordered.ThenBy(e => e.ModifiedUtc).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase),
            (SortField.ModifiedUtc, false) => ordered.ThenByDescending(e => e.ModifiedUtc).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase),
            (SortField.Type, true) => ordered.ThenBy(e => e.TypeLabel, StringComparer.CurrentCultureIgnoreCase).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase),
            (SortField.Type, false) => ordered.ThenByDescending(e => e.TypeLabel, StringComparer.CurrentCultureIgnoreCase).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase),
            (SortField.Size, true) => ordered.ThenBy(e => e.SizeBytes).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase),
            (SortField.Size, false) => ordered.ThenByDescending(e => e.SizeBytes).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase),
            (SortField.Folder, true) => ordered.ThenBy(e => e.Within ?? "", StringComparer.CurrentCultureIgnoreCase).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase),
            (SortField.Folder, false) => ordered.ThenByDescending(e => e.Within ?? "", StringComparer.CurrentCultureIgnoreCase).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase),
            _ => ordered.ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
        };

        return ordered.ToList();
    }

    public static Task<FileOperationResult> CopyItemsAsync(
        IReadOnlyList<string> sources,
        string targetDirectory,
        CancellationToken ct)
    {
        return Task.Run(() =>
        {
            var errors = new List<string>();
            var created = new List<TransferredItem>();
            var ok = 0;

            if (!Directory.Exists(targetDirectory))
            {
                errors.Add(Tr("Target folder does not exist: {0}", targetDirectory));
                return new FileOperationResult(0, errors, created);
            }

            foreach (var src in sources.Distinct(PathResolver.Comparer))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    if (File.Exists(src))
                    {
                        var dest = GetUniqueDestinationPath(targetDirectory, Path.GetFileName(src), isDirectory: false);
                        File.Copy(src, dest, overwrite: false);
                        created.Add(new(src, dest));
                        ok++;
                    }
                    else if (Directory.Exists(src))
                    {
                        if (IsReparsePoint(src))
                        {
                            errors.Add(Tr("Skipped symlink/junction '{0}'.", PathResolver.NameOf(src)));
                            continue;
                        }

                        if (IsInsideItself(src, targetDirectory))
                        {
                            errors.Add(Tr("Cannot copy '{0}' into itself or a subfolder.", Path.GetFileName(src)));
                            continue;
                        }

                        var dest = GetUniqueDestinationPath(targetDirectory, PathResolver.NameOf(src), isDirectory: true);
                        var outcome = new DirectoryCopyOutcome();
                        try
                        {
                            CopyDirectoryRecursive(src, dest, outcome, errors, ct);
                        }
                        finally
                        {
                            if (Directory.Exists(dest))
                                created.Add(new(src, dest));
                        }

                        if (outcome.FailedCount == 0)
                            ok++;
                    }
                    else
                    {
                        errors.Add(Tr("Source not found: {0}", src));
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    errors.Add($"{Path.GetFileName(src)}: {ex.Message}");
                }
            }

            return new FileOperationResult(ok, errors, created);
        }, ct);
    }

    public static Task<FileOperationResult> MoveItemsAsync(
        IReadOnlyList<string> sources,
        string targetDirectory,
        CancellationToken ct)
    {
        return Task.Run(() =>
        {
            var errors = new List<string>();
            var created = new List<TransferredItem>();
            var ok = 0;

            if (!Directory.Exists(targetDirectory))
            {
                errors.Add(Tr("Target folder does not exist: {0}", targetDirectory));
                return new FileOperationResult(0, errors, created);
            }

            var normTarget = WorkspaceCoordinator.NormalizeDirectory(targetDirectory);

            foreach (var src in sources.Distinct(PathResolver.Comparer))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(src));
                    if (WorkspaceCoordinator.PathsEqual(parent, normTarget))
                    {
                        // Moving onto the same folder is a no-op.
                        continue;
                    }

                    if (File.Exists(src))
                    {
                        var dest = GetUniqueDestinationPath(normTarget, Path.GetFileName(src), isDirectory: false);
                        MoveFileCrossVolumeSafe(src, dest);
                        created.Add(new(src, dest));
                        ok++;
                    }
                    else if (Directory.Exists(src))
                    {
                        if (IsInsideItself(src, normTarget))
                        {
                            errors.Add(Tr("Cannot move '{0}' into itself or a subfolder.", Path.GetFileName(src)));
                            continue;
                        }

                        var dest = GetUniqueDestinationPath(normTarget, PathResolver.NameOf(src), isDirectory: true);
                        var moved = false;
                        try
                        {
                            moved = MoveDirectoryCrossVolumeSafe(src, dest, errors, ct);
                        }
                        finally
                        {
                            if (Directory.Exists(dest))
                                created.Add(new(src, dest));
                        }

                        if (moved)
                            ok++;
                    }
                    else
                    {
                        errors.Add(Tr("Source not found: {0}", src));
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    errors.Add($"{Path.GetFileName(src)}: {ex.Message}");
                }
            }

            return new FileOperationResult(ok, errors, created);
        }, ct);
    }

    public static bool RenameItem(string fullPath, string newName, out string? newFullPath, out string? error) =>
        RenameItem(fullPath, newName, out newFullPath, out error, out _);

    /// <param name="mayBeInUse">
    /// It failed as Windows fails when a program holds the item, or for a folder anything inside it: a file in use, a
    /// locked part, or for a folder the same "access denied" that a missing right gives.
    /// </param>
    public static bool RenameItem(string fullPath, string newName, out string? newFullPath, out string? error, out bool mayBeInUse) =>
        RenameItem(fullPath, newName, out newFullPath, out error, out mayBeInUse, move: null);

    /// <param name="move">Moves one item, a folder when the last is true, without replacing; tests make it fail.</param>
    internal static bool RenameItem(string fullPath, string newName, out string? newFullPath, out string? error, out bool mayBeInUse, Action<string, string, bool>? move)
    {
        move ??= (from, to, isDirectory) =>
        {
            if (isDirectory)
                Directory.Move(from, to);
            else
                File.Move(from, to);
        };
        newFullPath = null;
        error = null;
        mayBeInUse = false;

        var trimmed = newName.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            error = Tr("Invalid file or folder name.");
            return false;
        }

        var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(fullPath));
        if (string.IsNullOrEmpty(parent))
        {
            error = Tr("Cannot rename a root drive.");
            return false;
        }

        var candidate = Path.Combine(parent, trimmed);
        if (string.Equals(fullPath, candidate, StringComparison.Ordinal))
        {
            newFullPath = fullPath;
            return true;
        }

        // Allow case-only rename where names ignore case (Windows, macOS) via intermediate temp name when needed.
        var caseOnly = string.Equals(fullPath, candidate, PathResolver.Comparison);
        if (!caseOnly && (File.Exists(candidate) || Directory.Exists(candidate)))
        {
            error = Tr("An item named '{0}' already exists.", trimmed);
            return false;
        }

        string? strandedAt = null;
        try
        {
            var isDirectory = Directory.Exists(fullPath);
            if (!isDirectory && !File.Exists(fullPath))
            {
                error = Tr("Item no longer exists.");
                return false;
            }

            if (caseOnly)
            {
                var tmp = Path.Combine(parent, $".rename_{Guid.NewGuid():N}");
                move(fullPath, tmp, isDirectory);
                try
                {
                    move(tmp, candidate, isDirectory);
                }
                catch (Exception ex) when (IsMoveFailure(ex))
                {
                    // Back under its own name, so that no temporary name is left behind.
                    try
                    {
                        move(tmp, fullPath, isDirectory);
                    }
                    catch (Exception back) when (IsMoveFailure(back))
                    {
                        strandedAt = tmp;
                    }

                    throw;
                }
            }
            else
            {
                move(fullPath, candidate, isDirectory);
            }

            newFullPath = candidate;
            return true;
        }
        catch (Exception ex) when (IsMoveFailure(ex))
        {
            error = strandedAt is null ? ex.Message : $"{ex.Message}\n{Tr("'{0}' is now at {1}.", PathResolver.NameOf(fullPath), strandedAt)}";
            mayBeInUse = MayBeInUse(ex, fullPath);
            return false;
        }
    }

    private static bool IsMoveFailure(Exception ex) => ex is IOException or UnauthorizedAccessException or ArgumentException;

    /// <summary>
    /// A move failed as Windows fails when a program holds the item, or for a folder anything inside it: a file in use, a
    /// locked part, or for a folder the same "access denied" that a missing right gives.
    /// </summary>
    internal static bool MayBeInUse(Exception ex, string path) =>
        ex.HResult is HrSharingViolation or HrLockViolation || (ex.HResult == HrAccessDenied && Directory.Exists(path));

    private const int HrSharingViolation = unchecked((int)0x80070020), HrLockViolation = unchecked((int)0x80070021), HrAccessDenied = unchecked((int)0x80070005);

    public static bool CreateNewFolder(string parentDirectory, string baseName, out string? createdPath, out string? error)
    {
        createdPath = null;
        error = null;

        if (!Directory.Exists(parentDirectory))
        {
            error = Tr("Parent folder does not exist.");
            return false;
        }

        var cleanBase = string.IsNullOrWhiteSpace(baseName) ? Tr("New folder") : baseName.Trim();
        var candidate = Path.Combine(parentDirectory, cleanBase);
        var index = 2;
        while (Directory.Exists(candidate) || File.Exists(candidate))
        {
            candidate = Path.Combine(parentDirectory, $"{cleanBase} ({index++})");
        }

        try
        {
            Directory.CreateDirectory(candidate);
            createdPath = candidate;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            error = ex.Message;
            return false;
        }
    }

    public static bool OpenDefault(string fullPath, out string? error)
    {
        // Elsewhere, .NET would run any file marked as executable; a double click should only open it.
        var info = OperatingSystem.IsWindows()
            ? new ProcessStartInfo(fullPath) { UseShellExecute = true }
            : new ProcessStartInfo(OperatingSystem.IsMacOS() ? "open" : "xdg-open", [fullPath]);
        info.WorkingDirectory = Path.GetDirectoryName(fullPath) ?? string.Empty;
        return TryStart(info, out error);
    }

    /// <summary>Shows the item in the file manager of the system: Explorer, Finder, or the Linux desktop's own.</summary>
    public static bool OpenInExplorer(string path, bool selectItem, out string? error)
    {
        if (OperatingSystem.IsWindows())
        {
            var args = selectItem ? $"/select,\"{path}\"" : $"\"{path}\"";
            return TryStart(new ProcessStartInfo("explorer.exe", args) { UseShellExecute = true }, out error);
        }

        if (OperatingSystem.IsMacOS())
            return TryStart(new ProcessStartInfo("open", selectItem ? ["-R", path] : [path]), out error);

        if (selectItem &&
            TryStart(new ProcessStartInfo("dbus-send",
            [
                "--session", "--print-reply", "--dest=org.freedesktop.FileManager1", "/org/freedesktop/FileManager1",
                "org.freedesktop.FileManager1.ShowItems", $"array:string:{new Uri(path).AbsoluteUri}", "string:"
            ]) { RedirectStandardOutput = true, RedirectStandardError = true }, out _, waitForSuccess: true))
        {
            error = null;
            return true;
        }

        var directory = selectItem ? Path.GetDirectoryName(path) ?? path : path;
        return TryStart(new ProcessStartInfo("xdg-open", [directory]), out error);
    }

    private static bool TryStart(ProcessStartInfo info, out string? error, bool waitForSuccess = false)
    {
        error = null;
        try
        {
            using var process = Process.Start(info);
            return !waitForSuccess || (process is not null && process.WaitForExit(5000) && process.ExitCode == 0);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static string SummarizeErrors(IReadOnlyList<string> errors, int maxLines = 5)
    {
        var lines = errors.Take(maxLines).ToList();
        if (errors.Count > maxLines)
            lines.Add(Tr("...and {0} more.", errors.Count - maxLines));
        return string.Join(Environment.NewLine, lines);
    }

    public static string FormatSize(FileEntry entry) => entry.IsDirectory ? string.Empty : FormatSize(entry.SizeBytes);

    /// <summary>
    /// What the status line adds for the chosen items: how many, and how much their files hold together. The size of a
    /// folder is not known without going through it, so chosen folders are named apart and left out of the total.
    /// </summary>
    public static string DescribeSelection(IReadOnlyCollection<FileEntry> selected)
    {
        if (selected.Count == 0)
            return string.Empty;
        var files = selected.Where(e => !e.IsDirectory).ToList();
        if (files.Count == 0)
            return Tr(" | {0} selected", selected.Count);
        var total = FormatSize(files.Sum(e => e.SizeBytes));
        return files.Count == selected.Count
            ? Tr(" | {0} selected, {1}", selected.Count, total)
            : Tr(" | {0} selected, {1} in {2} file(s); folders not counted", selected.Count, total, files.Count);
    }

    /// <summary>Whether some of these were found below the open folder, so that their names alone would not say where they are.</summary>
    public static bool NamesNeedFolders(IEnumerable<FileEntry> entries) => entries.Any(e => !string.IsNullOrEmpty(e.Within));

    /// <summary>
    /// One line for each item, in the order given: its name, or for one found below the open folder its way from there,
    /// such as <c>Client A\Invoice.pdf</c>. Nothing of the path above the open folder is in it.
    /// </summary>
    public static string NamesText(IEnumerable<FileEntry> entries) =>
        string.Join(Environment.NewLine, entries.Select(e => string.IsNullOrEmpty(e.Within) ? e.Name : Path.Combine(e.Within, e.Name)));

    public static string FormatSize(long bytes)
    {
        if (bytes < 1024)
            return $"{bytes} B";
        if (bytes < 1024 * 1024)
            return $"{bytes / 1024.0:F1} KB";
        if (bytes < 1024L * 1024 * 1024)
            return $"{bytes / (1024.0 * 1024.0):F1} MB";
        return $"{bytes / (1024.0 * 1024.0 * 1024.0):F2} GB";
    }

    public static string GetUniqueDestinationPath(string targetDirectory, string fileName, bool isDirectory)
    {
        var candidate = Path.Combine(targetDirectory, fileName);
        if (!File.Exists(candidate) && !Directory.Exists(candidate))
            return candidate;

        var stem = isDirectory ? fileName : Path.GetFileNameWithoutExtension(fileName);
        var ext = isDirectory ? string.Empty : Path.GetExtension(fileName);

        candidate = Path.Combine(targetDirectory, $"{stem} - Copy{ext}");
        var index = 2;
        while (File.Exists(candidate) || Directory.Exists(candidate))
        {
            candidate = Path.Combine(targetDirectory, $"{stem} - Copy ({index++}){ext}");
        }

        return candidate;
    }

    public static bool IsSameOrDescendantDirectory(string sourceDirectory, string candidateTarget)
    {
        var src = WorkspaceCoordinator.NormalizeDirectory(sourceDirectory);
        var dst = WorkspaceCoordinator.NormalizeDirectory(candidateTarget);
        if (string.Equals(src, dst, PathResolver.Comparison))
            return true;

        var prefix = src.EndsWith(Path.DirectorySeparatorChar)
            ? src
            : src + Path.DirectorySeparatorChar;
        return dst.StartsWith(prefix, PathResolver.Comparison);
    }

    /// <summary>
    /// Dropping within one drive moves, otherwise it copies; Ctrl always copies, and so does a source that only offers copies.
    /// </summary>
    public static bool ShouldMoveOnDrop(IEnumerable<string> sources, string targetDirectory, bool copyRequested, bool sourceAllowsMove)
    {
        if (copyRequested || !sourceAllowsMove)
            return false;

        return PathResolver.VolumesOf(sources.Append(targetDirectory)).Distinct(PathResolver.Comparer).Count() <= 1;
    }

    /// <summary>Also catches a target that leads back into the source through a symlink or junction.</summary>
    private static bool IsInsideItself(string sourceDirectory, string targetDirectory)
    {
        if (IsSameOrDescendantDirectory(sourceDirectory, targetDirectory))
            return true;

        // Moving a link moves only the link, wherever it points.
        return !IsReparsePoint(sourceDirectory) &&
               IsSameOrDescendantDirectory(PathResolver.ResolveLinks(sourceDirectory), PathResolver.ResolveLinks(targetDirectory));
    }

    private static bool IsReparsePoint(string path)
    {
        try
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        catch
        {
            return false;
        }
    }

    private sealed class DirectoryCopyOutcome
    {
        /// <summary>Source files and directories that now exist at the destination; parents come before children.</summary>
        public List<string> CopiedFiles { get; } = new();
        public List<string> CopiedDirectories { get; } = new();
        public int FailedCount { get; set; }
        public int SkippedLinkCount { get; set; }
    }

    private static void CopyDirectoryRecursive(
        string sourceDir,
        string destDir,
        DirectoryCopyOutcome outcome,
        List<string> errors,
        CancellationToken ct)
    {
        List<string> files;
        List<string> directories;
        try
        {
            Directory.CreateDirectory(destDir);
            files = Directory.EnumerateFiles(sourceDir).ToList();
            directories = Directory.EnumerateDirectories(sourceDir).ToList();
        }
        catch (Exception ex) when (IsItemFailure(ex))
        {
            outcome.FailedCount++;
            errors.Add($"{Path.GetFileName(sourceDir)}: {ex.Message}");
            return;
        }

        outcome.CopiedDirectories.Add(sourceDir);

        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                File.Copy(file, Path.Combine(destDir, Path.GetFileName(file)), overwrite: false);
                outcome.CopiedFiles.Add(file);
            }
            catch (Exception ex) when (IsItemFailure(ex))
            {
                // One locked or unreadable file must not stop the rest of the folder.
                outcome.FailedCount++;
                errors.Add($"{Path.GetFileName(file)}: {ex.Message}");
            }
        }

        foreach (var dir in directories)
        {
            ct.ThrowIfCancellationRequested();
            if (IsReparsePoint(dir))
            {
                outcome.SkippedLinkCount++;
                errors.Add(Tr("Skipped symlink/junction '{0}'.", Path.GetFileName(dir)));
                continue;
            }

            CopyDirectoryRecursive(dir, Path.Combine(destDir, Path.GetFileName(dir)), outcome, errors, ct);
        }
    }

    /// <summary>True for failures limited to one item. A full disk fails every later item too, so it stops the operation.</summary>
    private static bool IsItemFailure(Exception ex)
    {
        const int hrHandleDiskFull = unchecked((int)0x80070027);
        const int hrDiskFull = unchecked((int)0x80070070);
        return ex is UnauthorizedAccessException ||
               (ex is IOException && ex.HResult is not (hrHandleDiskFull or hrDiskFull));
    }

    private static void MoveFileCrossVolumeSafe(string src, string dest)
    {
        if (string.Equals(PathResolver.VolumeOf(src), PathResolver.VolumeOf(dest), PathResolver.Comparison))
        {
            File.Move(src, dest);
            return;
        }

        File.Copy(src, dest, overwrite: false);
        try
        {
            DeleteFileEvenIfReadOnly(src);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException(Tr("Copied, but the original could not be removed: {0}", ex.Message), ex);
        }
    }

    private static bool MoveDirectoryCrossVolumeSafe(string src, string dest, List<string> errors, CancellationToken ct)
    {
        if (string.Equals(PathResolver.VolumeOf(src), PathResolver.VolumeOf(dest), PathResolver.Comparison))
        {
            Directory.Move(src, dest);
            return true;
        }

        if (IsReparsePoint(src))
        {
            errors.Add(Tr("Cannot move symlink/junction '{0}' across volumes.", PathResolver.NameOf(src)));
            return false;
        }

        return MoveDirectoryByCopy(src, dest, errors, ct);
    }

    /// <summary>
    /// Copies the folder, then removes the source only if everything was copied. Only items that were copied are
    /// removed, so files added to the source in the meantime are kept.
    /// </summary>
    internal static bool MoveDirectoryByCopy(string src, string dest, List<string> errors, CancellationToken ct)
    {
        var name = PathResolver.NameOf(src);
        var outcome = new DirectoryCopyOutcome();
        CopyDirectoryRecursive(src, dest, outcome, errors, ct);
        if (outcome.FailedCount > 0 || outcome.SkippedLinkCount > 0)
        {
            errors.Add(Tr("Source '{0}' was not deleted because some items were not copied.", name));
            return false;
        }

        var allRemoved = true;
        foreach (var file in outcome.CopiedFiles)
            allRemoved &= TryRemoveMovedItem(file, DeleteFileEvenIfReadOnly, errors);

        // A folder that still holds a file cannot be removed; the file itself has already been reported.
        for (var i = outcome.CopiedDirectories.Count - 1; i >= 0; i--)
        {
            var dir = outcome.CopiedDirectories[i];
            if (allRemoved || !Directory.EnumerateFileSystemEntries(dir).Any())
                allRemoved &= TryRemoveMovedItem(dir, DeleteEmptyDirectoryEvenIfReadOnly, errors);
        }

        return allRemoved;
    }

    private static bool TryRemoveMovedItem(string path, Action<string> remove, List<string> errors)
    {
        try
        {
            remove(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            errors.Add(Tr("{0}: copied, but the original could not be removed: {1}", Path.GetFileName(path), ex.Message));
            return false;
        }
    }

    private static void DeleteFileEvenIfReadOnly(string path) => DeleteEvenIfReadOnly(path, File.Delete);

    private static void DeleteEmptyDirectoryEvenIfReadOnly(string path) =>
        DeleteEvenIfReadOnly(path, p => Directory.Delete(p, recursive: false));

    private static void DeleteEvenIfReadOnly(string path, Action<string> delete)
    {
        var attributes = File.GetAttributes(path);
        if ((attributes & FileAttributes.ReadOnly) == 0)
        {
            delete(path);
            return;
        }

        // Windows refuses to delete read-only items (for example the objects inside .git).
        File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
        try
        {
            delete(path);
        }
        catch
        {
            File.SetAttributes(path, attributes);
            throw;
        }
    }
}
