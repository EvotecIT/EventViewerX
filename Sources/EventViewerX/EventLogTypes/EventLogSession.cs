using System.ComponentModel;
using System.Net;
using System.Runtime.InteropServices;
using EventViewerX.Native;

namespace EventViewerX;

/// <summary>
/// Connection to the Event Log service of a computer. <see cref="EventLogSessionManager.OpenSessionResult"/> opens one.
/// </summary>
public sealed class EventLogSession : IDisposable {
    // Null is this computer, which needs no connection.
    private readonly WindowsEventNativeMethods.EventHandle? _handle;

    internal EventLogSession() {
    }

    internal EventLogSession(
        string machineName,
        NetworkCredential? credential = null,
        EventLogAuthentication authentication = EventLogAuthentication.Default) {

        try {
            // The time limit is up to the caller. Windows itself doesn't support one here.
            _handle = WindowsEventRemoteSession.Open(machineName, credential, authentication, int.MaxValue);
        } catch (Win32Exception exception) {
            throw EventLogException.FromError(exception.NativeErrorCode);
        }
    }

    /// <summary>This computer. It needs no disposal.</summary>
    internal static EventLogSession Local { get; } = new();

    internal IntPtr Handle => _handle == null
        ? IntPtr.Zero
        : _handle.IsClosed
            ? throw new ObjectDisposedException(nameof(EventLogSession))
            : _handle.DangerousGetHandle();

    /// <summary>Returns the names of all logs, in the order Windows lists them.</summary>
    public IEnumerable<string> GetLogNames() {
        using WindowsEventNativeMethods.EventHandle names = WindowsEventNativeMethods.EvtOpenChannelEnum(Handle, 0);
        return ReadNames(names, WindowsEventNativeMethods.EvtNextChannelPath);
    }

    /// <summary>Returns the names of all event providers, in the order Windows lists them.</summary>
    public IEnumerable<string> GetProviderNames() {
        using WindowsEventNativeMethods.EventHandle names = WindowsEventNativeMethods.EvtOpenPublisherEnum(Handle, 0);
        return ReadNames(names, WindowsEventNativeMethods.EvtNextPublisherId);
    }

    /// <summary>Returns the size, times and record numbers of a log.</summary>
    internal EventLogInformation GetLogInformation(string logName) => new(logName, this);

    /// <summary>Returns the time of the oldest or newest event, or null for an empty log.</summary>
    internal DateTime? ReadEventTime(string logName, bool newest, int timeoutMilliseconds) {
        using WindowsEventNativeMethods.EventHandle query = WindowsEventNativeMethods.EvtQuery(
            Handle,
            logName,
            null,
            WindowsEventNativeMethods.QueryFlags.ChannelPath |
            (newest
                ? WindowsEventNativeMethods.QueryFlags.ReverseDirection
                : WindowsEventNativeMethods.QueryFlags.ForwardDirection));
        if (query.IsInvalid) {
            throw EventLogException.FromError(Marshal.GetLastWin32Error());
        }
        var events = new IntPtr[1];
        if (!WindowsEventNativeMethods.EvtNext(query, 1, events, timeoutMilliseconds, 0, out int returned)) {
            int error = Marshal.GetLastWin32Error();
            return error switch {
                WindowsEventNativeMethods.ErrorNoMoreItems => null,
                WindowsEventNativeMethods.ErrorTimeout => throw new TimeoutException(
                    $"Reading the {(newest ? "newest" : "oldest")} event from '{logName}' took longer than {timeoutMilliseconds} ms."),
                _ => throw EventLogException.FromError(error)
            };
        }
        if (returned == 0) {
            return null;
        }
        try {
            using var renderer = new WindowsEventSystemRenderer();
            return renderer.Render(events[0]).TimeCreated;
        } finally {
            WindowsEventNativeMethods.EvtClose(events[0]);
        }
    }

    /// <summary>Closes the connection.</summary>
    public void Dispose() => _handle?.Dispose();

    private delegate bool NextName(
        WindowsEventNativeMethods.EventHandle names,
        int bufferSize,
        [Out] char[] buffer,
        out int bufferUsed);

    private static List<string> ReadNames(WindowsEventNativeMethods.EventHandle names, NextName next) {
        if (names.IsInvalid) {
            throw EventLogException.FromError(Marshal.GetLastWin32Error());
        }
        var result = new List<string>();
        var buffer = new char[256];
        while (true) {
            if (!next(names, buffer.Length, buffer, out int used)) {
                int error = Marshal.GetLastWin32Error();
                if (error == WindowsEventNativeMethods.ErrorNoMoreItems) {
                    return result;
                }
                if (error == WindowsEventNativeMethods.ErrorInsufficientBuffer && used > buffer.Length) {
                    buffer = new char[used];
                    continue;
                }
                throw EventLogException.FromError(error);
            }
            result.Add(new string(buffer, 0, Math.Max(0, used - 1)));
        }
    }
}
