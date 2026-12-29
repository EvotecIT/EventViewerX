using System.Globalization;
using System.Text.RegularExpressions;
using static EventViewerX.Reporting.EventIssueContext;

namespace EventViewerX.Reporting;

internal static partial class EventActivityBuilder {
    private static readonly Regex LinkPattern = new(@"\[LDAP://(?<dn>[^;\]]+);(?<options>\d+)\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex GuidPattern = new(@"\{(?<id>[0-9A-Fa-f-]{36})\}", RegexOptions.CultureInvariant);

    private static EventReportAction DirectoryAction(EventReportRow row) {
        string? attribute = Field(row, "AttributeLDAPDisplayName", "FieldChanged", "AttributeName") ?? (row.Type == "ADGroupPolicyLinks" ? "gPLink" : null);
        string? path = Field(row, "ObjectDN", "User", "Group", "ComputerObject", "OrganizationalUnit", "LinkedTo", "GroupPolicyDisplayName",
            "ObjectDistinguishedName", "ObjectName", "NewObjectDN", "NewObjectDistinguishedName", "OldObjectDN", "OldObjectDistinguishedName")
            // Typed policy changes keep the distinguished name here.
            ?? (Field(row, "GpoName") is { } policyPath && policyPath.IndexOf('=') > 0 ? policyPath : null);
        EventReportArea area = string.Equals(attribute, "gPLink", StringComparison.OrdinalIgnoreCase) ? EventReportArea.GroupPolicy : AreaOf(row);
        string target = path == null ? "Not recorded" : EventIssueCatalog.LeafName(path);
        if (area == EventReportArea.GroupPolicy) {
            string? policy = Field(row, "GpoName", "GroupPolicyNameAtEventTime", "GroupPolicyCurrentName", "GroupPolicyLastKnownName");
            target = policy != null && !GuidPattern.IsMatch(policy) ? policy : target;
        }
        EventReportActionKind kind = row.EventId switch {
            5137 => EventReportActionKind.Created,
            5139 => EventReportActionKind.Moved,
            5141 => EventReportActionKind.Deleted,
            _ => EventReportActionKind.Changed
        };
        var action = new EventReportAction(area, kind, target, row) {
            TargetPath = path,
            Correlation = Field(row, "OpCorrelationID", "OperationCorrelationId")
        };
        if (kind == EventReportActionKind.Moved) {
            action.Setting = "Location";
            action.Before = Parent(Field(row, "OldObjectDN", "OldObjectDistinguishedName") ?? path);
            action.After = Parent(Field(row, "NewObjectDN", "NewObjectDistinguishedName", "FieldValue", "AttributeValue"));
            return action;
        }
        if (kind != EventReportActionKind.Changed) {
            action.Concern = kind == EventReportActionKind.Deleted ? DeletionConcern(row, area) : null;
            return action;
        }
        string? value = Field(row, "AttributeValue", "FieldValue");
        action.Attribute = attribute;
        action.IsRemoval = IsRemoval(row);
        if (area == EventReportArea.Groups && string.Equals(attribute, "member", StringComparison.OrdinalIgnoreCase)) {
            action.Kind = action.IsRemoval ? EventReportActionKind.MemberRemoved : EventReportActionKind.MemberAdded;
            action.Member = value == null ? null : EventIssueCatalog.LeafName(value);
            action.MemberPath = value;
            action.Concern = EventIssueCatalog.IsPrivilegedGroup(null, target) ? PrivilegedConcern(action.Kind) : null;
        } else if (action.IsRemoval) {
            action.Before = value;
        } else {
            action.After = value;
        }
        return action;
    }

    // Raw events carry the message code, typed ones its English text.
    private static bool IsRemoval(EventReportRow row) => Field(row, "OperationType") is { } operation
        && (operation.Contains("14675") || operation.IndexOf("Deleted", StringComparison.OrdinalIgnoreCase) >= 0);

    private static EventReportArea AreaOf(EventReportRow row) => (Field(row, "ObjectClass") ?? row.Type switch {
        "ADUserChangeDetailed" => "user",
        "ADGroupChangeDetailed" => "group",
        "ADComputerChangeDetailed" => "computer",
        "ADOrganizationalUnitChangeDetailed" => "organizationalUnit",
        _ => row.Type.IndexOf("GroupPolicy", StringComparison.OrdinalIgnoreCase) >= 0 ? "groupPolicyContainer" : string.Empty
    }).ToLowerInvariant() switch {
        "user" or "inetorgperson" or "msds-groupmanagedserviceaccount" => EventReportArea.Users,
        "group" => EventReportArea.Groups,
        "computer" => EventReportArea.Computers,
        "grouppolicycontainer" or "mswmi-som" => EventReportArea.GroupPolicy,
        _ => EventReportArea.Directory
    };

    private static string? DeletionConcern(EventReportRow row, EventReportArea area) => area == EventReportArea.GroupPolicy
        ? "Its settings stop applying everywhere it was linked."
        : row.Type == "ADOrganizationalUnitChangeDetailed" || string.Equals(Field(row, "ObjectClass"), "organizationalUnit", StringComparison.OrdinalIgnoreCase)
            ? "Anything still inside it was deleted with it."
            : null;

    private static void Explain(EventReportAction action) {
        string attribute = action.Attribute!;
        action.Setting = EventActionWording.SettingName(attribute);
        switch (attribute.ToLowerInvariant()) {
            case "useraccountcontrol" when EventActionWording.TryDescribeFlags(action.Before, action.After, out string added, out string removed):
                action.Before = removed.Length == 0 ? null : removed;
                action.After = added.Length == 0 ? null : added;
                action.Concern = EventActionWording.FlagConcern(added);
                return;
            case "versionnumber":
                DescribeVersion(action);
                return;
            case "ntsecuritydescriptor":
                // The security descriptor itself is unreadable; the raw event keeps it.
                action.Before = action.After = null;
                action.Concern = EventActionWording.SettingConcern(attribute, action.Area, added: true);
                return;
            case "pwdlastset":
                action.Before = PasswordLastSet(action.Before);
                action.After = PasswordLastSet(action.After);
                break;
            case "accountexpires":
            case "lockouttime":
                action.Before = FileTime(action.Before);
                action.After = FileTime(action.After);
                break;
            case "manager":
            case "managedby":
                action.Before = action.Before == null ? null : EventIssueCatalog.LeafName(action.Before);
                action.After = action.After == null ? null : EventIssueCatalog.LeafName(action.After);
                break;
        }
        action.Concern = EventActionWording.SettingConcern(attribute, action.Area, action.After != null);
    }

    // The upper half of a policy's version counts edits to its user settings, the lower half those to its computer settings.
    private static void DescribeVersion(EventReportAction action) {
        action.Setting = "Settings";
        if (!uint.TryParse(action.After, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint after)
            || !uint.TryParse(action.Before, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint before)) {
            action.Before = action.After = null;
            return;
        }
        bool user = after >> 16 != before >> 16;
        bool computer = (after & 0xFFFF) != (before & 0xFFFF);
        action.Setting = user && computer ? "Computer and user settings" : user ? "User settings" : "Computer settings";
        action.Before = Version(before);
        action.After = Version(after);

        string Version(uint value) => "Version " + (user && !computer ? value >> 16 : value & 0xFFFF).ToString(CultureInfo.InvariantCulture);
    }

    // Zero means the password has to be changed at the next sign-in, not that it was never set.
    private static string? PasswordLastSet(string? value) => value?.Trim() == "0" ? "Must change password at next logon" : FileTime(value);

    private static string? FileTime(string? value) {
        if (!long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long ticks)) {
            return value;
        }
        return ticks is 0 or long.MaxValue ? "Never"
            : ticks < 0 || ticks > DateTime.MaxValue.ToFileTimeUtc() ? value
            : DateTime.FromFileTimeUtc(ticks).ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);
    }

    private static IEnumerable<EventReportAction> Links(EventReportAction action) {
        Dictionary<string, (string Name, int Options)> before = ParseLinks(action, removed: true);
        Dictionary<string, (string Name, int Options)> after = ParseLinks(action, removed: false);
        string? scope = action.TargetPath?.StartsWith("DC=", StringComparison.OrdinalIgnoreCase) == true ? "It affects the whole domain."
            : action.Target.Equals("Domain Controllers", StringComparison.OrdinalIgnoreCase) ? "It affects every domain controller."
            : null;
        var result = new List<EventReportAction>();
        if (before.Count + after.Count > 1 && action.Evidence.Select(IsRemoval).Distinct().Count() == 1) {
            // Only one of the two lists was recorded. A single link is the change itself; which of several changed isn't known.
            action.Setting = "Linked policies";
            action.Before = Names(before);
            action.After = Names(after);
            action.Concern = scope;
            result.Add(action);
            return result;
        }
        foreach (KeyValuePair<string, (string Name, int Options)> link in after) {
            if (!before.TryGetValue(link.Key, out (string Name, int Options) old)) {
                Add(EventReportActionKind.Linked, link.Value.Name, null, null, LinkState(link.Value.Options));
            } else if (old.Options != link.Value.Options) {
                Add(EventReportActionKind.Changed, link.Value.Name, "Link of " + link.Value.Name, LinkState(old.Options), LinkState(link.Value.Options));
            }
        }
        foreach (KeyValuePair<string, (string Name, int Options)> link in before.Where(item => !after.ContainsKey(item.Key))) {
            Add(EventReportActionKind.Unlinked, link.Value.Name, null, LinkState(link.Value.Options), null);
        }
        if (result.Count == 0) {
            action.Setting = "Link order";
            action.Before = action.After = null;
            result.Add(action);
        }
        return result;

        static string? Names(Dictionary<string, (string Name, int Options)> links) =>
            links.Count == 0 ? null : string.Join(", ", links.Values.Select(static link =>
                link.Options == 0 ? link.Name : link.Name + " (" + LinkState(link.Options) + ")"));

        void Add(EventReportActionKind kind, string policy, string? setting, string? old, string? current) {
            var link = new EventReportAction(EventReportArea.GroupPolicy, kind, action.Target, action.Evidence[0]) {
                TargetPath = action.TargetPath,
                Actor = action.Actor,
                Correlation = action.Correlation,
                Member = policy,
                Setting = setting,
                Before = old,
                After = current,
                Concern = scope
            };
            link.Evidence.AddRange(action.Evidence.Skip(1));
            result.Add(link);
        }
    }

    private static string LinkState(int options) => (options & 1) != 0 ? "Link disabled" : (options & 2) != 0 ? "Enforced" : "Linked";

    private static Dictionary<string, (string Name, int Options)> ParseLinks(EventReportAction action, bool removed) {
        var links = new Dictionary<string, (string Name, int Options)>(StringComparer.OrdinalIgnoreCase);
        foreach (EventReportRow row in action.Evidence.Where(row => IsRemoval(row) == removed)) {
            foreach (Match match in LinkPattern.Matches(Field(row, "AttributeValue", "FieldValue") ?? string.Empty)) {
                string path = match.Groups["dn"].Value;
                Match id = GuidPattern.Match(path);
                links[id.Success ? id.Groups["id"].Value : path] = (PolicyName(id.Success ? id.Groups["id"].Value : path),
                    int.TryParse(match.Groups["options"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int options) ? options : 0);
            }
            if (row.Values.TryGetValue(removed ? "GroupPolicyUnlink" : "GroupPolicyLink", out object? value) && value is IEnumerable<GroupPolicyLinks> typed) {
                foreach (GroupPolicyLinks link in typed) {
                    links[link.Guid.Length > 0 ? link.Guid : link.DistinguishedName] =
                        (link.DisplayName.Length > 0 ? link.DisplayName : PolicyName(link.Guid), link.Options);
                }
            }
        }
        return links;
    }

    private static string PolicyName(string id) => id.Length == 36 ? "Policy {" + id.Substring(0, 8) + "…}" : EventIssueCatalog.LeafName(id);

    /// <summary>"CN=Jamie Stone,OU=Sales,OU=Staff,DC=corp,DC=example,DC=com" becomes "corp.example.com / Staff / Sales".</summary>
    private static string? Parent(string? path) {
        if (path == null) {
            return null;
        }
        string[] parts = Regex.Split(path, @"(?<!\\),").Skip(1).Select(static part => part.Trim()).ToArray();
        string domain = string.Join(".", parts.Where(IsDomainPart).Select(static part => part.Substring(3)));
        return string.Join(" / ", (domain.Length == 0 ? Array.Empty<string>() : new[] { domain })
            .Concat(parts.Where(static part => !IsDomainPart(part)).Reverse().Select(EventIssueCatalog.LeafName)));

        static bool IsDomainPart(string part) => part.StartsWith("DC=", StringComparison.OrdinalIgnoreCase);
    }
}
