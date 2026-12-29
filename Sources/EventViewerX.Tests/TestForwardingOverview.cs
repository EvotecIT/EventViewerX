using System.Diagnostics.Eventing.Reader;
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
    }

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
    }

    [Theory]
    [InlineData(EventLogMode.Circular, 100, 5, false)]
    [InlineData(EventLogMode.Circular, 100, 48, null)]
    [InlineData(EventLogMode.Circular, 50, 5, null)]
    [InlineData(EventLogMode.Retain, 100, 48, true)]
    [InlineData(EventLogMode.AutoBackup, 100, 5, null)]
    public void LogThatLosesEventsIsReported(EventLogMode mode, int size, int hours, bool? stops) =>
        Assert.Equal(stops, EventForwardingActivity.CheckLog("ForwardedEvents", mode, 100, size, () => Now.AddHours(-hours), Now)?.Stops);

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
