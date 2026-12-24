using System.Globalization;

namespace EventViewerX.Sigma;

/// <summary>Compiled Sigma rules plus explicit unsupported-behavior diagnostics.</summary>
public sealed class SigmaCompilationResult {
    internal SigmaCompilationResult(
        IReadOnlyList<IEventDetectionRule> rules,
        IReadOnlyList<SigmaDiagnostic> diagnostics,
        IReadOnlyList<SigmaSkippedRule> skippedRules,
        int ruleCount) {

        Rules = Array.AsReadOnly(rules.ToArray());
        Diagnostics = Array.AsReadOnly(diagnostics.ToArray());
        SkippedRules = Array.AsReadOnly(skippedRules.ToArray());
        RuleCount = ruleCount;
    }

    /// <summary>Native detection rules that can run. Rules that only serve as input of a correlation are part of that rule.</summary>
    public IReadOnlyList<IEventDetectionRule> Rules { get; }
    /// <summary>Rules and malformed files that do not run, each with its reason.</summary>
    public IReadOnlyList<SigmaSkippedRule> SkippedRules { get; }
    /// <summary>Number of supplied Sigma rules, including skipped ones. A malformed file counts as one.</summary>
    public int RuleCount { get; }
    /// <summary>Validation, mapping, and unsupported-feature diagnostics.</summary>
    public IReadOnlyList<SigmaDiagnostic> Diagnostics { get; }
    /// <summary>Whether every supplied Sigma document compiled without errors.</summary>
    public bool IsSupported => Diagnostics.All(static item => item.Severity != SigmaDiagnosticSeverity.Error);

    /// <summary>
    /// How many rules can run and how many were skipped. Add it to <see cref="EventDetectionCoverage.WithFailures"/> when
    /// rules were skipped, so an empty result is not read as a result of all rules.
    /// </summary>
    public string Summary {
        get {
            int malformed = SkippedRules.Count(static rule => rule.IsMalformed);
            string text = string.Format(CultureInfo.InvariantCulture, "{0:N0} of {1:N0} Sigma rules can run.",
                RuleCount - SkippedRules.Count, RuleCount);
            return SkippedRules.Count == 0
                ? text
                : text + string.Format(CultureInfo.InvariantCulture, " Skipped: {0:N0} unsupported, {1:N0} malformed.",
                    SkippedRules.Count - malformed, malformed);
        }
    }

    /// <summary>Returns the rules that can run, or fails when there are none.</summary>
    /// <param name="requireAll">Also fails when any rule was skipped.</param>
    /// <exception cref="InvalidDataException">No rule can run, or a rule was skipped although all are required.</exception>
    public IReadOnlyList<IEventDetectionRule> GetRules(bool requireAll) {
        if (requireAll && !IsSupported) {
            throw new InvalidDataException("Sigma input contains unsupported or invalid behavior: " +
                                           string.Join(" ", Diagnostics
                                               .Where(static item => item.Severity == SigmaDiagnosticSeverity.Error)
                                               .Select(static item => item.Message)));
        }
        if (Rules.Count == 0) {
            const int shown = 3;
            throw new InvalidDataException(
                "No Sigma rule can run. " + string.Join(" ", SkippedRules.Take(shown)) +
                (SkippedRules.Count > shown ? $" {SkippedRules.Count - shown} more were skipped." : string.Empty));
        }
        return Rules;
    }

    /// <summary>Compiles the rules into the shared EventViewerX detection engine. Fails when any rule was skipped.</summary>
    public EventDetectionPlan CompilePlan(EventDetectionTuning? tuning = null) => CompilePlan(tuning, requireAll: true);

    /// <summary>Compiles the rules that can run into the shared EventViewerX detection engine.</summary>
    /// <param name="tuning">Environment-specific changes.</param>
    /// <param name="requireAll">Fails when any rule was skipped. Otherwise it fails only when no rule can run.</param>
    public EventDetectionPlan CompilePlan(EventDetectionTuning? tuning, bool requireAll) =>
        EventDetectionPlan.Compile(GetRules(requireAll), tuning);
}
