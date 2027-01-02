using EventViewerX.Storage;
using Xunit;

namespace EventViewerX.Tests;

/// <summary>Null leaves a condition out. An empty list must not do the same, because the caller asked for nothing.</summary>
public sealed class TestEventSelection {
    public static TheoryData<string, EventFilter> EmptyFilters => new() {
        { nameof(EventFilter.EventIds), new EventFilter { EventIds = Array.Empty<int>() } },
        { nameof(EventFilter.RecordIds), new EventFilter { RecordIds = Array.Empty<long>() } },
        { nameof(EventFilter.ProviderNames), new EventFilter { ProviderNames = Array.Empty<string>() } },
        { nameof(EventFilter.Levels), new EventFilter { Levels = Array.Empty<byte>() } },
        { nameof(EventFilter.Keywords), new EventFilter { Keywords = Array.Empty<long>() } },
        { nameof(EventFilter.UserIds), new EventFilter { UserIds = Array.Empty<string>() } },
        { nameof(EventFilter.Data), new EventFilter { Data = Array.Empty<string>() } }
    };

    [Theory]
    [MemberData(nameof(EmptyFilters))]
    public void AnEmptyListOfAFilterIsRefusedByEveryReader(string property, EventFilter filter) {
        Action[] readers = {
            () => EventFilterCompiler.BuildXPath(filter),
            () => EventLogQueryFactory.ForChannels(new[] { "System" }, null, filter)
        };
        foreach (Action read in readers) {
            Assert.Contains($"{property} is an empty list", Assert.Throws<ArgumentException>(read).Message);
        }
    }

    [Fact]
    public void NullAndEmptyExclusionsLeaveEverythingIn() {
        Assert.Equal("*", EventFilterCompiler.BuildXPath(new EventFilter()));
        Assert.Equal("*", EventFilterCompiler.BuildXPath(new EventFilter { ExcludedEventIds = Array.Empty<int>() }));
    }

    [Fact]
    public async Task AnEmptyListOfAStoreQueryIsRefused() {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".db");
        ArgumentException refused = await Assert.ThrowsAsync<ArgumentException>(
            () => new EventStore(path).ReadReportAsync(new EventStoreQuery { EventIds = Array.Empty<int>() }));
        Assert.Contains("EventIds is an empty list", refused.Message);
    }

    [Theory]
    [InlineData("05/06/2026")]
    [InlineData("5.6.2026 08:00")]
    public void AnUnclearDateIsRefusedWithTheMessageOfTheCommandLine(string date) {
        string expected = $"accepts a date such as 2026-01-31 or 2026-01-31T08:00:00Z, not '{date}'.";
        string predicate = $$"""{"Field":"TimeCreated","Operator":"GreaterThan","Values":["{{date}}"]}""";
        Assert.Contains(expected, Assert.Throws<InvalidDataException>(() => EventPredicate.ParseJson(predicate)).Message);

        EventDefinition Define(string value) => new() {
            Name = "Sample",
            Sources = new[] { new EventDefinitionSource { LogName = "System", EventIds = new[] { 1 } } },
            Fields = new[] { new EventDefinitionField {
                Name = "When", ValueKind = EventFieldValueKind.DateTime, Source = EventFieldSource.Data, SourceName = "When", DefaultValue = value
            } }
        };
        Assert.Contains(expected, Assert.Throws<InvalidDataException>(() => Define(date).Validate()).Message);
        Define("2026-06-05 08:00").Validate();
    }
}
