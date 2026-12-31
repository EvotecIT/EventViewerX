using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace EventViewerX.Native;

/// <summary>The Windows calls for classic logs and their sources.</summary>
internal static class ClassicEventNativeMethods {
    private const int LoadLibraryAsDataFile = 0x2;
    private const int FormatFromModule = 0x800;
    private const int FormatIgnoreInserts = 0x200;

    /// <summary>A classic log that is open for reading.</summary>
    internal sealed class LogHandle : SafeHandleZeroOrMinusOneIsInvalid {
        internal LogHandle()
            : base(true) {
        }

        protected override bool ReleaseHandle() => CloseEventLog(handle);
    }

    /// <summary>A source that is open for writing.</summary>
    internal sealed class SourceHandle : SafeHandleZeroOrMinusOneIsInvalid {
        internal SourceHandle()
            : base(true) {
        }

        protected override bool ReleaseHandle() => DeregisterEventSource(handle);
    }

    private sealed class LibraryHandle : SafeHandleZeroOrMinusOneIsInvalid {
        internal LibraryHandle()
            : base(true) {
        }

        protected override bool ReleaseHandle() => FreeLibrary(handle);
    }

    /// <summary>Reports one event with its insertion strings and binary data.</summary>
    internal static unsafe void Report(
        SourceHandle source,
        EventLogEntryType entryType,
        int category,
        int eventId,
        string[] strings,
        byte[] data) {

        var pinned = new GCHandle[strings.Length];
        var pointers = new IntPtr[strings.Length];
        try {
            for (int index = 0; index < strings.Length; index++) {
                pinned[index] = GCHandle.Alloc(strings[index], GCHandleType.Pinned);
                pointers[index] = pinned[index].AddrOfPinnedObject();
            }
            if (!ReportEvent(
                    source,
                    (ushort)entryType,
                    (ushort)category,
                    (uint)eventId,
                    IntPtr.Zero,
                    (ushort)strings.Length,
                    (uint)data.Length,
                    pointers,
                    data)) {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
        } finally {
            foreach (GCHandle text in pinned) {
                if (text.IsAllocated) {
                    text.Free();
                }
            }
        }
    }

    /// <summary>Returns a text of a message file, or null when the file or text is missing.</summary>
    internal static string? ReadMessage(string path, int messageId) {
        using LibraryHandle module = LoadLibrary(path, IntPtr.Zero, LoadLibraryAsDataFile);
        if (module.IsInvalid) {
            return null;
        }
        var buffer = new char[1024];
        int length = FormatMessage(
            FormatFromModule | FormatIgnoreInserts,
            module,
            messageId,
            0,
            buffer,
            buffer.Length,
            IntPtr.Zero);
        return length == 0 ? null : new string(buffer, 0, length).TrimEnd('\r', '\n');
    }

    [DllImport("advapi32.dll", EntryPoint = "OpenEventLogW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    internal static extern LogHandle OpenEventLog(
        string? serverName,
        string sourceName);

    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetOldestEventLogRecord(
        LogHandle eventLog,
        out uint oldestRecord);

    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetNumberOfEventLogRecords(
        LogHandle eventLog,
        out uint numberOfRecords);

    [DllImport("advapi32.dll", EntryPoint = "ClearEventLogW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ClearEventLog(
        LogHandle eventLog,
        string? backupFileName);

    [DllImport("advapi32.dll", EntryPoint = "RegisterEventSourceW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    internal static extern SourceHandle RegisterEventSource(
        string? serverName,
        string sourceName);

    [DllImport("advapi32.dll", EntryPoint = "ReportEventW", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReportEvent(
        SourceHandle eventLog,
        ushort type,
        ushort category,
        uint eventId,
        IntPtr userSid,
        ushort stringCount,
        uint dataSize,
        IntPtr[] strings,
        byte[] rawData);

    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseEventLog(IntPtr eventLog);

    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeregisterEventSource(IntPtr eventLog);

    [DllImport("kernel32.dll", EntryPoint = "LoadLibraryExW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern LibraryHandle LoadLibrary(
        string fileName,
        IntPtr reserved,
        int flags);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FreeLibrary(IntPtr module);

    [DllImport("kernel32.dll", EntryPoint = "FormatMessageW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern int FormatMessage(
        int flags,
        LibraryHandle source,
        int messageId,
        int languageId,
        [Out] char[] buffer,
        int size,
        IntPtr arguments);
}
