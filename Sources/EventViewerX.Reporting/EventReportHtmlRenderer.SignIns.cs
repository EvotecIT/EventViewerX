using System.Globalization;
using HtmlForgeX;
using static EventViewerX.Reporting.EventReportWording;

namespace EventViewerX.Reporting;

public static partial class EventReportHtmlRenderer {
    private const string LockoutsPage = "lockouts";
    private const string SignInsPage = "sign-ins";
    private const string RestartsPage = "restarts";
    private const string SignInGrid = "evx-sign-ins";
    private const string LockoutGrid = "evx-lockouts";
    private const string RestartGrid = "evx-restarts";

    private static void RenderLockouts(AppPage page, EventReportAnalysis analysis) {
        IReadOnlyList<EventReportLockout> lockouts = analysis.Lockouts;
        KeyValuePair<int, (EventReportLockout Lockout, EventReportRow Row)>[] rows = lockouts
            .SelectMany(static lockout => lockout.Lockouts.Select(row => (Lockout: lockout, Row: row)))
            .OrderByDescending(static item => EventAggregationEngine.NormalizeDateTimeUtc(item.Row.TimeCreated))
            .Select(static (item, index) => new KeyValuePair<int, (EventReportLockout, EventReportRow)>(index, item)).ToArray();
        EventReportLockout worst = lockouts[0];
        int repeated = lockouts.Count(static lockout => lockout.Lockouts.Count > 1);
        page.Summary = Plural(lockouts.Count, "account") + (lockouts.Count == 1 ? " was" : " were") + " locked out " + Plural(rows.Length, "time") + "."
            + (worst.Lockouts.Count > 1 && worst.Sources.Count > 0 ? " Start with " + worst.Account + ": the wrong passwords come from " + ShortName(worst.Sources[0]) + "." : string.Empty);
        page.KpiStrip(kpis => {
            kpis.Kpi("Accounts", Number(lockouts.Count), static kpi => kpi.Detail = "locked out at least once");
            kpis.Kpi("Locked out repeatedly", Number(repeated), kpi => {
                kpi.Tone = repeated > 0 ? Tone.Danger : Tone.Success;
                kpi.Lead = repeated > 0;
                kpi.Detail = repeated > 0 ? "something keeps using an old password" : "no account more than once";
            });
            kpis.Kpi("Lockouts", Number(rows.Length), static kpi => kpi.Target = DatasetView.ViewTarget(LockoutGrid, AllView));
            kpis.Kpi("Not unlocked by anyone", Number(lockouts.Count(static lockout => !lockout.UnlockedAfter)),
                static kpi => kpi.Detail = "a lockout can also end by itself");
        });
        page.Tabs(tabs => {
            tabs.Id = "lockouts-tabs";
            tabs.Label = "Lockouts";
            tabs.Tab("Accounts", tab => {
                tab.Badge = Number(lockouts.Count);
                tab.Queue(queue => {
                    queue.KeepOrder = true;
                    queue.Ranked = false;
                    queue.Visible = 10;
                    foreach (EventReportLockout lockout in lockouts.Take(MaximumDrawers)) {
                        queue.Item(lockout.Account + " was locked out " + Times(lockout.Lockouts.Count), item => {
                            item.Detail = lockout.Sources.Count == 0
                                ? "The events don't say which computer the wrong passwords came from."
                                : "Wrong passwords came from " + string.Join(", ", lockout.Sources.Take(3).Select(ShortName)) + ".";
                            item.Tone = lockout.Lockouts.Count >= 3 ? Tone.Danger : lockout.Lockouts.Count == 2 ? Tone.Warning : Tone.Info;
                            item.Status = lockout.UnlockedAfter ? "Unlocked" : "Not unlocked";
                            item.Fact("Failed sign-ins", Number(lockout.Failures.Count));
                            item.Fact("Last lockout", Time(lockout.LastLockoutUtc) + " UTC");
                            item.Action = new NextStep { Label = "What happened", Target = "#" + LockoutDrawer(lockout.Account), Drawer = true };
                        });
                    }
                });
            });
            tabs.Tab("Where from", tab => RenderLockoutSources(tab, lockouts));
            tabs.Tab("When", tab => RenderHours(tab, rows.Select(static row => EventAggregationEngine.NormalizeDateTimeUtc(row.Value.Row.TimeCreated)), "lockouts"));
            tabs.Tab("All lockouts", tab => {
                tab.Badge = Number(rows.Length);
                ReportDataset<KeyValuePair<int, (EventReportLockout Lockout, EventReportRow Row)>> dataset = ReportDataset.Create("lockouts", rows, static columns => {
                    columns.KeySelector = static item => RowKey(item.Key);
                    columns.Column("time", static item => Utc(item.Value.Row.TimeCreated), static column => column.Label = "Time");
                    columns.Column("account", static item => item.Value.Lockout.Account, static column => {
                        column.Label = "Account";
                        column.RowHeader = true;
                    });
                    columns.Column("source", static item => Text(LockoutSource(item.Value.Row)), static column => column.Label = "Locked out from");
                    columns.Column("computer", static item => Text(string.Join(", ", item.Value.Lockout.RecordedOn(item.Value.Row))), static column => column.Label = "Recorded by");
                    columns.Column("failures", static item => item.Value.Lockout.Failures.Count, static column => column.Label = "Failed sign-ins in this report");
                    columns.Column("values", static item => Text(Recorded(item.Value.Row)), static column => Hide(column, "Recorded values"));
                });
                dataset.PrintRows = PrintedEvents;
                tab.Grid(dataset, static view => {
                    view.Id = LockoutGrid;
                    view.Label = "Lockouts";
                    view.TimeZone = GridTimeZone.Utc;
                    view.Exports = GridExports.Office;
                    view.OpenOnClick = true;
                    view.Height = GridHeight.UpTo(GridPixels);
                    view.SuggestedView(AllView, "All lockouts", static suggested => {
                        suggested.Default = true;
                        suggested.SortBy("time", SortDirection.Descending);
                    });
                });
            });
        });
    }

    private static string? LockoutSource(EventReportRow row) =>
        EventIssueContext.Field(row, EventIssueCatalog.LockoutSource)?.TrimStart('\\');

    private static void RenderLockoutSources(Content content, IReadOnlyList<EventReportLockout> lockouts) {
        (string Account, string Source)[] pairs = lockouts.SelectMany(static lockout => lockout.Lockouts
            .Select(row => (lockout.Account, Source: ShortName(LockoutSource(row) ?? "Not recorded")))).ToArray();
        string[] sources = pairs.GroupBy(static pair => pair.Source, StringComparer.OrdinalIgnoreCase).OrderByDescending(static group => group.Count())
            .Select(static group => group.Key).Take(8).ToArray();
        string[] accounts = lockouts.Select(static lockout => lockout.Account).Take(MatrixRows).ToArray();
        content.Text("The computer named here sent the wrong password that locked the account.", Quiet);
        content.CountMatrix(matrix => {
            matrix.Title = "Lockouts per account and source computer";
            matrix.Shading = CountShading.Count;
            foreach (string source in sources) {
                matrix.Columns.Add(source);
            }
            for (int row = 0; row < accounts.Length; row++) {
                matrix.Rows.Add(accounts[row]);
                for (int column = 0; column < sources.Length; column++) {
                    int count = pairs.Count(pair => pair.Account == accounts[row] && string.Equals(pair.Source, sources[column], StringComparison.OrdinalIgnoreCase));
                    if (count > 0) {
                        string target = "#" + LockoutDrawer(accounts[row]);
                        matrix.Cell(row, column, count, cell => cell.Target = target);
                    }
                }
            }
        });
    }

    private static void RenderSignIns(AppPage page, EventReportAnalysis analysis) {
        EventReportSignIn[] signIns = analysis.SignIns.ToArray();
        EventReportSignIn[] refused = signIns.Where(static item => item.Refused).ToArray();
        EventReportSignIn[] weak = signIns.Where(static item => item.Weakness != null).ToArray();
        int failures = refused.Sum(static item => item.Count);
        int accepted = signIns.Where(static item => item.Succeeded).Sum(static item => item.Count);
        page.Summary = (failures == 0 ? "No sign-in was refused." : Plural(failures, "sign-in") + (failures == 1 ? " was" : " were") + " refused for "
                + Plural(Distinct(refused, static item => item.Account), "account") + ".")
            + (weak.Length == 0 ? string.Empty : " " + Plural(Distinct(weak, static item => item.Account), "account") + " still rely on outdated protection.");
        page.KpiStrip(kpis => {
            kpis.Kpi("Refused", Number(failures), kpi => {
                kpi.Tone = failures == 0 ? Tone.Success : Tone.Danger;
                kpi.Lead = failures > 0;
                kpi.Target = DatasetView.ViewTarget(SignInGrid, failures == 0 ? AllView : "refused");
            });
            kpis.Kpi("Accepted", Number(accepted), static kpi => kpi.Target = ActionsTarget(SignInGrid, "outcome", "Accepted"));
            kpis.Kpi("Outdated protection", Number(weak.Sum(static item => item.Count)), kpi => {
                kpi.Tone = weak.Length == 0 ? Tone.Success : Tone.Warning;
                kpi.Detail = weak.Length == 0 ? "none seen" : string.Join(", ", weak.Select(static item => item.Weakness).Distinct());
                kpi.Target = DatasetView.ViewTarget(SignInGrid, weak.Length == 0 ? AllView : "weak");
            });
            kpis.Kpi("Accounts", Number(Distinct(signIns, static item => item.Account)));
        });
        page.Tabs(tabs => {
            tabs.Id = "sign-ins-tabs";
            tabs.Label = "Sign-ins";
            if (refused.Length > 0) {
                tabs.Tab("Refused", tab => {
                    tab.Badge = Number(failures);
                    tab.BadgeTone = Tone.Danger;
                    tab.Columns(columns => columns
                        .Column(column => {
                            column.Span = 4;
                            column.Section("Why", section => RenderSignInBars(section, refused, "refused", "result", static item => item.Result, Tone.Danger));
                        })
                        .Column(column => {
                            column.Span = 4;
                            column.Section("Whose account", section => RenderSignInBars(section, refused, "refused", "account", static item => item.Account, Tone.Danger));
                        })
                        .Column(column => {
                            column.Span = 4;
                            column.Section("From where", section => RenderSignInBars(section, refused, "refused", "origin", static item => item.Origin, Tone.Danger));
                        }));
                });
                tabs.Tab("When refused", tab => RenderHours(tab, refused.SelectMany(static item => item.Rows)
                    .Select(static row => EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated)), "refused sign-ins"));
            }
            if (weak.Length > 0) {
                tabs.Tab("Outdated protection", tab => {
                    tab.Badge = Number(Distinct(weak, static item => item.Account));
                    tab.BadgeTone = Tone.Warning;
                    tab.Text("These keep working only while the old protocols stay allowed. Update or reconfigure them before turning the protocols off.", Quiet);
                    tab.Columns(columns => {
                        foreach (IGrouping<string, EventReportSignIn> group in weak.GroupBy(static item => item.Weakness!).OrderByDescending(static group => group.Sum(static item => item.Count))) {
                            columns.Column(column => {
                                column.Span = 4;
                                column.Section(group.Key, section => RenderSignInBars(section, group.ToArray(), "weak", "account", static item => item.Account, Tone.Warning));
                            });
                        }
                    });
                });
            }
            tabs.Tab("How", tab => RenderSignInBars(tab, signIns, AllView, "method", static item => item.Method, Tone.Neutral));
            tabs.Tab("All sign-ins", tab => {
                tab.Badge = Number(signIns.Sum(static item => item.Count));
                tab.Text("Sign-ins with the same account, origin and result are one row.", Quiet);
                RenderSignInGrid(tab, signIns, refused.Length > 0, weak.Length > 0);
            });
        });
    }

    private static int Distinct<T>(IEnumerable<T> items, Func<T, string> value) =>
        items.Select(value).Distinct(StringComparer.OrdinalIgnoreCase).Count();

    private static void RenderSignInBars(Content content, EventReportSignIn[] items, string view, string column, Func<EventReportSignIn, string> value, Tone tone) =>
        content.Distribution(distribution => {
            foreach (IGrouping<string, EventReportSignIn> group in items.GroupBy(value, StringComparer.OrdinalIgnoreCase)
                         .OrderByDescending(static group => group.Sum(static item => item.Count)).Take(8)) {
                distribution.Item(group.Key, group.Sum(static item => item.Count), item => {
                    item.Tone = tone;
                    item.Target = DatasetView.ViewTarget(SignInGrid, view, target => target.Filter(column, FilterOperator.Equal, group.Key));
                });
            }
        });

    private static void RenderSignInGrid(Content content, EventReportSignIn[] signIns, bool refused, bool weak) {
        KeyValuePair<int, EventReportSignIn>[] rows = signIns.Select(static (item, index) => new KeyValuePair<int, EventReportSignIn>(index, item)).ToArray();
        ReportDataset<KeyValuePair<int, EventReportSignIn>> dataset = ReportDataset.Create("sign-ins", rows, static columns => {
            columns.KeySelector = static item => RowKey(item.Key);
            columns.Column("account", static item => item.Value.Account, static column => {
                column.Label = "Account";
                column.RowHeader = true;
            });
            columns.Column("outcome", static item => item.Value.Succeeded
                ? ReportCell.Toned("Accepted", item.Value.Weakness == null ? Tone.Success : Tone.Warning)
                : item.Value.Refused ? ReportCell.Toned("Refused", Tone.Danger)
                : ReportCell.Toned("Not recorded", Tone.Muted), static column => column.Label = "Outcome");
            columns.Column("count", static item => item.Value.Count, static column => column.Label = "Times");
            columns.Column("result", static item => item.Value.Refused || item.Value.Result == "Access granted" ? item.Value.Result : null, static column => {
                column.Label = "Reason";
                column.Wrap = true;
                column.MaxLines = 2;
            });
            columns.Column("origin", static item => item.Value.Origin, static column => column.Label = "From");
            columns.Column("method", static item => item.Value.Method, static column => column.Label = "How");
            columns.Column("weakness", static item => item.Value.Weakness, static column => column.Label = "Outdated protection");
            columns.Column("last", static item => Utc(item.Value.LastSeenUtc), static column => column.Label = "Last");
            columns.Column("first", static item => Utc(item.Value.FirstSeenUtc), static column => Hide(column, "First"));
            columns.Column("accountKind", static item => item.Value.IsComputer ? "Computer" : "Person or service", static column => Hide(column, "Account type"));
            columns.Column("computers", static item => string.Join(", ", item.Value.Computers.Select(static computer => ShortName(computer.Computer) + " (" + Number(computer.Count) + ")")),
                static column => Hide(column, "Recorded by"));
            columns.Column("values", static item => Text(Recorded(item.Value.Rows[0])), static column => Hide(column, "Latest recorded values"));
        });
        dataset.PrintRows = PrintedEvents;
        content.Grid(dataset, view => {
            view.Id = SignInGrid;
            view.Label = "Sign-ins";
            view.TimeZone = GridTimeZone.Utc;
            view.Exports = GridExports.Office;
            view.OpenOnClick = true;
            view.DrawerStatus = "outcome";
            view.Height = GridHeight.UpTo(GridPixels);
            view.SuggestedView(AllView, "All sign-ins", static suggested => {
                suggested.Default = true;
                suggested.SortBy("count", SortDirection.Descending);
            });
            if (refused) {
                view.SuggestedView("refused", "Refused", static suggested => {
                    suggested.Filter("outcome", FilterOperator.Equal, "Refused");
                    suggested.SortBy("count", SortDirection.Descending);
                });
            }
            if (weak) {
                view.SuggestedView("weak", "Outdated protection", static suggested => {
                    suggested.Filter("weakness", FilterOperator.IsNotEmpty);
                    suggested.SortBy("count", SortDirection.Descending);
                });
            }
        });
    }

    private static void RenderRestarts(AppPage page, EventReportAnalysis analysis) {
        IReadOnlyList<EventReportRestart> restarts = analysis.Restarts;
        EventReportRestart[] unexpected = restarts.Where(static item => !item.Planned).ToArray();
        EventReportRestart? longest = restarts.Where(static item => item.Downtime.HasValue).OrderByDescending(static item => item.Downtime).FirstOrDefault();
        int computers = restarts.Select(static item => item.Computer).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        page.Summary = Plural(restarts.Count, "restart or shutdown", "restarts and shutdowns") + " on " + Plural(computers, "computer") + ". "
            + (unexpected.Length == 0 ? "All of them were clean." : Number(unexpected.Length) + (unexpected.Length == 1 ? " was" : " were") + " unexpected.");
        page.KpiStrip(kpis => {
            kpis.Kpi("Unexpected", Number(unexpected.Length), kpi => {
                kpi.Tone = unexpected.Length == 0 ? Tone.Success : Tone.Danger;
                kpi.Lead = unexpected.Length > 0;
                kpi.Detail = "crashes, resets and power loss";
                kpi.Target = DatasetView.ViewTarget(RestartGrid, unexpected.Length == 0 ? AllView : "unexpected");
            });
            kpis.Kpi("Clean", Number(restarts.Count - unexpected.Length), static kpi => kpi.Target = ActionsTarget(RestartGrid, "outcome", "Clean"));
            kpis.Kpi("Computers", Number(computers));
            if (longest != null) {
                kpis.Kpi("Longest downtime", Length(longest.Downtime!.Value), kpi => kpi.Detail = ShortName(longest.Computer));
            }
        });
        page.Tabs(tabs => {
            tabs.Id = "restarts-tabs";
            tabs.Label = "Restarts and crashes";
            tabs.Tab("All restarts", tab => {
                tab.Badge = Number(restarts.Count);
                RenderRestartGrid(tab, restarts, unexpected.Length > 0);
            });
            tabs.Tab("By computer and day", tab => RenderRestartMatrix(tab, restarts));
        });
    }

    private static void RenderRestartMatrix(Content content, IReadOnlyList<EventReportRestart> restarts) {
        static DateTime Day(EventReportRestart item) => (item.DownUtc ?? item.UpUtc)?.Date ?? EventAggregationEngine.NormalizeDateTimeUtc(item.Rows[0].TimeCreated).Date;
        DateTime[] days = Days(restarts.Select(Day), 14).ToArray();
        IGrouping<string, EventReportRestart>[] computers = restarts.GroupBy(static item => item.Computer, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(static group => group.Count(static item => !item.Planned)).ThenByDescending(static group => group.Count()).Take(MatrixRows).ToArray();
        content.Text("Red cells had at least one crash, reset or power loss.", Quiet);
        content.CountMatrix(matrix => {
            matrix.Title = "Restarts per computer and day";
            foreach (DateTime day in days) {
                matrix.Columns.Add(day.ToString("d MMM", CultureInfo.InvariantCulture));
            }
            for (int row = 0; row < computers.Length; row++) {
                matrix.Rows.Add(ShortName(computers[row].Key));
                string computer = computers[row].Key;
                for (int column = 0; column < days.Length; column++) {
                    EventReportRestart[] items = computers[row].Where(item => Day(item) == days[column]).ToArray();
                    if (items.Length > 0) {
                        matrix.Cell(row, column, items.Length, cell => {
                            cell.Tone = items.Any(static item => !item.Planned) ? Tone.Danger : Tone.Success;
                            cell.Target = ActionsTarget(RestartGrid, "computer", computer);
                        });
                    }
                }
            }
        });
    }

    private static void RenderRestartGrid(Content content, IReadOnlyList<EventReportRestart> restarts, bool unexpected) {
        KeyValuePair<int, EventReportRestart>[] rows = restarts.Select(static (item, index) => new KeyValuePair<int, EventReportRestart>(index, item)).ToArray();
        ReportDataset<KeyValuePair<int, EventReportRestart>> dataset = ReportDataset.Create("restarts", rows, static columns => {
            columns.KeySelector = static item => RowKey(item.Key);
            columns.Column("computer", static item => item.Value.Computer, static column => {
                column.Label = "Computer";
                column.RowHeader = true;
            });
            columns.Column("outcome", static item => item.Value.Planned ? ReportCell.Toned("Clean", Tone.Success) : ReportCell.Toned("Unexpected", Tone.Danger),
                static column => column.Label = "Shutdown");
            columns.Column("down", static item => item.Value.DownUtc is { } down ? Utc(down) : (DateTimeOffset?)null, static column => column.Label = "Went down");
            columns.Column("up", static item => item.Value.UpUtc is { } up ? Utc(up) : (DateTimeOffset?)null, static column => column.Label = "Started again");
            columns.Column("downtime", static item => item.Value.Downtime is { } downtime ? Length(downtime) : null, static column => column.Label = "Down for");
            columns.Column("reason", static item => item.Value.Reason, static column => {
                column.Label = "Reason";
                column.Wrap = true;
                column.MaxLines = 2;
            });
            columns.Column("actor", static item => item.Value.Actor, static column => column.Label = "Asked for by");
            columns.Column("events", static item => EventList(item.Value.Rows), static column => Hide(column, "Windows events"));
        });
        dataset.PrintRows = PrintedEvents;
        content.Grid(dataset, view => {
            view.Id = RestartGrid;
            view.Label = "Restarts";
            view.TimeZone = GridTimeZone.Utc;
            view.Exports = GridExports.Office;
            view.OpenOnClick = true;
            view.DrawerStatus = "outcome";
            view.Height = GridHeight.UpTo(GridPixels);
            // Rows are already newest first by whichever end of the restart was recorded.
            view.SuggestedView(AllView, "All restarts", static suggested => suggested.Default = true);
            if (unexpected) {
                view.SuggestedView("unexpected", "Unexpected", static suggested => suggested.Filter("outcome", FilterOperator.Equal, "Unexpected"));
            }
        });
    }

    private static string Times(int count) => count switch { 1 => "once", 2 => "twice", _ => Number(count) + " times" };
}
