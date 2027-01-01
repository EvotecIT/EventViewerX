using System.Net.Mail;
using System.Text.RegularExpressions;

namespace EventViewerX.Reporting.Scheduling;

/// <summary>Refuses a setup that can't work or that isn't safe, before anything is written.</summary>
internal static class ScheduledReportPlanValidator {
    private const int MaximumNameLength = 64;
    private static readonly Regex NamePattern = new(@"\A[A-Za-z0-9](?:[A-Za-z0-9 _.\-]*[A-Za-z0-9_\-])?\z", RegexOptions.CultureInvariant);
    private static readonly Regex DevicePattern = new(@"\A(?:CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(?:[ .].*)?\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex AccountPattern = new(@"\A[^\\/""\[\]:;|=,+*?<>@\p{Cc}]+\\[^\\/""\[\]:;|=,+*?<>@\p{Cc}]+\$\z", RegexOptions.CultureInvariant);

    /// <summary>The name becomes part of paths, of a task name and of a command line, so only harmless characters are allowed.</summary>
    internal static string RequireName(string? name) {
        if (name == null || name.Length > MaximumNameLength || !NamePattern.IsMatch(name) || name.Contains("..") || DevicePattern.IsMatch(name)) {
            throw new ArgumentException($"'{Printable(name)}' can't be the name of a report. Use up to {MaximumNameLength} letters, digits, spaces and - _ . and start with a letter or digit. Names that Windows reserves, such as CON, are not allowed.");
        }
        return name;
    }

    internal static void Validate(ScheduledReportPlan plan, bool hasPassword) {
        RequireName(plan.Name);
        if (plan.Version != ScheduledReportPlan.CurrentVersion) {
            throw new InvalidDataException($"The setup of report '{plan.Name}' has format {plan.Version}, and this version of EventViewerX knows only {ScheduledReportPlan.CurrentVersion}. Update EventViewerX.");
        }
        RequireOneLine(plan.Title, "The title");
        ValidateSections(plan.Sections);
        ValidateSource(plan.Source);
        ValidateTrigger(plan.Trigger);
        if (plan.RunAs != null && !AccountPattern.IsMatch(plan.RunAs)) {
            throw new ArgumentException($"'{Printable(plan.RunAs)}' isn't the name of a group managed service account. Write it as CONTOSO\\evx$, with the $ at the end.");
        }
        ScheduledReportDeliveries deliveries = plan.Deliveries ?? throw new ArgumentException("The setup has no deliveries.");
        if (deliveries.Folder == null && deliveries.Mail == null) {
            throw new ArgumentException("Say where the report should go: to an email address, to a folder, or both.");
        }
        if (deliveries.Folder != null) { ValidateFolder(deliveries.Folder); }
        if (deliveries.Mail != null) { ValidateMail(deliveries.Mail, hasPassword); }
    }

    private static void ValidateSections(IReadOnlyList<ScheduledReportSection> sections) {
        if (sections == null || sections.Count == 0 || sections.Any(static section => section == null || section.Preset.HasValue == section.Types is { Count: > 0 })) {
            throw new ArgumentException("Say what the report should show: event types or a preset.");
        }
        // This refuses event types that don't exist and those that Windows never writes.
        EventTypeCatalog.GetSources(sections.SelectMany(static section => section.GetTypes()));
    }

    private static void ValidateSource(ScheduledReportSource source) {
        if (source == null || !Enum.IsDefined(typeof(ScheduledReportSourceKind), source.Kind)) { throw new ArgumentException("The setup doesn't say which computers to read."); }
        bool named = source.Kind is ScheduledReportSourceKind.Computers or ScheduledReportSourceKind.Collectors;
        if (named != source.Computers is { Count: > 0 }) {
            throw new ArgumentException(named ? "Name at least one computer." : "Computers can be named only for the sources Computers and Collectors.");
        }
        foreach (string computer in source.Computers ?? Array.Empty<string>()) {
            if (Uri.CheckHostName(computer) == UriHostNameType.Unknown) { throw new ArgumentException($"'{Printable(computer)}' isn't the name of a computer."); }
        }
    }

    private static void ValidateTrigger(ScheduledReportTrigger trigger) {
        if (trigger == null || trigger.At < TimeSpan.Zero || trigger.At >= TimeSpan.FromDays(1)) { throw new ArgumentException("The time of the report has to be between 00:00 and 23:59."); }
        if (trigger.Days == null || trigger.Days.Any(static day => !Enum.IsDefined(typeof(DayOfWeek), day)) || trigger.Days.Distinct().Count() != trigger.Days.Count) {
            throw new ArgumentException("Name each day of the week once.");
        }
    }

    private static void ValidateFolder(ScheduledReportFolderDelivery folder) {
        string path = folder.Path ?? string.Empty;
        string root = path.Length == 0 || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0 ? string.Empty : Path.GetPathRoot(path) ?? string.Empty;
        bool isShare = root.StartsWith(@"\\", StringComparison.Ordinal) && !root.StartsWith(@"\\?", StringComparison.Ordinal) && !root.StartsWith(@"\\.", StringComparison.Ordinal);
        bool isDrive = root.Length == 3 && root[1] == ':' && root[2] is '\\' or '/';
        if (!isShare && !isDrive) {
            throw new ArgumentException($"'{Printable(path)}' isn't the full path of a folder. Write it as D:\\Reports or \\\\server\\share\\Reports. Drive letters of network drives don't exist for the account that creates the report.");
        }
        ValidateFormats(folder.Formats, "save");
        if (folder.Formats.Count == 0) { throw new ArgumentException("Choose at least one format to save: Html or Excel."); }
        if (folder.KeepDays < 0) { throw new ArgumentException("The number of days to keep reports can't be negative. 0 keeps them all."); }
        if (folder.Url != null) {
            if (!Uri.TryCreate(folder.Url, UriKind.Absolute, out Uri? url) || url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps ||
                url.Query.Length > 0 || url.Fragment.Length > 0 || url.UserInfo.Length > 0) {
                throw new ArgumentException($"'{Printable(folder.Url)}' isn't the web address of a folder. Write it as https://reports.contoso.com/events.");
            }
            if (!folder.Formats.Contains(ScheduledReportFormat.Html)) { throw new ArgumentException("The button in the email opens the HTML report, so Html has to be one of the saved formats."); }
        }
    }

    private static void ValidateMail(ScheduledReportMailDelivery mail, bool hasPassword) {
        if (mail.To == null || mail.To.Count == 0) { throw new ArgumentException("Name at least one address that gets the email."); }
        foreach (string address in mail.To) { RequireAddress(address); }
        RequireAddress(mail.From);
        ValidateFormats(mail.Attach, "attach");
        if (mail.Mailozaurr != null) {
            if (!string.IsNullOrEmpty(mail.Server) || mail.UserName != null) { throw new ArgumentException("Use either a mail server or Mailozaurr. The settings for Mailozaurr can name a server, a port and a credential."); }
            if (!hasPassword) { throw new ArgumentException("The settings for Mailozaurr are missing."); }
            return;
        }
        if (Uri.CheckHostName(mail.Server ?? string.Empty) == UriHostNameType.Unknown) { throw new ArgumentException($"'{Printable(mail.Server)}' isn't the name of a mail server."); }
        if (mail.Port is < 1 or > 65535) { throw new ArgumentException("The port of the mail server has to be between 1 and 65535."); }
        if (mail.Port == 465) { throw new ArgumentException("Port 465 isn't supported, because it expects TLS from the first byte. Use port 587 or 25 of the same server. " + ScheduledReportMailer.OtherServers); }
        if (hasPassword != !string.IsNullOrEmpty(mail.UserName)) { throw new ArgumentException("The mail server needs a user name and a password, or neither."); }
        if (hasPassword && !mail.Tls) { throw new ArgumentException("A password is never sent without encryption. Leave out -NoTls, or the credential."); }
    }

    private static void ValidateFormats(IReadOnlyList<ScheduledReportFormat> formats, string verb) {
        if (formats == null || formats.Any(static format => !Enum.IsDefined(typeof(ScheduledReportFormat), format)) || formats.Distinct().Count() != formats.Count) {
            throw new ArgumentException($"Choose each format to {verb} once: Html, Excel or both.");
        }
    }

    private static void RequireAddress(string? address) {
        // MailAddress also takes "Name <address>", which would let a display name into the headers.
        if (!string.IsNullOrWhiteSpace(address) && address!.IndexOfAny(new[] { ',', ';', '<', '>', '"', '\r', '\n', ' ' }) < 0) {
            try {
                if (new MailAddress(address).Address == address) { return; }
            } catch (FormatException) {
            }
        }
        throw new ArgumentException($"'{Printable(address)}' isn't an email address. Write several as 'one@contoso.com', 'two@contoso.com'.");
    }

    private static void RequireOneLine(string? text, string what) {
        if (text != null && text.Any(char.IsControl)) { throw new ArgumentException(what + " has to be a single line."); }
    }

    /// <summary>Keeps line breaks and escape sequences of a refused value out of the console.</summary>
    private static string Printable(string? value) => new((value ?? string.Empty).Select(static item => char.IsControl(item) ? '?' : item).Take(100).ToArray());
}
