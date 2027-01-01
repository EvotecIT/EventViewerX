using System.Text.RegularExpressions;

namespace EventViewerX.Rules.SQL;

/// <summary>SQL Server finished a backup, or it failed.</summary>
public sealed class SqlBackup : SqlServerEvent {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 18264, 18265, 18266, 18270, 18276, 3041, 18204, 18210 };
    /// <inheritdoc />
    public override EventType Type => EventType.SqlBackup;

    /// <summary>Database, Log, File, Differential or FileDifferential. A failed backup names its command instead.</summary>
    public string Kind;
    /// <summary>Whether the backup finished.</summary>
    public bool Succeeded;
    /// <summary>Database, when the event names it.</summary>
    public string Database;
    /// <summary>Command that failed.</summary>
    public string Command;
    /// <summary>Where the backup was written.</summary>
    public string Device;
    /// <summary>Operating system error behind a failure.</summary>
    public string Error;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public SqlBackup(EventObject source) : base(source, nameof(SqlBackup)) {
        Kind = source.Id switch { 18264 => "Database", 18265 => "Log", 18266 => "File", 18270 => "Differential", 18276 => "FileDifferential", _ => string.Empty };
        Succeeded = source.Id is 18264 or 18265 or 18266 or 18270 or 18276;
        Database = Succeeded ? Value("NoNameA0") : DatabaseOf(Value("NoNameA0"));
        Command = source.Id == 3041 ? Value("NoNameA0") : string.Empty;
        Device = source.Id switch { 18264 => Value("NoNameA7"), 18265 or 18266 or 18276 => Value("NoNameA6"), 18270 => Value("NoNameA8"), 18204 => Value("NoNameA1"), 18210 => Value("NoNameA2"), _ => string.Empty };
        Error = source.Id is 18204 or 18210 ? Value("NoNameA3") : string.Empty;
    }

    // The command starts with BACKUP DATABASE name or BACKUP LOG name.
    private static string DatabaseOf(string command) {
        Match match = Regex.Match(command, @"^\s*BACKUP\s+(?:DATABASE|LOG)\s+(?:\[(?<name>(?:[^\]]|\]\])+)\]|""(?<quoted>(?:[^""]|"""")+)""|(?<name>[^\s;]+))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (match.Groups["quoted"].Success) { return match.Groups["quoted"].Value.Replace("\"\"", "\""); }
        return match.Success ? match.Groups["name"].Value.Replace("]]", "]") : string.Empty;
    }
}
