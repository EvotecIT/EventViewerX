using System.Globalization;
using static EventViewerX.Reporting.EventIssueContext;

namespace EventViewerX.Reporting;

/// <summary>Well-known Windows events with what they mean, what usually causes them and what to do.</summary>
/// <remarks>Only events with a documented meaning belong here. Everything else keeps the provider's own text.</remarks>
internal static partial class EventIssueCatalog {
    internal const string Security = "Microsoft-Windows-Security-Auditing";

    /// <summary>Rule results that already carry their own title, severity and explanation.</summary>
    internal static EventIssueDefinition DetectionFinding { get; } = new("detection", "Detections", EventReportIssueKind.Problem,
        string.Empty, Array.Empty<int>(), DescribeDetection);

    internal static bool TryFind(EventReportRow row, out EventIssueDefinition? definition, out bool related) {
        if (Rules.Index.TryGetValue(Key(row.Provider, row.EventId), out List<(EventIssueDefinition Definition, bool Related)>? candidates)) {
            foreach ((EventIssueDefinition candidate, bool candidateRelated) in candidates) {
                if (candidate.Filter == null || candidate.Filter(row)) {
                    definition = candidate;
                    related = candidateRelated;
                    return true;
                }
            }
        }
        definition = null;
        related = false;
        return false;
    }

    internal static void DescribeUnrecognized(EventIssueContext events, EventIssueText text, byte level, string? name) {
        EventReportRow latest = events.Rows[0];
        string id = latest.EventId.ToString(CultureInfo.InvariantCulture);
        (string kind, EventDetectionSeverity severity) = level switch {
            1 => ("critical event", EventDetectionSeverity.High),
            2 => ("error", EventDetectionSeverity.Medium),
            _ => ("warning", EventDetectionSeverity.Low)
        };
        text.Severity = severity;
        text.Title = name == null
            ? $"{FriendlyProvider(latest.Provider)} logged {kind} {id} {events.Times}{events.OnComputers}"
            : $"{name}: logged {events.Times}{events.OnComputers}";
        text.Fact("Latest message", Shorten(latest.Message, 400));
        text.Fact("Provider", latest.Provider);
        text.Fact("Event ID", id);
        text.Step("Read the latest message. There is no built-in explanation for this event yet.");
        text.Step("Check what changed on the computer shortly before the first occurrence.");
    }

    internal static string FriendlyProvider(string provider) {
        if (string.IsNullOrWhiteSpace(provider)) {
            return "Unknown source";
        }
        const string prefix = "Microsoft-Windows-";
        return provider.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && provider.Length > prefix.Length
            ? provider.Substring(prefix.Length)
            : provider;
    }

    /// <summary>What a routine, informational event records.</summary>
    internal static string? ActivityName(EventReportRow row) => (row.Provider, row.EventId) switch {
        (Security, 4723) when row.AuditSucceeded == false => "Password changes that failed",
        (Security, 4724) when row.AuditSucceeded == false => "Password resets that failed",
        (Security, 4624) => "Successful sign-ins",
        (Security, 4634 or 4647) => "Sign-outs",
        (Security, 4648) => "Sign-ins with other credentials",
        (Security, 4672) => "Sign-ins with administrative rights",
        (Security, 4688) => "Programs started",
        (Security, 4768) => "Kerberos sign-in tickets",
        (Security, 4769 or 4770) => "Kerberos service tickets",
        (Security, 4798 or 4799) => "Group membership lookups",
        (Security, 4776) => "NTLM credential checks",
        (ServiceControlManager, 7036) => "Services started or stopped",
        (ServiceControlManager, 7040) => "Service start type changed",
        ("EventLog", 6005) => "Windows started",
        ("EventLog", 6006) => "Windows shut down cleanly",
        ("EventLog", 6013) => "Uptime records",
        ("User32", 1074) => "Planned restarts and shutdowns",
        (WindowsUpdateClient, 19) => "Updates installed",
        ("Windows Error Reporting", 1001) => "Windows Error Reporting records",
        _ => row.Type switch {
            nameof(EventType.NetworkAccessAuthenticationPolicy) => "Network access decisions",
            nameof(EventType.OSStartup) or nameof(EventType.OSStartupSecurity) => "Windows started",
            nameof(EventType.OSShutdown) => "Windows shut down cleanly",
            nameof(EventType.ADUserCreateChange) or nameof(EventType.ADUserStatus) or nameof(EventType.ADUserChangeDetailed) => "User account changes",
            nameof(EventType.ADComputerCreateChange) or nameof(EventType.ADComputerChangeDetailed) => "Computer account changes",
            nameof(EventType.ADGroupChange) or nameof(EventType.ADGroupChangeDetailed) or nameof(EventType.ADGroupMembershipChange) => "Group changes",
            nameof(EventType.ADGroupPolicyChanges) or nameof(EventType.ADGroupPolicyEdits) or nameof(EventType.ADGroupPolicyLinks)
                or nameof(EventType.ADGroupPolicyChangesDetailed) => "Group Policy changes",
            nameof(EventType.ADOrganizationalUnitChangeDetailed) or nameof(EventType.ADOtherChangeDetailed) => "Directory object changes",
            _ => null
        }
    };

    private static void DescribeDetection(EventIssueContext events, EventIssueText text) {
        EventReportRow latest = events.Rows[0];
        text.Severity = events.Rows.Max(static row => Enum.TryParse(Field(row, nameof(EventDetectionFinding.Severity)), ignoreCase: true, out EventDetectionSeverity severity)
            ? severity
            : EventDetectionSeverity.Medium);
        text.Title = Field(latest, nameof(EventDetectionFinding.Title)) ?? events.Subject ?? "Detection rule matched";
        if (events.Count > 1) {
            text.Title += " (" + events.Times + ")";
        }
        text.Impact = Field(latest, nameof(EventDetectionFinding.Explanation)) ?? string.Empty;
        text.Fact("Result", events.Summary(new[] { nameof(EventDetectionFinding.Status) }));
        text.Fact("Supporting events", events.Summary(new[] { "EvidenceCount" }));
        text.Fact("Rule", events.Subject);
        if (Field(latest, nameof(EventDetectionFinding.FalsePositives)) is { } expected) {
            text.Fact("Can be expected when", expected);
            text.Step("Rule out the expected cases listed in the evidence.");
        }
        text.Step("Review the supporting events and confirm who or what was responsible.");
    }

    private static string Shorten(string? value, int maximum) {
        string text = string.Join(" ", (value ?? string.Empty).Split(new[] { ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries));
        return text.Length <= maximum ? text : text.Substring(0, maximum - 1).TrimEnd() + "…";
    }

    /// <summary>"DOMAIN\user" from raw account and domain fields, or the projected "Who" or "Actor".</summary>
    internal static string? Actor(EventReportRow row) {
        if (Field(row, "Who", "Actor") is { } who) {
            return who;
        }
        string? user = Field(row, "SubjectUserName");
        string? domain = Field(row, "SubjectDomainName");
        return user == null || domain == null ? user : domain + "\\" + user;
    }

    private static string? Actors(EventIssueContext events) {
        string[] actors = events.Rows.Select(Actor).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return actors.Length == 0 ? null : List(actors);
    }

    private static string List(IReadOnlyList<string> values, int maximum = 4) => values.Count > maximum
        ? string.Join(", ", values.Take(maximum)) + " and " + Number(values.Count - maximum) + " more"
        : string.Join(", ", values);

    /// <summary>"cn=Finance,ou=Groups,dc=…" becomes "Finance"; anything else stays as it is.</summary>
    internal static string LeafName(string name) {
        int equals = name.IndexOf('=');
        if (equals is < 1 or > 4) {
            return name;
        }
        int comma = equals;
        do {
            comma = name.IndexOf(',', comma + 1);
        } while (comma > 0 && name[comma - 1] == '\\');
        return (comma < 0 ? name.Substring(equals + 1) : name.Substring(equals + 1, comma - equals - 1)).Replace("\\,", ",");
    }

    internal static string FileName(string path) => path.Substring(path.LastIndexOfAny(new[] { '\\', '/' }) + 1);

    private static string? NormalizeHex(string? value) {
        if (value == null) {
            return null;
        }
        string text = value.Trim().ToLowerInvariant();
        // Typed records keep the name in front of the code: "KdcErrPreauthFailed (0x00000018)".
        int code = text.EndsWith(")", StringComparison.Ordinal) ? text.LastIndexOf("(0x", StringComparison.Ordinal) : -1;
        if (code >= 0) {
            text = text.Substring(code + 1, text.Length - code - 2);
        }
        return text.StartsWith("0x", StringComparison.Ordinal) ? text.Substring(2) : text;
    }

    private static string Capitalize(string value) => char.ToUpperInvariant(value[0]) + value.Substring(1);

    private static string Key(string provider, int eventId) => provider + "\0" + eventId.ToString(CultureInfo.InvariantCulture);

    private static EventIssueDefinition Problem(string id, string area, string provider, int[] eventIds, Action<EventIssueContext, EventIssueText> describe) =>
        new(id, area, EventReportIssueKind.Problem, provider, eventIds, describe);

    private static EventIssueDefinition Change(string id, string area, string provider, int[] eventIds, Action<EventIssueContext, EventIssueText> describe) =>
        new(id, area, EventReportIssueKind.Change, provider, eventIds, describe);

    // A nested type so the rules are built after every static field they read, whichever file declares it.
    private static class Rules {
        internal static readonly Dictionary<string, List<(EventIssueDefinition Definition, bool Related)>> Index = Build();

        private static Dictionary<string, List<(EventIssueDefinition Definition, bool Related)>> Build() {
            var index = new Dictionary<string, List<(EventIssueDefinition Definition, bool Related)>>(StringComparer.OrdinalIgnoreCase);
            foreach (EventIssueDefinition definition in ApplicationRules().Concat(ServiceRules()).Concat(WindowsRules())
                         .Concat(NetworkRules()).Concat(DirectoryRules()).Concat(SecurityRules())) {
                foreach ((string provider, int eventId, bool related) in definition.Sources) {
                    string key = Key(provider, eventId);
                    if (!index.TryGetValue(key, out List<(EventIssueDefinition Definition, bool Related)>? definitions)) {
                        index[key] = definitions = new List<(EventIssueDefinition Definition, bool Related)>();
                    }
                    definitions.Add((definition, related));
                }
            }
            return index;
        }
    }
}
