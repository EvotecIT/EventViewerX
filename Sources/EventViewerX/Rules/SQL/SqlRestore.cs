namespace EventViewerX.Rules.SQL;

/// <summary>A SQL Server database, file or log was restored.</summary>
public sealed class SqlRestore : SqlServerEvent {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 18267, 18268, 18269, 18271, 18277 };
    /// <inheritdoc />
    public override EventType Type => EventType.SqlRestore;

    /// <summary>Database, Log, File, Differential or FileDifferential.</summary>
    public string Kind;
    /// <summary>Database that was restored.</summary>
    public string Database;
    /// <summary>Where it was read from.</summary>
    public string Device;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public SqlRestore(EventObject source) : base(source, nameof(SqlRestore)) {
        Kind = source.Id switch { 18267 => "Database", 18268 => "Log", 18269 => "File", 18271 => "Differential", 18277 => "FileDifferential", _ => string.Empty };
        Database = Value("NoNameA0");
        Device = Value(source.Id is 18269 or 18277 ? "NoNameA5" : "NoNameA6");
    }
}
