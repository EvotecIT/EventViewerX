using System.Text.Json;
using System.Xml.Linq;
using EventViewerX.Native;
using Xunit;

namespace EventViewerX.Tests;

[Collection("NativeOperationLifetime")]
public sealed class TestEventLogExporter {
    [Fact]
    public void JsonLinesExportIsDeterministicAndMachineReadable() {
        if (!OperatingSystem.IsWindows()) return;
        using var fixture = new ExportFixture();
        var query = fixture.CreateQuery(EventReadMode.Full, maxEvents: 5);
        string firstPath = fixture.GetPath("events-first.jsonl");
        string secondPath = fixture.GetPath("events-second.jsonl");

        EventExportResult first = EventLogExporter.ExportFile(
            query,
            firstPath,
            EventExportFormat.JsonLines);
        EventExportResult second = EventLogExporter.ExportFile(
            query,
            secondPath,
            EventExportFormat.JsonLines);

        Assert.Equal(5, first.EventCount);
        Assert.Equal(first.EventCount, second.EventCount);
        Assert.Equal(first.Bytes, second.Bytes);
        Assert.Equal(first.Sha256, second.Sha256);
        string[] lines = File.ReadAllLines(firstPath);
        Assert.Equal(5, lines.Length);
        foreach (string line in lines) {
            using JsonDocument document = JsonDocument.Parse(line);
            Assert.True(document.RootElement.GetProperty("recordId").GetInt64() > 0);
            Assert.False(string.IsNullOrEmpty(
                document.RootElement.GetProperty("providerName").GetString()));
            Assert.Equal(JsonValueKind.Array,
                document.RootElement.GetProperty("properties").ValueKind);
            Assert.Equal(JsonValueKind.String,
                document.RootElement.GetProperty("messageRenderStatus").ValueKind);
            Assert.Equal(JsonValueKind.String,
                document.RootElement.GetProperty("xml").ValueKind);
        }
    }

    [Fact]
    public void CsvExportUsesStableSchemaAndOneRecordPerRowForMetadata() {
        if (!OperatingSystem.IsWindows()) return;
        using var fixture = new ExportFixture();
        var query = fixture.CreateQuery(EventReadMode.Metadata, maxEvents: 7);
        string outputPath = fixture.GetPath("events.csv");

        EventExportResult result = EventLogExporter.ExportFile(
            query,
            outputPath,
            EventExportFormat.Csv);

        string[] lines = File.ReadAllLines(outputPath);
        Assert.Equal(7, result.EventCount);
        Assert.Equal(8, lines.Length);
        Assert.Equal(
            "TimeCreated,RecordId,Id,ProviderName,MachineName,LogName,Level,LevelDisplayName,Task,TaskDisplayName,Opcode,OpcodeDisplayName,Keywords,KeywordDisplayNames,ProcessId,ThreadId,UserId,MessageCulture,MessageRenderStatus,MessageRenderErrorCode,Message,Properties,Data,Attachments,Xml",
            lines[0]);
        Assert.All(lines.Skip(1), static line => Assert.False(string.IsNullOrWhiteSpace(line)));
    }

    [Fact]
    public void XmlExportProducesOneWellFormedEventElementPerRecord() {
        if (!OperatingSystem.IsWindows()) return;
        using var fixture = new ExportFixture();
        var query = fixture.CreateQuery(EventReadMode.StructuredData, maxEvents: 6);
        string outputPath = fixture.GetPath("events.xml");

        EventExportResult result = EventLogExporter.ExportFile(
            query,
            outputPath,
            EventExportFormat.Xml);

        XDocument document = XDocument.Load(outputPath, LoadOptions.PreserveWhitespace);
        XNamespace eventNamespace = "http://schemas.microsoft.com/win/2004/08/events/event";
        Assert.Equal(6, result.EventCount);
        Assert.Equal(6, document.Root!.Elements(eventNamespace + "Event").Count());
    }

    [Fact]
    public void CancellationPreservesExistingDestinationAndRemovesTemporaryOutput() {
        if (!OperatingSystem.IsWindows()) return;
        using var fixture = new ExportFixture();
        var query = fixture.CreateQuery(EventReadMode.Full);
        string outputPath = fixture.GetPath("existing.jsonl");
        File.WriteAllText(outputPath, "preserve-me");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            EventLogExporter.ExportFile(
                query,
                outputPath,
                EventExportFormat.JsonLines,
                overwrite: true,
                cancellation.Token));

        Assert.Equal("preserve-me", File.ReadAllText(outputPath));
        Assert.Empty(Directory.GetFiles(
            fixture.DirectoryPath,
            ".existing.jsonl.*.tmp"));
    }

    [Fact]
    public void ExportNeverOverwritesItsSourceEventLog() {
        if (!OperatingSystem.IsWindows()) return;
        using var fixture = new ExportFixture();
        var query = fixture.CreateQuery(EventReadMode.Full);

        IOException exception = Assert.Throws<IOException>(() =>
            EventLogExporter.ExportFile(
                query,
                fixture.SourcePath,
                EventExportFormat.JsonLines,
                overwrite: true));

        Assert.Contains("cannot overwrite the source", exception.Message);
    }

    [Theory]
    [InlineData("path")]
    [InlineData("file address")]
    [InlineData("other case")]
    [InlineData("parent folder")]
    public void BatchExportNeverOverwritesAnySourceEventLog(string spelling) {
        using var fixture = new ExportFixture();
        string path = fixture.GetPath("source.evtx");
        File.Copy(fixture.SourcePath, path);
        string source = spelling switch {
            "file address" => new Uri(path).AbsoluteUri,
            "other case" => path.ToUpperInvariant(),
            "parent folder" => Path.Combine(fixture.DirectoryPath, "..",
                Path.GetFileName(fixture.DirectoryPath), "source.evtx"),
            _ => path
        };
        EventLogBatchQuery batch =
            EventLogBatchQuery.ForFiles(new[] {
                new EventLogFileQuery(source) { ReadMode = EventReadMode.Metadata }
            });

        IOException exception = Assert.Throws<IOException>(() =>
            EventLogExporter.ExportBatch(
                batch,
                path,
                EventExportFormat.JsonLines,
                overwrite: true));

        Assert.Contains(
            "cannot overwrite a source",
            exception.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.Equal(File.ReadAllBytes(fixture.SourcePath), File.ReadAllBytes(path));
    }

    [Fact]
    public void StructuredExportNeverOverwritesAnySourceEventLog() {
        using var fixture = new ExportFixture();
        string queryXml = EventFilterCompiler.BuildFileQueryXml(
            new[] { fixture.SourcePath },
            new EventFilter());
        var query = new EventLogStructuredQuery(queryXml) {
            SourceKind = EventLogQuerySourceKind.File
        };

        IOException exception = Assert.Throws<IOException>(() =>
            EventLogExporter.ExportStructured(
                query,
                fixture.SourcePath,
                EventExportFormat.Xml,
                overwrite: true));

        Assert.Contains(
            "cannot overwrite a source",
            exception.Message,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CancellationAfterWritingDoesNotPromoteTemporaryOutput() {
        using var fixture = new ExportFixture();
        string outputPath = fixture.GetPath("existing.csv");
        File.WriteAllText(outputPath, "preserve-me");
        using var cancellation = new CancellationTokenSource();

        Assert.Throws<OperationCanceledException>(() =>
            EventLogExporter.ExportCore(
                outputPath,
                EventExportFormat.Csv,
                overwrite: true,
                computeSha256: true,
                cancellation.Token,
                stream => {
                    stream.WriteByte(1);
                    cancellation.Cancel();
                    return 1;
                }));

        Assert.Equal("preserve-me", File.ReadAllText(outputPath));
        Assert.Empty(Directory.GetFiles(
            fixture.DirectoryPath,
            ".existing.csv.*.tmp"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    [InlineData(2_500_000)]
    public void TheHashIsThatOfTheWrittenFile(int length) {
        using var fixture = new ExportFixture();
        string outputPath = fixture.GetPath("hashed.xml");
        var content = new byte[length];
        new Random(1).NextBytes(content);

        EventExportResult result = EventLogExporter.ExportCore(
            outputPath, EventExportFormat.Xml, overwrite: false, computeSha256: true, CancellationToken.None, stream => {
                for (int offset = 0; offset < length; offset += 777) {
                    stream.Write(content, offset, Math.Min(777, length - offset));
                }
                return 1;
            });

        Assert.Equal(content, File.ReadAllBytes(outputPath));
        Assert.Equal(length, result.Bytes);
        Assert.Equal(EventLogExporter.ComputeSha256(outputPath, CancellationToken.None), result.Sha256);
    }

    [Fact]
    public void TemporaryCleanupDoesNotReplaceTheExportFailure() {
        using var fixture = new ExportFixture();
        string temporaryPath =
            fixture.GetPath("cleanup.tmp");
        File.WriteAllText(
            temporaryPath,
            "partial");

        EventLogExporter.DeleteTemporaryFile(
            temporaryPath,
            static _ => throw new IOException(
                "cleanup failed"));

        Assert.True(File.Exists(temporaryPath));
    }

    [Fact]
    public void NativeExportCancellationDefersCleanupUntilTheWorkerStops() {
        using var fixture = new ExportFixture();
        string outputPath = fixture.GetPath("existing.evtx");
        File.WriteAllText(outputPath, "preserve-me");
        using var cancellation = new CancellationTokenSource();
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        string stagedDirectory = string.Empty;

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        Assert.Throws<OperationCanceledException>(() =>
            EventLogExporter.ExportEvtxCore(
                outputPath,
                overwrite: true,
                computeSha256: false,
                cancellation.Token,
                temporaryPath => {
                    stagedDirectory = Path.GetDirectoryName(temporaryPath)!;
                    using var stream = new FileStream(
                        temporaryPath,
                        FileMode.CreateNew,
                        FileAccess.Write,
                        FileShare.None);
                    stream.WriteByte(1);
                    started.Set();
                    cancellation.Cancel();
                    release.Wait();
                }));

        Assert.True(started.IsSet);
        Assert.True(
            stopwatch.Elapsed < TimeSpan.FromSeconds(5),
            $"Cancellation took {stopwatch.Elapsed.TotalMilliseconds:F0} ms.");
        Assert.Equal("preserve-me", File.ReadAllText(outputPath));
        Assert.True(Directory.Exists(stagedDirectory));

        release.Set();
        Assert.True(
            SpinWait.SpinUntil(
                () => !Directory.Exists(stagedDirectory),
                TimeSpan.FromSeconds(5)),
            "The canceled native export did not remove its staged log and resources after the worker stopped.");
    }

    [Fact]
    public void FinalHashPassHonorsCancellation() {
        using var fixture = new ExportFixture();
        string path = fixture.GetPath("hash.bin");
        File.WriteAllBytes(path, new byte[1024]);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            EventLogExporter.ComputeSha256(
                path,
                cancellation.Token));
    }

    [Fact]
    public void PromotionWithoutOverwritePreservesAConcurrentDestination() {
        using var fixture = new ExportFixture();
        string temporaryPath = fixture.GetPath("events.tmp");
        string destinationPath = fixture.GetPath("events.jsonl");
        File.WriteAllText(temporaryPath, "new-output");
        File.WriteAllText(destinationPath, "concurrent-output");

        Assert.Throws<IOException>(() =>
            EventLogExporter.PromoteTemporaryFile(
                temporaryPath,
                destinationPath,
                overwrite: false));

        Assert.Equal("concurrent-output", File.ReadAllText(destinationPath));
        Assert.Equal("new-output", File.ReadAllText(temporaryPath));
    }

    [Fact]
    public void ExportCanSkipTheFinalHashPass() {
        if (!OperatingSystem.IsWindows()) return;
        using var fixture = new ExportFixture();
        var query = fixture.CreateQuery(EventReadMode.Metadata, maxEvents: 3);
        string outputPath = fixture.GetPath("events-no-hash.jsonl");

        EventExportResult result = EventLogExporter.ExportFile(
            query,
            outputPath,
            EventExportFormat.JsonLines,
            computeSha256: false);

        Assert.Equal(3, result.EventCount);
        Assert.Null(result.Sha256);
        Assert.True(result.Bytes > 0);
        Assert.True(File.Exists(outputPath));
    }

    [Fact]
    public void NativeEvtxExportCanBeReopenedWithExactFilteredCount() {
        if (!OperatingSystem.IsWindows()) return;
        using var fixture = new ExportFixture();
        int eventId = EventLogEngine.ReadFile(
                fixture.CreateQuery(
                    EventReadMode.Metadata,
                    maxEvents: 1))
            .Single()
            .Id;
        var query = fixture.CreateQuery(EventReadMode.Metadata);
        query.XPath = $"*[System[EventID={eventId}]]";
        string outputPath = fixture.GetPath("events.evtx");

        EventExportResult result = EventLogExporter.ExportFile(
            query,
            outputPath,
            EventExportFormat.Evtx);
        EventObject[] reopened = EventLogEngine.ReadFile(
                new EventLogFileQuery(outputPath) {
                    ReadMode = EventReadMode.Metadata
                })
            .ToArray();

        Assert.Equal(EventExportFormat.Evtx, result.Format);
        Assert.Equal(result.EventCount, reopened.Length);
        Assert.NotEmpty(reopened);
        Assert.All(reopened, item => Assert.Equal(eventId, item.Id));
    }

    [Fact]
    public void NativeMetadataAndExportAcceptExtendedSourcesBeyondMaxPath() {
        if (!OperatingSystem.IsWindows()) return;
        using var fixture = new ExportFixture();
        string ordinaryRoot = Path.Combine(
            Path.GetTempPath(),
            "EventViewerX-NativeExport-" + Guid.NewGuid().ToString("N"));
        string extendedRoot = @"\\?\" + ordinaryRoot;
        string extendedDirectory = extendedRoot;
        while (extendedDirectory.Length < 280) {
            extendedDirectory = Path.Combine(
                extendedDirectory,
                "segment-0123456789abcdef");
        }
        string sourcePath = Path.Combine(
            extendedDirectory,
            "source.evtx");
        try {
            Directory.CreateDirectory(extendedDirectory);
            File.Copy(fixture.SourcePath, sourcePath);
            EventLogFileInformation information =
                WindowsEventArchive.GetFileInformation(sourcePath);
            string outputPath = fixture.GetPath("long-source.evtx");

            EventExportResult result = EventLogExporter.ExportFile(
                new EventLogFileQuery(sourcePath) {
                    Oldest = true,
                    ReadMode = EventReadMode.Metadata
                },
                outputPath,
                EventExportFormat.Evtx);
            EventObject[] reopened = EventLogEngine.ReadFile(
                    new EventLogFileQuery(outputPath) {
                        ReadMode = EventReadMode.Metadata
                    })
                .ToArray();

            Assert.True(information.RecordCount > 0);
            Assert.Equal(information.RecordCount, result.EventCount);
            Assert.Equal(result.EventCount, reopened.LongLength);
        } finally {
            if (Directory.Exists(extendedRoot)) {
                Directory.Delete(extendedRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void StructuredQueryExportsProjectedAndNativeFormats() {
        if (!OperatingSystem.IsWindows()) return;
        using var fixture = new ExportFixture();
        int eventId = EventLogEngine.ReadFile(
                fixture.CreateQuery(
                    EventReadMode.Metadata,
                    maxEvents: 1))
            .Single()
            .Id;
        string queryXml = EventFilterCompiler.BuildFileQueryXml(
            new[] { fixture.SourcePath },
            new EventFilter {
                EventIds = new[] { eventId }
            });
        var projectedQuery =
            new EventLogStructuredQuery(queryXml) {
                SourceKind = EventLogQuerySourceKind.File,
                Oldest = true,
                ReadMode = EventReadMode.Metadata,
                MaxEvents = 3
            };

        EventExportResult json = EventLogExporter.ExportStructured(
            projectedQuery,
            fixture.GetPath("structured.jsonl"),
            EventExportFormat.JsonLines);
        var nativeQuery =
            new EventLogStructuredQuery(queryXml) {
                SourceKind = EventLogQuerySourceKind.File,
                Oldest = true
            };
        string evtxPath = fixture.GetPath("structured.evtx");
        EventExportResult evtx = EventLogExporter.ExportStructured(
            nativeQuery,
            evtxPath,
            EventExportFormat.Evtx);
        EventObject[] reopened = EventLogEngine.ReadFile(
            new EventLogFileQuery(evtxPath) {
                ReadMode = EventReadMode.Metadata
            }).ToArray();

        Assert.Equal(3, json.EventCount);
        Assert.Equal(evtx.EventCount, reopened.LongLength);
        Assert.NotEmpty(reopened);
        Assert.All(
            reopened,
            item => Assert.Equal(eventId, item.Id));
    }

    [Fact]
    public void StructuredNativeExportResolvesFileUriToLocalPath() {
        using var fixture = new ExportFixture();
        string queryXml = EventFilterCompiler.BuildFileQueryXml(
            new[] { fixture.SourcePath },
            new EventFilter());

        string source =
            WindowsEventArchive
                .ResolveSingleStructuredFileSource(
                    queryXml);

        Assert.Equal(
            Path.GetFullPath(fixture.SourcePath),
            source,
            ignoreCase: true);
        Assert.DoesNotContain(
            "file://",
            source,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void StructuredNativeExportUsesQueryPathWhenSelectorOmitsPath() {
        using var fixture = new ExportFixture();
        string sourceUri =
            "file://" +
            Path.GetFullPath(fixture.SourcePath);
        string queryXml =
            "<QueryList>" +
            $"<Query Id=\"0\" Path=\"{sourceUri}\">" +
            "<Select>*</Select>" +
            "</Query>" +
            "</QueryList>";

        string source =
            WindowsEventArchive
                .ResolveSingleStructuredFileSource(
                    queryXml);

        Assert.Equal(
            Path.GetFullPath(fixture.SourcePath),
            source,
            ignoreCase: true);
    }

    [Fact]
    public void StructuredChannelExportIgnoresFileUriTextInsideXPathValues() {
        if (!OperatingSystem.IsWindows()) {
            return;
        }
        using var fixture = new ExportFixture();
        EventObject current = EventLogEngine.ReadChannel(
            new EventLogChannelQuery("System") {
                ReadMode = EventReadMode.Metadata,
                MaxEvents = 1
            }).Single();
        string queryXml =
            "<QueryList>" +
            "<Query Id=\"0\" Path=\"System\">" +
            "<Select Path=\"System\">" +
            $"*[System[EventRecordID={current.RecordId!.Value}] or " +
            "EventData[Data='file://server/share/item']]" +
            "</Select></Query>" +
            "</QueryList>";
        var query =
            new EventLogStructuredQuery(queryXml) {
                SourceKind = EventLogQuerySourceKind.Auto,
                Oldest = true
            };
        string outputPath =
            fixture.GetPath("channel-file-text.evtx");

        Assert.Equal(
            new[] { EventLogQuerySourceKind.Channel },
            query.ResolveSourceKinds());
        EventExportResult result =
            EventLogExporter.ExportStructured(
                query,
                outputPath,
                EventExportFormat.Evtx);
        EventObject[] reopened = EventLogEngine.ReadFile(
            new EventLogFileQuery(outputPath) {
                ReadMode = EventReadMode.Metadata
            }).ToArray();

        Assert.Equal(1, result.EventCount);
        Assert.Single(reopened);
        Assert.Equal(
            current.RecordId,
            reopened[0].RecordId);
    }

    [Fact]
    public void BatchExportStreamsOneGloballyOrderedOutput() {
        if (!OperatingSystem.IsWindows()) return;
        using var fixture = new ExportFixture();
        long[] recordIds = EventLogEngine.ReadFile(
                fixture.CreateQuery(
                    EventReadMode.Metadata,
                    maxEvents: 100))
            .Select(static item => item.RecordId)
            .Where(static value => value.HasValue)
            .Select(static value => value!.Value)
            .Distinct()
            .Take(2)
            .ToArray();
        Assert.Equal(2, recordIds.Length);
        EventLogFileQuery[] sources = recordIds
            .Select(recordId => new EventLogFileQuery(
                fixture.SourcePath) {
                XPath = $"*[System[EventRecordID={recordId}]]",
                Oldest = true,
                ReadMode = EventReadMode.Metadata
            })
            .ToArray();
        EventLogBatchQuery batch =
            EventLogBatchQuery.ForFiles(sources);
        batch.MaxEvents = 10;
        string outputPath = fixture.GetPath("batch.jsonl");

        EventExportResult result = EventLogExporter.ExportBatch(
            batch,
            outputPath,
            EventExportFormat.JsonLines);

        JsonElement[] records = File.ReadLines(outputPath)
            .Select(line => JsonDocument.Parse(line).RootElement.Clone())
            .ToArray();
        Assert.Equal(result.EventCount, records.LongLength);
        Assert.NotEmpty(records);
        Assert.True(records
            .Select(static record =>
                record.GetProperty("timeCreated").GetDateTime())
            .SequenceEqual(records
                .Select(static record =>
                    record.GetProperty("timeCreated").GetDateTime())
                .OrderBy(static time => time)));
        Assert.All(records, record =>
            Assert.Contains(
                record.GetProperty("recordId").GetInt64(),
                recordIds));
    }

    [Fact]
    public void XmlBatchCopyPreservesTheCallerConcurrencyLimit() {
        using var fixture = new ExportFixture();
        EventLogBatchQuery batch =
            EventLogBatchQuery.ForFiles(new[] {
                fixture.CreateQuery(
                    EventReadMode.Metadata)
            });
        batch.MaxConcurrency = 1;

        EventLogBatchQuery copy =
            EventLogExporter.CopyAsXml(batch);

        Assert.Equal(1, copy.MaxConcurrency);
        Assert.Equal(
            EventReadMode.RawXml,
            Assert.Single(copy.FileQueries).ReadMode);
    }

    [Fact]
    public void BatchExportRejectsAFalseNativeEvtxMerge() {
        using var fixture = new ExportFixture();
        EventLogBatchQuery batch =
            EventLogBatchQuery.ForFiles(new[] {
                fixture.CreateQuery(EventReadMode.Metadata)
            });

        Assert.Throws<NotSupportedException>(() =>
            EventLogExporter.ExportBatch(
                batch,
                fixture.GetPath("batch.evtx"),
                EventExportFormat.Evtx));
    }

    [Theory]
    [InlineData(EventExportFormat.Xml)]
    [InlineData(EventExportFormat.JsonLines)]
    public void ChannelExportWritesOnlyTheEventsThatAManagedFilterSelects(EventExportFormat format) {
        using var fixture = new ExportFixture();
        EventLogChannelQuery query = ManagedQuery(out long expected);
        string output = fixture.GetPath("filtered");

        EventExportResult result = EventLogExporter.ExportChannel(query, output, format);

        Assert.Equal(1, result.EventCount);
        Assert.Contains(expected.ToString(System.Globalization.CultureInfo.InvariantCulture), File.ReadAllText(output), StringComparison.Ordinal);
    }

    [Fact]
    public void EvtxExportRefusesAFilterThatWindowsCannotApply() {
        using var fixture = new ExportFixture();
        string output = fixture.GetPath("filtered.evtx");
        var structured = EventLogStructuredQuery.ForChannels(new[] { "System" }, "*");
        structured.ManagedEndTimeUtc = DateTime.UtcNow;

        foreach (Action export in new Action[] {
                     () => EventLogExporter.ExportChannel(ManagedQuery(out _), output, EventExportFormat.Evtx),
                     () => EventLogExporter.ExportStructured(structured, output, EventExportFormat.Evtx)
                 }) {
            Assert.Contains("JSON Lines", Assert.Throws<NotSupportedException>(export).Message, StringComparison.Ordinal);
        }
        Assert.Throws<ArgumentException>(() => EventLogExporter.ExportChannel(
            new EventLogChannelQuery("ForwardedEvents") { XPath = "*[System[EventID=1]]" }, output, EventExportFormat.Evtx));
        Assert.False(File.Exists(output));
    }

    /// <summary>Selects the second newest event of three, the way a filter on ForwardedEvents does.</summary>
    private static EventLogChannelQuery ManagedQuery(out long recordId) {
        long selected = EventLogEngine.ReadChannel(new EventLogChannelQuery("System") { MaxEvents = 2 }).Last().RecordId!.Value;
        recordId = selected;
        return new EventLogChannelQuery("System") {
            ManagedPredicate = item => item.RecordId == selected,
            ManagedMaxEventsScanned = 1000
        };
    }

    [Fact]
    public void NativeEvtxExportRejectsRemoteDestinationSemanticsUpFront() {
        var channel = new EventLogChannelQuery("System") {
            MachineName = "remote.example.test"
        };
        string output = Path.Combine(
            Path.GetTempPath(),
            $"remote-{Guid.NewGuid():N}.evtx");

        NotSupportedException exception = Assert.Throws<NotSupportedException>(
            () => EventLogExporter.ExportChannel(
                channel,
                output,
                EventExportFormat.Evtx));

        Assert.Contains(
            "Run the EVTX export on the source computer",
            exception.Message,
            StringComparison.Ordinal);
        Assert.False(File.Exists(output));
    }

    private sealed class ExportFixture : IDisposable {
        internal ExportFixture() {
            DirectoryPath = Path.Combine(
                Path.GetTempPath(),
                $"EventViewerX-Export-{Guid.NewGuid():N}");
            Directory.CreateDirectory(DirectoryPath);
            string relativePath = Path.Combine(
                "..",
                "..",
                "..",
                "..",
                "..",
                "Tests",
                "Logs",
                "NamedFilterExamples.evtx");
            SourcePath = Path.GetFullPath(relativePath);
        }

        internal string DirectoryPath { get; }
        internal string SourcePath { get; }

        internal EventLogFileQuery CreateQuery(
            EventReadMode readMode,
            int maxEvents = 0) {

            return new EventLogFileQuery(SourcePath) {
                Oldest = true,
                ReadMode = readMode,
                MaxEvents = maxEvents
            };
        }

        internal string GetPath(string fileName) {
            return Path.Combine(DirectoryPath, fileName);
        }

        public void Dispose() {
            if (Directory.Exists(DirectoryPath)) {
                Directory.Delete(DirectoryPath, recursive: true);
            }
        }
    }

    [Fact]
    public void ABatchWhereEveryLogFailsKeepsTheFileThatIsThere() {
        if (!OperatingSystem.IsWindows()) return;
        string directory = Directory.CreateTempSubdirectory("evx-export-").FullName;
        try {
            string destination = Path.Combine(directory, "events.csv");
            File.WriteAllText(destination, "earlier export");
            int failures = 0;
            EventLogBatchQuery query = EventLogBatchQuery.ForFiles(new[] {
                new EventLogFileQuery(Path.Combine(directory, "first.evtx")),
                new EventLogFileQuery(Path.Combine(directory, "second.evtx"))
            });
            query.ContinueOnError = true;
            query.FailureHandler = _ => failures++;

            Assert.Throws<InvalidOperationException>(() =>
                EventLogExporter.ExportBatch(query, destination, EventExportFormat.Csv, overwrite: true));

            Assert.Equal(2, failures);
            Assert.Equal("earlier export", File.ReadAllText(destination));
        } finally {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("Application", false)]
    [InlineData("EventViewerX-Missing-A", true)]
    public void OneMissingLogDoesNotMakeAnExportWithoutMatchesFail(string otherLog, bool isUnread) {
        if (!OperatingSystem.IsWindows()) return;
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".csv");
        const string nothing = "*[System[EventID=64999]]";
        EventLogBatchQuery query = EventLogBatchQuery.ForStructured(new[] {
            new EventLogStructuredQuery($"<QueryList><Query Id=\"0\"><Select Path=\"{otherLog}\">{nothing}</Select><Select Path=\"EventViewerX-Missing-B\">{nothing}</Select></Query></QueryList>")
        });
        query.ContinueOnError = true;
        try {
            Exception? error = Record.Exception(() => EventLogExporter.ExportBatch(query, path, EventExportFormat.Csv));

            Assert.Equal(isUnread, error is InvalidOperationException);
            Assert.Equal(!isUnread, File.Exists(path));
        } finally {
            File.Delete(path);
        }
    }

    [Fact]
    public void ALogThatOneOfTwoQueriesReadCountsAsRead() {
        if (!OperatingSystem.IsWindows()) return;
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".csv");
        int failures = 0;
        EventLogBatchQuery query = EventLogBatchQuery.ForChannels(new[] {
            new EventLogChannelQuery("System") { XPath = "*[System[(EventID=]]" },
            new EventLogChannelQuery("System") { XPath = "*[System[(EventID=65000)]]" }
        });
        query.ContinueOnError = true;
        query.FailureHandler = _ => failures++;
        try {
            Assert.Equal(0, EventLogExporter.ExportBatch(query, path, EventExportFormat.Csv).EventCount);
            Assert.Equal(1, failures);
        } finally {
            File.Delete(path);
        }
    }

    [Fact]
    public void ATolerantQueryWithItsOwnHandlerThatReadsNothingKeepsTheFileThatIsThere() {
        if (!OperatingSystem.IsWindows()) return;
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".csv");
        File.WriteAllText(path, "earlier export");
        var failures = new List<EventLogQueryFailure>();
        EventLogBatchQuery query = EventLogBatchQuery.ForStructured(new[] {
            new EventLogStructuredQuery("<QueryList><Query Id=\"0\"><Select Path=\"EventViewerX-Missing-A\">*</Select><Select Path=\"EventViewerX-Missing-B\">*</Select></Query></QueryList>") {
                MachineName = " . ", TolerateQueryErrors = true, FailureHandler = failures.Add
            }
        });
        try {
            Assert.Throws<InvalidOperationException>(() => EventLogExporter.ExportBatch(query, path, EventExportFormat.Csv, overwrite: true));

            Assert.Equal("earlier export", File.ReadAllText(path));
            Assert.Equal(2, failures.Count);
        } finally {
            File.Delete(path);
        }
    }

    [Fact]
    public void BatchWithoutSourcesKeepsTheFileThatIsThere() {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".jsonl");
        File.WriteAllText(path, "earlier export");
        try {
            Assert.Throws<InvalidOperationException>(() =>
                EventLogExporter.ExportBatch(EventLogBatchQuery.CreateEmpty(new EventLogQueryOptions()), path, EventExportFormat.JsonLines, overwrite: true));
            Assert.Equal("earlier export", File.ReadAllText(path));
        } finally {
            File.Delete(path);
        }
    }
}
