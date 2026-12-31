using System.Threading;
using EventViewerX.Native;

namespace EventViewerX;

internal static class EventLogNativeOperation {
    internal static T Execute<T>(
        Func<T> operation,
        int timeoutMilliseconds,
        string timeoutMessage,
        Action<T>? lateResultCleanup = null,
        IDisposable? operationLease = null) {

        return BoundedNativeOperation.Execute(
            operation,
            timeoutMilliseconds,
            timeoutMessage,
            lateResultCleanup,
            operationLease);
    }

    internal static T Execute<T>(
        Func<T> operation,
        int timeoutMilliseconds,
        string timeoutMessage,
        CancellationToken cancellationToken,
        Action<T>? lateResultCleanup = null,
        IDisposable? operationLease = null) {

        return BoundedNativeOperation.Execute(
            operation,
            timeoutMilliseconds,
            timeoutMessage,
            cancellationToken,
            lateResultCleanup,
            operationLease);
    }
}
