using EventViewerX;
using Xunit;

namespace EventViewerX.Tests;

public class TestEventQueryPlanner {
    [Fact]
    public void RequiresExactlyOneSourceFamily() {
        var definition = new EventQueryDefinition {
            LogNames = new[] { "System" },
            Paths = new[] { "events.evtx" }
        };

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => EventQueryPlanner.CreateBatch(definition));

        Assert.Contains("Exactly one", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    public void AProviderIsReadFromItsDebugLogsOnlyWhenWindowsCanReadThem(bool oldest, bool includeDebug, bool expected) {
        EventQueryExplanation plan = EventQueryPlanner.Explain(new EventQueryDefinition {
            ProviderNames = new[] { "Microsoft-Windows-TaskScheduler" },
            IncludeAnalyticAndDebugChannels = includeDebug,
            Options = new EventLogQueryOptions { Oldest = oldest }
        });

        string queries = string.Concat(plan.Sources.Select(static source => source.NativeFilter + source.Source));
        Assert.Contains("Microsoft-Windows-TaskScheduler/Operational", queries, StringComparison.Ordinal);
        Assert.Equal(expected, queries.Contains("Microsoft-Windows-TaskScheduler/Debug", StringComparison.Ordinal));
    }

    [Fact]
    public void AnExpressionFindsOnlyTheEventsOfTheProviders() {
        string[] providers = { "Service Control Manager", "EventLog" };
        // Another provider also writes events that the first condition finds.
        const string xpath = "*[System[EventID>0 and EventID<100] or System[EventID>6000]]";
        long[] Read(EventQueryDefinition definition) {
            definition.Options = new EventLogQueryOptions { ReadMode = EventReadMode.Metadata, MaxEvents = 200 };
            return EventLogBatchEngine.Read(EventQueryPlanner.CreateBatch(definition)).Where(static item => item.LogName == "System").Select(static item => item.RecordId!.Value).ToArray();
        }

        long[] found = Read(new EventQueryDefinition { ProviderNames = providers, FilterXPath = xpath });

        Assert.NotEmpty(found);
        Assert.Equal(Read(new EventQueryDefinition {
            LogNames = new[] { "System" },
            FilterXPath = "*[(System[EventID>0 and EventID<100] or System[EventID>6000]) and System[Provider[@Name='Service Control Manager' or @Name='EventLog']]]"
        }), found);
    }

    [Theory]
    [InlineData("Service Control Manager", false)]
    [InlineData(" service control manager ", true)]
    public void AFilterCannotAskForOtherProvidersThanTheQuery(string filtered, bool accepted) {
        var definition = new EventQueryDefinition {
            ProviderNames = new[] { accepted ? "Service Control Manager" : "EventLog" },
            Filter = new EventFilter { ProviderNames = new[] { filtered }, EventIds = new[] { 7040 } }
        };

        Exception? exception = Record.Exception(() => EventQueryPlanner.CreateBatch(definition));

        if (accepted) {
            Assert.Null(exception);
        } else {
            Assert.Contains("Filter.ProviderNames", Assert.IsType<ArgumentException>(exception).Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void BuildsOfflineFileBatchWithSharedOptions() {
        string path = Path.GetTempFileName();
        try {
            EventLogBatchQuery batch = EventQueryPlanner.CreateBatch(
                new EventQueryDefinition {
                    Paths = new[] { path },
                    Filter = new EventFilter {
                        EventIds = new[] { 1000, 1001 }
                    },
                    Options = new EventLogQueryOptions {
                        Oldest = true,
                        ReadMode = EventReadMode.Metadata,
                        MaxEvents = 25,
                        MaxConcurrency = 3
                    }
                });

            EventLogStructuredQuery query = Assert.Single(batch.StructuredQueries);
            Assert.True(query.Oldest);
            Assert.Equal(EventReadMode.Metadata, query.ReadMode);
            Assert.Equal(25, batch.MaxEvents);
            Assert.Equal(3, batch.MaxConcurrency);
            Assert.Equal(EventLogQuerySourceKind.File, query.SourceKind);
            Assert.Contains("EventID=1000", query.QueryXml, StringComparison.Ordinal);
        } finally {
            File.Delete(path);
        }
    }

    [Fact]
    public void ExpandsDirectoryToEvtxFilesOnly() {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "EventViewerX-QueryPlanner-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try {
            string first = Path.Combine(directory, "one.evtx");
            string second = Path.Combine(directory, "two.evtx");
            File.WriteAllText(first, string.Empty);
            File.WriteAllText(second, string.Empty);
            File.WriteAllText(Path.Combine(directory, "ignore.txt"), string.Empty);

            EventLogBatchQuery batch = EventQueryPlanner.CreateBatch(
                new EventQueryDefinition {
                    Paths = new[] { directory }
                });

            Assert.Equal(2, batch.StructuredQueries.Count);
            Assert.All(
                batch.StructuredQueries,
                query => Assert.Equal(EventLogQuerySourceKind.File, query.SourceKind));
            Assert.Contains(batch.StructuredQueries, query =>
                query.QueryXml.Contains("one.evtx", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(batch.StructuredQueries, query =>
                query.QueryXml.Contains("two.evtx", StringComparison.OrdinalIgnoreCase));
        } finally {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ExpandsFileNameWildcardAfterCanonicalizingItsDirectory() {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "EventViewerX-QueryPlanner-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try {
            File.WriteAllText(Path.Combine(directory, "one.evtx"), string.Empty);
            File.WriteAllText(Path.Combine(directory, "two.evtx"), string.Empty);
            File.WriteAllText(Path.Combine(directory, "ignore.txt"), string.Empty);

            EventLogBatchQuery batch = EventQueryPlanner.CreateBatch(
                new EventQueryDefinition {
                    Paths = new[] { Path.Combine(directory, "*.evtx") }
                });

            Assert.Equal(2, batch.StructuredQueries.Count);
        } finally {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ExpandsWildcardDirectorySegmentsBeforeCanonicalizingMatches() {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "EventViewerX-QueryPlanner-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try {
            string first = Directory.CreateDirectory(
                Path.Combine(directory, "Archive-One")).FullName;
            string second = Directory.CreateDirectory(
                Path.Combine(directory, "Archive-Two")).FullName;
            string ignored = Directory.CreateDirectory(
                Path.Combine(directory, "Current")).FullName;
            File.WriteAllText(Path.Combine(first, "one.evtx"), string.Empty);
            File.WriteAllText(Path.Combine(second, "two.evtx"), string.Empty);
            File.WriteAllText(Path.Combine(ignored, "ignored.evtx"), string.Empty);

            EventLogBatchQuery batch = EventQueryPlanner.CreateBatch(
                new EventQueryDefinition {
                    Paths = new[] { Path.Combine(directory, "Archive-*", "*.evtx") }
                });

            Assert.Equal(2, batch.StructuredQueries.Count);
        } finally {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void RejectsWildcardUncShareBeforeCanonicalizingItsRoot() {
        var exception = Assert.Throws<ArgumentException>(() =>
            EventQueryPlanner.CreateBatch(
                new EventQueryDefinition {
                    Paths = new[] { @"\\server\Archive-*\*.evtx" }
                }));

        Assert.Contains("UNC share name", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AcceptsWindowsExtendedLengthFilePathWithoutTreatingPrefixAsWildcard() {
        string path = Path.GetTempFileName();
        try {
            string extendedPath = @"\\?\" + Path.GetFullPath(path);

            EventLogBatchQuery batch = EventQueryPlanner.CreateBatch(
                new EventQueryDefinition {
                    Paths = new[] { extendedPath }
                });

            EventLogStructuredQuery query = Assert.Single(batch.StructuredQueries);
            Assert.Equal(EventLogQuerySourceKind.File, query.SourceKind);
            Assert.False(FileSystemPathIdentity.ContainsWildcard(extendedPath));
            EventLogStructuredQuerySource source = Assert.Single(query.ResolveSources());
            Assert.Equal(extendedPath, source.Source);
        } finally {
            File.Delete(path);
        }
    }

    [Fact]
    public void ExpandsWildcardAfterWindowsExtendedLengthPrefix() {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "EventViewerX-ExtendedPaths-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try {
            File.WriteAllText(Path.Combine(directory, "one.evtx"), string.Empty);
            File.WriteAllText(Path.Combine(directory, "two.evtx"), string.Empty);
            File.WriteAllText(Path.Combine(directory, "ignore.txt"), string.Empty);
            string extendedPattern = Path.Combine(
                @"\\?\" + Path.GetFullPath(directory),
                "*.evtx");

            EventLogBatchQuery batch = EventQueryPlanner.CreateBatch(
                new EventQueryDefinition {
                    Paths = new[] { extendedPattern }
                });

            Assert.Equal(2, batch.StructuredQueries.Count);
        } finally {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(@"\\?\C:\logs\*.evtx")]
    [InlineData(@"\\?\UNC\server\share\log?.evtx")]
    public void DetectsWildcardsAfterWindowsExtendedLengthPrefix(string path) {
        Assert.True(FileSystemPathIdentity.ContainsWildcard(path));
    }

    [Theory]
    [InlineData(@"\\?\C:\logs\archive.evtx")]
    [InlineData(@"\\?\UNC\server\share\archive.evtx")]
    public void DoesNotTreatWindowsExtendedLengthPrefixAsWildcard(string path) {
        Assert.False(FileSystemPathIdentity.ContainsWildcard(path));
    }

    [Fact]
    public void NormalizesWindowsExtendedLengthDriveAndUncPaths() {
        Assert.Equal(
            @"C:\logs\archive.evtx",
            FileSystemPathIdentity.NormalizeWindowsExtendedLengthPath(
                @"\\?\C:\logs\archive.evtx"));
        Assert.Equal(
            @"\\server\share\archive.evtx",
            FileSystemPathIdentity.NormalizeWindowsExtendedLengthPath(
                @"\\?\UNC\server\share\archive.evtx"));
    }

    [Fact]
    public void ReadsAnEventFileSuppliedWithAnExtendedLengthPath() {
        string fixture = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", "..",
            "Tests", "Logs", "NamedFilterExamples.evtx"));
        string extendedPath = @"\\?\" + fixture;

        EventLogBatchQuery batch = EventQueryPlanner.CreateBatch(
            new EventQueryDefinition {
                Paths = new[] { extendedPath },
                Options = new EventLogQueryOptions {
                    MaxEvents = 1,
                    ReadMode = EventReadMode.Metadata
                }
            });
        EventObject item = Assert.Single(EventLogBatchEngine.Read(batch));

        Assert.Equal(extendedPath, item.GatheredFrom);
    }

    [Fact]
    public void ReadsAnEventFileBeyondMaxPathThroughItsExtendedLengthPath() {
        string fixture = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", "..",
            "Tests", "Logs", "NamedFilterExamples.evtx"));
        string ordinaryRoot = Path.Combine(
            Path.GetTempPath(),
            "EventViewerX-LongPath-" + Guid.NewGuid().ToString("N"));
        string extendedRoot = @"\\?\" + ordinaryRoot;
        string extendedDirectory = extendedRoot;
        while (extendedDirectory.Length < 280) {
            extendedDirectory = Path.Combine(
                extendedDirectory,
                "segment-0123456789abcdef");
        }
        string extendedPath = Path.Combine(
            extendedDirectory,
            "archive.evtx");

        try {
            Directory.CreateDirectory(extendedDirectory);
            File.Copy(fixture, extendedPath);
            Assert.True(extendedPath.Length > 260);

            EventObject direct = Assert.Single(EventLogEngine.ReadFile(
                new EventLogFileQuery(extendedPath) {
                    MaxEvents = 1,
                    ReadMode = EventReadMode.Metadata
                }));
            Assert.Equal(extendedPath, direct.GatheredFrom);

            EventLogBatchQuery batch = EventQueryPlanner.CreateBatch(
                new EventQueryDefinition {
                    Paths = new[] { extendedPath },
                    Options = new EventLogQueryOptions {
                        MaxEvents = 1,
                        ReadMode = EventReadMode.Metadata
                    }
                });
            EventObject planned = Assert.Single(
                EventLogBatchEngine.Read(batch));
            Assert.Equal(extendedPath, planned.GatheredFrom);
        } finally {
            if (Directory.Exists(extendedRoot)) {
                Directory.Delete(extendedRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void RejectsBookmarkFanOut() {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "EventViewerX-QueryPlanner-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try {
            File.WriteAllText(Path.Combine(directory, "one.evtx"), string.Empty);
            File.WriteAllText(Path.Combine(directory, "two.evtx"), string.Empty);

            var definition = new EventQueryDefinition {
                Paths = new[] { directory },
                Options = new EventLogQueryOptions {
                    BookmarkXml = "<BookmarkList />"
                }
            };

            ArgumentException exception = Assert.Throws<ArgumentException>(
                () => EventQueryPlanner.CreateBatch(definition));
            Assert.Contains("exactly one native query source", exception.Message, StringComparison.Ordinal);
        } finally {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void RejectsRemoteMachineForFileQueryXml() {
        var definition = new EventQueryDefinition {
            QueryXml =
                "<QueryList><Query Id=\"0\" Path=\"file:///C:/events.evtx\"><Select Path=\"file:///C:/events.evtx\">*</Select></Query></QueryList>",
            MachineNames = new[] { "remote.contoso.test" }
        };

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => EventQueryPlanner.CreateBatch(definition));

        Assert.Contains(
            "cannot be combined with MachineNames",
            exception.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void AllowsImplicitLocalNullTargetForFileQueryXml() {
        EventLogBatchQuery batch = EventQueryPlanner.CreateBatch(
            new EventQueryDefinition {
                QueryXml =
                    "<QueryList><Query Id=\"0\" Path=\"file:///C:/events.evtx\"><Select Path=\"file:///C:/events.evtx\">*</Select></Query></QueryList>",
                MachineNames = new string?[] { null }
            });

        EventLogStructuredQuery query =
            Assert.Single(batch.StructuredQueries);
        Assert.Null(query.MachineName);
        Assert.Equal(EventLogQuerySourceKind.File, query.SourceKind);
    }

    [Fact]
    public void RejectsRemoteMachineForMixedChannelAndFileQueryXmlEvenWhenContinuingOnError() {
        var definition = new EventQueryDefinition {
            QueryXml =
                "<QueryList>" +
                "<Query Id=\"0\" Path=\"System\"><Select Path=\"System\">*</Select></Query>" +
                "<Query Id=\"1\" Path=\"file:///C:/events.evtx\"><Select Path=\"file:///C:/events.evtx\">*</Select></Query>" +
                "</QueryList>",
            MachineNames = new[] { "remote.contoso.test" },
            Options = new EventLogQueryOptions {
                ContinueOnError = true
            }
        };

        Assert.Throws<ArgumentException>(
            () => EventQueryPlanner.CreateBatch(definition));
    }

    [Fact]
    public void RejectsCredentialForFileQueryXml() {
        var definition = new EventQueryDefinition {
            QueryXml =
                "<QueryList><Query Id=\"0\" Path=\"file:///C:/events.evtx\"><Select Path=\"file:///C:/events.evtx\">*</Select></Query></QueryList>",
            Options = new EventLogQueryOptions {
                Credential = new System.Net.NetworkCredential(
                    "reader",
                    "password")
            }
        };

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => EventQueryPlanner.CreateBatch(definition));

        Assert.Contains(
            "every query target is a remote computer",
            exception.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void AllowsCredentialForRemoteChannelQueryXml() {
        var credential = new System.Net.NetworkCredential(
            "reader",
            "password");
        EventLogBatchQuery batch = EventQueryPlanner.CreateBatch(
            new EventQueryDefinition {
                QueryXml =
                    "<QueryList><Query Id=\"0\" Path=\"System\"><Select Path=\"System\">*</Select></Query></QueryList>",
                MachineNames = new[] { "remote.contoso.test" },
                Options = new EventLogQueryOptions {
                    Credential = credential
                }
            });

        EventLogStructuredQuery query =
            Assert.Single(batch.StructuredQueries);
        Assert.Equal("remote.contoso.test", query.MachineName);
        Assert.Equal("reader", query.Credential!.UserName);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnUnreachableComputerDoesNotHideTheOthers(bool byProvider) {
        if (!OperatingSystem.IsWindows()) return;
        var failures = new List<EventLogQueryFailure>();
        EventLogBatchQuery batch = EventQueryPlanner.CreateBatch(UnreachableDefinition(byProvider, failures, "evx-unreachable.invalid", null));

        Assert.True(batch.ChannelQueries.Count + batch.StructuredQueries.Count > 0);
        Assert.Equal("evx-unreachable.invalid", Assert.Single(failures).MachineName);
    }

    [Theory]
    [InlineData(false, "buffer")]
    [InlineData(true, "buffer")]
    [InlineData(false, "period")]
    [InlineData(true, "period")]
    [InlineData(false, "authentication")]
    public void AWrongOptionIsAnErrorAlsoWhenOthersContinue(bool byProvider, string wrong) {
        if (!OperatingSystem.IsWindows()) return;
        var failures = new List<EventLogQueryFailure>();
        EventQueryDefinition definition = UnreachableDefinition(byProvider, failures, wrong == "authentication" ? "evx-unreachable.invalid" : null);
        switch (wrong) {
            case "buffer": definition.Options.BufferCapacity = 0; break;
            case "period": definition.Filter = new EventFilter { StartTime = DateTime.UtcNow, EndTime = DateTime.UtcNow.AddDays(-1) }; break;
            default: definition.Options.Authentication = EventLogAuthentication.Kerberos; break;
        }

        Assert.ThrowsAny<ArgumentException>(() => EventQueryPlanner.CreateBatch(definition));
        Assert.Empty(failures);
    }

    [Fact]
    public void ABatchWithAWrongOptionIsAnErrorAlsoWhenOthersContinue() {
        EventLogBatchQuery batch = EventLogBatchQuery.ForChannels(new[] { new EventLogChannelQuery("Application") { BufferCapacity = 0 } });
        batch.ContinueOnError = true;

        Assert.Throws<ArgumentOutOfRangeException>(() => EventLogBatchEngine.Read(batch).Any());
    }

    [Fact]
    public async Task OnlyUnreachableComputersGiveNoEvents() {
        if (!OperatingSystem.IsWindows()) return;
        var failures = new List<EventLogQueryFailure>();
        EventLogBatchQuery batch = EventQueryPlanner.CreateBatch(UnreachableDefinition(false, failures, "evx-unreachable.invalid"));
        int read = 0;
        await foreach (EventObject _ in EventLogBatchEngine.ReadAsync(batch)) { read++; }

        Assert.Empty(EventLogBatchEngine.Read(batch));
        Assert.Equal(0, read);
        Assert.Single(failures);
    }

    private static EventQueryDefinition UnreachableDefinition(bool byProvider, List<EventLogQueryFailure> failures, params string?[] machines) => new() {
        LogNames = byProvider ? null : new[] { "Application" },
        ProviderNames = byProvider ? new[] { "Microsoft-Windows-Kernel-General" } : null,
        MachineNames = machines,
        Options = new EventLogQueryOptions {
            ContinueOnError = true,
            FailureHandler = failures.Add,
            RemoteConnectionTimeoutMilliseconds = 3000,
            MaxEvents = 1
        }
    };
}
