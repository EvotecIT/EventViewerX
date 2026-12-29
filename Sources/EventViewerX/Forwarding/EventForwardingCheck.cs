using System.Text.RegularExpressions;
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
    Unknown,
    /// <summary>The computer sends its events to no collector.</summary>
    NotSetUp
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
    /// <summary>Time of the newest event of the computer in the log of the collector. Null when none of the newest 50,000 events is from it.</summary>
    public DateTime? LastEvent { get; internal set; }
    /// <summary>Events of the computer in the last hour, from all subscriptions that use this log. On a busy collector, the newest events are projected to an hour.</summary>
    public long? EventsPerHour { get; internal set; }
    /// <summary>What is wrong.</summary>
    public string? Problem { get; internal set; }
    /// <summary>What to do about it.</summary>
    public string? Fix { get; internal set; }
    /// <summary>Whether the row stands for groups of which no computer has reported yet.</summary>
    internal bool IsGroup { get; set; }
}

/// <summary>Finds out why forwarded events do not arrive. Runs on the collector and changes nothing.</summary>
public static class EventForwardingCheck {
    /// <summary>Checks the collector and every computer that a local subscription expects events from.</summary>
    public static IReadOnlyList<EventForwardingCheckResult> Run(string subscriptionName, CancellationToken cancellationToken = default) =>
        Run(subscriptionName, withEvents: true, cancellationToken);

    /// <param name="subscriptionName">The subscription.</param>
    /// <param name="withEvents">Whether to read what has arrived. Waiting for the first contact doesn't need it.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    internal static IReadOnlyList<EventForwardingCheckResult> Run(string subscriptionName, bool withEvents, CancellationToken cancellationToken) {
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
        IReadOnlyList<EventForwardingComputer> known = EventForwardingComputer.Read(new EventForwardingSourceHost(null).ReadRecord());
        string[] hosts = new[] { CollectorSubscriptionManager.GetCollectorHostName(name) }.Concat(known.SelectMany(static item => item.Collectors))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        bool pushes = CollectorSubscriptionManager.IsSourceInitiated(definition);
        // The account alone does not say in which domain the computer is.
        CollectorSubscriptionSourceAccount[] allowed = CollectorSubscriptionManager.ReadSources(definition).Select(account =>
            known.FirstOrDefault(item => item.Sid == account.Sid) is { } computer ? new CollectorSubscriptionSourceAccount(computer.Name, account.Sid, false) : account).ToArray();
        (string transport, int port) = CollectorSubscriptionManager.TransportOf(definition);
        string options = (transport == "HTTPS" ? " -TransportName HTTPS" : string.Empty) + (port > 0 ? $" -TransportPort {port}" : string.Empty);
        string[] distinct = ExpectedComputers(allowed, runtime.Sources.Select(static source => source.Address).ToArray());
        var checkedSources = new EventForwardingCheckResult[distinct.Length];
        Parallel.For(0, distinct.Length, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = cancellationToken }, index => {
            string computer = distinct[index];
            CollectorSubscriptionSourceRuntimeStatus? seen = runtime.Sources.FirstOrDefault(source => EventLogTarget.IsSameHost(source.Address, computer));
            if (!pushes) {
                checkedSources[index] = EvaluatePull(name, computer, seen);
                return;
            }
            bool listed = allowed.Any(account => !account.IsGroup && EventLogTarget.IsSameHost(account.Name, computer));
            checkedSources[index] = Evaluate(name, computer, hosts, options, listed, seen,
                () => EventForwardingSourceManager.GetStatus(computer, logs, cancellationToken),
                () => ReadLastError(computer, cancellationToken), logs.Length);
        });
        results.AddRange(checkedSources);
        if (NoGroupReports(name, allowed, runtime.Sources.Count) is { } silent) { results.Add(silent); }
        if (withEvents) { AddEvents(name, snapshot.DestinationLog, checkedSources, results, cancellationToken); }
        return results;
    }

    /// <summary>Adds what has arrived, and whether the log keeps it. Without access to the log, the check is still useful.</summary>
    private static void AddEvents(string subscription, string? destination, EventForwardingCheckResult[] computers, List<EventForwardingCheckResult> results, CancellationToken cancellationToken) {
        string log = string.IsNullOrWhiteSpace(destination) ? "ForwardedEvents" : destination!.Trim();
        try {
            if (computers.Length > 0) {
                EventForwardingActivity activity = EventForwardingActivity.Read(log, cancellationToken);
                foreach (EventForwardingCheckResult computer in computers) { activity.AddTo(computer); }
            }
            ChannelPolicy? policy = EventLogChannelPolicyService.Get(log, (string?)null);
            EventLogDetailsResult details = EventLogCatalog.GetLogDetailsResult(log);
            if (policy?.MaximumSizeInBytes == null || details.Details?.FileSize == null) {
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(details.DiagnosticMessage) ? "Windows does not say how large it is." : details.DiagnosticMessage);
            }
            if (EventForwardingActivity.CheckLog(log, policy.Mode, policy.MaximumSizeInBytes.Value, details.Details.FileSize.Value, details.Details.IsLogFull,
                    () => EventForwardingActivity.FindOldest(log, cancellationToken), DateTime.Now) is { } loss) {
                // Events still arrive while the log overwrites old ones.
                results.Insert(0, new EventForwardingCheckResult {
                    Subscription = subscription, Computer = Environment.MachineName, State = loss.Stops ? EventForwardingState.Problem : EventForwardingState.Working,
                    Problem = loss.Problem, Fix = loss.Fix
                });
            }
        } catch (Exception exception) when (exception is not OperationCanceledException) {
            results.Insert(0, new EventForwardingCheckResult {
                Subscription = subscription, Computer = Environment.MachineName, State = EventForwardingState.Unknown,
                Problem = $"The {log} log, which receives the events, can't be checked. {exception.Message.Trim()}"
            });
        }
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

    /// <summary>Who is in a group is not known here. Without this row, a group of which nobody reports would look fine.</summary>
    internal static EventForwardingCheckResult? NoGroupReports(string subscription, IReadOnlyList<CollectorSubscriptionSourceAccount> allowed, int reporting) {
        string[] groups = allowed.Where(static account => account.IsGroup).Select(static account => account.Name).ToArray();
        return groups.Length == 0 || reporting > 0 ? null : new EventForwardingCheckResult {
            Subscription = subscription, Computer = string.Join(", ", groups), IsGroup = true, State = EventForwardingState.Waiting,
            Problem = "No computer of this group has reported yet.",
            Fix = "Check that the group policy names this collector and has reached the computers."
        };
    }

    /// <summary>The collector fetches these events itself, so only its own status counts.</summary>
    private static EventForwardingCheckResult EvaluatePull(string subscription, string computer, CollectorSubscriptionSourceRuntimeStatus? seen) {
        var result = new EventForwardingCheckResult { Subscription = subscription, Computer = computer, LastContact = seen?.LastHeartbeatTime };
        if (IsActive(seen)) {
            result.State = EventForwardingState.Working;
        } else if (seen?.LastErrorCode is > 0 || !string.IsNullOrWhiteSpace(seen?.ErrorMessage)) {
            return Problem(result, string.IsNullOrWhiteSpace(seen!.ErrorMessage) ? $"The collector can't read it. Windows error {seen.LastErrorCode}." : seen.ErrorMessage!,
                $"Check that {computer} is on, accepts Windows Remote Management, and lets the account of the subscription read its logs.");
        } else {
            result.State = EventForwardingState.Waiting;
            result.Problem = "The collector has not read it yet.";
            result.Fix = "Check again in a minute.";
        }
        return result;
    }

    private static bool IsActive(CollectorSubscriptionSourceRuntimeStatus? seen) =>
        seen != null && string.Equals(seen.Status, "Active", StringComparison.OrdinalIgnoreCase) && seen.LastErrorCode is null or 0;

    internal static EventForwardingCheckResult Evaluate(
        string subscription,
        string computer,
        IReadOnlyList<string> collectors,
        string options,
        bool listed,
        CollectorSubscriptionSourceRuntimeStatus? seen,
        Func<EventForwardingSourceStatus> readSource,
        Func<string?> readLastError,
        int logCount = 1) {

        var result = new EventForwardingCheckResult { Subscription = subscription, Computer = computer, LastContact = seen?.LastHeartbeatTime };
        bool active = IsActive(seen);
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
            source.MissingLogs.Count > 0 && source.MissingLogs.Count == logCount ? $"It does not have the {string.Join(", ", source.MissingLogs)} log."
            : source.UnreadableLogs.Count > 0 ? $"The forwarding service may not read the {string.Join(", ", source.UnreadableLogs)} log."
            : !active && !source.Collectors.Any(host => collectors.Any(name => EventLogTarget.IsSameHost(host, name))) ? "It is not set up to send events to this collector."
            : !source.WinRmRunning ? "Windows Remote Management, which sends the events, is not running."
            : null;
        if (source.MissingLogs.Count > 0 && source.MissingLogs.Count == logCount) { return Problem(result, problem!, "Install the role that writes this log, or take the computer out of the subscription."); }
        if (problem != null) {
            string option = source.UnreadableLogs.Count > 0 ? $" -LogName {Quote(source.UnreadableLogs)}" : string.Empty;
            // The collector remembers a computer that it set up itself, so that uninstalling undoes it.
            return Problem(result, problem, listed ? $"Add-EVXCollectorSource -Name '{subscription}' -SourceComputer {computer}" : enable + option);
        }
        if (active) {
            result.State = EventForwardingState.Working;
            // Common: a subscription for many computers names logs that only some have.
            if (source.MissingLogs.Count > 0) { result.Problem = $"Nothing arrives from {string.Join(", ", source.MissingLogs)}, because it does not have that log."; }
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
            return Problem(result, error, $"Check again in a minute or two, because Windows keeps trying. If the error stays, look at the log {EventForwardingHistory.LogName} on {computer}.");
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
        .SelectMany(static item => LogsOfQuery(item.Value))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    internal static string[] LogsOfQuery(string query) => XElement.Parse(query.Trim()).DescendantsAndSelf()
        .Where(static item => item.Name.LocalName == "Select")
        .Select(static item => (string?)item.Attribute("Path") ?? (string?)item.Parent?.Attribute("Path") ?? string.Empty)
        .Where(static log => log.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    /// <summary>Writes log names as PowerShell takes them. It ends a quoted text at curly quotes too.</summary>
    internal static string Quote(IEnumerable<string> logs) => string.Join(",", logs.Select(static log => Regex.IsMatch(log, "^[A-Za-z][A-Za-z0-9_./-]*$")
        ? log : "'" + Regex.Replace(log, "['\u2018-\u201B]", "$0$0") + "'"));

    // Only the last entry counts: a success after an error means that the error is over.
    private static string? ReadLastError(string computer, CancellationToken cancellationToken) =>
        EventForwardingHistory.Read(computer, cancellationToken).FirstOrDefault() is { IsError: true } last && !string.IsNullOrWhiteSpace(last.Message)
            ? EventForwardingHistory.Describe(last) : null;
}
