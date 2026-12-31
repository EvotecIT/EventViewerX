using System.ComponentModel;

namespace EventViewerX;

public static partial class EventLogBatchEngine {
    private const int ErrorNotSupported = 50;

    /// <summary>
    /// Reads several logs with one query. Windows reads analytic and debug logs only from the oldest event, and one of
    /// them makes the whole query fail. They are reported then, and the other logs are read.
    /// </summary>
    private static IEnumerable<EventObject> ReadTogether(
        EventLogStructuredQuery query,
        IReadOnlyList<EventLogStructuredQuerySource> logs,
        CancellationToken cancellationToken) {

        IEnumerator<EventObject> events = EventLogEngine.ReadStructured(query, cancellationToken).GetEnumerator();
        try {
            bool hasEvent;
            try {
                hasEvent = events.MoveNext();
            } catch (Win32Exception exception) when (exception.NativeErrorCode == ErrorNotSupported) {
                HashSet<string> oldestOnly = FindOldestOnlyLogs(query, logs, cancellationToken);
                if (oldestOnly.Count == 0 || oldestOnly.Count == logs.Count) {
                    throw;
                }
                foreach (string log in oldestOnly) {
                    query.FailureHandler!(new EventLogQueryFailure(log, query.MachineName, new Win32Exception(
                        ErrorNotSupported, $"Windows reads the analytic or debug log '{log}' only from its oldest event. Use the Oldest option.")));
                }
                events.Dispose();
                events = EventLogEngine.ReadStructured(query.WithoutLogs(oldestOnly), cancellationToken).GetEnumerator();
                hasEvent = events.MoveNext();
            }
            while (hasEvent) {
                yield return events.Current;
                hasEvent = events.MoveNext();
            }
        } finally {
            events.Dispose();
        }
    }

    private static HashSet<string> FindOldestOnlyLogs(
        EventLogStructuredQuery query,
        IReadOnlyList<EventLogStructuredQuerySource> logs,
        CancellationToken cancellationToken) {

        string[] names = logs.Select(static log => log.Source).ToArray();
        var found = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        found.ExceptWith(EventLogCatalog.WithoutAnalyticAndDebug(new EventLogCatalogQuery {
            MachineName = query.MachineName,
            Credential = query.Credential,
            Authentication = query.Authentication,
            ConnectionTimeoutMilliseconds = query.RemoteConnectionTimeoutMilliseconds
        }, names, cancellationToken));
        return found;
    }
}
