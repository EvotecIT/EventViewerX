using System.Diagnostics;

namespace EventViewerX;

/// <summary>What a command changed for event forwarding on one computer or subscription.</summary>
public sealed class EventForwardingChange {
    /// <summary>Describes a plan that was applied.</summary>
    internal EventForwardingChange(EventForwardingPlan plan) {
        Target = plan.Target;
        Changes = plan.Changes.ToArray();
    }

    /// <summary>The computer or subscription.</summary>
    public string Target { get; }
    /// <summary>Whether something had to change.</summary>
    public bool Changed => Changes.Length > 0;
    /// <summary>What was changed.</summary>
    public string[] Changes { get; }
}

/// <summary>The steps that PowerShell and evx share when they set a collector up. They run on the collector.</summary>
internal static class EventForwardingSetup {
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(3);

    /// <summary>Creates a subscription to which the computers send their events themselves.</summary>
    /// <param name="name">Name of the subscription.</param>
    /// <param name="queryXml">The events to collect.</param>
    /// <param name="computers">Computers that may send events.</param>
    /// <param name="groups">Groups whose computers may send events.</param>
    /// <param name="collectorHostName">Name under which the computers reach the collector. Null means the full name of this one.</param>
    public static CollectorSubscriptionDefinition CreateDefinition(
        string name, string queryXml, IEnumerable<string> computers, IEnumerable<string> groups, string? collectorHostName = null) =>
        new() {
            SubscriptionId = name.Trim(),
            SubscriptionType = CollectorSubscriptionType.SourceInitiated,
            DeliveryMode = CollectorSubscriptionDeliveryMode.Push,
            CollectorHostName = CollectorName(collectorHostName),
            QueryXml = queryXml,
            AllowedSourceDomainComputersSddl = CollectorSourcePolicy.BuildAllowedSourceSddl(
                computers.Select(static computer => CollectorSubscriptionManager.ResolveSourceSid(computer))
                    .Concat(groups.Select(static group => CollectorSubscriptionManager.ResolveSourceSid(group, group: true))))
        };

    /// <summary>Returns the name under which computers reach the collector: the given one, or the full name of this computer.</summary>
    public static string CollectorName(string? name) => string.IsNullOrWhiteSpace(name) ? EventLogTarget.LocalMachineName : name!.Trim();

    /// <summary>Says which group policy setting the computers of a group need.</summary>
    public static string DescribeGroupPolicy(CollectorSubscriptionDefinition definition, IEnumerable<string> groups) =>
        $"Set up the computers of {string.Join(", ", groups)} with a group policy: Computer Configuration > Administrative Templates > " +
        $"Windows Components > Event Forwarding > Configure target Subscription Manager = {definition.SourceSubscriptionManagerValue}";

    /// <summary>Returns the policy value that computers need to send events to a subscription of this computer, with its transport and port.</summary>
    /// <param name="subscriptionName">The subscription.</param>
    /// <param name="collectorHostName">Name under which the computers reach the collector. Null means the one that the subscription was set up with.</param>
    /// <param name="cancellationToken">Cancels the inspection.</param>
    public static string GetPolicyValue(string subscriptionName, string? collectorHostName = null, CancellationToken cancellationToken = default) {
        (string transport, int port) = CollectorSubscriptionManager.TransportOf(
            CollectorSubscriptionManager.ReadXml(subscriptionName, CollectorSubscriptionManager.RunCollectorUtility, cancellationToken));
        return CollectorSourcePolicy.BuildSubscriptionManagerValue(
            string.IsNullOrWhiteSpace(collectorHostName) ? CollectorSubscriptionManager.GetCollectorHostName(subscriptionName) : collectorHostName!, transport, port);
    }

    /// <summary>Checks a subscription until every named computer reports or the time is over. Computers of a group are not waited for, because a group policy sets them up.</summary>
    /// <param name="subscriptionName">The subscription.</param>
    /// <param name="timeout">Longest time to wait. Zero checks once.</param>
    /// <param name="progress">Called after each check with the results and the elapsed time.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    public static IReadOnlyList<EventForwardingCheckResult> WaitForSources(
        string subscriptionName, TimeSpan timeout, Action<IReadOnlyList<EventForwardingCheckResult>, TimeSpan>? progress = null, CancellationToken cancellationToken = default) {

        var elapsed = Stopwatch.StartNew();
        while (true) {
            IReadOnlyList<EventForwardingCheckResult> results = EventForwardingCheck.Run(subscriptionName, withEvents: false, cancellationToken);
            if (results.All(static result => result.IsGroup || result.State == EventForwardingState.Working) || elapsed.Elapsed >= timeout) { return results; }
            progress?.Invoke(results, elapsed.Elapsed);
            TimeSpan left = timeout - elapsed.Elapsed;
            cancellationToken.WaitHandle.WaitOne(left <= TimeSpan.Zero ? TimeSpan.Zero : left < Interval ? left : Interval);
            cancellationToken.ThrowIfCancellationRequested();
        }
    }
}
