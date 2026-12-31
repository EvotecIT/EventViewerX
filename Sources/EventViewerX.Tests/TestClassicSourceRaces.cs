using System.Security;
using Xunit;
using Mapping = EventViewerX.ClassicEventSourceMapping;

namespace EventViewerX.Tests;

/// <summary>Covers what other programs cause by adding and removing logs at the same time.</summary>
public sealed class TestClassicSourceRaces {
    // Windows skips a key when an earlier one is deleted during the listing.
    [Fact]
    public void ARegisteredSourceIsFoundWhenTheListingSkipsItsLog() {
        string[] complete = { "Application", "EVXLog" };
        string[] skipped = { "Application" };
        static bool HasSource(string log) => log == "EVXLog";

        Assert.Equal("EVXLog", ClassicEventLogManager.FindSourceLog("EVXLog", () => skipped, HasSource));

        var listings = new Queue<string[]>(new[] { skipped, complete });
        Assert.Equal("EVXLog", ClassicEventLogManager.FindSourceLog(null, listings.Dequeue, HasSource));

        Assert.Equal("EVXLog", ClassicEventLogManager.FindSourceLog("Application", () => complete, HasSource));
        Assert.Null(ClassicEventLogManager.FindSourceLog("Application", () => skipped, HasSource));

        // A log this account cannot read does not end the search before the second listing.
        listings = new Queue<string[]>(new[] { new[] { "Security" }, new[] { "Security", "EVXLog" } });
        static bool HasSourceOrThrow(string log) => log == "Security" ? throw new SecurityException() : HasSource(log);
        Assert.Equal("EVXLog", ClassicEventLogManager.FindSourceLog(null, listings.Dequeue, HasSourceOrThrow));
        Assert.Contains("Security", Assert.Throws<SecurityException>(() =>
            ClassicEventLogManager.FindSourceLog(null, static () => new[] { "Security" }, HasSourceOrThrow)).Message);
    }

    [Fact]
    public void ASourceOfSeveralLogsIsNotRemovedFromOneOfThem() {
        string[] logs = { "Application", "Security", "EVXLog" };
        static bool Only(string log) => log == "Security" ? throw new SecurityException() : log == "EVXLog";
        ClassicEventLogManager.EnsureOnlyLog("EVXSource", "evxlog", () => logs, Only);

        // Windows can skip a log during one listing.
        var listings = new Queue<string[]>(new[] { new[] { "EVXLog" }, logs });
        var refused = Assert.Throws<InvalidOperationException>(() =>
            ClassicEventLogManager.EnsureOnlyLog("EVXSource", "EVXLog", listings.Dequeue, static log => log != "Security"));
        Assert.Contains("'Application' as well as 'EVXLog'", refused.Message);
    }

    [Fact]
    public void ANewSourceIsReturnedOnceItsEventsLeaveTheApplicationLog() {
        var states = new Queue<Mapping.State>(new[] {
            Mapping.State.Fallback, Mapping.State.Undetermined, Mapping.State.Mapped
        });
        int waits = 0;
        Mapping.WaitUntilMapped("EVXSource", "EVXLog", states.Dequeue, () => waits++);
        Assert.Equal(2, waits);
        Assert.Empty(states);

        var failure = Assert.Throws<InvalidOperationException>(() =>
            Mapping.WaitUntilMapped("EVXSource", "EVXLog", static () => Mapping.State.Fallback, static () => { }));
        Assert.Contains("Application", failure.Message);

        // A state that cannot be determined must not fail a registration that worked.
        waits = 0;
        Mapping.WaitUntilMapped("EVXSource", "EVXLog", static () => Mapping.State.Undetermined, () => waits++);
        Assert.Equal(9, waits);
    }

    [Fact]
    public void RecordNumbersTellTheApplicationLogFromTheSourcesOwnLog() {
        var before = new Mapping.Records(100, 50);
        var after = new Mapping.Records(102, 51);
        var empty = new Mapping.Records(0, 0);

        Mapping.State Compare(Mapping.Records first, Mapping.Records source, Mapping.Records last, Mapping.Records? log) =>
            Mapping.Compare(first, source, last, () => log);

        Assert.Equal(Mapping.State.Fallback, Compare(before, new Mapping.Records(101, 50), after, empty));
        Assert.Equal(Mapping.State.Fallback, Compare(before, before, after, log: null));
        Assert.Equal(Mapping.State.Fallback, Compare(empty, empty, empty, new Mapping.Records(1, 5)));
        Assert.Equal(Mapping.State.Mapped, Compare(before, empty, after, empty));
        Assert.Equal(Mapping.State.Mapped, Compare(before, new Mapping.Records(101, 5), after, empty));
        Assert.Equal(Mapping.State.Undetermined, Compare(empty, empty, empty, empty));
        Assert.Equal(Mapping.State.Undetermined, Compare(before, before, after, before));
        // Cleared between the readings.
        Assert.Equal(Mapping.State.Undetermined, Compare(before, empty, empty, empty));
    }

    // Windows uses the Application log for a source it does not know, as it does for a source it has not loaded yet.
    [Fact]
    public void WindowsReportsWhereASourceLeads() {
        if (!OperatingSystem.IsWindows()) return;

        // Undetermined is possible while the two logs hold the same record numbers, for example when both are empty.
        Assert.NotEqual(
            Mapping.State.Fallback,
            Mapping.GetState("Service Control Manager", "System", machineName: null));
        Assert.NotEqual(
            Mapping.State.Mapped,
            Mapping.GetState("EVXUnknown" + Guid.NewGuid().ToString("N"), "System", machineName: null));
    }
}
