using Xunit;

namespace EventViewerX.Tests;

public class TestForwardingOverview {
    private const string Collector = "wec01.contoso.com";
    private const string Query = "<QueryList><Query Id=\"0\" Path=\"Security\"><Select Path=\"Security\">*</Select></Query></QueryList>";
    private static readonly DateTime Now = new(2026, 5, 4, 12, 0, 0, DateTimeKind.Local);

    [Fact]
    public void ComputerWithoutACollectorIsNotAProblem() {
        EventForwardingOverviewResult row = Assert.Single(Evaluate(new EventForwardingSourceStatus { WinRmRunning = true }));

        Assert.Equal((EventForwardingState.NotSetUp, null), (row.State, row.Problem));
    }

    [Fact]
    public void NewestEntryOfASubscriptionCounts() {
        EventForwardingOverviewResult row = Assert.Single(Evaluate(Source(Collector),
            Entry(EventForwardingHistory.Unsubscribed, 1, "Old"), Entry(EventForwardingHistory.Subscribed, 2, "Logons", Query), Entry(EventForwardingHistory.Subscribed, 3, "Old", Query)));

        Assert.Equal(EventForwardingState.Working, row.State);
        Assert.Equal(new[] { "Logons" }, row.Subscriptions);
        Assert.Equal(new[] { "Security" }, row.Logs);
        Assert.Equal(Now.AddMinutes(-2), row.SubscribedSince);

        Assert.Equal(EventForwardingState.Waiting, Assert.Single(Evaluate(Source(Collector), Entry(EventForwardingHistory.Unsubscribed, 1, "Old"))).State);
        // The small log may have lost the note.
        Assert.Equal(EventForwardingState.Unknown, Assert.Single(Evaluate(Source(Collector))).State);
    }

    [Fact]
    public void ErrorIsOverWhenTheConnectionOrASubscriptionFollows() {
        EventForwardingHistoryEntry failed = Failed(5), subscribed = Entry(EventForwardingHistory.Subscribed, 9, "Logons", Query);

        EventForwardingOverviewResult row = Assert.Single(Evaluate(Source(Collector), failed, subscribed));
        Assert.Equal(EventForwardingState.Problem, row.State);
        Assert.Contains("No route", row.Problem);

        var connected = new EventForwardingHistoryEntry { Id = EventForwardingHistory.Connected, Time = Now.AddMinutes(-4), Address = $"http://{Collector}:5985/wsman/SubscriptionManager/WEC" };
        Assert.Equal(EventForwardingState.Working, Assert.Single(Evaluate(Source(Collector), connected, failed, subscribed)).State);
        Assert.Equal(EventForwardingState.Working, Assert.Single(Evaluate(Source(Collector), Entry(EventForwardingHistory.Subscribed, 1, "Logons", Query), failed)).State);
        // The clock was set back between the two.
        Assert.Equal(EventForwardingState.Problem, Assert.Single(Evaluate(Source(Collector), failed, Entry(EventForwardingHistory.Subscribed, 1, "Logons", Query))).State);
    }

    [Fact]
    public void PartialSubscriptionIsAProblem() {
        EventForwardingOverviewResult row = Assert.Single(Evaluate(Source(Collector), Entry(EventForwardingHistory.SubscribedPartly, 1, "Logons", Query)));

        Assert.Equal(EventForwardingState.Problem, row.State);
        Assert.NotNull(row.Problem);
        // Windows doesn't note the collector, so none of two is blamed.
        Assert.All(Evaluate(Source(Collector, "wec02.corp.example.com"), Entry(EventForwardingHistory.SubscribedPartly, 1, "Logons", Query)),
            static item => Assert.Equal(EventForwardingState.Unknown, item.State));
        Assert.Equal(EventForwardingState.Working, Assert.Single(Evaluate(Source(Collector),
            Entry(EventForwardingHistory.Subscribed, 1, "Logons", Query), Entry(EventForwardingHistory.SubscribedPartly, 2, "Logons", Query))).State);
    }

    [Fact]
    public void MissingLogExplainsOnlyTheSubscriptionThatWantsIt() {
        const string other = "<QueryList><Query Id=\"0\"><Select Path=\"System\">*</Select><Select Path=\"MissingLog\">*</Select></Query></QueryList>";
        EventForwardingSourceStatus source = Source(Collector);
        source.MissingLogs = new[] { "MissingLog" };
        EventForwardingHistoryEntry first = Entry(EventForwardingHistory.SubscribedPartly, 2, "Changes", other);

        Assert.Equal(EventForwardingState.Working, Assert.Single(Evaluate(source, first, Entry(EventForwardingHistory.Subscribed, 1, "Logons", Query))).State);

        EventForwardingOverviewResult row = Assert.Single(Evaluate(source, first, Entry(EventForwardingHistory.SubscribedPartly, 1, "Logons", Query)));
        Assert.Equal(EventForwardingState.Problem, row.State);
        // The time of the second subscription.
        Assert.Contains("11:59", row.Problem);
    }

    [Fact]
    public void ErrorOfAnEarlierAddressNoLongerCounts() {
        EventForwardingSourceStatus source = Source(Collector);
        source.Addresses = new[] { new Uri($"https://{Collector}:5986/wsman/SubscriptionManager/WEC") };

        Assert.Equal(EventForwardingState.Working, Assert.Single(Evaluate(source, Failed(5), Entry(EventForwardingHistory.Subscribed, 9, "Logons", Query))).State);
    }

    [Fact]
    public void RefusedPolicyCountsUntilSomethingWorksAgain() {
        EventForwardingHistoryEntry refused = new() { Id = EventForwardingHistory.InvalidPolicy, Time = Now.AddMinutes(-5), Message = "The policy is not valid." };

        EventForwardingOverviewResult row = Assert.Single(Evaluate(Source(Collector), refused, Entry(EventForwardingHistory.Subscribed, 9, "Logons", Query)));
        Assert.Equal(EventForwardingState.Problem, row.State);
        Assert.Contains("not valid", row.Problem);

        Assert.Equal(EventForwardingState.Working, Assert.Single(Evaluate(Source(Collector), Entry(EventForwardingHistory.Subscribed, 1, "Logons", Query), refused)).State);
    }

    [Theory]
    [InlineData("Microsoft-Windows-Forwarding/Operational", "Microsoft-Windows-Forwarding/Operational")]
    [InlineData("Directory Service", "'Directory Service'")]
    [InlineData("EVX,Test", "'EVX,Test'")]
    [InlineData("Bob's log", "'Bob''s log'")]
    public void LogNameIsOneArgumentOfTheRepair(string log, string expected) => Assert.Equal(expected, EventForwardingCheck.Quote(new[] { log }));

    [Fact]
    public void ErrorOfOneCollectorIsNotThatOfAnother() {
        IReadOnlyList<EventForwardingOverviewResult> rows = Evaluate(Source(Collector, "wec02.contoso.com"), Failed(5), Entry(EventForwardingHistory.Subscribed, 9, "Logons", Query));

        Assert.Equal(new[] { EventForwardingState.Problem, EventForwardingState.Working }, rows.Select(static row => row.State));

        // Windows does not say which collector the later subscription is from.
        rows = Evaluate(Source(Collector, "wec02.contoso.com"), Entry(EventForwardingHistory.Subscribed, 1, "Logons", Query), Failed(5));
        Assert.Equal(new[] { EventForwardingState.Unknown, EventForwardingState.Working }, rows.Select(static row => row.State));
    }

    [Fact]
    public void WhatPreventsSendingIsNamed() {
        EventForwardingHistoryEntry subscribed = Entry(EventForwardingHistory.Subscribed, 1, "Logons", Query);
        EventForwardingSourceStatus source = Source(Collector);
        source.UnreadableLogs = new[] { "Security" };
        EventForwardingOverviewResult row = Assert.Single(Evaluate(source, subscribed));
        Assert.Equal(EventForwardingState.Problem, row.State);
        Assert.EndsWith("-LogName Security", row.Fix);

        source = Source(Collector);
        source.WinRmRunning = false;
        Assert.Contains("not running", Assert.Single(Evaluate(source, subscribed)).Problem);

        row = Assert.Single(EventForwardingOverview.Evaluate("DC01", static _ => throw new UnauthorizedAccessException("No access."), static () => throw new InvalidOperationException()));
        Assert.Equal(EventForwardingState.Unknown, row.State);
        Assert.Contains("No access.", row.Problem);

        // The settings alone do not say whether it works.
        row = Assert.Single(EventForwardingOverview.Evaluate("DC01", static _ => Source(Collector), static () => throw new UnauthorizedAccessException("No access.")));
        Assert.Equal((EventForwardingState.Unknown, Collector), (row.State, row.Collector));
    }

    [Fact]
    public void FailedSubscriptionIsReportedBesideAWorkingOne() {
        var failed = new EventForwardingHistoryEntry { Id = EventForwardingHistory.NotSubscribed, Time = Now, Subscription = "Changes", Message = "The subscription Changes can not be created." };
        EventForwardingHistoryEntry[] earlier = { Entry(EventForwardingHistory.Subscribed, 5, "Logons", Query), Entry(EventForwardingHistory.Subscribed, 6, "Changes", Query) };

        EventForwardingOverviewResult row = Assert.Single(Evaluate(Source(Collector), earlier.Prepend(failed).ToArray()));

        Assert.Equal(EventForwardingState.Problem, row.State);
        Assert.Contains("Changes", row.Problem);
        Assert.Equal(new[] { "Logons" }, row.Subscriptions);
        // A later success ends it.
        Assert.Equal(EventForwardingState.Working, Assert.Single(Evaluate(Source(Collector), earlier.Append(failed).ToArray())).State);
    }

    [Fact]
    public void AddressesOfOneCollectorAreKeptApart() {
        EventForwardingSourceStatus source = Source(Collector);
        source.Addresses = new[] { new Uri($"https://{Collector}:5986/wsman/SubscriptionManager/WEC"), new Uri($"http://{Collector}:5985/wsman/SubscriptionManager/WEC") };
        var connected = new EventForwardingHistoryEntry { Id = EventForwardingHistory.Connected, Time = Now, Address = source.Addresses[0].ToString() };

        Assert.Equal(new[] { EventForwardingState.Working, EventForwardingState.Problem },
            Evaluate(source, connected, Failed(5), Entry(EventForwardingHistory.Subscribed, 9, "Logons", Query)).Select(static row => row.State));
    }

    [Theory]
    [InlineData("https://wec01.contoso.com:5986/wsman", "Enable-EVXForwarding -ComputerName DC01 -Collector wec01.contoso.com -TransportName HTTPS")]
    [InlineData("http://wec01.contoso.com:8080/wsman", "Enable-EVXForwarding -ComputerName DC01 -Collector wec01.contoso.com -TransportPort 8080")]
    public void RepairKeepsTheAddress(string address, string expected) {
        EventForwardingSourceStatus source = Source(Collector);
        source.Addresses = new[] { new Uri(address) };
        source.WinRmRunning = false;

        Assert.Equal(expected, Assert.Single(Evaluate(source)).Fix);
    }

    [Theory]
    [InlineData("<f:WSManFault xmlns:f=\"http://example.com\" Code=\"5\"><f:Message>Access is\r\n denied. </f:Message></f:WSManFault>", "Access is denied.")]
    [InlineData("<f:WSManFault xmlns:f=\"http://example.com\" Code=\"5\"><f:Message>Access is den", "Access is den")]
    [InlineData("Plain", "Plain")]
    [InlineData(" ", null)]
    public void ErrorIsShownWithoutItsXml(string message, string? expected) => Assert.Equal(expected, EventForwardingHistory.PlainError(message));

    [Fact]
    public void EventsAreCountedPerComputer() {
        var activity = new EventForwardingActivity(new[] {
            ("DC01.contoso.com", Now.AddMinutes(-1)), ("DC02.contoso.com", Now.AddDays(-2)), ("DC01.contoso.com", Now.AddDays(-1)), ("DC01.contoso.com", Now.AddMinutes(-30))
        }, Now);

        Assert.Equal((2L, Now.AddMinutes(-1)), Count(activity, "DC01"));
        Assert.Equal((0L, Now.AddDays(-2)), Count(activity, "DC02"));
        Assert.Equal((0L, null), Count(activity, "DC03"));
    }

    [Fact]
    public void BusyLogIsProjectedToAnHour() {
        // 1,000 events in 36 seconds. The last one is old, because its computer was off.
        var activity = new EventForwardingActivity(Enumerable.Range(0, 999).Select(static index => ("DC01", Now.AddSeconds(-index * 0.036))).Append(("DC02", Now.AddDays(-3))), Now, limit: 1000);

        Assert.InRange(Count(activity, "DC01").Events!.Value, 99_000, 102_000);
        // Not among the events that were read, which does not mean none.
        Assert.Null(Count(activity, "DC03").Events);

        // Old events of a computer that was off can hide those of others.
        activity = new EventForwardingActivity(Enumerable.Repeat(("DC01", Now.AddDays(-1)), 1000), Now, limit: 1000);
        Assert.Null(Count(activity, "DC03").Events);
    }

    [Theory]
    [InlineData(EventLogMode.Circular, 100, false, 5, false)]
    [InlineData(EventLogMode.Circular, 100, false, 48, null)]
    [InlineData(EventLogMode.Circular, 50, false, 5, null)]
    [InlineData(EventLogMode.Retain, 100, true, 48, true)]
    [InlineData(EventLogMode.Retain, 96, false, 48, false)]
    [InlineData(EventLogMode.Retain, 50, false, 48, null)]
    [InlineData(EventLogMode.AutoBackup, 100, false, 5, null)]
    public void LogThatLosesEventsIsReported(EventLogMode mode, int size, bool full, int hours, bool? stops) =>
        Assert.Equal(stops, EventForwardingActivity.CheckLog("ForwardedEvents", mode, 100, size, full, () => Now.AddHours(-hours), Now)?.Stops);

    private static (long? Events, DateTime? Last) Count(EventForwardingActivity activity, string computer) {
        var result = new EventForwardingCheckResult { Computer = computer };
        activity.AddTo(result);
        return (result.EventsPerHour, result.LastEvent);
    }

    private static IReadOnlyList<EventForwardingOverviewResult> Evaluate(EventForwardingSourceStatus source, params EventForwardingHistoryEntry[] history) =>
        EventForwardingOverview.Evaluate("DC01", _ => source, () => history);

    private static EventForwardingSourceStatus Source(params string[] collectors) => new() {
        WinRmRunning = true, Collectors = collectors, Addresses = collectors.Select(static host => new Uri($"http://{host}:5985/wsman/SubscriptionManager/WEC")).ToArray()
    };

    private static EventForwardingHistoryEntry Entry(int id, int minutes, string subscription, string? query = null) => new() { Id = id, Time = Now.AddMinutes(-minutes), Subscription = subscription, Query = query };

    private static EventForwardingHistoryEntry Failed(int minutes) => new() {
        Id = EventForwardingHistory.ConnectionFailed, Time = Now.AddMinutes(-minutes), Address = $"http://{Collector}:5985/wsman/SubscriptionManager/WEC", Message = "No route"
    };
}
