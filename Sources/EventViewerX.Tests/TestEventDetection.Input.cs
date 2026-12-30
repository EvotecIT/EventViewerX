using Xunit;

namespace EventViewerX.Tests;

public sealed partial class TestEventDetection {
    [Fact]
    public void PlanAsksForTheMessageTextOnlyWhenARuleReadsIt() {
        EventPredicate user = EventPredicate.Compare("User", EventPredicateOperator.Equal, "a");
        EventPredicate message = EventPredicate.Not(EventPredicate.AnyOf(
            user, EventPredicate.Compare("message", EventPredicateOperator.Contains, "b")));
        EventDetectionRuleDefinition Rule(Action<EventDetectionRuleDefinition>? change = null) {
            var rule = new EventDetectionRuleDefinition {
                RuleId = "TEST-MESSAGE", Version = "1.0.0", Title = "Test", EventIds = new[] { 1 }, Predicate = user
            };
            change?.Invoke(rule);
            return rule;
        }
        EventReadMode Mode(EventDetectionRuleDefinition rule, EventDetectionTuning? tuning = null) =>
            EventDetectionPlan.Compile(new[] { new EventDetectionRule(rule) }, tuning).ReadMode;
        void Count(EventDetectionRuleDefinition rule) {
            rule.Threshold = 2;
            rule.Window = TimeSpan.FromMinutes(5);
        }

        Assert.Equal(EventReadMode.StructuredData, Mode(Rule()));
        Assert.Equal(EventReadMode.StructuredDataAndMessage, Mode(Rule(rule => rule.Predicate = message)));
        Assert.Equal(EventReadMode.StructuredDataAndMessage, Mode(Rule(rule => {
            rule.EventIds = Array.Empty<int>();
            rule.EventTypes = new[] { EventType.ADUserLogon };
        })));
        Assert.Equal(EventReadMode.StructuredDataAndMessage, Mode(Rule(rule => {
            Count(rule);
            rule.Kind = EventDetectionRuleKind.Threshold;
            rule.GroupBy = "Message";
        })));
        Assert.Equal(EventReadMode.StructuredDataAndMessage, Mode(Rule(rule => {
            Count(rule);
            rule.Kind = EventDetectionRuleKind.DistinctValue;
            rule.GroupBy = "User";
            rule.DistinctBy = "Message";
        })));
        Assert.Equal(EventReadMode.StructuredDataAndMessage, Mode(Rule(rule => {
            rule.Kind = EventDetectionRuleKind.Temporal;
            rule.Window = TimeSpan.FromMinutes(5);
            rule.Steps = new[] {
                new EventDetectionStepDefinition { Name = "one", EventIds = new[] { 1 } },
                new EventDetectionStepDefinition { Name = "two", EventIds = new[] { 1 }, Predicate = message }
            };
        })));
        Assert.Equal(EventReadMode.StructuredDataAndMessage, Mode(Rule(), new EventDetectionTuning(
            suppressions: new[] { new EventDetectionSuppression("TEST-MESSAGE", message, reason: "test") })));
    }

    [Theory]
    [InlineData(0, 10_000)]
    [InlineData(400, 10_000)]
    [InlineData(399, 10_000)]
    [InlineData(300, 10_000)]
    [InlineData(150, 10_000)]
    [InlineData(1, 10_000)]
    [InlineData(0, 1)]
    public void KeepingOnlyUsableEventsGivesTheFindingsOfACompleteEvaluation(
        long maximumObservations,
        int maximumCandidateRules) {

        EventDetectionPlan plan = CreateMixedPlan();
        EventDetectionCoverage coverage = EventDetectionCoverage.Create(
            expectedChannels: new[] { "Tasks", "Other" }, observedChannels: new[] { "Tasks" });
        var options = new EventDetectionEngineOptions(
            maximumObservations, maximumGroups: 6, maximumCandidateRules: maximumCandidateRules);
        var input = new EventDetectionInput(plan, options, keepAll: false);
        var findingsOnly = new EventDetectionInput(plan, options, keepAll: false, findingsOnly: true);
        var all = new List<EventObservation>();
        var random = new Random(17);
        for (int index = 0; index < 400; index++) {
            // Several files are read one after another, so events do not arrive in time order.
            int eventId = random.Next(1, 9);
            int second = random.Next(0, 3_600);
            // The latest event decides what a reached limit reports. No rule uses it until event 200 arrives.
            if (index is 50 or 200) {
                eventId = index == 50 ? 8 : 3;
                second = 3_600 + index;
            }
            EventObject source = CreateEvent(eventId, Utc(10, 0).AddSeconds(second), index, "Tasks", "Provider");
            source.Data["TaskId"] = random.Next(0, 9).ToString();
            source.Data["User"] = random.Next(0, 4) == 0 ? "service" : "user" + random.Next(0, 3);
            input.Add(source, projection: null);
            findingsOnly.Add(source, projection: null);
            all.Add(EventObservation.Create(source));
        }

        EventDetectionExecutionResult expected = EventDetectionEngine.Evaluate(
            all, plan, options.WithCoverage(coverage));
        EventDetectionExecutionResult actual = input.Evaluate(coverage);

        Assert.Equal(
            expected.Findings.Select(static finding => EventAnalysisJson.Serialize(finding)),
            actual.Findings.Select(static finding => EventAnalysisJson.Serialize(finding)));
        Assert.Equal(
            expected.Findings.Select(static finding => EventAnalysisJson.Serialize(finding)),
            findingsOnly.Stream(coverage).Select(static finding => EventAnalysisJson.Serialize(finding)));
        Assert.Equal(expected.IsComplete, actual.IsComplete);
        Assert.Equal(400, input.Count);
        if (maximumCandidateRules == 10_000 && maximumObservations is 0 or >= 150) {
            Assert.Equal(
                plan.Rules.Select(static rule => rule.RuleId)
                    .Where(static id => id.StartsWith("rule-", StringComparison.Ordinal)).OrderBy(static id => id, StringComparer.Ordinal),
                expected.Findings.Where(static finding => finding.RuleId.StartsWith("rule-", StringComparison.Ordinal))
                    .Select(static finding => finding.RuleId).Distinct().OrderBy(static id => id, StringComparer.Ordinal));
            Assert.True(actual.Observations.Count < expected.Observations.Count);
        }
    }

    [Fact]
    public void ARuleThatFailsIsNotRunAgainWhileEventsAreCollected() {
        var rule = new EventDetectionRule(new EventDetectionRuleDefinition {
            RuleId = "timeout", Title = "Timed out predicate",
            Predicate = EventPredicate.Compare("Payload", EventPredicateOperator.MatchesRegex, "^(a+)+$")
        });
        EventDetectionPlan plan = EventDetectionPlan.Compile(new[] { rule });
        var input = new EventDetectionInput(plan, new EventDetectionEngineOptions(), keepAll: false);
        foreach (string payload in new[] { "b", new string('a', 30000) + "!", "b" }) {
            EventObject source = CreateEvent(4624, Utc(10, 0).AddSeconds(input.Count), (int)input.Count + 1, "Security", "Provider");
            source.Data["Payload"] = payload;
            input.Add(source, projection: null);
        }

        // Only running the rule shows that the last event does not match, so it is kept.
        Assert.Equal(2, input.KeptCount);
        Assert.Equal(EventDetectionFindingStatus.Error,
            Assert.Single(input.Evaluate(EventDetectionCoverage.Create()).Findings).Status);
    }

    [Fact]
    public void FindingsOfARuleThatFailsLaterStopAtItsFirstErrorInTimeOrder() {
        static EventDetectionRule Rule(string id, EventPredicate? predicate) => new(new EventDetectionRuleDefinition {
            RuleId = id, Title = id, EventIds = new[] { 4624 }, Predicate = predicate
        });
        EventDetectionPlan plan = EventDetectionPlan.Compile(new[] {
            Rule("always", predicate: null),
            Rule("timeout", EventPredicate.Compare("Payload", EventPredicateOperator.MatchesRegex, "^(a+)+$"))
        });
        // The event that makes the rule fail is read last but is the second one in time.
        (string Payload, int Second)[] events = { ("a", 1), ("a", 3), (new string('a', 30000) + "!", 2) };
        var input = new EventDetectionInput(plan, new EventDetectionEngineOptions(), keepAll: false, findingsOnly: true);
        foreach ((string payload, int second) in events) {
            EventObject source = CreateEvent(4624, Utc(10, 0).AddSeconds(second), second, "Security", "Provider");
            source.Data["Payload"] = payload;
            input.Add(source, projection: null);
        }

        Assert.Equal(
            new[] { "always Matched", "timeout Matched", "always Matched", "timeout Error", "always Matched" },
            input.Stream(EventDetectionCoverage.Create()).Select(static finding => $"{finding.RuleId} {finding.Status}"));
    }

    [Fact]
    public void OnlyEventsThatACombiningRuleNeedsStayReadableForFindings() {
        var input = new EventDetectionInput(
            CreateMixedPlan(), new EventDetectionEngineOptions(), keepAll: false, findingsOnly: true);
        for (int index = 0; index < 4; index++) {
            // One event for rules that look at single events, and three that reach the threshold.
            EventObject source = CreateEvent(index == 0 ? 7 : 3, Utc(10, 0).AddSeconds(index), index, "Tasks", "Provider");
            source.Data["User"] = "user1";
            input.Add(source, projection: null);
        }

        EventDetectionFinding[] findings = input.Stream(EventDetectionCoverage.Create()).ToArray();
        EventDetectionFinding single = Assert.Single(findings, static finding => finding.RuleId == "rule-released");
        EventDetectionFinding threshold = Assert.Single(findings, static finding => finding.RuleId == "rule-threshold");

        Assert.Throws<InvalidOperationException>(() => single.Evidence[0].SourceEvent);
        Assert.All(threshold.Evidence, static item => Assert.Equal("user1", item.SourceEvent.Data["User"]));
        Assert.Throws<InvalidOperationException>(() => input.Evaluate(EventDetectionCoverage.Create()));
    }

    private sealed class ApplicationRecord(EventObject source) : EventTypeRecord(source) { }

    [Fact]
    public void TypedFieldsAreTheSameAfterTheyWereReleased() {
        EventTypeProjectionPlan projection = EventTypeCatalog.CompileProjectionPlan(new[] { EventType.ADUserLogonFailed });
        EventObject Failed(int index) {
            EventObject source = CreateEvent(4625, Utc(10, 0).AddSeconds(index), index, "Security", "Microsoft-Windows-Security-Auditing");
            source.Data["TargetUserName"] = "user" + index;
            source.Data["Status"] = "0xC000006D";
            return source;
        }
        EventObservation observation = EventObservation.Create(Failed(1), projection, defersUntyped: true, releasesTyped: true);
        Assert.Equal(nameof(EventType.ADUserLogonFailed), observation.TypeName);
        Dictionary<string, object?> before = observation.Fields.ToDictionary(static item => item.Key, static item => item.Value);
        string identity = observation.Identity;

        observation.Compact();

        Assert.True(observation.RuleFields.TryGetValue("Who", out object? who));
        Assert.Equal(before["Who"], who);
        Assert.Equal(before, observation.Fields.ToDictionary(static item => item.Key, static item => item.Value));
        Assert.Equal(identity, observation.Identity);

        // A name that Windows looked up can change, so it is not looked up again.
        EventObject rights = CreateEvent(4704, Utc(10, 0), 3, "Security", "Microsoft-Windows-Security-Auditing");
        rights.Data["TargetSid"] = "S-1-5-18";
        EventObservation assigned = EventObservation.Create(rights,
            EventTypeCatalog.CompileProjectionPlan(new[] { EventType.ADUserRightsAssignment }), defersUntyped: true, releasesTyped: true);
        IReadOnlyDictionary<string, object?> known = assigned.RuleFields.All;
        assigned.Compact();
        Assert.Equal(nameof(EventType.ADUserRightsAssignment), assigned.TypeName);
        Assert.Same(known, assigned.RuleFields.All);
        Assert.True(new ApplicationRecord(rights).UsesLookups);

        EventDetectionPlan plan = EventDetectionPlan.Compile(new[] { new EventDetectionRule(new EventDetectionRuleDefinition {
            RuleId = "typed", Title = "Typed", EventTypes = new[] { EventType.ADUserLogonFailed }
        }) });
        var input = new EventDetectionInput(plan, new EventDetectionEngineOptions(), keepAll: false, findingsOnly: true);
        input.Add(Failed(2), projection);
        EventDetectionFinding finding = Assert.Single(input.Stream(EventDetectionCoverage.Create()));
        Assert.Throws<InvalidOperationException>(() => finding.Evidence[0].SourceEvent);
    }

    [Theory]
    [InlineData("plain", true)]
    [InlineData("Zażółć \uD83D\uDE00", true)]
    [InlineData("half a pair", false)]
    public void AnEventKeptForEvaluationReadsTheSameAfterItIsCompacted(string text, bool isXmlReleased) {
        // UTF-8 cannot hold half of a surrogate pair. The test runner would replace it in a parameter.
        string xml = "<Event><EventData><Data Name=\"Payload\">" + text + "</Data></EventData></Event>" +
            (isXmlReleased ? string.Empty : "<!--" + (char)0xD83D + "-->");
        EventObject source = CreateSaved(xml, new Dictionary<string, string>());
        EventObservation observation = EventObservation.CreateDeferred(source);
        Dictionary<string, string> data = source.Data;
        IReadOnlyDictionary<string, object?> fields = observation.Fields;
        Assert.Equal(text, data["Payload"]);

        observation.Compact();
        observation.Compact();

        Assert.Equal(xml, source.XMLData);
        // The text is created again when it was released.
        Assert.Equal(!isXmlReleased, ReferenceEquals(source.XMLData, source.XMLData));
        Assert.NotSame(data, source.Data);
        Assert.Equal(data, source.Data);
        Assert.Equal(fields, observation.Fields);
        source.XMLData = "replaced";
        Assert.Equal("replaced", source.XMLData);
    }

    [Fact]
    public void ReleasingEventsFromRuleStateDoesNotReadTheirFieldsAgain() {
        // The window of two minutes releases each event long after its evaluation.
        EventDetectionPlan plan = EventDetectionPlan.Compile(new[] { new EventDetectionRule(new EventDetectionRuleDefinition {
            RuleId = "threshold", Title = "Threshold", Kind = EventDetectionRuleKind.Threshold,
            EventIds = new[] { 4624 }, Threshold = 50, Window = TimeSpan.FromMinutes(2), GroupBy = "Payload"
        }) });
        var input = new EventDetectionInput(plan, new EventDetectionEngineOptions(), keepAll: false);
        EventObject[] events = Enumerable.Range(0, 10).Select(index => CreateSaved(
            "<Event><EventData><Data Name=\"Payload\">x</Data></EventData></Event>",
            new Dictionary<string, string>(), time: Utc(10, 0).AddMinutes(index))).ToArray();
        foreach (EventObject source in events) {
            input.Add(source, projection: null);
        }

        input.Evaluate(EventDetectionCoverage.Create());

        Assert.Equal(events.Length, input.KeptCount);
        Assert.All(events, static source => Assert.False(source.IsPayloadParsed));
    }

    [Fact]
    public void CompactingKeepsFieldsThatTheXmlDoesNotHold() {
        const string xml = "<Event><EventData><Data Name=\"Payload\">from XML</Data></EventData></Event>";
        var values = new Dictionary<string, string> { ["Payload"] = "from the parser" };

        // Before and after the fields are first read.
        EventObject unread = CreateSaved(xml, values);
        unread.Compact();
        Assert.Equal("from the parser", unread.Data["Payload"]);
        EventObject read = CreateSaved(xml, values);
        _ = read.Data;
        read.Compact();
        Assert.Equal("from the parser", read.Data["Payload"]);
        Assert.Equal(xml, read.XMLData);

        // Another reader's values are written into the fields at once.
        EventObject external = CreateSaved(xml, new Dictionary<string, string> { ["Payload"] = "from another parser", ["Leaf"] = "nested" }, isFinal: false);
        external.Compact();
        Assert.Equal("from another parser", external.Data["Payload"]);
        Assert.Equal("nested", external.Data["Leaf"]);

        EventObject assigned = CreateEvent(4624, Utc(10, 0), 1, "Security", "Provider");
        assigned.Data["Payload"] = "assigned";
        assigned.Compact();
        Assert.Equal("assigned", assigned.Data["Payload"]);
    }

    private static EventObject CreateSaved(string xml, Dictionary<string, string> values, bool isFinal = true, DateTime? time = null) => new SavedEventRecord {
        EventId = 4624, RecordId = 1, ProviderName = "Provider", Channel = "Security", Computer = "host.example.test",
        TimeCreatedUtc = time ?? Utc(10, 0), RawXml = xml, Data = values, IsFinal = isFinal
    }.ToEventObject("synthetic.evtx", EventReadMode.StructuredData);

    [Fact]
    public void FieldsReadOneByOneAreThoseOfTheCompleteDictionary() {
        EventObject source = CreateEvent(4624, Utc(10, 0), 1, "Security", "Provider");
        source.Data["Payload"] = "value";
        source.Data["Message"] = "replaced by the event";
        source.Data["SubjectUserName"] = " alice ";
        source.Data["SubjectDomainName"] = "CONTOSO";
        source.Data["TargetUserName"] = "bob";
        source.Data["SourceNetworkAddress"] = "192.0.2.1";
        IReadOnlyDictionary<string, object?> expected = EventObservation.Create(source).RuleFields.All;

        foreach (string name in expected.Keys.Concat(new[] { "payload", "WHO", "missing" })) {
            bool exists = EventObservation.CreateDeferred(source).RuleFields.TryGetValue(name, out object? value);
            Assert.Equal(expected.TryGetValue(name, out object? expectedValue), exists);
            Assert.Equal(expectedValue, value);
        }

        Assert.Equal(expected, EventObservation.CreateDeferred(source).Fields);
        Assert.Equal("CONTOSO\\alice", expected["Who"]);
        Assert.Equal("192.0.2.1", expected["IpAddress"]);
    }

#if NET10_0
    [Theory]
    [InlineData(0)]
    [InlineData(20)]
    public void EventsRejectedByTheReaderLeaveTheFindingsUnchanged(long maximumObservations) {
        string path = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Tests", "Logs", "NamedFilterExamples.evtx"));
        EventObject[] all = EventLogEngine.ReadFile(CreateQuery(filter: null)).ToArray();
        // One value of one event keeps most of the others out.
        KeyValuePair<string, string> wanted = all.SelectMany(static item => item.Data)
            .First(static item => item.Key.Length > 0 && item.Value.Length > 3 && !item.Value.Contains('\n'));
        EventDetectionPlan plan = EventDetectionPlan.Compile(new[] { new EventDetectionRule(new EventDetectionRuleDefinition {
            RuleId = "value", Title = "Value",
            Predicate = EventPredicate.Compare(wanted.Key, EventPredicateOperator.Equal, wanted.Value)
        }) });
        var options = new EventDetectionEngineOptions(maximumObservations);
        var complete = new EventDetectionInput(plan, options, keepAll: true);
        var filtered = new EventDetectionInput(plan, options, keepAll: false);

        foreach (EventObject source in all) {
            complete.Add(source, projection: null);
        }
        int rejected = 0;
        foreach (EventObject source in EventLogEngine.ReadFile(CreateQuery(filtered.RuleFilter))) {
            rejected += source.IsUsedByRule == false ? 1 : 0;
            filtered.Add(source, projection: null);
        }

        Assert.Null(complete.RuleFilter);
        Assert.True(rejected > 0);
        Assert.Equal(complete.Count, filtered.Count);
        string[] expected = complete.Evaluate(EventDetectionCoverage.Create()).Findings.Select(static finding => EventAnalysisJson.Serialize(finding)).ToArray();
        Assert.NotEmpty(expected);
        Assert.Equal(expected,
            filtered.Evaluate(EventDetectionCoverage.Create()).Findings.Select(static finding => EventAnalysisJson.Serialize(finding)));

        EventLogFileQuery CreateQuery(SavedEventRuleFilter? filter) => new(path) {
            Oldest = true, ReadMode = EventReadMode.StructuredData,
            SavedEventReader = new EventViewerX.Evtx.EvtxSavedEventReader(), RuleFilter = filter
        };
    }
#endif

    private static EventDetectionPlan CreateMixedPlan() {
        static EventDetectionRule Rule(string id, EventDetectionRuleKind kind, Action<EventDetectionRuleDefinition> set) {
            var definition = new EventDetectionRuleDefinition { RuleId = id, Title = id, Kind = kind };
            set(definition);
            return new EventDetectionRule(definition);
        }
        static EventDetectionStepDefinition[] Steps(int first, int second) => new[] {
            new EventDetectionStepDefinition { Name = "First", EventIds = new[] { first } },
            new EventDetectionStepDefinition { Name = "Second", EventIds = new[] { second } }
        };
        static void NeverMatches(EventDetectionRuleDefinition rule) {
            rule.EventIds = new[] { 6 };
            rule.Predicate = EventPredicate.Compare("User", EventPredicateOperator.Equal, "nobody");
        }
        var service = EventPredicate.Compare("User", EventPredicateOperator.Equal, "service");
        return EventDetectionPlan.Compile(new[] {
            Rule("rule-single", EventDetectionRuleKind.Stateless, rule => {
                rule.EventIds = new[] { 1 };
                rule.Predicate = EventPredicate.Compare("User", EventPredicateOperator.Equal, "user1");
            }),
            // No rule that combines events uses this ID, so these events are released at once when only findings are needed.
            Rule("rule-released", EventDetectionRuleKind.Stateless, rule => rule.EventIds = new[] { 7 }),
            Rule("rule-released-suppressed", EventDetectionRuleKind.Stateless, rule => rule.EventIds = new[] { 7 }),
            Rule("unmatched-1", EventDetectionRuleKind.Stateless, NeverMatches),
            Rule("unmatched-2", EventDetectionRuleKind.Stateless, NeverMatches),
            Rule("rule-suppressed", EventDetectionRuleKind.Stateless, rule => rule.EventIds = new[] { 2 }),
            Rule("rule-threshold", EventDetectionRuleKind.Threshold, rule => {
                rule.EventIds = new[] { 3 };
                rule.Threshold = 3;
                rule.Window = TimeSpan.FromMinutes(20);
                rule.GroupBy = "User";
            }),
            Rule("rule-distinct", EventDetectionRuleKind.DistinctValue, rule => {
                rule.EventIds = new[] { 4 };
                rule.Threshold = 2;
                rule.Window = TimeSpan.FromMinutes(20);
                rule.GroupBy = "User";
                rule.DistinctBy = "TaskId";
            }),
            Rule("rule-temporal", EventDetectionRuleKind.Temporal, rule => {
                rule.Steps = Steps(1, 5);
                rule.Window = TimeSpan.FromMinutes(10);
            }),
            Rule("rule-ordered", EventDetectionRuleKind.OrderedTemporal, rule => {
                rule.Steps = Steps(3, 4);
                rule.Window = TimeSpan.FromMinutes(10);
            }),
            Rule("rule-absence", EventDetectionRuleKind.Absence, rule => {
                rule.Steps = Steps(2, 5);
                rule.Window = TimeSpan.FromMinutes(5);
                rule.GroupBy = "TaskId";
                rule.CoverageScope = "server01/tasks/all";
            })
        }, new EventDetectionTuning(suppressions: new[] {
            new EventDetectionSuppression("rule-suppressed", service),
            new EventDetectionSuppression("rule-released-suppressed", service)
        }));
    }
}
