using static EventViewerX.Reporting.EventIssueContext;

namespace EventViewerX.Reporting;

/// <summary>Turns raw and typed events into what people did: one action per change, however many events recorded it.</summary>
internal static partial class EventActivityBuilder {
    // Windows writes the events of one change within a moment of each other.
    private static readonly TimeSpan SameChange = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan SameCreation = TimeSpan.FromSeconds(5);

    internal static EventReportAction[] BuildActions(IReadOnlyList<EventReportRow> rows) {
        var actions = new List<EventReportAction>();
        HashSet<string> controllers = DomainControllers(rows);
        // Windows audits refused attempts under the same event numbers; only completed changes belong here.
        foreach (EventReportRow row in rows.Where(static row => row.AuditSucceeded != false)) {
            bool security = row.Provider.Equals(EventIssueCatalog.Security, StringComparison.OrdinalIgnoreCase);
            bool directory = security && row.EventId is 5136 or 5137 or 5139 or 5141;
            EventReportAction? action = directory ? DirectoryAction(row)
                : security ? AccountAction(row)
                : row.EventId is 104 or 1102 && row.Provider.Equals("Microsoft-Windows-Eventlog", StringComparison.OrdinalIgnoreCase) ? LogCleared(row)
                : null;
            if (action == null) {
                continue;
            }
            action.Actor = EventIssueCatalog.Actor(row);
            if (security && !directory) {
                Identify(action, row, controllers);
            }
            actions.AddRange(row.EventId is 4738 or 4742 && security ? AccountChanges(action, row) : new[] { action });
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
            // Local groups on two computers, or members in two units, can share their names.
            var open = new List<EventReportAction>();
            foreach (EventReportAction action in group.OrderBy(static action => action.TimeUtc)) {
                EventReportAction? added = open.LastOrDefault(candidate => SameObjects(candidate, action));
                if (added != null) {
                    open.Remove(added);
                }
                if (action.Kind == EventReportActionKind.MemberRemoved) {
                    periods.Add(Period(added, action));
                } else {
                    if (added != null) {
                        periods.Add(Period(added, null));
                    }
                    open.Add(action);
                }
            }
            periods.AddRange(open.Select(static action => Period(action, null)));
        }
        return periods.OrderByDescending(static period => period.Concern != null)
            .ThenByDescending(static period => (period.Removed ?? period.Added)!.TimeUtc).ToArray();

        static EventReportAccessPeriod Period(EventReportAction? added, EventReportAction? removed) =>
            new((added ?? removed)!.Target, (added ?? removed)!.Member ?? "Not recorded", added, removed);
    }

    // Only domain controllers record these, and their built-in groups belong to the whole domain.
    private static HashSet<string> DomainControllers(IEnumerable<EventReportRow> rows) => new(rows
        .Where(static row => row.EventId is 4728 or 4729 or 4756 or 4757 or 4768 or 4769 or 4771 or 5136 or 5137 or 5139 or 5141
            && row.Provider.Equals(EventIssueCatalog.Security, StringComparison.OrdinalIgnoreCase))
        .Select(static row => row.SourceComputer.Trim()), StringComparer.OrdinalIgnoreCase);

    private static void Identify(EventReportAction action, EventReportRow row, HashSet<string> controllers) {
        string? account = Field(row, "UserAffected", "ComputerAffected", "GroupName", "ObjectAffected");
        int slash = account?.IndexOf('\\') ?? -1;
        string? domain = slash > 0 ? account!.Substring(0, slash) : Field(row, "TargetDomainName");
        bool builtIn = string.Equals(domain, "Builtin", StringComparison.OrdinalIgnoreCase);
        action.AccountName = action.Target;
        action.MemberAccountName = action.Member;
        action.TargetSid = Field(row, EventIssueCatalog.GroupSid);
        action.TargetDomain = !builtIn ? domain : controllers.Contains(action.Computer) ? null : ShortName(action.Computer);
        action.MemberSid = Field(row, "MemberSid");
        action.MemberPath = Field(row, "MemberName") is { } member && member.IndexOf('=') > 0 ? member : null;
    }

    /// <summary>False when two actions name different objects, even if those look alike.</summary>
    private static bool SameObjects(EventReportAction one, EventReportAction two) =>
        Compatible(one.TargetPath, two.TargetPath) && Compatible(one.TargetSid, two.TargetSid) && Compatible(one.MemberPath, two.MemberPath)
            && Compatible(one.MemberSid, two.MemberSid) && Compatible(one.AccountName, two.AccountName) && Compatible(one.MemberAccountName, two.MemberAccountName)
            && SameDomain(one.TargetDomain, two.TargetDomain);

    // One event writes "CORP" where another writes "corp.example.com". Two different full names are two domains.
    private static bool SameDomain(string? one, string? two) {
        if (Compatible(one, two)) {
            return true;
        }
        bool oneFull = one!.IndexOf('.') >= 0, twoFull = two!.IndexOf('.') >= 0;
        return oneFull != twoFull && (oneFull ? one : two).Split('.').Contains(oneFull ? two : one, StringComparer.OrdinalIgnoreCase);
    }

    private static bool Compatible(string? one, string? two) =>
        one == null || two == null || string.Equals(one, two, StringComparison.OrdinalIgnoreCase);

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
                return New(EventReportArea.Users, EventReportActionKind.Changed);
            case 4741:
                return New(EventReportArea.Computers, EventReportActionKind.Created);
            case 4742:
                return New(EventReportArea.Computers, EventReportActionKind.Changed);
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
            case 4719: {
                string? changes = Field(row, "AuditPolicyChanges");
                (string? after, bool removed) = EventActionWording.DescribeAuditPolicyChanges(changes);
                return new EventReportAction(EventReportArea.Auditing, EventReportActionKind.Changed, "Audit policy on " + ShortName(row.SourceComputer), row) {
                    Setting = Field(row, "Policy", "SubcategoryName", "SubcategoryGuid") ?? "Audit category",
                    After = after ?? changes,
                    // Turning auditing on only adds records.
                    Concern = removed || after == null ? "Windows may no longer record some activity." : null
                };
            }
            case 1102:
                return LogCleared(row);
            default:
                return null;
        }
    }

    // One event can record several settings; each is a change of its own.
    private static IReadOnlyList<EventReportAction> AccountChanges(EventReportAction account, EventReportRow row) {
        var changes = new List<EventReportAction>();
        (string added, string removed) = EventActionWording.DescribeAuditFlags(Field(row, "UserAccountControl"));
        if (added.Length + removed.Length > 0) {
            Add("userAccountControl", removed.Length == 0 ? null : removed, added.Length == 0 ? null : added, EventActionWording.FlagConcern(added));
        }
        // The event lists every attribute and marks the unchanged ones with a dash, which Field() skips.
        string[] fields = {
            "SamAccountName", "DisplayName", "UserPrincipalName", "HomeDirectory", "ScriptPath", "ProfilePath", "UserWorkstations",
            "AccountExpires", "AllowedToDelegateTo", "SidHistory", "DnsHostName", "ServicePrincipalNames"
        };
        foreach (string field in fields) {
            if (EventActionWording.AccountValue(Field(row, field)) is { } value) {
                Add(Attribute(field), null, value, EventActionWording.SettingConcern(Attribute(field), account.Area, added: true));
            }
        }
        return changes.Count == 0 ? new[] { account } : changes;

        void Add(string attribute, string? before, string? after, string? concern) => changes.Add(
            new EventReportAction(account.Area, account.Kind, account.Target, row) {
                Actor = account.Actor,
                AccountName = account.AccountName,
                TargetSid = account.TargetSid,
                TargetDomain = account.TargetDomain,
                Setting = EventActionWording.SettingName(attribute),
                Before = before,
                After = after,
                Concern = concern
            });

        static string Attribute(string field) => field switch {
            "AllowedToDelegateTo" => "msDS-AllowedToDelegateTo",
            "ServicePrincipalNames" => "servicePrincipalName",
            _ => field
        };
    }

    private static EventReportAction Membership(EventReportAction action, EventReportRow row) {
        string? member = Field(row, "MemberNameWithoutCN", "MemberName", "MemberSid");
        action.Member = member == null ? null : EventIssueCatalog.LeafName(member);
        if (EventIssueCatalog.IsPrivilegedGroup(Field(row, EventIssueCatalog.GroupSid), action.Target)) {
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
        var open = new Dictionary<string, OpenValues>(StringComparer.OrdinalIgnoreCase);
        foreach (EventReportAction action in actions) {
            if (action.Attribute == null || action.Kind != EventReportActionKind.Changed) {
                result.Add(action);
                continue;
            }
            string key = action.TargetPath + "\0" + action.Attribute + "\0" + action.Actor + "\0";
            if (open.TryGetValue(key + !action.IsRemoval, out OpenValues? opposite) &&
                opposite.Take(action.Correlation, action.TimeUtc - SameChange) is { } other) {
                other.Evidence.AddRange(action.Evidence);
                other.Before ??= action.Before;
                other.After ??= action.After;
                other.Correlation ??= action.Correlation;
                continue;
            }
            if (!open.TryGetValue(key + action.IsRemoval, out OpenValues? same)) {
                open[key + action.IsRemoval] = same = new OpenValues();
            }
            same.Add(action);
            result.Add(action);
        }
        foreach (EventReportAction action in result.Where(static action => action.Attribute != null && action.Kind == EventReportActionKind.Changed)) {
            Explain(action);
        }
        return result.SelectMany(static action => string.Equals(action.Attribute, "gPLink", StringComparison.OrdinalIgnoreCase)
            ? Links(action)
            : new[] { action }).ToList();
    }

    /// <summary>
    /// The removals or the additions of one attribute that still wait for the other half, in the order of time. A script
    /// can write thousands of values in a second, so nothing here looks through all of them.
    /// </summary>
    private sealed class OpenValues {
        private readonly Queue<EventReportAction> _all = new();
        // The oldest value of an operation is always the first to go, so a value that is not in front was taken already.
        private readonly Dictionary<string, Queue<EventReportAction>> _byOperation = new(StringComparer.OrdinalIgnoreCase);
        private int _count;

        internal void Add(EventReportAction action) {
            string operation = action.Correlation ?? string.Empty;
            if (!_byOperation.TryGetValue(operation, out Queue<EventReportAction>? values)) {
                _byOperation[operation] = values = new Queue<EventReportAction>();
            }
            values.Enqueue(action);
            _all.Enqueue(action);
            _count++;
        }

        /// <summary>Takes the value that belongs to an operation. Without an operation id, only when there is no choice.</summary>
        internal EventReportAction? Take(string? operation, DateTime earliest) {
            while (_all.Count > 0 && (_all.Peek().TimeUtc < earliest || !IsOpen(_all.Peek()))) {
                EventReportAction first = _all.Dequeue();
                if (IsOpen(first)) {
                    Remove(first);
                }
            }
            EventReportAction? found;
            if (operation == null) {
                found = _count == 1 ? _all.Peek() : null;
            } else if (_byOperation.TryGetValue(operation, out Queue<EventReportAction>? same)) {
                found = same.Peek();
            } else {
                found = _byOperation.TryGetValue(string.Empty, out Queue<EventReportAction>? unknown) && unknown.Count == 1 ? unknown.Peek() : null;
            }
            if (found != null) {
                Remove(found);
            }
            return found;
        }

        private bool IsOpen(EventReportAction action) =>
            _byOperation.TryGetValue(action.Correlation ?? string.Empty, out Queue<EventReportAction>? values) && ReferenceEquals(values.Peek(), action);

        private void Remove(EventReportAction action) {
            string operation = action.Correlation ?? string.Empty;
            Queue<EventReportAction> values = _byOperation[operation];
            values.Dequeue();
            if (values.Count == 0) {
                _byOperation.Remove(operation);
            }
            _count--;
        }
    }

    // The account database and the directory both record most changes, and creating an account writes its settings one by one.
    private static List<EventReportAction> MergeDuplicates(IReadOnlyList<EventReportAction> actions) {
        var absorbed = new HashSet<EventReportAction>();
        foreach (IGrouping<string, EventReportAction> same in actions.GroupBy(
                     static action => action.Area + "\0" + Plain(action.Target) + "\0" + action.Actor + (action.Member == null || !IsMembership(action)
                         ? string.Empty
                         // Adding thousands of members at once only needs comparing each with its own copies.
                         : "\0" + Plain(action.Member)), StringComparer.OrdinalIgnoreCase)) {
            EventReportAction[] ordered = same.ToArray();
            var candidates = new MergeCandidates(ordered);
            for (int index = 0; index < ordered.Length; index++) {
                EventReportAction action = ordered[index];
                for (int later = candidates.After(index, index); !absorbed.Contains(action) && later < ordered.Length && ordered[later].TimeUtc - action.TimeUtc <= SameCreation; later = candidates.After(index, later)) {
                    EventReportAction next = ordered[later];
                    if (!SameObjects(action, next)) {
                        continue;
                    }
                    if (Undoes(action, next)) {
                        // Added, removed and added again: what follows is a change of its own.
                        break;
                    }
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
            kept.TimeUtc = kept.TimeUtc <= other.TimeUtc ? kept.TimeUtc : other.TimeUtc;
            kept.TargetPath ??= other.TargetPath;
            kept.AccountName ??= other.AccountName;
            kept.MemberAccountName ??= other.MemberAccountName;
            kept.TargetSid ??= other.TargetSid;
            kept.TargetDomain ??= other.TargetDomain;
            kept.MemberPath ??= other.MemberPath;
            kept.MemberSid ??= other.MemberSid;
            kept.Correlation ??= other.Correlation;
            absorbed.Add(other);
        }
    }

    /// <summary>
    /// Finds the later actions on one object that can repeat an action. Changes of one setting to different values are
    /// different changes, so thousands of them at once are not compared with each other.
    /// </summary>
    private sealed class MergeCandidates {
        private readonly EventReportAction[] _actions;
        // The positions of every change by its value, and of the actions that each change has to be compared with.
        private readonly Dictionary<string, List<int>> _byValue = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<int> _additions = new();
        private readonly List<int> _removals = new();
        private readonly List<int> _others = new();

        internal MergeCandidates(EventReportAction[] actions) {
            _actions = actions;
            for (int index = 0; index < actions.Length; index++) {
                if (ValueKey(actions[index]) is not { } key) {
                    _others.Add(index);
                    continue;
                }
                if (!_byValue.TryGetValue(key, out List<int>? same)) {
                    _byValue[key] = same = new List<int>();
                }
                same.Add(index);
                (actions[index].After != null ? _additions : _removals).Add(index);
            }
        }

        /// <summary>Returns the next position after <paramref name="position"/>, or the number of actions at the end.</summary>
        internal int After(int index, int position) {
            EventReportAction action = _actions[index];
            return ValueKey(action) is not { } key
                ? position + 1
                // A removal without a new value can belong to any addition, and the other way around.
                : Math.Min(Next(_byValue[key]), Math.Min(Next(_others), Next(action.After != null ? _removals : _additions)));

            int Next(List<int> positions) {
                int found = positions.BinarySearch(position + 1);
                found = found < 0 ? ~found : found;
                return found < positions.Count ? positions[found] : _actions.Length;
            }
        }

        private static string? ValueKey(EventReportAction action) =>
            action.Kind != EventReportActionKind.Changed || action.Setting == null || (action.After ?? action.Before) == null
                // These two are written in different ways, so their values can't tell them apart.
                || action.Setting == EventActionWording.SettingName("accountExpires") || action.Setting == EventActionWording.SettingName("userAccountControl")
                ? null
                : action.Setting + (action.After != null ? "\0+" + action.After : "\0-" + action.Before);
    }

    // Enabling or disabling says more than the account option it also writes.
    private static int Detail(EventReportAction action) => action.Kind is EventReportActionKind.Enabled or EventReportActionKind.Disabled
        ? 9
        : (action.Setting == null ? 0 : 1) + (action.Before == null ? 0 : 1) + (action.After == null ? 0 : 1);

    private static bool SameAction(EventReportAction one, EventReportAction two) {
        if (IsMembership(one)) {
            return one.Kind == two.Kind && Plain(one.Member ?? string.Empty) == Plain(two.Member ?? string.Empty);
        }
        if (one.Kind is EventReportActionKind.Enabled or EventReportActionKind.Disabled || two.Kind is EventReportActionKind.Enabled or EventReportActionKind.Disabled) {
            EventReportAction options = one.Kind == EventReportActionKind.Changed ? one : two;
            return one.Kind == two.Kind || options.Kind == EventReportActionKind.Changed && options.Concern == null
                && (options.Setting == null || options.Setting == EventActionWording.SettingName("userAccountControl"));
        }
        // Two records of different links are two changes, even on the same organizational unit.
        return one.Kind == two.Kind && string.Equals(one.Member, two.Member, StringComparison.OrdinalIgnoreCase)
            && Compatible(one.Correlation, two.Correlation)
            && (one.Setting == null || two.Setting == null || one.Setting == two.Setting && SameValues(one, two));
    }

    // Two edits of one setting in quick succession are two changes. The account database writes dates and options its own way, so those can't be compared.
    private static bool SameValues(EventReportAction one, EventReportAction two) =>
        (one.Attribute == null) != (two.Attribute == null)
            && (one.Setting == EventActionWording.SettingName("accountExpires") || one.Setting == EventActionWording.SettingName("userAccountControl"))
        || Compatible(one.Before, two.Before) && Compatible(one.After, two.After);

    private static bool Undoes(EventReportAction action, EventReportAction next) => (action.Kind, next.Kind) is
            (EventReportActionKind.MemberAdded, EventReportActionKind.MemberRemoved) or (EventReportActionKind.MemberRemoved, EventReportActionKind.MemberAdded)
            or (EventReportActionKind.Enabled, EventReportActionKind.Disabled) or (EventReportActionKind.Disabled, EventReportActionKind.Enabled)
            or (EventReportActionKind.Created, EventReportActionKind.Deleted) or (EventReportActionKind.Deleted, EventReportActionKind.Created)
            or (EventReportActionKind.Linked, EventReportActionKind.Unlinked) or (EventReportActionKind.Unlinked, EventReportActionKind.Linked)
        && Plain(action.Member ?? string.Empty) == Plain(next.Member ?? string.Empty);

    private static bool IsMembership(EventReportAction action) => action.Kind is EventReportActionKind.MemberAdded or EventReportActionKind.MemberRemoved;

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
