using System.Text.Json;

namespace EventViewerX.Reporting.Scheduling;

/// <summary>How a parameter of Send-EmailMessage is passed on.</summary>
internal enum ScheduledReportMailSettingKind {
    Text,
    Switch,
    List,
    SecureText,
    Credential,
    Script
}

/// <summary>
/// One parameter for Send-EmailMessage. All of them are saved encrypted, because any of them can be a secret.
/// </summary>
internal sealed class ScheduledReportMailSetting {
    // The report fills these in, or needs them to know whether the email arrived.
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase) {
        "From", "To", "Cc", "Bcc", "Subject", "Sub", "HTML", "HtmlBody", "Body", "BodyAsHtml", "BAH", "Text", "TextBody", "Content", "Message", "EmailContent", "RenderResult",
        "Attachment", "Attachments", "PsPath", "InlineAttachment", "InlineAttachments", "Headers", "Suppress", "WhatIf", "Confirm",
        "ErrorAction", "ErrorVariable", "WarningAction", "WarningVariable", "InformationAction", "InformationVariable", "OutVariable", "OutBuffer", "PipelineVariable", "Verbose", "Debug"
    };

    public string Name { get; set; } = string.Empty;
    public ScheduledReportMailSettingKind Kind { get; set; }
    public string? Text { get; set; }
    public string? Secret { get; set; }
    public IReadOnlyList<string>? Items { get; set; }

    internal static string Write(IReadOnlyList<ScheduledReportMailSetting> settings) =>
        JsonSerializer.Serialize(settings.ToArray(), ScheduledReportJsonContext.Default.ScheduledReportMailSettingArray);

    internal static IReadOnlyList<ScheduledReportMailSetting> Read(string json) =>
        JsonSerializer.Deserialize(json, ScheduledReportJsonContext.Default.ScheduledReportMailSettingArray) ?? Array.Empty<ScheduledReportMailSetting>();

    internal static void Validate(IReadOnlyList<ScheduledReportMailSetting> settings) {
        if (settings.Count == 0) { throw new ArgumentException("Say how Mailozaurr should send the email, such as @{ Graph = $true; Credential = $credential }."); }
        foreach (ScheduledReportMailSetting setting in settings) {
            if (setting.Name.Length == 0 || !setting.Name.All(static item => item is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9')) {
                throw new ArgumentException("The settings for Mailozaurr have a name that isn't a parameter of Send-EmailMessage.");
            }
            if (Reserved.Contains(setting.Name)) {
                throw new ArgumentException($"{setting.Name} can't be one of the settings for Mailozaurr, because the report sets it. Use -MailTo, -MailFrom, -Title, -Intro, -Logo and -Attach.");
            }
            if (setting.Name.Equals("MgGraphRequest", StringComparison.OrdinalIgnoreCase)) {
                throw new ArgumentException("MgGraphRequest needs a person who is signed in with Connect-MgGraph. Use Graph with an app registration.");
            }
        }
        // A token is valid for about an hour, so the report would fail from the next day on.
        bool oauth = settings.Any(static item => item.Name.Equals("OAuth2", StringComparison.OrdinalIgnoreCase) || item.Name.Equals("oAuth", StringComparison.OrdinalIgnoreCase));
        if (settings.Any(item => item.Kind == ScheduledReportMailSettingKind.Credential && item.Name.Equals("Credential", StringComparison.OrdinalIgnoreCase) &&
                                 (oauth || item.Text == "Mailozaurr.GraphAccessToken"))) {
            throw new ArgumentException("This credential holds an access token, which expires before the next report. Write the command that gets it in braces, and each report gets a new one: Credential = { ConvertTo-GraphCertificateCredential ... }.");
        }
    }
}
