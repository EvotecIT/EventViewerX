using EventViewerX;
using Xunit;

namespace EventViewerX.Tests;

public class TestEventSubscriptionPlanner {
    [Fact]
    public void CompilesTypedFilter() {
        EventLogSubscriptionQuery query = Assert.Single(
            EventSubscriptionPlanner.CreateQueries(
                new EventSubscriptionDefinition {
                    LogName = "System",
                    Filter = new EventFilter {
                        EventIds = new[] { 41, 6008 }
                    }
                }));

        Assert.Equal("System", query.LogName);
        Assert.Contains("EventID=41", query.XPath, StringComparison.Ordinal);
        Assert.Equal(EventLogSubscriptionStart.Future, query.Start);
    }

    [Fact]
    public void ForwardedEventsAreFilteredHereAndNotByWindows() {
        // A filtered query can stop the Event Log service of some Windows Server 2025 builds.
        var definition = new EventSubscriptionDefinition {
            LogName = "ForwardedEvents",
            OriginalLogName = "Security",
            Filter = new EventFilter { EventIds = new[] { 4625 }, ProviderNames = new[] { "Microsoft-Windows-Security-Auditing" } }
        };
        EventLogSubscriptionQuery query = Assert.Single(EventSubscriptionPlanner.CreateQueries(definition));

        Assert.True(query.ManagedPredicate!(Forwarded("Security", 4625)));
        Assert.False(query.ManagedPredicate(Forwarded("Security", 4624)));
        Assert.False(query.ManagedPredicate(Forwarded("System", 4625)));
        // Two watchers with other filters must not be taken for the same one.
        Assert.Contains("4625", query.XPath, StringComparison.Ordinal);
        Assert.Contains("Security", query.XPath, StringComparison.Ordinal);
    }

    [Fact]
    public void ASubscriptionRefusesARawFilterOnForwardedEvents() {
        var query = new EventLogSubscriptionQuery("ForwardedEvents") { XPath = "*[System[EventID=1]]" };
        Assert.Throws<ArgumentException>(() => new EventLogSubscription(query, static _ => { }));
    }

    [Fact]
    public void ForwardedEventsCanLeaveOutValuesOfOneOriginalLog() {
        EventLogSubscriptionQuery Plan(string account) => Assert.Single(EventSubscriptionPlanner.CreateQueries(new EventSubscriptionDefinition {
            LogName = "ForwardedEvents",
            OriginalLogName = "Security",
            Filter = new EventFilter {
                ExcludedNamedData = new Dictionary<string, IReadOnlyList<string>> { ["TargetUserName"] = new[] { account } }
            }
        }));

        EventLogSubscriptionQuery query = Plan("alice");
        Assert.False(query.ManagedPredicate!(Forwarded("Security", 4625, "alice")));
        Assert.True(query.ManagedPredicate(Forwarded("Security", 4625, "bob")));
        Assert.NotEqual(query.XPath, Plan("bob").XPath);
        // The text only describes the filter, so another one would be ignored.
        Assert.Throws<InvalidOperationException>(() => query.XPath = "*");
    }

    private static EventObject Forwarded(string log, int id, string account = "alice") => new SavedEventRecord {
        ProviderName = "Microsoft-Windows-Security-Auditing", Channel = log, EventId = id, RecordId = 1, Computer = "SOURCE01",
        TimeCreatedUtc = new DateTime(2026, 8, 16, 10, 0, 0, DateTimeKind.Utc),
        RawXml = $"<Event><EventData><Data Name=\"TargetUserName\">{account}</Data></EventData></Event>"
    }.ToEventObject("ForwardedEvents", EventReadMode.StructuredData);

    [Fact]
    public void RejectsBookmarkWithoutAfterBookmarkStart() {
        var definition = new EventSubscriptionDefinition {
            LogName = "System",
            BookmarkXml = "<BookmarkList />"
        };

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => EventSubscriptionPlanner.CreateQueries(definition));

        Assert.Contains("requires Start=AfterBookmark", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsCredentialForLocalSubscription() {
        var definition = new EventSubscriptionDefinition {
            LogName = "System",
            Credential = new System.Net.NetworkCredential("user", "password")
        };

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => EventSubscriptionPlanner.CreateQueries(definition));

        Assert.Contains("remote MachineName", exception.Message, StringComparison.Ordinal);
    }
}
