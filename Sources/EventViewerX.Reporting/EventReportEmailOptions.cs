namespace EventViewerX.Reporting;

/// <summary>What an email about a report shows beside the summary. Without any of it, the email holds only the summary.</summary>
public sealed class EventReportEmailOptions {
    /// <summary>How many problems to explain. The next ones are listed by title.</summary>
    public int MaximumProblems { get; set; } = 3;

    /// <summary>Text above the summary, such as whom to ask about the report. It is shown as text, not as HTML.</summary>
    public string? Intro { get; set; }

    /// <summary>PNG, JPG or GIF image shown at the top. It travels inside the email.</summary>
    public byte[]? Logo { get; set; }

    /// <summary>Web address of the full report, for the button <c>Open the full report</c>. It has to start with http or https.</summary>
    public Uri? ReportUrl { get; set; }

    /// <summary>Names of the files that are attached to the email, which it then mentions.</summary>
    public IReadOnlyList<string> Attachments { get; set; } = Array.Empty<string>();

    /// <summary>What the reader has to know about this report, such as events that were overwritten before they could be read.</summary>
    public IReadOnlyList<string> Notes { get; set; } = Array.Empty<string>();

    /// <summary>What the subject and the summary say when the report has no events, instead of <c>No matching events were found</c>.</summary>
    public string? NoEventsText { get; set; }
}
