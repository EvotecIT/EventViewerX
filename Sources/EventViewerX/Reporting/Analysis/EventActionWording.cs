namespace EventViewerX.Reporting;

/// <summary>Turns directory attributes and flags into the words used in Active Directory Users and Computers.</summary>
internal static class EventActionWording {
    private static readonly Dictionary<string, string> Settings = new(StringComparer.OrdinalIgnoreCase) {
        ["accountExpires"] = "Account expiry", ["adminCount"] = "Protected account marker", ["c"] = "Country", ["cn"] = "Name",
        ["company"] = "Company", ["department"] = "Department", ["description"] = "Description", ["displayName"] = "Display name",
        ["dNSHostName"] = "DNS name", ["dnsRecord"] = "DNS record", ["dNSTombstoned"] = "DNS record removed",
        ["employeeID"] = "Employee ID", ["employeeType"] = "Employee type", ["givenName"] = "First name",
        ["gPCFileSysPath"] = "Policy folder", ["gPCMachineExtensionNames"] = "Computer setting types",
        ["gPCUserExtensionNames"] = "User setting types", ["gPCWQLFilter"] = "WMI filter", ["gPLink"] = "Linked policies",
        ["gPOptions"] = "Block inheritance", ["groupType"] = "Group type", ["homeDirectory"] = "Home folder", ["info"] = "Notes",
        ["l"] = "City", ["lockoutTime"] = "Lockout", ["logonHours"] = "Logon hours", ["mail"] = "E-mail address", ["managedBy"] = "Managed by",
        ["manager"] = "Manager", ["member"] = "Members", ["mobile"] = "Mobile phone", ["msDS-AllowedToDelegateTo"] = "Allowed delegation",
        ["msDS-AllowedToActOnBehalfOfOtherIdentity"] = "Who may act for other users", ["msDS-KeyCredentialLink"] = "Key sign-in credentials",
        ["msDS-SupportedEncryptionTypes"] = "Kerberos encryption types", ["name"] = "Name", ["nTSecurityDescriptor"] = "Permissions",
        ["operatingSystem"] = "Operating system", ["operatingSystemVersion"] = "Operating system version",
        ["physicalDeliveryOfficeName"] = "Office", ["profilePath"] = "Profile path", ["proxyAddresses"] = "E-mail aliases",
        ["pwdLastSet"] = "Password last set", ["sAMAccountName"] = "Logon name", ["scriptPath"] = "Logon script",
        ["servicePrincipalName"] = "Service names (SPN)", ["sIDHistory"] = "SID history", ["sn"] = "Last name",
        ["streetAddress"] = "Street", ["telephoneNumber"] = "Phone", ["thumbnailPhoto"] = "Photo", ["title"] = "Job title",
        ["userAccountControl"] = "Account options", ["userPrincipalName"] = "Sign-in name (UPN)", ["userWorkstations"] = "Allowed workstations",
        ["versionNumber"] = "Policy version", ["whenCreated"] = "Created"
    };

    // userAccountControl bits as the directory stores them; 4738 uses other bits and the codes below.
    private static readonly KeyValuePair<int, string>[] Flags = {
        new(0x2, "Account disabled"), new(0x20, "Password not required"), new(0x40, "User can't change the password"),
        new(0x10000, "Password never expires"), new(0x40000, "Smart card required"), new(0x80000, "Trusted for delegation to any service"),
        new(0x100000, "Can't be delegated"), new(0x200000, "DES encryption only"), new(0x400000, "Kerberos pre-authentication not required"),
        new(0x1000000, "Trusted to delegate with any sign-in method")
    };

    private static readonly Dictionary<int, string> AuditFlags = new() {
        [0] = "Account disabled", [2] = "Password not required", [9] = "Password never expires", [12] = "Smart card required",
        [13] = "Trusted for delegation to any service", [14] = "Can't be delegated", [15] = "DES encryption only",
        [16] = "Kerberos pre-authentication not required", [18] = "Trusted to delegate with any sign-in method"
    };

    internal static string SettingName(string attribute) => Settings.TryGetValue(attribute, out string? name) ? name : attribute;

    /// <summary>The options that differ between two stored userAccountControl values.</summary>
    internal static bool TryDescribeFlags(string? before, string? after, out string added, out string removed) {
        added = removed = string.Empty;
        if (!int.TryParse(before, out int old) || !int.TryParse(after, out int current)) {
            return false;
        }
        added = string.Join(", ", Flags.Where(flag => (current & flag.Key) != 0 && (old & flag.Key) == 0).Select(static flag => flag.Value));
        removed = string.Join(", ", Flags.Where(flag => (current & flag.Key) == 0 && (old & flag.Key) != 0).Select(static flag => flag.Value));
        return added.Length + removed.Length > 0;
    }

    /// <summary>Reads the %%2080-style codes of events 4738 and 4742: 2080 and up turn an option on, 2048 to 2079 turn it off.</summary>
    internal static (string Added, string Removed) DescribeAuditFlags(string? codes) {
        var added = new List<string>();
        var removed = new List<string>();
        foreach (string part in (codes ?? string.Empty).Split(new[] { '%', ' ', '\t', '\r', '\n', ',' }, StringSplitOptions.RemoveEmptyEntries)) {
            if (!int.TryParse(part, out int code)) {
                continue;
            }
            if (code is >= 2080 and < 2112 && AuditFlags.TryGetValue(code - 2080, out string? on)) {
                added.Add(on);
            } else if (code is >= 2048 and < 2080 && AuditFlags.TryGetValue(code - 2048, out string? off)) {
                removed.Add(off);
            }
        }
        return (string.Join(", ", added), string.Join(", ", removed));
    }

    /// <summary>A value from an account event in plain words. Null for codes Windows writes without a meaning of their own.</summary>
    internal static string? AccountValue(string? value) => value switch {
        null => null,
        "%%1792" or "<value changed, but not displayed>" => "Changed, not shown",
        "%%1793" or "<value not set>" => "Not set",
        "%%1794" or "<never>" => "Never",
        _ when value.StartsWith("%%", StringComparison.Ordinal) => null,
        _ => value
    };

    /// <summary>Reads the %%8448-style codes of event 4719. Null when none of them is known.</summary>
    internal static (string? Changes, bool Removed) DescribeAuditPolicyChanges(string? codes) {
        var changes = new List<string>();
        bool removed = false;
        foreach (string part in (codes ?? string.Empty).Split(new[] { '%', ' ', '\t', '\r', '\n', ',' }, StringSplitOptions.RemoveEmptyEntries)) {
            string? change = part switch {
                "8448" => "Success auditing turned off",
                "8449" => "Success auditing turned on",
                "8450" => "Failure auditing turned off",
                "8451" => "Failure auditing turned on",
                _ => null
            };
            if (change != null) {
                changes.Add(change);
                removed |= part is "8448" or "8450";
            }
        }
        return (changes.Count == 0 ? null : string.Join(", ", changes), removed);
    }

    internal static string? FlagConcern(string? flags) {
        if (flags == null) {
            return null;
        }
        return flags.Contains("pre-authentication") ? "Anyone on the network can request data that lets them guess this password offline."
            : flags.Contains("Trusted for delegation") ? "A service running as this account can act as anyone who connects to it."
            : flags.Contains("Trusted to delegate") ? "A service running as this account can act as other users without their password."
            : flags.Contains("Password not required") ? "The account can have an empty password."
            : flags.Contains("Password never expires") ? "The password stays valid until somebody changes it."
            : flags.Contains("DES") ? "DES encryption can be broken."
            : null;
    }

    internal static string? SettingConcern(string? attribute, EventReportArea area, bool added) => !added ? null : attribute?.ToLowerInvariant() switch {
        "sidhistory" => "The account also gets the access of the old SID.",
        "msds-allowedtoactonbehalfofotheridentity" => "The accounts named there can act as any user on this computer.",
        "msds-keycredentiallink" => "A new key can sign in as this account without its password.",
        "serviceprincipalname" when area == EventReportArea.Users => "Any domain user can now request a ticket and guess this password offline.",
        "msds-allowedtodelegateto" => "The account can act as other users for the services named there.",
        "ntsecuritydescriptor" => "Someone may have gained control over this object.",
        _ => null
    };

    internal static string Sentence(EventReportAction action) => action.Kind switch {
        EventReportActionKind.MemberAdded => $"{action.Member ?? "Someone"} was added to {action.Target}",
        EventReportActionKind.MemberRemoved => $"{action.Member ?? "Someone"} was removed from {action.Target}",
        EventReportActionKind.Linked => $"{action.Member ?? "A policy"} was linked to {action.Target}",
        EventReportActionKind.Unlinked => $"{action.Member ?? "A policy"} was unlinked from {action.Target}",
        EventReportActionKind.Created => $"{action.Target} was created",
        EventReportActionKind.Deleted => $"{action.Target} was deleted",
        EventReportActionKind.Moved => $"{action.Target} was moved",
        EventReportActionKind.Enabled => $"{action.Target} was enabled",
        EventReportActionKind.Disabled => $"{action.Target} was disabled",
        EventReportActionKind.Unlocked => $"{action.Target} was unlocked",
        EventReportActionKind.PasswordReset => $"The password of {action.Target} was reset",
        EventReportActionKind.PasswordChanged => $"{action.Target} changed their password",
        EventReportActionKind.Cleared => $"{action.Target} was cleared",
        _ when action.Setting == SettingName("userAccountControl") && action.After != null && action.Before == null => $"“{action.After}” was turned on for {action.Target}",
        _ when action.Setting == SettingName("userAccountControl") && action.After == null && action.Before != null => $"“{action.Before}” was turned off for {action.Target}",
        _ => action.Setting == null ? $"{action.Target} was changed" : $"{action.Setting} changed on {action.Target}"
    };
}
