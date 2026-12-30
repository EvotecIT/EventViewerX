using System.Runtime.CompilerServices;
using ConsoleMonster.Layout;
using ConsoleMonster.PowerShell.Display;
using ConsoleMonster.Widgets;
using EventViewerX.Presentation;

namespace PSEventViewer.ConsoleViews;

/// <summary>Connects the console views to the objects that the cmdlets return.</summary>
internal static class EventViewRegistrations {
    private static readonly Version ViewVersion = new(1, 0);
    private static readonly Type[] Listed = { typeof(EventObject), typeof(EventTypeRecord), typeof(EventDetectionFinding), typeof(EventReportRow) };

    /// <summary>
    /// What a view holds for a result. Without it, ConsoleMonster measures everything that a result refers to, such as the
    /// session of a watcher or the events of a finding, and leaves large ones to the table of PowerShell.
    /// </summary>
    private static readonly Dictionary<Type, Func<object, long>> Sizes = new() {
        [typeof(EventDetectionFinding)] = static value => 4096 + ((EventDetectionFinding)value).Evidence.Count * 1024L,
        [typeof(EventDetectionFixtureResult)] = static _ => 4096,
        [typeof(EventDetectionPack)] = static _ => 4096,
        [typeof(WatcherInfo)] = static _ => 4096
    };

    /// <summary>One result that holds everything there is to show.</summary>
    private static readonly Dictionary<Type, Func<object, IWidget>> Whole = new() {
        [typeof(EventReport)] = static value => EventConsoleViews.Report((EventReport)value),
        [typeof(EventAggregationResult)] = static value => EventConsoleViews.Measures((EventAggregationResult)value),
        [typeof(KerberosRc4ImpactReport)] = static value => EventConsoleViews.KerberosImpact((KerberosRc4ImpactReport)value),
        [typeof(EventDetectionExecutionResult)] = static value => EventConsoleViews.Findings(((EventDetectionExecutionResult)value).Findings, ((EventDetectionExecutionResult)value).Coverage),
        [typeof(EventTypeDefinition)] = EventConsoleViews.Type,
        [typeof(EventDefinition)] = EventConsoleViews.Type
    };

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static IDisposable Create() {
        (Type Type, bool IsAlone, bool IsWhole)[] results = EventConsoleViews.ResultTypes.Where(static item => !Listed.Contains(item.Type) && !Whole.ContainsKey(item.Type)).ToArray();
        ModuleLease lease = DefaultDisplay.RegisterModule("PSEventViewer", ViewVersion,
            Listed.Concat(Whole.Keys).Concat(results.Select(static item => item.Type)).Select(static type => type.FullName!).ToArray(), minimumFeatureLevel: 6);
        try {
            Events(lease, typeof(EventObject), "PSEventViewer.Events", scope: null);
            // Each event type has its own columns, so records of different types are never put in one table.
            Events(lease, typeof(EventTypeRecord), "PSEventViewer.Records", static value => ((EventTypeRecord)value).TypeName)
                .IncludeDerivedTypes = true;
            Findings(lease);
            Stored(lease);
            foreach (KeyValuePair<Type, Func<object, IWidget>> view in Whole) {
                lease.Register(view.Key.FullName!, View(view.Key), ViewVersion, DefaultDisplayBatch.Single, null, (batch, _) => view.Value(batch[0]), runtimeType: view.Key)
                    // The result is drawn at once, so its size does not matter.
                    .RecordSize = static _ => 4096;
            }
            foreach ((Type type, bool alone, bool whole) in results) { Results(lease, type, alone, whole); }
            DefaultDisplayGenericView generic = lease.RegisterGenericView("PSEventViewer.Generic", ViewVersion, new[] { "EventViewerX", "PSEventViewer" });
            // Verdicts such as IsComplete are computed. The types whose properties cost something have views of their own.
            generic.ReadComputedProperties = true;
            generic.SeverityMembers.Add("Severity");
            generic.Units["*Bytes"] = DefaultDisplayUnit.Bytes;
            generic.Units["*Milliseconds"] = DefaultDisplayUnit.Milliseconds;
            return lease;
        } catch {
            lease.Dispose();
            throw;
        }
    }

    /// <summary>A short result becomes a frame. A long one is listed while it arrives, with the summary at its end.</summary>
    private static DefaultDisplayRegistration Events(ModuleLease lease, Type type, string view, Func<object, string>? scope) {
        DefaultDisplayRegistration registration = lease.Register(type.FullName!, view, ViewVersion, DefaultDisplayBatch.Stream, null,
            static (batch, _) => EventConsoleViews.EventRows(Section(batch)), scopeSelector: scope, runtimeType: type);
        registration.SingleRecordBuilder = static (value, _) => EventConsoleViews.Events(new[] { value });
        registration.CollectedBuilder = static (batch, _) => EventConsoleViews.Events(batch);
        registration.StreamingHeaderBuilder = static (first, _) => Header(Section(new[] { first }) is { Kind: not EventReportSectionKind.Generic } section ? section.DisplayName : "Events");
        registration.Streaming = new DefaultDisplayStreaming(static () => new EventSummary(), static (state, value) => {
            var summary = (EventSummary)state!;
            summary.Add(Section(new[] { value }));
            return summary;
        }, static (state, _, _) => ((EventSummary)state!).Build());
        return registration;
    }

    private static void Findings(ModuleLease lease) {
        DefaultDisplayRegistration registration = lease.Register(typeof(EventDetectionFinding).FullName!, "PSEventViewer.Findings", ViewVersion,
            DefaultDisplayBatch.Stream, null, static (batch, _) => EventConsoleViews.FindingRows(batch.Cast<EventDetectionFinding>()), runtimeType: typeof(EventDetectionFinding));
        registration.RecordSize = Sizes[typeof(EventDetectionFinding)];
        registration.SingleRecordBuilder = static (value, _) => EventConsoleViews.Finding((EventDetectionFinding)value);
        registration.CollectedBuilder = static (batch, _) => EventConsoleViews.Findings(batch.Cast<EventDetectionFinding>().ToArray());
        registration.StreamingHeaderBuilder = static (_, _) => Header("Detections");
        registration.Streaming = new DefaultDisplayStreaming(static () => new FindingSummary(), static (state, value) => {
            var summary = (FindingSummary)state!;
            summary.Add((EventDetectionFinding)value);
            return summary;
        }, static (state, _, _) => ((FindingSummary)state!).Build());
    }

    private static void Stored(ModuleLease lease) {
        DefaultDisplayRegistration registration = lease.Register(typeof(EventReportRow).FullName!, "PSEventViewer.Stored", ViewVersion,
            DefaultDisplayBatch.Stream, null, static (batch, _) => EventConsoleViews.StoredRows(batch.Cast<EventReportRow>().ToArray()), runtimeType: typeof(EventReportRow));
        registration.SingleRecordBuilder = static (value, _) => EventConsoleViews.Stored(new[] { (EventReportRow)value });
        registration.CollectedBuilder = static (batch, _) => EventConsoleViews.Stored(batch.Cast<EventReportRow>().ToArray());
        registration.StreamingHeaderBuilder = static (_, _) => Header("Stored events");
        registration.Streaming = new DefaultDisplayStreaming(static () => new ResultSummary(typeof(EventReportRow)), Count, static (state, _, _) => ((ResultSummary)state!).Build());
    }

    /// <summary>A verdict waits for the complete result. Everything else is listed while it arrives when it takes longer.</summary>
    private static void Results(ModuleLease lease, Type type, bool alone, bool whole) {
        Sizes.TryGetValue(type, out Func<object, long>? size);
        if (alone || whole) {
            lease.Register(type.FullName!, View(type), ViewVersion, alone ? DefaultDisplayBatch.Single : DefaultDisplayBatch.Collect, null, static (batch, _) => EventConsoleViews.Results(batch), runtimeType: type)
                .RecordSize = size;
            return;
        }
        DefaultDisplayRegistration registration = lease.Register(type.FullName!, View(type), ViewVersion, DefaultDisplayBatch.Stream, null,
            static (batch, _) => EventConsoleViews.ResultRows(batch), runtimeType: type);
        registration.RecordSize = size;
        registration.SingleRecordBuilder = static (value, _) => EventConsoleViews.Results(new[] { value });
        registration.CollectedBuilder = static (batch, _) => EventConsoleViews.Results(batch);
        registration.StreamingHeaderBuilder = (_, _) => Header(EventConsoleViews.ResultTitle(type));
        registration.Streaming = new DefaultDisplayStreaming(() => new ResultSummary(type), Count, static (state, _, _) => ((ResultSummary)state!).Build());
    }

    private static object? Count(object? state, object value) {
        ((ResultSummary)state!).Add(value);
        return state;
    }

    private static string View(Type type) => "PSEventViewer." + type.Name;

    private static EventReportSection Section(IReadOnlyList<object> batch) => EventReportEngine.Create(batch).Sections[0];

    private static IWidget Header(string title) => new ConsoleViewFrame(new ViewHeader(title) { Streaming = true });
}
