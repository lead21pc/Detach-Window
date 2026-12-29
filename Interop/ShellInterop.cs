using System.Runtime.InteropServices;
using static FoldCall.Core.Texts;

namespace FoldCall.Interop;

[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public static class ShellInterop
{
    private const uint FO_MOVE = 0x0001;
    private const uint FO_COPY = 0x0002;
    private const uint FO_DELETE = 0x0003;
    private const ushort FOF_MULTIDESTFILES = 0x0001;
    private const ushort FOF_RENAMEONCOLLISION = 0x0008;
    private const ushort FOF_NOCONFIRMMKDIR = 0x0200;
    private const ushort FOF_SILENT = 0x0004;
    private const ushort FOF_NOCONFIRMATION = 0x0010;
    private const ushort FOF_ALLOWUNDO = 0x0040;
    private const ushort FOF_NOERRORUI = 0x0400;
    private const ushort FOF_WANTNUKEWARNING = 0x4000;

    private const uint SIIGBF_RESIZETOFIT = 0x00000000;
    private const uint SIIGBF_BIGGERSIZEOK = 0x00000001;
    private const uint SIIGBF_ICONONLY = 0x00000004;
    private const uint DIB_RGB_COLORS = 0;
    private const int BI_RGB = 0;
    private const int OBJ_BITMAP = 7;

    private static readonly Guid IidShellItemImageFactory = new("BCC18B79-BA16-442F-80C4-8A59C30C463B");

    private const uint CF_HDROP = 15;

    /// <summary>Whether the clipboard holds files, asked without opening it, so a menu can be built at once.</summary>
    public static bool ClipboardHasFiles() => IsClipboardFormatAvailable(CF_HDROP);

    /// <summary>Whether the clipboard holds text or a picture, asked the same way.</summary>
    public static bool ClipboardHasTextOrPicture() =>
        IsClipboardFormatAvailable(13) || IsClipboardFormatAvailable(8) || IsClipboardFormatAvailable(17) || IsClipboardFormatAvailable(2) ||
        IsClipboardFormatAvailable(RegisterClipboardFormatW("PNG"));

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterClipboardFormatW(string format);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsClipboardFormatAvailable(uint format);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE
    {
        public int cx;
        public int cy;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAP
    {
        public int bmType;
        public int bmWidth;
        public int bmHeight;
        public int bmWidthBytes;
        public ushort bmPlanes;
        public ushort bmBitsPixel;
        public IntPtr bmBits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
        public BITMAPINFOHEADER bmiHeader;
        public uint bmiColors;
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B")]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(SIZE size, uint flags, out IntPtr phbm);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperationW(ref SHFILEOPSTRUCT lpFileOp);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(
        [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
        IntPtr pbc,
        [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory ppv);

    [DllImport("gdi32.dll")]
    private static extern int GetObjectW(IntPtr hObject, int nCount, out BITMAP lpObject);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(
        IntPtr hdc,
        IntPtr hbm,
        uint start,
        uint cLines,
        [Out] byte[]? lpvBits,
        ref BITMAPINFO lpbmi,
        uint usage);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    public static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string lpText, string lpCaption, uint uType);

    public const int SW_RESTORE = 9;
    private const uint MB_ICONINFORMATION = 0x00000040;

    public static void ShowMessage(string text, string caption) =>
        MessageBoxW(IntPtr.Zero, text, caption, MB_ICONINFORMATION);

    public static bool SupportsLocalRecycleBin(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path));
            if (string.IsNullOrWhiteSpace(root) || root.StartsWith(@"\\", StringComparison.Ordinal))
                return false;

            var drive = new DriveInfo(root);
            return drive.DriveType == DriveType.Fixed;
        }
        catch
        {
            return false;
        }
    }

    public static bool DeleteToRecycleBin(IReadOnlyList<string> paths, IntPtr ownerHwnd, out string? error)
    {
        error = null;
        var existing = paths.Where(p => File.Exists(p) || Directory.Exists(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (existing.Count == 0)
            return true;

        var allLocalFixed = existing.All(SupportsLocalRecycleBin);
        var flags = allLocalFixed
            ? (ushort)(FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_WANTNUKEWARNING)
            : (ushort)(FOF_ALLOWUNDO | FOF_WANTNUKEWARNING);

        var op = new SHFILEOPSTRUCT
        {
            hwnd = ownerHwnd,
            wFunc = FO_DELETE,
            pFrom = string.Join('\0', existing) + "\0\0",
            pTo = null,
            fFlags = flags
        };

        var result = SHFileOperationW(ref op);
        if (result != 0 || op.fAnyOperationsAborted)
        {
            error = op.fAnyOperationsAborted
                ? Tr("Delete operation was cancelled.")
                : Tr("Recycle Bin delete failed (Win32 code {0}).", result);
            return false;
        }

        return true;
    }

    /// <summary>
    /// Copies or moves with Windows' own file operation, as Explorer does: its progress window, its question when a name
    /// is taken, and its speed. <paramref name="destinations"/> is one folder, or one full path for each source.
    /// Copies into the folder they come from get a new name, like "a - Copy.txt".
    /// </summary>
    public static bool Transfer(IReadOnlyList<string> sources, IReadOnlyList<string> destinations, bool move, IntPtr ownerHwnd, out string? error)
    {
        error = null;
        if (sources.Count == 0)
            return true;

        var intoOne = destinations.Count == 1 && sources.Count >= 1 && Directory.Exists(destinations[0]);
        var flags = (ushort)(FOF_ALLOWUNDO | FOF_NOCONFIRMMKDIR | (intoOne ? 0 : FOF_MULTIDESTFILES));
        if (!move && intoOne && sources.Any(s => string.Equals(Path.GetDirectoryName(s), destinations[0].TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)))
            flags |= FOF_RENAMEONCOLLISION;

        var op = new SHFILEOPSTRUCT
        {
            hwnd = ownerHwnd,
            wFunc = move ? FO_MOVE : FO_COPY,
            pFrom = string.Join('\0', sources) + "\0\0",
            pTo = string.Join('\0', destinations) + "\0\0",
            fFlags = flags
        };

        var result = SHFileOperationW(ref op);
        if (op.fAnyOperationsAborted)
        {
            error = Tr("Stopped before everything was done.");
            return false;
        }

        if (result != 0)
        {
            // Windows has already shown its own message for most problems.
            error = Tr("Windows could not finish it (code {0}).", result);
            return false;
        }

        return true;
    }

    public static bool TryGetThumbnailPixels(
        string path,
        int size,
        bool iconOnly,
        out byte[] bgraPixels,
        out int width,
        out int height)
    {
        bgraPixels = Array.Empty<byte>();
        width = 0;
        height = 0;

        if (string.IsNullOrWhiteSpace(path))
            return false;

        IShellItemImageFactory? factory = null;
        var hBitmap = IntPtr.Zero;
        var hdc = IntPtr.Zero;

        try
        {
            var hr = SHCreateItemFromParsingName(path, IntPtr.Zero, IidShellItemImageFactory, out factory);
            if (hr != 0 || factory is null)
                return false;

            var flags = iconOnly
                ? (SIIGBF_ICONONLY | SIIGBF_BIGGERSIZEOK)
                : (SIIGBF_RESIZETOFIT | SIIGBF_BIGGERSIZEOK);

            hr = factory.GetImage(new SIZE { cx = size, cy = size }, flags, out hBitmap);
            if (hr != 0 || hBitmap == IntPtr.Zero)
                return false;

            if (GetObjectW(hBitmap, Marshal.SizeOf<BITMAP>(), out var bmp) == 0 || bmp.bmWidth <= 0 || bmp.bmHeight <= 0)
                return false;

            width = bmp.bmWidth;
            height = bmp.bmHeight;

            var info = new BITMAPINFO
            {
                bmiHeader = new BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                    biWidth = width,
                    biHeight = -height, // Top-down DIB for WriteableBitmap
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = BI_RGB
                }
            };

            hdc = CreateCompatibleDC(IntPtr.Zero);
            if (hdc == IntPtr.Zero)
                return false;

            var pixels = new byte[width * height * 4];
            var lines = GetDIBits(hdc, hBitmap, 0, (uint)height, pixels, ref info, DIB_RGB_COLORS);
            if (lines == 0)
                return false;

            // Opaque image thumbnails from IShellItemImageFactory sometimes leave alpha = 0 across all pixels.
            var hasNonZeroAlpha = false;
            for (var i = 3; i < pixels.Length; i += 4)
            {
                if (pixels[i] != 0)
                {
                    hasNonZeroAlpha = true;
                    break;
                }
            }

            if (!hasNonZeroAlpha)
            {
                for (var i = 3; i < pixels.Length; i += 4)
                    pixels[i] = 255;
            }

            bgraPixels = pixels;
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (hdc != IntPtr.Zero)
                DeleteDC(hdc);
            if (hBitmap != IntPtr.Zero)
                DeleteObject(hBitmap);
            if (factory is not null && Marshal.IsComObject(factory))
                Marshal.ReleaseComObject(factory);
        }
    }

    public static void BringWindowToFront(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return;
        if (IsIconic(hwnd))
            ShowWindow(hwnd, SW_RESTORE);
        SetForegroundWindow(hwnd);
    }
}
