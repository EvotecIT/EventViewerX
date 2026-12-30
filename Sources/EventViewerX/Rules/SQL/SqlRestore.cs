namespace EventViewerX.Rules.SQL;

/// <summary>A SQL Server database or log was restored.</summary>
public sealed class SqlRestore : SqlServerEvent {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 18267, 18268 };
    /// <inheritdoc />
    public override EventType Type => EventType.SqlRestore;

    /// <summary>Database or Log.</summary>
    public string Kind;
    /// <summary>Database that was restored.</summary>
    public string Database;
    /// <summary>Where it was read from.</summary>
    public string Device;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public SqlRestore(EventObject source) : base(source, nameof(SqlRestore)) {
        Kind = source.Id switch { 18267 => "Database", 18268 => "Log", _ => string.Empty };
        Database = Value("NoNameA0");
        Device = Value("NoNameA6");
    }
}
