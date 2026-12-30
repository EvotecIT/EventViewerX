namespace EventViewerX.Rules.SQL;

/// <summary>A SQL Server database is damaged, full, offline or slow to grow, or a check found errors in it.</summary>
public sealed class SqlDatabaseProblem : SqlServerEvent {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 823, 824, 825, 832, 1101, 1105, 3414, 5144, 5145, 8957, 9001, 9002 };
    /// <inheritdoc />
    public override EventType Type => EventType.SqlDatabaseProblem;

    /// <summary>Damaged, ReadRetried, MemoryDamage, Full, LogFull, RecoveryFailed, LogUnavailable, GrowthFailed, GrowthSlow or CheckFoundErrors.</summary>
    public string Problem;
    /// <summary>Database, when the event names it.</summary>
    public string Database;
    /// <summary>Database file or filegroup.</summary>
    public string File;
    /// <summary>Error, or what keeps the log from being reused.</summary>
    public string Reason;
    /// <summary>Time that growing the file took.</summary>
    public long? DurationMilliseconds;
    /// <summary>Errors that DBCC found.</summary>
    public long? ErrorsFound;

    /// <summary>SQL Server writes event 8957 after every check. The ones without errors are no problem.</summary>
    public override bool CanHandle(EventObject source) => base.CanHandle(source) &&
        (source.Id != 8957 || long.TryParse(source.GetDataValueOrEmpty("NoNameA7"), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long errors) && errors > 0);

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public SqlDatabaseProblem(EventObject source) : base(source, nameof(SqlDatabaseProblem)) {
        Problem = source.Id switch { 823 or 824 => "Damaged", 825 => "ReadRetried", 832 => "MemoryDamage", 1101 or 1105 => "Full", 3414 => "RecoveryFailed", 5144 => "GrowthFailed", 5145 => "GrowthSlow", 8957 => "CheckFoundErrors", 9001 => "LogUnavailable", 9002 => "LogFull", _ => string.Empty };
        Database = source.Id switch { 1101 or 3414 or 9001 or 9002 => Value("NoNameA0"), 1105 => Value("NoNameA2"), 5144 or 5145 => Value("NoNameA1"), 8957 => Value("NoNameA2"), _ => string.Empty };
        File = source.Id switch { 823 => Value("NoNameA3"), 824 => Value("NoNameA5"), 825 or 5144 or 5145 => Value("NoNameA0"), 832 => Value("NoNameA3"), 1101 => Value("NoNameA1"), 1105 => Value("NoNameA3"), _ => string.Empty };
        Reason = source.Id switch { 823 or 824 => Value("NoNameA0"), 825 => Value("NoNameA3"), 9002 => Value("NoNameA1"), _ => string.Empty };
        DurationMilliseconds = source.Id is 5144 or 5145 ? Number("NoNameA2") : null;
        ErrorsFound = source.Id == 8957 ? Number("NoNameA7") : null;
    }
}
