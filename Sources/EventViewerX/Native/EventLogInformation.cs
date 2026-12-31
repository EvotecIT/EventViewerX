using System.Runtime.InteropServices;
using static EventViewerX.Native.WindowsEventNativeMethods;

namespace EventViewerX.Native;

/// <summary>Size, times and record numbers of one log at the moment it was read.</summary>
internal sealed class EventLogInformation {
    internal EventLogInformation(string logName, EventLogSession session) {
        using WindowsEventNativeMethods.EventHandle log = EvtOpenLog(session.Handle, logName, OpenLogFlags.ChannelPath);
        if (log.IsInvalid) {
            throw EventLogException.FromError(Marshal.GetLastWin32Error());
        }
        object? Read(LogPropertyId property) => WindowsEventPropertyValue.Read(
            (int size, IntPtr buffer, out int used) => EvtGetLogInfo(log, property, size, buffer, out used));
        CreationTime = Read(LogPropertyId.CreationTime) as DateTime?;
        LastAccessTime = Read(LogPropertyId.LastAccessTime) as DateTime?;
        LastWriteTime = Read(LogPropertyId.LastWriteTime) as DateTime?;
        FileSize = (long?)(Read(LogPropertyId.FileSize) as ulong?);
        Attributes = (int?)(Read(LogPropertyId.Attributes) as uint?);
        RecordCount = (long?)(Read(LogPropertyId.NumberOfLogRecords) as ulong?);
        OldestRecordNumber = (long?)(Read(LogPropertyId.OldestRecordNumber) as ulong?);
        IsLogFull = Read(LogPropertyId.Full) as bool?;
    }

    internal DateTime? CreationTime { get; }

    internal DateTime? LastAccessTime { get; }

    internal DateTime? LastWriteTime { get; }

    internal long? FileSize { get; }

    internal int? Attributes { get; }

    internal long? RecordCount { get; }

    internal long? OldestRecordNumber { get; }

    internal bool? IsLogFull { get; }
}
