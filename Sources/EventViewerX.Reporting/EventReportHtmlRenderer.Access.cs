using HtmlForgeX;
using static EventViewerX.Reporting.EventReportWording;

namespace EventViewerX.Reporting;

public static partial class EventReportHtmlRenderer {
    private const string TicketsPage = "service-tickets";
    private const string LookupsPage = "membership-lookups";
    private const string TicketGrid = "evx-service-tickets";
    private const string LookupGrid = "evx-membership-lookups";
    // Collecting crackable tickets means asking for many of them; an application needs one or two.
    private const int ManyServices = 5;

    /// <summary>Kerberos service tickets: who uses which service, what is refused and what still relies on old encryption.</summary>
    private static void RenderServiceTickets(AppPage page, IReadOnlyList<EventReportServiceTicket> tickets) {
        EventReportServiceTicket[] weak = tickets.Where(static item => item.Weakness != null).ToArray();
        EventReportServiceTicket[] refused = tickets.Where(static item => item.Refused).ToArray();
        (string? Account, int Services) collector = weak.Where(static item => !item.IsComputerService)
            .GroupBy(static item => item.Account, StringComparer.OrdinalIgnoreCase)
            .Select(static group => ((string?)group.Key, Distinct(group, static item => item.Service)))
            .Where(static item => item.Item2 >= ManyServices).OrderByDescending(static item => item.Item2).FirstOrDefault();
        int services = Distinct(tickets, static item => item.Service);
        int outdated = Distinct(weak, static item => item.Service);
        page.Summary = collector.Account != null
            ? collector.Account + " asked for tickets with outdated encryption to " + Number(collector.Services) + " services. Attackers do this to guess the passwords of service accounts."
            : outdated > 0 ? Plural(outdated, "service") + (outdated == 1 ? " still gets" : " still get") + " tickets with outdated encryption, which makes the service account's password easier to guess."
            : Plural(Distinct(tickets, static item => item.Account), "account") + " used " + Plural(services, "service") + ". No ticket used outdated encryption.";
        page.KpiStrip(kpis => {
            kpis.Kpi("Outdated encryption", Number(weak.Sum(static item => item.Count)), kpi => {
                kpi.Lead = weak.Length > 0;
                kpi.Tone = weak.Length == 0 ? Tone.Success : collector.Account == null ? Tone.Warning : Tone.Danger;
                kpi.Detail = weak.Length == 0 ? "no RC4 or DES tickets" : "tickets for " + Plural(outdated, "service");
                kpi.Target = DatasetView.ViewTarget(TicketGrid, weak.Length == 0 ? AllView : "weak");
            });
            kpis.Kpi("Refused", Number(refused.Sum(static item => item.Count)), kpi => {
                kpi.Tone = refused.Length == 0 ? Tone.Success : Tone.Warning;
                kpi.Target = DatasetView.ViewTarget(TicketGrid, refused.Length == 0 ? AllView : "refused");
            });
            kpis.Kpi("Services", Number(services));
            kpis.Kpi("Accounts", Number(Distinct(tickets, static item => item.Account)));
        });
        page.Tabs(tabs => {
            tabs.Id = "service-tickets-tabs";
            tabs.Label = "Service tickets";
            if (weak.Length > 0) {
                tabs.Tab("Outdated encryption", tab => {
                    tab.Badge = Number(outdated);
                    tab.BadgeTone = Tone.Warning;
                    tab.Text("Give these service accounts long random passwords or use group managed service accounts, and allow AES for them.", Quiet);
                    RenderTicketPair(tab, weak, "weak", Tone.Warning);
                });
            }
            if (refused.Length > 0) {
                tabs.Tab("Refused", tab => {
                    tab.Badge = Number(refused.Sum(static item => item.Count));
                    tab.Columns(columns => columns
                        .Column(column => {
                            column.Span = 6;
                            column.Section("Why", section => RenderTicketBars(section, refused, "refused", "result", static item => item.Result, Tone.Warning));
                        })
                        .Column(column => {
                            column.Span = 6;
                            column.Section("Services", section => RenderTicketBars(section, refused, "refused", "service", static item => item.Service, Tone.Warning));
                        }));
                });
            }
            tabs.Tab("Who uses what", tab => RenderTicketPair(tab, tickets, AllView, Tone.Neutral));
            tabs.Tab("All requests", tab => {
                tab.Badge = Number(tickets.Sum(static item => item.Count));
                tab.Text("Requests by the same account for the same service, from the same place, are one row.", Quiet);
                RenderTicketGrid(tab, tickets, weak.Length > 0, refused.Length > 0);
            });
        });
    }

    private static void RenderTicketPair(Content content, IReadOnlyList<EventReportServiceTicket> items, string view, Tone tone) => content.Columns(columns => columns
        .Column(column => {
            column.Span = 6;
            column.Section("Services", section => RenderTicketBars(section, items, view, "service", static item => item.Service, tone));
        })
        .Column(column => {
            column.Span = 6;
            column.Section("Who asked, and for how many services", section => section.Distribution(distribution => {
                // One account asking for many services says more than one that uses the same service all day.
                foreach (var account in items.GroupBy(static item => item.Account, StringComparer.OrdinalIgnoreCase)
                             .Select(static group => (Name: group.Key, Services: Distinct(group, static item => item.Service)))
                             .OrderByDescending(static item => item.Services).ThenBy(static item => item.Name, StringComparer.OrdinalIgnoreCase).Take(8)) {
                    distribution.Item(account.Name, account.Services, item => {
                        item.Tone = tone;
                        item.Target = DatasetView.ViewTarget(TicketGrid, view, target => target.Filter("account", FilterOperator.Equal, account.Name));
                    });
                }
            }));
        }));

    private static void RenderTicketBars(Content content, IEnumerable<EventReportServiceTicket> items, string view, string column, Func<EventReportServiceTicket, string> value, Tone tone) =>
        content.Distribution(distribution => {
            foreach (IGrouping<string, EventReportServiceTicket> group in items.GroupBy(value, StringComparer.OrdinalIgnoreCase)
                         .OrderByDescending(static group => group.Sum(static item => item.Count)).Take(8)) {
                distribution.Item(group.Key, group.Sum(static item => item.Count), item => {
                    item.Tone = tone;
                    item.Target = DatasetView.ViewTarget(TicketGrid, view, target => target.Filter(column, FilterOperator.Equal, group.Key));
                });
            }
        });

    private static void RenderTicketGrid(Content content, IReadOnlyList<EventReportServiceTicket> tickets, bool weak, bool refused) {
        KeyValuePair<int, EventReportServiceTicket>[] rows = tickets.Select(static (item, index) => new KeyValuePair<int, EventReportServiceTicket>(index, item)).ToArray();
        ReportDataset<KeyValuePair<int, EventReportServiceTicket>> dataset = ReportDataset.Create("service-tickets", rows, static columns => {
            columns.KeySelector = static item => RowKey(item.Key);
            columns.Column("account", static item => item.Value.Account, static column => {
                column.Label = "Account";
                column.RowHeader = true;
            });
            columns.Column("service", static item => item.Value.Service, static column => column.Label = "Service account");
            columns.Column("outcome", static item => item.Value.Succeeded
                ? ReportCell.Toned("Issued", item.Value.Weakness == null ? Tone.Success : Tone.Warning)
                : item.Value.Refused ? ReportCell.Toned("Refused", Tone.Danger)
                : ReportCell.Toned("Not recorded", Tone.Muted), static column => column.Label = "Outcome");
            columns.Column("count", static item => item.Value.Count, static column => column.Label = "Times");
            columns.Column("weakness", static item => item.Value.Weakness, static column => column.Label = "Outdated encryption");
            columns.Column("result", static item => item.Value.Refused ? item.Value.Result : null, static column => {
                column.Label = "Reason";
                column.Wrap = true;
                column.MaxLines = 2;
            });
            columns.Column("origin", static item => item.Value.Origin, static column => column.Label = "From");
            columns.Column("last", static item => Utc(item.Value.LastSeenUtc), static column => column.Label = "Last");
            columns.Column("first", static item => Utc(item.Value.FirstSeenUtc), static column => Hide(column, "First"));
            columns.Column("computers", static item => RecordedBy(item.Value.Computers), static column => Hide(column, "Recorded by"));
            columns.Column("values", static item => Text(Recorded(item.Value.Rows[0])), static column => Hide(column, "Latest recorded values"));
        });
        dataset.PrintRows = PrintedEvents;
        content.Grid(dataset, view => {
            view.Id = TicketGrid;
            view.Label = "Service tickets";
            view.TimeZone = GridTimeZone.Utc;
            view.Exports = GridExports.Office;
            view.OpenOnClick = true;
            view.DrawerStatus = "outcome";
            view.Height = GridHeight.UpTo(GridPixels);
            view.SuggestedView(AllView, "All requests", static suggested => {
                suggested.Default = true;
                suggested.SortBy("count", SortDirection.Descending);
            });
            if (weak) {
                view.SuggestedView("weak", "Outdated encryption", static suggested => {
                    suggested.Filter("weakness", FilterOperator.IsNotEmpty);
                    suggested.SortBy("count", SortDirection.Descending);
                });
            }
            if (refused) {
                view.SuggestedView("refused", "Refused", static suggested => {
                    suggested.Filter("outcome", FilterOperator.Equal, "Refused");
                    suggested.SortBy("count", SortDirection.Descending);
                });
            }
        });
    }

    /// <summary>Who listed the members of which groups, administrative groups marked.</summary>
    private static void RenderGroupLookups(AppPage page, IReadOnlyList<EventReportGroupLookup> lookups) {
        IGrouping<string, EventReportGroupLookup>[] actors = lookups.GroupBy(static item => item.Actor, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(static group => group.Sum(static item => item.Count)).ToArray();
        int privileged = lookups.Where(static item => item.IsPrivileged).Sum(static item => item.Count);
        page.Summary = Plural(actors.Length, "account") + " listed group memberships " + Times(lookups.Sum(static item => item.Count))
            + ". Management tools do this all day. An account you don't expect here may be mapping who has access.";
        page.KpiStrip(kpis => {
            kpis.Kpi("Lookups", Number(lookups.Sum(static item => item.Count)), static kpi => kpi.Target = DatasetView.ViewTarget(LookupGrid, AllView));
            kpis.Kpi("Of administrative groups", Number(privileged), kpi => kpi.Target = DatasetView.ViewTarget(LookupGrid, privileged == 0 ? AllView : "privileged"));
            kpis.Kpi("Accounts", Number(actors.Length));
            kpis.Kpi("Groups and users looked up", Number(Distinct(lookups, static item => item.Target + "\0" + item.IsGroup)));
        });
        page.Tabs(tabs => {
            tabs.Id = "membership-lookups-tabs";
            tabs.Label = "Membership lookups";
            tabs.Tab("Who looked at what", tab => RenderLookupMatrix(tab, lookups, actors));
            tabs.Tab("All lookups", tab => {
                tab.Badge = Number(lookups.Count);
                tab.Text("Lookups of the same group by the same account are one row.", Quiet);
                RenderLookupGrid(tab, lookups, privileged > 0);
            });
        });
    }

    private static void RenderLookupMatrix(Content content, IReadOnlyList<EventReportGroupLookup> lookups, IGrouping<string, EventReportGroupLookup>[] actors) {
        (string Name, bool IsGroup)[] targets = lookups.GroupBy(static item => (Name: item.Target.ToUpperInvariant(), item.IsGroup))
            .OrderByDescending(static group => group.Any(static item => item.IsPrivileged)).ThenByDescending(static group => group.Sum(static item => item.Count))
            .Select(static group => (group.First().Target, group.Key.IsGroup)).Take(8).ToArray();
        content.Text("Choose a number to list those lookups. Groups with administrative rights come first.", Quiet);
        content.CountMatrix(matrix => {
            matrix.Title = "Lookups per account and group";
            matrix.Shading = CountShading.Count;
            foreach ((string name, bool isGroup) in targets) {
                matrix.Columns.Add(targets.Count(other => string.Equals(other.Name, name, StringComparison.OrdinalIgnoreCase)) > 1
                    ? name + (isGroup ? " (group)" : " (user)") : name);
            }
            for (int row = 0; row < Math.Min(MatrixRows, actors.Length); row++) {
                string actor = actors[row].Key;
                matrix.Rows.Add(actor);
                for (int column = 0; column < targets.Length; column++) {
                    (string name, bool isGroup) = targets[column];
                    EventReportGroupLookup[] cells = actors[row].Where(item => item.IsGroup == isGroup && string.Equals(item.Target, name, StringComparison.OrdinalIgnoreCase)).ToArray();
                    if (cells.Length == 0) {
                        continue;
                    }
                    matrix.Cell(row, column, cells.Sum(static item => item.Count), cell => {
                        cell.Target = DatasetView.ViewTarget(LookupGrid, AllView, target => {
                            target.Filter("actor", FilterOperator.Equal, actor);
                            target.Filter("target", FilterOperator.Equal, name);
                            target.Filter("kind", isGroup ? FilterOperator.NotEqual : FilterOperator.Equal, "User");
                        });
                    });
                }
            }
        });
    }

    private static void RenderLookupGrid(Content content, IReadOnlyList<EventReportGroupLookup> lookups, bool privileged) {
        KeyValuePair<int, EventReportGroupLookup>[] rows = lookups.Select(static (item, index) => new KeyValuePair<int, EventReportGroupLookup>(index, item)).ToArray();
        ReportDataset<KeyValuePair<int, EventReportGroupLookup>> dataset = ReportDataset.Create("membership-lookups", rows, static columns => {
            columns.KeySelector = static item => RowKey(item.Key);
            columns.Column("actor", static item => item.Value.Actor, static column => {
                column.Label = "Who looked";
                column.RowHeader = true;
            });
            columns.Column("target", static item => item.Value.Target, static column => column.Label = "Group or user");
            columns.Column("kind", static item => item.Value.IsPrivileged ? ReportCell.Toned("Administrative group", Tone.Warning)
                : ReportCell.Toned(item.Value.IsGroup ? "Group" : "User", Tone.Muted), static column => column.Label = "Kind");
            columns.Column("count", static item => item.Value.Count, static column => column.Label = "Times");
            columns.Column("program", static item => Programs(item.Value.Rows), static column => column.Label = "Program");
            columns.Column("computers", static item => RecordedBy(item.Value.Computers), static column => column.Label = "On");
            columns.Column("last", static item => Utc(item.Value.LastSeenUtc), static column => column.Label = "Last");
            columns.Column("first", static item => Utc(item.Value.FirstSeenUtc), static column => Hide(column, "First"));
            columns.Column("values", static item => Text(Recorded(item.Value.Rows[0])), static column => Hide(column, "Latest recorded values"));
        });
        dataset.PrintRows = PrintedEvents;
        content.Grid(dataset, view => {
            view.Id = LookupGrid;
            view.Label = "Membership lookups";
            view.TimeZone = GridTimeZone.Utc;
            view.Exports = GridExports.Office;
            view.OpenOnClick = true;
            view.DrawerStatus = "kind";
            view.Height = GridHeight.UpTo(GridPixels);
            view.SuggestedView(AllView, "All lookups", static suggested => {
                suggested.Default = true;
                suggested.SortBy("count", SortDirection.Descending);
            });
            if (privileged) {
                view.SuggestedView("privileged", "Administrative groups", static suggested => suggested.Filter("kind", FilterOperator.Equal, "Administrative group"));
            }
        });
    }

    private static string? Programs(IReadOnlyList<EventReportRow> rows) {
        string[] programs = rows.Select(static row => EventIssueContext.Field(row, "ProcessName", "CallerProcessName")).OfType<string>()
            .Select(EventIssueCatalog.FileName).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return programs.Length == 0 ? null : string.Join(", ", programs.Take(3)) + (programs.Length > 3 ? " and " + Number(programs.Length - 3) + " more" : string.Empty);
    }

    private static string RecordedBy(IReadOnlyList<EventReportComputerCount> computers) {
        string text = string.Join(", ", computers.Take(5).Select(static computer => ShortName(computer.Computer) + " (" + Number(computer.Count) + ")"));
        return computers.Count > 5 ? text + " and " + Number(computers.Count - 5) + " more" : text;
    }
}
