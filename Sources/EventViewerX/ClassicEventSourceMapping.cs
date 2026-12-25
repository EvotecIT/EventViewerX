using System.ComponentModel;
using System.Diagnostics.Eventing.Reader;
using System.Runtime.InteropServices;
using EventViewerX.Native;

namespace EventViewerX;

/// <summary>Tells which log the Event Log service currently uses for a classic source, without writing an event.</summary>
/// <remarks>
/// The service loads a new log slightly before its source. Until then it accepts the source name but uses the
/// Application log, and a writer opened at that moment keeps writing there. Opening a log by source name follows the
/// same mapping, so the record numbers show which log the name leads to.
/// </remarks>
internal static class ClassicEventSourceMapping {
    private const string FallbackLogName = "Application";
    private const int AttemptCount = 100;
    private const int UndeterminedAttemptCount = 10;
    private const int DelayMilliseconds = 100;
    private const int ErrorAccessDenied = 5;

    internal enum State {
        /// <summary>The source leads to a log other than Application.</summary>
        Mapped,
        /// <summary>The source still leads to the Application log.</summary>
        Fallback,
        /// <summary>The two logs look the same, or Windows refused access, which can be temporary.</summary>
        Undetermined,
        /// <summary>The service cannot be asked, for example on a remote computer that blocks it.</summary>
        Unavailable
    }

    /// <summary>Record numbers of one log.</summary>
    internal readonly struct Records {
        internal Records(uint oldest, uint count) {
            Oldest = count == 0 ? 0 : oldest;
            Count = count;
        }

        internal uint Oldest { get; }

        internal uint Count { get; }

        private ulong Next => (ulong)Oldest + Count;

        // Events can arrive between the readings, and both numbers only grow then.
        internal bool IsBetween(Records before, Records after) =>
            Oldest >= before.Oldest && Oldest <= after.Oldest &&
            Next >= before.Next && Next <= after.Next;
    }

    /// <summary>Returns once events from a newly registered source go to its own log.</summary>
    internal static void WaitUntilMapped(
        string sourceName,
        string logName,
        string? machineName) {

        if (string.Equals(
                logName,
                FallbackLogName,
                StringComparison.OrdinalIgnoreCase)) {
            return;
        }
        WaitUntilMapped(
            sourceName,
            logName,
            () => GetState(
                sourceName,
                logName,
                machineName),
            static () => Thread.Sleep(DelayMilliseconds));
    }

    internal static void WaitUntilMapped(
        string sourceName,
        string logName,
        Func<State> getState,
        Action wait) {

        int undetermined = 0;
        for (int attempt = 1; ; attempt++) {
            switch (getState()) {
                case State.Mapped:
                case State.Unavailable:
                    return;
                case State.Undetermined when
                    ++undetermined >= UndeterminedAttemptCount:
                    // Measured delays are well below this one, so the source is in use by now.
                    return;
            }
            if (attempt >= AttemptCount) {
                throw new InvalidOperationException(
                    $"The Event Log service still sends events from source '{sourceName}' to the Application log instead of '{logName}' after {AttemptCount * DelayMilliseconds / 1000} seconds.");
            }
            wait();
        }
    }

    internal static State GetState(
        string sourceName,
        string logName,
        string? machineName) {

        try {
            Records before = Read(FallbackLogName, machineName);
            Records source = Read(sourceName, machineName);
            Records after = Read(FallbackLogName, machineName);
            return Compare(
                before,
                source,
                after,
                () => ReadChannel(logName, machineName));
        } catch (Win32Exception exception) {
            return exception.NativeErrorCode == ErrorAccessDenied
                ? State.Undetermined
                : State.Unavailable;
        } catch (UnauthorizedAccessException) {
            return State.Undetermined;
        } catch (Exception exception)
            when (exception is EventLogException or TimeoutException) {
            return State.Unavailable;
        }
    }

    internal static State Compare(
        Records fallbackBefore,
        Records source,
        Records fallbackAfter,
        Func<Records?> readLog) {

        if (fallbackAfter.Count < fallbackBefore.Count) {
            // The Application log was cleared or dropped old events meanwhile, so the readings cannot be compared.
            return State.Undetermined;
        }
        if (!source.IsBetween(fallbackBefore, fallbackAfter)) {
            return State.Mapped;
        }
        // Both logs can be empty, or hold the same record numbers by chance.
        return readLog()?.IsBetween(
                fallbackBefore,
                fallbackAfter) == true
            ? State.Undetermined
            : State.Fallback;
    }

    // Unlike opening a log by source name, this never leads to the Application log instead.
    private static Records? ReadChannel(
        string logName,
        string? machineName) {

        if (!EventLogTarget.IsLocalMachine(machineName)) {
            EventLogPortCheck.EnsureOpen(
                machineName!.Trim(),
                Settings.RpcProbePort,
                Settings.SessionTimeoutMs,
                CancellationToken.None);
        }
        try {
            using var session =
                EventLogTarget.IsLocalMachine(machineName)
                    ? new EventLogSession()
                    : new EventLogSession(machineName);
            EventLogInformation log =
                session.GetLogInformation(
                    logName,
                    PathType.LogName);
            return new Records(
                unchecked((uint)log.OldestRecordNumber.GetValueOrDefault()),
                unchecked((uint)log.RecordCount.GetValueOrDefault()));
        } catch (EventLogNotFoundException) {
            return null;
        }
    }

    private static Records Read(
        string sourceOrLogName,
        string? machineName) {

        IntPtr handle = OpenEventLog(
            EventLogTarget.IsLocalMachine(machineName)
                ? null
                : machineName,
            sourceOrLogName);
        if (handle == IntPtr.Zero) {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        try {
            if (!GetOldestEventLogRecord(handle, out uint oldest) ||
                !GetNumberOfEventLogRecords(handle, out uint count)) {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            return new Records(oldest, count);
        } finally {
            CloseEventLog(handle);
        }
    }

    [DllImport("advapi32.dll", EntryPoint = "OpenEventLogW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern IntPtr OpenEventLog(
        string? serverName,
        string sourceName);

    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetOldestEventLogRecord(
        IntPtr eventLog,
        out uint oldestRecord);

    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNumberOfEventLogRecords(
        IntPtr eventLog,
        out uint numberOfRecords);

    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseEventLog(IntPtr eventLog);
}
