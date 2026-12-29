namespace EventViewerX;

/// <summary>Groups whose members have administrative rights. Their SIDs are the same in every language.</summary>
internal static class EventPrivilegedGroups {
    // Domain Admins, Schema Admins, Enterprise Admins, Key Admins, Enterprise Key Admins
    private const string DomainGroups = "512|518|519|526|527";
    // Administrators, Account Operators, Server Operators, Print Operators, Backup Operators
    private const string BuiltInGroups = "544|548|549|550|551";
    private const string SidPattern =
        @"^\s*S-1-5-(?:21-\d+-\d+-\d+-(?:" + DomainGroups + ")|32-(?:" + BuiltInGroups + @"))\s*$";
    private static readonly System.Text.RegularExpressions.Regex Sid = new(
        SidPattern,
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Matches events about one of the groups by the SID in <paramref name="field"/>.</summary>
    internal static EventPredicate CreatePredicate(string field) =>
        EventPredicate.Compare(field, EventPredicateOperator.MatchesRegex, SidPattern);

    /// <summary>Checks the SID, or the English name when the record kept no SID.</summary>
    internal static bool Contains(string? sid, string name) =>
        sid != null && sid.StartsWith("S-1-5-", StringComparison.OrdinalIgnoreCase)
            ? Sid.IsMatch(sid)
            : name.ToLowerInvariant() is "domain admins" or "enterprise admins" or "schema admins" or "administrators"
                or "account operators" or "server operators" or "backup operators" or "print operators" or "key admins" or "enterprise key admins";
}
