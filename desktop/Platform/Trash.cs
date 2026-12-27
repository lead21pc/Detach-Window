using System.Diagnostics;
using FoldCall.Core;
using FoldCall.Interop;
using static FoldCall.Core.Texts;

namespace FoldCall.Platform;

/// <summary>Moves files to the system's recycle bin. Nothing is ever deleted for good outside Windows.</summary>
public static class Trash
{
    /// <summary>Windows deletes at once from removable and network drives, so the user is asked first.</summary>
    public static bool MayDeleteForGood(string path) => OperatingSystem.IsWindows() && !ShellInterop.SupportsLocalRecycleBin(path);

    public static bool TryMove(IReadOnlyList<string> paths, IntPtr ownerHandle, out string? error)
    {
        if (OperatingSystem.IsWindows())
            return ShellInterop.DeleteToRecycleBin(paths, ownerHandle, out error);

        var errors = new List<string>();
        foreach (var path in paths.Distinct(PathResolver.Comparer))
        {
            try
            {
                var failure = OperatingSystem.IsMacOS() ? MacShell.MoveToTrash(path) : MoveToLinuxTrash(path);
                if (failure is not null)
                    errors.Add($"{PathResolver.NameOf(path)}: {failure}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                errors.Add($"{PathResolver.NameOf(path)}: {ex.Message}");
            }
        }

        error = errors.Count == 0 ? null : FileOperationService.SummarizeErrors(errors);
        return errors.Count == 0;
    }

    private static string? MoveToLinuxTrash(string path)
    {
        var data = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } dir
            ? dir
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        var trash = Path.Combine(data, "Trash");

        // The bin in the home folder takes files from the same disk; gio knows the bins of other disks.
        return PathResolver.VolumeOf(path) == PathResolver.VolumeOf(trash)
            ? MoveToHomeTrash(path, trash)
            : MoveWithGio(path);
    }

    /// <summary>The layout is defined by the FreeDesktop.org Trash specification.</summary>
    private static string? MoveToHomeTrash(string path, string trash)
    {
        var files = Directory.CreateDirectory(Path.Combine(trash, "files")).FullName;
        var infos = Directory.CreateDirectory(Path.Combine(trash, "info")).FullName;
        var name = PathResolver.NameOf(path);

        for (var attempt = 1; ; attempt++)
        {
            var candidate = attempt == 1 ? name : $"{name}.{attempt}";
            var info = Path.Combine(infos, candidate + ".trashinfo");
            var target = Path.Combine(files, candidate);
            if (Path.Exists(info) || Path.Exists(target))
                continue;

            var original = string.Join('/', path.Split('/').Select(Uri.EscapeDataString));
            using (var writer = new StreamWriter(new FileStream(info, FileMode.CreateNew)))
                writer.Write($"[Trash Info]\nPath={original}\nDeletionDate={DateTime.Now:yyyy-MM-ddTHH:mm:ss}\n");

            try
            {
                if (File.Exists(path) || new FileInfo(path).LinkTarget is not null)
                    File.Move(path, target);
                else
                    Directory.Move(path, target);
                return null;
            }
            catch
            {
                File.Delete(info);
                throw;
            }
        }
    }

    private static string? MoveWithGio(string path)
    {
        try
        {
            using var gio = Process.Start(new ProcessStartInfo("gio", ["trash", path]) { RedirectStandardError = true })!;
            var message = gio.StandardError.ReadToEnd();
            gio.WaitForExit();
            return gio.ExitCode == 0 ? null : message.Trim();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return Tr("This disk has no recycle bin that FoldCall can use (the 'gio' tool is missing).");
        }
    }
}
