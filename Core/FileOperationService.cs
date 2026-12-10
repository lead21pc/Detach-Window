using System.Diagnostics;

namespace FolderWorkspace.Core;

public sealed record DirectoryLoadResult(
    string Directory,
    IReadOnlyList<FileEntry> Entries,
    string? ErrorMessage);

public sealed record FileOperationResult(
    int SucceededCount,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> CreatedPaths);

public static class FileOperationService
{
    public static Task<DirectoryLoadResult> EnumerateDirectoryAsync(string directory, CancellationToken ct)
    {
        return Task.Run(() =>
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                return new DirectoryLoadResult(directory, Array.Empty<FileEntry>(), $"Directory not found: {directory}");

            try
            {
                var info = new DirectoryInfo(directory);
                var list = new List<FileEntry>();

                foreach (var item in info.EnumerateFileSystemInfos("*", SearchOption.TopDirectoryOnly))
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        if (item is DirectoryInfo dir)
                        {
                            list.Add(new FileEntry(
                                dir.FullName,
                                dir.Name,
                                IsDirectory: true,
                                SizeBytes: 0,
                                ModifiedUtc: dir.LastWriteTimeUtc,
                                TypeLabel: "File folder",
                                Extension: string.Empty));
                        }
                        else if (item is FileInfo file)
                        {
                            var ext = file.Extension;
                            var typeLabel = string.IsNullOrEmpty(ext)
                                ? "File"
                                : $"{ext.TrimStart('.').ToUpperInvariant()} File";

                            list.Add(new FileEntry(
                                file.FullName,
                                file.Name,
                                IsDirectory: false,
                                SizeBytes: file.Length,
                                ModifiedUtc: file.LastWriteTimeUtc,
                                TypeLabel: typeLabel,
                                Extension: ext));
                        }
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

    public static List<FileEntry> FilterAndSort(
        IEnumerable<FileEntry> entries,
        string? filter,
        SortField sortField,
        bool ascending)
    {
        var query = entries;
        if (!string.IsNullOrWhiteSpace(filter))
        {
            var term = filter.Trim();
            query = query.Where(e => e.Name.Contains(term, StringComparison.OrdinalIgnoreCase));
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
            var created = new List<string>();
            var ok = 0;

            if (!Directory.Exists(targetDirectory))
            {
                errors.Add($"Target folder does not exist: {targetDirectory}");
                return new FileOperationResult(0, errors, created);
            }

            foreach (var src in sources.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    if (File.Exists(src))
                    {
                        var dest = GetUniqueDestinationPath(targetDirectory, Path.GetFileName(src), isDirectory: false);
                        File.Copy(src, dest, overwrite: false);
                        created.Add(dest);
                        ok++;
                    }
                    else if (Directory.Exists(src))
                    {
                        if (IsReparsePoint(src))
                        {
                            errors.Add($"Skipped symlink/junction '{Path.GetFileName(src.TrimEnd('\\', '/'))}'.");
                            continue;
                        }

                        if (IsSameOrDescendantDirectory(src, targetDirectory))
                        {
                            errors.Add($"Cannot copy '{Path.GetFileName(src)}' into itself or a subfolder.");
                            continue;
                        }

                        var dest = GetUniqueDestinationPath(targetDirectory, Path.GetFileName(src.TrimEnd('\\', '/')), isDirectory: true);
                        CopyDirectoryRecursive(src, dest, errors, ct);
                        created.Add(dest);
                        ok++;
                    }
                    else
                    {
                        errors.Add($"Source not found: {src}");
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
            var created = new List<string>();
            var ok = 0;

            if (!Directory.Exists(targetDirectory))
            {
                errors.Add($"Target folder does not exist: {targetDirectory}");
                return new FileOperationResult(0, errors, created);
            }

            var normTarget = WorkspaceCoordinator.NormalizeDirectory(targetDirectory);

            foreach (var src in sources.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var parent = Path.GetDirectoryName(src.TrimEnd('\\', '/'));
                    if (WorkspaceCoordinator.PathsEqual(parent, normTarget))
                    {
                        // Moving onto the same folder is a no-op.
                        continue;
                    }

                    if (File.Exists(src))
                    {
                        var dest = GetUniqueDestinationPath(normTarget, Path.GetFileName(src), isDirectory: false);
                        MoveFileCrossVolumeSafe(src, dest);
                        created.Add(dest);
                        ok++;
                    }
                    else if (Directory.Exists(src))
                    {
                        if (IsSameOrDescendantDirectory(src, normTarget))
                        {
                            errors.Add($"Cannot move '{Path.GetFileName(src)}' into itself or a subfolder.");
                            continue;
                        }

                        var dest = GetUniqueDestinationPath(normTarget, Path.GetFileName(src.TrimEnd('\\', '/')), isDirectory: true);
                        MoveDirectoryCrossVolumeSafe(src, dest, errors, ct);
                        if (Directory.Exists(dest))
                        {
                            created.Add(dest);
                            ok++;
                        }
                    }
                    else
                    {
                        errors.Add($"Source not found: {src}");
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

    public static bool RenameItem(string fullPath, string newName, out string? newFullPath, out string? error)
    {
        newFullPath = null;
        error = null;

        var trimmed = newName.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            error = "Invalid file or folder name.";
            return false;
        }

        var parent = Path.GetDirectoryName(fullPath.TrimEnd('\\', '/'));
        if (string.IsNullOrEmpty(parent))
        {
            error = "Cannot rename a root drive.";
            return false;
        }

        var candidate = Path.Combine(parent, trimmed);
        if (string.Equals(fullPath, candidate, StringComparison.Ordinal))
        {
            newFullPath = fullPath;
            return true;
        }

        // Allow case-only rename on Windows via intermediate temp name when needed.
        var caseOnly = string.Equals(fullPath, candidate, StringComparison.OrdinalIgnoreCase);
        if (!caseOnly && (File.Exists(candidate) || Directory.Exists(candidate)))
        {
            error = $"An item named '{trimmed}' already exists.";
            return false;
        }

        try
        {
            if (File.Exists(fullPath))
            {
                if (caseOnly)
                {
                    var tmp = Path.Combine(parent, $".rename_{Guid.NewGuid():N}");
                    File.Move(fullPath, tmp);
                    File.Move(tmp, candidate);
                }
                else
                {
                    File.Move(fullPath, candidate);
                }
            }
            else if (Directory.Exists(fullPath))
            {
                if (caseOnly)
                {
                    var tmp = Path.Combine(parent, $".rename_{Guid.NewGuid():N}");
                    Directory.Move(fullPath, tmp);
                    Directory.Move(tmp, candidate);
                }
                else
                {
                    Directory.Move(fullPath, candidate);
                }
            }
            else
            {
                error = "Item no longer exists.";
                return false;
            }

            newFullPath = candidate;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            error = ex.Message;
            return false;
        }
    }

    public static bool CreateNewFolder(string parentDirectory, string baseName, out string? createdPath, out string? error)
    {
        createdPath = null;
        error = null;

        if (!Directory.Exists(parentDirectory))
        {
            error = "Parent folder does not exist.";
            return false;
        }

        var cleanBase = string.IsNullOrWhiteSpace(baseName) ? "New folder" : baseName.Trim();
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
        error = null;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = fullPath,
                UseShellExecute = true
            });
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static bool OpenInExplorer(string path, bool selectItem, out string? error)
    {
        error = null;
        try
        {
            var args = selectItem ? $"/select,\"{path}\"" : $"\"{path}\"";
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = args,
                UseShellExecute = true
            });
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static string FormatSize(FileEntry entry)
    {
        if (entry.IsDirectory)
            return string.Empty;

        var bytes = entry.SizeBytes;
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
        if (string.Equals(src, dst, StringComparison.OrdinalIgnoreCase))
            return true;

        var prefix = src.EndsWith(Path.DirectorySeparatorChar)
            ? src
            : src + Path.DirectorySeparatorChar;
        return dst.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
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

    private static void CopyDirectoryRecursive(string sourceDir, string destDir, List<string> warnings, CancellationToken ct)
    {
        Directory.CreateDirectory(destDir);
        foreach (var file in Directory.EnumerateFiles(sourceDir))
        {
            ct.ThrowIfCancellationRequested();
            File.Copy(file, Path.Combine(destDir, Path.GetFileName(file)), overwrite: false);
        }

        foreach (var dir in Directory.EnumerateDirectories(sourceDir))
        {
            ct.ThrowIfCancellationRequested();
            if (IsReparsePoint(dir))
            {
                warnings.Add($"Skipped symlink/junction '{Path.GetFileName(dir)}'.");
                continue;
            }

            CopyDirectoryRecursive(dir, Path.Combine(destDir, Path.GetFileName(dir)), warnings, ct);
        }
    }

    private static void MoveFileCrossVolumeSafe(string src, string dest)
    {
        var srcRoot = Path.GetPathRoot(src);
        var dstRoot = Path.GetPathRoot(dest);
        if (string.Equals(srcRoot, dstRoot, StringComparison.OrdinalIgnoreCase))
        {
            File.Move(src, dest);
        }
        else
        {
            File.Copy(src, dest, overwrite: false);
            File.Delete(src);
        }
    }

    private static void MoveDirectoryCrossVolumeSafe(string src, string dest, List<string> warnings, CancellationToken ct)
    {
        var srcRoot = Path.GetPathRoot(src);
        var dstRoot = Path.GetPathRoot(dest);
        if (string.Equals(srcRoot, dstRoot, StringComparison.OrdinalIgnoreCase))
        {
            Directory.Move(src, dest);
        }
        else
        {
            if (IsReparsePoint(src))
            {
                warnings.Add($"Cannot move symlink/junction '{Path.GetFileName(src.TrimEnd('\\', '/'))}' across volumes.");
                return;
            }

            var beforeWarnCount = warnings.Count;
            CopyDirectoryRecursive(src, dest, warnings, ct);
            if (warnings.Count > beforeWarnCount)
            {
                warnings.Add($"Source '{Path.GetFileName(src.TrimEnd('\\', '/'))}' was not deleted because nested symlinks/junctions were skipped.");
                return;
            }

            Directory.Delete(src, recursive: true);
        }
    }
}
