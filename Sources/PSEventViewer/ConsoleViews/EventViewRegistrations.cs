using System.Runtime.CompilerServices;
using ConsoleMonster.Layout;
using ConsoleMonster.PowerShell.Display;
using ConsoleMonster.Widgets;
using EventViewerX.Presentation;

namespace PSEventViewer.ConsoleViews;

/// <summary>Connects the console views to the objects that the cmdlets return.</summary>
internal static class EventViewRegistrations {
    private static readonly Version ViewVersion = new(1, 0);
    private static readonly string[] TypeNames = { typeof(EventObject).FullName!, typeof(EventTypeRecord).FullName!, typeof(EventDetectionFinding).FullName! };

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static IDisposable Create() {
        ModuleLease lease = DefaultDisplay.RegisterModule("PSEventViewer", ViewVersion, TypeNames, minimumFeatureLevel: 5);
        try {
            Events(lease, typeof(EventObject), "PSEventViewer.Events", scope: null);
            // Each event type has its own columns, so records of different types are never put in one table.
            Events(lease, typeof(EventTypeRecord), "PSEventViewer.Records", static value => ((EventTypeRecord)value).TypeName)
                .IncludeDerivedTypes = true;
            Findings(lease);
            DefaultDisplayGenericView view = lease.RegisterGenericView("PSEventViewer.Generic", ViewVersion, new[] { "EventViewerX", "PSEventViewer" });
            view.SeverityMembers.Add("Severity");
            view.Units["*Bytes"] = DefaultDisplayUnit.Bytes;
            view.Units["*Milliseconds"] = DefaultDisplayUnit.Milliseconds;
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
        registration.SingleRecordBuilder = static (value, _) => EventConsoleViews.Finding((EventDetectionFinding)value);
        registration.CollectedBuilder = static (batch, _) => EventConsoleViews.Findings(batch.Cast<EventDetectionFinding>().ToArray());
        registration.StreamingHeaderBuilder = static (_, _) => Header("Detections");
        registration.Streaming = new DefaultDisplayStreaming(static () => new FindingSummary(), static (state, value) => {
            var summary = (FindingSummary)state!;
            summary.Add((EventDetectionFinding)value);
            return summary;
        }, static (state, _, _) => ((FindingSummary)state!).Build());
    }

    private static EventReportSection Section(IReadOnlyList<object> batch) => EventReportEngine.Create(batch).Sections[0];

    private static IWidget Header(string title) => new ConsoleViewFrame(new ViewHeader(title) { Streaming = true });
}
