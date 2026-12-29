using System.Security.Cryptography;
using System.Text.Json;
using EventViewerX.Reporting;

namespace EventViewerX.Storage;

public sealed partial class EventStore {
    private static readonly string ObjectTypeName = EventReportColumnSchema.GetStableTypeName(typeof(object));
    private static readonly EventReportSectionSchema GroupPolicyAuditSchema = EventReportSectionSchema.FromGroupPolicyAudit();
    private static readonly IReadOnlyDictionary<string, EventTypeDefinition> BuiltInDefinitions =
        EventTypeCatalog.GetDefinitions().ToDictionary(
            static definition => definition.Name,
            StringComparer.OrdinalIgnoreCase);

    private EventReportSectionSchema[] NormalizeIncomingSchemas(
        IReadOnlyList<EventReportSectionSchema> schemas) {

        var normalized = new List<EventReportSectionSchema>(schemas.Count);
        var byName = new Dictionary<string, EventReportSectionSchema>(StringComparer.OrdinalIgnoreCase);
        foreach (EventReportSectionSchema supplied in schemas) {
            ValidateSchema(supplied);
            EventReportSectionSchema schema = CompleteBuiltInSchema(supplied);
            if (!byName.TryGetValue(schema.Name, out EventReportSectionSchema? existing)) {
                byName.Add(schema.Name, schema);
                normalized.Add(schema);
                continue;
            }
            if (existing.Kind == schema.Kind && schema.Kind != EventReportSectionKind.Custom) {
                EventReportSectionSchema merged = schema.Kind == EventReportSectionKind.Generic
                    ? MergeGenericSchemas(existing, schema)
                    : MergeBuiltInSchemas(existing, schema);
                int index = normalized.IndexOf(existing);
                normalized[index] = merged;
                byName[schema.Name] = merged;
                continue;
            }
            if (existing.Kind != schema.Kind ||
                !string.Equals(CreateSchemaHash(existing), CreateSchemaHash(schema), StringComparison.Ordinal)) {
                throw new InvalidDataException(
                    $"Incoming report contains conflicting schemas for definition '{existing.Name}'.");
            }
        }
        return normalized.ToArray();
    }

    /// <param name="schema">Schema to check.</param>
    /// <param name="stored">
    /// The schema comes from this store. Another version of the library wrote it, so it can name a type that this version
    /// does not have, or have a custom name that this version uses itself. Its rows stay readable.
    /// </param>
    private void ValidateSchema(EventReportSectionSchema schema, bool stored = false) {
        if (string.IsNullOrWhiteSpace(schema.Name)) {
            throw new InvalidDataException("Incoming report contains a schema without a name.");
        }
        if (!Enum.IsDefined(typeof(EventReportSectionKind), schema.Kind)) {
            throw new InvalidDataException(
                $"Incoming schema '{schema.Name}' contains an undefined section kind.");
        }
        if (schema.Kind == EventReportSectionKind.Generic &&
            !string.Equals(schema.Name, "Generic", StringComparison.OrdinalIgnoreCase)) {
            throw new InvalidDataException("The generic stored schema must use the stable name 'Generic'.");
        }
        if (schema.Kind != EventReportSectionKind.Generic &&
            string.Equals(schema.Name, "Generic", StringComparison.OrdinalIgnoreCase)) {
            throw new InvalidDataException("The stable definition name 'Generic' is reserved for generic event rows.");
        }
        if (!stored && schema.Kind == EventReportSectionKind.Custom &&
            (BuiltInDefinitions.ContainsKey(schema.Name) ||
             string.Equals(schema.Name, "EventStoreSummary", StringComparison.OrdinalIgnoreCase))) {
            throw new InvalidDataException(
                $"Custom definition '{schema.Name}' collides with a reserved EventViewerX definition.");
        }
        if (!stored && schema.Kind == EventReportSectionKind.Typed) {
            if (!BuiltInDefinitions.TryGetValue(schema.Name, out EventTypeDefinition? definition) ||
                definition.IsComposite) {
                throw new InvalidDataException(
                    $"Typed schema '{schema.Name}' must identify one built-in leaf EventViewerX definition.");
            }
            if (!SharesColumns(schema, EventReportSectionSchema.FromType(definition.Type))) {
                throw new InvalidDataException(
                    $"Typed schema '{schema.Name}' does not match the built-in EventViewerX report contract.");
            }
        }
        string[] duplicateColumns = schema.Columns
            .GroupBy(static column => column.Name, StringComparer.OrdinalIgnoreCase)
            .Where(static group => group.Count() > 1)
            .Select(static group => group.Key)
            .ToArray();
        if (duplicateColumns.Length > 0) {
            throw new InvalidDataException(
                $"Incoming schema '{schema.Name}' contains duplicate case-insensitive columns: " +
                string.Join(", ", duplicateColumns) + ".");
        }
        var identities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < schema.Columns.Count; index++) {
            EventReportColumnSchema column = schema.Columns[index];
            if (!identities.Add(column.Name)) {
                continue;
            }
            IReadOnlyList<string> aliases = column.Aliases ?? Array.Empty<string>();
            if (aliases.Any(static alias => string.IsNullOrWhiteSpace(alias))) {
                throw new InvalidDataException(
                    $"Incoming schema '{schema.Name}' column '{column.Name}' contains an empty alias.");
            }
            foreach (string alias in aliases) {
                if (!identities.Add(alias.Trim())) {
                    throw new InvalidDataException(
                        $"Incoming schema '{schema.Name}' contains duplicate field or alias '{alias.Trim()}'.");
                }
            }
        }
    }

    /// <summary>
    /// Built-in types gain and lose columns between versions. A report of another version, such as one read from an older
    /// store, therefore only has to agree on the columns that both have.
    /// </summary>
    private bool SharesColumns(EventReportSectionSchema schema, EventReportSectionSchema other) {
        Dictionary<string, string> known = other.Columns.ToDictionary(
            static column => column.Name,
            static column => column.ValueTypeName,
            StringComparer.OrdinalIgnoreCase);
        EventReportColumnSchema[] shared = schema.Columns.Where(column => known.ContainsKey(column.Name)).ToArray();
        return shared.Length > 0 && shared.All(column =>
            _serialization.NormalizeTypeName(column.ValueTypeName) is string type &&
            (type == ObjectTypeName || type == _serialization.NormalizeTypeName(known[column.Name])));
    }

    /// <summary>Gives a built-in schema of another version the columns of this version, and keeps those it has in addition.</summary>
    private EventReportSectionSchema CompleteBuiltInSchema(EventReportSectionSchema schema) {
        if (schema.Kind != EventReportSectionKind.Typed) {
            return schema;
        }
        EventReportSectionSchema current = BuiltInDefinitions.TryGetValue(schema.Name, out EventTypeDefinition? definition) &&
                                           !definition.IsComposite
            ? EventReportSectionSchema.FromType(definition.Type)
            : new EventReportSectionSchema {
                Name = schema.Name,
                DisplayName = schema.DisplayName,
                Description = schema.Description,
                Kind = schema.Kind
            };
        return MergeBuiltInSchemas(current, schema);
    }

    /// <summary>
    /// Adds the columns that only <paramref name="other"/> has. Rows of both forms stay in one section, where a column that
    /// a row does not have is null.
    /// </summary>
    private EventReportSectionSchema MergeBuiltInSchemas(EventReportSectionSchema current, EventReportSectionSchema other) {
        Dictionary<string, EventReportColumnSchema> others = other.Columns.ToDictionary(
            static column => column.Name, StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(
            current.Columns.Concat(other.Columns).Select(static column => column.Name),
            StringComparer.OrdinalIgnoreCase);
        var columns = new List<EventReportColumnSchema>(names.Count);
        foreach (EventReportColumnSchema column in current.Columns) {
            bool shared = others.TryGetValue(column.Name, out EventReportColumnSchema? stored);
            others.Remove(column.Name);
            columns.Add(CreateColumn(column, shared ? CombineTypes(column.ValueTypeName, stored!.ValueTypeName) : column.ValueTypeName));
        }
        foreach (EventReportColumnSchema column in other.Columns.Where(column => others.ContainsKey(column.Name))) {
            // The type of a column that is gone can be gone too. Its values are then read as they are stored.
            columns.Add(CreateColumn(column, _serialization.ResolveType(column.ValueTypeName) == typeof(object)
                ? ObjectTypeName
                : column.ValueTypeName));
        }
        return new EventReportSectionSchema {
            Name = current.Name,
            DisplayName = current.DisplayName,
            Description = current.Description,
            Kind = current.Kind,
            Columns = columns
        };

        // An alias that is a column in the other version would name two columns.
        EventReportColumnSchema CreateColumn(EventReportColumnSchema column, string type) => new() {
            Name = column.Name,
            DisplayName = column.DisplayName,
            ValueTypeName = type,
            Aliases = (column.Aliases ?? Array.Empty<string>()).Where(names.Add).ToArray()
        };
    }

    /// <summary>One type that holds the values of both. Values of unrelated types are read as they are stored.</summary>
    private string CombineTypes(string current, string other) {
        if (string.Equals(_serialization.NormalizeTypeName(current), _serialization.NormalizeTypeName(other), StringComparison.Ordinal)) {
            return current;
        }
        Type currentType = _serialization.ResolveType(current);
        Type otherType = _serialization.ResolveType(other);
        return Nullable.GetUnderlyingType(currentType) == otherType ? current
            : Nullable.GetUnderlyingType(otherType) == currentType ? other
            : ObjectTypeName;
    }

    /// <summary>
    /// Whether a new version of a definition extends the stored one. That is so for the types of this library, and the
    /// Group Policy audit is one although it is stored as a custom definition. Definitions of users are compared strictly.
    /// </summary>
    private bool ExtendsStoredSchema(EventReportSectionSchema schema, EventReportSectionSchema stored) =>
        schema.Kind == EventReportSectionKind.Typed ||
        string.Equals(schema.Name, GroupPolicyAuditSchema.Name, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(CreateSchemaHash(schema), CreateSchemaHash(GroupPolicyAuditSchema), StringComparison.Ordinal) &&
        SharesColumns(stored, schema);

    private static EventReportSectionSchema MergeGenericSchemas(
        EventReportSectionSchema existing,
        EventReportSectionSchema incoming) {

        var columns = new List<EventReportColumnSchema>();
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (EventReportColumnSchema column in existing.Columns.Concat(incoming.Columns)) {
            if (known.Add(column.Name)) {
                columns.Add(new EventReportColumnSchema {
                    Name = column.Name,
                    DisplayName = column.DisplayName,
                    ValueTypeName = column.ValueTypeName,
                    Aliases = column.Aliases?.ToArray() ?? Array.Empty<string>()
                });
            }
        }
        return new EventReportSectionSchema {
            Name = existing.Name,
            DisplayName = string.IsNullOrWhiteSpace(incoming.DisplayName)
                ? existing.DisplayName
                : incoming.DisplayName,
            Description = string.IsNullOrWhiteSpace(incoming.Description)
                ? existing.Description
                : incoming.Description,
            Kind = EventReportSectionKind.Generic,
            Columns = columns
        };
    }

    private EventReportSectionSchema DeserializeStoredSchema(StoredDefinitionSchema definition) {
        return DeserializeStoredSchema(definition.Name, definition.Json);
    }

    private EventReportSectionSchema DeserializeStoredSchema(string definitionName, string json) {
        try {
            EventReportSectionSchema? schema = EventJson.Deserialize<EventReportSectionSchema>(
                json,
                JsonOptions);
            if (schema == null) {
                throw new InvalidDataException($"Stored definition '{definitionName}' has an invalid schema.");
            }
            if (!Enum.IsDefined(typeof(EventReportSectionKind), schema.Kind) ||
                schema.Columns == null ||
                schema.Columns.Any(static column => column == null || string.IsNullOrWhiteSpace(column.Name))) {
                throw new InvalidDataException($"Stored definition '{definitionName}' has an invalid schema.");
            }
            if (schema.Kind != EventReportSectionKind.Generic) {
                string? duplicate = schema.Columns
                    .GroupBy(static column => column.Name, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault(static group => group.Count() > 1)?.Key;
                if (duplicate != null) {
                    throw new InvalidDataException(
                        $"Stored definition '{definitionName}' contains duplicate case-insensitive column '{duplicate}'.");
                }
            }
            schema.Name = definitionName;
            schema.DisplayName = string.IsNullOrWhiteSpace(schema.DisplayName)
                ? definitionName
                : schema.DisplayName.Trim();
            schema.Description = schema.Description?.Trim() ?? string.Empty;
            foreach (EventReportColumnSchema column in schema.Columns) {
                column.Name = column.Name.Trim();
                column.DisplayName = string.IsNullOrWhiteSpace(column.DisplayName)
                    ? column.Name
                    : column.DisplayName.Trim();
                column.ValueTypeName = _serialization.NormalizeTypeName(column.ValueTypeName);
                column.Aliases = (column.Aliases ?? Array.Empty<string>())
                    .Where(static alias => !string.IsNullOrWhiteSpace(alias))
                    .Select(static alias => alias.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
            }
            ValidateSchema(schema, stored: true);
            return schema.Kind == EventReportSectionKind.Generic
                ? MergeGenericSchemas(schema, schema)
                : CompleteBuiltInSchema(schema);
        } catch (JsonException exception) {
            throw new InvalidDataException(
                $"Stored definition '{definitionName}' has an invalid schema.",
                exception);
        }
    }

    private string CreateSchemaHash(EventReportSectionSchema schema) {
        if (schema.Kind == EventReportSectionKind.Generic) {
            return "generic-dynamic-v1";
        }
        string identity = string.Join("\0", new[] {
            ((int)schema.Kind).ToString(CultureInfo.InvariantCulture)
        }.Concat(schema.Columns.SelectMany(column => new[] {
            column.Name,
            _serialization.NormalizeTypeName(column.ValueTypeName),
            string.Join(",", (column.Aliases ?? Array.Empty<string>())
                .OrderBy(static alias => alias, StringComparer.OrdinalIgnoreCase))
        })));
        using SHA256 sha256 = SHA256.Create();
        byte[] hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(identity));
        return string.Concat(hash.Select(static value => value.ToString("x2", CultureInfo.InvariantCulture)));
    }

    private bool HasEquivalentSchema(string json, string expectedHash) {
        try {
            EventReportSectionSchema? schema = EventJson.Deserialize<EventReportSectionSchema>(json, JsonOptions);
            return schema != null &&
                   string.Equals(CreateSchemaHash(schema), expectedHash, StringComparison.Ordinal);
        } catch (JsonException) {
            return false;
        }
    }

    private sealed class StoredDefinitionSchema {
        internal StoredDefinitionSchema(string name, string hash, string json) {
            Name = name;
            Hash = hash;
            Json = json;
        }

        internal string Name { get; }
        internal string Hash { get; }
        internal string Json { get; }
    }
}
