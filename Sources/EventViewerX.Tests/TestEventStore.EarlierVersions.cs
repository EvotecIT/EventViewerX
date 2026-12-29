using DBAClientX;
using EventViewerX.Reporting;
using EventViewerX.Storage;
using Xunit;

namespace EventViewerX.Tests;

public sealed partial class TestEventStore {
    // Written by EventViewerX 5.0.0, with one or two events of each type whose columns changed after it.
    private static readonly string EarlierStore = Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Tests", "Fixtures", "Stores", "EventStore-5.0.0.db"));

    [Fact]
    public async Task AStoreOfVersion500IsReadQueriedAggregatedAndEvaluated() {
        string path = CreateStorePath();
        try {
            File.Copy(EarlierStore, path);
            var store = new EventStore(path);

            EventStoreIntegrityResult integrity = await store.CheckIntegrityAsync();
            Assert.True(integrity.IsHealthy, string.Join(" ", integrity.Diagnostics));

            EventReport all = await store.ReadReportAsync(new EventStoreQuery { Oldest = true });
            Assert.Equal(new long?[] { 1001, 1002, 1003, 1004, 1005, 1006 }, all.Rows.Select(static row => row.RecordId));
            EventReportSection groups = all.Sections.Single(static section => section.Name == nameof(EventType.ADGroupMembershipChange));
            Assert.Contains(groups.Columns, static column => column.Name == "GroupSid");
            Assert.All(groups.Rows, row => Assert.Null(row.ToDictionary(groups)["GroupSid"]));
            EventReportRow unlocked = all.Rows.Single(static row => row.Type == nameof(EventType.ADUserUnlocked));
            Assert.Equal("WS042", unlocked.Values["ComputerLockoutOn"]);
            EventReportRow links = all.Rows.Single(static row => row.Type == nameof(EventType.ADGroupPolicyLinks));
            Assert.Equal("Workstation baseline", Assert.Single(Assert.IsType<List<GroupPolicyLinks>>(links.Values["GroupPolicyLink"])).DisplayName);

            var withoutSid = new EventStoreQuery {
                Types = new[] { EventType.ADGroupMembershipChange },
                Predicate = EventPredicate.AllOf(
                    EventPredicate.Compare("GroupSid", EventPredicateOperator.IsNull),
                    EventPredicate.Compare("GroupName", EventPredicateOperator.EndsWith, "Helpdesk"))
            };
            Assert.Equal(1001, Assert.Single((await store.ReadReportAsync(withoutSid)).Rows).RecordId);
            Assert.NotEmpty((await store.PlanAsync(withoutSid)).Steps);
            Assert.Equal(1006, Assert.Single((await store.ReadReportAsync(new EventStoreQuery {
                DefinitionNames = new[] { nameof(EventType.ADUserUnlocked) },
                Predicate = EventPredicate.Compare("ComputerLockoutOn", EventPredicateOperator.Equal, "WS042")
            })).Rows).RecordId);

            EventAggregationResult byProvider = await store.AggregateAsync(new EventStoreQuery(), new EventAggregationDefinition {
                GroupBy = new[] { "EventId" }
            });
            Assert.Equal(6, byProvider.Rows.Count);
            EventAggregationResult bySid = await store.AggregateAsync(withoutSid, new EventAggregationDefinition { GroupBy = new[] { "GroupSid" } });
            Assert.Null(Assert.Single(bySid.Rows).Group["GroupSid"]);
            Assert.Equal(6, (await store.SummarizeAsync(new EventStoreQuery(), EventStoreSummaryPeriod.Day)).Rows.Sum(static row => row.Count));

            EventDetectionPlan plan = EventDetectionPlan.Compile(new[] {
                new EventDetectionRule(new EventDetectionRuleDefinition {
                    RuleId = "EVX-STORE-EARLIER",
                    Title = "Group changed",
                    EventTypes = new[] { EventType.ADGroupMembershipChange }
                })
            });
            EventDetectionExecutionResult detected = await store.EvaluateDetectionAsync(new EventStoreQuery(), plan);
            Assert.Equal(2, detected.Findings.Count);
        } finally {
            DeleteStore(path);
        }
    }

    [Fact]
    public async Task AStoreOfVersion500AcceptsNewEventsAndRecognizesTheOnesItHas() {
        string path = CreateStorePath();
        string backup = path + ".backup";
        try {
            File.Copy(EarlierStore, path);
            var store = new EventStore(path);
            EventReportRow[] earlier = (await store.ReadReportAsync(new EventStoreQuery { Oldest = true })).Rows.ToArray();

            // The same events again as this version reads them, and one new event of each type.
            foreach (IGrouping<string, EventReportRow> type in earlier.GroupBy(static row => row.Type)) {
                EventReportSectionSchema schema = EventReportSectionSchema.FromType((EventType)Enum.Parse(typeof(EventType), type.Key));
                EventReportRow[] again = type.Select(row => AsCurrentRow(row, schema, row.RecordId!.Value)).ToArray();
                EventReportRow added = AsCurrentRow(again[0], schema, again[0].RecordId!.Value + 1000);
                EventStoreWriteResult result = await store.WriteAsync(EventReportEngine.CreateStored(again.Append(added), new[] { schema }));
                Assert.Equal(1, result.Inserted);
            }

            await store.BackupAsync(backup);
            Assert.True((await store.RestoreAsync(backup)).IsHealthy);
            EventReport all = await new EventStore(path).ReadReportAsync(new EventStoreQuery { Oldest = true });
            Assert.Equal(earlier.Length + 5, all.Rows.Count);
            EventReportSection unlocked = all.Sections.Single(static section => section.Name == nameof(EventType.ADUserUnlocked));
            Assert.Equal(new object?[] { "WS042", "" }, unlocked.Rows.Select(row => row.ToDictionary(unlocked)["ComputerLockoutOn"]));
            EventReportSection groups = all.Sections.Single(static section => section.Name == nameof(EventType.ADGroupMembershipChange));
            Assert.Equal(new object?[] { null, null, "new GroupSid" }, groups.Rows.Select(row => row.ToDictionary(groups)["GroupSid"]));

            // A report of a store that has both forms can be written to another store.
            string copy = CreateStorePath();
            try {
                Assert.Equal(all.Rows.Count, (await new EventStore(copy).WriteAsync(all)).Inserted);
            } finally {
                DeleteStore(copy);
            }
            EventStoreCheckpoint? checkpoint = await store.GetCheckpointAsync("fixture", "DC01.contoso.example", "Security");
            Assert.Equal(1006, checkpoint!.RecordId);
        } finally {
            File.Delete(backup);
            DeleteStore(path);
        }

        static EventReportRow AsCurrentRow(EventReportRow row, EventReportSectionSchema schema, long recordId) => new() {
            Type = row.Type,
            TimeCreated = row.TimeCreated.AddHours(recordId == row.RecordId ? 0 : 1),
            EventId = row.EventId,
            RecordId = recordId,
            Provider = row.Provider,
            SourceLog = row.SourceLog,
            ContainerLog = row.ContainerLog,
            SourceKind = row.SourceKind,
            SourceComputer = row.SourceComputer,
            CollectorComputer = row.CollectorComputer,
            Level = row.Level,
            LevelValue = row.LevelValue,
            Message = row.Message,
            Values = schema.Columns.ToDictionary(
                static column => column.Name,
                // The field is always empty in this version.
                column => column.Name == "ComputerLockoutOn" ? string.Empty
                    : row.Values.TryGetValue(column.Name, out object? value) ? value : (object?)$"new {column.Name}")
        };
    }

    [Fact]
    public async Task EveryBuiltInTypeStaysReadableAndWritableWhenItsColumnsChange() {
        string path = CreateStorePath();
        try {
            EventReportSectionSchema[] schemas = EventTypeCatalog.GetDefinitions()
                .Where(static definition => !definition.IsComposite)
                .Select(static definition => EventReportSectionSchema.FromType(definition.Type))
                .Append(EventReportSectionSchema.FromGroupPolicyAudit())
                .ToArray();
            EventReport Report(int hour) => EventReportEngine.CreateStored(
                schemas.Select((schema, index) => new EventReportRow {
                    Type = schema.Name,
                    TimeCreated = new DateTime(2026, 8, 1, hour, 0, 0, DateTimeKind.Utc),
                    EventId = 1,
                    RecordId = (hour * 1000) + index
                }),
                schemas);
            await new EventStore(path).WriteAsync(Report(1));
            using (var sqlite = new SQLite { BusyTimeoutMs = 10000 }) {
                using SQLiteSession session = sqlite.OpenSession(path);
                // As another version would have stored it: without the first column, and with one that this version lacks.
                session.ExecuteNonQuery("UPDATE evx_definitions SET schema_hash = 'other', schema_json = json_insert(" +
                    "json_remove(schema_json, '$.Columns[0]'), '$.Columns[#]', json('{\"Name\":\"Retired\",\"DisplayName\":\"Retired\"," +
                    "\"ValueTypeName\":\"EventViewerX.RetiredEnum\",\"Aliases\":[]}'));");
                session.ExecuteNonQuery("UPDATE evx_events SET values_json = '{\"Retired\":\"kept\"}';");
            }

            var store = new EventStore(path);
            Assert.True((await store.CheckIntegrityAsync()).IsHealthy);
            await store.WriteAsync(Report(2));
            EventReport report = await store.ReadReportAsync(new EventStoreQuery { Oldest = true });

            Assert.Equal(schemas.Length * 2, report.Rows.Count);
            Assert.All(report.Rows.Take(schemas.Length), static row => Assert.Equal("kept", row.Values["Retired"]));
            foreach (EventReportSectionSchema schema in schemas) {
                EventReportSection section = report.Sections.Single(section => section.Name == schema.Name);
                Assert.Equal(
                    schema.Columns.Select(static column => column.Name).Append("Retired"),
                    section.Columns.Select(static column => column.Name));
            }
        } finally {
            DeleteStore(path);
        }
    }

    [Theory]
    // The type got another type for a column, was removed, or has the name of a definition that a user made before.
    [InlineData("ADUserUnlocked", EventReportSectionKind.Typed, "UserAffected", "System.Int32", "7")]
    [InlineData("RemovedBuiltInType", EventReportSectionKind.Typed, "State", "EventViewerX.RemovedEnum", "\"Open\"")]
    [InlineData("ADUserUnlocked", EventReportSectionKind.Custom, "Ticket", "System.String", "\"INC-7\"")]
    public async Task DefinitionsOfOtherVersionsDoNotStopReadsOfTheWholeStore(
        string name, EventReportSectionKind kind, string column, string type, string value) {

        string path = CreateStorePath();
        try {
            var store = new EventStore(path);
            await store.WriteAsync(EventReportEngine.CreateStored(
                new[] { new EventReportRow { Type = "Audit", TimeCreated = new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc), EventId = 1 } },
                new[] { CreateSchema("Audit", "Who") }));
            using (var sqlite = new SQLite { BusyTimeoutMs = 10000 }) {
                using SQLiteSession session = sqlite.OpenSession(path);
                session.ExecuteNonQuery("UPDATE evx_events SET definition_name = $name, values_json = $values;",
                    new Dictionary<string, object?> { ["$name"] = name, ["$values"] = $"{{\"{column}\":{value}}}" });
                session.ExecuteNonQuery("UPDATE evx_definitions SET definition_name = $name, schema_json = $schema;",
                    new Dictionary<string, object?> {
                        ["$name"] = name,
                        ["$schema"] = $"{{\"Name\":\"{name}\",\"Kind\":\"{kind}\",\"Columns\":[{{\"Name\":\"{column}\",\"ValueTypeName\":\"{type}\"}}]}}"
                    });
            }

            EventReportRow row = Assert.Single((await new EventStore(path).ReadReportAsync(new EventStoreQuery())).Rows);

            Assert.Equal(value.Trim('"'), Convert.ToString(row.Values[column], System.Globalization.CultureInfo.InvariantCulture));
        } finally {
            DeleteStore(path);
        }
    }

    [Fact]
    public async Task TheIntegrityCheckNamesADefinitionThatCannotBeRead() {
        string path = CreateStorePath();
        try {
            var store = new EventStore(path);
            await store.WriteAsync(CreateReport((new DateTime(2026, 8, 1, 1, 0, 0, DateTimeKind.Utc), 42, "alice")));
            using (var sqlite = new SQLite { BusyTimeoutMs = 10000 }) {
                using SQLiteSession session = sqlite.OpenSession(path);
                session.ExecuteNonQuery("UPDATE evx_definitions SET schema_json = '{';");
            }

            EventStoreIntegrityResult result = await store.CheckIntegrityAsync();

            Assert.False(result.IsHealthy);
            Assert.Contains("can't be read", Assert.Single(result.Diagnostics), StringComparison.Ordinal);
        } finally {
            DeleteStore(path);
        }
    }

    [Fact]
    public async Task ACurrentStoreIsOpenedForReadingWhileAnotherConnectionWrites() {
        string path = CreateStorePath();
        try {
            await new EventStore(path).WriteAsync(CreateReport((new DateTime(2026, 8, 1, 1, 0, 0, DateTimeKind.Utc), 42, "alice")));
            using var sqlite = new SQLite { BusyTimeoutMs = 10000 };
            using SQLiteSession writer = sqlite.OpenSession(path);
            writer.ExecuteNonQuery("BEGIN IMMEDIATE;");
            try {
                Task<EventReport> read = Task.Run(() => new EventStore(path).ReadReportAsync(new EventStoreQuery()));

                Assert.Same(read, await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(8))));
                Assert.Single((await read).Rows);
            } finally {
                writer.ExecuteNonQuery("ROLLBACK;");
            }
        } finally {
            DeleteStore(path);
        }
    }
}
