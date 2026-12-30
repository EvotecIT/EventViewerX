using System.Globalization;

namespace EventViewerX.Rules;

/// <summary>Base for events that one provider writes to one log: computer, time, matching and careful reading of values.</summary>
public abstract class ProviderEventRule : EventRuleBase {
    /// <summary>Initializes a projection from the original event snapshot.</summary>
    protected ProviderEventRule(EventObject source, string typeName) : base(source) {
        TypeName = typeName;
        Computer = source.ComputerName;
        When = source.TimeCreated;
    }

    /// <summary>Computer that emitted the event.</summary>
    public string Computer;
    /// <summary>Time the event was recorded.</summary>
    public DateTime When;

    /// <summary>Accepts only the declared event IDs, providers and original channel.</summary>
    public override bool CanHandle(EventObject source) => source != null &&
        EventIds.Contains(source.Id) && RuleHelpers.IsChannel(source, LogName) &&
        ProviderNames.Any(provider => RuleHelpers.IsProvider(source, provider));

    /// <summary>Reads a nonnegative decimal counter or millisecond duration; missing and invalid values remain unknown.</summary>
    protected long? Number(params string[] keys) => long.TryParse(Value(keys),
        NumberStyles.None, CultureInfo.InvariantCulture, out long value) ? value : null;

    /// <summary>Reads a Windows boolean without treating missing values as false.</summary>
    protected bool? Boolean(string key) => Value(key) switch {
        "true" or "True" or "1" => true,
        "false" or "False" or "0" => false,
        _ => null
    };

    /// <summary>Reads the first value that says something. Windows writes a dash, NULL or (NULL) where it has none.</summary>
    protected string Text(params string[] keys) {
        foreach (string key in keys) {
            string value = Value(key).Trim();
            if (value.Length > 0 && value != "-" && !value.Trim('(', ')').Equals("NULL", StringComparison.OrdinalIgnoreCase)) { return value; }
        }
        return string.Empty;
    }

    /// <summary>Writes an account as DOMAIN\name, unless one part is missing or the name already has a domain.</summary>
    protected static string Account(string name, string domain) =>
        name.Length == 0 || domain.Length == 0 || name.IndexOf('\\') >= 0 || name.IndexOf('@') >= 0 ? name : domain + "\\" + name;

    /// <summary>Reads the account that wrote the event. Only system accounts get a name; looking others up could wait for a domain controller.</summary>
    protected string SourceAccount() => SourceEvent.UserIdText switch {
        "S-1-5-18" => "NT AUTHORITY\\SYSTEM",
        "S-1-5-19" => "NT AUTHORITY\\LOCAL SERVICE",
        "S-1-5-20" => "NT AUTHORITY\\NETWORK SERVICE",
        string sid => sid,
        null => string.Empty
    };
}
