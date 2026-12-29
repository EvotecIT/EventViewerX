using System.Xml.Linq;

namespace EventViewerX;

/// <summary>Result of an event forwarding check.</summary>
public enum EventForwardingState {
    /// <summary>The computer reports to the collector and nothing is wrong.</summary>
    Working,
    /// <summary>Everything is set up, but the computer has not reported to the collector yet.</summary>
    Waiting,
    /// <summary>Something prevents events from arriving.</summary>
    Problem,
    /// <summary>The computer could not be checked.</summary>
    Unknown
}

/// <summary>Whether one computer sends its events to a subscription, and if not, why.</summary>
public sealed class EventForwardingCheckResult {
    /// <summary>The subscription.</summary>
    public string Subscription { get; internal set; } = string.Empty;
    /// <summary>The computer that sends events, or the collector itself when the problem is there.</summary>
    public string Computer { get; internal set; } = string.Empty;
    /// <summary>The result.</summary>
    public EventForwardingState State { get; internal set; }
    /// <summary>When the computer last reported to the collector.</summary>
    public DateTimeOffset? LastContact { get; internal set; }
    /// <summary>What is wrong.</summary>
    public string? Problem { get; internal set; }
    /// <summary>What to do about it.</summary>
    public string? Fix { get; internal set; }
}

/// <summary>Finds out why forwarded events do not arrive. Runs on the collector and changes nothing.</summary>
public static class EventForwardingCheck {
    private const string ForwardingLog = "Microsoft-Windows-Forwarding/Operational";

    /// <summary>Checks the collector and every computer that a local subscription expects events from.</summary>
    public static IReadOnlyList<EventForwardingCheckResult> Run(string subscriptionName, CancellationToken cancellationToken = default) {
        string name = subscriptionName.Trim();
        CollectorSubscriptionSnapshot? snapshot = CollectorSubscriptionManager.GetCollectorSubscriptionSnapshot(name);
        if (snapshot == null) { throw new ArgumentException($"There is no subscription named '{name}' on this computer.", nameof(subscriptionName)); }
        CollectorReadinessStatus collector = CollectorSubscriptionManager.GetCollectorReadiness(cancellationToken);
        if (!collector.IsAdministrator) { throw new UnauthorizedAccessException("Run PowerShell as administrator on the collector to check event forwarding."); }

        var results = new List<EventForwardingCheckResult>();
        EventForwardingCheckResult Collector(string problem, string fix) => new() {
            Subscription = name, Computer = Environment.MachineName, State = EventForwardingState.Problem, Problem = problem, Fix = fix
        };
        if (snapshot.IsEnabled == false) {
            results.Add(Collector("The subscription is turned off.", $"Enable-EVXCollectorSubscription -Name '{name}'"));
            return results;
        }
        results.AddRange(collector.Issues.Select(issue => Collector(issue, "Set-EVXCollectorSubscription -InitializeCollector")));
        if (CollectorSubscriptionManager.FindBlockingAddressAccess(cancellationToken) != null) {
            results.Add(Collector("The collector service may not use the address on which events arrive, because Windows runs it apart from Windows Remote Management.",
                "Set-EVXCollectorSubscription -InitializeCollector"));
        }

        XDocument definition = CollectorSubscriptionManager.ReadXml(name, CollectorSubscriptionManager.RunCollectorUtility, cancellationToken);
        CollectorSubscriptionRuntimeStatus runtime = CollectorSubscriptionManager.GetCollectorSubscriptionRuntimeStatus(name, cancellationToken);
        string[] logs = LogsOf(definition);
        IReadOnlyList<string> hosts = CollectorSubscriptionManager.GetCollectorHostNames(name);
        (string transport, int port) = CollectorSubscriptionManager.TransportOf(definition);
        string options = (transport == "HTTPS" ? " -TransportName HTTPS" : string.Empty) + (port > 0 ? $" -TransportPort {port}" : string.Empty);
        string[] distinct = ExpectedComputers(CollectorSubscriptionManager.ReadSources(definition), runtime.Sources.Select(static source => source.Address).ToArray());
        var checkedSources = new EventForwardingCheckResult[distinct.Length];
        Parallel.For(0, distinct.Length, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = cancellationToken }, index => {
            string computer = distinct[index];
            CollectorSubscriptionSourceRuntimeStatus? seen = runtime.Sources.FirstOrDefault(source => EventLogTarget.IsSameHost(source.Address, computer));
            checkedSources[index] = Evaluate(name, computer, hosts, options, seen,
                () => EventForwardingSourceManager.GetStatus(computer, logs, cancellationToken),
                () => ReadLastError(computer, cancellationToken));
        });
        results.AddRange(checkedSources);
        return results;
    }

    /// <summary>
    /// Returns each computer once, with the full name when the collector knows it. The collector also remembers computers
    /// that were removed. Those count only when a group could still allow them.
    /// </summary>
    internal static string[] ExpectedComputers(IReadOnlyList<CollectorSubscriptionSourceAccount> allowed, IReadOnlyList<string> reported) {
        string[] named = allowed.Where(static source => !source.IsGroup).Select(static source => source.Name).ToArray();
        IEnumerable<string> known = named.Select(name => reported.FirstOrDefault(address => EventLogTarget.IsSameHost(name, address)) ?? name);
        if (allowed.Any(static source => source.IsGroup)) { known = known.Concat(reported); }
        return known.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal static EventForwardingCheckResult Evaluate(
        string subscription,
        string computer,
        IReadOnlyList<string> collectors,
        string options,
        CollectorSubscriptionSourceRuntimeStatus? seen,
        Func<EventForwardingSourceStatus> readSource,
        Func<string?> readLastError) {

        var result = new EventForwardingCheckResult { Subscription = subscription, Computer = computer, LastContact = seen?.LastHeartbeatTime };
        bool active = seen != null && string.Equals(seen.Status, "Active", StringComparison.OrdinalIgnoreCase) && seen.LastErrorCode is null or 0;
        string enable = $"Enable-EVXForwarding -ComputerName {computer} -Collector {collectors[0]}{options}";
        EventForwardingSourceStatus source;
        try {
            source = readSource();
        } catch (Exception exception) when (exception is not OperationCanceledException) {
            result.State = active ? EventForwardingState.Working : EventForwardingState.Unknown;
            if (!active) {
                result.Problem = $"It has not reported to the collector, and its settings can't be read. {exception.Message.Trim()}";
                result.Fix = $"Check that {computer} is on, or run this on it: {enable}";
            }
            return result;
        }

        string? problem =
            source.UnreadableLogs.Count > 0 ? $"The forwarding service may not read the {string.Join(", ", source.UnreadableLogs)} log."
            : !active && !source.Collectors.Any(host => collectors.Any(name => EventLogTarget.IsSameHost(host, name))) ? "It is not set up to send events to this collector."
            : !source.WinRmRunning ? "Windows Remote Management, which sends the events, is not running."
            : null;
        if (problem != null) {
            string option = source.UnreadableLogs.Count > 0 ? $" -LogName {string.Join(",", source.UnreadableLogs.Select(static log => log.IndexOf(' ') < 0 ? log : $"'{log}'"))}" : string.Empty;
            return Problem(result, problem, enable + option);
        }
        if (active) {
            result.State = EventForwardingState.Working;
            return result;
        }
        string? error = null;
        try {
            error = readLastError();
        } catch (Exception exception) when (exception is not OperationCanceledException) {
            // The explanation is a help only. Without it, the result still says that the computer has not reported.
        }
        error ??= string.IsNullOrWhiteSpace(seen?.ErrorMessage) ? null : seen!.ErrorMessage;
        if (error != null) {
            return Problem(result, error, $"Look at the log {ForwardingLog} on {computer}.");
        }
        result.State = EventForwardingState.Waiting;
        result.Problem = "It is set up, but has not reported to the collector yet.";
        result.Fix = $"Check again in a minute. If nothing changes, restart the WinRM service on {computer}.";
        return result;
    }

    private static EventForwardingCheckResult Problem(EventForwardingCheckResult result, string problem, string fix) {
        result.State = EventForwardingState.Problem;
        result.Problem = problem;
        result.Fix = fix;
        return result;
    }

    /// <summary>Logs that a subscription reads on the computers.</summary>
    internal static string[] LogsOf(XDocument definition) => definition.Descendants()
        .Where(static item => item.Name.LocalName == "Query" && item.Value.IndexOf('<') >= 0)
        .SelectMany(static item => XElement.Parse(item.Value.Trim()).DescendantsAndSelf())
        .Where(static item => item.Name.LocalName == "Select")
        .Select(static item => (string?)item.Attribute("Path") ?? (string?)item.Parent?.Attribute("Path") ?? string.Empty)
        .Where(static log => log.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    // Only the last message counts: a success after an error means that the error is over.
    private static string? ReadLastError(string computer, CancellationToken cancellationToken) {
        EventLogBatchQuery query = EventLogQueryFactory.ForChannels(new[] { ForwardingLog }, new string?[] { computer },
            new EventFilter { StartTime = DateTime.Now.AddHours(-1) }, new EventLogQueryOptions { MaxEvents = 1, ReadMode = EventReadMode.Message });
        EventObject? last = EventLogBatchEngine.Read(query, cancellationToken).FirstOrDefault();
        return last?.Level is 2 or 3 && !string.IsNullOrWhiteSpace(last.Message) ? last.Message.Trim() : null;
    }
}
