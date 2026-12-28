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
        page.Columns(columns => columns
            .Column(main => {
                main.Span = 8;
                main.Section("Accounts", section => section.Queue(queue => {
                    queue.KeepOrder = true;
                    queue.Ranked = false;
                    queue.Visible = 8;
                    foreach (EventReportLockout lockout in lockouts.Take(MaximumDrawers)) {
                        queue.Item(lockout.Account + " was locked out " + Times(lockout.Lockouts.Count), item => {
                            item.Detail = lockout.Sources.Count == 0
                                ? "The events don't say which computer the wrong passwords came from."
                                : "Wrong passwords came from " + string.Join(", ", lockout.Sources.Take(3).Select(ShortName)) + ".";
                            item.Tone = lockout.Lockouts.Count >= 3 ? Tone.Danger : lockout.Lockouts.Count == 2 ? Tone.Warning : Tone.Info;
                            item.Fact("Now", lockout.UnlockedAfter ? "Unlocked" : "Not unlocked by anyone");
                            item.Fact("Failed sign-ins", Number(lockout.Failures.Count));
                            item.Fact("Last lockout", Time(lockout.LastLockoutUtc) + " UTC");
                            item.Action = new NextStep { Label = "What happened", Target = "#" + LockoutDrawer(lockout.Account), Drawer = true };
                        });
                    }
                }));
            })
            .Column(aside => {
                aside.Span = 4;
                aside.Section("Computers that locked them", section => {
                    section.Text("Where the wrong password came from. Look there for a saved old one.", Quiet);
                    RenderCounted(section, rows, static row => ShortName(LockoutSource(row.Value.Row) ?? Unnamed), Tone.Danger, detail: static group =>
                        group.Select(static row => row.Value.Lockout.Account).Distinct(StringComparer.OrdinalIgnoreCase).ToArray() is { Length: > 2 } many
                            ? Plural(many.Length, "account") : string.Join(", ", group.Select(static row => row.Value.Lockout.Account).Distinct(StringComparer.OrdinalIgnoreCase)));
                });
            }));
        RenderTimeChart(page, analysis, "When it happened", "lockouts and failed sign-ins",
            new TimeSeries("Lockouts", SevereColor, rows.Select(static row => RowTime(row.Value.Row))),
            new TimeSeries("Failed sign-ins of these accounts", ProblemColor, lockouts.SelectMany(static lockout => lockout.Failures).Select(RowTime)));
        DateTime[] lockedAt = rows.Select(static row => RowTime(row.Value.Row)).ToArray();
        if (HasPattern(lockedAt)) {
            page.Section("Days and hours", section => {
                section.Text("Lockouts at the same hour every day usually come from something scheduled.", Quiet);
                RenderHours(section, lockedAt, "lockouts");
            });
        }
        if (lockouts.Count > 1 && Distinct(rows, static row => ShortName(LockoutSource(row.Value.Row) ?? Unnamed)) > 1) {
            page.Section("Which computer locked which account", section => RenderLockoutSources(section, lockouts));
        }
        page.Section("All lockouts", section => RenderLockoutGrid(section, rows));
    }

    private static void RenderLockoutGrid(Content content, KeyValuePair<int, (EventReportLockout Lockout, EventReportRow Row)>[] rows) {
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
        content.Grid(dataset, static view => {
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
    }

    private static string? LockoutSource(EventReportRow row) =>
        EventIssueContext.Field(row, EventIssueCatalog.LockoutSource)?.TrimStart('\\');

    private static void RenderLockoutSources(Content content, IReadOnlyList<EventReportLockout> lockouts) {
        (string Account, string Source)[] pairs = lockouts.SelectMany(static lockout => lockout.Lockouts
            .Select(row => (lockout.Account, Source: ShortName(LockoutSource(row) ?? Unnamed)))).ToArray();
        string[] sources = pairs.GroupBy(static pair => pair.Source, StringComparer.OrdinalIgnoreCase).OrderByDescending(static group => group.Count())
            .Select(static group => group.Key).Take(8).ToArray();
        string[] accounts = lockouts.Select(static lockout => lockout.Account).Take(MatrixRows).ToArray();
        content.CountMatrix(matrix => {
            matrix.Title = "Lockouts per account and source computer";
            matrix.Density = Density.Compact;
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
        IGrouping<string, EventReportSignIn>[] wide = WideSources(refused);
        int failures = refused.Sum(static item => item.Count);
        int accepted = signIns.Where(static item => item.Succeeded).Sum(static item => item.Count);
        page.Summary = (failures == 0 ? "No sign-in was refused." : Plural(failures, "sign-in") + (failures == 1 ? " was" : " were") + " refused for "
                + Plural(Distinct(refused, static item => item.Account), "account") + ".")
            + (weak.Length == 0 ? string.Empty : " " + Plural(Distinct(weak, static item => item.Account), "account") + " still rely on outdated protection.")
            + (wide.Length == 0 || !IsPublicAddress(wide[0].Key) ? string.Empty : " Look at " + wide[0].Key + " first: it was refused for " + Plural(Distinct(wide[0], static item => item.Account), "account") + ".");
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
        if (refused.Length > 0) {
            RenderTimeChart(page, analysis, "When sign-ins were refused", "refused sign-ins",
                new TimeSeries("Refused", SevereColor, refused.SelectMany(static item => item.Rows).Select(RowTime)));
            RenderSideBySide(page, new (string, Action<Content>)[] {
                ("Why", section => RenderSignInBars(section, refused, "refused", "result", static item => item.Result, Tone.Danger)),
                ("Whose account", section => RenderSignInBars(section, refused, "refused", "account", static item => item.Account, Tone.Danger)),
                ("From where", section => RenderSignInBars(section, refused, "refused", "origin", static item => item.Origin, Tone.Danger,
                    static group => Plural(Distinct(group, static item => item.Account), "account")))
            });
        }
        if (wide.Length > 0) {
            page.Section("One source, several accounts", section => {
                section.Text("Someone trying passwords looks like this. So does a server that many people use, so check whether you know the address.", Quiet);
                RenderWideSources(section, wide, signIns);
            });
        }
        var habits = new List<(string, Action<Content>)>();
        if (weak.Length > 0) {
            habits.Add(("Outdated protection", section => {
                section.Text("These keep working only while the old protocols stay allowed. Update or reconfigure them before turning the protocols off.", Quiet);
                RenderSignInBars(section, weak, "weak", "account", static item => item.Account, Tone.Warning, static group => string.Join(", ", group.Select(static item => item.Weakness).Distinct()));
            }));
        }
        habits.Add(("How accounts signed in", section => RenderSignInBars(section, signIns, AllView, "method", static item => item.Method, Tone.Neutral,
            static group => group.Where(static item => item.Refused).Sum(static item => item.Count) is var no and > 0 ? Number(no) + " refused" : null)));
        RenderSideBySide(page, habits);
        DateTime[] refusedAt = refused.SelectMany(static item => item.Rows).Select(RowTime).ToArray();
        if (HasPattern(refusedAt)) {
            page.Section("Days and hours", section => RenderHours(section, refusedAt, "refused sign-ins"));
        }
        page.Section("All sign-ins", section => {
            section.Text("Sign-ins with the same account, origin and result are one row.", Quiet);
            RenderSignInGrid(section, signIns, refused.Length > 0, weak.Length > 0);
        });
    }

    // Two accounts can be one person with an administrative account.
    private const int SeveralAccounts = 3;

    private static IGrouping<string, EventReportSignIn>[] WideSources(IEnumerable<EventReportSignIn> refused) => refused
        .Where(static item => item.Origin != Unnamed && item.Account != Unnamed && !item.IsComputer)
        .GroupBy(static item => item.Origin, StringComparer.OrdinalIgnoreCase)
        .Where(static group => Distinct(group, static item => item.Account) >= SeveralAccounts)
        .OrderByDescending(static group => IsPublicAddress(group.Key)).ThenByDescending(static group => group.Sum(static item => item.Count)).ToArray();

    private static void RenderWideSources(Content content, IGrouping<string, EventReportSignIn>[] sources, EventReportSignIn[] signIns) => content.Queue(queue => {
        queue.KeepOrder = true;
        queue.Ranked = false;
        queue.Visible = 5;
        foreach (IGrouping<string, EventReportSignIn> source in sources.Take(MaximumDrawers)) {
            string[] accounts = source.GroupBy(static item => item.Account, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(static group => group.Sum(static item => item.Count)).Select(static group => group.Key).ToArray();
            string[] accepted = signIns.Where(item => item.Succeeded && string.Equals(item.Origin, source.Key, StringComparison.OrdinalIgnoreCase))
                .Select(static item => item.Account).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            queue.Item(source.Key + " was refused for " + Plural(accounts.Length, "account"), item => {
                item.Tone = !IsPublicAddress(source.Key) ? Tone.Info : accepted.Length > 0 ? Tone.Danger : Tone.Warning;
                item.Detail = accepted.Length == 0 ? "No sign-in from it was accepted in this report."
                    : "It also signed in as " + string.Join(", ", accepted.Take(3)) + (accepted.Length > 3 ? " and " + Number(accepted.Length - 3) + " more" : string.Empty) + ".";
                if (IsPublicAddress(source.Key)) {
                    item.Badge = "Internet address";
                    item.BadgeTone = Tone.Warning;
                }
                item.Fact("Refused", Times(source.Sum(static row => row.Count)));
                item.Fact("Accounts", string.Join(", ", accounts.Take(4)) + (accounts.Length > 4 ? " and " + Number(accounts.Length - 4) + " more" : string.Empty));
                item.Fact("Last", Time(source.Max(static row => row.LastSeenUtc)) + " UTC");
                item.Action = new NextStep { Label = "Show them", Target = DatasetView.ViewTarget(SignInGrid, AllView, target => target.Filter("origin", FilterOperator.Equal, source.Key)) };
            });
        }
    });

    /// <summary>Whether an address belongs to the internet rather than to a private or local range. False when it can't be told.</summary>
    private static bool IsPublicAddress(string origin) {
        if (!System.Net.IPAddress.TryParse(origin, out System.Net.IPAddress? address) || System.Net.IPAddress.IsLoopback(address)) {
            return false;
        }
        byte[] bytes = address.GetAddressBytes();
        return bytes.Length == 16
            // Only 2000::/3 is routed on the internet.
            ? (bytes[0] & 0xE0) == 0x20
            : bytes[0] is not (0 or 10 or 127 or >= 224)
                && !(bytes[0] == 172 && bytes[1] is >= 16 and <= 31) && !(bytes[0] == 192 && bytes[1] == 168)
                && !(bytes[0] == 169 && bytes[1] == 254) && !(bytes[0] == 100 && bytes[1] is >= 64 and <= 127);
    }

    private static int Distinct<T>(IEnumerable<T> items, Func<T, string> value) =>
        items.Select(value).Distinct(StringComparer.OrdinalIgnoreCase).Count();

    private static void RenderSignInBars(Content content, EventReportSignIn[] items, string view, string column, Func<EventReportSignIn, string> value, Tone tone,
        Func<IGrouping<string, EventReportSignIn>, string?>? detail = null) =>
        content.Distribution(distribution => {
            foreach (IGrouping<string, EventReportSignIn> group in items.GroupBy(value, StringComparer.OrdinalIgnoreCase)
                         .OrderByDescending(static group => group.Sum(static item => item.Count)).Take(8)) {
                distribution.Item(group.Key, group.Sum(static item => item.Count), item => {
                    item.Tone = tone;
                    item.Detail = detail?.Invoke(group);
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
        page.Section("Restarts", section => RenderRestartGrid(section, restarts, unexpected.Length > 0));
        page.Section("By computer and day", section => RenderRestartMatrix(section, restarts));
    }

    private static void RenderRestartMatrix(Content content, IReadOnlyList<EventReportRestart> restarts) {
        static DateTime Day(EventReportRestart item) => (item.DownUtc ?? item.UpUtc)?.Date ?? EventAggregationEngine.NormalizeDateTimeUtc(item.Rows[0].TimeCreated).Date;
        DateTime[] days = Days(restarts.Select(Day), 14).ToArray();
        IGrouping<string, EventReportRestart>[] computers = restarts.GroupBy(static item => item.Computer, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(static group => group.Count(static item => !item.Planned)).ThenByDescending(static group => group.Count()).Take(MatrixRows).ToArray();
        content.Text("Red cells had at least one crash, reset or power loss.", Quiet);
        content.CountMatrix(matrix => {
            matrix.Title = "Restarts per computer and day";
            matrix.Density = Density.Compact;
            foreach (DateTime day in days) {
                matrix.Columns.Add(OneLine(day.ToString("d MMM", CultureInfo.InvariantCulture)));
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
