using System.Globalization;
using HtmlForgeX;
using static EventViewerX.Reporting.EventReportWording;

namespace EventViewerX.Reporting;

public static partial class EventReportHtmlRenderer {
    private const string AllActions = "evx-actions";
    private const int FeedEntries = 6;
    private const int MatrixRows = 10;

    /// <summary>How one part of the environment is named on its page.</summary>
    private sealed class AreaPage {
        internal AreaPage(EventReportArea area, string title, string plural, string singular, Icon icon) {
            Area = area;
            Title = title;
            Plural = plural;
            Singular = singular;
            Icon = icon;
        }

        internal EventReportArea Area { get; }
        internal string Title { get; }
        internal string Plural { get; }
        internal string Singular { get; }
        internal Icon Icon { get; }
        internal string Id => Slug(Title);
        internal string Grid => "evx-" + Id;
    }

    private static readonly AreaPage[] Areas = {
        new(EventReportArea.Users, "Users", "accounts", "account", Icons.User),
        new(EventReportArea.Groups, "Groups", "groups", "group", Icons.Users),
        new(EventReportArea.Computers, "Computers", "computers", "computer", Icons.DeviceDesktop),
        new(EventReportArea.GroupPolicy, "Group Policy", "policies and links", "policy or link", Icons.Settings),
        new(EventReportArea.Directory, "OUs and other objects", "objects", "object", Icons.Sitemap),
        new(EventReportArea.Auditing, "Logs and auditing", "logs and policies", "log or policy", Icons.FileText)
    };

    private sealed class ActionRow {
        internal ActionRow(int index, EventReportAction action) {
            Key = RowKey(index);
            Action = action;
        }

        internal string Key { get; }
        internal EventReportAction Action { get; }
    }

    /// <summary>Everyone's changes in one place: who did what, the newest first, when, and the full list.</summary>
    private static void RenderChanges(AppPage page, EventReportAnalysis analysis) {
        ActionRow[] rows = ActionRows(analysis.Actions);
        EventReportAction[] review = analysis.Actions.Where(static action => action.Concern != null).ToArray();
        int people = People(rows).Length;
        page.Summary = Plural(rows.Length, "change") + " by " + Plural(people, "person or service", "people and services") + "."
            + (review.Length == 0 ? " None of them stands out." : " " + Number(review.Length) + (review.Length == 1 ? " deserves" : " deserve") + " a second look.");
        page.Tabs(tabs => {
            tabs.Id = "changes-tabs";
            tabs.Label = "Changes";
            tabs.Tab("Who did what", tab => {
                tab.Badge = Number(people);
                tab.Text("Choose a number to list those changes, or a name below to see everything that person did.", Quiet);
                RenderPeopleMatrix(tab, rows);
                RenderPeople(tab, rows);
            });
            if (review.Length > 0) {
                tabs.Tab("To review", tab => {
                    tab.Badge = Number(review.Length);
                    tab.BadgeTone = Tone.Warning;
                    RenderReview(tab, rows.Where(static row => row.Action.Concern != null), AllActions);
                });
            }
            tabs.Tab("Newest first", tab => RenderFeed(tab, rows, AllActions, 30));
            tabs.Tab("When", tab => RenderHours(tab, analysis.Actions.Select(static action => action.TimeUtc), "changes"));
            tabs.Tab("All changes", tab => {
                tab.Badge = Number(rows.Length);
                RenderActionGrid(tab, AllActions, "All changes", rows, area: null);
            });
        });
    }

    /// <summary>One part of the environment: what changed, by whom, what stands out, and the full list.</summary>
    private static void RenderArea(AppPage page, AreaPage area, EventReportAnalysis analysis) {
        ActionRow[] rows = ActionRows(analysis.Actions.Where(action => action.Area == area.Area));
        ActionRow[] review = rows.Where(static row => row.Action.Concern != null).ToArray();
        KeyValuePair<string, ActionRow[]>[] people = People(rows);
        KeyValuePair<string, ActionRow[]>[] targets = Group(rows, static row => row.Action.Target);
        page.Summary = Plural(rows.Length, "change") + " to " + Plural(targets.Length, area.Singular, area.Plural) + " by " + Plural(people.Length, "person or service", "people and services") + "."
            + (review.Length == 0 ? string.Empty : " Look at this first: " + ByRisk(review).First().Action.Summary + ".");
        page.KpiStrip(kpis => {
            kpis.Kpi("To review", Number(review.Length), kpi => {
                kpi.Lead = review.Length > 0;
                kpi.Tone = review.Length > 0 ? Tone.Warning : Tone.Success;
                kpi.Detail = review.Length == 0 ? "nothing stands out" : "can weaken security or lose data";
                kpi.Target = review.Length == 0 ? null : DatasetView.ViewTarget(area.Grid, "review");
            });
            foreach (IGrouping<EventReportActionKind, ActionRow> kind in rows.GroupBy(static row => row.Action.Kind)
                         .OrderByDescending(static group => group.Count()).ThenBy(static group => group.Key).Take(4)) {
                kpis.Kpi(KindName(kind.Key), Number(kind.Count()), kpi => kpi.Target = ActionsTarget(area.Grid, "kind", KindName(kind.Key)));
            }
        });
        page.Tabs(tabs => {
            tabs.Id = area.Id + "-tabs";
            tabs.Label = area.Title;
            tabs.Tab("Overview", tab => tab.Columns(columns => columns
                .Column(main => {
                    main.Span = 8;
                    main.Section("Newest changes", section => RenderFeed(section, rows, area.Grid, FeedEntries));
                })
                .Column(aside => {
                    aside.Span = 4;
                    aside.Section("What was done", section => RenderBars(section, Group(rows, static row => KindName(row.Action.Kind)), area.Grid, "kind"));
                    aside.Section("By whom", section => RenderBars(section, people, area.Grid, "actor"));
                })));
            if (review.Length > 0) {
                tabs.Tab("To review", tab => {
                    tab.Badge = Number(review.Length);
                    tab.BadgeTone = Tone.Warning;
                    RenderReview(tab, review, area.Grid);
                });
            }
            if (area.Area == EventReportArea.Groups && analysis.AccessPeriods.Count > 0) {
                tabs.Tab("Who got access", tab => RenderAccess(tab, analysis.AccessPeriods));
            }
            if (targets.Length > 1) {
                tabs.Tab("By " + area.Singular, tab => {
                    tab.Badge = Number(targets.Length);
                    RenderTargetMatrix(tab, area, rows, targets);
                });
            }
            tabs.Tab("All changes", tab => {
                tab.Badge = Number(rows.Length);
                RenderActionGrid(tab, area.Grid, area.Title, rows, area.Area);
            });
        });
    }

    private static ActionRow[] ActionRows(IEnumerable<EventReportAction> actions) => actions.Select(static (action, index) => new ActionRow(index, action)).ToArray();

    private static string Actor(EventReportAction action) => action.Actor ?? "Not recorded";

    private static KeyValuePair<string, ActionRow[]>[] People(IEnumerable<ActionRow> rows) => Group(rows, static row => Actor(row.Action));

    private static KeyValuePair<string, ActionRow[]>[] Group(IEnumerable<ActionRow> rows, Func<ActionRow, string> key) => rows
        .GroupBy(key, StringComparer.OrdinalIgnoreCase)
        .Select(static group => new KeyValuePair<string, ActionRow[]>(group.Key, group.ToArray()))
        .OrderByDescending(static item => item.Value.Length).ThenBy(static item => item.Key, StringComparer.OrdinalIgnoreCase).ToArray();

    private static string ActionsTarget(string grid, string column, string value) =>
        DatasetView.ViewTarget(grid, AllView, target => target.Filter(column, FilterOperator.Equal, value));

    private static void RenderBars(Content content, KeyValuePair<string, ActionRow[]>[] groups, string grid, string column) => content.Distribution(distribution => {
        foreach (KeyValuePair<string, ActionRow[]> group in groups.Take(8)) {
            distribution.Item(group.Key, group.Value.Length, item => {
                item.Tone = column == "kind" ? KindTone(group.Value[0].Action.Kind) : Tone.Neutral;
                item.Target = ActionsTarget(grid, column, group.Key);
            });
        }
    });

    private static void RenderFeed(Content content, ActionRow[] rows, string grid, int maximum) {
        content.Timeline(timeline => {
            timeline.Label = "Newest changes";
            timeline.Order = TimelineOrder.NewestFirst;
            timeline.DayHeadings = true;
            foreach (ActionRow row in rows.Take(maximum)) {
                EventReportAction action = row.Action;
                timeline.Entry(Utc(action.TimeUtc), action.Summary, entry => {
                    entry.Kind = KindName(action.Kind);
                    entry.Tone = action.Concern == null ? KindTone(action.Kind) : Tone.Warning;
                    entry.Actor = Actor(action);
                    entry.Detail = action.Concern;
                    // "Linked" and "Unlinked" already say it.
                    if (action.Kind is not (EventReportActionKind.Linked or EventReportActionKind.Unlinked) || action.After is not (null or "Linked")) {
                        entry.Before = action.Before;
                        entry.After = action.After;
                    }
                    entry.Target = DatasetView.RecordTarget(grid, row.Key);
                });
            }
        });
        if (rows.Length > maximum) {
            content.Link("Show all " + Number(rows.Length) + " changes", DatasetView.ViewTarget(grid, AllView));
        }
    }

    private static void RenderReview(Content content, IEnumerable<ActionRow> rows, string grid) => content.Queue(queue => {
        queue.KeepOrder = true;
        queue.Ranked = false;
        queue.Visible = 10;
        foreach (ActionRow row in ByRisk(rows)) {
            EventReportAction action = row.Action;
            queue.Item(action.Summary, item => {
                item.Detail = action.Concern!;
                item.Tone = ReviewWeight(action) > 2 ? Tone.Danger : Tone.Warning;
                item.Status = ReviewWeight(action) > 2 ? "Check first" : "Check";
                item.Badge = AreaTitle(action.Area);
                item.BadgeTone = Tone.Muted;
                item.Fact("By", Actor(action));
                item.Fact("When", Time(action.TimeUtc) + " UTC");
                item.Action = new NextStep { Label = "Details", Target = DatasetView.RecordTarget(grid, row.Key) };
            });
        }
    });

    private static IEnumerable<ActionRow> ByRisk(IEnumerable<ActionRow> rows) =>
        rows.OrderByDescending(static row => ReviewWeight(row.Action)).ThenByDescending(static row => row.Action.TimeUtc);

    private static void RenderPeopleMatrix(Content content, ActionRow[] rows) {
        KeyValuePair<string, ActionRow[]>[] people = People(rows).Take(MatrixRows).ToArray();
        AreaPage[] areas = Areas.Where(area => rows.Any(row => row.Action.Area == area.Area)).ToArray();
        content.CountMatrix(matrix => {
            matrix.Title = "Changes per person and area";
            matrix.Shading = CountShading.Count;
            foreach (AreaPage area in areas) {
                matrix.Columns.Add(area.Title);
            }
            for (int row = 0; row < people.Length; row++) {
                matrix.Rows.Add(people[row].Key);
                for (int column = 0; column < areas.Length; column++) {
                    int count = people[row].Value.Count(item => item.Action.Area == areas[column].Area);
                    if (count == 0) {
                        continue;
                    }
                    string person = people[row].Key;
                    string area = areas[column].Title;
                    matrix.Cell(row, column, count, cell => cell.Target = DatasetView.ViewTarget(AllActions, AllView, target => {
                        target.Filter("actor", FilterOperator.Equal, person);
                        target.Filter("area", FilterOperator.Equal, area);
                    }));
                }
            }
        });
    }

    private static void RenderPeople(Content content, ActionRow[] rows) => content.Section("People", section => section.StatusList(list => {
        foreach (KeyValuePair<string, ActionRow[]> person in People(rows).Take(MaximumDrawers)) {
            int review = person.Value.Count(static row => row.Action.Concern != null);
            list.Status(person.Key, review == 0 ? "Nothing stands out" : Number(review) + " to review", status => {
                status.Tone = review == 0 ? Tone.Muted : Tone.Warning;
                status.Detail = Plural(person.Value.Length, "change") + ", last " + Time(person.Value[0].Action.TimeUtc) + " UTC";
                status.Target = "#" + PersonDrawer(person.Key);
            });
        }
    }));

    private static void RenderTargetMatrix(Content content, AreaPage area, ActionRow[] rows, KeyValuePair<string, ActionRow[]>[] targets) {
        EventReportActionKind[] kinds = rows.Select(static row => row.Action.Kind).Distinct().OrderBy(static kind => kind).ToArray();
        if (targets.Length > MatrixRows) {
            content.Text($"The {MatrixRows} with the most changes, of {Number(targets.Length)}.", Quiet);
        }
        content.CountMatrix(matrix => {
            matrix.Title = "What changed on each " + area.Singular;
            matrix.Shading = CountShading.Count;
            foreach (EventReportActionKind kind in kinds) {
                matrix.Columns.Add(KindName(kind));
            }
            for (int row = 0; row < Math.Min(MatrixRows, targets.Length); row++) {
                string name = targets[row].Key;
                matrix.Rows.Add(name);
                for (int column = 0; column < kinds.Length; column++) {
                    ActionRow[] cells = targets[row].Value.Where(item => item.Action.Kind == kinds[column]).ToArray();
                    if (cells.Length == 0) {
                        continue;
                    }
                    string kind = KindName(kinds[column]);
                    matrix.Cell(row, column, cells.Length, cell => {
                        int review = cells.Count(static item => item.Action.Concern != null);
                        if (review > 0) {
                            cell.Tone = Tone.Warning;
                            cell.Note = Number(review) + " to review";
                        }
                        cell.Target = DatasetView.ViewTarget(area.Grid, AllView, target => {
                            target.Filter("target", FilterOperator.Equal, name);
                            target.Filter("kind", FilterOperator.Equal, kind);
                        });
                    });
                }
            }
        });
    }

    private static void RenderAccess(Content content, IReadOnlyList<EventReportAccessPeriod> periods) {
        KeyValuePair<int, EventReportAccessPeriod>[] rows = periods.Select(static (period, index) => new KeyValuePair<int, EventReportAccessPeriod>(index, period)).ToArray();
        ReportDataset<KeyValuePair<int, EventReportAccessPeriod>> dataset = ReportDataset.Create("access", rows, static columns => {
            columns.KeySelector = static item => RowKey(item.Key);
            columns.Column("member", static item => item.Value.Member, static column => {
                column.Label = "Member";
                column.RowHeader = true;
            });
            columns.Column("group", static item => item.Value.Group, static column => column.Label = "Group");
            columns.Column("state", static item => item.Value.Removed == null
                    ? ReportCell.Toned("Still a member", item.Value.Concern == null ? Tone.Info : Tone.Danger)
                    : item.Value.Added == null ? ReportCell.Toned("Removed", Tone.Muted) : ReportCell.Toned("Temporary", item.Value.Concern == null ? Tone.Muted : Tone.Warning),
                static column => column.Label = "Result");
            columns.Column("length", static item => item.Value.Duration is { } duration ? Length(duration) : null, static column => column.Label = "Had access for");
            columns.Column("added", static item => item.Value.Added == null ? (DateTimeOffset?)null : Utc(item.Value.Added.TimeUtc), static column => column.Label = "Added");
            columns.Column("addedBy", static item => item.Value.Added?.Actor, static column => column.Label = "Added by");
            columns.Column("removed", static item => item.Value.Removed == null ? (DateTimeOffset?)null : Utc(item.Value.Removed.TimeUtc), static column => column.Label = "Removed");
            columns.Column("removedBy", static item => item.Value.Removed?.Actor, static column => column.Label = "Removed by");
            columns.Column("note", static item => item.Value.Added?.Concern, static column => Hide(column, "Why it matters"));
        });
        dataset.PrintRows = PrintedEvents;
        content.Text("Each addition is matched with its removal, so short-lived access stands out. Memberships that didn't change aren't listed.", Quiet);
        content.Grid(dataset, static view => {
            view.Id = "evx-access";
            view.Label = "Group access";
            view.TimeZone = GridTimeZone.Utc;
            view.Exports = GridExports.Office;
            view.OpenOnClick = true;
            view.Height = GridHeight.UpTo(GridPixels);
            view.DrawerStatus = "state";
        });
    }

    /// <summary>Every day from the first to the last time, quiet days included, limited to the newest ones.</summary>
    private static IEnumerable<DateTime> Days(IEnumerable<DateTime> times, int maximum) {
        DateTime[] all = times.Select(static time => time.Date).ToArray();
        DateTime last = all.Max();
        int count = Math.Min(maximum, (int)(last - all.Min()).TotalDays + 1);
        return Enumerable.Range(0, count).Select(day => last.AddDays(day - count + 1));
    }

    /// <summary>Day by hour: work outside the usual hours shows as its own cells.</summary>
    private static void RenderHours(Content content, IEnumerable<DateTime> times, string what) {
        DateTime[] all = times.ToArray();
        DateTime[] days = Days(all, 14).Reverse().ToArray();
        content.CountMatrix(matrix => {
            matrix.Title = "When the " + what + " happened";
            matrix.Shading = CountShading.Count;
            for (int hour = 0; hour < 24; hour += 2) {
                matrix.Columns.Add(hour.ToString("00", CultureInfo.InvariantCulture) + "–" + (hour + 2).ToString("00", CultureInfo.InvariantCulture));
            }
            for (int row = 0; row < days.Length; row++) {
                matrix.Rows.Add(days[row].ToString("ddd d MMM", CultureInfo.InvariantCulture));
                foreach (IGrouping<int, DateTime> hour in all.Where(time => time.Date == days[row]).GroupBy(static time => time.Hour / 2)) {
                    matrix.Cell(row, hour.Key, hour.Count());
                }
            }
        });
        content.Text(Days(all, int.MaxValue).Count() > 14 ? "Hours are in UTC. The last 14 days are shown." : "Hours are in UTC.", Quiet);
    }

    private static void RenderActionGrid(Content content, string id, string label, ActionRow[] rows, EventReportArea? area) {
        bool values = rows.Any(static row => row.Action.Before != null || row.Action.After != null);
        ReportDataset<ActionRow> dataset = ReportDataset.Create(id + "-data", rows, columns => {
            columns.KeySelector = static row => row.Key;
            columns.Column("time", static row => Utc(row.Action.TimeUtc), static column => {
                column.Label = "Time";
                column.Section = "What happened";
            });
            columns.Column("kind", static row => ReportCell.Toned(KindName(row.Action.Kind), KindTone(row.Action.Kind)), static column => {
                column.Label = "Action";
                column.Section = "What happened";
            });
            columns.Column("summary", static row => row.Action.Summary, static column => {
                column.Label = "What happened";
                column.RowHeader = true;
                column.Wrap = true;
                column.MaxLines = 2;
                column.Section = "What happened";
                // The drawer lists the parts of the sentence one by one.
                column.ShowInDrawer = false;
            });
            columns.Column("target", static row => row.Action.Target, column => {
                Hide(column, area switch {
                    EventReportArea.Users => "Account",
                    EventReportArea.Groups => "Group",
                    EventReportArea.Computers => "Computer",
                    EventReportArea.GroupPolicy => "Policy or location",
                    _ => "Object"
                });
                column.Section = "What happened";
            });
            columns.Column("member", static row => row.Action.Member, column => {
                Hide(column, area switch {
                    EventReportArea.Groups => "Member",
                    EventReportArea.GroupPolicy => "Linked policy",
                    _ => "Member or policy"
                });
                column.Section = "What happened";
            });
            columns.Column("setting", static row => row.Action.Setting, static column => {
                Hide(column, "Setting");
                column.Section = "What happened";
            });
            columns.Column("before", static row => row.Action.Before, column => {
                column.Label = "Before";
                column.Wrap = true;
                column.MaxLines = 2;
                column.Section = "What happened";
                column.Hidden = !values;
            });
            columns.Column("after", static row => row.Action.After, column => {
                column.Label = "After";
                column.Wrap = true;
                column.MaxLines = 2;
                column.Section = "What happened";
                column.Hidden = !values;
            });
            columns.Column("actor", static row => Actor(row.Action), static column => {
                column.Label = "By";
                column.Section = "Who and where";
            });
            columns.Column("concern", static row => row.Action.Concern, static column => {
                Hide(column, "Why it matters");
                column.Section = "What happened";
            });
            columns.Column("review", static row => row.Action.Concern == null ? "No" : "Yes", static column => {
                Hide(column, "To review");
                column.ShowInDrawer = false;
            });
            columns.Column("area", static row => AreaTitle(row.Action.Area), column => {
                column.Label = "Area";
                column.Hidden = area != null;
                column.Print = false;
                column.Section = "Who and where";
            });
            columns.Column("computer", static row => Text(row.Action.Computer), static column => {
                Hide(column, "Recorded by");
                column.Section = "Who and where";
            });
            columns.Column("path", static row => row.Action.TargetPath, static column => {
                Hide(column, "Directory path");
                column.Section = "Who and where";
            });
            columns.Column("events", static row => EventList(row.Action.Rows), static column => {
                Hide(column, "Windows events");
                column.Section = "Evidence";
            });
            columns.Column("values", static row => Text(Recorded(row.Action.Rows[0])), static column => {
                Hide(column, "Recorded values");
                column.Section = "Evidence";
            });
        });
        dataset.PrintRows = PrintedEvents;
        content.Grid(dataset, view => {
            view.Id = id;
            view.Label = label;
            view.TimeZone = GridTimeZone.Utc;
            view.Exports = GridExports.Office;
            view.OpenOnClick = true;
            view.RecordLinks = true;
            view.DrawerStatus = "kind";
            view.Height = GridHeight.UpTo(GridPixels);
            view.SuggestedView(AllView, "All changes", static suggested => {
                suggested.Default = true;
                suggested.SortBy("time", SortDirection.Descending);
            });
            if (rows.Any(static row => row.Action.Concern != null)) {
                view.SuggestedView("review", "To review", static suggested => {
                    suggested.Filter("review", FilterOperator.Equal, "Yes");
                    suggested.SortBy("time", SortDirection.Descending);
                });
            }
        });
    }

    /// <summary>"4738 and 5136 (2)", so a reader can find them in Event Viewer.</summary>
    private static string EventList(IReadOnlyList<EventReportRow> rows) => string.Join(", ", rows.GroupBy(static row => row.EventId).OrderBy(static group => group.Key)
        .Select(static group => group.Key.ToString(CultureInfo.InvariantCulture) + (group.Count() > 1 ? " (" + Number(group.Count()) + ")" : string.Empty)
            + (group.First().RecordId is { } record ? ", record " + record.ToString(CultureInfo.InvariantCulture) : string.Empty)));

    private static string AreaTitle(EventReportArea area) => Areas.First(item => item.Area == area).Title;

    private static string KindName(EventReportActionKind kind) => kind switch {
        EventReportActionKind.PasswordReset => "Password reset",
        EventReportActionKind.PasswordChanged => "Password changed",
        EventReportActionKind.MemberAdded => "Member added",
        EventReportActionKind.MemberRemoved => "Member removed",
        _ => kind.ToString()
    };

    private static Tone KindTone(EventReportActionKind kind) => kind switch {
        EventReportActionKind.Created or EventReportActionKind.MemberAdded or EventReportActionKind.Linked or EventReportActionKind.Enabled => Tone.Success,
        EventReportActionKind.Deleted or EventReportActionKind.Cleared => Tone.Danger,
        EventReportActionKind.Disabled or EventReportActionKind.MemberRemoved or EventReportActionKind.Unlinked or EventReportActionKind.PasswordReset => Tone.Warning,
        _ => Tone.Info
    };

    /// <summary>"2 days 4 hours", "35 minutes".</summary>
    private static string Length(TimeSpan duration) => duration.TotalDays >= 1
            ? Plural((long)duration.TotalDays, "day") + (duration.Hours == 0 ? string.Empty : " " + Plural(duration.Hours, "hour"))
        : duration.TotalHours >= 1 ? Plural((long)duration.TotalHours, "hour") + (duration.Minutes == 0 ? string.Empty : " " + Plural(duration.Minutes, "minute"))
        : duration.TotalMinutes >= 1 ? Plural((long)duration.TotalMinutes, "minute")
        : "under a minute";
}
