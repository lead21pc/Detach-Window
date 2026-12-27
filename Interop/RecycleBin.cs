using System.Buffers.Binary;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using static FoldCall.Core.Texts;

namespace FoldCall.Interop;

/// <summary>
/// Puts items back from the Recycle Bin. Each item there is a pair of files in <c>X:\$Recycle.Bin\&lt;user&gt;</c>:
/// <c>$I…</c> says where it came from and when, <c>$R…</c> is the item itself.
/// </summary>
public static class RecycleBin
{
    public sealed record Entry(string OriginalPath, DateTime DeletedUtc, string InfoFile, string ItemPath);

    /// <summary>Reads a <c>$I</c> file: version 1 (Windows Vista to 8.1) or 2 (Windows 10 and later). Null if it is neither.</summary>
    public static (string OriginalPath, DateTime DeletedUtc)? ReadInfo(ReadOnlySpan<byte> info)
    {
        if (info.Length < 24)
            return null;

        var version = BinaryPrimitives.ReadInt64LittleEndian(info);
        var deleted = BinaryPrimitives.ReadInt64LittleEndian(info[16..]);
        ReadOnlySpan<byte> name;
        if (version == 1 && info.Length >= 24 + 520)
        {
            name = info.Slice(24, 520);
        }
        else if (version == 2 && info.Length >= 28)
        {
            var chars = BinaryPrimitives.ReadInt32LittleEndian(info[24..]);
            if (chars <= 0 || 28 + chars * 2L > info.Length)
                return null;
            name = info.Slice(28, chars * 2);
        }
        else
        {
            return null;
        }

        var path = Encoding.Unicode.GetString(name).Split('\0')[0];
        if (path.Length == 0 || deleted <= 0)
            return null;
        return (path, DateTime.FromFileTimeUtc(deleted));
    }

    /// <summary>Writes a version 2 <c>$I</c> file, for tests.</summary>
    public static byte[] WriteInfo(string originalPath, long size, DateTime deletedUtc)
    {
        var name = Encoding.Unicode.GetBytes(originalPath + "\0");
        var info = new byte[28 + name.Length];
        BinaryPrimitives.WriteInt64LittleEndian(info, 2);
        BinaryPrimitives.WriteInt64LittleEndian(info.AsSpan(8), size);
        BinaryPrimitives.WriteInt64LittleEndian(info.AsSpan(16), deletedUtc.ToFileTimeUtc());
        BinaryPrimitives.WriteInt32LittleEndian(info.AsSpan(24), name.Length / 2);
        name.CopyTo(info, 28);
        return info;
    }

    /// <summary>The items of one bin folder.</summary>
    public static List<Entry> Read(string binFolder)
    {
        var entries = new List<Entry>();
        try
        {
            foreach (var infoFile in Directory.EnumerateFiles(binFolder, "$I*"))
            {
                try
                {
                    if (ReadInfo(File.ReadAllBytes(infoFile)) is var (original, deleted))
                        entries.Add(new Entry(original, deleted, infoFile, Path.Combine(binFolder, "$R" + Path.GetFileName(infoFile)[2..])));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return entries;
    }

    /// <summary>
    /// Puts back each path that went to the bin at <paramref name="sinceUtc"/> or later, the newest copy of it.
    /// Returns the problems, one per path that could not come back.
    /// </summary>
    public static List<string> Restore(IReadOnlyList<string> originals, DateTime sinceUtc, Func<string, string> binFolderFor)
    {
        var problems = new List<string>();
        var bins = new Dictionary<string, List<Entry>>(StringComparer.OrdinalIgnoreCase);
        foreach (var original in originals)
        {
            var name = Path.GetFileName(original.TrimEnd('\\', '/'));
            var bin = binFolderFor(original);
            if (!bins.TryGetValue(bin, out var entries))
                bins[bin] = entries = Read(bin);

            var entry = entries
                .Where(e => string.Equals(e.OriginalPath, original, StringComparison.OrdinalIgnoreCase) && e.DeletedUtc >= sinceUtc.AddSeconds(-5))
                .MaxBy(e => e.DeletedUtc);
            if (entry is null || !Path.Exists(entry.ItemPath))
            {
                problems.Add(Tr("{0}: it is no longer in the Recycle Bin.", name));
                continue;
            }

            if (Path.Exists(original))
            {
                problems.Add(Tr("{0}: something with that name is there again.", name));
                continue;
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(original)!);
                if (Directory.Exists(entry.ItemPath))
                    Directory.Move(entry.ItemPath, original);
                else
                    File.Move(entry.ItemPath, original);
                File.Delete(entry.InfoFile);
                entries.Remove(entry);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                problems.Add($"{name}: {ex.Message}");
            }
        }

        return problems;
    }

    /// <summary>The bin folder of the signed-in user on the drive of a path.</summary>
    [SupportedOSPlatform("windows")]
    public static string FolderFor(string path) =>
        Path.Combine(Path.GetPathRoot(Path.GetFullPath(path))!, "$Recycle.Bin", WindowsIdentity.GetCurrent().User!.Value);
}
