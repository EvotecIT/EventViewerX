namespace EventViewerX.Rules.SQL;

/// <summary>Base for SQL Server events in the Application log. Every instance has its own provider name.</summary>
public abstract class SqlServerEvent : ProviderEventRule {
    private const string DefaultInstance = "MSSQLSERVER", NamedInstance = "MSSQL$";

    /// <summary>Initializes a projection from the original event snapshot.</summary>
    protected SqlServerEvent(EventObject source, string typeName) : base(source, typeName) {
        Instance = source.ProviderName.StartsWith(NamedInstance, StringComparison.OrdinalIgnoreCase)
            ? source.ProviderName.Substring(NamedInstance.Length) : DefaultInstance;
    }

    /// <inheritdoc />
    public override string LogName => "Application";
    /// <summary>SQL Server instance. The default instance is MSSQLSERVER.</summary>
    public string Instance;

    /// <summary>Accepts the declared event IDs from any SQL Server instance.</summary>
    public override bool CanHandle(EventObject source) => source != null && EventIds.Contains(source.Id) && IsSqlServer(source);

    internal static bool IsSqlServer(EventObject source) => RuleHelpers.IsChannel(source, "Application") &&
        (RuleHelpers.IsProvider(source, DefaultInstance) || source.ProviderName.StartsWith(NamedInstance, StringComparison.OrdinalIgnoreCase));
}
