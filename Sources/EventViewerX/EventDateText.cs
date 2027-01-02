using System.Text.RegularExpressions;

namespace EventViewerX;

/// <summary>Checks dates that a person wrote into a command, a condition or an event definition.</summary>
internal static class EventDateText {
    // Without a year in front, two numbers can be a day and a month or a month and a day.
    private static readonly Regex UnclearDay = new(
        @"(?<![\d:.+/-]|\d{4}[\s/.-]+)\d{1,2}(\s*[/.,-]\s*|\s+)\d{1,2}(?![\d:])", RegexOptions.CultureInvariant);

    /// <summary>05/06/2026 is a day in May or in June, depending on the reader. A script has to mean the same day on every computer.</summary>
    internal static bool HasUnclearDay(string value) => UnclearDay.IsMatch(value);

    /// <summary>Says which dates an option or a field accepts.</summary>
    internal static string Describe(string subject, string value) =>
        $"{subject} accepts a date such as 2026-01-31 or 2026-01-31T08:00:00Z, not '{value}'.";
}
