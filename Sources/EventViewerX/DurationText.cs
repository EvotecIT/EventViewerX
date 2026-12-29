using System.Globalization;
using System.Text.RegularExpressions;

namespace EventViewerX;

/// <summary>Reads a length of time the way people write it, for the module and the command line.</summary>
internal static class DurationText {
    internal const string Forms = "a time such as 30m, 24h, 7d, 1.12:00:00 (days.hours:minutes:seconds) or 01:30:00";

    private static readonly Regex Units = new(
        @"^(?=\d)((?<w>\d+(\.\d+)?)w)?((?<d>\d+(\.\d+)?)d)?((?<h>\d+(\.\d+)?)h)?((?<m>\d+(\.\d+)?)m)?((?<s>\d+(\.\d+)?)s)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Hours = new(
        @"^(?<h>\d{1,6}):(?<rest>[0-5]?\d(?<seconds>:[0-5]?\d(\.\d{1,7})?)?)$", RegexOptions.CultureInvariant);

    /// <summary>
    /// Reads 30m, 1d12h, 01:30:00 and 1.12:00:00. The .NET parser reads 24:00:00 as 24 days, so hours above 23 are read here.
    /// </summary>
    internal static bool TryParse(string value, out TimeSpan duration) {
        duration = default;
        string text = value.Trim();
        try {
            if (Units.Match(text) is { Success: true } units) {
                double seconds = 0;
                foreach ((string unit, int length) in new[] { ("w", 604800), ("d", 86400), ("h", 3600), ("m", 60), ("s", 1) }) {
                    if (units.Groups[unit] is { Success: true } part) { seconds += double.Parse(part.Value, CultureInfo.InvariantCulture) * length; }
                }
                duration = TimeSpan.FromSeconds(seconds);
                return true;
            }
            if (Hours.Match(text) is { Success: true } clock) {
                duration = TimeSpan.FromHours(int.Parse(clock.Groups["h"].Value, CultureInfo.InvariantCulture)) +
                    TimeSpan.Parse("00:" + clock.Groups["rest"].Value + (clock.Groups["seconds"].Success ? string.Empty : ":00"), CultureInfo.InvariantCulture);
                return true;
            }
            return TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out duration) && duration >= TimeSpan.Zero;
        } catch (OverflowException) {
            return false;
        }
    }
}
