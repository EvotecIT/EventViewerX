using System.Diagnostics;
using System.Text.Json;
using HtmlForgeX.Email;

namespace EventViewerX.Reporting.Scheduling;

/// <summary>
/// Sends the email of a scheduled report with Send-EmailMessage of the PowerShell module Mailozaurr, which knows Microsoft
/// Graph, Gmail, SendGrid and others. It runs in a process of its own, so EventViewerX doesn't need the module and the
/// two never load different versions of the same file.
/// </summary>
internal static class ScheduledReportMailozaurr {
    internal const string ModuleName = "Mailozaurr";
    private const string AnswerStart = "EVX-ANSWER:";
    private static readonly Version MinimumVersion = new(4, 0);
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

    // The settings and passwords come through the input, because other programs can see a command line.
    // Windows can log every value that a command gets, so passwords go only through .NET methods and never to a command.
    // The input starts after a colon, because .NET Framework can put a byte order mark before it.
    // A double quote would end the command.
    private const string Script = @"
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'; $WarningPreference = 'SilentlyContinue'
$answer = @{ sent = $false; temporary = $false; error = ''; refused = @() }
try {
  Add-Type -AssemblyName System.Web.Extensions
  $json = New-Object Web.Script.Serialization.JavaScriptSerializer
  $json.MaxJsonLength = [int]::MaxValue
  $text = [Console]::In.ReadToEnd()
  $job = $json.DeserializeObject([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($text.Substring($text.IndexOf(':') + 1))))
  Import-Module -Name $job.module
  $settings = @{}
  foreach ($item in $job.parameters) {
    if ($item.kind -eq 'Switch') { $settings[$item.name] = $item.text -eq 'True' }
    elseif ($item.kind -eq 'List') { $settings[$item.name] = [string[]] $item.items }
    elseif ($item.kind -eq 'SecureText') { $settings[$item.name] = [Net.NetworkCredential]::new('', $item.secret).SecurePassword }
    elseif ($item.kind -eq 'Credential') { $settings[$item.name] = [pscredential]::new($item.text, [Net.NetworkCredential]::new('', $item.secret).SecurePassword) }
    elseif ($item.kind -eq 'Script') { $settings[$item.name] = & ([scriptblock]::Create($item.text)) }
    else { $settings[$item.name] = $item.text }
  }
  $content = [pscustomobject] @{ InlineResources = @(); Subject = $job.subject; Html = $job.html; PlainText = $job.text; Headers = @{ 'Auto-Submitted' = 'auto-generated' } }
  $content.InlineResources = @(foreach ($image in $job.images) { [pscustomobject] @{ ContentId = $image.contentId; FileName = $image.fileName; MimeType = $image.mimeType; Data = [Convert]::FromBase64String($image.data) } })
  if ($job.attachments) { $settings.Attachment = [string[]] $job.attachments }
  $results = @(Send-EmailMessage @settings -From $job.from -To ([string[]] $job.to) -Content $content -Confirm:$false | Where-Object { $_.PSObject.Properties['Status'] })
  $failed = @($results | Where-Object { -not $_.Status })
  $answer.sent = $results.Count -gt 0 -and $failed.Count -eq 0
  $answer.temporary = @($results | Where-Object { $_.IsTransient }).Count -gt 0
  $answer.refused = @($results | ForEach-Object { $_.RejectedRecipients } | Where-Object { $_ } | Select-Object -Unique)
  $answer.error = [string] (@($results | ForEach-Object { $_.Error } | Where-Object { $_ }) -join ' ')
} catch { $answer.error = $_.Exception.Message }
[Console]::Out.WriteLine('EVX-ANSWER:' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes(($answer | ConvertTo-Json -Compress))))";

    /// <summary>Returns the folder of the newest version that is installed for the whole computer.</summary>
    internal static string FindModule() {
        string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        return FindModule(new[] { Path.Combine(programs, @"WindowsPowerShell\Modules"), Path.Combine(programs, @"PowerShell\Modules") });
    }

    internal static string FindModule(IEnumerable<string> roots) =>
        roots.Select(static root => Path.Combine(root, ModuleName)).Where(Directory.Exists).SelectMany(Directory.GetDirectories)
            .Select(static folder => (Folder: folder, Version: Version.TryParse(Path.GetFileName(folder), out Version? version) ? version : null))
            .Where(static item => item.Version >= MinimumVersion && File.Exists(Path.Combine(item.Folder, ModuleName + ".psd1")))
            .OrderByDescending(static item => item.Version).Select(static item => item.Folder).FirstOrDefault()
        ?? throw new FileNotFoundException(
            $"{ModuleName} {MinimumVersion} or later isn't installed for the whole computer, and the account of the report can't use the modules of a person. " +
            $"Run PowerShell as administrator and install it with 'Install-Module {ModuleName} -Scope AllUsers'.");

    /// <summary>Sends the email and returns the addresses that were refused while others were accepted.</summary>
    internal static async Task<IReadOnlyList<ScheduledReportRefusal>> SendAsync(string moduleFolder, ScheduledReportMailDelivery mail, IReadOnlyList<string> recipients,
        string settings, EventEmailPackage content, IEnumerable<string> attachments, CancellationToken cancellationToken) {
        var job = new MailozaurrJob {
            Module = Path.Combine(moduleFolder, ModuleName + ".psd1"),
            Parameters = ScheduledReportMailSetting.Read(settings),
            From = mail.From,
            To = recipients,
            Subject = new string(content.Subject.Select(static item => char.IsControl(item) ? ' ' : item).ToArray()),
            Html = content.Html ?? string.Empty,
            Text = content.PlainText ?? string.Empty,
            Images = content.InlineResources.Select(static image => new MailozaurrImage {
                ContentId = image.ContentId, FileName = image.FileName ?? image.ContentId, MimeType = image.MimeType, Data = Convert.ToBase64String(image.Data)
            }).ToArray(),
            Attachments = attachments.ToArray()
        };
        string output = await RunAsync(Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(job, ScheduledReportJsonContext.Default.MailozaurrJob)), cancellationToken).ConfigureAwait(false);
        string? line = output.Split('\r', '\n').LastOrDefault(static item => item.StartsWith(AnswerStart, StringComparison.Ordinal));
        MailozaurrAnswer? answer = line == null ? null : JsonSerializer.Deserialize(Convert.FromBase64String(line.Substring(AnswerStart.Length)), ScheduledReportJsonContext.Default.MailozaurrAnswer);
        if (answer == null) { throw new ScheduledReportException($"The email wasn't sent. {ModuleName} ended without an answer."); }
        ScheduledReportRefusal[] refused = recipients.Where(address => answer.Refused.Contains(address, StringComparer.OrdinalIgnoreCase))
            .Select(address => new ScheduledReportRefusal(address, Explain(answer), answer.Temporary)).ToArray();
        // Servers that are tried in turn send the email to nobody when they refuse one address.
        if (answer.Sent && refused.Length < recipients.Count) { return refused; }
        string nobody = refused.Length > 0 && refused.Length < recipients.Count
            ? $"The mail server refused {string.Join(", ", refused.Select(static item => item.Address))}, so nobody got it. " : string.Empty;
        throw new ScheduledReportException($"{ModuleName} didn't send the email. " + nobody + Explain(answer)) { Refused = refused };
    }

    private static string Explain(MailozaurrAnswer answer) => string.IsNullOrWhiteSpace(answer.Error) ? "It gave no reason." : answer.Error!.Trim();

    private static async Task<string> RunAsync(string input, CancellationToken cancellationToken) {
        cancellationToken.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            $"-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -Command \"{Script.Replace("\r", string.Empty)}\"") {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        // PowerShell 7 puts its own modules first, and Windows PowerShell can't load them.
        start.Environment.Remove("PSModulePath");
        using var process = new Process { StartInfo = start };
        process.Start();
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        using (timeout.Token.Register(() => { try { process.Kill(); } catch (InvalidOperationException) { } })) {
            try {
                await process.StandardInput.WriteAsync(":" + input).ConfigureAwait(false);
                process.StandardInput.Close();
            } catch (IOException) {
                // The process ended early, and its output says why.
            }
            string text = await output.ConfigureAwait(false);
            string problem = await errors.ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (timeout.IsCancellationRequested) { throw new ScheduledReportException($"{ModuleName} didn't finish within {Timeout.TotalMinutes:0} minutes, so it isn't known whether the email was sent."); }
            return text.Contains(AnswerStart) ? text : throw new ScheduledReportException($"{ModuleName} couldn't be started. {problem.Trim()}");
        }
    }
}

/// <summary>An address that got no email.</summary>
internal sealed class ScheduledReportRefusal {
    internal ScheduledReportRefusal(string address, string message, bool isTemporary) {
        Address = address;
        Message = message;
        IsTemporary = isTemporary;
    }

    internal string Address { get; }
    internal string Message { get; }

    /// <summary>Whether the server may accept the address later, for example when the mailbox is busy or the sender is new to it.</summary>
    internal bool IsTemporary { get; }
}

/// <summary>What one run of Mailozaurr gets.</summary>
internal sealed class MailozaurrJob {
    public string Module { get; set; } = string.Empty;
    public IReadOnlyList<ScheduledReportMailSetting> Parameters { get; set; } = Array.Empty<ScheduledReportMailSetting>();
    public string From { get; set; } = string.Empty;
    public IReadOnlyList<string> To { get; set; } = Array.Empty<string>();
    public string Subject { get; set; } = string.Empty;
    public string Html { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public IReadOnlyList<MailozaurrImage> Images { get; set; } = Array.Empty<MailozaurrImage>();
    public IReadOnlyList<string> Attachments { get; set; } = Array.Empty<string>();
}

/// <summary>An image that the email shows.</summary>
internal sealed class MailozaurrImage {
    public string ContentId { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string MimeType { get; set; } = string.Empty;
    public string Data { get; set; } = string.Empty;
}

/// <summary>What Mailozaurr answered.</summary>
internal sealed class MailozaurrAnswer {
    public bool Sent { get; set; }
    public bool Temporary { get; set; }
    public string? Error { get; set; }
    public IReadOnlyList<string> Refused { get; set; } = Array.Empty<string>();
}
