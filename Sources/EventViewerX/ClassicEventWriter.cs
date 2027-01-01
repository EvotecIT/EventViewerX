using System.ComponentModel;
using System.Runtime.InteropServices;
using EventViewerX.Native;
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
/// </remarks>
public sealed class ClassicEventWriter : IDisposable {
    private const int RefusedWriteAttemptCount = 4;
    private const int RefusedWriteDelayMilliseconds = 10;
    private const int ErrorAccessDenied = 5;
    private const int MaximumStringLength = 32766;
    private const int MaximumStringCount = 255;

    private readonly object _sync = new();
    // Opened by the first write.
    private ClassicEventNativeMethods.SourceHandle? _source;
    private readonly RegistryKey? _logRegistration;
    private bool _disposed;

    private ClassicEventWriter(
        string sourceName,
        string logName,
        string? machineName) {

        SourceName = sourceName;
        LogName = logName;
        MachineName = machineName;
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
    internal static void ExecuteWriteWithRetry(
        Action write,
        Action<int> wait) {

        for (int attempt = 1; ; attempt++) {
            try {
                write();
                return;
            } catch (Exception exception) when (
                attempt < RefusedWriteAttemptCount &&
                IsAccessDenied(exception)) {
                if (attempt > 1) {
                    wait((attempt - 1) *
                         RefusedWriteDelayMilliseconds);
                }
            }
        }
    }

    // The error is wrapped when the source can't be opened, and thrown directly when the write itself is refused.
    private static bool IsAccessDenied(Exception exception) =>
        (exception as Win32Exception ??
         (exception as InvalidOperationException)?.InnerException
             as Win32Exception)?.NativeErrorCode ==
        ErrorAccessDenied;

    /// <summary>Closes the log connection.</summary>
    public void Dispose() {
        lock (_sync) {
            if (_disposed) {
                return;
            }
            _disposed = true;
            _source?.Dispose();
            _logRegistration?.Dispose();
        }
    }

    /// <summary>Returns the texts of an event, and refuses those that Windows can't record as they are.</summary>
    internal static string[] GetInsertionStrings(string message, IReadOnlyList<string>? replacementStrings) {
        string[] texts = new[] { message }
            .Concat(replacementStrings ?? Array.Empty<string>())
            .Select(static text => text ?? string.Empty)
            .ToArray();
        if (texts.Length > MaximumStringCount) {
            throw new ArgumentException(
                $"An event can have up to {MaximumStringCount} insertion strings, including the message.",
                nameof(replacementStrings));
        }
        if (texts.Any(static text => text.Length > MaximumStringLength)) {
            throw new ArgumentException(
                $"The message and each insertion string can have up to {MaximumStringLength} characters.");
        }
        if (texts.Any(static text => text.IndexOf('\0') >= 0)) {
            throw new ArgumentException("The message and the insertion strings can't contain a null character, because Windows would cut the text there.");
        }
        return texts;
    }

    private void WriteCore(
        string message,
        int eventId,
        EventLogEntryType entryType,
        int category,
        IReadOnlyList<string>? replacementStrings,
        byte[]? rawData) {

        string[] insertionStrings = GetInsertionStrings(message, replacementStrings);
        _source ??= OpenSource();
        ClassicEventNativeMethods.Report(
            _source,
            entryType,
            category,
            eventId,
            insertionStrings,
            rawData ?? Array.Empty<byte>());
    }

    private ClassicEventNativeMethods.SourceHandle OpenSource() {
        ClassicEventNativeMethods.SourceHandle source =
            ClassicEventNativeMethods.RegisterEventSource(
                EventLogTarget.IsLocalMachine(MachineName)
                    ? null
                    : MachineName,
                SourceName);
        if (!source.IsInvalid) {
            return source;
        }
        var error = new Win32Exception(Marshal.GetLastWin32Error());
        source.Dispose();
        throw new InvalidOperationException(
            $"Event source '{SourceName}' could not be opened on '{MachineName ?? EventLogTarget.LocalMachineName}': {error.Message}",
            error);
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
