using System.Text.Json;
using System.Text.RegularExpressions;
using DBAClientX;
using EventViewerX.Reporting;

namespace EventViewerX.Storage;

public sealed partial class EventStore {
    private const int StoredReadPageSize = 256;
    /// <summary>
    /// Explains direct SQLite selectors and conservatively treats typed predicate pushdown as managed when
    /// no store schema context is available. Use <see cref="PlanAsync"/> for an execution-accurate stored plan.
    /// </summary>
    public static EventStoreQueryPlan Plan(EventStoreQuery query) {
        if (query == null) {
            throw new ArgumentNullException(nameof(query));
        }
        EventStoreQuery snapshot = query.Snapshot();
        return CreatePlan(snapshot, PredicatePushdownPolicy.DisableAll, schemaContextKnown: false);
    }

    /// <summary>Explains the exact SQLite and managed stages after inspecting the selected stored schemas.</summary>
    public async Task<EventStoreQueryPlan> PlanAsync(
        EventStoreQuery query,
        CancellationToken cancellationToken = default) {

        if (query == null) {
            throw new ArgumentNullException(nameof(query));
        }
        EnsureExisting();
        EventStoreQuery snapshot = query.Snapshot();
        using var sqlite = new SQLite { BusyTimeoutMs = 10000 };
        await using SQLiteAsyncSession session = await sqlite
            .OpenSessionAsync(Path, cancellationToken)
            .ConfigureAwait(false);
        StoredSchemaContext schemaContext = await ReadSchemaContextAsync(
            session,
            snapshot.ResolveDefinitionNames(),
            snapshot.DefinitionSchemas,
            cancellationToken).ConfigureAwait(false);
        snapshot.Predicate = NormalizeStoredPredicate(snapshot.Predicate, schemaContext.Schemas);
        return CreatePlan(snapshot, schemaContext.Pushdown, schemaContextKnown: true);
    }

    private static EventStoreQueryPlan CreatePlan(
        EventStoreQuery snapshot,
        PredicatePushdownPolicy pushdown,
        bool schemaContextKnown) {

        var steps = new List<EventStoreQueryPlanStep>();
        AddDirectPlanStep(steps, "Definition", snapshot.ResolveDefinitionNames(), caseInsensitive: true);
        AddDirectPlanStep(steps, "EventId", snapshot.EventIds);
        AddDirectPlanStep(steps, "RecordId", snapshot.RecordIds);
        AddDirectPlanStep(steps, "SourceComputer", snapshot.SourceComputers, caseInsensitive: true);
        AddDirectPlanStep(steps, "SourceLog", snapshot.SourceLogs, caseInsensitive: true);
        AddDirectPlanStep(steps, "Provider", snapshot.Providers, caseInsensitive: true);
        if (snapshot.StartTime.HasValue || snapshot.EndTime.HasValue) {
            steps.Add(new EventStoreQueryPlanStep(
                "TimeCreated boundary",
                EventStoreQueryPlanStage.Sql,
                "UTC time boundaries use the indexed event_time_utc column."));
        }
        if (snapshot.Predicate != null) {
            EventPredicatePlan predicatePlan = EventPredicatePlanner.Plan(snapshot.Predicate);
            bool providerPushdownSafe = CanUseSqliteNoCase(predicatePlan.NativeFilter?.ProviderNames);
            steps.AddRange(predicatePlan.Steps
                .Where(static step => !string.Equals(
                    step.Expression,
                    "Exact predicate verification",
                    StringComparison.Ordinal))
                .Select(step => CreatePredicatePlanStep(
                    step,
                    snapshot.Predicate,
                    pushdown,
                    schemaContextKnown,
                    providerPushdownSafe)));
            steps.Add(new EventStoreQueryPlanStep(
                "Exact predicate verification",
                EventStoreQueryPlanStage.Managed,
                "The complete predicate is verified against normalized typed values after SQL prefiltering."));
        }
        return new EventStoreQueryPlan(steps, snapshot.MaxCandidates);
    }

    private static EventStoreQueryPlanStep CreatePredicatePlanStep(
        EventPredicatePlanStep step,
        EventPredicate predicate,
        PredicatePushdownPolicy pushdown,
        bool schemaContextKnown,
        bool providerPushdownSafe) {

        if (step.Stage != EventPredicatePlanStage.Native) {
            return new EventStoreQueryPlanStep(
                step.Expression,
                EventStoreQueryPlanStage.Managed,
                step.Reason);
        }
        if (!TryResolveNativeAliases(step.Expression, out string[] aliases, out bool provider)) {
            return new EventStoreQueryPlanStep(
                step.Expression,
                EventStoreQueryPlanStage.Managed,
                "This native predicate dimension is conservatively verified in managed code because it is not recognized by the stored planner.");
        }
        if (provider && !providerPushdownSafe) {
            return new EventStoreQueryPlanStep(
                step.Expression,
                EventStoreQueryPlanStage.Managed,
                "Unicode-insensitive provider matching is verified in managed code because SQLite NOCASE folds ASCII only.");
        }
        if (!schemaContextKnown) {
            return new EventStoreQueryPlanStep(
                step.Expression,
                EventStoreQueryPlanStage.Managed,
                "The static plan has no stored schema context, so typed predicate pushdown is reported conservatively. Use PlanAsync for an execution-accurate plan.");
        }
        if (!pushdown.CanPush(predicate, aliases)) {
            return new EventStoreQueryPlanStep(
                step.Expression,
                EventStoreQueryPlanStage.Managed,
                "The selected stored schemas are generic or shadow this common field, so the predicate is evaluated in managed code.");
        }
        return new EventStoreQueryPlanStep(
            step.Expression,
            EventStoreQueryPlanStage.Sql,
            "The selected stored schemas preserve this common field, so SQLite selects on the stored column before exact verification.");
    }

    private static bool TryResolveNativeAliases(
        string expression,
        out string[] aliases,
        out bool provider) {

        string field = expression.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries)[0];
        provider = false;
        if (string.Equals(field, "EventId", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(field, "Id", StringComparison.OrdinalIgnoreCase)) {
            aliases = new[] { "EventId", "Id" };
            return true;
        }
        if (string.Equals(field, "RecordId", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(field, "EventRecordId", StringComparison.OrdinalIgnoreCase)) {
            aliases = new[] { "RecordId", "EventRecordId" };
            return true;
        }
        if (string.Equals(field, "ProviderName", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(field, "Provider", StringComparison.OrdinalIgnoreCase)) {
            aliases = new[] { "ProviderName", "Provider" };
            provider = true;
            return true;
        }
        if (string.Equals(field, "Level", StringComparison.OrdinalIgnoreCase)) {
            aliases = new[] { "Level" };
            return true;
        }
        if (string.Equals(field, "TimeCreated", StringComparison.OrdinalIgnoreCase)) {
            aliases = new[] { "TimeCreated", "When" };
            return true;
        }
        aliases = Array.Empty<string>();
        return false;
    }

    /// <summary>Reads normalized stored rows and recreates homogeneous report sections.</summary>
    public async Task<EventReport> ReadReportAsync(
        EventStoreQuery query,
        string? title = null,
        CancellationToken cancellationToken = default) {

        var rows = new List<EventReportRow>();
        IReadOnlyList<EventReportSectionSchema> selectedSchemas = Array.Empty<EventReportSectionSchema>();
        if (query == null) {
            throw new ArgumentNullException(nameof(query));
        }
        EventStoreRowReadResult result = await StreamRowsCoreAsync(
            query.Snapshot(),
            (row, context) => {
                // The report below normalizes the values.
                _ = GetSchema(row, context);
                rows.Add(row);
                return ContinueReading;
            },
            schemas => selectedSchemas = schemas,
            cancellationToken).ConfigureAwait(false);
        var populatedDefinitions = new HashSet<string>(
            rows.Select(static row => row.Type), StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<EventReportSectionSchema> schemas = rows.Count == 0
            ? selectedSchemas
            : selectedSchemas.Where(schema => populatedDefinitions.Contains(schema.Name)).ToArray();
        EventReportCoverage[] coverage = rows
            .GroupBy(static row => row.CollectorComputer + "\0" + row.SourceLog, StringComparer.OrdinalIgnoreCase)
            .Select(static group => {
                EventReportRow first = group.First();
                return new EventReportCoverage {
                    MachineName = first.CollectorComputer,
                    LogName = first.SourceLog,
                    Succeeded = true,
                    Status = "Stored",
                    Detail = string.Empty
                };
            }).ToArray();
        return EventReportEngine.CreateStoredCore(_serialization.ResolveType,
            rows, schemas, title, coverage,
            eventsScanned: result.EventsScanned,
            scanLimitReached: result.ScanLimitReached,
            completenessDiagnostic: result.CompletenessDiagnostic);
    }
    private static string? CreateReadCompletenessDiagnostic(
        long maximum,
        bool scanLimitReached,
        bool resultLimitReached) {

        var reasons = new List<string>();
        if (scanLimitReached) {
            reasons.Add("The stored candidate scan limit was reached");
        }
        if (resultLimitReached) {
            reasons.Add($"The stored result limit MaxEvents {maximum:N0} was reached; additional matching events exist");
        }
        return reasons.Count == 0 ? null : string.Join(". ", reasons) + ".";
    }

    private QueryCommand BuildReadCommand(
        EventStoreQuery query,
        PredicatePushdownPolicy pushdown,
        string? cursorTime = null,
        long? cursorRowId = null,
        bool includeRowId = false) {

        WhereCommand filter = BuildWhere(query, includePredicateNative: true, pushdown: pushdown);
        if (cursorTime != null && cursorRowId.HasValue) {
            string direction = query.Oldest ? ">" : "<";
            // The first condition lets SQLite find the page in the time index instead of passing over all earlier ones.
            filter.Clauses.Add($"event_time_utc {direction}= $streamCursorTime AND " +
                $"(event_time_utc {direction} $streamCursorTime OR rowid {direction} $streamCursorRowId)");
            filter.Parameters["$streamCursorTime"] = cursorTime;
            filter.Parameters["$streamCursorRowId"] = cursorRowId.Value;
        }

        bool requiresManagedFiltering = query.Predicate != null || RequiresManagedTextMatching(query);
        int candidateLimit = requiresManagedFiltering && query.MaxCandidates > 0
            ? checked((int)Math.Min(query.MaxCandidates, int.MaxValue - 1))
            : 0;
        string sql = @"SELECT definition_name, event_time_utc, event_id, record_id, provider,
source_log, container_log, source_computer, collector_computer, level, level_value,
activity_id, related_activity_id, process_id, thread_id, message, values_json, transport_kind,
observation_identity, received_time_utc, processed_time_utc, inserted_utc, audit_succeeded" +
            (includeRowId ? ", rowid" : string.Empty) + "\nFROM evx_events";
        if (filter.Clauses.Count > 0) {
            sql += " WHERE " + string.Join(" AND ", filter.Clauses);
        }
        sql += query.Oldest ? " ORDER BY event_time_utc ASC, rowid ASC" : " ORDER BY event_time_utc DESC, rowid DESC";
        return new QueryCommand(sql, filter.Parameters, candidateLimit);
    }

    private WhereCommand BuildWhere(
        EventStoreQuery query,
        bool includePredicateNative,
        PredicatePushdownPolicy? pushdown = null) {

        var where = new List<string>();
        var parameters = new Dictionary<string, object?>();
        AddSqliteNoCaseIn(where, parameters, "definition_name", "definition", query.ResolveDefinitionNames());
        AddBoundary(where, parameters, "event_time_utc", "$start", ">=", ToUtcText(query.StartTime));
        AddBoundary(where, parameters, "event_time_utc", "$end", "<=", ToUtcText(query.EndTime));
        AddIn(where, parameters, "event_id", "eventId", query.EventIds);
        AddIn(where, parameters, "record_id", "recordId", query.RecordIds);
        AddSqliteNoCaseIn(where, parameters, "source_computer", "sourceComputer", query.SourceComputers);
        AddSourceLogs(where, parameters, query.SourceLogs);
        AddSqliteNoCaseIn(where, parameters, "provider", "provider", query.Providers);
        if (includePredicateNative && query.Predicate != null) {
            EventFilter? native = EventPredicatePlanner.Plan(query.Predicate).NativeFilter;
            if (native != null) {
                pushdown ??= PredicatePushdownPolicy.AllowAll;
                if (pushdown.CanPush(query.Predicate, "EventId", "Id")) {
                    AddIn(where, parameters, "event_id", "predicateEventId", native.EventIds);
                }
                if (pushdown.CanPush(query.Predicate, "RecordId", "EventRecordId")) {
                    AddIn(where, parameters, "record_id", "predicateRecordId", native.RecordIds);
                }
                if (pushdown.CanPush(query.Predicate, "ProviderName", "Provider")) {
                    AddSqliteNoCaseIn(where, parameters, "provider", "predicateProvider", native.ProviderNames);
                }
                if (pushdown.CanPush(query.Predicate, "Level")) {
                    AddIn(where, parameters, "level_value", "predicateLevel", native.Levels);
                }
                if (pushdown.CanPush(query.Predicate, "TimeCreated", "When")) {
                    AddBoundary(where, parameters, "event_time_utc", "$predicateStart", ">=", ToUtcText(native.StartTime));
                    AddBoundary(where, parameters, "event_time_utc", "$predicateEnd", "<=", ToUtcText(native.EndTime));
                }
            }
        }
        return new WhereCommand(where, parameters);
    }

    private async Task<StoredSchemaContext> ReadSchemaContextAsync(
        SQLiteAsyncSession session,
        IReadOnlyList<string> definitionNames,
        IReadOnlyList<EventReportSectionSchema>? suppliedSchemas,
        CancellationToken cancellationToken) {

        var where = new List<string>();
        var parameters = new Dictionary<string, object?>();
        AddSqliteNoCaseIn(where, parameters, "definition_name", "pushdownSchema", definitionNames);
        string sql = "SELECT definition_name, schema_json FROM evx_definitions";
        if (where.Count > 0) {
            sql += " WHERE " + where[0];
        }
        sql += ";";
        IReadOnlyList<EventReportSectionSchema> loadedSchemas = await session.QueryAsListAsync(
            sql,
            record => DeserializeStoredSchema(record.GetString(0), record.GetString(1)),
            parameters,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        var schemas = loadedSchemas
            .Where(schema => MatchesText(definitionNames, schema.Name))
            .ToList();
        bool enrichedGroupPolicySelection =
            definitionNames.Contains(nameof(EventType.GroupPolicyDirectoryAudit), StringComparer.OrdinalIgnoreCase) &&
            definitionNames.Contains("GroupPolicyAudit", StringComparer.OrdinalIgnoreCase);
        EventReportSectionSchema[] normalizedSupplied = NormalizeIncomingSchemas(
            suppliedSchemas ?? Array.Empty<EventReportSectionSchema>());
        foreach (EventReportSectionSchema supplied in normalizedSupplied) {
            if (definitionNames.Count > 0 && !MatchesText(definitionNames, supplied.Name)) {
                throw new ArgumentException(
                    $"Supplied schema '{supplied.Name}' is not part of the selected stored definitions.");
            }
            EventReportSectionSchema? stored = schemas.FirstOrDefault(schema => string.Equals(
                schema.Name,
                supplied.Name,
                StringComparison.OrdinalIgnoreCase));
            if (stored == null) {
                schemas.Add(supplied);
                continue;
            }
            if (stored.Kind == supplied.Kind && ExtendsStoredSchema(supplied, stored)) {
                schemas[schemas.IndexOf(stored)] = MergeBuiltInSchemas(supplied, stored);
                continue;
            }
            if (stored.Kind != supplied.Kind ||
                !string.Equals(CreateSchemaHash(stored), CreateSchemaHash(supplied), StringComparison.Ordinal)) {
                throw new InvalidDataException(
                    $"Supplied schema '{supplied.Name}' does not match the schema already persisted in this store.");
            }
        }
        if (definitionNames.Count > 0) {
            var known = new HashSet<string>(
                schemas.Select(static schema => schema.Name),
                StringComparer.OrdinalIgnoreCase);
            foreach (string definitionName in definitionNames) {
                if (enrichedGroupPolicySelection && string.Equals(
                        definitionName,
                        nameof(EventType.GroupPolicyDirectoryAudit),
                        StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }
                if (known.Contains(definitionName) ||
                    !BuiltInDefinitions.TryGetValue(definitionName, out EventTypeDefinition? definition) ||
                    definition.IsComposite) {
                    continue;
                }
                schemas.Add(EventReportSectionSchema.FromType(definition.Type));
                known.Add(definition.Name);
            }
            if (enrichedGroupPolicySelection && !known.Contains("GroupPolicyAudit")) {
                EventReportSectionSchema groupPolicySchema = EventReportSectionSchema.FromGroupPolicyAudit();
                schemas.Add(groupPolicySchema);
            }
        }
        PredicatePushdownPolicy pushdown = schemas.Any(static schema => schema.Kind == EventReportSectionKind.Generic)
            ? PredicatePushdownPolicy.DisableAll
            : new PredicatePushdownPolicy(schemas
                .SelectMany(static schema => schema.Columns)
                .Select(static column => column.Name));
        return new StoredSchemaContext(schemas, pushdown, CreateDeclaredTypes);
    }

    private EventReportRow MapEventRow(
        IDataRecord record,
        StoredSchemaContext context) {

        string definitionName = record.GetString(0);
        context.ByName.TryGetValue(definitionName, out EventReportSectionSchema? schema);
        context.DeclaredTypes.TryGetValue(definitionName, out IReadOnlyDictionary<string, Type>? declaredTypes);
        return new EventReportRow {
            Type = definitionName,
            TimeCreated = ParseUtc(record.GetString(1)),
            EventId = record.GetInt32(2),
            RecordId = record.IsDBNull(3) ? null : record.GetInt64(3),
            Provider = record.GetString(4),
            SourceLog = record.GetString(5),
            ContainerLog = record.GetString(6),
            SourceComputer = record.GetString(7),
            CollectorComputer = record.GetString(8),
            Level = record.GetString(9),
            LevelValue = record.IsDBNull(10) ? null : record.GetByte(10),
            ActivityId = ReadGuid(record, 11, definitionName, "activity_id"),
            RelatedActivityId = ReadGuid(record, 12, definitionName, "related_activity_id"),
            ProcessId = record.IsDBNull(13) ? null : record.GetInt32(13),
            ThreadId = record.IsDBNull(14) ? null : record.GetInt32(14),
            Message = record.GetString(15),
            Values = DeserializeValues(record.GetString(16), schema, declaredTypes),
            SourceKind = record.GetInt32(17) == 2
                ? EventLogQuerySourceKind.File
                : EventLogQuerySourceKind.Channel,
            ObservationIdentity = record.GetString(18),
            ReceivedTimeUtc = ParseNullableUtc(record, 19),
            ProcessedTimeUtc = ParseNullableUtc(record, 20),
            StoredTimeUtc = ParseUtc(record.GetString(21)),
            AuditSucceeded = record.IsDBNull(22) ? null : record.GetInt32(22) != 0
        };
    }

    private static DateTime? ParseNullableUtc(IDataRecord record, int ordinal) =>
        record.IsDBNull(ordinal) ? null : ParseUtc(record.GetString(ordinal));

    private static Guid? ReadGuid(
        IDataRecord record,
        int ordinal,
        string definitionName,
        string fieldName) {

        if (record.IsDBNull(ordinal)) {
            return null;
        }
        string value = record.GetString(ordinal);
        if (Guid.TryParse(value, out Guid parsed)) {
            return parsed;
        }
        throw new InvalidDataException(
            $"Stored field '{definitionName}.{fieldName}' is not a valid GUID.");
    }

    private IReadOnlyDictionary<string, object?> DeserializeValues(
        string json,
        EventReportSectionSchema? schema,
        IReadOnlyDictionary<string, Type>? declaredTypes) {

        Dictionary<string, JsonElement>? values = EventJson.Deserialize<Dictionary<string, JsonElement>>(json, JsonOptions);
        if (values == null) {
            return new Dictionary<string, object?>();
        }
        if (schema?.Kind == EventReportSectionKind.Generic) {
            return values.ToDictionary(
                static item => item.Key,
                static item => ConvertGenericJson(item.Value),
                StringComparer.OrdinalIgnoreCase);
        }
        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, JsonElement> item in values) {
            result[item.Key] = declaredTypes != null && declaredTypes.TryGetValue(item.Key, out Type? declaredType) && declaredType != typeof(object)
                ? ConvertDeclaredJson(item.Value, declaredType, schema!.Name, item.Key)
                : ConvertJson(item.Value);
        }
        return result;
    }

    private IReadOnlyDictionary<string, Type> CreateDeclaredTypes(EventReportSectionSchema? schema) {
        if (schema == null) {
            return new Dictionary<string, Type>();
        }
        var result = new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase);
        foreach (EventReportColumnSchema column in schema.Columns) {
            if (result.ContainsKey(column.Name)) {
                throw new InvalidDataException(
                    $"Stored definition '{schema.Name}' contains duplicate case-insensitive column '{column.Name}'.");
            }
            result.Add(
                column.Name,
                _serialization.ResolveType(column.ValueTypeName));
        }
        return result;
    }

    private EventPredicate? NormalizeStoredPredicate(
        EventPredicate? predicate,
        IReadOnlyList<EventReportSectionSchema> schemas) {

        if (predicate == null) {
            return predicate;
        }
        EventReportSectionSchema? schema = schemas.Count == 1
            ? schemas[0]
            : schemas.Count == 2 && schemas.Any(static candidate => string.Equals(
                candidate.Name,
                nameof(EventType.GroupPolicyDirectoryAudit),
                StringComparison.OrdinalIgnoreCase))
                ? schemas.FirstOrDefault(static candidate => string.Equals(
                    candidate.Name,
                    "GroupPolicyAudit",
                    StringComparison.OrdinalIgnoreCase))
                : null;
        return schema == null || schema.Kind == EventReportSectionKind.Generic
            ? predicate
            : schema.CreateKnownPredicateBuilder(_serialization.ResolveType).Normalize(predicate);
    }

    private object? ConvertDeclaredJson(
        JsonElement value,
        Type declaredType,
        string definitionName,
        string fieldName) {

        if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) {
            return null;
        }
        try {
            if (value.ValueKind == JsonValueKind.String && EventsHelper.TryReadCode(
                    Nullable.GetUnderlyingType(declaredType) ?? declaredType, value.GetString(), ignoreCase: false, out object? code)) {
                return EventsHelper.NameOrCode(code);
            }
            // Version 5.0.0 stored a status without a name as a decimal number.
            return EventsHelper.NameOrCode(_serialization.DeserializeValue(value.GetRawText(), declaredType));
        } catch (JsonException exception) {
            throw new InvalidDataException(
                $"Stored field '{definitionName}.{fieldName}' cannot be restored as '{declaredType.FullName}'.",
                exception);
        } catch (NotSupportedException exception) {
            throw new InvalidDataException(
                $"Stored field '{definitionName}.{fieldName}' uses unsupported type '{declaredType.FullName}'.",
                exception);
        }
    }

    private static object? ConvertJson(JsonElement value) => value.ValueKind switch {
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        JsonValueKind.String when value.TryGetDateTime(out DateTime date) => date,
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number when value.TryGetInt64(out long integer) => integer,
        JsonValueKind.Number => value.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Array => value.EnumerateArray().Select(ConvertJson).ToArray(),
        JsonValueKind.Object => value.EnumerateObject().ToDictionary(
            static property => property.Name,
            static property => ConvertJson(property.Value),
            StringComparer.OrdinalIgnoreCase),
        _ => value.GetRawText()
    };

    private static object? ConvertGenericJson(JsonElement value) => value.ValueKind switch {
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number when value.TryGetInt64(out long integer) => integer,
        JsonValueKind.Number => value.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Array => value.EnumerateArray().Select(ConvertGenericJson).ToArray(),
        JsonValueKind.Object => value.EnumerateObject().ToDictionary(
            static property => property.Name,
            static property => ConvertGenericJson(property.Value),
            StringComparer.OrdinalIgnoreCase),
        _ => value.GetRawText()
    };

    private static DateTime ParseUtc(string value) => DateTime.Parse(
        value,
        CultureInfo.InvariantCulture,
        DateTimeStyles.RoundtripKind).ToUniversalTime();

    private static string? ToUtcText(DateTime? value) => value?.ToUniversalTime()
        .ToString("O", CultureInfo.InvariantCulture);

    private static void AddBoundary(
        ICollection<string> where,
        IDictionary<string, object?> parameters,
        string column,
        string parameter,
        string operation,
        string? value) {

        if (value == null) {
            return;
        }
        where.Add($"{column} {operation} {parameter}");
        parameters[parameter] = value;
    }

    private void AddIn<T>(
        ICollection<string> where,
        IDictionary<string, object?> parameters,
        string column,
        string prefix,
        IReadOnlyList<T>? values,
        bool caseInsensitive = false) {

        if (values == null || values.Count == 0) {
            return;
        }
        string parameter = $"${prefix}";
        if (parameters.ContainsKey(parameter)) {
            throw new InvalidOperationException($"Stored selector parameter '{parameter}' is already defined.");
        }
        parameters[parameter] = EventJson.Serialize(values, JsonOptions);
        string expression = caseInsensitive ? $"{column} COLLATE NOCASE" : column;
        where.Add($"{expression} IN (SELECT value FROM json_each({parameter}))");
    }

    private void AddSqliteNoCaseIn(
        ICollection<string> where,
        IDictionary<string, object?> parameters,
        string column,
        string prefix,
        IReadOnlyList<string>? values) {

        if (!CanUseSqliteNoCase(values)) {
            return;
        }
        AddIn(where, parameters, column, prefix, values, caseInsensitive: true);
    }

    /// <summary>A log can have * and ? in its name here, as everywhere else that reads logs. Names without them use the index.</summary>
    private void AddSourceLogs(ICollection<string> where, IDictionary<string, object?> parameters, IReadOnlyList<string>? values) {
        if (values == null || !values.Any(IsPattern)) {
            AddSqliteNoCaseIn(where, parameters, "source_log", "sourceLog", values);
            return;
        }
        if (!CanUseSqliteNoCase(values)) {
            return;
        }
        const string Parameter = "$sourceLogPattern";
        parameters[Parameter] = EventJson.Serialize(values.Select(static value => value
            .Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_").Replace('*', '%').Replace('?', '_')).ToArray(), JsonOptions);
        where.Add($"EXISTS (SELECT 1 FROM json_each({Parameter}) WHERE source_log LIKE value ESCAPE '\\')");
    }

    private static bool IsPattern(string value) => value.IndexOfAny(new[] { '*', '?' }) >= 0;

    private static bool MatchesLog(IReadOnlyList<string>? expected, string actual) =>
        MatchesText(expected, actual) || expected!.Where(IsPattern).Any(pattern => Regex.IsMatch(
            actual, "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline));

    private static bool CanUseSqliteNoCase(IReadOnlyList<string>? values) =>
        values == null || values.All(static value => value.All(static character => character <= 0x7F));

    private static bool RequiresManagedTextMatching(EventStoreQuery query) =>
        !CanUseSqliteNoCase(query.ResolveDefinitionNames()) ||
        !CanUseSqliteNoCase(query.SourceComputers) ||
        !CanUseSqliteNoCase(query.SourceLogs) ||
        !CanUseSqliteNoCase(query.Providers);

    private static bool MatchesDirectTextSelection(
        EventStoreQuery query,
        IReadOnlyList<string> definitionNames,
        EventReportRow row) =>
        MatchesText(definitionNames, row.Type) &&
        MatchesText(query.SourceComputers, row.SourceComputer) &&
        MatchesLog(query.SourceLogs, row.SourceLog) &&
        MatchesText(query.Providers, row.Provider);

    private static bool MatchesText(IReadOnlyList<string>? expected, string actual) =>
        expected == null || expected.Count == 0 ||
        expected.Contains(actual, StringComparer.OrdinalIgnoreCase);

    private static void AddDirectPlanStep<T>(
        ICollection<EventStoreQueryPlanStep> steps,
        string name,
        IReadOnlyList<T>? values,
        bool caseInsensitive = false) {

        if (values == null || values.Count == 0) {
            return;
        }
        bool sql = !caseInsensitive || values is not IReadOnlyList<string> text || CanUseSqliteNoCase(text);
        steps.Add(new EventStoreQueryPlanStep(
            $"{name} ({values.Count})",
            sql ? EventStoreQueryPlanStage.Sql : EventStoreQueryPlanStage.Managed,
            sql
                ? $"{name} selection runs in SQLite on a stored column."
                : $"{name} uses managed ordinal-ignore-case verification because SQLite NOCASE folds ASCII only."));
    }

    private sealed class QueryCommand {
        internal QueryCommand(string sql, Dictionary<string, object?> parameters, int candidateLimit) {
            Sql = sql;
            Parameters = parameters;
            CandidateLimit = candidateLimit;
        }

        internal string Sql { get; }
        internal Dictionary<string, object?> Parameters { get; }
        internal int CandidateLimit { get; }
    }

    private sealed class WhereCommand {
        internal WhereCommand(List<string> clauses, Dictionary<string, object?> parameters) {
            Clauses = clauses;
            Parameters = parameters;
        }

        internal List<string> Clauses { get; }
        internal Dictionary<string, object?> Parameters { get; }
    }

    private sealed class PredicatePushdownPolicy {
        internal static readonly PredicatePushdownPolicy AllowAll = new(Array.Empty<string>());
        internal static readonly PredicatePushdownPolicy DisableAll = new(Array.Empty<string>(), disableAll: true);
        private readonly HashSet<string> _shadowedFields;
        private readonly bool _disableAll;

        internal PredicatePushdownPolicy(IEnumerable<string> shadowedFields, bool disableAll = false) {
            _shadowedFields = new HashSet<string>(shadowedFields, StringComparer.OrdinalIgnoreCase);
            _disableAll = disableAll;
        }

        internal bool CanPush(EventPredicate predicate, params string[] nativeAliases) =>
            !_disableAll && !UsesShadowedField(predicate, nativeAliases);

        private bool UsesShadowedField(EventPredicate predicate, IReadOnlyList<string> nativeAliases) {
            if (predicate.Kind == EventPredicateKind.Comparison) {
                return nativeAliases.Any(alias => string.Equals(alias, predicate.Field, StringComparison.OrdinalIgnoreCase)) &&
                       _shadowedFields.Contains(predicate.Field!);
            }
            return predicate.Children.Any(child => UsesShadowedField(child, nativeAliases));
        }
    }

    private sealed class StoredSchemaContext {
        internal StoredSchemaContext(
            IReadOnlyList<EventReportSectionSchema> schemas,
            PredicatePushdownPolicy pushdown,
            Func<EventReportSectionSchema?, IReadOnlyDictionary<string, Type>> createDeclaredTypes) {

            Schemas = schemas;
            Pushdown = pushdown;
            ByName = schemas.ToDictionary(
                static schema => schema.Name,
                StringComparer.OrdinalIgnoreCase);
            DeclaredTypes = schemas.ToDictionary(
                static schema => schema.Name,
                schema => createDeclaredTypes(schema),
                StringComparer.OrdinalIgnoreCase);
        }

        internal IReadOnlyList<EventReportSectionSchema> Schemas { get; }
        internal IReadOnlyDictionary<string, EventReportSectionSchema> ByName { get; }
        internal IReadOnlyDictionary<string, IReadOnlyDictionary<string, Type>> DeclaredTypes { get; }
        internal PredicatePushdownPolicy Pushdown { get; }
    }
}
