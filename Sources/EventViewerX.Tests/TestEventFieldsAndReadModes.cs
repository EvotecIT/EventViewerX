using EventViewerX.Evtx;
using EventViewerX.Reporting;
using Xunit;

namespace EventViewerX.Tests;

/// <summary>A filter or a count on something that was not read has to be refused, not answered with empty values.</summary>
public sealed class TestEventFieldsAndReadModes {
    private static readonly string Saved = Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Tests", "Logs", "NamedFilterExamples.evtx"));

    [Theory]
    [InlineData(EventReadMode.StructuredData, false)]
    [InlineData(EventReadMode.StructuredDataAndMessage, true)]
    public async Task ATypedFilterOnTheMessageNeedsTheMessage(EventReadMode mode, bool accepted) {
        EventReportRequest request = EventReportRequest.ForTypes(EventType.ServiceStartTypeChanged);
        request.Paths = new[] { Saved };
        request.ReadMode = mode;
        request.Predicate = EventPredicate.AllOf(
            EventPredicate.Compare("EventId", EventPredicateOperator.Equal, 7040),
            EventPredicate.Compare("Message", EventPredicateOperator.NotEqual, string.Empty));

        if (accepted) {
            Assert.NotEmpty((await EventReportEngine.QueryAsync(request)).Rows);
        } else {
            ArgumentException refused = await Assert.ThrowsAnyAsync<ArgumentException>(() => EventReportEngine.QueryAsync(request));
            Assert.Contains("ReadMode must be StructuredDataAndMessage or Full", refused.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(EventFieldSource.Message, "", "Text", false)]
    [InlineData(EventFieldSource.Message, "", "Words", false)]
    [InlineData(EventFieldSource.Metadata, "MessageSubject", "Text", false)]
    [InlineData(EventFieldSource.Data, "param1", "Text", true)]
    public async Task AFilterOfADefinitionNeedsTheMessageOnlyWhenTheFieldComesFromIt(
        EventFieldSource source, string sourceName, string filtered, bool accepted) {
        EventReportRequest request = EventReportRequest.ForDefinition(new EventDefinition {
            Name = "Services",
            Sources = new[] { new EventDefinitionSource { LogName = "System", EventIds = new[] { 7040 } } },
            Fields = new[] { new EventDefinitionField { Name = "Text", Aliases = new[] { "Words" }, Source = source, SourceName = sourceName } }
        });
        request.Paths = new[] { Saved };
        request.ReadMode = EventReadMode.StructuredData;
        request.Predicate = EventPredicate.Compare(filtered, EventPredicateOperator.NotEqual, string.Empty);

        Exception? exception = await Record.ExceptionAsync(() => EventReportEngine.QueryAsync(request));

        if (accepted) {
            Assert.Null(exception);
        } else {
            Assert.Contains("needs the message", Assert.IsAssignableFrom<ArgumentException>(exception).Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("param1", EventReadMode.Metadata, EventReadMode.StructuredData)]
    [InlineData("param1", EventReadMode.Message, EventReadMode.StructuredData)]
    [InlineData("Message", EventReadMode.StructuredData, EventReadMode.Message)]
    [InlineData("ProviderName", null, EventReadMode.Metadata)]
    [InlineData("LevelDisplayName", null, EventReadMode.Message)]
    public async Task AMeasureReadsWhatItCountsAndRefusesAModeWithoutIt(string field, EventReadMode? refused, EventReadMode chosen) {
        EventReportRequest request = EventReportRequest.ForFiles(Saved);
        var definition = new EventAggregationDefinition {
            Measures = new[] { new EventAggregationMeasure { Operation = EventAggregationOperation.DistinctCount, Field = field, OutputName = "Values" } }
        };

        Assert.Equal(chosen, EventAggregationReadMode.Choose(request, definition));
        (EventAggregationResult everything, _) = await EventAggregationEngine.AggregateAsync(request, definition);
        request.ReadMode = chosen;
        (EventAggregationResult fast, _) = await EventAggregationEngine.AggregateAsync(request, definition);
        Assert.Equal(everything.Rows[0].Measures["Values"], fast.Rows[0].Measures["Values"]);
        if (refused is EventReadMode mode) {
            request.ReadMode = mode;
            ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => EventAggregationEngine.AggregateAsync(request, definition));
            Assert.Contains($"'{field}'", exception.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void EveryFieldCountedFromMetadataHasTheValueOfAFullEvent() {
        static EventReportRow[] Read(EventReadMode mode) => EventLogEngine.ReadFile(new EventLogFileQuery(Saved) { ReadMode = mode })
            .Select(static item => EventReportEngine.CreateRow(item)).ToArray();
        EventReportRow[] fast = Read(EventReadMode.Metadata);
        EventReportRow[] full = Read(EventReadMode.StructuredDataAndMessage);
        string[] names = full[0].ToNormalizedDictionary().Keys.Where(name => EventAggregationReadMode.Choose(
            EventReportRequest.ForFiles(Saved), new EventAggregationDefinition { GroupBy = new[] { name } }) == EventReadMode.Metadata).ToArray();

        Assert.Contains("EventId", names);
        foreach (string name in names) {
            Assert.Equal(full.Select(row => row.ToNormalizedDictionary()[name]), fast.Select(row => row.ToNormalizedDictionary()[name]));
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task AFileNamedTwiceIsCountedOnce(bool typed, bool portable) {
        EventReportRequest request = typed ? EventReportRequest.ForTypes(EventType.ServiceStartTypeChanged) : EventReportRequest.ForFiles(Saved);
        request.SavedEventReader = portable ? new EvtxSavedEventReader() : null;
        request.Paths = new[] { Saved };
        EventReport once = await EventReportEngine.QueryAsync(request);
        string[] twice = { Saved, Path.Combine(Path.GetDirectoryName(Saved)!, ".", Path.GetFileName(Saved).ToUpperInvariant()) };
        request.Paths = twice;

        EventReport report = await EventReportEngine.QueryAsync(request);

        Assert.NotEmpty(once.Rows);
        Assert.Equal(once.Rows.Count, report.Rows.Count);
        Assert.Single(report.Coverage);
        Assert.Equal(once.Title, report.Title);
        Assert.Same(twice, request.Paths);
    }
}
