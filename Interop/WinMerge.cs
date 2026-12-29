using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace FoldCall.Interop;

/// <summary>
/// WinMerge, when the user has it, to compare what is inside two files or two folders. FoldCall's own comparison reads
/// only names, sizes and dates; this hands the contents to a program made for them. Nothing is installed or required.
/// </summary>
public static class WinMerge
{
    private const string Program = "WinMergeU.exe";

    /// <summary>Where WinMerge is on this computer, or null: as Windows registers it, else where its setup puts it.</summary>
    [SupportedOSPlatform("windows")]
    public static string? Find()
    {
        static string? Registered(RegistryKey root, RegistryView view)
        {
            try
            {
                using var key = RegistryKey.OpenBaseKey(root == Registry.CurrentUser ? RegistryHive.CurrentUser : RegistryHive.LocalMachine, view)
                    .OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{Program}");
                return key?.GetValue(null) as string;
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
            {
                return null;
            }
        }

        string? Under(Environment.SpecialFolder folder) =>
            Environment.GetFolderPath(folder) is { Length: > 0 } root ? Path.Combine(root, "WinMerge", Program) : null;

        return Locate([
            Registered(Registry.CurrentUser, RegistryView.Default),
            Registered(Registry.LocalMachine, RegistryView.Registry64),
            Registered(Registry.LocalMachine, RegistryView.Registry32),
            Under(Environment.SpecialFolder.ProgramFiles),
            Under(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) is { Length: > 0 } local ? Path.Combine(local, "Programs", "WinMerge", Program) : null,
        ]);
    }

    /// <summary>The first of these places where the program really is.</summary>
    public static string? Locate(IEnumerable<string?> places) =>
        places.Select(p => p?.Trim().Trim('"'))
            .FirstOrDefault(p => !string.IsNullOrEmpty(p) && Path.IsPathFullyQualified(p) && File.Exists(p));

    /// <summary>
    /// What WinMerge is given: the two paths, its recent list left alone, and for two folders everything below them too.
    /// </summary>
    public static IReadOnlyList<string> Arguments(string left, string right, bool folders) =>
        folders ? ["/u", "/r", left, right] : ["/u", left, right];

    /// <summary>Starts WinMerge on the two paths; the problem, or null.</summary>
    public static string? Start(string program, string left, string right, bool folders)
    {
        try
        {
            var start = new ProcessStartInfo(program) { UseShellExecute = false };
            foreach (var argument in Arguments(left, right, folders))
                start.ArgumentList.Add(argument);
            Process.Start(start)?.Dispose();
            return null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return ex.Message;
        }
    }
}
