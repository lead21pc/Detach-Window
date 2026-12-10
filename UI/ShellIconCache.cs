using System.Runtime.InteropServices.WindowsRuntime;
using FolderWorkspace.Interop;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media.Imaging;

namespace FolderWorkspace.UI;

public static class ShellIconCache
{
    private const int MaxEntries = 450;
    private static readonly Dictionary<string, WriteableBitmap> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Queue<string> Order = new();
    private static readonly SemaphoreSlim Concurrency = new(4, 4);

    public static async Task<WriteableBitmap?> GetImageAsync(
        string fullPath,
        bool isDirectory,
        string extension,
        DateTime modifiedUtc,
        int size,
        bool iconOnly,
        DispatcherQueue dispatcher,
        CancellationToken ct)
    {
        var key = BuildCacheKey(fullPath, isDirectory, extension, modifiedUtc, size, iconOnly);
        lock (Cache)
        {
            if (Cache.TryGetValue(key, out var cached))
                return cached;
        }

        await Concurrency.WaitAsync(ct);
        try
        {
            ct.ThrowIfCancellationRequested();

            var loaded = await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                return ShellInterop.TryGetThumbnailPixels(fullPath, size, iconOnly, out var pixels, out var w, out var h)
                    ? (Success: true, Pixels: pixels, Width: w, Height: h)
                    : default;
            }, ct);

            if (!loaded.Success || loaded.Pixels.Length == 0)
                return null;

            ct.ThrowIfCancellationRequested();

            var tcs = new TaskCompletionSource<WriteableBitmap?>(TaskCreationOptions.RunContinuationsAsynchronously);
            if (!dispatcher.TryEnqueue(() =>
                {
                    try
                    {
                        var bitmap = new WriteableBitmap(loaded.Width, loaded.Height);
                        using (var stream = bitmap.PixelBuffer.AsStream())
                        {
                            stream.Write(loaded.Pixels, 0, loaded.Pixels.Length);
                        }
                        bitmap.Invalidate();

                        lock (Cache)
                        {
                            if (!Cache.ContainsKey(key))
                            {
                                if (Cache.Count >= MaxEntries && Order.Count > 0)
                                {
                                    var oldest = Order.Dequeue();
                                    Cache.Remove(oldest);
                                }
                                Cache[key] = bitmap;
                                Order.Enqueue(key);
                            }
                        }

                        tcs.TrySetResult(bitmap);
                    }
                    catch
                    {
                        tcs.TrySetResult(null);
                    }
                }))
            {
                tcs.TrySetResult(null);
            }

            return await tcs.Task.WaitAsync(ct);
        }
        finally
        {
            Concurrency.Release();
        }
    }

    private static string BuildCacheKey(
        string fullPath,
        bool isDirectory,
        string extension,
        DateTime modifiedUtc,
        int size,
        bool iconOnly)
    {
        if (iconOnly)
        {
            if (isDirectory)
                return $"dir:{size}";
            if (extension.Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".ico", StringComparison.OrdinalIgnoreCase))
            {
                return $"icon:{fullPath}:{size}";
            }
            return $"ext:{extension.ToLowerInvariant()}:{size}";
        }

        return $"thumb:{fullPath}:{modifiedUtc.Ticks}:{size}";
    }
}
