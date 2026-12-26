using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace FolderWorkspace.UI;

/// <summary>
/// Remembers the paths of the drag in progress, so every DragOver (raised many times a second) can show whether the
/// drop would move or copy. This only drives the cursor; a drop always reads its own data.
/// </summary>
public static class DragSources
{
    private const int ExternalDragIdleMs = 1500;

    private static IReadOnlyList<string>? _ownPaths;
    private static Task<IReadOnlyList<string>>? _externalPaths;
    private static long _externalLastSeenMs;

    public static void BeginOwnDrag(IReadOnlyList<string> paths) => _ownPaths = paths;

    public static void EndOwnDrag() => _ownPaths = null;

    public static void EndExternalDrag() => _externalPaths = null;

    public static Task<IReadOnlyList<string>> GetPathsAsync(DataPackageView view)
    {
        if (_ownPaths is not null)
            return Task.FromResult(_ownPaths);

        // Another application does not tell us when its drag ends, but DragOver keeps coming while it lasts.
        var now = Environment.TickCount64;
        if (_externalPaths is null || now - _externalLastSeenMs > ExternalDragIdleMs)
            _externalPaths = ReadPathsAsync(view);
        _externalLastSeenMs = now;
        return _externalPaths;
    }

    public static async Task<IReadOnlyList<string>> ReadPathsAsync(DataPackageView view)
    {
        IReadOnlyList<IStorageItem> items = await view.GetStorageItemsAsync();
        return items.Select(i => i.Path).Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
    }
}
