namespace EventViewerX.Presentation;

/// <summary>Chooses the few columns of an event type that answer who did what, to what, when and from where.</summary>
internal sealed class EventViewColumns {
    private const int MaximumColumns = 7;

    internal static readonly string[] Targets = {
        "GroupName", "MemberName", "UserAffected", "ObjectAffected", "ComputerAffected", "GpoName", "GroupPolicyDisplayName", "GroupPolicyNames",
        "LinkedTo", "Group", "OrganizationalUnit", "ComputerObject", "ObjectDistinguishedName", "AccountName", "ServiceName", "TaskName",
        "ApplicationName", "NewProcessName", "SamAccountName", "DeviceName", "DriverName", "RuleName", "PolicyName", "ThreatName", "VmName",
        "VirtualMachine", "VolumeName", "Volume", "SiteName", "MailboxDatabase", "DatabaseName", "ReplicationGroup", "CertificateTemplate", "FriendlyName",
        "Component", "UpdateTitle", "Adapter", "Connector", "PartitionName", "DomainName", "ProcessName", "Path", "User"
    };

    private static readonly string[] Details = {
        "FailureReason", "LogonType", "ActionTaken", "FieldChanged", "AttributeLDAPDisplayName", "AttributeName", "NewValue", "AttributeValue",
        "FieldValue", "StatusText", "EncryptionTypeText", "FailureCode", "FailureKind", "ErrorCode", "ModuleName", "ExceptionCode", "HangType", "CommandLine",
        "DurationMilliseconds", "DegradationMilliseconds", "Reason", "BugCheckCode", "Error", "Issue", "ActionDetails", "PreviousTime", "NewTime",
        "PolicyChanges", "AuditPolicyChanges", "GroupTypeChange", "BindType", "ProtectorType", "CheckpointName", "ProfileChanged", "RunProfile",
        "Subject", "KB", "Binding", "Outcome", "Stage", "Phase", "Status", "State"
    };

    private static readonly string[] Origins = { "IpAddress", "ClientAddress", "CallerComputerName", "RemoteIp", "CallingStationID", "ParentProcessName", "Partner" };

    private static readonly string[] Actors = { "Who", "Requester", "Operator", "Author" };

    /// <summary>Nearly every event has another one of these, so counting them says nothing.</summary>
    private static readonly HashSet<string> Uncounted = new(StringComparer.Ordinal) {
        "AttributeValue", "FieldValue", "CommandLine", "DurationMilliseconds", "DegradationMilliseconds", "ActionDetails", "PreviousTime", "NewTime", "Subject"
    };

    private static readonly Dictionary<string, string> Headings = new(StringComparer.OrdinalIgnoreCase) {
        ["UserAffected"] = "Account", ["ObjectAffected"] = "Object", ["ComputerAffected"] = "Computer account", ["GpoName"] = "Policy",
        ["GroupPolicyDisplayName"] = "Policy", ["GroupName"] = "Group", ["MemberName"] = "Member", ["AccountName"] = "Account",
        ["SamAccountName"] = "Account", ["ServiceName"] = "Service", ["TaskName"] = "Task", ["DeviceName"] = "Device",
        ["FailureReason"] = "Reason", ["LogonType"] = "Logon type", ["FieldChanged"] = "Changed", ["AttributeLDAPDisplayName"] = "Attribute",
        ["AttributeValue"] = "Value", ["FieldValue"] = "Value", ["StatusText"] = "Status", ["EncryptionTypeText"] = "Encryption",
        ["ActionDetails"] = "Details", ["IpAddress"] = "From", ["ClientAddress"] = "From", ["CallerComputerName"] = "From", ["Who"] = "By", ["EventId"] = "Event ID",
        ["GroupPolicyNames"] = "Policy", ["LinkedTo"] = "Linked to", ["OrganizationalUnit"] = "Organizational unit", ["ComputerObject"] = "Computer account",
        ["ObjectDistinguishedName"] = "Object", ["ApplicationName"] = "Application", ["NewProcessName"] = "Process", ["ProcessName"] = "Process",
        ["DriverName"] = "Driver", ["RuleName"] = "Rule", ["PolicyName"] = "Policy", ["ThreatName"] = "Threat", ["VmName"] = "Virtual machine",
        ["MailboxDatabase"] = "Database", ["DatabaseName"] = "Database", ["SiteName"] = "Site", ["CertificateTemplate"] = "Template", ["FriendlyName"] = "Name",
        ["UpdateTitle"] = "Update", ["AttributeName"] = "Attribute", ["ActionTaken"] = "Action taken", ["NewValue"] = "Change", ["ExceptionCode"] = "Exception", ["ModuleName"] = "Module",
        ["FailureKind"] = "Failure", ["FailureCode"] = "Reason", ["CommandLine"] = "Command line", ["DurationMilliseconds"] = "Duration", ["DegradationMilliseconds"] = "Delay",
        ["ProfileChanged"] = "Profile", ["PreviousTime"] = "Old time", ["NewTime"] = "New time", ["RemoteIp"] = "From", ["CallingStationID"] = "From",
        ["ParentProcessName"] = "Started by", ["User"] = "User"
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
                    chosen.Add(new EventViewColumn(name, heading, priority - chosen.Count, breakdown && !Uncounted.Contains(name)));
                }
            }
        }

        // Failed and successful sign-ins name the account in the same field that directory changes use for objects.
        bool signIn = available.Contains("LogonType");
        // The logon name repeats the name of the account or group that the event is about.
        bool named = available.Contains("GroupName") || available.Contains("UserAffected") || available.Contains("ComputerAffected");
        Take(Targets.Where(name => !named || name != "SamAccountName").ToArray(), 2, 90, true);
        Take(new[] { "Action" }, 1, 72, true);
        Take(Details, 2, 70, true);
        Take(Origins, 1, 80, true);
        Take(Actors, 1, 75, true);
        if (chosen.Count < 3) {
            Take(available.Where(name => !IsRepeated(name, available) && name is not ("OldValue" or "OperationType" or "TaskContent") && !name.EndsWith("Utc", StringComparison.Ordinal) &&
                    !name.EndsWith("Id", StringComparison.Ordinal) && !name.EndsWith("Guid", StringComparison.OrdinalIgnoreCase)).OrderBy(static name => name, StringComparer.OrdinalIgnoreCase).ToArray(), 4, 50, false);
        }
        // Last, so that it never replaces a column that says what happened.
        Take(new[] { "Succeeded" }, 1, 65, true);
        if (signIn) {
            EventViewColumn? account = chosen.FirstOrDefault(static column => column.Name == "ObjectAffected");
            if (account != null) { account.Heading = "Account"; }
        }
        // Changes of any directory object use the field that holds the user for changes of users.
        EventViewColumn? changed = !available.Contains("FieldChanged") ? null : chosen.FirstOrDefault(static column => column.Name == "User");
        if (changed != null) { changed.Heading = "Object"; }
        return new EventViewColumns(chosen.Take(MaximumColumns).ToArray());
    }

    /// <summary>Whether another field, or the heading of the view, says the same.</summary>
    internal static bool IsRepeated(string name, ICollection<string> available) => name is "When" or "Computer" or "Message" ||
        name == "ComputerLockoutOn" && available.Contains("CallerComputerName") || available.Contains(name + "Translated") ||
        name is "ActionTimestampUtc" or "ActionTimestampIso";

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
