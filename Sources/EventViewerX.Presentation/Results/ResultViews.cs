namespace EventViewerX.Presentation;

/// <summary>The views of everything that commands return besides events and findings.</summary>
internal static partial class ResultViews {
    private static readonly Dictionary<Type, Lazy<ResultView>> Views = new();

    static ResultViews() {
        AddLogs();
        AddProviders();
        AddReadiness();
        AddDetections();
        AddQueries();
        AddStorage();
        AddInvestigations();
        AddReports();
    }

    /// <summary>Every type with a view, also the ones that only appear inside another result.</summary>
    internal static IReadOnlyCollection<Type> Types => Views.Keys;

    /// <summary>The view of exactly this type, or null.</summary>
    internal static ResultView? Find(Type type) => Views.TryGetValue(type, out Lazy<ResultView>? view) ? view.Value : null;

    // A view is built when it is needed, so importing the module stays fast.
    private static void Add<T>(Func<ResultView<T>> create) => Views.Add(typeof(T), new Lazy<ResultView>(create));

    private static ResultState Severity(EventDetectionSeverity severity) => severity switch {
        EventDetectionSeverity.Critical => ResultState.Bad("Critical"),
        EventDetectionSeverity.High => ResultState.Bad("High"),
        EventDetectionSeverity.Medium => ResultState.Warning("Medium"),
        EventDetectionSeverity.Low => ResultState.Quiet("Low"),
        _ => ResultState.Quiet("Info")
    };

    private static ResultState YesNo(bool value) => value ? new ResultState("Yes", ResultTone.Plain) : ResultState.Quiet("No");

    /// <summary>Nothing instead of a zero that only means "not asked for".</summary>
    private static object? NotZero(long value) => value == 0 ? null : value;

    private static string Short(string? hash) => hash is { Length: > 16 } ? hash.Substring(0, 16) : hash ?? string.Empty;

    private static IEnumerable<string> Logs(IEnumerable<EventSourceDefinition> sources) => sources.Select(static source => EventViewText.Provider(source.LogName));

    private static IEnumerable<string> Named(IEnumerable<EventPrerequisite> items, EventRequirementKind kind) => items.Where(item => item.Kind == kind).Select(Named);

    /// <summary>A prerequisite, with the outcomes that have to be audited.</summary>
    private static string Named(EventPrerequisite item) => item.AuditOutcomes == EventAuditOutcome.None ? item.Name
        : item.Name + " (" + item.AuditOutcomes.ToString().ToLowerInvariant() + ")";
}
