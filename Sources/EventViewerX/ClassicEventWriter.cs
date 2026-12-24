using System.ComponentModel;
using System.Diagnostics;
using System.Security;
using Microsoft.Win32;

namespace EventViewerX;

/// <summary>
/// Writes repeatedly through one registered classic source. The source is
/// resolved and the log connection opened once, so later writes only send the
/// event. Instances can be shared between threads; writes are serialized.
/// </summary>
/// <remarks>
/// For a local log, each write confirms that the source is still registered
/// and throws <see cref="InvalidOperationException"/> after it was removed.
/// Remote writers check only when they are opened.
/// Windows can refuse a write with "Access is denied" while any classic log or
/// source is being added or removed. Such a write is repeated for a few
/// milliseconds. A refusal that lasts, such as a missing permission, is thrown.
/// The same applies when .NET overlooks the registered source at that moment.
/// </remarks>
public sealed class ClassicEventWriter : IDisposable {
    private const int RefusedWriteAttemptCount = 4;
    private const int RefusedWriteDelayMilliseconds = 10;
    private const int ErrorAccessDenied = 5;

    private readonly object _sync = new();
    private readonly EventLog _log;
    private readonly RegistryKey? _logRegistration;
    private bool _disposed;

    private ClassicEventWriter(
        string sourceName,
        string logName,
        string? machineName) {

        SourceName = sourceName;
        LogName = logName;
        MachineName = machineName;
        _log = ClassicEventLogManager.OpenLog(
            logName,
            machineName,
            sourceName);
        if (EventLogTarget.IsLocalMachine(machineName)) {
            _logRegistration = Registry.LocalMachine.OpenSubKey(
                $@"SYSTEM\CurrentControlSet\Services\EventLog\{logName}",
                writable: false) ??
                throw ClassicEventLogManager.CreateMissingSourceException(
                    sourceName,
                    logName);
        }
    }

    /// <summary>Registered source used by every write.</summary>
    public string SourceName { get; }

    /// <summary>Classic log that owns the source.</summary>
    public string LogName { get; }

    /// <summary>Remote computer, or null for the local computer.</summary>
    public string? MachineName { get; }

    /// <summary>Opens a writer for a source registered to the requested log.</summary>
    /// <param name="sourceName">Registered source name.</param>
    /// <param name="logName">Classic log that owns the source.</param>
    /// <param name="machineName">Optional remote computer; null targets the local computer.</param>
    /// <param name="createSourceIfMissing">Registers a missing source first. This normally requires elevation.</param>
    /// <exception cref="InvalidOperationException">The source is not registered to the log.</exception>
    public static ClassicEventWriter Open(
        string sourceName,
        string logName,
        string? machineName = null,
        bool createSourceIfMissing = false) {

        if (!ClassicEventLogManager.SourceExists(
                sourceName,
                logName,
                machineName)) {
            if (!createSourceIfMissing) {
                throw ClassicEventLogManager.CreateMissingSourceException(
                    sourceName,
                    logName);
            }
            ClassicEventLogManager.EnsureSource(
                new ClassicEventSourceConfiguration {
                    SourceName = sourceName,
                    LogName = logName,
                    MachineName = machineName
                });
        }
        return new ClassicEventWriter(
            sourceName,
            logName,
            machineName);
    }

    /// <summary>Writes one event.</summary>
    /// <param name="message">Message text or first insertion string.</param>
    /// <param name="eventId">Event identifier in the UInt16 range.</param>
    /// <param name="entryType">Entry severity/type.</param>
    /// <param name="category">Category in the Int16 non-negative range.</param>
    /// <param name="replacementStrings">Optional additional insertion strings.</param>
    /// <param name="rawData">Optional raw payload.</param>
    /// <exception cref="InvalidOperationException">The local source was removed after the writer was opened.</exception>
    public void Write(
        string message,
        int eventId,
        EventLogEntryType entryType = EventLogEntryType.Information,
        int category = 0,
        IReadOnlyList<string>? replacementStrings = null,
        byte[]? rawData = null) {

        ClassicEventLogManager.ValidateEvent(
            message,
            eventId,
            entryType,
            category);
        lock (_sync) {
            if (_disposed) {
                throw new ObjectDisposedException(
                    nameof(ClassicEventWriter));
            }
            ExecuteWriteWithRetry(
                () => {
                    ThrowIfSourceWasRemoved();
                    WriteCore(
                        message,
                        eventId,
                        entryType,
                        category,
                        replacementStrings,
                        rawData);
                },
                static milliseconds => Thread.Sleep(milliseconds));
        }
    }

    // The Event Log service reloads its logs whenever one is added or removed, and meanwhile refuses single writes to any
    // log, including settled logs with an open connection. The next attempt nearly always succeeds, so the first retry is
    // immediate. A refused event was not recorded, so repeating it does not duplicate it.
    // Before its first write, EventLog also searches every log for the source. A log that is removed during that search can
    // make it miss a registered source, which this class has already confirmed. Nothing has been written by then.
    internal static void ExecuteWriteWithRetry(
        Action write,
        Action<int> wait) {

        for (int attempt = 1; ; attempt++) {
            try {
                write();
                return;
            } catch (Exception exception) when (
                attempt < RefusedWriteAttemptCount &&
                (IsAccessDenied(exception) ||
                 IsFailedSourceSearch(exception))) {
                if (attempt > 1) {
                    wait((attempt - 1) *
                         RefusedWriteDelayMilliseconds);
                }
            }
        }
    }

    // EventLog wraps the error when it cannot connect and throws it directly when the write itself is refused.
    private static bool IsAccessDenied(Exception exception) =>
        (exception as Win32Exception ??
         (exception as InvalidOperationException)?.InnerException
             as Win32Exception)?.NativeErrorCode ==
        ErrorAccessDenied;

    // EventLog reports a log mismatch, or missing access to other logs when the account cannot read all of them. The
    // messages are localized, so an invalid event, which has the same exception type, is also tried again before it fails.
    private static bool IsFailedSourceSearch(Exception exception) =>
        exception.GetType() == typeof(ArgumentException) ||
        exception is SecurityException;

    /// <summary>Closes the log connection.</summary>
    public void Dispose() {
        lock (_sync) {
            if (_disposed) {
                return;
            }
            _disposed = true;
            _log.Dispose();
            _logRegistration?.Dispose();
        }
    }

    private void WriteCore(
        string message,
        int eventId,
        EventLogEntryType entryType,
        int category,
        IReadOnlyList<string>? replacementStrings,
        byte[]? rawData) {

        if (rawData == null &&
            (replacementStrings == null ||
             replacementStrings.Count == 0)) {
            _log.WriteEntry(
                message,
                entryType,
                eventId,
                checked((short)category));
            return;
        }

        int additionalCount = replacementStrings?.Count ?? 0;
        var insertionStrings = new object[additionalCount + 1];
        insertionStrings[0] = message;
        for (int index = 0; index < additionalCount; index++) {
            insertionStrings[index + 1] = replacementStrings![index];
        }
        _log.WriteEvent(
            new EventInstance(
                eventId,
                category,
                entryType),
            rawData,
            insertionStrings);
    }

    private void ThrowIfSourceWasRemoved() {
        if (_logRegistration == null) {
            return;
        }
        // An open event-log handle outlives its registration, so Windows
        // would keep accepting events that no longer have a registered source.
        using RegistryKey? registration =
            _logRegistration.OpenSubKey(
                SourceName,
                writable: false);
        if (registration == null) {
            throw ClassicEventLogManager.CreateMissingSourceException(
                SourceName,
                LogName);
        }
    }
}
