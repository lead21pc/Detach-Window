using FoldCall.Core;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using static FoldCall.Core.Texts;

namespace FoldCall.Interop;

/// <summary>
/// The right-click menu of Windows itself, with what programs add to it: Open with, Send to, 7-Zip, Git and the rest.
/// Shown for chosen items, or for the folder when nothing is chosen. Nothing in Explorer is touched for this.
/// </summary>
[SupportedOSPlatform("windows")]
public static class ShellMenu
{
    private const uint CMF_NORMAL = 0x0, CMF_EXPLORE = 0x4, CMF_CANRENAME = 0x10, CMF_EXTENDEDVERBS = 0x100;
    private const uint TPM_RETURNCMD = 0x100, TPM_RIGHTBUTTON = 0x2;
    private const uint CMIC_MASK_UNICODE = 0x4000, CMIC_MASK_PTINVOKE = 0x20000000, CMIC_MASK_SHIFT_DOWN = 0x10000000, CMIC_MASK_CONTROL_DOWN = 0x40000000;
    private const uint WM_INITMENUPOPUP = 0x0117, WM_DRAWITEM = 0x002B, WM_MEASUREITEM = 0x002C, WM_MENUCHAR = 0x0120, WM_MENUSELECT = 0x011F;
    private const int SW_SHOWNORMAL = 1;
    private const int FirstCommand = 1, LastCommand = 0x7FFF;

    private static readonly Guid IidShellFolder = new("000214E6-0000-0000-C000-000000000046");
    private static readonly Guid IidContextMenu = new("000214E4-0000-0000-C000-000000000046");
    private static readonly Guid IidDataObject = new("0000010E-0000-0000-C000-000000000046");

    public static bool ShiftHeld => GetKeyState(0x10) < 0;

    /// <summary>The menu that is open now. Its submenus are filled in while it shows, through the owner window.</summary>
    private static IContextMenu2? _open;
    private static IContextMenu3? _open3;

    /// <summary>
    /// Shows the menu at a point on the screen and does what is chosen there. Rename is left to the app, which asks
    /// for the name itself. Returns false when Windows has no menu for these items.
    /// </summary>
    public static bool Show(IntPtr owner, IReadOnlyList<string> paths, string folder, int x, int y, bool extended, Action? rename, out string? error)
    {
        error = null;
        using var menu = Open(owner, paths, folder, out error);
        if (menu is null)
            return false;

        var popup = CreatePopupMenu();
        try
        {
            var flags = CMF_NORMAL | CMF_EXPLORE | (rename is null ? 0 : CMF_CANRENAME) | (extended ? CMF_EXTENDEDVERBS : 0);
            var hr = menu.Menu.QueryContextMenu(popup, 0, FirstCommand, LastCommand, flags);
            if (hr < 0)
            {
                error = Tr("Windows has no menu for this (0x{0:X8}).", hr);
                return false;
            }

            _open = menu.Menu as IContextMenu2;
            _open3 = menu.Menu as IContextMenu3;
            int chosen;
            try
            {
                chosen = TrackPopupMenuEx(popup, TPM_RETURNCMD | TPM_RIGHTBUTTON, x, y, owner, IntPtr.Zero);
            }
            finally
            {
                _open = null;
                _open3 = null;
            }

            if (chosen < FirstCommand)
                return true;

            if (rename is not null && VerbOf(menu.Menu, chosen - FirstCommand) is "rename")
            {
                rename();
                return true;
            }

            return Invoke(menu.Menu, owner, (IntPtr)(chosen - FirstCommand), x, y, out error);
        }
        finally
        {
            DestroyMenu(popup);
        }
    }

    /// <summary>Runs one verb of the menu without showing it, such as "properties".</summary>
    public static bool Run(IntPtr owner, IReadOnlyList<string> paths, string folder, string verb, out string? error)
    {
        using var menu = Open(owner, paths, folder, out error);
        if (menu is null)
            return false;

        var popup = CreatePopupMenu();
        try
        {
            // Some extensions only answer a verb after they were asked for their menu.
            menu.Menu.QueryContextMenu(popup, 0, FirstCommand, LastCommand, CMF_NORMAL);
            var text = Marshal.StringToHGlobalAnsi(verb);
            var wide = Marshal.StringToHGlobalUni(verb);
            try
            {
                return Invoke(menu.Menu, owner, text, 0, 0, out error, wide);
            }
            finally
            {
                Marshal.FreeHGlobal(text);
                Marshal.FreeHGlobal(wide);
            }
        }
        finally
        {
            DestroyMenu(popup);
        }
    }

    /// <summary>
    /// The properties window of Windows for the items, or for the folder when none is given. Asked for by its own
    /// calls rather than the "properties" verb, whose window can vanish with the menu that opened it.
    /// </summary>
    public static bool Properties(IntPtr owner, IReadOnlyList<string> paths, string folder, out string? error)
    {
        error = null;
        if (paths.Count <= 1)
        {
            var path = paths.Count == 1 ? paths[0] : folder;
            if (SHObjectProperties(owner, SHOP_FILEPATH, path, null))
                return true;
            // This PC and other places without a path answer the verb.
            return Run(owner, paths, folder, "properties", out error);
        }

        using var items = Open(owner, paths, folder, out error, dataObject: true);
        if (items is null)
            return false;
        var unknown = Marshal.GetIUnknownForObject(items.Ui);
        var data = IntPtr.Zero;
        try
        {
            var result = Marshal.QueryInterface(unknown, in IidDataObject, out data);
            if (result >= 0)
                result = SHMultiFileProperties(data, 0);
            if (result >= 0)
                return true;
            error = Tr("Windows cannot show the properties (code {0:X8}).", result);
            return false;
        }
        finally
        {
            if (data != IntPtr.Zero)
                Marshal.Release(data);
            Marshal.Release(unknown);
        }
    }

    private const uint SHOP_FILEPATH = 0x2;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SHObjectProperties(IntPtr owner, uint type, string name, string? page);

    [DllImport("shell32.dll")]
    private static extern int SHMultiFileProperties(IntPtr dataObject, uint flags);

    /// <summary>Lets the open menu draw and fill its submenus. Call it from the owner window's message hook.</summary>
    public static IntPtr OnMessage(uint message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_open is null || message is not (WM_INITMENUPOPUP or WM_DRAWITEM or WM_MEASUREITEM or WM_MENUCHAR or WM_MENUSELECT))
            return IntPtr.Zero;

        try
        {
            if (_open3 is not null && _open3.HandleMenuMsg2(message, wParam, lParam, out var result) >= 0)
            {
                handled = true;
                return result;
            }

            if (_open.HandleMenuMsg(message, wParam, lParam) >= 0)
            {
                handled = true;
                return message == WM_INITMENUPOPUP ? IntPtr.Zero : (IntPtr)1;
            }
        }
        catch (COMException)
        {
        }

        return IntPtr.Zero;
    }

    private static bool Invoke(IContextMenu menu, IntPtr owner, IntPtr verb, int x, int y, out string? error, IntPtr verbW = default)
    {
        var info = new CMINVOKECOMMANDINFOEX
        {
            cbSize = Marshal.SizeOf<CMINVOKECOMMANDINFOEX>(),
            fMask = CMIC_MASK_UNICODE | CMIC_MASK_PTINVOKE
                    | (GetKeyState(0x10) < 0 ? CMIC_MASK_SHIFT_DOWN : 0) | (GetKeyState(0x11) < 0 ? CMIC_MASK_CONTROL_DOWN : 0),
            hwnd = owner,
            lpVerb = verb,
            lpVerbW = verbW == default ? verb : verbW,
            nShow = SW_SHOWNORMAL,
            ptInvoke = new POINT { X = x, Y = y }
        };

        var hr = menu.InvokeCommand(ref info);
        // Cancelled by the user (ERROR_CANCELLED) is not a problem.
        error = hr >= 0 || hr == unchecked((int)0x800704C7) ? null : Tr("Windows could not do it (0x{0:X8}).", hr);
        return error is null;
    }

    private static string? VerbOf(IContextMenu menu, int command)
    {
        var buffer = Marshal.AllocHGlobal(512);
        try
        {
            const uint GCS_VERBW = 4;
            return menu.GetCommandString((IntPtr)command, GCS_VERBW, IntPtr.Zero, buffer, 256) >= 0 ? Marshal.PtrToStringUni(buffer) : null;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private sealed class OpenMenu(object ui, List<IntPtr> pidls, object folder) : IDisposable
    {
        /// <summary>What was asked for: the menu, or for the properties of several items their data object.</summary>
        public object Ui { get; } = ui;

        public IContextMenu Menu => (IContextMenu)Ui;

        public void Dispose()
        {
            Marshal.ReleaseComObject(Ui);
            Marshal.ReleaseComObject(folder);
            foreach (var pidl in pidls)
                Marshal.FreeCoTaskMem(pidl);
        }
    }

    /// <summary>The menu of the items, which must all be in <paramref name="folder"/>, or of the folder itself.</summary>
    private static OpenMenu? Open(IntPtr owner, IReadOnlyList<string> paths, string folder, out string? error, bool dataObject = false)
    {
        error = null;
        var pidls = new List<IntPtr>();
        try
        {
            if (SHParseDisplayName(folder, IntPtr.Zero, out var folderPidl, 0, out _) < 0)
            {
                error = Tr("Windows does not know this folder.");
                return null;
            }

            pidls.Add(folderPidl);
            if (paths.Count == 0)
            {
                // The menu of the empty space in a folder: New, Paste, Properties and what programs add.
                SHGetDesktopFolder(out var desktop);
                IShellFolder shellFolder;
                if (ILIsEmpty(folderPidl))
                {
                    shellFolder = desktop;
                }
                else
                {
                    desktop.BindToObject(folderPidl, IntPtr.Zero, IidShellFolder, out var bound);
                    Marshal.ReleaseComObject(desktop);
                    shellFolder = (IShellFolder)bound;
                }

                if (shellFolder.CreateViewObject(owner, IidContextMenu, out var view) < 0 || view is not IContextMenu background)
                {
                    Marshal.ReleaseComObject(shellFolder);
                    error = Tr("Windows has no menu for this folder.");
                    return null;
                }

                return new OpenMenu(background, pidls, shellFolder);
            }

            if (SHBindToObject(folderPidl, IidShellFolder, out var parentObject) < 0)
            {
                error = Tr("Windows cannot open this folder.");
                return null;
            }

            var parent = (IShellFolder)parentObject;
            var children = new IntPtr[paths.Count];
            for (var i = 0; i < paths.Count; i++)
            {
                // Each item is named by its last part inside the folder: one from elsewhere would name another item there.
                if (!PathResolver.IsThisPc(folder) &&
                    !PathResolver.Comparer.Equals(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(paths[i])), Path.TrimEndingDirectorySeparator(folder)))
                {
                    Marshal.ReleaseComObject(parent);
                    error = Tr("'{0}' is not in the folder that Windows was asked about.", Path.GetFileName(paths[i]));
                    return null;
                }

                if (SHParseDisplayName(paths[i], IntPtr.Zero, out var pidl, 0, out _) < 0)
                {
                    Marshal.ReleaseComObject(parent);
                    error = Tr("Windows does not know '{0}'.", Path.GetFileName(paths[i]));
                    return null;
                }

                pidls.Add(pidl);
                children[i] = ILFindLastID(pidl);
            }

            if (parent.GetUIObjectOf(owner, (uint)children.Length, children, dataObject ? IidDataObject : IidContextMenu, IntPtr.Zero, out var ui) < 0 ||
                ui is null || (!dataObject && ui is not IContextMenu))
            {
                Marshal.ReleaseComObject(parent);
                error = Tr("Windows has no menu for these items.");
                return null;
            }

            return new OpenMenu(ui, pidls, parent);
        }
        catch (COMException ex)
        {
            error = ex.Message;
        }

        foreach (var pidl in pidls)
            Marshal.FreeCoTaskMem(pidl);
        return null;
    }

    /// <summary>The desktop folder binds to any folder below it; the desktop itself is bound to directly.</summary>
    private static int SHBindToObject(IntPtr pidl, Guid iid, out object folder)
    {
        SHGetDesktopFolder(out var desktop);
        if (ILIsEmpty(pidl))
        {
            folder = desktop;
            return 0;
        }

        var hr = desktop.BindToObject(pidl, IntPtr.Zero, iid, out folder);
        Marshal.ReleaseComObject(desktop);
        return hr;
    }

    private static bool ILIsEmpty(IntPtr pidl) => pidl == IntPtr.Zero || Marshal.ReadInt16(pidl) == 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CMINVOKECOMMANDINFOEX
    {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd;
        public IntPtr lpVerb;
        public IntPtr lpParameters;
        public IntPtr lpDirectory;
        public int nShow;
        public uint dwHotKey;
        public IntPtr hIcon;
        public IntPtr lpTitle;
        public IntPtr lpVerbW;
        public IntPtr lpParametersW;
        public IntPtr lpDirectoryW;
        public IntPtr lpTitleW;
        public POINT ptInvoke;
    }

    [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellFolder
    {
        [PreserveSig] int ParseDisplayName(IntPtr hwnd, IntPtr pbc, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr eaten, out IntPtr pidl, IntPtr attributes);
        [PreserveSig] int EnumObjects(IntPtr hwnd, uint flags, out IntPtr enumIdList);
        [PreserveSig] int BindToObject(IntPtr pidl, IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
        [PreserveSig] int BindToStorage(IntPtr pidl, IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IntPtr ppv);
        [PreserveSig] int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);
        [PreserveSig] int CreateViewObject(IntPtr hwndOwner, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
        [PreserveSig] int GetAttributesOf(uint count, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] pidls, ref uint attributes);
        [PreserveSig] int GetUIObjectOf(IntPtr hwndOwner, uint count, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] IntPtr[] pidls,
            [MarshalAs(UnmanagedType.LPStruct)] Guid riid, IntPtr reserved, [MarshalAs(UnmanagedType.Interface)] out object ppv);
        [PreserveSig] int GetDisplayNameOf(IntPtr pidl, uint flags, IntPtr name);
        [PreserveSig] int SetNameOf(IntPtr hwnd, IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string name, uint flags, out IntPtr pidlOut);
    }

    [ComImport, Guid("000214E4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint indexMenu, int idCmdFirst, int idCmdLast, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX info);
        [PreserveSig] int GetCommandString(IntPtr idCmd, uint type, IntPtr reserved, IntPtr name, uint cchMax);
    }

    [ComImport, Guid("000214F4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu2
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint indexMenu, int idCmdFirst, int idCmdLast, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX info);
        [PreserveSig] int GetCommandString(IntPtr idCmd, uint type, IntPtr reserved, IntPtr name, uint cchMax);
        [PreserveSig] int HandleMenuMsg(uint msg, IntPtr wParam, IntPtr lParam);
    }

    [ComImport, Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu3
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint indexMenu, int idCmdFirst, int idCmdLast, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX info);
        [PreserveSig] int GetCommandString(IntPtr idCmd, uint type, IntPtr reserved, IntPtr name, uint cchMax);
        [PreserveSig] int HandleMenuMsg(uint msg, IntPtr wParam, IntPtr lParam);
        [PreserveSig] int HandleMenuMsg2(uint msg, IntPtr wParam, IntPtr lParam, out IntPtr result);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(string name, IntPtr bindingContext, out IntPtr pidl, uint sfgaoIn, out uint sfgaoOut);

    [DllImport("shell32.dll")]
    private static extern int SHGetDesktopFolder(out IShellFolder folder);

    [DllImport("shell32.dll")]
    private static extern IntPtr ILFindLastID(IntPtr pidl);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr menu);

    [DllImport("user32.dll")]
    private static extern int TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr hwnd, IntPtr tpm);

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int key);
}
