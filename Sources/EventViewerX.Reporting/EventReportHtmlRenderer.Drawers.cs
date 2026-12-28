using HtmlForgeX;
using static EventViewerX.Reporting.EventReportWording;

namespace EventViewerX.Reporting;

public static partial class EventReportHtmlRenderer {
    // Every drawer travels in the file; beyond this many, the lists link to the filtered table instead.
    private const int MaximumDrawers = 40;

    private static string PersonDrawer(string person) => "person-" + Slug(person) + "-" + StableSuffix(person);

    private static string LockoutDrawer(string account) => "lockout-" + Slug(account) + "-" + StableSuffix(account);

    // Two names can share a slug, and the ids have to be the same in every run so links to a saved report keep working.
    private static string StableSuffix(string value) {
        uint hash = 2166136261;
        foreach (char character in value.ToLowerInvariant()) {
            hash = unchecked((hash ^ character) * 16777619);
        }
        return hash.ToString("x8", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static void AddDrawers(App app, EventReportAnalysis analysis, IEnumerable<EventReportIssue> issues, IReadOnlyDictionary<EventReportIssue, string> names) {
        foreach (EventReportIssue issue in issues) {
            app.Drawer(issue.Id, issue.Title, drawer => RenderIssue(drawer, issue, names[issue]));
        }
        foreach (EventReportLockout lockout in analysis.Lockouts.Take(MaximumDrawers)) {
            app.Drawer(LockoutDrawer(lockout.Account), lockout.Account + " was locked out " + Times(lockout.Lockouts.Count), drawer => {
                // The lockouts page prints the same.
                drawer.Print = false;
                RenderLockout(drawer, lockout);
            });
        }
        ActionRow[] rows = ActionRows(analysis.Actions);
        foreach (KeyValuePair<string, ActionRow[]> person in People(rows).Take(MaximumDrawers)) {
            app.Drawer(PersonDrawer(person.Key), person.Key, drawer => {
                drawer.Print = false;
                RenderPerson(drawer, person.Key, person.Value);
            });
        }
    }

    private static void RenderIssue(Drawer drawer, EventReportIssue issue, string name) {
        drawer.Expandable = true;
        drawer.CopyForAi = true;
        drawer.Chip("Severity", Severity(issue.Severity), SeverityTone(issue.Severity));
        drawer.Chip("Area", issue.Area);
        string counted = IsDetection(issue) ? "finding" : "event";
        drawer.Chip(IsDetection(issue) ? "Findings" : "Events", Number(issue.Rows.Count));
        if (issue.Impact.Length > 0) {
            drawer.Section("Why it matters", section => section.Text(issue.Impact));
        }
        if (issue.LikelyCause.Length > 0) {
            drawer.Section("Likely cause", section => section.Text(issue.LikelyCause));
        }
        drawer.Section("What to do", section => {
            for (int index = 0; index < issue.NextSteps.Count; index++) {
                section.Text((issue.NextSteps.Count == 1 ? string.Empty : Number(index + 1) + ". ") + issue.NextSteps[index]);
            }
        });
        drawer.Section("Evidence", section => {
            section.Facts(facts => {
                facts.Fact("When", When(issue));
                facts.Fact(issue.Computers.Count > 1 ? "Computers" : "Computer", Where(issue));
                foreach (EventReportIssueFact fact in issue.Evidence) {
                    facts.Fact(fact.Label, fact.Value);
                }
            });
            section.Link(issue.Rows.Count == 1 ? "Show the " + counted : "Show all " + Number(issue.Rows.Count) + " " + counted + "s", IssueEvents(issue, name));
        });
    }

    private static void RenderLockout(Drawer drawer, EventReportLockout lockout) {
        drawer.Expandable = true;
        drawer.CopyForAi = true;
        drawer.Chip("Lockouts", Number(lockout.Lockouts.Count), lockout.Lockouts.Count > 1 ? Tone.Danger : Tone.Warning);
        drawer.Chip("Failed sign-ins", Number(lockout.Failures.Count));
        drawer.Chip("State", lockout.UnlockedAfter ? "Unlocked" : "Not unlocked", lockout.UnlockedAfter ? Tone.Success : Tone.Muted);
        drawer.Section("What to do", section => {
            section.Text(lockout.Sources.Count == 0
                ? "1. Find the source computer in the domain controller's failed sign-in events."
                : "1. Look on " + ShortName(lockout.Sources[0]) + " for a saved password of this account: services, scheduled tasks, mapped drives, browsers and phones.");
            section.Text("2. Remove or update the old password.");
            section.Text("3. Unlock the account. In the other order it locks again.");
        });
        if (lockout.Sources.Count > 0) {
            drawer.Section("Where the wrong passwords came from", section => section.Text(string.Join(", ", lockout.Sources.Take(8))));
        }
        drawer.Section("What happened", section => section.Timeline(timeline => {
            timeline.Label = "Lockout history of " + lockout.Account;
            timeline.Order = TimelineOrder.NewestFirst;
            timeline.DayHeadings = true;
            foreach ((DateTime at, string title, Tone tone, string? detail) in LockoutHistory(lockout)) {
                timeline.Entry(Utc(at), title, entry => {
                    entry.Tone = tone;
                    entry.Detail = detail;
                });
            }
        }));
    }

    /// <summary>The lockouts and unlocks, with the failed sign-ins before each of them counted once.</summary>
    private static IEnumerable<(DateTime At, string Title, Tone Tone, string? Detail)> LockoutHistory(EventReportLockout lockout) {
        (DateTime At, int Kind, EventReportRow Row)[] all = lockout.Failures.Select(static row => (Utc(row.TimeCreated).UtcDateTime, 0, row))
            .Concat(lockout.Lockouts.Select(static row => (Utc(row.TimeCreated).UtcDateTime, 1, row)))
            .Concat(lockout.Unlocks.Select(static row => (Utc(row.TimeCreated).UtcDateTime, 2, row)))
            .OrderBy(static item => item.Item1).ThenBy(static item => item.Item2).ToArray();
        var history = new List<(DateTime At, string Title, Tone Tone, string? Detail)>();
        int failures = 0;
        for (int index = 0; index < all.Length; index++) {
            (DateTime at, int kind, EventReportRow row) = all[index];
            if (kind == 0) {
                failures++;
                if (index + 1 < all.Length && all[index + 1].Kind == 0) {
                    continue;
                }
                history.Add((at, Plural(failures, "failed sign-in"), Tone.Warning,
                    EventIssueContext.Field(row, "WorkstationName", "IpAddress", "ClientAddress") is { } origin ? "Last one from " + origin : null));
                failures = 0;
            } else if (kind == 1) {
                string recorded = "recorded by " + string.Join(", ", lockout.RecordedOn(row).Select(ShortName));
                history.Add((at, "Locked out", Tone.Danger, LockoutSource(row) is { } source ? "From " + source + ", " + recorded : char.ToUpperInvariant(recorded[0]) + recorded.Substring(1)));
            } else {
                history.Add((at, "Unlocked", Tone.Success, EventIssueCatalog.Actor(row) is { } actor ? "By " + actor : null));
            }
        }
        return history.AsEnumerable().Reverse().Take(40);
    }

    private static void RenderPerson(Drawer drawer, string person, ActionRow[] rows) {
        int review = rows.Count(static row => row.Action.Concern != null);
        drawer.Expandable = true;
        drawer.Chip("Changes", Number(rows.Length));
        drawer.Chip("To review", Number(review), review > 0 ? Tone.Warning : Tone.Muted);
        drawer.Section("What they did", section => section.Distribution(distribution => {
            foreach (KeyValuePair<string, ActionRow[]> kind in Group(rows, static row => AreaTitle(row.Action.Area) + ": " + KindName(row.Action.Kind).ToLowerInvariant()).Take(8)) {
                distribution.Item(kind.Key, kind.Value.Length, item => item.Tone = KindTone(kind.Value[0].Action.Kind));
            }
        }));
        drawer.Section("Newest changes", section => {
            RenderFeed(section, rows.Take(15).ToArray(), AllActions, 15);
            section.Link("Show all " + Number(rows.Length) + " in the list", ActionsTarget(AllActions, "actor", person));
        });
    }
}
