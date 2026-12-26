using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using FolderWorkspace.Core;
using System.Text;

namespace FolderWorkspace.UI;

/// <summary>Files on the clipboard and in drags, in the forms that each system's own file manager understands.</summary>
public static class FileTransfer
{
    // Which of these says "cut" depends on the system: Windows, GNOME, KDE, and this app itself.
    private static readonly DataFormat<byte[]> DropEffect = DataFormat.CreateBytesPlatformFormat("Preferred DropEffect");
    private static readonly DataFormat<byte[]> GnomeFiles = DataFormat.CreateBytesPlatformFormat("x-special/gnome-copied-files");
    private static readonly DataFormat<byte[]> KdeCut = DataFormat.CreateBytesPlatformFormat("application/x-kde-cutselection");
    private static readonly DataFormat<byte[]> OwnCut = DataFormat.CreateBytesApplicationFormat("folderworkspace-cut");

    private static IReadOnlyList<string>? _ownDrag;
    private static (IDataTransfer Transfer, IReadOnlyList<string> Paths)? _seenDrag;

    public static async Task<int> CopyAsync(TopLevel top, IEnumerable<string> paths, bool cut)
    {
        var (data, count) = await CreateAsync(top, paths);
        if (count == 0)
            return 0;

        var mark = new DataTransferItem();
        if (OperatingSystem.IsWindows())
        {
            mark.Set(DropEffect, BitConverter.GetBytes(cut ? 2 : 1));
        }
        else if (OperatingSystem.IsLinux())
        {
            var uris = data.TryGetFiles()!.Select(f => f.Path.AbsoluteUri);
            mark.Set(GnomeFiles, Encoding.UTF8.GetBytes($"{(cut ? "cut" : "copy")}\n{string.Join('\n', uris)}"));
            mark.Set(KdeCut, Encoding.UTF8.GetBytes(cut ? "1" : "0"));
        }
        else if (cut)
        {
            mark.Set(OwnCut, [1]);
        }

        if (mark.Formats.Count > 0)
            data.Add(mark);
        await top.Clipboard!.SetDataAsync(data);
        return count;
    }

    public static async Task<(IReadOnlyList<string> Paths, bool Cut)> PasteAsync(TopLevel top)
    {
        using var data = await top.Clipboard!.TryGetDataAsync();
        if (data is null)
            return ([], false);

        var files = await data.TryGetFilesAsync();
        return (LocalPaths(files), await IsCutAsync(data));
    }

    private static async Task<bool> IsCutAsync(IAsyncDataTransfer data)
    {
        if (OperatingSystem.IsWindows())
            return await data.TryGetValueAsync(DropEffect) is [var effect, ..] && (effect & 3) == 2;
        if (OperatingSystem.IsLinux())
        {
            return await data.TryGetValueAsync(GnomeFiles) is { } gnome && Encoding.UTF8.GetString(gnome).StartsWith("cut", StringComparison.Ordinal) ||
                   await data.TryGetValueAsync(KdeCut) is [(byte)'1', ..];
        }

        return data.Contains(OwnCut);
    }

    /// <summary>Returns when the drag has ended.</summary>
    public static async Task DragAsync(TopLevel top, PointerPressedEventArgs press, IReadOnlyList<string> paths)
    {
        var (data, count) = await CreateAsync(top, paths);
        // The button may have been released while the files were looked up.
        if (count == 0 || !press.GetCurrentPoint(top).Properties.IsLeftButtonPressed)
            return;

        _ownDrag = paths;
        try
        {
            await DragDrop.DoDragDropAsync(press, data, DragDropEffects.Copy | DragDropEffects.Move);
        }
        finally
        {
            _ownDrag = null;
        }
    }

    /// <summary>The files being dragged. Asked many times a second while the pointer moves, so read only once per drag.</summary>
    public static IReadOnlyList<string> PathsOf(IDataTransfer transfer)
    {
        if (_ownDrag is not null)
            return _ownDrag;
        if (_seenDrag is { } seen && ReferenceEquals(seen.Transfer, transfer))
            return seen.Paths;

        var paths = transfer.Contains(DataFormat.File) ? LocalPaths(transfer.TryGetFiles()) : [];
        _seenDrag = (transfer, paths);
        return paths;
    }

    public static void ForgetDrag() => _seenDrag = null;

    private static async Task<(DataTransfer Data, int Count)> CreateAsync(TopLevel top, IEnumerable<string> paths)
    {
        var data = new DataTransfer();
        var count = 0;
        foreach (var path in paths)
        {
            IStorageItem? item = Directory.Exists(path)
                ? await top.StorageProvider.TryGetFolderFromPathAsync(path)
                : await top.StorageProvider.TryGetFileFromPathAsync(path);
            if (item is null)
                continue;
            data.Add(DataTransferItem.CreateFile(item));
            count++;
        }

        return (data, count);
    }

    private static List<string> LocalPaths(IEnumerable<IStorageItem>? items) =>
        items?.Select(i => i.TryGetLocalPath()).OfType<string>().Select(Path.TrimEndingDirectorySeparator).ToList() ?? [];
}
