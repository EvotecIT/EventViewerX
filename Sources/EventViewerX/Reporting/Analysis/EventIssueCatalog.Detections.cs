using System.Globalization;
using static EventViewerX.Reporting.EventIssueContext;

namespace EventViewerX.Reporting;

internal static partial class EventIssueCatalog {
    private static void DescribeDetection(EventIssueContext events, EventIssueText text) {
        EventReportRow latest = events.Rows[0];
        text.Severity = events.Rows.Max(static row => Enum.TryParse(Field(row, nameof(EventDetectionFinding.Severity)), ignoreCase: true, out EventDetectionSeverity severity)
            ? severity
            : EventDetectionSeverity.Medium);
        text.Confidence = int.TryParse(Field(latest, nameof(EventDetectionFinding.Confidence)), NumberStyles.Integer, CultureInfo.InvariantCulture, out int confidence)
            ? confidence
            : 0;
        text.Title = Field(latest, nameof(EventDetectionFinding.Title)) ?? events.Subject ?? "Detection rule matched";
        if (events.Count > 1) {
            text.Title += " (" + events.Times + ")";
        }

        // "Observation matched rule X" repeats the title. A burst or a sequence says something the title doesn't.
        string? reason = Field(latest, nameof(EventDetectionFinding.Explanation));
        bool repeatsTheRule = reason?.StartsWith("Observation matched", StringComparison.Ordinal) == true;
        bool complete = events.Rows.All(static row => Field(row, nameof(EventDetectionFinding.Status)) is null or nameof(EventDetectionFindingStatus.Matched));
        (string Impact, string Step)? guide = complete ? DetectionGuide(Field(latest, nameof(EventDetectionFinding.RuleId))) : null;
        text.Impact = guide?.Impact ?? (repeatsTheRule ? string.Empty : reason ?? string.Empty);

        IReadOnlyDictionary<EventReportRow, string[]> accounts = DetectionAccounts(events.Rows);
        KeyValuePair<string, int>[] busiest = CountNames(accounts.Values.SelectMany(static names => names));
        string start = busiest.Length > 1 && busiest[0].Value > busiest[1].Value
            ? " Start with " + busiest[0].Key + ", involved in " + Number(busiest[0].Value) + " of " + Number(events.Count) + "."
            : string.Empty;

        text.Fact(busiest.Length == 1 ? "Account" : "Accounts", FirstNames(busiest));
        text.Fact("From", FirstNames(CountNames(events.Rows.SelectMany(static row => (Field(row, "Address") ?? string.Empty).Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries)))));
        text.Fact("About", events.Summary(new[] { "Target" }));
        text.Fact("Why it matched", repeatsTheRule ? null : reason);
        text.Fact("ATT&CK technique", DetectionTechniques(latest) is { Length: > 0 } techniques ? string.Join(", ", techniques.Select(TechniqueName)) : null);
        text.Fact("Rule", events.Subject == null ? null : events.Subject + (text.Confidence > 0 ? ", confidence " + text.Confidence.ToString(CultureInfo.InvariantCulture) + " of 100" : string.Empty));
        text.Fact("Result", complete ? null : events.Summary(new[] { nameof(EventDetectionFinding.Status) }));
        string? expected = Field(latest, nameof(EventDetectionFinding.FalsePositives));
        text.Fact("Can be expected when", expected);

        text.Step((guide?.Step ?? "Review the supporting events and confirm who or what was responsible.") + start);
        if (expected != null) {
            text.Step("Rule out the expected cases listed in the evidence.");
        }
    }

    private static KeyValuePair<string, int>[] CountNames(IEnumerable<string> names) => names.GroupBy(static name => name, StringComparer.OrdinalIgnoreCase)
        .Select(static group => new KeyValuePair<string, int>(group.Key, group.Count()))
        .OrderByDescending(static item => item.Value).ThenBy(static item => item.Key, StringComparer.OrdinalIgnoreCase).ToArray();

    private static string? FirstNames(KeyValuePair<string, int>[] names) => names.Length == 0 ? null
        : names.Length == 1 ? names[0].Key
        : string.Join(", ", names.Take(5).Select(static item => item.Key + " (" + Number(item.Value) + ")")) + (names.Length > 5 ? " and " + Number(names.Length - 5) + " more" : string.Empty);

    /// <summary>The accounts each finding names, with the domain only where two domains have an account of that name.</summary>
    internal static IReadOnlyDictionary<EventReportRow, string[]> DetectionAccounts(IReadOnlyList<EventReportRow> findings) {
        var read = findings.Select(static row => (Row: row, Accounts: (Field(row, "Account") ?? string.Empty)
            .Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries).Select(SplitAccount).ToArray())).ToArray();
        // "corp.example.com" is CORP, unless another domain starts with the same label.
        var ambiguous = new HashSet<string>(read.SelectMany(static item => item.Accounts).Select(static account => account.Domain).OfType<string>()
            .Where(static domain => domain.IndexOf('.') >= 0).Distinct(StringComparer.Ordinal).GroupBy(static domain => domain.Split('.')[0], StringComparer.Ordinal)
            .Where(static group => group.Count() > 1).Select(static group => group.Key), StringComparer.Ordinal);
        read = read.Select(item => (item.Row, item.Accounts.Select(account => (account.Name,
            account.Domain is { } domain && domain.IndexOf('.') >= 0 && !ambiguous.Contains(domain.Split('.')[0]) ? domain.Split('.')[0] : account.Domain)).ToArray())).ToArray();
        var shared = new HashSet<string>(read.SelectMany(static item => item.Accounts).Where(static account => account.Domain != null)
            .GroupBy(static account => account.Name, StringComparer.OrdinalIgnoreCase)
            .Where(static group => group.Select(static account => account.Domain).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
            .Select(static group => group.Key), StringComparer.OrdinalIgnoreCase);
        return read.ToDictionary(static item => item.Row, item => item.Accounts
            .Select(account => account.Domain != null && shared.Contains(account.Name) ? account.Domain + "\\" + account.Name : account.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
    }

    // Kerberos writes "alex@CORP.EXAMPLE.COM" where other events write "CORP\alex".
    private static (string Name, string? Domain) SplitAccount(string account) {
        int slash = account.IndexOf('\\'), at = account.IndexOf('@');
        return slash >= 0 ? (account.Substring(slash + 1), Label(account.Substring(0, slash)))
            : at > 0 ? (account.Substring(0, at), Label(account.Substring(at + 1)))
            : (account, null);

        static string? Label(string domain) => domain.Trim('.', '-', ' ') is { Length: > 0 } name ? name.ToUpperInvariant() : null;
    }

    /// <summary>The ATT&amp;CK technique numbers among a finding's tags, such as "T1110".</summary>
    internal static string[] DetectionTechniques(EventReportRow row) => (Field(row, nameof(EventDetectionFinding.Tags)) ?? string.Empty)
        .Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)
        .Where(static tag => tag.Length >= 12 && tag.StartsWith("attack.t", StringComparison.OrdinalIgnoreCase) && char.IsDigit(tag[8]))
        .Select(static tag => tag.Substring(7).ToUpperInvariant()).Distinct(StringComparer.Ordinal).ToArray();

    /// <summary>"T1110 Brute Force"; the number alone for a technique without a known name.</summary>
    internal static string TechniqueName(string id) => id switch {
        "T1003" => "T1003 OS Credential Dumping",
        "T1003.001" => "T1003.001 LSASS Memory",
        "T1003.006" => "T1003.006 DCSync",
        "T1021" => "T1021 Remote Services",
        "T1021.001" => "T1021.001 Remote Desktop Protocol",
        "T1021.002" => "T1021.002 SMB/Windows Admin Shares",
        "T1021.006" => "T1021.006 Windows Remote Management",
        "T1047" => "T1047 Windows Management Instrumentation",
        "T1053" => "T1053 Scheduled Task/Job",
        "T1053.005" => "T1053.005 Scheduled Task",
        "T1055" => "T1055 Process Injection",
        "T1059" => "T1059 Command and Scripting Interpreter",
        "T1059.001" => "T1059.001 PowerShell",
        "T1059.003" => "T1059.003 Windows Command Shell",
        "T1070" => "T1070 Indicator Removal",
        "T1070.001" => "T1070.001 Clear Windows Event Logs",
        "T1070.006" => "T1070.006 Timestomp",
        "T1078" => "T1078 Valid Accounts",
        "T1098" => "T1098 Account Manipulation",
        "T1110" => "T1110 Brute Force",
        "T1110.001" => "T1110.001 Password Guessing",
        "T1110.003" => "T1110.003 Password Spraying",
        "T1112" => "T1112 Modify Registry",
        "T1134.005" => "T1134.005 SID-History Injection",
        "T1136" => "T1136 Create Account",
        "T1218" => "T1218 System Binary Proxy Execution",
        "T1484" => "T1484 Domain or Tenant Policy Modification",
        "T1484.001" => "T1484.001 Group Policy Modification",
        "T1484.002" => "T1484.002 Trust Modification",
        "T1485" => "T1485 Data Destruction",
        "T1543.003" => "T1543.003 Windows Service",
        "T1547.001" => "T1547.001 Registry Run Keys / Startup Folder",
        "T1555" => "T1555 Credentials from Password Stores",
        "T1557" => "T1557 Adversary-in-the-Middle",
        "T1558" => "T1558 Steal or Forge Kerberos Tickets",
        "T1558.003" => "T1558.003 Kerberoasting",
        "T1558.004" => "T1558.004 AS-REP Roasting",
        "T1562" => "T1562 Impair Defenses",
        "T1562.001" => "T1562.001 Disable or Modify Tools",
        "T1562.002" => "T1562.002 Disable Windows Event Logging",
        "T1569.002" => "T1569.002 Service Execution",
        "T1649" => "T1649 Steal or Forge Authentication Certificates",
        _ => id
    };

    /// <summary>What a built-in rule's match means and what to check first. Other rules explain themselves.</summary>
    internal static (string Impact, string Step)? DetectionGuide(string? rule) => rule?.ToUpperInvariant() switch {
        "EVX-EVENTING-0001" => ("Everything the Security log held before this is gone from the computer. Clearing it is rarely needed and can hide activity.",
            "Ask the account that cleared it why, and look for copies of the earlier events on a collector."),
        "EVX-EVENTING-0002" => ("The Security log was full, so newer events may never have been recorded.",
            "Make the log larger or let it overwrite old events."),
        "EVX-EVENTING-0003" => ("Windows may now record less than before, and later activity can go unseen.",
            "Compare the audit policy with your baseline and confirm who changed it."),
        "EVX-EVENTING-0004" => ("The earlier events of this log are gone from the computer.",
            "Ask the account that cleared it why."),
        "EVX-EVENTING-0005" => ("The computer stopped because it could no longer write to the Security log.",
            "Check the size and retention of the Security log on this computer."),
        "EVX-EVENTING-0006" => ("Event times before and after the change can't be compared directly.",
            "Check whether the time service or a person changed the clock."),
        "EVX-IDENTITY-0001" => ("Members of these groups control the domain or its computers.",
            "Confirm that the change was approved, and undo it if it wasn't."),
        "EVX-IDENTITY-0002" => ("An account with SID history keeps the access of another account, which can include administrative rights.",
            "Confirm that a migration was under way. Otherwise treat the account as compromised."),
        "EVX-IDENTITY-0003" => ("An account was enabled, disabled or locked out.",
            "Look for accounts you didn't expect to be enabled."),
        "EVX-IDENTITY-0004" => ("User rights decide who can sign in, back up files or act as the system.",
            "Check which right was given to whom."),
        "EVX-IDENTITY-0005" => ("Someone signed in with administrative rights. That is normal for administrators and some services, so the unexpected accounts matter.",
            "Look for accounts that shouldn't have administrative rights."),
        "EVX-IDENTITY-0006" => ("The members get or lose whatever access the group gives.",
            "Confirm that the change was planned."),
        "EVX-IDENTITY-0007" => ("Something that was important enough to audit is gone.",
            "Confirm that the deletion was planned, and restore the object if it wasn't."),
        "EVX-IDENTITY-0008" => ("The computer can't sign in to the domain any more.",
            "Confirm that the computer was retired."),
        "EVX-IDENTITY-0009" => ("Something keeps using an old password, or someone is guessing.",
            "Look on the computer the wrong passwords come from for saved credentials of the account."),
        "EVX-IDENTITY-0010" => ("People from another domain or forest may now be able to sign in here.",
            "Confirm that the trust was planned, and check its direction and SID filtering."),
        "EVX-IDENTITY-0011" => ("This password opens the domain controller even when Active Directory is stopped.",
            "Confirm that an administrator did this on purpose."),
        "EVX-IDENTITY-0012" => ("The account now has the access of another account, which can include administrative rights.",
            "Confirm that a migration was under way. Otherwise treat the account as compromised."),
        "EVX-IDENTITY-0013" => ("A server can't start its service, or somebody tried to read a password that isn't theirs.",
            "If the server should use the account, let it retrieve the password. If not, find out what ran there."),
        "EVX-IDENTITY-0014" => ("The policy applies to the whole domain.",
            "Compare the new values with your baseline."),
        "EVX-AUTH-0001" => ("NTLM version 1 is easy to break, so a captured sign-in can reveal the password.",
            "Find the device or program that still uses it and update or reconfigure it."),
        "EVX-AUTH-0002" => ("Many wrong passwords in a short time are a saved old password or someone guessing.",
            "Check whether the account normally signs in from the addresses in the evidence."),
        "EVX-AUTH-0003" => ("Usually a mistyped password. After many attempts or from an unusual address it can be a guessed one.",
            "Check the address and the time with the account's owner."),
        "EVX-AUTH-0004" => ("Tickets with RC4 or DES are easier to break, and Windows is turning this encryption off.",
            "Allow AES for the account and reset its password so that AES keys exist."),
        "EVX-AUTH-0005" => ("A ticket with RC4 or DES makes the service account's password easier to guess.",
            "Allow AES for the service account and give it a long random password."),
        "EVX-AUTH-0006" => ("Kerberos kept refusing the account, so whatever uses it isn't working.",
            "Check the failure reason in the evidence and the computer the requests come from."),
        "EVX-AUTH-0007" => ("Someone on the network could read or change what this program exchanges with the directory.",
            "Find the program at the address in the evidence and switch it to LDAPS or signing."),
        "EVX-AUTH-0008" => ("SMB1 has known security holes and is off by default in current Windows.",
            "Update or replace the device that still uses it, then turn SMB1 off."),
        "EVX-AUTH-0009" => ("The Kerberos policy decides how long sign-ins stay valid across the domain.",
            "Compare the new values with your baseline."),
        "EVX-AUTH-0010" => ("This account or service can stop working when domain controllers stop accepting RC4.",
            "Give the account AES keys before RC4 is turned off."),
        "EVX-AUTH-0011" => ("Trying a few common passwords on many accounts avoids lockouts. A single weak password is enough to get in.",
            "Find out what the source is. Block it if you don't know it, and check whether any of the accounts signed in from it."),
        "EVX-AUTH-0012" => ("NTLM version 1 is easy to break, so a captured sign-in can reveal the password.",
            "Update or reconfigure the program named in the evidence."),
        "EVX-GOVERNANCE-0001" => ("The policy's settings no longer apply anywhere it was linked.",
            "Confirm that the policy was retired, and restore it from a backup if it wasn't."),
        "EVX-GOVERNANCE-0002" => ("Settings now apply to different users and computers than before.",
            "Check where the policy was linked or unlinked."),
        "EVX-GOVERNANCE-0003" => ("A certificate was issued. That is normal, but one with another person's name can sign in as that person.",
            "Look for certificates whose name differs from the account that asked for them."),
        "EVX-GOVERNANCE-0004" => ("A new policy applies nowhere until someone links it.",
            "Confirm that the policy is expected."),
        "EVX-GOVERNANCE-0005" or "EVX-GOVERNANCE-0006" => ("The change reaches every user and computer the policy applies to.",
            "Compare the policy with its last backup and confirm that the change was planned."),
        "EVX-GOVERNANCE-0007" => ("The drive can be read by anyone who has the computer until protection resumes.",
            "Check that protection was turned on again."),
        "EVX-GOVERNANCE-0008" => ("Recovery keys saved earlier may no longer unlock the drive.",
            "Check that the current recovery key is stored in the directory."),
        "EVX-GOVERNANCE-0009" => ("Who controls the certification authority can issue certificates that sign in as anyone.",
            "Confirm that the change was planned."),
        "EVX-GOVERNANCE-0010" => ("A template that lets people choose the name in a certificate can give them another person's rights.",
            "Check who may enrol, and whether the requester can supply the subject name."),
        "EVX-ENDPOINT-0001" => ("Defender found malware or unwanted software.",
            "Check whether Defender removed it, and find out how it arrived."),
        "EVX-ENDPOINT-0002" => ("Most of these come from updates, but a new exclusion weakens protection.",
            "Look for new exclusions among the changed settings."),
        "EVX-ENDPOINT-0003" or "EVX-ENDPOINT-0006" or "EVX-ENDPOINT-0007" => ("Scheduled tasks are normal for software, but they are also a common way for malware to stay on a computer.",
            "Check what the task runs and which account it uses."),
        "EVX-ENDPOINT-0004" => ("The firewall now treats some traffic differently. Installers add rules often.",
            "Look for rules that open the computer to every address."),
        "EVX-ENDPOINT-0005" => ("Defender acted on malware or unwanted software.",
            "Check that the action succeeded, and find out how the threat arrived."),
        "EVX-ENDPOINT-0008" => ("Whatever the task did no longer happens. Malware also removes tasks to hide that it ran.",
            "Check whether the deleted task was doing something you need."),
        "EVX-ENDPOINT-0009" => ("Traffic the rule allowed or blocked is handled differently now.",
            "Check whether the deleted rule was protecting something."),
        "EVX-ENDPOINT-0010" => ("A program can capture network traffic on this computer.",
            "Confirm that a known tool installed the driver."),
        "EVX-ENDPOINT-0012" => ("A device was connected to the computer.",
            "Look for storage devices on computers where they are not allowed."),
        "EVX-ENDPOINT-0013" => ("Malware can now run without being stopped or noticed.",
            "Turn the protection back on, and find out who or what turned it off."),
        "EVX-ENDPOINT-0014" => ("Attackers install such services to run commands as the system, and some administration tools do the same.",
            "Find out who installed the service and what its command does."),
        "EVX-SERVER-0001" => ("Data may be lost, and backups made since then can contain the damage.",
            "Keep the last good backups, run DBCC CHECKDB and check the storage."),
        "EVX-SERVER-0002" => ("A restore would lose everything since the last good backup.",
            "Check free space and permissions at the backup location, then back up again."),
        "EVX-SERVER-0003" => ("An application uses an old password, or somebody is guessing.",
            "Find out what runs at the address in the evidence."),
        "EVX-SERVER-0004" => ("Its directory changes no longer reach the other domain controllers.",
            "Take the domain controller off the network, then demote and rebuild it."),
        "EVX-SERVER-0005" => ("Replicated folders drift apart. If this is SYSVOL, computers get different Group Policy depending on the domain controller.",
            "Back up the replicated folder, then follow the event's own message."),
        "EVX-SERVER-0006" => ("All roles of the cluster stopped.",
            "Check the network between the nodes and the witness at that time."),
        "EVX-SERVER-0007" => ("The virtual machine is gone from the host. Its disks may still be there.",
            "Confirm that the machine was retired."),
        "EVX-SERVER-0008" => ("Whatever runs in the virtual machine stands still, and other machines on the same disk are next.",
            "Free space on the host and look for old checkpoints."),
        _ => null
    };
}
