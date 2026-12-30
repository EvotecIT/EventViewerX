using static EventViewerX.Reporting.EventIssueContext;

namespace EventViewerX.Reporting;

/// <summary>Tells accounts with the same name in different domains apart, however each event writes the domain.</summary>
internal sealed class EventAccountNames {
    private static readonly string[] Fields = { "UserAffected", "ObjectAffected", "AccountName", "TargetUserName", "SubjectUserName", "Who" };
    private static readonly string[] SignInFields = Fields.Where(static field => field is not ("SubjectUserName" or "Who")).ToArray();
    private readonly HashSet<string> _shortDomains = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _shortNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<string>> _domains = new(StringComparer.OrdinalIgnoreCase);

    internal EventAccountNames(IEnumerable<EventReportRow> rows) {
        (string Name, string? Domain)[] accounts = rows.Where(IsSignInEvent).Select(Read).Where(static account => account.Domain != null).ToArray();
        _shortDomains.UnionWith(accounts.Select(static account => account.Domain!).Where(static domain => domain.IndexOf('.') < 0));
        foreach (IGrouping<string, string> alias in accounts.Select(static account => account.Domain!).Where(static domain => domain.IndexOf('.') >= 0)
                     .Distinct(StringComparer.OrdinalIgnoreCase).GroupBy(Alias, StringComparer.OrdinalIgnoreCase)) {
            // "corp.example.com" has a better claim to CORP than "eu.corp.example.com". Two equal claims leave the short name open.
            string[] domains = alias.ToArray();
            string[] claims = domains.Length == 1 ? domains : domains.Where(domain => domain.StartsWith(alias.Key + ".", StringComparison.OrdinalIgnoreCase)).ToArray();
            foreach (string domain in domains) {
                _shortNames[domain] = (claims.Length == 1 && domain == claims[0] ? alias.Key : domain).ToUpperInvariant();
            }
        }
        foreach ((string name, string? domain) in accounts) {
            if (!_domains.TryGetValue(name, out HashSet<string>? domains)) {
                _domains[name] = domains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }
            domains.Add(ShortDomain(domain!));
        }
    }

    /// <summary>The same for every event of one account. The domain is missing when the events name several and this one names none.</summary>
    internal string Key(EventReportRow row) {
        (string name, string? domain) = Read(row);
        return name + "\0" + Domain(name, domain);
    }

    /// <summary>The account name, with its domain when another domain has an account of that name.</summary>
    internal string Label(EventReportRow row) {
        (string name, string? domain) = Read(row);
        string known = Domain(name, domain);
        return known.Length > 0 && IsShared(name) ? known + "\\" + name : name;
    }

    /// <summary>The name a problem about this account needs when the event's own text would mix accounts up.</summary>
    internal string? Subject(EventReportRow row) => row.EventId == 4740 || IsShared(Read(row).Name) ? Label(row) : null;

    private bool IsShared(string name) => _domains.TryGetValue(name, out HashSet<string>? domains) && domains.Count > 1;

    private string Domain(string name, string? domain) => domain != null ? ShortDomain(domain)
        : _domains.TryGetValue(name, out HashSet<string>? domains) && domains.Count == 1 ? domains.First()
        : string.Empty;

    // Kerberos events write "corp.example.com" where others write "CORP".
    private string ShortDomain(string domain) => _shortNames.TryGetValue(domain, out string? known) ? known
        : (domain.IndexOf('.') < 0 ? domain : Alias(domain)).ToUpperInvariant();

    private string Alias(string domain) {
        string[] labels = domain.Split('.');
        return labels.FirstOrDefault(_shortDomains.Contains) ?? labels[0];
    }

    private static bool IsSignInEvent(EventReportRow row) => EventIssueCatalog.IsUnprotectedLdap(row)
        || row.EventId is 4624 or 4625 or 4740 or 4767 or 4768 or 4769 or 4771 or 4776 or 6272 or 6273
        && row.Provider.Equals(EventIssueCatalog.Security, StringComparison.OrdinalIgnoreCase);

    private static (string Name, string? Domain) Read(EventReportRow row) {
        if (EventIssueCatalog.IsUnprotectedLdap(row) && Field(row, "NoNameA1") is { } client) {
            // A raw LDAP record has no field names.
            return Split(client);
        }
        // Who asked for a sign-in is not who signed in. Only the events of a RADIUS server name the user as the subject.
        string? field = (IsSignInEvent(row) && row.EventId is not (6272 or 6273) ? SignInFields : Fields).FirstOrDefault(candidate => Field(row, candidate) != null);
        if (field == null) {
            return ("Not recorded", null);
        }
        (string name, string? domain) = Split(Field(row, field)!);
        if (row.EventId == 4740) {
            // A lockout names the calling computer where other events name the domain. The controller that recorded it is in the right one.
            string? controller = EventIssueCatalog.Actor(row);
            return (name, controller == null ? null : Split(controller).Domain);
        }
        return (name, domain ?? field switch {
            "AccountName" => Field(row, "AccountDomain"),
            "TargetUserName" => Field(row, "TargetDomainName"),
            "SubjectUserName" => Field(row, "SubjectDomainName"),
            _ => null
        });
    }

    private static (string Name, string? Domain) Split(string account) {
        int slash = account.IndexOf('\\');
        if (slash >= 0) {
            string domain = account.Substring(0, slash);
            return (account.Substring(slash + 1), domain.Trim('.', '-', ' ').Length == 0 ? null : domain);
        }
        int at = account.IndexOf('@');
        return at > 0 && at < account.Length - 1 ? (account.Substring(0, at), account.Substring(at + 1))
            : (EventActivityBuilder.Name(account) ?? account, null);
    }
}
