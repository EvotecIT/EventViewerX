using System.Globalization;
using System.Text.RegularExpressions;

namespace EventViewerX.Presentation;

/// <summary>Short, readable text for the values that Windows records in a form meant for programs. The view of one event keeps the full value.</summary>
internal static class EventViewValues {
    // English messages of the audit events: "A user account was successfully changed." The verb tells events of one type apart.
    private static readonly Regex Verb = new(@"^(?:A|An|The) .+ (?:was|were) (?:successfully )?(\w+(?: (?:on|off|out))?)\.?$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    // An organizational unit lists its policies as [LDAP://cn={GUID},cn=policies,cn=system,DC=...;0].
    private static readonly Regex Link = new(@"\[LDAP://([^;\]]+);(\d+)\]", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100));

    private static readonly Dictionary<string, string> Classes = new(StringComparer.Ordinal) {
        ["1.2.840.113556.1.5.9"] = "user", ["1.2.840.113556.1.5.8"] = "group", ["1.2.840.113556.1.3.30"] = "computer", ["2.5.6.5"] = "organizationalUnit",
        ["1.2.840.113556.1.5.157"] = "groupPolicyContainer", ["1.2.840.113556.1.3.23"] = "container", ["2.5.6.6"] = "person", ["2.5.6.7"] = "organizationalPerson",
        ["2.5.6.0"] = "top"
    };

    private static readonly (int Bit, string Name)[] AccountFlags = {
        (0x1, "logon script"), (0x2, "disabled"), (0x8, "home folder required"), (0x10, "locked out"), (0x20, "password not required"), (0x40, "cannot change password"), (0x80, "reversible encryption"),
        (0x100, "temporary duplicate"), (0x200, "normal account"), (0x800, "trust account"), (0x1000, "workstation"), (0x2000, "domain controller"), (0x10000, "password never expires"),
        (0x20000, "MNS account"), (0x40000, "smart card required"), (0x80000, "trusted for delegation"), (0x100000, "not delegated"), (0x200000, "DES only"),
        (0x400000, "no preauthentication"), (0x800000, "password expired"), (0x1000000, "trusted to authenticate for delegation"), (0x4000000, "read-only domain controller")
    };

    /// <summary>What a list shows for a field of an event.</summary>
    internal static string Text(EventReportRow row, string field) {
        string value = Read(row, field);
        switch (field) {
            case "Action": return Action(value, Read(row, "OperationType"));
            case "FieldValue" or "AttributeValue": return Attribute(First(row, "FieldChanged", "AttributeLDAPDisplayName", "AttributeName"), value);
            case "NewValue": return Change(Read(row, "OldValue"), value);
            case "StatusText" when value == "None (0x00000000)": return "Success";
            case "ExceptionCode": return Exception(value);
            case "EncryptionTypeText": return Encryption(value);
            case "DurationMilliseconds" or "DegradationMilliseconds": return Duration(value);
        }
        if (value.Length > 0 && (field.EndsWith("ProcessName", StringComparison.Ordinal) || field == "ApplicationPath")) { return FileName(value); }
        return Name(Resource(value));
    }

    /// <summary>What to count a field by: changes of the same setting belong together whatever the values were.</summary>
    internal static string Group(EventReportRow row, string field) {
        string setting = field == "NewValue" ? Setting(Read(row, field)).Name : string.Empty;
        return setting.Length > 0 ? setting : Text(row, field);
    }

    /// <summary>The object behind a distinguished name, an account without a realm that is there twice, or the text itself.</summary>
    internal static string Name(string text) {
        if (text.Length > 3 && text[2] == '=') { return ObjectName(text); }
        int realm = text.LastIndexOf('@');
        return realm > 0 && text.StartsWith(text.Substring(realm + 1) + "\\", StringComparison.OrdinalIgnoreCase) ? text.Substring(0, realm) : text;
    }

    private static string ObjectName(string text) {
        List<string>? parts = Parts(text);
        if (parts == null) { return text; }
        // A policy is a container named by its GUID, with one for the computer and one for the user part.
        int policies = parts.FindIndex(static part => part.Equals("Policies", StringComparison.OrdinalIgnoreCase));
        if (policies == 2 && parts[1].StartsWith("{", StringComparison.Ordinal)) { return parts[1] + " " + parts[0]; }
        int dns = parts.FindIndex(static part => part.Equals("MicrosoftDNS", StringComparison.OrdinalIgnoreCase));
        return dns == 2 ? (parts[0] == "@" ? parts[1] : parts[0] + "." + parts[1]) + " (DNS)" : parts[0];
    }

    /// <summary>The values of a distinguished name, or null when the text is something else.</summary>
    private static List<string>? Parts(string text) {
        var parts = new List<string>();
        int start = 0;
        while (start < text.Length) {
            int equal = text.IndexOf('=', start);
            if (equal <= start || equal - start > 40) { return null; }
            for (int index = start; index < equal; index++) {
                if (!char.IsLetterOrDigit(text[index]) && text[index] is not ('.' or '-')) { return null; }
            }
            var value = new List<byte>();
            int position = equal + 1;
            for (; position < text.Length && text[position] != ','; position++) {
                if (text[position] == '\\' && position + 1 < text.Length) {
                    // A character is escaped as itself, or as the hexadecimal bytes of its UTF-8 form.
                    if (position + 2 < text.Length && byte.TryParse(text.Substring(position + 1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out byte escaped)) {
                        value.Add(escaped);
                        position += 2;
                        continue;
                    }
                    position++;
                }
                int length = char.IsHighSurrogate(text[position]) && position + 1 < text.Length ? 2 : 1;
                value.AddRange(System.Text.Encoding.UTF8.GetBytes(text.Substring(position, length)));
                position += length - 1;
            }
            parts.Add(System.Text.Encoding.UTF8.GetString(value.ToArray()));
            start = position + 1;
        }
        return parts.Count < 2 ? null : parts;
    }

    private static string Action(string text, string operation) {
        // An attribute change writes an event for the old and one for the new value.
        if (text.StartsWith("An attempt was made to reset an account", StringComparison.Ordinal)) { return "Password reset attempt"; }
        if (operation.StartsWith("Value ", StringComparison.Ordinal)) { return operation; }
        Match match = text.Length > 200 ? Match.Empty : Verb.Match(text);
        if (!match.Success) { return text; }
        string verb = match.Groups[1].Value;
        return char.ToUpperInvariant(verb[0]) + verb.Substring(1);
    }

    private static string Attribute(string name, string value) {
        value = Resource(value);
        if (value.Length == 0) { return value; }
        switch (name.ToUpperInvariant()) {
            case "OBJECTCLASS": return Classes.TryGetValue(value, out string? known) ? known : value;
            case "LOCKOUTTIME" when value == "0": return "not locked out";
            case "PWDLASTSET" when value == "0": return "change at next logon";
            case "ACCOUNTEXPIRES" when value is "0" or "9223372036854775807": return "never";
            case "LOCKOUTTIME" or "PWDLASTSET" or "ACCOUNTEXPIRES" or "LASTLOGONTIMESTAMP":
                return long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long ticks) && ticks < DateTime.MaxValue.ToFileTimeUtc()
                    ? EventViewText.Time(DateTime.FromFileTimeUtc(ticks)) : value;
            case "USERACCOUNTCONTROL":
                return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int flags) && AccountFlags.Any(flag => (flags & flag.Bit) != 0)
                    ? string.Join(", ", AccountFlags.Where(flag => (flags & flag.Bit) != 0).Select(static flag => flag.Name).Concat(Unknown(flags))) : value;
            case "GPLINK": return Link.Matches(value) is { Count: > 0 } links ? string.Join(", ", links.Cast<Match>().Select(static link => Name(link.Groups[1].Value) + LinkState(link.Groups[2].Value))) : value;
            case "GPOPTIONS": return value switch { "0" => "inherits policies", "1" => "blocks inheritance", _ => value };
            default: return Name(value);
        }
    }

    private static string[] Unknown(int flags) {
        int left = flags & ~AccountFlags.Aggregate(0, static (all, flag) => all | flag.Bit);
        return left == 0 ? Array.Empty<string>() : new[] { "0x" + left.ToString("X", CultureInfo.InvariantCulture) };
    }

    private static string LinkState(string options) => options switch { "0" => string.Empty, "1" => " (disabled)", "2" => " (enforced)", "3" => " (disabled, enforced)", _ => " (options " + options + ")" };

    /// <summary>A setting with its old and new value. Windows Defender writes the registry path in front of both.</summary>
    private static string Change(string before, string after) {
        (string setting, string old) = Setting(before);
        (string changed, string current) = Setting(after);
        if (setting.Length == 0) { setting = changed; }
        if (old.Length == 0 && current.Length == 0) { return setting; }
        return (setting.Length == 0 ? string.Empty : setting + ": ") + (old.Length == 0 ? "(none)" : old) + " → " + (current.Length == 0 ? "(none)" : current);
    }

    private static (string Name, string Value) Setting(string text) {
        int equal = text.IndexOf(" = ", StringComparison.Ordinal);
        return equal < 0 ? (string.Empty, text) : (FileName(text.Substring(0, equal)), text.Substring(equal + 3));
    }

    private static string Exception(string code) {
        string digits = code.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? code.Substring(2) : code;
        string? meaning = digits.ToUpperInvariant() switch {
            "E0434352" => ".NET exception",
            "C0000005" => "access violation",
            "C0000374" => "heap corruption",
            "C0000409" => "fail fast",
            "C00000FD" => "stack overflow",
            "80000003" => "breakpoint",
            _ => null
        };
        return digits.Length == 0 ? string.Empty : "0x" + digits + (meaning == null ? string.Empty : " " + meaning);
    }

    private static string Encryption(string text) => text.StartsWith("AES128_", StringComparison.Ordinal) || text.StartsWith("AES256_", StringComparison.Ordinal) ? text.Substring(0, 6) : text;

    private static string Duration(string text) => !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double milliseconds) ? text
        : milliseconds < 1000 ? milliseconds.ToString("0", CultureInfo.InvariantCulture) + " ms"
        : milliseconds < 120000 ? (milliseconds / 1000).ToString("0.0", CultureInfo.InvariantCulture) + " s"
        : (milliseconds / 60000).ToString("0.0", CultureInfo.InvariantCulture) + " min";

    /// <summary>Audit events name some values by their number in the Windows message table.</summary>
    private static string Resource(string value) => value switch {
        "%%14672" => "<binary>",
        "%%14673" => "<null>",
        _ => value
    };

    private static string FileName(string path) => path.Substring(path.LastIndexOf('\\') + 1);

    private static string First(EventReportRow row, params string[] fields) => fields.Select(field => Read(row, field)).FirstOrDefault(static text => text.Length > 0) ?? string.Empty;

    private static string Read(EventReportRow row, string field) => row.Values.TryGetValue(field, out object? value) ? EventViewText.Value(value) : string.Empty;
}
