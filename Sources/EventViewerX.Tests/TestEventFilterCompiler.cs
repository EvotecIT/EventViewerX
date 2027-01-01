using System.Xml.Linq;
using Xunit;

namespace EventViewerX.Tests;

public sealed class TestEventFilterCompiler {
    [Theory]
    [InlineData(100L, null, 100L)]
    [InlineData(100L, 50L, 100L)]
    [InlineData(100L, 100L, 100L)]
    [InlineData(100L, 150L, 150L)]
    public void MinimumRecordBoundaryCompositionKeepsTheStricterValue(
        long existing,
        long? checkpoint,
        long expected) {

        var source = new EventFilter {
            MinimumRecordIdExclusive = existing
        };

        EventFilter combined =
            source.WithMinimumRecordIdExclusive(checkpoint);

        Assert.Equal(expected, combined.MinimumRecordIdExclusive);
        Assert.Equal(existing, source.MinimumRecordIdExclusive);
        Assert.NotSame(source, combined);
    }

    [Fact]
    public void AKeywordInTheHighestBitIsWrittenAsWindowsExpectsIt() {
        string xpath = EventFilterCompiler.BuildXPath(new EventFilter { Keywords = new[] { unchecked((long)0x8000000000000040) } });

        Assert.Contains("band(Keywords,9223372036854775872)", xpath, StringComparison.Ordinal);
    }

    [Fact]
    public void TypedFilterBuildsTheExpectedNativeDimensions() {
        var filter = new EventFilter {
            EventIds = new[] { 4624, 4625 },
            RecordIds = new long[] { 10, 11 },
            ProviderNames = new[] {
                "Microsoft-Windows-Security-Auditing",
                "Custom Provider"
            },
            Levels = new byte[] { 2, 3 },
            Keywords = new long[] { 1, 2 },
            StartTime = new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc),
            EndTime = new DateTime(2026, 7, 2, 0, 0, 0, DateTimeKind.Utc),
            UserIds = new[] { "S-1-5-18" },
            Data = new[] { "payload" },
            NamedData = new Dictionary<string, IReadOnlyList<string>> {
                ["TargetUserName"] = new[] { "alice", "bob" }
            },
            ExcludedEventIds = new[] { 4634 }
        };

        string xpath = EventFilterCompiler.BuildXPath(filter);

        Assert.Contains("EventID=4624", xpath, StringComparison.Ordinal);
        Assert.Contains("EventID=4625", xpath, StringComparison.Ordinal);
        Assert.Contains("EventID!=4634", xpath, StringComparison.Ordinal);
        Assert.Contains("EventRecordID=10", xpath, StringComparison.Ordinal);
        Assert.Contains("Microsoft-Windows-Security-Auditing", xpath, StringComparison.Ordinal);
        Assert.Contains("Level=2", xpath, StringComparison.Ordinal);
        Assert.Contains("band(Keywords,3)", xpath, StringComparison.Ordinal);
        Assert.Contains("S-1-5-18", xpath, StringComparison.Ordinal);
        Assert.Contains("TargetUserName", xpath, StringComparison.Ordinal);
        Assert.Contains("alice", xpath, StringComparison.Ordinal);
    }

    [Fact]
    public void TypedFilterSupportsCustomProviderLevelsAndEventIdZero() {
        string xpath = EventFilterCompiler.BuildXPath(
            new EventFilter {
                EventIds = new[] { 0 },
                ExcludedEventIds = new[] { 65535 },
                Levels = new byte[] { 16, 255 }
            });

        Assert.Contains("EventID=0", xpath, StringComparison.Ordinal);
        Assert.Contains("EventID!=65535", xpath, StringComparison.Ordinal);
        Assert.Contains("Level=16", xpath, StringComparison.Ordinal);
        Assert.Contains("Level=255", xpath, StringComparison.Ordinal);
    }

    [Fact]
    public void UnnamedDataPreservesEmptyWhitespaceAndCaseDistinctLiterals() {
        var filter = new EventFilter {
            Data = new[] {
                string.Empty,
                " Ready ",
                "Ready",
                "ready"
            }
        };

        string xpath =
            EventFilterCompiler.BuildXPath(
                filter);

        Assert.Contains(
            "Data=''",
            xpath,
            StringComparison.Ordinal);
        Assert.Contains(
            "Data=' Ready '",
            xpath,
            StringComparison.Ordinal);
        Assert.Contains(
            "Data='Ready'",
            xpath,
            StringComparison.Ordinal);
        Assert.Contains(
            "Data='ready'",
            xpath,
            StringComparison.Ordinal);
        Assert.Equal(
            4,
            EventFilterCompiler.CountExpressions(
                filter));
    }

    [Fact]
    public void StructuredQuerySupportsSeveralChannelsAndSuppressions() {
        string queryXml = EventFilterCompiler.BuildChannelQueryXml(
            new[] { "System", "Application", "System" },
            new EventFilter {
                Levels = new byte[] { 2, 3 }
            },
            new EventFilter {
                ProviderNames = new[] { "Noisy Provider" }
            });

        XDocument document = XDocument.Parse(queryXml);
        XElement[] queries = document.Root!.Elements("Query").ToArray();
        Assert.Equal(2, queries.Length);
        Assert.Equal(
            new[] { "System", "Application" },
            queries.Select(static query => query.Attribute("Path")!.Value));
        Assert.All(queries, static query => {
            Assert.Contains("Level=2", query.Element("Select")!.Value, StringComparison.Ordinal);
            Assert.Contains("Noisy Provider", query.Element("Suppress")!.Value, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void ExcludedNamedDataBecomesAStructuredSuppression() {
        string queryXml = EventFilterCompiler.BuildChannelQueryXml(
            new[] { "System" },
            new EventFilter {
                EventIds = new[] { 7040 },
                ExcludedNamedData =
                    new Dictionary<string, IReadOnlyList<string>> {
                        ["param4"] = new[] { "BITS" }
                    }
            });

        XElement query = XDocument.Parse(queryXml)
            .Root!
            .Element("Query")!;
        Assert.Contains(
            "EventID=7040",
            query.Element("Select")!.Value,
            StringComparison.Ordinal);
        Assert.Equal(
            "*[EventData[Data[@Name='param4'] = 'BITS']]",
            query.Element("Suppress")!.Value);
    }

    [Fact]
    public void RawXpathRejectsExcludedNamedData() {
        var filter = new EventFilter {
            ExcludedNamedData =
                new Dictionary<string, IReadOnlyList<string>> {
                    ["FieldName"] = new[] { "Value1" }
                }
        };

        ArgumentException exception = Assert.Throws<ArgumentException>(() =>
            EventFilterCompiler.BuildXPath(filter));

        Assert.Contains("QueryList", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void StructuredQueryAcceptsPartitionedSuppressionsBeyondNativeLimit() {
        var suppress = new EventFilter {
            EventIds = Enumerable.Range(1, 60).ToArray()
        };
        IReadOnlyList<EventFilter> partitions =
            EventFilterPartitioner.Partition(suppress);

        string queryXml =
            EventFilterCompiler.BuildChannelQueryXmlWithSuppressions(
            new[] { "System" },
            select: null,
            partitions);

        XElement query = XDocument.Parse(queryXml)
            .Root!
            .Element("Query")!;
        XElement[] suppressions = query
            .Elements("Suppress")
            .ToArray();
        Assert.True(suppressions.Length > 1);
        Assert.All(suppressions, static item =>
            Assert.InRange(
                item.Value.Split(new[] { "EventID=" }, StringSplitOptions.None).Length - 1,
                1,
                EventFilterCompiler.MaximumXPathExpressions));
        Assert.Equal(
            60,
            suppressions.Sum(static item =>
                item.Value.Split(new[] { "EventID=" }, StringSplitOptions.None).Length - 1));
    }

    [Fact]
    public void FilterRejectsAnInvertedTimeRange() {
        var filter = new EventFilter {
            StartTime = new DateTime(2026, 7, 2),
            EndTime = new DateTime(2026, 7, 1)
        };

        Assert.Throws<ArgumentException>(() =>
            EventFilterCompiler.BuildXPath(filter));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(-1, false)]
    public void TimeRangesCompareMomentsAndNotClockFaces(int minutes, bool valid) {
        // At least one of the two pairs has a later clock face at the earlier moment, unless this computer uses UTC.
        var utc = new DateTime(2026, 7, 1, 12, 0, 0, DateTimeKind.Utc);
        foreach ((DateTime start, DateTime end) in new[] {
                     (utc.ToLocalTime(), utc.AddMinutes(minutes)),
                     (utc, utc.AddMinutes(minutes).ToLocalTime())
                 }) {
            Exception?[] errors = {
                Record.Exception(() => EventFilterCompiler.BuildXPath(new EventFilter { StartTime = start, EndTime = end })),
                Record.Exception(() => ForwardedEventsQuerySafety.ValidateTimeWindow(start, end))
            };
            Assert.All(errors, error => Assert.Equal(valid, error == null));
        }
    }

    [Fact]
    public void ExpressionCountMatchesProviderAndNamedDataCost() {
        var filter = new EventFilter {
            EventIds = new[] { 1, 2 },
            ProviderNames = new[] { "One", "Two", "Three" },
            Keywords = new long[] { 1, 2 },
            NamedData =
                new Dictionary<string, IReadOnlyList<string>> {
                    ["User"] = new[] { "alice", "bob" }
                }
        };

        Assert.Equal(
            10,
            EventFilterCompiler.CountExpressions(filter));
        Assert.Equal(
            22,
            EventFilterCompiler.MaximumXPathExpressions);
    }

    [Fact]
    public void PartitionerPreservesCartesianAndSemanticsWithinNativeLimit() {
        var filter = new EventFilter {
            EventIds = Enumerable.Range(1, 40).ToArray(),
            ProviderNames = Enumerable.Range(1, 30)
                .Select(static value => $"Provider-{value}")
                .ToArray(),
            StartTime = new DateTime(
                2026,
                7,
                1,
                0,
                0,
                0,
                DateTimeKind.Utc)
        };

        IReadOnlyList<EventFilter> partitions =
            EventFilterPartitioner.Partition(filter);

        Assert.True(partitions.Count > 1);
        Assert.All(partitions, static partition =>
            Assert.InRange(
                EventFilterCompiler.CountExpressions(partition),
                1,
                EventFilterCompiler.MaximumXPathExpressions));
        HashSet<(int EventId, string Provider)> combinations =
            partitions
                .SelectMany(partition =>
                    partition.EventIds!.SelectMany(
                        eventId =>
                            partition.ProviderNames!.Select(
                                provider =>
                                    (eventId, provider))))
                .ToHashSet();
        Assert.Equal(40 * 30, combinations.Count);
    }

    [Fact]
    public void PartitionerIgnoresRepeatedValues() {
        string[] providers = Enumerable.Range(1, 23).Select(static value => $"Provider-{value}").Append("provider-1").ToArray();

        IReadOnlyList<EventFilter> partitions = EventFilterPartitioner.Partition(new EventFilter { ProviderNames = providers });

        Assert.All(partitions, static partition =>
            Assert.InRange(EventFilterCompiler.CountExpressions(partition), 1, EventFilterCompiler.MaximumXPathExpressions));
        Assert.Equal(providers.Take(23), partitions.SelectMany(static partition => partition.ProviderNames!).OrderBy(static name => int.Parse(name.Split('-')[1])));
    }

    [Fact]
    public void ChannelUnionQueryUsesOneQueryWithSeveralSelectClauses() {
        string xml =
            EventFilterCompiler
                .BuildChannelUnionQueryXml(
                    new[] { "Application" },
                    new[] {
                        new EventFilter {
                            EventIds =
                                new[] { 1 }
                        },
                        new EventFilter {
                            EventIds =
                                new[] { 2 }
                        }
                    });
        var document =
            System.Xml.Linq.XDocument.Parse(
                xml);

        Assert.Single(
            document.Descendants("Query"));
        Assert.Equal(
            2,
            document.Descendants("Select")
                .Count());
    }

    [Fact]
    public void UnionGivesEveryKindOfExclusionItsOwnQuery() {
        EventFilter Filter(int id, params string[] ignored) => new() {
            EventIds = new[] { id },
            // A field can repeat, so an event with this state can also have an ignored one.
            NamedData = Named("State", "Ready"),
            ExcludedNamedData = ignored.Length == 0 ? null : Named("State", ignored)
        };

        XElement[] queries = XDocument.Parse(EventFilterCompiler.BuildChannelUnionQueryXml(
                new[] { "Application" },
                new[] { Filter(1, "Ignored"), Filter(2), Filter(3, "Ignored"), Filter(4) },
                new[] { new EventFilter { EventIds = new[] { 9 } } }))
            .Root!.Elements("Query").ToArray();

        Assert.Equal(new[] { "0", "1" }, queries.Select(static query => query.Attribute("Id")!.Value));
        Assert.All(queries, static query => Assert.Equal(2, query.Elements("Select").Count()));
        Assert.Equal(
            new[] { "*[System[EventID=9]]", "*[EventData[Data[@Name='State'] = 'Ignored']]" },
            queries[0].Elements("Suppress").Select(static item => item.Value));
        Assert.Equal("*[System[EventID=9]]", Assert.Single(queries[1].Elements("Suppress")).Value);
    }

    [Theory]
    [InlineData("excluded by one, selected by the other", 184)]
    [InlineData("field exists", 0)]
    [InlineData("different exclusions", 184)]
    [InlineData("overlapping", 184)]
    [InlineData("other case", 97)]
    [InlineData("other case of a letter outside A to Z", 0)]
    public void UnionReturnsWhatEachFilterSelectsOnItsOwn(string scenario, int expected) {
        if (!OperatingSystem.IsWindows()) return;
        string path = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Tests", "Logs", "NamedFilterExamples.evtx"));
        EventFilter[] filters = scenario switch {
            "excluded by one, selected by the other" => new[] {
                new EventFilter { EventIds = new[] { 7040 }, ExcludedNamedData = Named("param4", "BITS") },
                new EventFilter { ProviderNames = new[] { "Service Control Manager" } }
            },
            "field exists" => new[] {
                new EventFilter { NamedData = Named("param4", "BITS"), ExcludedNamedData = Named("param4") }
            },
            "different exclusions" => new[] {
                new EventFilter { ExcludedNamedData = Named("param4", "BITS") },
                new EventFilter { ExcludedNamedData = Named("param4", "cphs") }
            },
            "other case" => new[] {
                new EventFilter { NamedData = Named("PARAM4", "bits") },
                new EventFilter { Data = new[] { "TREIBER F\u00fcR SERIELLEN ANSCHLUSS" } }
            },
            "other case of a letter outside A to Z" => new[] {
                new EventFilter { Data = new[] { "TREIBER F\u00dcR SERIELLEN ANSCHLUSS" } }
            },
            _ => new[] {
                new EventFilter { EventIds = new[] { 7040 } },
                new EventFilter { EventIds = new[] { 7040 }, ExcludedNamedData = Named("param4", "BITS") }
            }
        };
        Func<EventObject, bool>[] managed = filters.Select(static filter => ManagedEventFilter.CreatePredicate(filter)!).ToArray();
        long?[] alone = EventLogEngine.ReadFile(new EventLogFileQuery(path) { ReadMode = EventReadMode.StructuredData })
            .Where(item => managed.Any(matches => matches(item)))
            .Select(static item => item.RecordId).ToArray();

        long?[] together = EventLogEngine.ReadStructured(
                new EventLogStructuredQuery(EventFilterCompiler.BuildFileUnionQueryXml(new[] { path }, filters)) { ReadMode = EventReadMode.Metadata })
            .Select(static item => item.RecordId).ToArray();

        Assert.Equal(expected, together.Length);
        Assert.Equal(alone, together);
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> Named(string name, params string[] values) =>
        new Dictionary<string, IReadOnlyList<string>> { [name] = values };

    [Fact]
    public void FileQueryEscapesReservedUriCharacters() {
        string path = Path.GetFullPath(
            Path.Combine(
                "logs",
                "compiler#source?.evtx"));
        string xml =
            EventFilterCompiler.BuildFileQueryXml(
                new[] { path });
        EventLogStructuredQuerySource source =
            Assert.Single(
                new EventLogStructuredQuery(xml)
                    .ResolveSources());

        Assert.Equal(path, source.Source);
        Assert.Contains(
            "%23",
            xml,
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "%3F",
            xml,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PartitionerPreservesNamedDataAcrossOtherDimensions() {
        var filter = new EventFilter {
            EventIds = Enumerable.Range(1, 30).ToArray(),
            NamedData =
                new Dictionary<string, IReadOnlyList<string>> {
                    ["Field"] = Enumerable.Range(1, 12)
                        .Select(static value => $"Value-{value}")
                        .ToArray()
                }
        };

        IReadOnlyList<EventFilter> partitions =
            EventFilterPartitioner.Partition(filter);

        Assert.All(partitions, static partition =>
            Assert.InRange(
                EventFilterCompiler.CountExpressions(partition),
                1,
                EventFilterCompiler.MaximumXPathExpressions));
        HashSet<(int EventId, string Value)> combinations =
            partitions
                .SelectMany(partition =>
                    partition.EventIds!.SelectMany(
                        eventId =>
                            partition.NamedData!["Field"].Select(
                                value =>
                                    (eventId, value))))
                .ToHashSet();
        Assert.Equal(30 * 12, combinations.Count);
    }

    [Fact]
    public void PartitionerPreservesAndAcrossNamedDataKeys() {
        var filter = new EventFilter {
            NamedData =
                new Dictionary<string, IReadOnlyList<string>> {
                    ["First"] = Enumerable.Range(1, 12)
                        .Select(static value => $"A-{value}")
                        .ToArray(),
                    ["Second"] = Enumerable.Range(1, 12)
                        .Select(static value => $"B-{value}")
                        .ToArray()
                }
        };

        IReadOnlyList<EventFilter> partitions =
            EventFilterPartitioner.Partition(filter);

        Assert.True(partitions.Count > 1);
        Assert.All(partitions, static partition => {
            Assert.Equal(
                new[] { "First", "Second" },
                partition.NamedData!.Keys
                    .OrderBy(static key => key)
                    .ToArray());
            Assert.InRange(
                EventFilterCompiler.CountExpressions(partition),
                1,
                EventFilterCompiler.MaximumXPathExpressions);
        });
        HashSet<(string First, string Second)> combinations =
            partitions
                .SelectMany(partition =>
                    partition.NamedData!["First"]
                        .SelectMany(first =>
                            partition.NamedData["Second"]
                                .Select(second =>
                                    (first, second))))
                .ToHashSet();
        Assert.Equal(12 * 12, combinations.Count);
    }

    [Fact]
    public void PartitionerRejectsExcessiveCartesianExpansionBeforeAllocation() {
        var filter = new EventFilter {
            NamedData = Enumerable.Range(1, 11)
                .ToDictionary(
                    index => "Field" + index,
                    index =>
                        (IReadOnlyList<string>)Enumerable
                            .Range(1, 100)
                            .Select(value =>
                                $"Value-{index}-{value}")
                            .ToArray())
        };

        ArgumentException exception =
            Assert.Throws<ArgumentException>(() =>
                EventFilterPartitioner.Partition(
                    filter));

        Assert.Contains(
            EventFilterPartitioner.MaximumPartitions
                .ToString(),
            exception.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void PartitionerRejectsNamedDataWhoseRequiredKeysCannotFit() {
        var filter = new EventFilter {
            NamedData = Enumerable.Range(1, 12)
                .ToDictionary(
                    index => "Field" + index,
                    index =>
                        (IReadOnlyList<string>)new[] {
                            "Value" + index
                        })
        };

        ArgumentException exception =
            Assert.Throws<ArgumentException>(() =>
                EventFilterPartitioner.Partition(filter));

        Assert.Contains(
            "require at least 24",
            exception.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void CloneCreatesIndependentCollections() {
        var source = new EventFilter {
            EventIds = new[] { 4625 },
            NamedData = new Dictionary<string, IReadOnlyList<string>> {
                ["TargetUserName"] = new[] { "alice" }
            }
        };

        EventFilter clone = source.Clone();
        ((int[])source.EventIds!)[0] = 4624;
        ((string[])source.NamedData!["TargetUserName"])[0] = "bob";

        Assert.Equal(4625, Assert.Single(clone.EventIds!));
        Assert.Equal("alice", Assert.Single(clone.NamedData!["TargetUserName"]));
    }
}