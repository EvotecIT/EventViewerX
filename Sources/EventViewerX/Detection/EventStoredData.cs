using System.Globalization;

namespace EventViewerX;

/// <summary>
/// Adds the event data that rules read to a stored typed event. A store keeps the columns of the type, not the data of
/// the event, so a rule about the account or the source of a sign-in would find nothing.
/// </summary>
internal static class EventStoredData {
    private static readonly (string Column, string Field, string Prefix)[] Codes = {
        ("LogonType", "LogonType", string.Empty),
        ("ImpersonationLevel", "ImpersonationLevel", "%%"),
        ("VirtualAccount", "VirtualAccount", "%%"),
        ("ElevatedToken", "ElevatedToken", "%%"),
        ("FailureReason", "FailureReason", "%%"),
        ("Status", "Status", "0x"),
        ("SubStatus", "SubStatus", "0x"),
        ("EncryptionType", "TicketEncryptionType", "0x"),
        ("SessionKeyEncryptionType", "SessionKeyEncryptionType", "0x"),
        ("PreAuthEncryptionType", "PreAuthEncryptionType", "0x"),
        ("PreAuthType", "PreAuthType", string.Empty)
    };

    /// <summary>Fills in what the columns of the type say. Data that the event still has stays as it is.</summary>
    internal static void Complete(string typeName, IReadOnlyDictionary<string, object?> columns, IDictionary<string, string> data) {
        if (!Enum.TryParse(typeName, out EventType type) || type.ToString() != typeName) {
            return;
        }
        // The columns show readable names, and the event holds a number.
        foreach ((string column, string field, string prefix) in Codes) {
            if (columns.TryGetValue(column, out object? value) && value is Enum code) {
                long number = Convert.ToInt64(code, CultureInfo.InvariantCulture);
                data[field] = prefix + number.ToString(prefix == "0x" ? "x" : "D", CultureInfo.InvariantCulture);
            }
        }
        switch (type) {
            case EventType.ADUserLockouts:
                CompleteLockout(columns, data);
                break;
            case EventType.ADUserLogonFailed:
                AddTarget(Read(columns, "ObjectAffected"), data);
                // This type names the calling computer as the one who signed in.
                Add(data, "WorkstationName", Read(columns, "Who"));
                break;
            case EventType.ADUserLogon:
            case EventType.ADUserLogonNTLMv1:
                AddTarget(Read(columns, "ObjectAffected"), data);
                break;
            case EventType.KerberosTGTRequest:
            case EventType.KerberosServiceTicket:
            case EventType.KerberosTicketFailure:
                AddTarget(Read(columns, "AccountName"), data);
                // A service ticket names the account as alex@CONTOSO.COM and keeps the domain apart.
                Add(data, "TargetDomainName", Read(columns, "AccountDomain"));
                break;
            case EventType.ADUserCreateChange:
            case EventType.ADUserStatus:
            case EventType.ADUserUnlocked:
                AddTarget(Read(columns, "UserAffected"), data);
                break;
            case EventType.ADComputerCreateChange:
            case EventType.ADComputerDeleted:
                AddTarget(Read(columns, "ComputerAffected"), data);
                break;
            case EventType.ADGroupMembershipChange:
            case EventType.ADGroupChange:
            case EventType.ADGroupCreateDelete:
                AddTarget(Read(columns, "GroupName"), data);
                Add(data, "TargetSid", Read(columns, "GroupSid"));
                break;
            case EventType.ADGroupEnumeration:
                AddTarget(Read(columns, "GroupName") is { Length: > 0 } group ? group : Read(columns, "UserAffected"), data);
                Add(data, "TargetSid", Read(columns, "GroupSid"));
                break;
        }
    }

    // A lockout names the calling computer where other events name the domain. Version 5.0.0 kept it in front of the
    // account, so the domain comes from the domain controller that recorded the lockout.
    private static void CompleteLockout(IReadOnlyDictionary<string, object?> columns, IDictionary<string, string> data) {
        (string prefix, string account) = Split(Read(columns, "UserAffected"));
        (string domain, _) = Split(Read(columns, "Who"));
        string caller = Read(columns, "CallerComputerName");
        if (caller.Length == 0 && !prefix.Equals(domain, StringComparison.OrdinalIgnoreCase)) {
            caller = prefix;
        }
        Add(data, "TargetUserName", account);
        Add(data, "TargetDomainName", caller);
        Add(data, "SubjectDomainName", domain);
    }

    private static void AddTarget(string account, IDictionary<string, string> data) {
        (string domain, string name) = Split(account);
        Add(data, "TargetUserName", name);
        Add(data, "TargetDomainName", domain);
    }

    private static void Add(IDictionary<string, string> data, string name, string value) {
        if (value.Length > 0 && !data.ContainsKey(name)) {
            data[name] = value;
        }
    }

    private static (string Domain, string Name) Split(string account) {
        int separator = account.IndexOf('\\');
        return separator < 0 ? (string.Empty, account) : (account.Substring(0, separator), account.Substring(separator + 1));
    }

    private static string Read(IReadOnlyDictionary<string, object?> columns, string name) =>
        columns.TryGetValue(name, out object? value) ? (value as string)?.Trim() ?? string.Empty : string.Empty;
}
