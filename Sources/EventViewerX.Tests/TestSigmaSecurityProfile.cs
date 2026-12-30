using EventViewerX.Native;
using EventViewerX.Sigma;
using Xunit;

namespace EventViewerX.Tests;

public sealed class TestSigmaSecurityProfile {
    private const string PowerShellPath = @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe";
    private const string WordPath = @"C:\Program Files\Microsoft Office\root\Office16\WINWORD.EXE";

    [Fact]
    public void ProcessCreationRuleSelectsTheSecurityEvent() {
        SigmaCompilationResult result = Compile("""
              selection:
                Image|endswith: '\powershell.exe'
              condition: selection
            """);

        EventDetectionRuleDefinition definition = Assert.Single(result.Rules).Definition;
        Assert.True(result.IsSupported);
        Assert.Equal(new[] { "Security" }, definition.Channels);
        Assert.Equal(new[] { "Microsoft-Windows-Security-Auditing" }, definition.Providers);
        Assert.Equal(new[] { 4688 }, definition.EventIds);
    }

    [Fact]
    public void MatchesOnlyWhenImageParentAndCommandLineAllMatch() {
        EventDetectionPlan plan = Compile("""
              selection:
                Image|endswith: '\powershell.exe'
                ParentImage|endswith: '\winword.exe'
                CommandLine|contains: ' -enc '
              condition: selection
            """).CompilePlan();

        Assert.True(Matches(plan, Process(PowerShellPath, "powershell.exe -enc AAAA", WordPath)));
        Assert.False(Matches(plan, Process(PowerShellPath, "powershell.exe -File a.ps1", WordPath)));
        Assert.False(Matches(plan, Process(PowerShellPath, "powershell.exe -enc AAAA", @"C:\Windows\explorer.exe")));
        Assert.False(Matches(plan, Process(@"C:\Windows\System32\cmd.exe", "cmd.exe -enc AAAA", WordPath)));
        Assert.False(Matches(plan, Process(PowerShellPath, "powershell.exe -enc AAAA", WordPath, eventId: 4689)));
    }

    [Theory]
    [InlineData("svchost.exe", true)]
    [InlineData("svchost.exe -k netsvcs", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ExclusionNeedsARecordedCommandLine(string? commandLine, bool expected) {
        EventDetectionPlan plan = Compile("""
              selection:
                Image|endswith: '\svchost.exe'
              filter:
                CommandLine|contains: '-k '
              condition: selection and not filter
            """).CompilePlan();

        Assert.Equal(expected, Matches(plan, Process(@"C:\Temp\svchost.exe", commandLine, WordPath)));
    }

    [Theory]
    [InlineData(@"C:\Windows\explorer.exe", true)]
    [InlineData(@"C:\Windows\System32\services.exe", false)]
    [InlineData("-", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ExclusionNeedsARecordedParent(string? parent, bool expected) {
        EventDetectionPlan plan = Compile("""
              selection:
                Image|endswith: '\svchost.exe'
              filter_parent:
                ParentImage|endswith: '\services.exe'
              filter_empty:
                ParentImage:
                  - ''
                  - '-'
              filter_null:
                ParentImage: null
              condition: selection and not 1 of filter_*
            """).CompilePlan();

        Assert.Equal(expected, Matches(plan, Process(@"C:\Temp\svchost.exe", "svchost.exe", parent)));
    }

    [Fact]
    public void ExclusionOverSeveralFieldsAppliesWhenOneRecordedFieldDecidesIt() {
        EventDetectionPlan plan = Compile("""
              selection:
                Image|endswith: '\tool.exe'
              filter:
                ParentImage|endswith: '\services.exe'
                CommandLine|contains: '-service'
              condition: selection and not filter
            """).CompilePlan();

        // The parent alone proves that the exclusion does not apply.
        Assert.True(Matches(plan, Process(@"C:\Temp\tool.exe", "", @"C:\Windows\explorer.exe")));
        // The parent fits the exclusion and the command line is unknown.
        Assert.False(Matches(plan, Process(@"C:\Temp\tool.exe", "", @"C:\Windows\System32\services.exe")));
        Assert.True(Matches(plan, Process(@"C:\Temp\tool.exe", "tool.exe", @"C:\Windows\System32\services.exe")));
    }

    [Fact]
    public void AlternativeWithRecordedDataStillMatchesWithoutACommandLine() {
        EventDetectionPlan plan = Compile("""
              by_image:
                Image|endswith: '\mimikatz.exe'
              by_command:
                CommandLine|contains: 'sekurlsa::'
              condition: 1 of by_*
            """).CompilePlan();

        Assert.True(Matches(plan, Process(@"C:\Temp\mimikatz.exe", null, null)));
        Assert.True(Matches(plan, Process(@"C:\Temp\a.exe", "a.exe sekurlsa::logonpasswords", null)));
        Assert.False(Matches(plan, Process(@"C:\Temp\a.exe", null, null)));
    }

    [Theory]
    [InlineData("CommandLine|re: '^$'")]
    [InlineData("CommandLine: '*'")]
    [InlineData("CommandLine|exists: true")]
    public void PatternsThatAcceptEmptyTextNeedARecordedValue(string selector) {
        EventDetectionPlan plan = Compile("  selection:\n    Image|endswith: '\\a.exe'\n    " + selector + "\n  condition: selection\n").CompilePlan();

        Assert.False(Matches(plan, Process(@"C:\Temp\a.exe", "", null)));
        Assert.False(Matches(plan, Process(@"C:\Temp\a.exe", null, null)));
    }

    [Theory]
    [InlineData("CommandLine: ''")]
    [InlineData("CommandLine: null")]
    [InlineData("CommandLine|exists: false")]
    public void LookingForAnEmptyFieldIsRejected(string selector) {
        SigmaCompilationResult result = Compile("  selection:\n    Image|endswith: '\\a.exe'\n    " + selector + "\n  condition: selection\n");

        Assert.False(result.IsSupported);
        Assert.Equal("EVXSIGMA027", Assert.Single(result.Diagnostics).Code);
    }

    [Theory]
    [InlineData("High", "S-1-16-12288", true)]
    [InlineData("high", "S-1-16-12288", true)]
    [InlineData("S-1-16-12288", "S-1-16-12288", true)]
    [InlineData("System", "S-1-16-12288", false)]
    [InlineData("High", null, false)]
    public void IntegrityLevelNamesMatchTheRecordedLabel(string value, string? label, bool expected) {
        EventDetectionPlan plan = Compile("  selection:\n    IntegrityLevel: '" + value + "'\n  condition: selection\n").CompilePlan();
        EventObject source = Process(@"C:\Temp\a.exe", null, null);
        if (label != null) {
            source.Data["MandatoryLabel"] = label;
        }

        Assert.Equal(expected, Matches(plan, source));
    }

    [Theory]
    [InlineData("700", "0x2bc", true)]
    [InlineData("0x2BC", "0x2bc", true)]
    [InlineData("701", "0x2bc", false)]
    public void ProcessIdIsComparedWithTheNewProcess(string value, string recorded, bool expected) {
        EventDetectionPlan plan = Compile("  selection:\n    ProcessId: " + value + "\n  condition: selection\n").CompilePlan();
        EventObject source = Process(@"C:\Temp\a.exe", null, null);
        source.Data["NewProcessId"] = recorded;
        // The creator process and the process that wrote the event must not be used instead.
        source.Data["ProcessId"] = "0x2bd";

        Assert.Equal(expected, Matches(plan, source));
    }

    [Theory]
    [InlineData("IntegrityLevel|contains: 'High'")]
    [InlineData("IntegrityLevel: 'Hi*'")]
    [InlineData("ProcessId|startswith: '7'")]
    [InlineData("ProcessId: 'abc'")]
    public void ComparisonsThatDependOnAnotherValueFormatAreRejected(string selector) {
        SigmaCompilationResult result = Compile("  selection:\n    " + selector + "\n  condition: selection\n");

        Assert.False(result.IsSupported);
        Assert.Equal("EVXSIGMA026", Assert.Single(result.Diagnostics).Code);
    }

    [Theory]
    [InlineData("Hashes|contains", "file hashes")]
    [InlineData("OriginalFileName", "file version information")]
    [InlineData("ParentCommandLine|contains", "command line")]
    [InlineData("CurrentDirectory", "working directory")]
    [InlineData("User", "creating account")]
    [InlineData("ParentProcessId", "wrote the event")]
    [InlineData("SomethingElse", "not a field")]
    public void UnavailableFieldIsRejectedEvenAsAnAlternative(string field, string reason) {
        SigmaCompilationResult result = Compile(
            "  selection:\n    - Image|endswith: '\\a.exe'\n    - " + field + ": 'value'\n  condition: selection\n");

        Assert.False(result.IsSupported);
        Assert.Empty(result.Rules);
        SigmaDiagnostic diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("EVXSIGMA025", diagnostic.Code);
        Assert.Contains("'" + field.Split('|')[0] + "'", diagnostic.Message);
        Assert.Contains(reason, diagnostic.Message);
        Assert.Contains("4688", diagnostic.Message);
    }

    [Theory]
    [InlineData("- 'mimikatz'")]
    [InlineData("'|all': ['mimikatz', 'sekurlsa']")]
    public void KeywordSearchIsRejected(string keywords) {
        SigmaCompilationResult result = Compile($"""
              keywords:
                {keywords}
              condition: keywords
            """);

        Assert.Equal("EVXSIGMA025", Assert.Single(result.Diagnostics).Code);
    }

    [Fact]
    public void ExplicitSecurityEventIsHeldToTheSameFields() {
        EventDetectionRuleDefinition definition = Assert.Single(Compile("""
              selection:
                EventID: 4688
                NewProcessName|endswith: '\powershell.exe'
              condition: selection
            """).Rules).Definition;
        Assert.Equal(new[] { "Security" }, definition.Channels);

        Assert.Equal("EVXSIGMA025", Assert.Single(Compile("""
              selection:
                EventID: 4688
                OriginalFileName: 'PowerShell.EXE'
              condition: selection
            """).Diagnostics).Code);
        Assert.Contains("ambiguous", Assert.Single(Compile("""
              selection:
                EventID: 4688
                ProcessId: 700
              condition: selection
            """).Diagnostics).Message);
    }

    [Fact]
    public void OtherEventsAndCategoriesKeepTheirStrictBehaviour() {
        EventDetectionRuleDefinition sysmon = Assert.Single(Compile("""
              selection:
                EventID: 1
                OriginalFileName: 'PowerShell.EXE'
              condition: selection
            """).Rules).Definition;
        Assert.Equal(new[] { 1 }, sysmon.EventIds);
        Assert.Empty(sysmon.Channels);

        SigmaCompilationResult image = Compile("""
              selection:
                ImageLoaded|endswith: '\a.dll'
              condition: selection
            """, category: "image_load");
        Assert.Equal("EVXSIGMA023", Assert.Single(image.Diagnostics).Code);
    }

    [Theory]
    [InlineData("Image", "EventData.NewProcessName")]
    [InlineData("ParentImage", "EventData.ParentProcessName")]
    [InlineData("User", null)]
    public void CorrelationGroupsByTheRecordedField(string groupBy, string? expected) {
        string yaml = Rule("""
              selection:
                Image|endswith: '\net.exe'
              condition: selection
            """) + $"""

            ---
            title: Repeated process
            id: 12121212-1212-4212-8212-121212121212
            correlation:
              type: event_count
              rules:
                - 11111111-1111-4111-8111-111111111111
              group-by:
                - {groupBy}
              timespan: 5m
              condition:
                gte: 3
            """;

        SigmaCompilationResult result = SigmaRuleCompiler.CompileYaml(yaml, Options());

        if (expected == null) {
            Assert.Equal("EVXSIGMA025", Assert.Single(result.Diagnostics).Code);
        } else {
            Assert.True(result.IsSupported);
            Assert.Equal(expected, Assert.Single(result.Rules).Definition.GroupBy);
        }
    }

    [Theory]
    [InlineData("event_count", "      group-by:\n        - CommandLine\n", "gte: 3")]
    [InlineData("value_count", "", "field: CommandLine\n        gte: 2")]
    [InlineData("temporal", "      group-by:\n        - CommandLine\n", null)]
    public void CorrelationIgnoresUnrecordedValues(string type, string groupBy, string? condition) {
        const string second = "22222222-2222-4222-8222-222222222222";
        string rule = Rule("""
              selection:
                Image|endswith: '\net.exe'
              condition: selection
            """);
        bool temporal = condition == null;
        string yaml = rule +
            (temporal ? "\n---\n" + rule.Replace("11111111-1111-4111-8111-111111111111", second).Replace("net.exe", "net1.exe") : "") +
            "\n---\ntitle: Related processes\nid: 12121212-1212-4212-8212-121212121212\ncorrelation:\n" +
            "      type: " + type + "\n      rules:\n        - 11111111-1111-4111-8111-111111111111\n" +
            (temporal ? "        - " + second + "\n" : "") + groupBy + "      timespan: 5m\n" +
            (temporal ? "" : "      condition:\n        " + condition + "\n");
        SigmaCompilationResult result = SigmaRuleCompiler.CompileYaml(yaml, Options());
        Assert.Empty(result.Diagnostics);
        EventDetectionPlan plan = result.CompilePlan();
        string last = temporal ? @"C:\Windows\net1.exe" : @"C:\Windows\net.exe";

        Assert.Empty(Correlate(plan, last, "", "", ""));
        if (type == "value_count") {
            Assert.Empty(Correlate(plan, last, "", "net user", "net user"));
            Assert.Single(Correlate(plan, last, "", "net user", "net group"));
        } else {
            Assert.Single(Correlate(plan, last, "net user", "net user", "net user"));
        }
    }

    [Fact]
    public void AnotherProfileKeepsItsOwnProcessId() {
        var profile = new SigmaLogSourceProfile("custom", "1.0.0", new[] {
            new SigmaLogSourceMapping(
                "process_creation",
                new[] { "Security" },
                new[] { "Microsoft-Windows-Security-Auditing" },
                new[] { 1 },
                new[] { new SigmaFieldMapping("ProcessId", "ProcessId") },
                new Dictionary<string, string>())
        });

        EventDetectionPlan Plan(int processId) => SigmaRuleCompiler.CompileYaml(Rule($"""
              selection:
                EventID: 1
                ProcessId: {processId}
              condition: selection
            """), new SigmaCompilationOptions { LogSourceProfile = profile }).CompilePlan();
        EventObject source = Process(PowerShellPath, null, null, eventId: 1);

        Assert.True(Matches(Plan(4), source));
        Assert.False(Matches(Plan(700), source));
        Assert.Throws<ArgumentException>(() =>
            new SigmaFieldMapping("ProcessId", "ProcessId", SigmaFieldValueFormat.ProcessId));
    }

    [Fact]
    public void ProfileStatesItsVersionFieldsAndReadinessRequirement() {
        SigmaLogSourceProfile profile = SigmaLogSourceProfile.WindowsSecurity;

        Assert.Equal("windows-security", profile.ProfileId);
        Assert.Equal("1.0.0", profile.Version);
        Assert.Equal(new[] { EventType.ProcessCreation }, profile.RequiredEventTypes);
        SigmaLogSourceMapping mapping = Assert.Single(profile.Mappings);
        Assert.Contains("Windows 10", mapping.Fields.Single(static field => field.SigmaField == "ParentImage").Requirement);
        Assert.Contains("command line", mapping.Fields.Single(static field => field.SigmaField == "CommandLine").Requirement);
        Assert.Empty(mapping.Fields.Select(static field => field.SigmaField)
            .Intersect(mapping.UnavailableFields.Keys, StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void ProcessCreationRequiresAuditingAndTheCommandLinePolicy() {
        EventTypeRequirement requirement = EventRequirementCatalog.GetRequirement(EventType.ProcessCreation);

        EventPrerequisite audit = requirement.Prerequisites.Single(static item => item.Key == "audit:process-creation");
        Assert.Equal(EventAuditOutcome.Success, audit.AuditOutcomes);
        Assert.Equal(new Guid("0CCE922B-69AE-11D9-BED3-505054503030"), audit.AuditSubcategoryGuid);
        Assert.Contains(requirement.Prerequisites, static item =>
            item.Key == "configuration:process-creation-command-line");
        Assert.Equal(EventReadinessStatus.Pass,
            EventReadinessEvidenceProvider.CreateProcessCreationCommandLineEvidence(1).Status);
        Assert.Equal(EventReadinessStatus.Fail,
            EventReadinessEvidenceProvider.CreateProcessCreationCommandLineEvidence(0).Status);
        Assert.Equal(EventReadinessStatus.Fail,
            EventReadinessEvidenceProvider.CreateProcessCreationCommandLineEvidence(null).Status);
    }

    [Fact]
    public void ProcessCreationRecordReadsBothProcessIds() {
        EventObject source = Process(PowerShellPath, "powershell.exe", WordPath);
        source.Data["NewProcessId"] = "0x2bc";
        source.Data["ProcessId"] = "0xe74";

        var record = new Rules.Windows.ProcessCreation(source);

        Assert.Equal(700, record.CreatedProcessId);
        Assert.Equal(3700, record.CreatorProcessId);
        Assert.Equal(PowerShellPath, record.NewProcessName);
        Assert.Equal(WordPath, record.ParentProcessName);
    }

    [Theory]
    [InlineData("contains|windash", " -enc ", "a.exe -enc AAAA", true)]
    [InlineData("contains|windash", " -enc ", "a.exe /ENC AAAA", true)]
    [InlineData("contains|windash", " /enc ", "a.exe \u2013enc AAAA", true)]
    [InlineData("contains|windash", " -enc ", "a.exe \u2014enc AAAA", true)]
    [InlineData("contains|windash", " -enc ", "a.exe \u2015enc AAAA", true)]
    [InlineData("contains|windash", " -enc ", "a.exe +enc AAAA", false)]
    [InlineData("contains|windash", " -a -b", "a.exe /a \u2013b", true)]
    [InlineData("contains|windash", " -*x", "a.exe /yx", false)]
    [InlineData("contains|windash", "*-x", "a.exe /x", true)]
    [InlineData("contains|windash", "/anti-virus", "a.exe -anti-virus", true)]
    [InlineData("contains|windash", "/anti-virus", "a.exe -anti/virus", false)]
    [InlineData("windash|endswith", " -x", "a.exe /x", true)]
    [InlineData("windash|endswith", " -x", "a.exe /xy", false)]
    [InlineData("contains|cased|windash", " -Enc", "a.exe /enc", false)]
    public void WindashAcceptsEveryDashInFrontOfAnOption(string modifiers, string value, string commandLine, bool expected) =>
        Assert.Equal(expected, Matches(Selecting(modifiers, value), Process(PowerShellPath, commandLine, WordPath)));

    [Theory]
    [InlineData("")]
    [InlineData("x")]
    [InlineData("xy")]
    [InlineData("xyz")]
    public void Base64OffsetFindsTheValueAtEveryPositionOfAnEncodedText(string before) {
        EventDetectionPlan plan = Selecting("base64offset|contains", "IEX (New-Object");
        string Encode(string text) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(before + text));

        foreach (string after in new[] { "", " ", " N", " Ne" }) {
            Assert.True(Matches(plan, Process(PowerShellPath, "a.exe " + Encode("IEX (New-Object" + after), WordPath)));
        }
        Assert.False(Matches(plan, Process(PowerShellPath, "a.exe " + Encode("IEX (Old-Object"), WordPath)));
        Assert.False(Matches(plan, Process(PowerShellPath, "IEX (New-Object", WordPath)));
    }

    [Theory]
    [InlineData("contains|base64offset", "powershell", "EVXSIGMA121")]
    [InlineData("base64offset", "powershell", "EVXSIGMA121")]
    [InlineData("base64offset|contains|base64offset", "powershell", "EVXSIGMA121")]
    [InlineData("windash|base64offset|contains", "powershell", "EVXSIGMA121")]
    [InlineData("re|windash", "powershell", "EVXSIGMA121")]
    [InlineData("contains|endswith", "powershell", "EVXSIGMA121")]
    [InlineData("base64offset|contains", "power*shell", "EVXSIGMA129")]
    [InlineData("base64offset|contains", "a", "EVXSIGMA129")]
    public void ValueModifiersThatCannotBeCombinedAreRefused(string modifiers, string value, string code) {
        SigmaCompilationResult result = Compile(Selection(modifiers, value));

        Assert.False(result.IsSupported);
        Assert.Equal(code, Assert.Single(result.Diagnostics).Code);
    }

    [Fact]
    public void RuleWithAThousandValuesIsSupported() {
        string values = string.Concat(Enumerable.Range(0, 1000).Select(static index => $"\n      - 'value{index:0000}'"));
        EventDetectionPlan plan = Compile("  selection:\n    CommandLine|contains:" + values + "\n  condition: selection\n").CompilePlan();

        Assert.True(Matches(plan, Process(PowerShellPath, "a.exe value0999", WordPath)));
        Assert.False(Matches(plan, Process(PowerShellPath, "a.exe value1000", WordPath)));
    }

    private static EventDetectionPlan Selecting(string modifiers, string value) =>
        Compile(Selection(modifiers, value)).CompilePlan();

    private static string Selection(string modifiers, string value) =>
        $"  selection:\n    CommandLine|{modifiers}: '{value}'\n  condition: selection\n";

    private static SigmaCompilationOptions Options() => new() {
        LogSourceProfile = SigmaLogSourceProfile.WindowsSecurity
    };

    private static SigmaCompilationResult Compile(string detection, string category = "process_creation") =>
        SigmaRuleCompiler.CompileYaml(Rule(detection, category), Options());

    private static string Rule(string detection, string category = "process_creation") =>
        "title: Security profile test\n" +
        "id: 11111111-1111-4111-8111-111111111111\n" +
        "logsource:\n  product: windows\n  category: " + category + "\n" +
        "detection:\n" + detection.Replace("\r\n", "\n");

    private static bool Matches(EventDetectionPlan plan, EventObject source) {
        EventObservation observation = EventObservation.Create(
            source, receivedTimeUtc: source.TimeCreated, processedTimeUtc: source.TimeCreated);
        return EventDetectionEngine.Stream(new[] { observation }, plan).Any();
    }

    private static EventDetectionFinding[] Correlate(EventDetectionPlan plan, string lastImage, params string[] commandLines) =>
        EventDetectionEngine.Stream(commandLines.Select((commandLine, index) => {
            EventObject source = Process(
                index == commandLines.Length - 1 ? lastImage : @"C:\Windows\net.exe",
                commandLine,
                WordPath,
                recordId: index + 1);
            return EventObservation.Create(source, receivedTimeUtc: source.TimeCreated, processedTimeUtc: source.TimeCreated);
        }), plan).ToArray();

    private static EventObject Process(string image, string? commandLine, string? parent, int eventId = 4688, long recordId = 1) {
        var metadata = new NativeEventMetadata(
            "Microsoft-Windows-Security-Auditing",
            providerId: null,
            eventId,
            qualifiers: null,
            level: 0,
            task: 0,
            opcode: 0,
            keywords: 0,
            new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
            recordId: recordId,
            activityId: null,
            relatedActivityId: null,
            processId: 4,
            threadId: 8,
            logName: "Security",
            machineName: "host.example.test",
            userId: null,
            version: 2);
        var source = new EventObject(metadata, queriedMachine: "host.example.test", containerLog: "Security");
        source.Data["NewProcessName"] = image;
        if (commandLine != null) {
            source.Data["CommandLine"] = commandLine;
        }
        if (parent != null) {
            source.Data["ParentProcessName"] = parent;
        }
        return source;
    }
}
