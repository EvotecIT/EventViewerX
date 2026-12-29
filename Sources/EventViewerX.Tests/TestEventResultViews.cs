using System.Runtime.CompilerServices;
using System.Xml.Linq;
using ConsoleMonster;
using ConsoleMonster.Capabilities;
using EventViewerX.Presentation;
using EventViewerX.Reporting;
using Xunit;

namespace EventViewerX.Tests;

/// <summary>What a command found has to be visible without asking for more, both at the prompt and in a file.</summary>
public class TestEventResultViews {
    private static readonly Dictionary<string, (object Result, string[] Visible)> Cases = new() {
        ["log"] = (ResultSamples.Log(), new[] { "Security", "Enabled", "96 MB", "128 MB", "Overwrite" }),
        ["disabled log"] = (ResultSamples.Log("Setup", enabled: false), new[] { "Setup", "Disabled" }),
        ["readable log"] = (ResultSamples.Probe(), new[] { "Security", "Readable" }),
        ["missing log"] = (ResultSamples.Probe("Missing", EventLogProbeStatus.LogNotFound, "The log does not exist."), new[] { "Missing", "Log not found", "The log does not exist." }),
        ["ready"] = (ResultSamples.Readiness(true), new[] { "Ready", "ADUserLogonFailed", "Audit Logon records failures." }),
        ["not ready"] = (ResultSamples.Readiness(false), new[] { "Not ready", "Fail", "AuditPolicy", "Turn on failure auditing for Audit Logon." }),
        ["collector"] = (ResultSamples.Collector(), new[] { "Not ready", "Event Collector service", "Not running" }),
        ["working computer"] = (ResultSamples.ForwardingChecks()[0], new[] { "DC01.contoso.example", "Working" }),
        ["forwarding computer"] = (ResultSamples.ForwardingOverview()[0], new[] { "wec01.contoso.example", "Working", "Logons, Changes" }),
        ["computer without collector"] = (ResultSamples.ForwardingOverview()[1], new[] { "DC02.contoso.example", "Not set up" }),
        ["silent computer"] = (ResultSamples.ForwardingChecks()[1], new[] { "Problem", "may not read the Security log", "Enable-EVXForwarding" }),
        ["targets"] = (ResultSamples.Targets(), new[] { "Incomplete", "branch.contoso.example", "The server is not operational.", "DC02.contoso.example" }),
        ["subscription"] = (ResultSamples.Subscription(), new[] { "Domain controllers", "Active", "ForwardedEvents" }),
        ["watcher"] = (ResultSamples.Watcher(), new[] { "sign-ins", "Running", "Security", "4625, 4740" }),
        ["pack"] = (EventDetectionCatalog.GetBuiltInPacks()[0], new[] { "eventviewerx.eventing-integrity", "1.0.0", "MIT" }),
        ["pack coverage"] = (EventDetectionCatalog.GetBuiltInPacks()[0].GetCoverage(), new[] { "eventviewerx.eventing-integrity", "Security" }),
        ["pack comparison"] = (ResultSamples.Comparison(), new[] { "Changed", "contoso.identity", "CONTOSO-0004" }),
        ["passed test"] = (ResultSamples.PackTest("Sign-in", passed: true), new[] { "Passed", "Sign-in" }),
        ["failed test"] = (ResultSamples.PackTest("Lockout", passed: false), new[] { "Failed", "Lockout", "CONTOSO-0002" }),
        ["Sigma"] = (ResultSamples.Sigma(), new[] { "Some rules can run", "1 of 2 Sigma rules can run", "Service installed by a user", "Encoded command line", "process_creation" }),
        ["provider definition"] = (ResultSamples.Validation(), new[] { "Not valid", "Events[1].Id", "Event 100 is defined twice." }),
        ["healthy store"] = (ResultSamples.Store(true), new[] { "Healthy", "214 MB" }),
        ["damaged store"] = (ResultSamples.Store(false), new[] { "Damaged", "row 12 missing" }),
        ["backup"] = (ResultSamples.Backup(), new[] { "events.db", "214 MB" }),
        ["retention"] = (ResultSamples.Retention(), new[] { "214 MB", "96 MB", "compacted" }),
        ["forwarding"] = (ResultSamples.Forwarding(), new[] { "Not all delivered", "siem.contoso.example" }),
        ["script"] = (ResultSamples.Script(), new[] { "2 of 3 parts", "Get-Service -Name Spooler" }),
        ["diagnostic log"] = (ResultSamples.Diagnostics(), new[] { "Complete", "Installation failed with exit code 1603." }),
        ["checkpoint"] = (ResultSamples.Checkpoint(), new[] { "positions.json", "Reading starts from the beginning." }),
        ["policy"] = (ResultSamples.Policy(), new[] { "Security", "Partly applied" }),
        ["requirement"] = (EventRequirementCatalog.GetRequirement(EventType.ADUserLogonFailed), new[] { "ADUserLogonFailed", "Security", "Audit Logon (failure)" }),
        ["contract"] = (EventAnalysisContractCatalog.Get(EventAnalysisContractKind.Finding), new[] { "Finding", "finding.schema.json" })
    };

    public static IEnumerable<object[]> Names => Cases.Keys.Select(static name => new object[] { name });

    [Theory]
    [MemberData(nameof(Names))]
    public void TheAnswerIsVisibleAtThePromptAndInAFile(string name) => AssertVisible(Cases[name].Result, Cases[name].Visible);

    [Fact]
    public void AnInvestigationShowsWhatItCovers() {
        string path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try {
            AssertVisible(ResultSamples.Investigation(path), "Incomplete", "2026-03-1", "The oldest events were already overwritten.");
        } finally {
            Directory.Delete(path, recursive: true);
        }
    }

    [Fact]
    public void TimesAreLocalInFilesAndSaySoByNotSayingUtc() {
        string file = Redirected(ResultSamples.Stored());

        Assert.Contains(new DateTime(2026, 3, 14, 12, 0, 0, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), file);
        Assert.Contains("The Print Spooler service entered the running state.", file);
        Assert.DoesNotContain("Utc", file);
    }

    [Fact]
    public void AStoredTypeThatIsANumberIsNoBuiltInType() {
        EventReportRow row = ResultSamples.Stored();
        row.Type = "1";

        string shown = Render(EventConsoleViews.Stored(new[] { row }));

        Assert.DoesNotContain(EventReportSectionSchema.FromType((EventType)1).DisplayName, shown);
    }

    [Fact]
    public void AListOfTestsCountsWhatPassedAndShowsWhatFailed() {
        object[] tests = Enumerable.Range(1, 178).Select(static id => (object)ResultSamples.PackTest("Good " + id, true))
            .Append(ResultSamples.PackTest("Lockout", false)).ToArray();

        string text = Render(EventConsoleViews.Results(tests));

        Assert.Contains("178 passed", text);
        Assert.Contains("1 failed", text);
        Assert.Contains("Lockout", text);
        Assert.DoesNotContain("Good 1", text);
    }

    [Fact]
    public void ALongListSaysHowManyRowsAreLeftOut() {
        object[] logs = Enumerable.Range(1, EventConsoleViews.RowLimit + 4).Select(static id => (object)ResultSamples.Probe("Log " + id)).ToArray();

        string text = Render(EventConsoleViews.Results(logs));

        Assert.Contains("+4 more", text);
        // All come from one computer, so the title names it once.
        Assert.Single(text.Split('\n'), static line => line.Contains("DC01"));
    }

    private static void AssertVisible(object result, params string[] visible) {
        string prompt = OneLine(Render(EventConsoleViews.Results(new[] { result })));
        string file = OneLine(Redirected(result));

        Assert.All(visible, text => Assert.Contains(text, prompt));
        Assert.All(visible, text => Assert.Contains(text, file));
    }

    private static string Render(ConsoleMonster.Layout.IWidget view) =>
        Terminal.Render(view, TerminalProfile.Fixed(200, 60, ColorDepth.None, mode: OutputMode.Plain)).ToPlainText();

    /// <summary>The labels and values that the format file of the module selects.</summary>
    private static string Redirected(object result) {
        XElement view = XDocument.Load(FormatFile()).Descendants("View").Single(item => item.Element("Name")!.Value == result.GetType().FullName);
        IEnumerable<string> values = view.Descendants().Where(static item => item.Name.LocalName is "PropertyName" or "ScriptBlock" && item.Parent!.Name != "ItemSelectionCondition")
            .Select(item => item.Name == "PropertyName" ? Property(result, item.Value) : EventResultText.Get(result, item.Value.Split('\'')[1]));
        return string.Join("\n", view.Descendants("Label").Select(static label => label.Value).Concat(values));
    }

    private static string Property(object result, string name) {
        object? value = result.GetType().GetProperty(name)!.GetValue(result);
        return value is System.Collections.IEnumerable items and not string ? string.Join(", ", items.Cast<object?>()) : value?.ToString() ?? string.Empty;
    }

    private static string FormatFile([CallerFilePath] string source = "") =>
        Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "Module", "PSEventViewer.Format.ps1xml");

    private static string OneLine(string text) => string.Join(" ", text.Split(new[] { ' ', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
}
