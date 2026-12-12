using System.Globalization;
using HtmlForgeX;
using static EventViewerX.Reporting.EventReportWording;

namespace EventViewerX.Reporting;

/// <summary>Renders an endpoint investigation as one HTML file: findings with their next checks, then the evidence behind them.</summary>
public static class EventEndpointHtmlRenderer {
    private const string EvidenceView = "evx-evidence";

    /// <summary>Renders searchable conclusions, next checks, and evidence coordinates. Raw messages and identity fields require explicit inclusion.</summary>
    /// <remarks>Even without raw evidence, the report can contain application identifiers. Treat captured sessions and diagnostic exports as sensitive.</remarks>
    public static string Render(EventEndpointAnalysis analysis, bool includeSensitiveEvidence = false) =>
        Build(analysis, includeSensitiveEvidence).ToHtml();

    internal static ReportPackage Build(EventEndpointAnalysis analysis, bool includeSensitiveEvidence) {
        if (analysis == null) {
            throw new ArgumentNullException(nameof(analysis));
        }
        var package = new ReportPackage("Endpoint investigation") {
            Subtitle = "Based on captured files; nothing was read from or changed on the device",
            Navigation = NavigationLayout.Sidebar,
            Theme = new Theme { Mode = ThemeMode.Auto },
            Delivery = ReportDelivery.SingleFile,
            ShowProvenance = false
        };
        package.Brand.Name = "EventViewerX";
        package.Page("findings", "Findings", page => {
            page.Icon = Icons.AlertTriangle;
            RenderFindings(page, analysis);
        });
        package.Page("evidence", "Evidence", page => {
            page.Icon = Icons.List;
            page.PrintOrientation = PrintOrientation.Landscape;
            RenderEvidence(page, analysis, includeSensitiveEvidence);
        });
        return package;
    }

    private static void RenderFindings(AppPage page, EventEndpointAnalysis analysis) {
        page.Summary = (analysis.Findings.Length == 0 ? "Nothing was found in the captured files. " : Plural(analysis.Findings.Length, "finding") + " in the captured files. ")
            + (analysis.InputComplete
                ? "Every captured file could be read. That says nothing about what wasn't captured."
                : "Some of them couldn't be read completely, so something may be missing.");
        page.KpiStrip(kpis => {
            kpis.Kpi("Findings", Number(analysis.Findings.Length), static kpi => kpi.Lead = true);
            kpis.Kpi("Application attempts", Number(analysis.Applications.Length));
            kpis.Kpi("Log records", Number(analysis.Records.Length), static kpi => kpi.Target = "#evidence");
            kpis.Kpi("Files read", analysis.InputComplete ? "Completely" : "Partly", kpi => kpi.Tone = analysis.InputComplete ? Tone.None : Tone.Warning);
        });
        if (analysis.Findings.Length > 0) {
            var records = analysis.Records.ToDictionary(static record => record.Identity, StringComparer.Ordinal);
            var identities = Identities(analysis).Select(static (captures, index) => new { captures.Key, index })
                .ToDictionary(static item => item.Key, static item => item.index, StringComparer.Ordinal);
            page.Tabs(list => {
                list.Label = "Findings";
                for (int index = 0; index < analysis.Findings.Length; index++) {
                    EventDiagnosticFinding finding = analysis.Findings[index];
                    string id = "finding-" + index.ToString(CultureInfo.InvariantCulture);
                    list.Tab(string.IsNullOrWhiteSpace(finding.Title) ? "Finding without a title" : finding.Title, row => {
                        row.Id = id;
                        row.Badge = finding.Status;
                        row.BadgeTone = Tone.Muted;
                        RenderFinding(row, finding, records, identities);
                    });
                }
            });
        }
        if (analysis.CoverageDiagnostics.Length > 0) {
            page.Section("What the files can't show", section => {
                foreach (string diagnostic in analysis.CoverageDiagnostics) {
                    section.Text(diagnostic);
                }
            });
        }
    }

    private static void RenderFinding(Tab row, EventDiagnosticFinding finding, IReadOnlyDictionary<string, EventDiagnosticRecord> records,
        IReadOnlyDictionary<string, int> identities) {
        row.Text(finding.Explanation);
        if (finding.NextChecks.Length > 0) {
            row.Section("Check next", section => section.Facts(facts => {
                foreach (var check in finding.NextChecks) {
                    facts.Fact(check.Artifact, check.Action + " " + check.Reason);
                }
            }));
        }
        row.Section("Evidence", section => {
            foreach (string id in finding.EvidenceIdentities) {
                if (records.TryGetValue(id, out EventDiagnosticRecord? record)) {
                    section.Link(record.Source + ", lines " + Lines(record), DatasetView.RecordTarget(EvidenceView, id));
                } else if (identities.TryGetValue(id, out int identity)) {
                    section.Link("Device identity (dsregcmd)", "#" + IdentityId(identity));
                } else {
                    section.Text("Captured file, SHA-256 " + id);
                }
            }
            section.Text("Rule " + finding.RuleId + ", version " + finding.RuleVersion, static text => text.Tone = Tone.Muted);
            foreach (string reference in finding.References) {
                if (Uri.TryCreate(reference, UriKind.Absolute, out Uri? uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)) {
                    section.Link(reference, reference);
                } else {
                    section.Text(reference);
                }
            }
        });
    }

    private static void RenderEvidence(AppPage page, EventEndpointAnalysis analysis, bool includeSensitiveEvidence) {
        page.Summary = Plural(analysis.Records.Length, "log record") + ". " + (includeSensitiveEvidence
            ? "This file includes the captured messages. Treat it as sensitive."
            : "Only where each record is. The messages stay in the captured files.");
        ReportDataset<EventDiagnosticRecord> dataset = ReportDataset.Create("evidence", analysis.Records, columns => {
            columns.KeySelector = static record => record.Identity;
            columns.Column("source", static record => record.Source, static column => {
                column.Label = "File";
                column.RowHeader = true;
            });
            columns.Column("lines", static record => Lines(record), static column => column.Label = "Lines");
            columns.Column("time", static record => record.Timestamp, static column => column.Label = "Time");
            columns.Column("component", static record => record.Component, static column => column.Label = "Component");
            columns.Column("severity", static record => record.Severity?.ToString(CultureInfo.InvariantCulture), static column => column.Label = "Severity");
            columns.Column("bytes", static record => record.ByteStart + "-" + record.ByteEnd, static column => Hide(column, "Bytes"));
            columns.Column("timeQuality", static record => record.TimeQuality, static column => Hide(column, "How the time is known"));
            columns.Column("format", static record => record.Format, static column => Hide(column, "Format"));
            columns.Column("diagnostic", static record => record.Diagnostic, static column => Hide(column, "Reading problem"));
            if (includeSensitiveEvidence) {
                columns.Column("message", static record => record.Message, static column => {
                    column.Label = "Message";
                    column.Wrap = true;
                });
                columns.Column("raw", static record => record.RawText, static column => Hide(column, "Original text"));
                columns.Column("context", static record => record.Context, static column => Hide(column, "Written as"));
            }
        });
        page.Grid(dataset, static view => {
            view.Id = EvidenceView;
            view.Label = "Log records";
            view.TimeZone = GridTimeZone.Utc;
            view.Exports = GridExports.Office;
        });
        if (analysis.IdentitySnapshots.Length == 0) {
            return;
        }
        page.Section("Device identity (dsregcmd)", section => {
            section.Text("Each capture describes one moment and one account. Later changes aren't visible here.", static text => text.Tone = Tone.Muted);
            int index = 0;
            foreach (IGrouping<string, EventDsRegSnapshot> captures in Identities(analysis)) {
                string id = IdentityId(index++);
                // The same file can be captured more than once, at another time or as another account.
                section.Section("Captured as " + string.Join(", ", captures.Select(static item => item.ExecutionContext).Distinct(StringComparer.Ordinal)), capture => {
                    capture.Id = id;
                    capture.Facts(facts => {
                        foreach (EventDsRegSnapshot snapshot in captures) {
                            facts.Fact("Captured", snapshot.ExecutionContext + ", " + (snapshot.CapturedAt?.UtcDateTime is { } captured ? Time(captured) + " UTC" : "time not recorded"));
                        }
                        facts.Fact("File, SHA-256", captures.Key);
                        if (includeSensitiveEvidence) {
                            foreach (EventDsRegField field in captures.First().Fields) {
                                facts.Fact(string.IsNullOrWhiteSpace(field.Section) ? field.Name : field.Section + ": " + field.Name, field.Value);
                            }
                        }
                    });
                });
            }
        });
    }

    private static IEnumerable<IGrouping<string, EventDsRegSnapshot>> Identities(EventEndpointAnalysis analysis) =>
        analysis.IdentitySnapshots.GroupBy(static snapshot => snapshot.EvidenceIdentity, StringComparer.Ordinal);

    private static string IdentityId(int index) => "identity-" + index.ToString(CultureInfo.InvariantCulture);

    private static string Lines(EventDiagnosticRecord record) => record.LineStart == record.LineEnd
        ? record.LineStart.ToString(CultureInfo.InvariantCulture)
        : record.LineStart.ToString(CultureInfo.InvariantCulture) + "-" + record.LineEnd.ToString(CultureInfo.InvariantCulture);

    private static void Hide(ReportColumn column, string label) {
        column.Label = label;
        column.Hidden = true;
        column.Print = false;
    }
}
