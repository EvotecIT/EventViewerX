using System.Net;
using EventViewerX.Reporting;

namespace EventViewerX;

/// <summary>Where a sign-in came from and whether it failed the way a guessed password does.</summary>
internal static class EventSignInSource {
    // Typed records hold the name of a code, raw events the number. Other failures, such as an expired password, a clock
    // that is off or a missing right, also hit many accounts at once but say nothing about guessing.
    private const string GuessedPassword =
        "^(?:(?:0x)?(?:c0000064|c000006a|c000006d|c0000072|c0000234|0*18)$" +
        "|StatusNoSuchUser|StatusWrongPassword|StatusLogonFailure|StatusAccountDisabled|StatusAccountLockedOut|KdcErrPreauthFailed)";

    /// <summary>Matches failed sign-ins (4625, 4771) with a wrong name or password, or a disabled or locked account.</summary>
    internal static EventPredicate CreateGuessedPasswordPredicate() => EventPredicate.AnyOf(
        EventPredicate.Compare("SubStatus", EventPredicateOperator.MatchesRegex, GuessedPassword),
        EventPredicate.Compare("Status", EventPredicateOperator.MatchesRegex, GuessedPassword),
        EventPredicate.Compare("FailureCode", EventPredicateOperator.MatchesRegex, GuessedPassword));

    /// <summary>
    /// The address in one spelling, or the workstation name when Windows recorded no address or only the computer's own.
    /// Null when neither says where the sign-in came from.
    /// </summary>
    internal static string? Resolve(string? address, string? workstation) {
        string? remote = Recorded(address);
        if (remote != null) {
            remote = EventActivityBuilder.CanonicalAddress(remote);
            if (!IPAddress.TryParse(remote, out IPAddress? parsed) || !IPAddress.IsLoopback(parsed)) {
                return remote;
            }
        }
        return Recorded(workstation?.TrimStart('\\'));
    }

    private static string? Recorded(string? value) {
        string text = value?.Trim() ?? string.Empty;
        return text.Trim('-').Length == 0 ? null : text;
    }
}
