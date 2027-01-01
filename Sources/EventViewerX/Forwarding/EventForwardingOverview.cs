namespace EventViewerX;

/// <summary>Where one computer sends its events, and whether that works. A computer has a row for each collector.</summary>
public sealed class EventForwardingOverviewResult {
    /// <summary>The computer that sends events.</summary>
    public string Computer { get; internal set; } = string.Empty;
    /// <summary>The collector. Empty when the computer sends to none.</summary>
    public string? Collector { get; internal set; }
    /// <summary>The result. Windows notes only failures, so Working means that a subscription arrived and no failure followed.</summary>
    public EventForwardingState State { get; internal set; }
    /// <summary>Subscriptions that the computer received. Windows does not note from which collector.</summary>
    public IReadOnlyList<string> Subscriptions { get; internal set; } = Array.Empty<string>();
    /// <summary>Logs that these subscriptions read.</summary>
    public IReadOnlyList<string> Logs { get; internal set; } = Array.Empty<string>();
    /// <summary>When the newest of these subscriptions arrived.</summary>
    public DateTime? SubscribedSince { get; internal set; }
    /// <summary>Address of the collector.</summary>
    public string? Address { get; internal set; }
    /// <summary>Whether Windows Remote Management, which sends the events, is running. Null when the computer can't be read.</summary>
    public bool? WinRmRunning { get; internal set; }
    /// <summary>What is wrong.</summary>
    public string? Problem { get; internal set; }
    /// <summary>What to do about it.</summary>
    public string? Fix { get; internal set; }
}

/// <summary>Shows where computers send their events. It asks these computers, works without the collector and changes nothing.</summary>
public static class EventForwardingOverview {
    /// <summary>Reads the computers side by side. One that can't be read has a row that says why.</summary>
    /// <param name="computers">Computers that may send events. Without them, this one.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public static IReadOnlyList<EventForwardingOverviewResult> Run(IEnumerable<string>? computers = null, CancellationToken cancellationToken = default) {
        string[] names = (computers ?? Array.Empty<string>()).Select(static name => name.Trim()).Where(static name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (names.Length == 0) { names = new[] { Environment.MachineName }; }
        var results = new IReadOnlyList<EventForwardingOverviewResult>[names.Length];
        Parallel.For(0, names.Length, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = cancellationToken }, index => {
            string computer = names[index];
            results[index] = Evaluate(computer,
                logs => EventForwardingSourceManager.GetStatus(computer, logs, cancellationToken),
                () => EventForwardingHistory.Read(computer, cancellationToken));
        });
        return results.SelectMany(static rows => rows).ToArray();
    }

    internal static IReadOnlyList<EventForwardingOverviewResult> Evaluate(
        string computer, Func<IReadOnlyList<string>, EventForwardingSourceStatus> readSource, Func<IReadOnlyList<EventForwardingHistoryEntry>> readHistory) {

        EventForwardingSourceStatus source;
        try {
            source = readSource(Array.Empty<string>());
        } catch (Exception exception) when (exception is not OperationCanceledException) {
            return new[] { new EventForwardingOverviewResult {
                Computer = computer, State = EventForwardingState.Unknown, Problem = "Its settings can't be read. " + exception.Message.Trim(),
                Fix = $"Check that {computer} is on, that its Remote Registry service runs and that you are an administrator there, or run Get-EVXForwarding on it."
            } };
        }
        if (source.Addresses.Count == 0) {
            return new[] { new EventForwardingOverviewResult {
                Computer = computer, State = EventForwardingState.NotSetUp, WinRmRunning = source.WinRmRunning
            } };
        }

        IReadOnlyList<EventForwardingHistoryEntry> history = Array.Empty<EventForwardingHistoryEntry>();
        string? unread = null;
        try {
            history = readHistory();
        } catch (Exception exception) when (exception is not OperationCanceledException) {
            unread = $"It is set up, but the log {EventForwardingHistory.LogName}, which says whether it works, can't be read. {exception.Message.Trim()}";
        }
        // The newest entry about a subscription says whether it is still there.
        EventForwardingHistoryEntry[] latest = history.Where(static item => item.Subscription != null)
            .GroupBy(static item => item.Subscription!, StringComparer.OrdinalIgnoreCase).Select(static group => group.First()).ToArray();
        EventForwardingHistoryEntry? failed = latest.FirstOrDefault(static item => item.Id == EventForwardingHistory.NotSubscribed);
        EventForwardingHistoryEntry[] active = latest.Where(static item => item.Id is EventForwardingHistory.Subscribed or EventForwardingHistory.SubscribedPartly).ToArray();
        string[] logs = active.Where(static item => item.Query != null).SelectMany(static item => EventForwardingCheck.LogsOfQuery(item.Query!))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        string[] unreadable = Array.Empty<string>(), missing = Array.Empty<string>();
        if (logs.Length > 0) {
            try {
                EventForwardingSourceStatus access = readSource(logs);
                unreadable = access.UnreadableLogs.ToArray();
                missing = access.MissingLogs.ToArray();
            } catch (Exception exception) when (exception is not OperationCanceledException) {
                unread = "The permissions of its logs can't be read. " + exception.Message.Trim();
            }
        }

        return source.Addresses.Select(address => {
            string collector = address.Host;
            // Enable-EVXForwarding replaces the address of the same collector, so it must get the same one.
            bool secure = address.Scheme == Uri.UriSchemeHttps;
            string enable = $"Enable-EVXForwarding -ComputerName {computer} -Collector {collector}" + (secure ? " -TransportName HTTPS" : string.Empty) +
                (address.Port == (secure ? 5986 : 5985) ? string.Empty : $" -TransportPort {address.Port}");
            var result = new EventForwardingOverviewResult {
                Computer = computer, Collector = collector, Address = address.ToString(), WinRmRunning = source.WinRmRunning,
                Subscriptions = active.Select(static item => item.Subscription!).ToArray(), Logs = logs,
                SubscribedSince = active.FirstOrDefault()?.Time
            };
            EventForwardingOverviewResult With(EventForwardingState state, string? problem, string? fix) {
                result.State = state;
                result.Problem = problem;
                result.Fix = fix;
                return result;
            }

            if (!source.WinRmRunning) {
                return With(EventForwardingState.Problem, "Windows Remote Management, which sends the events, is not running.", enable);
            }
            // Windows notes a failure once and keeps trying. Notes about an earlier address of the collector no longer count.
            EventForwardingHistoryEntry? contact = history.FirstOrDefault(item => item.Address != null &&
                Uri.TryCreate(item.Address, UriKind.Absolute, out Uri? other) && EventLogTarget.IsSameHost(other.Host, collector) &&
                other.Scheme == address.Scheme && other.Port == address.Port);
            if (contact is { IsError: true }) {
                // A subscription can arrive without an entry about the connection. The clock may have changed, so the order counts.
                bool later = history.TakeWhile(item => item != contact).Any(active.Contains);
                if (!later) {
                    return With(EventForwardingState.Problem, EventForwardingHistory.Describe(contact), $"Check that {collector} is on and run Test-EVXCollector there.");
                }
                if (source.Addresses.Count > 1) {
                    return With(EventForwardingState.Unknown, "A subscription arrived after its last error, but Windows does not note from which collector.", $"Run Test-EVXCollector on {collector}.");
                }
            }
            if (unreadable.Length > 0) {
                return With(EventForwardingState.Problem, $"The forwarding service may not read the {string.Join(", ", unreadable)} log.",
                    $"{enable} -LogName {EventForwardingCheck.Quote(unreadable)}");
            }
            if (logs.Length > 0 && missing.Length == logs.Length) {
                return With(EventForwardingState.Problem, $"It does not have the {string.Join(", ", missing)} log.", "Install the role that writes this log, or take the computer out of the subscription.");
            }
            if (unread != null) { return With(EventForwardingState.Unknown, unread, $"Run Test-EVXCollector on {collector}."); }
            if (failed != null) { return With(EventForwardingState.Problem, EventForwardingHistory.Describe(failed), $"Run Test-EVXCollector on {collector}."); }
            if (active.Length == 0) {
                EventForwardingHistoryEntry? refused = history.FirstOrDefault(static item => item.Id is EventForwardingHistory.InvalidPolicy or EventForwardingHistory.Unsubscribed);
                if (refused is { IsError: true }) { return With(EventForwardingState.Problem, EventForwardingHistory.Describe(refused), $"Run Test-EVXCollector on {collector}."); }
                // The log is small and gets an entry at every policy refresh, so a note about an old subscription may be gone.
                return refused == null
                    ? With(EventForwardingState.Unknown, "It is set up, but its log has no note about a subscription. There is none, or the note is too old.", $"Run Test-EVXCollector on {collector}.")
                    : With(EventForwardingState.Waiting, "It is set up, but there is no subscription for it.", $"Add it on {collector} with Add-EVXCollectorSource, and look there with Test-EVXCollector.");
            }
            // Windows does not note which entry it refused.
            if (history.FirstOrDefault(static item => item.Id is EventForwardingHistory.Subscribed or EventForwardingHistory.SubscribedPartly
                    or EventForwardingHistory.Connected or EventForwardingHistory.InvalidPolicy) is { Id: EventForwardingHistory.InvalidPolicy } invalid) {
                return With(source.Addresses.Count > 1 ? EventForwardingState.Unknown : EventForwardingState.Problem, EventForwardingHistory.Describe(invalid),
                    $"Check the SubscriptionManager entries in the event forwarding policy of {computer}.");
            }
            // A missing log explains a partial subscription to it. Otherwise some events don't arrive and Windows doesn't say which.
            EventForwardingHistoryEntry? partly = active.FirstOrDefault(item => item.Id == EventForwardingHistory.SubscribedPartly &&
                (item.Query == null || !EventForwardingCheck.LogsOfQuery(item.Query).Intersect(missing, StringComparer.OrdinalIgnoreCase).Any()));
            if (partly != null) {
                // Windows does not note which collector the subscription belongs to either.
                return With(source.Addresses.Count > 1 ? EventForwardingState.Unknown : EventForwardingState.Problem, EventForwardingHistory.Describe(partly), $"Run Test-EVXCollector on {collector}, and check that the logs of the subscription can be read on {computer}.");
            }
            return With(EventForwardingState.Working, missing.Length > 0 ? $"Nothing is sent from {string.Join(", ", missing)}, because it does not have that log." : null, null);
        }).ToArray();
    }
}
