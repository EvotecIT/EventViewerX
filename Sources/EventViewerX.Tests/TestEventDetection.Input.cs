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
            input.Add(source, typedRecord: null);
            all.Add(EventObservation.Create(source));
        }

        EventDetectionExecutionResult expected = EventDetectionEngine.Evaluate(
            all, plan, options.WithCoverage(coverage));
        EventDetectionExecutionResult actual = input.Evaluate(coverage);

        Assert.Equal(
            expected.Findings.Select(static finding => EventAnalysisJson.Serialize(finding)),
            actual.Findings.Select(static finding => EventAnalysisJson.Serialize(finding)));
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
            input.Add(source, typedRecord: null);
        }

        // Only running the rule shows that the last event does not match, so it is kept.
        Assert.Equal(2, input.KeptCount);
        Assert.Equal(EventDetectionFindingStatus.Error,
            Assert.Single(input.Evaluate(EventDetectionCoverage.Create()).Findings).Status);
    }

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
        }, new EventDetectionTuning(suppressions: new[] { new EventDetectionSuppression("rule-suppressed", service) }));
    }
}
