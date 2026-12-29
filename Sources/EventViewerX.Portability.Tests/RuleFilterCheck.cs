using EventViewerX.Evtx;
using Xunit;

namespace EventViewerX.Portability.Tests;

/// <summary>Compares what rules see before the reader creates an event with the complete event.</summary>
internal static class RuleFilterCheck {
    /// <summary>
    /// Reads a file with and without a rule filter. Both reads must give the same events, diagnostics and error, and
    /// each certain lookup must give the value that the complete event has. Returns how many events were rejected.
    /// </summary>
    internal static int AssertSameEvents(string path, string xpath = "*") {
        Result complete = Read(path, xpath, filter: null);
        var expected = complete.Events.ToDictionary(
            static item => item, static item => EventObservation.Create(item).RuleFields.All);
        // Lookups are made for every name of the file, so that events without a field are covered as well.
        string[] names = expected.Values.SelectMany(static fields => fields.Keys)
            .Concat(["Who", "ObjectAffected", "IpAddress", "NoSuchField", "Message", "UserData"])
            .SelectMany(static name => new[] { name, name.ToUpperInvariant() }).Distinct(StringComparer.Ordinal).ToArray();
        // File order identifies an event, because damaged files can repeat a record number.
        ILookup<string, EventObject> events = complete.Events.ToLookup(Describe);

        int rejected = 0;
        foreach (bool accept in new[] { false, true }) {
            Result filtered = Read(path, xpath, (source, data) => {
                IReadOnlyDictionary<string, object?>[] fields = events[Describe(source)]
                    .Select(item => expected[item]).ToArray();
                bool isUncertain = false;
                var observation = EventObservation.CreateDeferred(source, data);
                foreach (string name in names) {
                    data.IsUncertain = false;
                    bool exists = observation.RuleFields.TryGetValue(name, out object? value);
                    if (data.IsUncertain) {
                        isUncertain = true;
                    } else {
                        Assert.Contains(fields, item => item.TryGetValue(name, out object? other) == exists && Equals(other, value));
                    }
                }
                // An event with one uncertain lookup is read completely.
                data.IsUncertain = isUncertain;
                return accept;
            });

            Assert.Equal(complete.Events.Select(Describe), filtered.Events.Select(Describe));
            Assert.Equal(complete.Diagnostics, filtered.Diagnostics);
            Assert.Equal((complete.Error?.GetType(), complete.Error?.Message), (filtered.Error?.GetType(), filtered.Error?.Message));
            for (int index = 0; index < filtered.Events.Count; index++) {
                EventObject actual = filtered.Events[index];
                if (actual.IsUsedByRule == false) {
                    Assert.False(accept);
                    rejected++;
                } else {
                    Assert.Equal(complete.Events[index].XMLData, actual.XMLData);
                    Assert.Equal(complete.Events[index].Data, actual.Data);
                }
            }
        }
        return rejected;
    }

    private static Result Read(string path, string xpath, SavedEventRuleFilter? filter) {
        var diagnostics = new List<string>();
        var events = new List<EventObject>();
        Exception? error = Record.Exception(() => events.AddRange(EventLogEngine.ReadFile(new EventLogFileQuery(path) {
            Oldest = true, XPath = xpath, ReadMode = EventReadMode.StructuredData,
            SavedEventReader = new EvtxSavedEventReader(),
            SavedEventDiagnosticHandler = item => diagnostics.Add($"{item.Code} {item.Severity} {item.FileOffset} {item.Message}"),
            RuleFilter = filter
        })));
        return new Result(events, diagnostics, error);
    }

    private static string Describe(EventObject source) =>
        EventObservation.CreateDeferred(source).Identity + source.SourceComputer + source.OriginalLogName + source.CollectorComputer;

    private sealed record Result(List<EventObject> Events, List<string> Diagnostics, Exception? Error);
}
