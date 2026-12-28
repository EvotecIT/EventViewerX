namespace EventViewerX.Presentation;

/// <summary>Chooses the few columns of an event type that answer who did what, to what, when and from where.</summary>
internal sealed class EventViewColumns {
    private const int MaximumColumns = 7;

    internal static readonly string[] Targets = {
        "GroupName", "MemberName", "UserAffected", "ObjectAffected", "ComputerAffected", "GpoName", "GroupPolicyDisplayName",
        "AccountName", "ServiceName", "TaskName", "SamAccountName", "DeviceName", "RuleName", "PolicyName", "ThreatName",
        "VmName", "VolumeName", "Volume", "Connector", "PartitionName", "DomainName", "ProcessName", "Path", "User"
    };

    private static readonly string[] Details = {
        "FailureReason", "LogonType", "FieldChanged", "AttributeLDAPDisplayName", "OldValue", "NewValue", "AttributeValue",
        "FieldValue", "StatusText", "EncryptionTypeText", "Reason", "BugCheckCode", "Error", "Issue", "ActionDetails", "Status", "State"
    };

    private static readonly string[] Origins = { "IpAddress", "ClientAddress", "CallerComputerName" };

    private static readonly Dictionary<string, string> Headings = new(StringComparer.OrdinalIgnoreCase) {
        ["UserAffected"] = "Account", ["ObjectAffected"] = "Object", ["ComputerAffected"] = "Computer account", ["GpoName"] = "Policy",
        ["GroupPolicyDisplayName"] = "Policy", ["GroupName"] = "Group", ["MemberName"] = "Member", ["AccountName"] = "Account",
        ["SamAccountName"] = "Account", ["ServiceName"] = "Service", ["TaskName"] = "Task", ["DeviceName"] = "Device",
        ["FailureReason"] = "Reason", ["LogonType"] = "Logon type", ["FieldChanged"] = "Changed", ["AttributeLDAPDisplayName"] = "Attribute",
        ["AttributeValue"] = "Value", ["FieldValue"] = "Value", ["StatusText"] = "Status", ["EncryptionTypeText"] = "Encryption",
        ["ActionDetails"] = "Details", ["IpAddress"] = "From", ["ClientAddress"] = "From", ["CallerComputerName"] = "From", ["Who"] = "By", ["EventId"] = "Event ID"
    };

    private EventViewColumns(IReadOnlyList<EventViewColumn> columns) => Columns = columns;

    internal IReadOnlyList<EventViewColumn> Columns { get; }

    /// <summary>The columns whose most frequent values summarize many events.</summary>
    internal IEnumerable<EventViewColumn> Breakdowns => Columns.Where(static column => column.IsBreakdown);

    /// <summary>The choice depends on the type's fields only, so every part of a long result has the same columns.</summary>
    internal static EventViewColumns For(IEnumerable<string> fields) {
        var available = new HashSet<string>(fields, StringComparer.OrdinalIgnoreCase);
        var chosen = new List<EventViewColumn>();
        void Take(string[] candidates, int limit, int priority, bool breakdown) {
            foreach (string name in candidates.Where(available.Contains).Take(limit)) {
                string heading = Heading(name);
                if (chosen.All(column => column.Name != name && column.Heading != heading)) {
                    chosen.Add(new EventViewColumn(name, heading, priority - chosen.Count, breakdown));
                }
            }
        }

        // Failed and successful sign-ins name the account in the same field that directory changes use for objects.
        bool signIn = available.Contains("LogonType");
        Take(Targets, 2, 90, true);
        Take(new[] { "Action" }, 1, 60, false);
        Take(Details, 2, 70, true);
        Take(Origins, 1, 80, true);
        Take(new[] { "Who" }, 1, 75, true);
        if (chosen.Count < 3) {
            Take(available.Where(name => !IsRepeated(name, available)).OrderBy(static name => name, StringComparer.OrdinalIgnoreCase).ToArray(), 4, 50, false);
        }
        if (signIn) {
            EventViewColumn? account = chosen.FirstOrDefault(static column => column.Name == "ObjectAffected");
            if (account != null) { account.Heading = "Account"; }
        }
        return new EventViewColumns(chosen.Take(MaximumColumns).ToArray());
    }

    /// <summary>Whether another field, or the heading of the view, says the same.</summary>
    internal static bool IsRepeated(string name, ICollection<string> available) => name is "When" or "Computer" or "Message" ||
        name == "ComputerLockoutOn" && available.Contains("CallerComputerName") || available.Contains(name + "Translated") ||
        name.EndsWith("Iso", StringComparison.Ordinal) || name.EndsWith("Utc", StringComparison.Ordinal);

    internal static string Heading(string name) => Headings.TryGetValue(name, out string? heading) ? heading : EventViewText.Words(name);
}

/// <summary>One chosen column.</summary>
internal sealed class EventViewColumn {
    internal EventViewColumn(string name, string heading, int priority, bool isBreakdown) {
        Name = name;
        Heading = heading;
        Priority = priority;
        IsBreakdown = isBreakdown;
    }

    internal string Name { get; }
    internal string Heading { get; set; }
    internal int Priority { get; }
    internal bool IsBreakdown { get; }
}
