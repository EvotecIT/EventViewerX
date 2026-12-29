using System.Text;
using System.Text.RegularExpressions;

namespace EventViewerX.Sigma;

/// <summary>Preserves Sigma escaping independently of PowerShell wildcard syntax.</summary>
internal static class SigmaStringPattern {
    internal static EventPredicate Compile(string field, string value, string? modifier, bool ignoreCase, bool anyDash = false, char? separator = null) {
        var literal = new StringBuilder();
        var pattern = new StringBuilder("(?s)");
        if (modifier is null or "startswith") { pattern.Append("\\A"); }
        // A wildcard stays within one of several values.
        string any = separator is char end ? "[^\\x" + ((int)end).ToString("X2") + "]" : ".";
        bool wildcard = false;
        char previous = '\0';
        for (int index = 0; index < value.Length; index++) {
            char current = value[index];
            if (current == '\\' && index + 1 < value.Length && value[index + 1] is '\\' or '*' or '?') {
                current = value[++index];
            } else if (current is '*' or '?') {
                wildcard = true;
                pattern.Append(current == '*' ? any + "*" : any);
                previous = '\0';
                continue;
            }
            literal.Append(current);
            if (anyDash && current is '-' or '/' && !IsWordCharacter(previous) &&
                index + 1 < value.Length && IsWordCharacter(value[index + 1])) {
                wildcard = true;
                pattern.Append(AnyDash);
            } else {
                pattern.Append(Regex.Escape(current.ToString()));
            }
            previous = current;
        }
        if (modifier is null or "endswith") { pattern.Append("\\z"); }
        EventPredicateOperator comparison = wildcard ? EventPredicateOperator.MatchesRegex : modifier switch {
            "contains" => EventPredicateOperator.Contains,
            "startswith" => EventPredicateOperator.StartsWith,
            "endswith" => EventPredicateOperator.EndsWith,
            _ => EventPredicateOperator.Equal
        };
        EventPredicate result = EventPredicate.Compare(field, comparison, wildcard ? pattern.ToString() : literal.ToString());
        result.IgnoreCase = ignoreCase;
        result.Validate();
        return result;
    }

    /// <summary>
    /// Encodes a value as Base64 at each of the three positions it can take inside a longer encoded text. The characters
    /// that also depend on the text around the value are left out.
    /// </summary>
    internal static string[] EncodeBase64AtEachOffset(string value) {
        byte[] bytes = Encoding.UTF8.GetBytes(Unescape(value));
        var encoded = new string[3];
        for (int offset = 0; offset < encoded.Length; offset++) {
            var padded = new byte[offset + bytes.Length];
            bytes.CopyTo(padded, offset);
            string text = Convert.ToBase64String(padded);
            int start = offset == 0 ? 0 : offset + 1;
            int end = text.Length - (padded.Length % 3) switch { 0 => 0, 1 => 3, _ => 2 };
            if (end <= start) {
                throw new SigmaConditionException(
                    "EVXSIGMA129", $"Sigma value '{value}' is too short to find in Base64 text at every position.");
            }
            encoded[offset] = text.Substring(start, end - start);
        }
        return encoded;
    }

    private static string Unescape(string value) {
        var text = new StringBuilder(value.Length);
        for (int index = 0; index < value.Length; index++) {
            char current = value[index];
            if (current == '\\' && index + 1 < value.Length && value[index + 1] is '\\' or '*' or '?') {
                current = value[++index];
            } else if (current is '*' or '?') {
                throw new SigmaConditionException(
                    "EVXSIGMA129", $"Sigma value '{value}' has a wildcard, which cannot be encoded as Base64.");
            }
            text.Append(current);
        }
        return text.ToString();
    }

    // Windows programs accept these in front of an option: hyphen, slash, en dash, em dash and horizontal bar.
    private const string AnyDash = "[-/\u2013\u2014\u2015]";

    private static bool IsWordCharacter(char value) => char.IsLetterOrDigit(value) || value == '_';
}
