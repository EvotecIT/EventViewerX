using System.Text.RegularExpressions;

namespace EventViewerX;

/// <summary>Groups whose members have administrative rights. Their SIDs are the same in every language.</summary>
internal static class EventPrivilegedGroups {
    // Domain Admins, Schema Admins, Enterprise Admins, Key Admins, Enterprise Key Admins
    private const string DomainGroups = "512|518|519|526|527";
    // Administrators, Account Operators, Server Operators, Print Operators, Backup Operators
    private const string BuiltInGroups = "544|548|549|550|551";
    private const string SidPattern =
        @"^\s*S-1-5-(?:21-\d+-\d+-\d+-(?:" + DomainGroups + ")|32-(?:" + BuiltInGroups + @"))\s*$";
    // Anything else in the place of a SID, such as an empty text or a hidden value in a report, says nothing about the group.
    private const string AnySidPattern = @"^\s*S-1-\d";
    private const string NamePattern =
        @"^(?:[^\\]*\\)?(?:Domain Admins|Enterprise Admins|Schema Admins|Administrators|Account Operators|Server Operators|" +
        @"Backup Operators|Print Operators|Key Admins|Enterprise Key Admins)$";

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex PrivilegedSid = new(SidPattern, Options);
    private static readonly Regex AnySid = new(AnySidPattern, Options);
    private static readonly Regex PrivilegedName = new(NamePattern, Options);

    /// <summary>
    /// Matches events about one of the groups by the SID in <paramref name="sidField"/>. Stored events of version 5.0.0
    /// have no such field, so their English name in <paramref name="nameField"/> counts.
    /// </summary>
    internal static EventPredicate CreatePredicate(string sidField, string nameField) =>
        EventPredicate.AnyOf(
            EventPredicate.Compare(sidField, EventPredicateOperator.MatchesRegex, SidPattern),
            EventPredicate.AllOf(
                EventPredicate.Not(EventPredicate.Compare(sidField, EventPredicateOperator.MatchesRegex, AnySidPattern)),
                EventPredicate.Compare(nameField, EventPredicateOperator.MatchesRegex, NamePattern)));

    /// <summary>Checks the SID, or the English name when the record kept no SID.</summary>
    internal static bool Contains(string? sid, string name) =>
        sid != null && AnySid.IsMatch(sid) ? PrivilegedSid.IsMatch(sid) : PrivilegedName.IsMatch(name);
}
