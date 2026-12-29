using System.Globalization;
using System.Text.RegularExpressions;

namespace EventViewerX.Cli;

/// <summary>Reads option values and says what is accepted when one is wrong.</summary>
internal static partial class CliValues {
    private const string DurationForms = "a time such as 30m, 24h, 7d, 1.12:00:00 (days.hours:minutes:seconds) or 01:30:00";

    /// <summary>Returns the value in its documented spelling, or throws an exception that says what is accepted.</summary>
    internal static string Check(CliOption option, string value, string command) {
        switch (option.Kind) {
            case CliOptionKind.Number:
                if (!long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long number)) {
                    throw Refused(option, value, command, "a whole number");
                }
                return number >= option.Minimum && number <= option.Maximum
                    ? value
                    : throw Refused(option, value, command, option.Maximum is int.MaxValue or long.MaxValue
                        ? $"a number of {option.Minimum} or more"
                        : $"a number from {option.Minimum} to {option.Maximum}");
            case CliOptionKind.Duration:
                return TryParseDuration(value, out _) ? value : throw Refused(option, value, command, DurationForms);
            case CliOptionKind.Time:
                return TryParseTime(value, out _) ? value : throw Refused(option, value, command, "a date such as 2026-01-31 or 2026-01-31T08:00:00Z");
            case CliOptionKind.Choice:
                return FindChoice(option, value) ?? throw Refused(option, value, command, option.ChoiceHint ?? Join(option.Choices), Closest(value, option.Choices));
            default:
                return value;
        }
    }

    private static CliUsageException Refused(CliOption option, string value, string command, string accepted, string? closest = null) => new(
        $"--{option.Name} accepts {accepted}, not '{value}'." + (closest == null ? string.Empty : $" Did you mean {closest}?"), command);

    private static string? FindChoice(CliOption option, string value) {
        string name = value.Trim();
        return Array.Find(option.Choices, choice => string.Equals(choice, name, StringComparison.OrdinalIgnoreCase)) ??
            (option.ChoiceType != null && Enum.TryParse(option.ChoiceType, name, ignoreCase: true, out object? parsed) &&
             Enum.IsDefined(option.ChoiceType, parsed) && option.Choices.Contains(parsed.ToString()) ? parsed.ToString() : null);
    }

    internal static TimeSpan ParseDuration(string value, string description) => TryParseDuration(value, out TimeSpan duration)
        ? duration
        : throw new CliUsageException($"{description} accepts {DurationForms}, not '{value}'.");

    /// <summary>
    /// Reads 30m, 1d12h, 01:30:00 and 1.12:00:00. The .NET parser reads 24:00:00 as 24 days, so hours above 23 are read here.
    /// </summary>
    internal static bool TryParseDuration(string value, out TimeSpan duration) {
        duration = default;
        string text = value.Trim();
        try {
            if (UnitDuration().Match(text) is { Success: true } units) {
                double seconds = 0;
                foreach ((string unit, int length) in new[] { ("w", 604800), ("d", 86400), ("h", 3600), ("m", 60), ("s", 1) }) {
                    if (units.Groups[unit] is { Success: true } part) { seconds += double.Parse(part.Value, CultureInfo.InvariantCulture) * length; }
                }
                duration = TimeSpan.FromSeconds(seconds);
                return true;
            }
            if (HourDuration().Match(text) is { Success: true } clock) {
                duration = TimeSpan.FromHours(int.Parse(clock.Groups["h"].Value, CultureInfo.InvariantCulture)) +
                    TimeSpan.Parse("00:" + clock.Groups["rest"].Value + (clock.Groups["seconds"].Success ? string.Empty : ":00"), CultureInfo.InvariantCulture);
                return true;
            }
            return TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out duration) && duration >= TimeSpan.Zero;
        } catch (OverflowException) {
            return false;
        }
    }

    internal static bool TryParseTime(string value, out DateTime time) =>
        DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out time);

    /// <summary>Returns the name that was probably meant, or null when none is close.</summary>
    internal static string? Closest(string value, IEnumerable<string> names) {
        string typed = value.Trim().ToLowerInvariant();
        if (typed.Length < 2) { return null; }
        string? best = null;
        int bestDistance = Math.Max(1, typed.Length / 3) + 1;
        foreach (string name in names) {
            int distance = Distance(typed, name.ToLowerInvariant());
            if (distance < bestDistance) { (best, bestDistance) = (name, distance); }
        }
        // The start of a name isn't a typing error, but as clear when only one name starts that way.
        if (best == null && typed.Length >= 3) {
            string[] started = names.Where(name => name.StartsWith(typed, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            if (started.Length == 1) { best = started[0]; }
        }
        return best;
    }

    /// <summary>Counts the typing errors between two words. Two swapped letters are one error.</summary>
    private static int Distance(string first, string second) {
        var steps = new int[first.Length + 1, second.Length + 1];
        for (int i = 0; i <= first.Length; i++) { steps[i, 0] = i; }
        for (int j = 0; j <= second.Length; j++) { steps[0, j] = j; }
        for (int i = 1; i <= first.Length; i++) {
            for (int j = 1; j <= second.Length; j++) {
                int change = steps[i - 1, j - 1] + (first[i - 1] == second[j - 1] ? 0 : 1);
                steps[i, j] = Math.Min(change, Math.Min(steps[i - 1, j], steps[i, j - 1]) + 1);
                if (i > 1 && j > 1 && first[i - 1] == second[j - 2] && first[i - 2] == second[j - 1]) {
                    steps[i, j] = Math.Min(steps[i, j], steps[i - 2, j - 2] + 1);
                }
            }
        }
        return steps[first.Length, second.Length];
    }

    /// <summary>Writes "A, B or C".</summary>
    internal static string Join(IReadOnlyList<string> names) => names.Count < 2
        ? string.Concat(names)
        : string.Join(", ", names.Take(names.Count - 1)) + " or " + names[^1];

    [GeneratedRegex(@"^(?=\d)((?<w>\d+(\.\d+)?)w)?((?<d>\d+(\.\d+)?)d)?((?<h>\d+(\.\d+)?)h)?((?<m>\d+(\.\d+)?)m)?((?<s>\d+(\.\d+)?)s)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UnitDuration();

    [GeneratedRegex(@"^(?<h>\d{1,6}):(?<rest>[0-5]?\d(?<seconds>:[0-5]?\d(\.\d{1,7})?)?)$", RegexOptions.CultureInvariant)]
    private static partial Regex HourDuration();
}
