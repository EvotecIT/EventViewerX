using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Net.Sockets;
using System.Security.Authentication;
using HtmlForgeX.Email;

namespace EventViewerX.Reporting.Scheduling;

/// <summary>Sends the email of a scheduled report with what Windows has, so that nothing else has to be installed.</summary>
internal static class ScheduledReportMailer {
    internal const string OtherServers = "For Microsoft 365 with modern authentication or another way to send, use -Mailozaurr.";
    internal const long MaximumAttachmentBytes = 10 * 1024 * 1024;
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(3);

    /// <summary>Sends the email and returns the addresses that the server refused while it accepted others.</summary>
    internal static async Task<IReadOnlyList<ScheduledReportRefusal>> SendAsync(
        ScheduledReportMailDelivery mail, IReadOnlyList<string> recipients, string? password, EventEmailPackage content, IEnumerable<string> attachments, CancellationToken cancellationToken) {
        if (password != null && !mail.Tls) { throw new InvalidOperationException("A password is never sent without encryption."); }
        // A send that hasn't started can't be cancelled below.
        cancellationToken.ThrowIfCancellationRequested();
        using MailMessage message = CreateMessage(mail, recipients, content, attachments);
        using var client = new SmtpClient(mail.Server, mail.Port) { DeliveryMethod = SmtpDeliveryMethod.Network, EnableSsl = mail.Tls, UseDefaultCredentials = false };
        if (password != null) { client.Credentials = new NetworkCredential(mail.UserName, password); }
#if NETFRAMEWORK
        // Windows PowerShell can be set to old protocols that mail servers no longer accept.
        SecurityProtocolType protocols = ServicePointManager.SecurityProtocol;
        if (protocols != SecurityProtocolType.SystemDefault) { ServicePointManager.SecurityProtocol = protocols | SecurityProtocolType.Tls12; }
#endif
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        try {
            using (timeout.Token.Register(client.SendAsyncCancel)) {
                await client.SendMailAsync(message).ConfigureAwait(false);
            }
            return Array.Empty<ScheduledReportRefusal>();
        } catch (SmtpFailedRecipientsException exception) when (exception.InnerExceptions.Length < recipients.Count) {
            return exception.InnerExceptions.Select(ToRefusal).ToArray();
        } catch (SmtpFailedRecipientException exception) when (exception is not SmtpFailedRecipientsException && recipients.Count > 1) {
            return new[] { ToRefusal(exception) };
        } catch (Exception) when (cancellationToken.IsCancellationRequested) {
            throw new OperationCanceledException(cancellationToken);
        } catch (Exception exception) when (exception is SmtpException or OperationCanceledException or AuthenticationException or IOException) {
            throw new ScheduledReportException("The email wasn't sent. " + Explain(mail, exception), exception) {
                Refused = exception is SmtpFailedRecipientException refused ? new[] { ToRefusal(refused) } : Array.Empty<ScheduledReportRefusal>()
            };
#if NETFRAMEWORK
        } finally {
            ServicePointManager.SecurityProtocol = protocols;
#endif
        }
    }

    private static ScheduledReportRefusal ToRefusal(SmtpFailedRecipientException refused) =>
        new(GetAddress(refused), refused.Message, isTemporary: (int)refused.StatusCode is >= 400 and < 500);

    private static string GetAddress(SmtpFailedRecipientException refused) => refused.FailedRecipient?.Trim('<', '>') ?? string.Empty;

    private static MailMessage CreateMessage(ScheduledReportMailDelivery mail, IEnumerable<string> recipients, EventEmailPackage content, IEnumerable<string> attachments) {
        var message = new MailMessage {
            From = new MailAddress(mail.From),
            // A line break would end the subject and start another header.
            Subject = new string(content.Subject.Select(static item => char.IsControl(item) ? ' ' : item).ToArray()),
            SubjectEncoding = Encoding.UTF8
        };
        try {
            foreach (string address in recipients) { message.To.Add(new MailAddress(address)); }
            message.Headers.Add("Auto-Submitted", "auto-generated");
            // Mail programs show the last alternative that they understand.
            message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(content.PlainText, Encoding.UTF8, MediaTypeNames.Text.Plain));
            AlternateView html = AlternateView.CreateAlternateViewFromString(content.Html, Encoding.UTF8, MediaTypeNames.Text.Html);
            message.AlternateViews.Add(html);
            foreach (InlineResource resource in content.InlineResources) {
                var image = new LinkedResource(new MemoryStream(resource.Data), resource.MimeType) { ContentId = resource.ContentId, TransferEncoding = TransferEncoding.Base64 };
                image.ContentType.Name = resource.FileName;
                html.LinkedResources.Add(image);
            }
            foreach (string path in attachments) {
                var file = new System.Net.Mail.Attachment(path, path.EndsWith(".html", StringComparison.OrdinalIgnoreCase)
                    ? MediaTypeNames.Text.Html
                    : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
                file.ContentDisposition!.FileName = Path.GetFileName(path);
                message.Attachments.Add(file);
            }
            return message;
        } catch {
            message.Dispose();
            throw;
        }
    }

    private static string Explain(ScheduledReportMailDelivery mail, Exception exception) {
        string server = $"{mail.Server} (port {mail.Port})";
        if (exception is OperationCanceledException) { return $"{server} didn't answer in time. Check the name, the port and the firewall."; }
        for (Exception? inner = exception; inner != null; inner = inner.InnerException) {
            if (inner is AuthenticationException) {
                return $"The certificate of {server} isn't trusted by this computer, or it is for another name. Use the name in the certificate for -SmtpServer, or trust the authority that issued it. {inner.Message}";
            }
            if (inner is SocketException) {
                return $"{server} can't be reached. Check the name, the port and the firewall. {inner.Message}";
            }
        }
        if (exception is SmtpFailedRecipientException recipient) {
            return $"{server} refused {GetAddress(recipient)}: {recipient.Message} Check the address, and that the server accepts email from this computer.";
        }
        if (exception is SmtpException { StatusCode: SmtpStatusCode.GeneralFailure, InnerException: null } && mail.Tls) {
            return $"{server} doesn't offer encryption (STARTTLS). Use another port, such as 587, or register the report with -NoTls{(mail.UserName == null ? string.Empty : " and without -MailCredential")} to send it unencrypted.";
        }
        if (exception is SmtpException { StatusCode: SmtpStatusCode.MustIssueStartTlsFirst or (SmtpStatusCode)535 or (SmtpStatusCode)534 } refused) {
            return mail.UserName == null
                ? $"{server} wants a user name and a password. Register the report again with -MailCredential. {refused.Message}"
                : $"{server} refused the user name or the password. Register the report again with -MailCredential. {OtherServers} {refused.Message}";
        }
        return $"{server} refused it: {exception.Message}" + (exception.InnerException == null ? string.Empty : " " + exception.InnerException.Message);
    }
}

/// <summary>A problem that is already explained to the administrator.</summary>
internal sealed class ScheduledReportException : Exception {
    internal ScheduledReportException(string message, Exception? innerException = null) : base(message, innerException) { }

    /// <summary>The addresses that were refused, when that is the reason.</summary>
    internal IReadOnlyList<ScheduledReportRefusal> Refused { get; set; } = Array.Empty<ScheduledReportRefusal>();
}
