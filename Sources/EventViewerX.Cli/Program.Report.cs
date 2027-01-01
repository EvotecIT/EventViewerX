using System.Text;
using System.Text.Json;
using EventViewerX.Reporting;
using EventViewerX.Storage;

namespace EventViewerX.Cli;

internal static partial class Program {
    private static async Task<int> ReportAsync(CliArguments options, CancellationToken token) {
        ValidateQuerySource(options);
        ValidateOccurrenceOptions(options);
        ValidateQuerySummary(options);
        ValidateReportOutputs(options);
        string? mailProfileId = options.Get("mail-profile");
        EventNotificationMailDelivery? mailDelivery = mailProfileId == null
            ? null
            : EventNotificationMailDelivery.Create(options.Get("mail-profile-store"));
        if (mailDelivery != null) {
            await mailDelivery.ValidateAsync(mailProfileId!, options.GetMany("mail-to"), token).ConfigureAwait(false);
        }
        (EventReportPrivacyOptions? privacy, byte[]? key) = LoadReportPrivacy(options);
        try {
            EventReport report;
            string? queryJson = null;
            string? definitionJson = null;
            if (options.Get("store") is string storePath) {
                var store = new EventStore(storePath);
                EventStoreQuery query = CreateStoreQuery(options);
                report = options.Get("summary") is string summary
                    ? await store.CreateSummaryReportAsync(
                        query,
                        Enum.Parse<EventStoreSummaryPeriod>(summary),
                        options.Get("title"), token).ConfigureAwait(false)
                    : await store.ReadReportAsync(query, options.Get("title"), token).ConfigureAwait(false);
                if (privacy == null && options.Has("bundle")) { queryJson = JsonSerializer.Serialize(new { Store = Path.GetFullPath(storePath), Query = query }, JsonOptions); }
            } else {
                if (options.Get("context-store") != null) {
                    report = await QueryGroupPolicyReportAsync(options, token).ConfigureAwait(false);
                } else {
                    EventReportRequest request = CreateRequest(options);
                    if (privacy == null && options.Has("bundle")) {
                        queryJson = JsonSerializer.Serialize(new { request.Types, request.LogName, request.LogNames, request.ProviderNames, request.Levels, request.Paths,
                            request.ReadMode, request.RemoteMessageText, Language = request.MessageCulture?.Name, request.Predicate, request.EventIds, request.RecordIds, request.MachineNames,
                            request.Collectors, request.CollectorLogName, request.StartTime, request.EndTime,
                            request.TimePeriod, request.MaxEvents, request.MaxCandidates, request.Oldest }, JsonOptions);
                        definitionJson = request.Definition == null ? null : JsonSerializer.Serialize(request.Definition, JsonOptions);
                    }
                    report = await EventReportEngine.QueryAsync(request, token).ConfigureAwait(false);
                }
                if (options.Get("csv") is string file) {
                    // Both of these turn the sections into one, which is checked again below.
                    bool single = privacy != null || options.GetEnum("duplicates", EventDuplicateMode.None) != EventDuplicateMode.None;
                    EventReportCsvRenderer.ValidatePath(file, single ? 1 : report.Sections.Count);
                }
                await WriteStoreIfRequestedAsync(report, options, token).ConfigureAwait(false);
            }
            report = ApplyOccurrenceGrouping(report, options);
            if (privacy != null) { report = EventReportPrivacy.Apply(report, privacy, key, token); }
            token.ThrowIfCancellationRequested();
            EventEmailPackage? emailPackage = null;
            // Nothing is written when one of the files can't be.
            if (options.Get("csv") is string csvPath) { EventReportCsvRenderer.ValidatePath(csvPath, report.Sections.Count); }
            if (options.Get("html") is string html) {
                Console.WriteLine(EventReportHtmlRenderer.Save(report, html));
            }
            if (options.Get("excel") is string excel) {
                Console.WriteLine(EventReportExcelRenderer.Save(report, excel));
            }
            if (options.Get("csv") is string csv) {
                Console.WriteLine(EventReportCsvRenderer.Save(report, csv));
            }
            if (options.Get("email-html") is string emailHtml) {
                emailPackage = await EventReportEmailRenderer.RenderAsync(report, options.GetInt("email-problems", 3)).ConfigureAwait(false);
                string fullPath = Path.GetFullPath(emailHtml);
                Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
                await File.WriteAllTextAsync(fullPath, emailPackage.Html, new UTF8Encoding(false)).ConfigureAwait(false);
                await File.WriteAllTextAsync(Path.ChangeExtension(fullPath, ".txt"), emailPackage.PlainText, new UTF8Encoding(false)).ConfigureAwait(false);
                Console.WriteLine(fullPath);
            }
            if (mailProfileId != null) {
                emailPackage ??= await EventReportEmailRenderer.RenderAsync(report, options.GetInt("email-problems", 3)).ConfigureAwait(false);
                bool dryRun = options.Has("mail-dry-run");
                Mailozaurr.SendResult result = await mailDelivery!.SendAsync(
                    mailProfileId, emailPackage, options.GetMany("mail-to"), dryRun, token).ConfigureAwait(false);
                Console.WriteLine(JsonSerializer.Serialize(new {
                    Delivered = result.Succeeded && !result.Queued,
                    DryRun = dryRun,
                    result.ProfileId,
                    result.ProfileKind,
                    result.ProviderMessageId,
                    result.Message
                }, JsonOptions));
            }
            if (options.Get("bundle") is string bundle) {
                SaveEvidenceBundle(report, bundle, options, queryJson, definitionJson, privacy, token);
                Console.WriteLine(Path.GetFullPath(bundle));
            }
            return CompleteQuery(EventReportSummary.Create(report), options, token);
        } finally {
            if (key != null) { System.Security.Cryptography.CryptographicOperations.ZeroMemory(key); }
        }
    }

}
