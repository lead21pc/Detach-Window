// The way open handles are listed and named here is ported from File Locksmith of Microsoft PowerToys
// (src/modules/FileLocksmith/FileLocksmithLibInterop, commit 39881e9), which comes with this licence:
//
// The MIT License
//
// Copyright (c) Microsoft Corporation. All rights reserved.
//
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in
// all copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
// THE SOFTWARE.

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using FoldCall.Core;
using Microsoft.Win32.SafeHandles;

namespace FoldCall.Interop;

/// <summary>
/// The programs that hold a file or folder open, or anything inside a folder, or run from there: what Windows means when
/// it refuses a rename because the item is in use. It only looks. No handle is closed and no program is stopped.
/// Programs of another user, or running as administrator, cannot be seen and are left out.
/// </summary>
/// <remarks>
/// Windows documents no call for this. Like File Locksmith, it reads the handle table of the system
/// (<c>NtQuerySystemInformation</c>), copies every file handle into this process and asks its name. Asking can hang on
/// some handles, so that is done on a thread of its own, which is left behind when it takes too long.
/// </remarks>
[SupportedOSPlatform("windows")]
public static class ItemUsers
{
    private const int SystemExtendedHandleInformation = 64;
    private const int ObjectNameInformation = 1;
    private const uint StatusInfoLengthMismatch = 0xC0000004;
    private const uint ProcessDupHandle = 0x0040, ProcessQueryLimitedInformation = 0x1000;
    private const uint DuplicateSameAccess = 0x2;
    private const uint FileTypeDisk = 1;
    private const uint OpenExisting = 3, FileFlagBackupSemantics = 0x02000000;
    private const int NameBufferSize = 64 * 1024;
    private const int MaxStalls = 20;

    public static readonly TimeSpan DefaultBudget = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan StallTimeout = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// Who uses <paramref name="path"/>, by process, with the paths each one holds. Gives what it found within
    /// <paramref name="budget"/>, and nothing when the system cannot be asked.
    /// </summary>
    public static IReadOnlyList<ItemUser> Find(string path, TimeSpan budget)
    {
        try
        {
            return FindCore(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)), budget);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            TraceLog.Line($"item users: {ex.GetType().Name} {ex.Message}");
            return [];
        }
    }

    private static List<ItemUser> FindCore(string target, TimeSpan budget)
    {
        var clock = Stopwatch.StartNew();
        var found = new Dictionary<int, SortedSet<string>>();
        void Note(int pid, string path)
        {
            if (!found.TryGetValue(pid, out var paths))
                found[pid] = paths = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            paths.Add(path);
        }

        // A program started from there holds its own file without a handle that can be listed.
        foreach (var (pid, image) in ProcessImages())
        {
            if (Contains(target, image))
                Note(pid, image);
        }

        using var own = CreateFileW(target, 0, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, OpenExisting, FileFlagBackupSemantics, IntPtr.Zero);
        if (own.IsInvalid)
            return Result(found);
        var kernelTarget = KernelName(own.DangerousGetHandle());
        if (kernelTarget.Length == 0)
            return Result(found);

        var table = HandleTable();
        try
        {
            if (table == IntPtr.Zero)
                return Result(found);

            var size = 3 * IntPtr.Size + 16;
            var count = (long)Marshal.ReadIntPtr(table);
            var first = table + 2 * IntPtr.Size;
            var self = Environment.ProcessId;
            var ownValue = own.DangerousGetHandle();

            // Every kind of object has a number in the table; that of files is learned from the handle opened above.
            int? fileType = null;
            for (long i = 0; i < count && fileType is null; i++)
            {
                var entry = first + (int)(i * size);
                if ((long)Marshal.ReadIntPtr(entry, IntPtr.Size) == self && Marshal.ReadIntPtr(entry, 2 * IntPtr.Size) == ownValue)
                    fileType = (ushort)Marshal.ReadInt16(entry, 3 * IntPtr.Size + 6);
            }

            if (fileType is null)
                return Result(found);

            var processes = new Dictionary<int, IntPtr>();
            using var names = new NameWorker(StallTimeout);
            try
            {
                for (long i = 0; i < count && clock.Elapsed < budget && names.Stalls < MaxStalls; i++)
                {
                    var entry = first + (int)(i * size);
                    if ((ushort)Marshal.ReadInt16(entry, 3 * IntPtr.Size + 6) != fileType)
                        continue;
                    var pid = (int)(long)Marshal.ReadIntPtr(entry, IntPtr.Size);
                    var value = Marshal.ReadIntPtr(entry, 2 * IntPtr.Size);
                    if (pid == self && value == ownValue)
                        continue;

                    if (!processes.TryGetValue(pid, out var process))
                        processes[pid] = process = OpenProcess(ProcessDupHandle, false, (uint)pid);
                    if (process == IntPtr.Zero)
                        continue;
                    if (!DuplicateHandle(process, value, GetCurrentProcess(), out var copy, 0, false, DuplicateSameAccess))
                        continue;

                    // The worker closes the copy.
                    if (names.Query(copy) is { Length: > 0 } name && Within(kernelTarget, name) is { } rest)
                        Note(pid, target + rest);
                }
            }
            finally
            {
                foreach (var process in processes.Values.Where(p => p != IntPtr.Zero))
                    CloseHandle(process);
            }
        }
        finally
        {
            if (table != IntPtr.Zero)
                Marshal.FreeHGlobal(table);
        }

        return Result(found);
    }

    private static List<ItemUser> Result(Dictionary<int, SortedSet<string>> found) => found
        .Select(f => new ItemUser(f.Key, ProgramName(f.Key), f.Value.ToList()))
        .OrderBy(u => u.Program, StringComparer.OrdinalIgnoreCase)
        .ThenBy(u => u.ProcessId)
        .ToList();

    /// <summary>The path itself or what is below it, as the part after it ("" or "\a\b"), or null.</summary>
    private static string? Within(string kernelTarget, string kernelName)
    {
        if (kernelName.Equals(kernelTarget, StringComparison.OrdinalIgnoreCase))
            return "";
        var prefix = kernelTarget.EndsWith('\\') ? kernelTarget : kernelTarget + "\\";
        return kernelName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? "\\" + kernelName[prefix.Length..] : null;
    }

    private static bool Contains(string target, string path) =>
        path.Equals(target, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(Path.EndsInDirectorySeparator(target) ? target : target + "\\", StringComparison.OrdinalIgnoreCase);

    private static string ProgramName(int pid)
    {
        if (ImagePath(pid) is { } image)
            return Path.GetFileName(image);
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.ProcessName + ".exe";
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return $"PID {pid}";
        }
    }

    private static IEnumerable<(int Pid, string Image)> ProcessImages()
    {
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                if (ImagePath(process.Id) is { } image)
                    yield return (process.Id, image);
            }
        }
    }

    private static string? ImagePath(int pid)
    {
        var process = OpenProcess(ProcessQueryLimitedInformation, false, (uint)pid);
        if (process == IntPtr.Zero)
            return null;
        try
        {
            var buffer = new char[32768];
            var length = buffer.Length;
            return QueryFullProcessImageNameW(process, 0, buffer, ref length) ? new string(buffer, 0, length) : null;
        }
        finally
        {
            CloseHandle(process);
        }
    }

    /// <summary>The handle table of the whole system, to be freed by the caller; zero when it cannot be read.</summary>
    private static IntPtr HandleTable()
    {
        var length = 4 * 1024 * 1024;
        while (length <= 1024 * 1024 * 1024)
        {
            var buffer = Marshal.AllocHGlobal(length);
            var status = (uint)NtQuerySystemInformation(SystemExtendedHandleInformation, buffer, length, out var needed);
            if (status == 0)
                return buffer;
            Marshal.FreeHGlobal(buffer);
            if (status != StatusInfoLengthMismatch)
                return IntPtr.Zero;
            length = Math.Max(length * 2, needed + 1024 * 1024);
        }

        return IntPtr.Zero;
    }

    /// <summary>The name of a handle of this process that cannot hang, such as one it opened itself.</summary>
    private static string KernelName(IntPtr handle)
    {
        var buffer = Marshal.AllocHGlobal(NameBufferSize);
        try
        {
            return GetFileType(handle) == FileTypeDisk && NtQueryObject(handle, ObjectNameInformation, buffer, NameBufferSize, out _) >= 0
                ? ReadName(buffer)
                : "";
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static string ReadName(IntPtr buffer)
    {
        var bytes = (ushort)Marshal.ReadInt16(buffer);
        var text = Marshal.ReadIntPtr(buffer, IntPtr.Size);
        return bytes == 0 || text == IntPtr.Zero ? "" : Marshal.PtrToStringUni(text, bytes / 2);
    }

    /// <summary>
    /// Asks the names of handles on a thread of its own. A thread that hangs is left behind and closes its handle when it
    /// wakes up; the next question goes to a new thread. A thread left behind touches nothing but its own block.
    /// </summary>
    private sealed class NameWorker(TimeSpan stallTimeout) : IDisposable
    {
        private const int Busy = 0, Done = 1, Abandoned = 2;

        private sealed class Block
        {
            public readonly AutoResetEvent Request = new(false), Finished = new(false);
            public readonly IntPtr Buffer = Marshal.AllocHGlobal(NameBufferSize);
            public IntPtr Handle;
            public bool Disk;
            public int Status;
            public int State;
        }

        private Block? _block;

        public int Stalls { get; private set; }

        /// <summary>Takes the handle and closes it. The name of a file on a disk, "" for anything else, or null when it hung.</summary>
        public string? Query(IntPtr handle)
        {
            var block = _block ??= Start();
            block.Handle = handle;
            block.Disk = false;
            Volatile.Write(ref block.State, Busy);
            block.Request.Set();

            if (!block.Finished.WaitOne(stallTimeout))
            {
                if (Interlocked.CompareExchange(ref block.State, Abandoned, Busy) == Busy)
                {
                    _block = null;
                    Stalls++;
                    return null;
                }

                block.Finished.WaitOne(); // It finished just as the wait ended.
            }

            CloseHandle(handle);
            return block.Disk && block.Status >= 0 ? ReadName(block.Buffer) : "";
        }

        public void Dispose()
        {
            if (_block is { } block)
            {
                block.Handle = IntPtr.Zero;
                block.Request.Set();
                _block = null;
            }
        }

        private static Block Start()
        {
            var block = new Block();
            new Thread(() => Run(block)) { IsBackground = true, Name = "Item users" }.Start();
            return block;
        }

        private static void Run(Block block)
        {
            while (true)
            {
                block.Request.WaitOne();
                var handle = block.Handle;
                if (handle == IntPtr.Zero)
                    break;

                block.Disk = GetFileType(handle) == FileTypeDisk;
                if (block.Disk)
                    block.Status = NtQueryObject(handle, ObjectNameInformation, block.Buffer, NameBufferSize, out _);

                if (Interlocked.CompareExchange(ref block.State, Done, Busy) == Abandoned)
                {
                    CloseHandle(handle); // Given up on; the handle is this thread's to close.
                    break;
                }

                block.Finished.Set();
            }

            block.Request.Dispose();
            block.Finished.Dispose();
            Marshal.FreeHGlobal(block.Buffer);
        }
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int informationClass, IntPtr information, int length, out int returnLength);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryObject(IntPtr handle, int informationClass, IntPtr information, int length, out int returnLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DuplicateHandle(IntPtr sourceProcess, IntPtr sourceHandle, IntPtr targetProcess, out IntPtr targetHandle,
        uint access, bool inherit, uint options);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll")]
    private static extern uint GetFileType(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageNameW(IntPtr process, uint flags, [Out] char[] name, ref int size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, FileShare share, IntPtr security, uint disposition, uint flags,
        IntPtr template);
}
