using System.IO;
using System.Runtime.InteropServices;

namespace ExplorerWorkspace;

public static class ExplorerScanner
{
    public static List<ExplorerWindow> FindExplorerWindows()
    {
        var folderByHwnd = GetShellFolders();
        var result = new List<ExplorerWindow>();

        Win32.EnumWindows((hwnd, _) =>
        {
            if (!Win32.IsWindowVisible(hwnd))
                return true;

            var className = Win32.GetClassNameText(hwnd);
            if (className is not "CabinetWClass" and not "ExploreWClass")
                return true;

            var title = Win32.GetWindowTextText(hwnd);
            if (string.IsNullOrWhiteSpace(title))
                title = "Explorer";

            if (!folderByHwnd.TryGetValue(hwnd, out var folder) || string.IsNullOrWhiteSpace(folder))
                return true;

            if (!IsFilesystemFolder(folder))
                return true;

            result.Add(new ExplorerWindow(hwnd, title, folder));
            return true;
        }, IntPtr.Zero);

        return result.OrderBy(w => w.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static Dictionary<IntPtr, string> GetShellFolders()
    {
        var result = new Dictionary<IntPtr, string>();
        object? shellObj = null;
        object? windowsObj = null;

        try
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType is null)
                return result;

            shellObj = Activator.CreateInstance(shellType);
            if (shellObj is null)
                return result;

            dynamic shell = shellObj;
            windowsObj = shell.Windows();
            if (windowsObj is null)
                return result;

            foreach (var item in (System.Collections.IEnumerable)windowsObj)
            {
                try
                {
                    dynamic window = item;
                    var hwnd = new IntPtr((long)window.HWND);
                    string? path = window.Document?.Folder?.Self?.Path;
                    if (!string.IsNullOrWhiteSpace(path) && IsFilesystemFolder(path))
                        result[hwnd] = path;
                }
                catch
                {
                    // Some Shell windows do not expose a filesystem folder.
                }
                finally
                {
                    ReleaseComObject(item);
                }
            }
        }
        catch
        {
            return result;
        }
        finally
        {
            ReleaseComObject(windowsObj);
            ReleaseComObject(shellObj);
        }

        return result;
    }

    private static void ReleaseComObject(object? obj)
    {
        if (obj is not null && Marshal.IsComObject(obj))
        {
            try
            {
                Marshal.ReleaseComObject(obj);
            }
            catch
            {
                // Ignore cleanup failure for transient Shell COM proxies.
            }
        }
    }

    private static bool IsFilesystemFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        if (path.StartsWith("::", StringComparison.Ordinal) || path.StartsWith("{", StringComparison.Ordinal))
            return false;

        return Path.IsPathRooted(path);
    }
}
