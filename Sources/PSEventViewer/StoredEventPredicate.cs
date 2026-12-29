namespace PSEventViewer;

/// <summary>Reads the Where value of commands that query an event store.</summary>
internal static class StoredEventPredicate {
    internal static EventPredicateBuilder? BuilderFor(EventType[]? types) => types is not { Length: > 0 }
        ? null
        : EventStoreQuery.IsEnrichedGroupPolicySelection(types)
            ? EventReportSectionSchema.FromGroupPolicyAudit().CreatePredicateBuilder()
            : EventPredicateBuilder.ForTypes(types);

    internal static async Task<EventPredicate?> ResolveAsync(
        EventStore store,
        object? where,
        IReadOnlyList<string>? definitionNames,
        EventPredicateBuilder? builder,
        CancellationToken cancellationToken) {

        if (builder == null && PowerShellEventInput.Unwrap(where) is ScriptBlock) {
            IReadOnlyList<EventReportSectionSchema> schemas = await store.GetSchemasAsync(
                new EventStoreQuery { DefinitionNames = definitionNames },
                cancellationToken).ConfigureAwait(false);
            EventReportSectionSchema schema = schemas.Count == 1
                ? schemas[0]
                : throw new PSArgumentException(
                    "Stored script-block filters require exactly one discoverable schema. " +
                    $"The current stored selection exposes {schemas.Count} schemas. " +
                    "Name the kind of event, for example with -Type, before using -Where.");
            builder = EventPredicateBuilder.ForFields(
                schema.Name,
                schema.Columns.Select(static column => new KeyValuePair<string, Type>(
                    column.Name,
                    EventReportColumnSchema.ResolveValueTypeName(column.ValueTypeName))),
                schema.DisplayName,
                schema.Columns.ToDictionary(
                    static column => column.Name,
                    static column => column.Aliases ?? Array.Empty<string>(),
                    StringComparer.OrdinalIgnoreCase));
        }
        EventPredicate? predicate = PowerShellEventPredicateAdapter.Resolve(where, "Where", builder);
        return predicate != null && builder != null ? builder.Normalize(predicate) : predicate;
    }
}
