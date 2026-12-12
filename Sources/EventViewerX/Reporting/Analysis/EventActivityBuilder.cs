using static EventViewerX.Reporting.EventIssueContext;

namespace EventViewerX.Reporting;

/// <summary>Turns raw and typed events into what people did: one action per change, however many events recorded it.</summary>
internal static partial class EventActivityBuilder {
    // Windows writes the events of one change within a moment of each other.
    private static readonly TimeSpan SameChange = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan SameCreation = TimeSpan.FromSeconds(5);

    internal static EventReportAction[] BuildActions(IReadOnlyList<EventReportRow> rows) {
        var actions = new List<EventReportAction>();
        foreach (EventReportRow row in rows) {
            EventReportAction? action = row.Provider.Equals(EventIssueCatalog.Security, StringComparison.OrdinalIgnoreCase)
                ? row.EventId is 5136 or 5137 or 5139 or 5141 ? DirectoryAction(row) : AccountAction(row)
                : row.EventId is 104 or 1102 && row.Provider.Equals("Microsoft-Windows-Eventlog", StringComparison.OrdinalIgnoreCase) ? LogCleared(row)
                : null;
            if (action != null) {
                action.Actor = EventIssueCatalog.Actor(row);
                actions.Add(action);
            }
        }
        EventReportAction[] ordered = actions.OrderBy(static action => action.TimeUtc).ThenBy(static action => action.Evidence[0].RecordId).ToArray();
        return MergeDuplicates(PairValues(ordered)).OrderByDescending(static action => action.TimeUtc).ToArray();
    }

    /// <summary>Matches each addition to a group with the removal that ended it.</summary>
    internal static EventReportAccessPeriod[] BuildAccess(IEnumerable<EventReportAction> actions) {
        var periods = new List<EventReportAccessPeriod>();
        foreach (IGrouping<string, EventReportAction> group in actions
                     .Where(static action => action.Kind is EventReportActionKind.MemberAdded or EventReportActionKind.MemberRemoved)
                     .GroupBy(static action => action.Target + "\0" + action.Member, StringComparer.OrdinalIgnoreCase)) {
            EventReportAction? added = null;
            foreach (EventReportAction action in group.OrderBy(static action => action.TimeUtc)) {
                string member = action.Member ?? "Not recorded";
                if (action.Kind == EventReportActionKind.MemberRemoved) {
                    periods.Add(new EventReportAccessPeriod(action.Target, member, added, action));
                    added = null;
                } else {
                    if (added != null) {
                        periods.Add(new EventReportAccessPeriod(added.Target, member, added, null));
                    }
                    added = action;
                }
            }
            if (added != null) {
                periods.Add(new EventReportAccessPeriod(added.Target, added.Member ?? "Not recorded", added, null));
            }
        }
        return periods.OrderByDescending(static period => period.Concern != null)
            .ThenByDescending(static period => (period.Removed ?? period.Added)!.TimeUtc).ToArray();
    }

    private static EventReportAction? AccountAction(EventReportRow row) {
        string account = Name(Field(row, "UserAffected", "ComputerAffected", "GroupName", "ObjectAffected", "TargetUserName")) ?? "Not recorded";
        EventReportArea accountArea = account.EndsWith("$", StringComparison.Ordinal) ? EventReportArea.Computers : EventReportArea.Users;
        // A computer account is the computer's name with a dollar sign that only Windows needs.
        EventReportAction New(EventReportArea area, EventReportActionKind kind) =>
            new(area, kind, area == EventReportArea.Computers ? account.TrimEnd('$') : account, row);
        switch (row.EventId) {
            case 4720:
                return New(EventReportArea.Users, EventReportActionKind.Created);
            case 4722:
                return New(accountArea, EventReportActionKind.Enabled);
            case 4723:
                return New(accountArea, EventReportActionKind.PasswordChanged);
            case 4724:
                return New(accountArea, EventReportActionKind.PasswordReset);
            case 4725:
                return New(accountArea, EventReportActionKind.Disabled);
            case 4726:
                return New(EventReportArea.Users, EventReportActionKind.Deleted);
            case 4767:
                return New(accountArea, EventReportActionKind.Unlocked);
            case 4738:
                return AccountChange(New(EventReportArea.Users, EventReportActionKind.Changed), row);
            case 4741:
                return New(EventReportArea.Computers, EventReportActionKind.Created);
            case 4742:
                return AccountChange(New(EventReportArea.Computers, EventReportActionKind.Changed), row);
            case 4743:
                return New(EventReportArea.Computers, EventReportActionKind.Deleted);
            case 4727 or 4731 or 4744 or 4749 or 4754 or 4759:
                return New(EventReportArea.Groups, EventReportActionKind.Created);
            case 4730 or 4734 or 4748 or 4753 or 4758 or 4763:
                return New(EventReportArea.Groups, EventReportActionKind.Deleted);
            case 4735 or 4737 or 4745 or 4750 or 4755 or 4760 or 4764 or 4784 or 4791: {
                EventReportAction action = New(EventReportArea.Groups, EventReportActionKind.Changed);
                if (Field(row, "GroupTypeChange") is { } type) {
                    action.Setting = "Group type";
                    action.After = type;
                }
                return action;
            }
            case 4728 or 4732 or 4746 or 4751 or 4756 or 4761 or 4785 or 4787:
                return Membership(New(EventReportArea.Groups, EventReportActionKind.MemberAdded), row);
            case 4729 or 4733 or 4747 or 4752 or 4757 or 4762 or 4786 or 4788:
                return Membership(New(EventReportArea.Groups, EventReportActionKind.MemberRemoved), row);
            case 4719:
                return new EventReportAction(EventReportArea.Auditing, EventReportActionKind.Changed, "Audit policy on " + ShortName(row.SourceComputer), row) {
                    Setting = Field(row, "Policy", "SubcategoryName", "SubcategoryGuid") ?? "Audit category",
                    After = Field(row, "AuditPolicyChangesText", "AuditPolicyChangesTranslated"),
                    Concern = "Windows may no longer record some activity."
                };
            case 1102:
                return LogCleared(row);
            default:
                return null;
        }
    }

    private static EventReportAction AccountChange(EventReportAction action, EventReportRow row) {
        (string added, string removed) = EventActionWording.DescribeAuditFlags(Field(row, "UserAccountControl"));
        if (added.Length + removed.Length > 0) {
            action.Setting = EventActionWording.SettingName("userAccountControl");
            action.Before = removed.Length == 0 ? null : removed;
            action.After = added.Length == 0 ? null : added;
            action.Concern = EventActionWording.FlagConcern(added);
            return action;
        }
        // The event lists every attribute and marks the unchanged ones with a dash, which Field() skips.
        string[] fields = {
            "SamAccountName", "DisplayName", "UserPrincipalName", "HomeDirectory", "ScriptPath", "ProfilePath", "UserWorkstations",
            "AccountExpires", "AllowedToDelegateTo", "SidHistory", "DnsHostName", "ServicePrincipalNames"
        };
        KeyValuePair<string, string>[] changed = fields
            .Select(field => new KeyValuePair<string, string>(Attribute(field), Field(row, field) ?? string.Empty))
            .Where(static item => item.Value.Length > 0 && !item.Value.StartsWith("%%", StringComparison.Ordinal)).ToArray();
        if (changed.Length > 0) {
            action.Setting = string.Join(", ", changed.Select(static item => EventActionWording.SettingName(item.Key)));
            action.After = changed.Length == 1 ? changed[0].Value : null;
            action.Concern = changed.Select(item => EventActionWording.SettingConcern(item.Key, action.Area, added: true)).FirstOrDefault(static text => text != null);
        }
        return action;

        static string Attribute(string field) => field switch {
            "AllowedToDelegateTo" => "msDS-AllowedToDelegateTo",
            "ServicePrincipalNames" => "servicePrincipalName",
            _ => field
        };
    }

    private static EventReportAction Membership(EventReportAction action, EventReportRow row) {
        string? member = Field(row, "MemberNameWithoutCN", "MemberName", "MemberSid");
        action.Member = member == null ? null : EventIssueCatalog.LeafName(member);
        if (EventIssueCatalog.IsPrivilegedGroup(Field(row, "TargetSid", "GroupSid"), action.Target)) {
            action.Concern = PrivilegedConcern(action.Kind);
        }
        return action;
    }

    private static string PrivilegedConcern(EventReportActionKind kind) => kind == EventReportActionKind.MemberAdded
        ? "Members of this group have administrative rights."
        : "Administrative rights were taken away.";

    private static EventReportAction LogCleared(EventReportRow row) {
        string? log = row.EventId == 1102 ? "Security" : Field(row, "LogFileCleared", "Channel", "LogType");
        return new EventReportAction(EventReportArea.Auditing, EventReportActionKind.Cleared,
            (log == null ? "An event log" : "The " + log + " log") + " on " + ShortName(row.SourceComputer), row) {
            Concern = "Earlier events on this computer are gone."
        };
    }

    /// <summary>"CORP\jamie.stone" becomes "jamie.stone"; distinguished names keep their first part.</summary>
    internal static string? Name(string? value) => value == null ? null
        : value.IndexOf('=') > 0 ? EventIssueCatalog.LeafName(value)
        : EventIssueCatalog.FileName(value);

    // A changed value is recorded as a deletion and an addition; together they are the before and the after.
    private static List<EventReportAction> PairValues(IReadOnlyList<EventReportAction> actions) {
        var result = new List<EventReportAction>(actions.Count);
        var open = new Dictionary<string, EventReportAction>(StringComparer.OrdinalIgnoreCase);
        foreach (EventReportAction action in actions) {
            if (action.Attribute == null || action.Kind != EventReportActionKind.Changed) {
                result.Add(action);
                continue;
            }
            string key = action.TargetPath + "\0" + action.Attribute + "\0" + action.Actor;
            if (open.TryGetValue(key, out EventReportAction? other) && action.TimeUtc - other.TimeUtc <= SameChange
                && (other.Correlation == null || action.Correlation == null || string.Equals(other.Correlation, action.Correlation, StringComparison.OrdinalIgnoreCase))
                && action.IsRemoval != other.IsRemoval && other.Evidence.Count == 1) {
                other.Evidence.AddRange(action.Evidence);
                other.Before ??= action.Before;
                other.After ??= action.After;
                continue;
            }
            open[key] = action;
            result.Add(action);
        }
        foreach (EventReportAction action in result.Where(static action => action.Attribute != null && action.Kind == EventReportActionKind.Changed)) {
            Explain(action);
        }
        return result.SelectMany(static action => string.Equals(action.Attribute, "gPLink", StringComparison.OrdinalIgnoreCase)
            ? Links(action)
            : new[] { action }).ToList();
    }

    // The account database and the directory both record most changes, and creating an account writes its settings one by one.
    private static List<EventReportAction> MergeDuplicates(IReadOnlyList<EventReportAction> actions) {
        var absorbed = new HashSet<EventReportAction>();
        foreach (IGrouping<string, EventReportAction> same in actions.GroupBy(
                     static action => action.Area + "\0" + Plain(action.Target) + "\0" + action.Actor, StringComparer.OrdinalIgnoreCase)) {
            EventReportAction[] ordered = same.ToArray();
            for (int index = 0; index < ordered.Length; index++) {
                EventReportAction action = ordered[index];
                for (int later = index + 1; !absorbed.Contains(action) && later < ordered.Length && ordered[later].TimeUtc - action.TimeUtc <= SameCreation; later++) {
                    EventReportAction next = ordered[later];
                    if (absorbed.Contains(next)) {
                        continue;
                    }
                    if (action.Kind == EventReportActionKind.Created && next.Concern == null && next.Kind is EventReportActionKind.Created
                            or EventReportActionKind.Changed or EventReportActionKind.Enabled or EventReportActionKind.PasswordReset) {
                        Absorb(action, next);
                    } else if (next.TimeUtc - action.TimeUtc <= SameChange && SameAction(action, next)) {
                        bool nextSaysMore = Detail(next) > Detail(action);
                        Absorb(nextSaysMore ? next : action, nextSaysMore ? action : next);
                    }
                }
            }
        }
        return actions.Where(action => !absorbed.Contains(action)).ToList();

        void Absorb(EventReportAction kept, EventReportAction other) {
            kept.Evidence.AddRange(other.Evidence);
            kept.Concern ??= other.Concern;
            kept.TargetPath ??= other.TargetPath;
            absorbed.Add(other);
        }
    }

    // Enabling or disabling says more than the account option it also writes.
    private static int Detail(EventReportAction action) => action.Kind is EventReportActionKind.Enabled or EventReportActionKind.Disabled
        ? 9
        : (action.Setting == null ? 0 : 1) + (action.Before == null ? 0 : 1) + (action.After == null ? 0 : 1);

    private static bool SameAction(EventReportAction one, EventReportAction two) {
        if (one.Kind is EventReportActionKind.MemberAdded or EventReportActionKind.MemberRemoved) {
            return one.Kind == two.Kind && Plain(one.Member ?? string.Empty) == Plain(two.Member ?? string.Empty);
        }
        if (one.Kind is EventReportActionKind.Enabled or EventReportActionKind.Disabled || two.Kind is EventReportActionKind.Enabled or EventReportActionKind.Disabled) {
            EventReportAction options = one.Kind == EventReportActionKind.Changed ? one : two;
            return one.Kind == two.Kind || options.Kind == EventReportActionKind.Changed && options.Concern == null
                && (options.Setting == null || options.Setting == EventActionWording.SettingName("userAccountControl"));
        }
        // Two records of different links are two changes, even on the same organizational unit.
        return one.Kind == two.Kind && string.Equals(one.Member, two.Member, StringComparison.OrdinalIgnoreCase)
            && (one.Setting == null || two.Setting == null || one.Setting == two.Setting);
    }

    // "Jamie Stone" in the directory is "jamie.stone" in the account database.
    private static string Plain(string name) {
        var text = new StringBuilder(name.Length);
        foreach (char character in name) {
            if (char.IsLetterOrDigit(character)) {
                text.Append(char.ToLowerInvariant(character));
            }
        }
        return text.ToString();
    }
}
