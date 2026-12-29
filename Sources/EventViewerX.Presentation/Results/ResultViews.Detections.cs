using EventViewerX.Sigma;

namespace EventViewerX.Presentation;

internal static partial class ResultViews {
    private static void AddDetections() {
        Add(static () => new ResultView<EventDetectionPack>("Detection pack")
            .Text("Pack", x => x.PackId, wide: true)
            .Text("Version", x => x.Version)
            .Number("Rules", static x => x.Rules.Count)
            .Text("License", x => x.License)
            .State("Signature", static x => x.Signature.Length > 0 ? ResultState.Good("Signed") : ResultState.Quiet("Not signed")));
        Add(static () => new ResultView<EventDetectionRuleDefinition>("Detection rule")
            .State("Severity", static x => Severity(x.Severity))
            .Text("Title", x => x.Title, wide: true)
            .Text("Kind", static x => x.Kind)
            .Text("Rule ID", x => x.RuleId, wide: true)
            .Detail("Description", static x => x.Description)
            .Detail("Event types", static x => x.EventTypes)
            .Detail("Event IDs", static x => x.EventIds)
            .Detail("Logs", static x => x.Channels)
            .Detail("Version", static x => x.Version)
            .Detail("License", static x => x.License)
            .Detail("Tags", static x => x.Tags)
            .Detail("Harmless when", static x => x.FalsePositives));
        Add(static () => new ResultView<EventDetectionRule>("Detection rule")
            .State("Severity", static x => Severity(x.Definition.Severity))
            .Text("Title", static x => x.Definition.Title, wide: true)
            // A rule that cannot run is never returned, so this one can.
            .Verdict("Runs", static _ => ResultState.Good("Can run"))
            .Text("Kind", static x => x.Definition.Kind)
            .Text("Rule ID", static x => x.Definition.RuleId)
            .Detail("Description", static x => x.Definition.Description)
            .Detail("Logs", static x => x.Definition.Channels)
            .Detail("Event IDs", static x => x.Definition.EventIds)
            .Detail("Tags", static x => x.Definition.Tags));
        Add(static () => new ResultView<SigmaCompilationResult>("Sigma rules").AsList()
            .Verdict("Result", static x => x.SkippedRules.Count == 0 && x.IsSupported ? ResultState.Good("All rules can run") : x.Rules.Count > 0 ? ResultState.Warning("Some rules can run") : ResultState.Bad("No rule can run"))
            .Counting(static x => new ResultProblem[] { new(ResultTone.Bad, x.SkippedRules.Count, "rule can't run", "rules can't run") })
            .Detail("Summary", static x => x.Summary)
            .Section("Rules", static x => x.SkippedRules.Select(static rule => new SigmaRule(rule)).Concat(x.Rules.Select(static rule => new SigmaRule(rule.Definition))), "No rules found.")
            .Because(static x => x.Diagnostics.Where(item => !x.SkippedRules.Any(rule => rule.DocumentIndex == item.DocumentIndex && rule.Path == item.Path))
                .Select(static item => item.Code + ": " + item.Message), "Notes"));
        Add(static () => new ResultView<SigmaRule>("Sigma rule")
            .State("Runs", static x => x.State)
            .State("Severity", static x => x.Severity is EventDetectionSeverity severity ? Severity(severity) : ResultState.Quiet(string.Empty))
            .Text("Title", static x => x.Title, wide: true)
            .Text("ID", static x => x.Id)
            .Text("Reason", static x => x.Reason, wide: true));
        Add(static () => new ResultView<SigmaSkippedRule>("Sigma rule")
            .State("Runs", static x => new SigmaRule(x).State)
            .Text("Title", x => x.Title, wide: true)
            .Text("ID", x => x.Id)
            .Text("Reason", x => x.Reason, wide: true)
            .Text("Path", x => x.Path));
        Add(static () => new ResultView<SigmaDiagnostic>("Sigma message")
            .State("Severity", static x => x.Severity switch {
                SigmaDiagnosticSeverity.Error => ResultState.Bad("Error"),
                SigmaDiagnosticSeverity.Warning => ResultState.Warning("Warning"),
                _ => ResultState.Quiet("Information")
            })
            .Text("Message", x => x.Message, wide: true)
            .Text("Code", x => x.Code)
            .Text("Path", x => x.Path));
        Add(static () => new ResultView<EventDetectionFixtureResult>("Pack test").ProblemsOnly()
            .Verdict("Result", static x => ResultState.Of(x.IsMatch, "Passed", "Failed"))
            .Text("Test", x => x.Name, wide: true)
            .Text("Expected", static x => x.ExpectedRuleIds.Count == 0 ? "nothing" : x.ExpectedRuleIds, wide: true)
            .Text("Found", static x => x.ActualRuleIds.Count == 0 ? "nothing" : x.ActualRuleIds, wide: true));
        Add(static () => new ResultView<EventDetectionPackCoverage>("Pack coverage", "Covered packs").ListedWhenRedirected()
            .Text("Pack", x => x.PackId, wide: true)
            .Number("Types", static x => x.EventTypes.Count)
            .Number("Event IDs", static x => x.EventIds.Count)
            .Text("Logs", static x => x.Channels.Select(EventViewText.Provider), wide: true)
            .Text("Audit policies", static x => x.AuditPolicies.Select(Named), wide: true)
            .Text("Roles", static x => x.TargetRoles.Select(static role => role.Name))
            .Detail("Version", static x => x.PackVersion)
            .Section("What it needs", static x => x.Prerequisites));
        Add(static () => new ResultView<EventDetectionPackComparison>("Pack comparison").AsList()
            .Verdict("Result", static x => x.HasChanges ? new ResultState("Changed", ResultTone.Plain) : ResultState.Good("No changes"))
            .Text("Pack", x => x.PackId, wide: true)
            .Text("Versions", static x => x.PreviousVersion + " → " + x.CurrentVersion)
            .Number("Added", static x => x.AddedRuleIds.Count)
            .Number("Removed", static x => x.RemovedRuleIds.Count)
            .Number("Changed", static x => x.ChangedRuleIds.Count)
            .Number("Unchanged", static x => x.UnchangedRuleIds.Count)
            .Section("Rules", static x => x.RemovedRuleIds.Select(static id => new RuleChange(id, ResultState.Warning("Removed")))
                .Concat(x.AddedRuleIds.Select(static id => new RuleChange(id, ResultState.Good("Added"))))
                .Concat(x.ChangedRuleIds.Select(static id => new RuleChange(id, new ResultState("Changed", ResultTone.Plain))))));
        Add(static () => new ResultView<RuleChange>("Rule")
            .State("Change", static x => x.State)
            .Text("Rule ID", static x => x.RuleId, wide: true));
        Add(static () => new ResultView<EventDetectionImpactPreview>("Pack comparison").AsList()
            .Verdict("Result", static x => !x.IsComplete ? ResultState.Warning("Incomplete")
                : x.Appearing.Count + x.Disappearing.Count > 0 ? new ResultState("Findings change", ResultTone.Plain) : ResultState.Good("Same findings"))
            .Number("Events", x => x.ObservationCount)
            .Number("Findings before", x => x.PreviousFindingCount)
            .Number("Findings after", x => x.CurrentFindingCount)
            .Text("New requirements", x => x.NewSourceRequirements, wide: true)
            .Section("New findings", static x => x.Appearing)
            .Section("Findings that disappear", static x => x.Disappearing)
            .Because(static x => x.Diagnostics, "Incomplete because"));
        // Findings have a view of their own at the prompt; this one is for the lines of a comparison.
        Add(static () => new ResultView<EventDetectionFinding>("Finding")
            .State("Severity", static x => Severity(x.Severity))
            .Text("Finding", x => x.Title, wide: true)
            .Text("Involved", EventViewFindings.Involved)
            .Time("Started", static x => x.StartTimeUtc)
            .Text("Computer", EventViewFindings.Computers));
        Add(static () => new ResultView<EventDetectionPlanExplanation>("Detection plan").AsList()
            .Number("Rule count", x => x.RuleCount)
            .Number("Rules that count or correlate", x => x.StatefulRuleCount)
            .Text("Event types", x => x.RequiredEventTypes, wide: true)
            .Detail("Plan", static x => Short(x.PlanHash))
            .Section("Rules", static x => x.Rules));
        Add(static () => new ResultView<EventDetectionRulePlanExplanation>("Planned rule")
            .Text("Title", x => x.Title, wide: true)
            .Text("Kind", static x => x.Kind)
            .Text("Event types", x => x.EventTypes)
            .Text("Event IDs", static x => x.EventIds)
            .Text("Logs", x => x.Channels)
            .Text("Rule ID", x => x.RuleId, wide: true));
        Add(static () => new ResultView<EventDetectionRuleTrace>("Rule trace")
            .Verdict("Result", static x => x.Suppressed ? ResultState.Quiet("Suppressed") : x.Accepted ? ResultState.Good("Accepted") : ResultState.Quiet("Not matched"))
            .Text("Rule", x => x.Title, wide: true)
            .Text("Outcome", x => x.Outcome, wide: true)
            .Detail("Event", static x => x.ObservationIdentity)
            .Section("Conditions", static x => x.Conditions));
        Add(static () => new ResultView<EventDetectionConditionResult>("Condition")
            .State("Met", static x => ResultState.Of(x.Satisfied, "Yes", "No"))
            .Text("Condition", x => x.Condition, wide: true)
            .Text("Detail", x => x.Detail, wide: true));
        Add(static () => new ResultView<EventAnalysisContractDescriptor>("Analysis contract")
            .Text("Kind", x => x.Kind)
            .Text("Version", static x => EventViewText.Number(x.SchemaVersion))
            .Text("Schema ID", static x => SchemaId(x.JsonSchema), wide: true)
            .Size("Size", static x => System.Text.Encoding.UTF8.GetByteCount(x.JsonSchema)));
    }

    private static string SchemaId(string schema) {
        try {
            using System.Text.Json.JsonDocument document = System.Text.Json.JsonDocument.Parse(schema);
            return document.RootElement.TryGetProperty("$id", out System.Text.Json.JsonElement id) ? id.ToString() : string.Empty;
        } catch (System.Text.Json.JsonException) {
            return string.Empty;
        }
    }

    private sealed class RuleChange {
        internal RuleChange(string ruleId, ResultState state) {
            RuleId = ruleId;
            State = state;
        }

        internal string RuleId { get; }
        internal ResultState State { get; }
    }

    /// <summary>One Sigma rule, whether it can run or not.</summary>
    private sealed class SigmaRule {
        internal SigmaRule(EventDetectionRuleDefinition rule) {
            Title = rule.Title;
            Id = rule.SourceId.Length > 0 ? rule.SourceId : rule.RuleId;
            Severity = rule.Severity;
            State = ResultState.Good("Yes");
        }

        internal SigmaRule(SigmaSkippedRule rule) {
            Title = rule.Title.Length > 0 ? rule.Title : System.IO.Path.GetFileName(rule.Path) ?? string.Empty;
            Id = rule.Id;
            Reason = rule.Reason;
            State = ResultState.Bad(rule.IsMalformed ? "No, malformed" : "No");
        }

        internal string Title { get; }
        internal string Id { get; }
        internal EventDetectionSeverity? Severity { get; }
        internal string Reason { get; } = string.Empty;
        internal ResultState State { get; }
    }
}
