using EventViewerX.Reporting;
using EventViewerX.Storage;
using Xunit;

namespace EventViewerX.Tests;

public sealed partial class TestEventStore {
    [Theory]
    [InlineData(EventDetectionRuleKind.Threshold)]
    [InlineData(EventDetectionRuleKind.DistinctValue)]
    [InlineData(EventDetectionRuleKind.Temporal)]
    [InlineData(EventDetectionRuleKind.OrderedTemporal)]
    public async Task HistoricalReplayPreservesGroupsConsumedBeforeTheRequestedWindow(EventDetectionRuleKind kind) {
        string path = CreateStorePath();
        try {
            int[] minutes = { 4, 6, 7, 9, 10, 11 };
            EventObject[] events = minutes.Select((minute, index) => {
                EventObject item = CreateHistoricalEvent(index + 1, minute, "alice");
                item.Data["Value"] = (index % 3).ToString();
                return item;
            }).ToArray();
            var definition = new EventDetectionRuleDefinition {
                RuleId = "EVX-REPLAY-PARITY",
                Title = "Consumed evidence parity",
                Kind = kind,
                EventIds = new[] { 1001 },
                Threshold = 3,
                Window = TimeSpan.FromMinutes(5),
                GroupBy = "Account",
                DistinctBy = kind == EventDetectionRuleKind.DistinctValue ? "Value" : null,
                Steps = kind is EventDetectionRuleKind.Temporal or EventDetectionRuleKind.OrderedTemporal
                    ? Enumerable.Range(1, 3).Select(index => new EventDetectionStepDefinition {
                        Name = "Step" + index,
                        EventIds = new[] { 1001 }
                    }).ToArray()
                    : Array.Empty<EventDetectionStepDefinition>()
            };
            EventDetectionPlan plan = EventDetectionPlan.Compile(new[] { new EventDetectionRule(definition) });
            var store = new EventStore(path);
            await store.WriteAsync(EventReportEngine.Create(events.Cast<object>()));
            DateTime start = events[4].TimeCreated;
            EventDetectionExecutionResult continuous = EventDetectionEngine.Evaluate(
                events.Select(static item => EventObservation.Create(item)), plan);
            EventDetectionExecutionResult replay = await store.EvaluateDetectionAsync(
                new EventStoreQuery { StartTime = start, EndTime = events[5].TimeCreated }, plan,
                new EventDetectionEngineOptions(coverage: CompleteReplayCoverage(path)));
            EventDetectionFinding[] expected = continuous.Findings.Where(finding =>
                finding.Status == EventDetectionFindingStatus.Matched && finding.EndTimeUtc >= start).ToArray();

            Assert.Single(expected);
            Assert.True(replay.IsComplete);
            EventDetectionFinding actual = Assert.Single(replay.Findings);
            Assert.Equal(expected[0].EvidenceIdentities, actual.EvidenceIdentities);
            Assert.Equal(expected[0].StartTimeUtc, actual.StartTimeUtc);
            Assert.Equal(expected[0].EndTimeUtc, actual.EndTimeUtc);
            Assert.Equal(2, replay.Observations.Count);
        } finally {
            DeleteStore(path);
        }
    }

    [Fact]
    public async Task HistoricalReplayReportsAnObservationBoundInsteadOfClaimingAnEmptyWindowIsComplete() {
        string path = CreateStorePath();
        try {
            var store = new EventStore(path);
            EventObject[] events = Enumerable.Range(0, 30)
                .Select(minute => CreateHistoricalEvent(minute + 1, minute, "alice")).ToArray();
            await store.WriteAsync(EventReportEngine.Create(events.Cast<object>()));
            EventDetectionPlan plan = EventDetectionPlan.Compile(new[] {
                new EventDetectionRule(new EventDetectionRuleDefinition {
                    RuleId = "EVX-REPLAY-BOUND", Title = "Bounded replay",
                    Kind = EventDetectionRuleKind.Threshold, EventIds = new[] { 1001 },
                    Threshold = 3, Window = TimeSpan.FromMinutes(5)
                })
            });
            EventDetectionExecutionResult replay = await store.EvaluateDetectionAsync(
                new EventStoreQuery { StartTime = events[29].TimeCreated }, plan,
                new EventDetectionEngineOptions(maximumObservations: 5, coverage: CompleteReplayCoverage(path)));

            Assert.Empty(replay.Observations);
            Assert.False(replay.IsComplete);
            Assert.Contains(replay.Findings, finding => finding.Status == EventDetectionFindingStatus.Incomplete &&
                finding.CompletenessDiagnostic.Contains("MaximumObservations"));
        } finally {
            DeleteStore(path);
        }
    }

    [Fact]
    public async Task BuiltInRulesReportStoredTypedEventsLikeLiveOnes() {
        EventDetectionFixture[] fixtures = EventDetectionCatalog.GetBuiltInFixtures()
            .Where(static fixture => fixture.Kind is EventDetectionFixtureKind.Positive or EventDetectionFixtureKind.Negative).ToArray();
        foreach (EventDetectionFixture fixture in fixtures) {
            await AssertStoredLikeLive(fixture.Name, fixture.RuleId, fixture.Observations.Select(static observation =>
                (EventTypeCatalog.CreateEventRule(observation.SourceEvent, new[] { Enum.TryParse(observation.TypeName, out EventType type) ? type : default })
                    ?? (object)observation.SourceEvent)).ToArray());
        }
    }

    [Theory]
    [InlineData("EVX-AUTH-0002")]
    [InlineData("EVX-AUTH-0011")]
    public async Task FailedSignInsWithoutAnAddressAreStoredWithTheirWorkstation(string ruleId) {
        object[] failures = Enumerable.Range(0, 12).Select(index => {
            return (object)EventTypeCatalog.CreateEventRule(SecurityEvent(index + 1, 4625,
                ("TargetUserName", ruleId == "EVX-AUTH-0011" ? "user" + index : "alex"), ("TargetDomainName", "CONTOSO"),
                ("SubStatus", "0xc000006a"), ("Status", "0xc0000999"), ("WorkstationName", "PC01"), ("IpAddress", "-")),
                new[] { EventType.ADUserLogonFailed })!;
        }).ToArray();

        await AssertStoredLikeLive(ruleId, ruleId, failures);
    }

    [Fact]
    public async Task StatusesReadTheSameLiveAndInTheStore() {
        string path = CreateStorePath();
        try {
            var record = (EventTypeRecord)EventTypeCatalog.CreateEventRule(SecurityEvent(1, 4625,
                ("TargetUserName", "alex"), ("Status", "0xc0000999"), ("SubStatus", "0xc000006a"), ("FailureReason", "%%2305")),
                new[] { EventType.ADUserLogonFailed })!;
            EventReport report = EventReportEngine.Create(new object[] { record });
            var store = new EventStore(path);
            await store.WriteAsync(report);
            EventReportRow stored = Assert.Single((await store.ReadReportAsync(new EventStoreQuery())).Rows);

            foreach (string name in new[] { "Status", "SubStatus", "FailureReason" }) {
                object? live = EventObservation.Create(record.SourceEvent, record).Fields[name];
                Assert.Equal(live, Assert.Single(report.Rows).Values[name]);
                Assert.Equal(live, stored.Values[name]);
            }
            Assert.Equal("0xC0000999", stored.Values["Status"]);

            // What version 5.0.0 wrote for the same event.
            ReplaceStoredText(path, "\"0xC0000999\"", "3221227929");
            ReplaceStoredText(path, "\"AccountExpired\"", "\"AccountRestrictions\"");
            EventReportRow old = Assert.Single((await store.ReadReportAsync(new EventStoreQuery())).Rows);
            Assert.Equal("0xC0000999", old.Values["Status"]);
            Assert.Equal(FailureReason.AccountExpired, old.Values["FailureReason"]);
        } finally {
            DeleteStore(path);
        }
    }

    // Version 5.0.0 kept the calling computer in front of the account, so each computer looked like another account.
    [Fact]
    public void LockoutsStoredByVersion500AreCountedPerAccount() {
        EventObservation[] lockouts = Enumerable.Range(0, 5).Select(static index => {
            EventObject source = SecurityEvent(index + 1, 4740);
            source.Data.Clear();
            return EventObservation.Restore(source, "stored-" + index, nameof(EventType.ADUserLockouts), new Dictionary<string, object?> {
                ["Who"] = @"CONTOSO\DC01$", ["UserAffected"] = $@"PC{index}\alex", ["CallerComputerName"] = string.Empty
            }, source.TimeCreated.ToUniversalTime(), source.TimeCreated.ToUniversalTime());
        }).ToArray();

        EventDetectionFinding finding = Assert.Single(EventDetectionEngine.Evaluate(
            lockouts, EventDetectionPlan.Compile(EventDetectionCatalog.GetBuiltInRules())).Findings);

        Assert.Equal(@"CONTOSO\alex", finding.Entities["ObjectAffected"]);
    }

    [Fact]
    public void AStoredServiceTicketNamesTheAccountLikeTheEvent() {
        EventObject source = SecurityEvent(1, 4769, ("TargetUserName", "alex@CONTOSO.COM"), ("TargetDomainName", "CONTOSO.COM"));
        object? live = EventObservation.Create(source).Fields["ObjectAffected"];
        EventObject stored = SecurityEvent(1, 4769);

        EventObservation restored = EventObservation.Restore(stored, "stored", nameof(EventType.KerberosServiceTicket), new Dictionary<string, object?> {
            ["AccountName"] = "alex@CONTOSO.COM", ["AccountDomain"] = "CONTOSO.COM"
        }, stored.TimeCreated.ToUniversalTime(), stored.TimeCreated.ToUniversalTime());

        Assert.Equal(live, restored.Fields["ObjectAffected"]);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task AnEventStoredUnderSeveralTypesCountsOnce(bool another, int expected) {
        string path = CreateStorePath();
        try {
            EventObject source = SecurityEvent(1, 4624, ("TargetUserName", "alex"), ("LogonType", "3"));
            EventObject second = SecurityEvent(2, 4624, ("TargetUserName", "alex"), ("LogonType", "3"));
            var store = new EventStore(path);
            await store.WriteAsync(EventReportEngine.Create(new object[] { source }));
            await store.WriteAsync(EventReportEngine.Create(new object[] {
                EventTypeCatalog.CreateEventRule(source, new[] { EventType.ADUserLogon })!
            }));
            if (another) {
                await store.WriteAsync(EventReportEngine.Create(new object[] { second }));
            }
            EventDetectionPlan plan = EventDetectionPlan.Compile(new[] {
                new EventDetectionRule(new EventDetectionRuleDefinition {
                    RuleId = "EVX-STORED-TWICE", Title = "Two sign-ins", Kind = EventDetectionRuleKind.Threshold,
                    EventIds = new[] { 4624 }, Threshold = 2, Window = TimeSpan.FromMinutes(30)
                })
            });

            EventDetectionExecutionResult result = await store.EvaluateDetectionAsync(new EventStoreQuery(), plan);

            Assert.Equal(expected, result.Findings.Count(static finding => finding.Status == EventDetectionFindingStatus.Matched));
        } finally {
            DeleteStore(path);
        }
    }

    [Theory]
    [InlineData(EventType.ADUserLogon, 4624, "LogonType", "3")]
    [InlineData(EventType.ADUserLogon, 4624, "ImpersonationLevel", "%%1833")]
    [InlineData(EventType.ADUserLogon, 4624, "ElevatedToken", "%%1842")]
    [InlineData(EventType.ADUserLogonFailed, 4625, "LogonType", "10")]
    [InlineData(EventType.ADUserLogonFailed, 4625, "FailureReason", "%%2305")]
    [InlineData(EventType.ADUserLogonFailed, 4625, "SubStatus", "0xc000006a")]
    [InlineData(EventType.KerberosServiceTicket, 4769, "TicketEncryptionType", "0x17")]
    [InlineData(EventType.KerberosTGTRequest, 4768, "PreAuthType", "2")]
    public async Task StoredTypedEventsKeepTheNumbersOfTheEvent(EventType type, int eventId, string field, string value) {
        string path = CreateStorePath();
        try {
            EventObject source = SecurityEvent(1, eventId, ("TargetUserName", "alex"), ("TargetDomainName", "CONTOSO"),
                ("Status", "0x0"), (field, value));
            var store = new EventStore(path);
            await store.WriteAsync(EventReportEngine.Create(new object[] { EventTypeCatalog.CreateEventRule(source, new[] { type })! }));

            EventObservation stored = Assert.Single((await store.ReadObservationsAsync(new EventStoreQuery())).Observations);

            Assert.Equal(value, stored.Fields["EventData." + field]);
        } finally {
            DeleteStore(path);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RulesFindEveryEventAndColumnOfAStore(bool ownColumn) {
        string path = CreateStorePath();
        try {
            var store = new EventStore(path);
            EventObject source = SecurityEvent(1, 4624, ("Payload", "alert"));
            if (ownColumn) {
                var definition = new EventDefinition {
                    Name = "Tagged", Sources = new[] { new EventDefinitionSource { LogName = "Security", EventIds = new[] { 4624 } } },
                    Fields = new[] { new EventDefinitionField { Name = "AlertTag", Source = EventFieldSource.Data, SourceName = "Payload" } }
                };
                await store.WriteAsync(EventReportEngine.Create(new object[] { source }));
                await store.WriteAsync(EventReportEngine.Create(new object[] {
                    new CustomEventRecord(definition, source, new Dictionary<string, object?> { ["AlertTag"] = "alert" })
                }));
            } else {
                // Two events without a record ID that differ only in their data.
                await store.WriteAsync(EventReportEngine.CreateStored(new[] { "quiet", "alert" }.Select(tag => new EventReportRow {
                    Type = "Generic", TimeCreated = new DateTime(2026, 8, 23, 10, 0, 0, DateTimeKind.Utc), EventId = 4624,
                    Provider = "Microsoft-Windows-Security-Auditing", SourceLog = "Security", ContainerLog = "Security", SourceComputer = "DC1",
                    CollectorComputer = "DC1", Values = new Dictionary<string, object?> { ["AlertTag"] = tag }
                }).ToArray(), new[] { EventReportSectionSchema.CreateGeneric() }));
            }
            EventDetectionPlan plan = EventDetectionPlan.Compile(new[] {
                new EventDetectionRule(new EventDetectionRuleDefinition {
                    RuleId = "EVX-TAG", Title = "Tag", Kind = EventDetectionRuleKind.Stateless, EventIds = new[] { 4624 },
                    Predicate = EventPredicate.Compare("AlertTag", EventPredicateOperator.Equal, "alert")
                })
            });

            EventDetectionExecutionResult result = await store.EvaluateDetectionAsync(new EventStoreQuery(), plan);

            Assert.Single(result.Findings, static finding => finding.Status == EventDetectionFindingStatus.Matched);
        } finally {
            DeleteStore(path);
        }
    }

    [Fact]
    public async Task AnEventWithOtherLineEndsIsTheSameEvent() {
        string path = CreateStorePath();
        try {
            var store = new EventStore(path);
            EventStoreWriteResult[] results = new EventStoreWriteResult[3];
            string[] texts = { "one\ntwo\nthree", "one\r\ntwo\rthree", @"one\rtwo\nthree" };
            for (int index = 0; index < texts.Length; index++) {
                results[index] = await store.WriteAsync(EventReportEngine.Create(new object[] { SecurityEvent(1, 4688, ("CommandLine", texts[index])) }));
            }

            // The last text has backslashes and letters, not line ends.
            Assert.Equal(new[] { 1, 0, 1 }, results.Select(static result => (int)result.Inserted));
        } finally {
            DeleteStore(path);
        }
    }

    private static async Task AssertStoredLikeLive(string name, string ruleId, object[] records) {
        string path = CreateStorePath();
        try {
            EventDetectionPlan plan = EventDetectionPlan.Compile(EventDetectionCatalog.GetBuiltInRules());
            string[] live = Describe(EventDetectionEngine.Evaluate(records.Select(static record => record is EventTypeRecord typed
                ? EventObservation.Create(typed.SourceEvent, typed)
                : EventObservation.Create((EventObject)record)), plan));
            var store = new EventStore(path);
            await store.WriteAsync(EventReportEngine.Create(records));
            string[] stored = Describe(await store.EvaluateDetectionAsync(new EventStoreQuery(), plan));

            Assert.True(live.SequenceEqual(stored), $"{name}: live [{string.Join("; ", live)}], stored [{string.Join("; ", stored)}]");
            if (!name.EndsWith("Negative", StringComparison.Ordinal)) {
                Assert.Contains(live, finding => finding.StartsWith(ruleId, StringComparison.Ordinal));
            }
        } finally {
            DeleteStore(path);
        }

        static string[] Describe(EventDetectionExecutionResult result) => result.Findings
            .Where(static finding => finding.Status == EventDetectionFindingStatus.Matched)
            .Select(static finding => finding.RuleId + " " + finding.EvidenceIdentities.Count + " " +
                string.Join(",", finding.Entities.OrderBy(static item => item.Key, StringComparer.Ordinal).Select(static item => item.Key + "=" + item.Value)))
            .OrderBy(static text => text, StringComparer.Ordinal).ToArray();
    }

    private static void ReplaceStoredText(string path, string current, string old) {
        using var sqlite = new DBAClientX.SQLite();
        using DBAClientX.SQLiteSession session = sqlite.OpenSession(path);
        Assert.Equal(1, session.ExecuteNonQuery($"UPDATE evx_events SET values_json = replace(values_json, '{current}', '{old}') WHERE instr(values_json, '{current}') > 0;"));
    }

    private static EventObject SecurityEvent(int recordId, int eventId, params (string Name, string Value)[] data) => new SavedEventRecord {
        EventId = eventId, ProviderName = "Microsoft-Windows-Security-Auditing", Channel = "Security", Computer = "DC01.contoso.com",
        RecordId = recordId, TimeCreatedUtc = new DateTime(2026, 8, 28, 10, 0, 0, DateTimeKind.Utc).AddSeconds(recordId),
        Data = data.ToDictionary(static item => item.Name, static item => item.Value)
    }.ToEventObject("synthetic.evtx", EventReadMode.StructuredData);

    private static EventDetectionCoverage CompleteReplayCoverage(string path) => EventDetectionCoverage.Create(
        expectedTargets: new[] { path }, observedTargets: new[] { path },
        expectedChannels: new[] { "Security" }, observedChannels: new[] { "Security" },
        expectedEventIds: new[] { 1001 }, observedEventIds: new[] { 1001 });
}
