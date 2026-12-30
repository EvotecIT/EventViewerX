using System.Globalization;
using HtmlForgeX;
using static EventViewerX.Reporting.EventReportWording;

namespace EventViewerX.Reporting;

public static partial class EventReportHtmlRenderer {
    private const string ReplicationPage = "replication";
    private const string OutageGrid = "evx-replication";

    /// <summary>What stopped replicating between domain controllers, since when, why, and whether it works again.</summary>
    private static void RenderReplication(AppPage page, EventReportAnalysis analysis) {
        IReadOnlyList<EventReportOutage> outages = analysis.ReplicationOutages;
        EventReportOutage[] lasting = outages.Where(static item => !item.IsBrief).ToArray();
        EventReportOutage[] open = lasting.Where(static item => item.State == EventReportOutageState.NotRecovered).ToArray();
        EventReportOutage? longest = lasting.Where(static item => item.Duration.HasValue).OrderByDescending(static item => item.Duration).FirstOrDefault();
        int brief = outages.Count - lasting.Length;
        page.Summary = ReplicationVerdict(open) + (brief == 0 ? string.Empty : " " + (brief == 1 ? "1 pause" : Number(brief) + " pauses") + " ended within five minutes.");
        page.KpiStrip(kpis => {
            kpis.Kpi("Not recovered", Number(open.Length), kpi => {
                kpi.Tone = open.Length == 0 ? Tone.Success : Tone.Danger;
                kpi.Lead = open.Length > 0;
                kpi.Detail = open.Length == 0 ? "nothing is reported as broken" : "since " + Time(open.Min(static item => item.StartedUtc)) + " UTC";
                kpi.Target = DatasetView.ViewTarget(OutageGrid, open.Length == 0 ? AllView : "open");
            });
            kpis.Kpi("Recovered", Number(lasting.Count(static item => item.State == EventReportOutageState.Recovered)),
                static kpi => kpi.Detail = "without short pauses");
            kpis.Kpi("Short pauses", Number(brief), static kpi => {
                kpi.Detail = "five minutes or less";
                kpi.Target = DatasetView.ViewTarget(OutageGrid, "brief");
            });
            if (longest != null) {
                kpis.Kpi("Longest", Length(longest.Duration!.Value), kpi => kpi.Detail = longest.Subject + " on " + ShortName(longest.Computer));
            }
        });
        page.Section("Computers", section => RenderReplicationComputers(section, outages));
        page.Section("Outages", section => RenderOutageGrid(section, outages, open.Length > 0, lasting.Length, brief));
        if (lasting.Length > 0) {
            page.Section("By computer and day", section => RenderOutageMatrix(section, lasting));
        }
    }

    private static string ReplicationVerdict(EventReportOutage[] open) {
        if (open.Length == 0) {
            return "Nothing is reported as broken at the end of this period.";
        }
        string[] subjects = open.Select(static item => item.Subject).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        int computers = open.Select(static item => item.Computer).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        return (subjects.Length <= 2 ? string.Join(" and ", subjects) : Plural(subjects.Length, "area")) + (subjects.Length == 1 ? " has" : " have") + " a problem without a recorded recovery on "
            + (computers == 1 ? ShortName(open[0].Computer) : Plural(computers, "computer")) + ".";
    }

    /// <summary>One line per computer and subject: how it stands at the end and what started it.</summary>
    private static void RenderReplicationComputers(Content content, IReadOnlyList<EventReportOutage> outages) => content.StatusList(list => {
        foreach (IGrouping<(string Computer, string Subject), EventReportOutage> group in outages.GroupBy(static item => (item.Computer, item.Subject))
                     .OrderByDescending(static group => group.Any(static item => item.State == EventReportOutageState.NotRecovered))
                     .ThenBy(static group => group.Key.Computer, StringComparer.OrdinalIgnoreCase).ThenBy(static group => group.Key.Subject, StringComparer.OrdinalIgnoreCase)
                     .Take(MaximumDrawers)) {
            // One that isn't over says more than one that began later and ended, and an outage more than a pause for a backup.
            EventReportOutage shown = group.OrderBy(static item => item.State switch {
                EventReportOutageState.NotRecovered => 0, EventReportOutageState.NotReportedSince => 1, _ => 2
            }).ThenBy(static item => item.IsBrief).ThenByDescending(static item => item.StartedUtc).First();
            list.Status(ShortName(group.Key.Computer) + ": " + group.Key.Subject, OutageStateText(shown), status => {
                status.Tone = OutageTone(shown);
                status.Detail = shown.Problem + (shown.Partner == null ? string.Empty : " (" + ShortName(shown.Partner) + ")") + ", "
                    + (shown.State == EventReportOutageState.Recovered ? "last on " : "since ") + Time(shown.StartedUtc) + " UTC. "
                    + (OutageCause(shown) is { } cause ? cause + "." : "The events don't say why.");
                status.Target = DatasetView.ViewTarget(OutageGrid, AllView, target => {
                    target.Filter("computer", FilterOperator.Equal, group.Key.Computer);
                    target.Filter("subject", FilterOperator.Equal, group.Key.Subject);
                });
            });
        }
    });

    private static void RenderOutageGrid(Content content, IReadOnlyList<EventReportOutage> outages, bool open, int lasting, int brief) {
        KeyValuePair<int, EventReportOutage>[] rows = outages.Select(static (item, index) => new KeyValuePair<int, EventReportOutage>(index, item)).ToArray();
        ReportDataset<KeyValuePair<int, EventReportOutage>> dataset = ReportDataset.Create("replication", rows, static columns => {
            columns.KeySelector = static item => RowKey(item.Key);
            columns.Column("computer", static item => item.Value.Computer, static column => {
                column.Label = "Computer";
                column.RowHeader = true;
            });
            columns.Column("subject", static item => item.Value.Subject, static column => column.Label = "What");
            columns.Column("problem", static item => item.Value.Problem, static column => {
                column.Label = "Problem";
                column.Wrap = true;
                column.MaxLines = 2;
            });
            columns.Column("why", static item => OutageCause(item.Value), static column => {
                column.Label = "Why";
                column.Wrap = true;
                column.MaxLines = 3;
            });
            columns.Column("partner", static item => item.Value.Partner, static column => column.Label = "Partner");
            columns.Column("state", static item => ReportCell.Toned(OutageStateText(item.Value), OutageTone(item.Value)), static column => {
                column.Label = "Result";
                column.Wrap = true;
            });
            columns.Column("started", static item => Utc(item.Value.StartedUtc), static column => column.Label = "First reported");
            columns.Column("length", static item => item.Value.Duration is { } duration ? Length(duration) : null, static column => column.Label = "Lasted");
            columns.Column("kind", static item => item.Value.IsBrief ? "Short pause" : "Outage", static column => Hide(column, "Kind"));
            columns.Column("ended", static item => item.Value.EndedUtc is { } ended ? Utc(ended) : (DateTimeOffset?)null, static column => Hide(column, "Recovered"));
            columns.Column("last", static item => Utc(item.Value.LastSeenUtc), static column => Hide(column, "Last reported"));
            columns.Column("events", static item => EventList(item.Value.Rows), static column => Hide(column, "Windows events"));
        });
        dataset.PrintRows = PrintedEvents;
        content.Text("Active Directory writes no event when replication works again. Its problems count as not recovered while Windows still repeats them, which it does at least once a day.", Quiet);
        content.Grid(dataset, view => {
            view.Id = OutageGrid;
            view.Label = "Replication outages";
            view.TimeZone = GridTimeZone.Utc;
            view.Exports = GridExports.Office;
            view.OpenOnClick = true;
            view.DrawerStatus = "state";
            view.Height = GridHeight.UpTo(GridPixels);
            view.SuggestedView(AllView, "Everything", suggested => suggested.Default = lasting == 0);
            if (lasting > 0) {
                view.SuggestedView("lasting", "Without short pauses", static suggested => {
                    suggested.Default = true;
                    suggested.Filter("kind", FilterOperator.Equal, "Outage");
                });
            }
            if (open) {
                view.SuggestedView("open", "Not recovered", static suggested => suggested.Filter("state", FilterOperator.Equal, "Not recovered"));
            }
            if (brief > 0) {
                view.SuggestedView("brief", "Short pauses", static suggested => suggested.Filter("kind", FilterOperator.Equal, "Short pause"));
            }
        });
    }

    private static void RenderOutageMatrix(Content content, IReadOnlyList<EventReportOutage> outages) {
        DateTime[] days = Days(outages.Select(static item => item.StartedUtc), 14).ToArray();
        IGrouping<string, EventReportOutage>[] computers = outages.GroupBy(static item => item.Computer, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(static group => group.Count()).ThenBy(static group => group.Key, StringComparer.OrdinalIgnoreCase).Take(MatrixRows).ToArray();
        content.Text("Outages on the day they were first reported, without the pauses of five minutes or less.", Quiet);
        content.CountMatrix(matrix => {
            matrix.Title = "Replication outages per computer and day";
            matrix.Density = Density.Compact;
            foreach (DateTime day in days) {
                matrix.Columns.Add(OneLine(day.ToString("d MMM", CultureInfo.InvariantCulture)));
            }
            for (int row = 0; row < computers.Length; row++) {
                string computer = computers[row].Key;
                matrix.Rows.Add(ShortName(computer));
                for (int column = 0; column < days.Length; column++) {
                    EventReportOutage[] items = computers[row].Where(item => item.StartedUtc.Date == days[column]).ToArray();
                    if (items.Length > 0) {
                        matrix.Cell(row, column, items.Length, cell => {
                            cell.Tone = items.Select(OutageTone).OrderBy(static tone => tone == Tone.Danger ? 0 : tone == Tone.Warning ? 1 : 2).First();
                            cell.Target = ActionsTarget(OutageGrid, "computer", computer);
                        });
                    }
                }
            }
        });
    }

    /// <summary>The restart that started it when there was one, otherwise the recorded error.</summary>
    private static string? OutageCause(EventReportOutage outage) {
        if (outage.Restart is not { } restart) {
            return outage.Reason;
        }
        string text = ShortName(restart.Computer) + (!restart.Planned ? " stopped without shutting down"
            : restart.Actor == null ? " restarted or shut down" : " was restarted or shut down by " + restart.Actor);
        return text + (restart.Downtime is { } downtime ? " and was down for " + Length(downtime) : string.Empty);
    }

    private static string OutageStateText(EventReportOutage outage) => outage.State switch {
        EventReportOutageState.Recovered => "Recovered",
        EventReportOutageState.NotReportedSince => "Not reported since",
        _ => "Not recovered"
    };

    private static Tone OutageTone(EventReportOutage outage) => outage.State switch {
        EventReportOutageState.NotRecovered => Tone.Danger,
        EventReportOutageState.NotReportedSince => Tone.Warning,
        _ => Tone.Success
    };
}
