using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using FolderWorkspace.Core;
using FolderWorkspace.Interop;

namespace FolderWorkspace.UI;

/// <summary>Icons and thumbnails from the Windows shell; elsewhere the app's own icons and pictures it can decode.</summary>
public static class IconCache
{
    private const int MaxEntries = 450;
    private const long MaxPictureBytes = 40 * 1024 * 1024;
    private static readonly HashSet<string> Pictures = new([".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp"], StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, IImage> Cache = new(PathResolver.Comparer);
    private static readonly Queue<string> Order = new();
    private static readonly SemaphoreSlim Concurrency = new(4, 4);

    /// <summary>Null when the plain folder or file icon is the best there is. Call on the UI thread.</summary>
    public static async Task<IImage?> GetAsync(FileEntry entry, int size, bool thumbnail, CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows() && !(thumbnail && Pictures.Contains(entry.Extension)))
            return null;

        var key = KeyFor(entry, size, thumbnail);
        if (Cache.TryGetValue(key, out var cached))
            return cached;

        await Concurrency.WaitAsync(ct);
        IImage? image;
        try
        {
            image = Cache.TryGetValue(key, out cached)
                ? cached
                : await Task.Run(() => Load(entry.FullPath, size, thumbnail), ct);
        }
        finally
        {
            Concurrency.Release();
        }

        if (image is not null && Cache.TryAdd(key, image))
        {
            Order.Enqueue(key);
            if (Order.Count > MaxEntries)
                Cache.Remove(Order.Dequeue());
        }

        return image;
    }

    private static Bitmap? Load(string path, int size, bool thumbnail) =>
        OperatingSystem.IsWindows() ? FromShell(path, size, !thumbnail) : FromPicture(path, size);

    [SupportedOSPlatform("windows")]
    private static Bitmap? FromShell(string path, int size, bool iconOnly)
    {
        if (!ShellInterop.TryGetThumbnailPixels(path, size, iconOnly, out var pixels, out var width, out var height))
            return null;

        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            return new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Premul, handle.AddrOfPinnedObject(), new PixelSize(width, height), new Vector(96, 96), width * 4);
        }
        finally
        {
            handle.Free();
        }
    }

    private static Bitmap? FromPicture(string path, int size)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return stream.Length > MaxPictureBytes ? null : Bitmap.DecodeToWidth(stream, size);
        }
        catch (Exception)
        {
            // Not really a picture, or not readable: the plain file icon will do.
            return null;
        }
    }

    private static string KeyFor(FileEntry entry, int size, bool thumbnail)
    {
        if (thumbnail)
            return $"thumb:{entry.FullPath}:{entry.ModifiedUtc.Ticks}:{size}";
        if (entry.IsDirectory)
            return $"dir:{size}";
        // These carry an icon of their own; all other files share the one of their type.
        return entry.Extension.ToLowerInvariant() is ".exe" or ".lnk" or ".ico"
            ? $"icon:{entry.FullPath}:{size}"
            : $"ext:{entry.Extension.ToLowerInvariant()}:{size}";
    }
}
