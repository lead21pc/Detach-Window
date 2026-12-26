using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace FoldCall.Interop;

[SupportedOSPlatform("windows")]
public static class StartupShortcutService
{
    private const string ShortcutFileName = "FoldCall.lnk";
    private const string OldShortcutFileName = "FolderWorkspace.lnk";
    private static readonly Guid ClsidShellLink = new("00021401-0000-0000-C000-000000000046");

    [ComImport]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, int fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
        void Resolve(IntPtr hwnd, int fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    [ComImport]
    [Guid("0000010b-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPersistFile
    {
        void GetClassID(out Guid pClassID);
        [PreserveSig]
        int IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
        void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, [MarshalAs(UnmanagedType.Bool)] bool fRemember);
        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
        void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
    }

    public static string GetShortcutPath(string? startupDirectory = null)
    {
        var dir = string.IsNullOrWhiteSpace(startupDirectory)
            ? Environment.GetFolderPath(Environment.SpecialFolder.Startup)
            : startupDirectory;
        return Path.Combine(dir, ShortcutFileName);
    }

    public static bool IsEnabled(string? startupDirectory = null) =>
        File.Exists(GetShortcutPath(startupDirectory));

    /// <summary>Replaces the shortcut that this app made while it was called FolderWorkspace.</summary>
    public static void TakeOverOldShortcut(string? exePath = null, string? startupDirectory = null)
    {
        var old = Path.Combine(Path.GetDirectoryName(GetShortcutPath(startupDirectory))!, OldShortcutFileName);
        if (File.Exists(old) && TrySetEnabled(true, out _, exePath, startupDirectory))
            File.Delete(old);
    }

    public static bool TrySetEnabled(
        bool enabled,
        out string? error,
        string? exePath = null,
        string? startupDirectory = null)
    {
        error = null;
        try
        {
            var shortcutPath = GetShortcutPath(startupDirectory);
            if (!enabled)
            {
                if (File.Exists(shortcutPath))
                    File.Delete(shortcutPath);
                return true;
            }

            var targetExe = string.IsNullOrWhiteSpace(exePath) ? Environment.ProcessPath : exePath;
            if (string.IsNullOrWhiteSpace(targetExe) || !File.Exists(targetExe))
            {
                error = "Could not locate application executable path.";
                return false;
            }

            var dir = Path.GetDirectoryName(shortcutPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            var shellLinkType = Type.GetTypeFromCLSID(ClsidShellLink);
            if (shellLinkType is null)
            {
                error = "Windows ShellLink COM class is unavailable.";
                return false;
            }

            object? comObj = null;
            try
            {
                comObj = Activator.CreateInstance(shellLinkType);
                if (comObj is not IShellLinkW link || comObj is not IPersistFile persist)
                {
                    error = "Failed to initialize IShellLinkW/IPersistFile.";
                    return false;
                }

                link.SetPath(targetExe);
                link.SetArguments("--tray");
                link.SetWorkingDirectory(Path.GetDirectoryName(targetExe) ?? string.Empty);
                link.SetDescription("FoldCall (Start in System Tray)");
                link.SetIconLocation(targetExe, 0);
                persist.Save(shortcutPath, true);
                return true;
            }
            finally
            {
                if (comObj is not null && Marshal.IsComObject(comObj))
                    Marshal.ReleaseComObject(comObj);
            }
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }
}
