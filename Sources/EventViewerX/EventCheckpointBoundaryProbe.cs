namespace EventViewerX;

internal enum EventCheckpointBoundaryProbeState {
    Found,
    ExhaustedWithoutMatch,
    LimitReached
}

internal readonly struct EventCheckpointBoundaryProbeResult {
    internal EventCheckpointBoundaryProbeResult(
        EventCheckpointBoundaryProbeState state,
        EventObject? boundaryEvent) {

        State = state;
        BoundaryEvent = boundaryEvent;
    }

    internal EventCheckpointBoundaryProbeState State { get; }

    internal EventObject? BoundaryEvent { get; }
}

/// <summary>Looks for the event of a saved position among events that come newest first.</summary>
internal static class EventCheckpointBoundaryProbe {
    internal static EventCheckpointBoundaryProbeResult Find(
        IEnumerable<EventObject> events,
        long checkpoint,
        long maximumEvents) {

        if (events == null) {
            throw new ArgumentNullException(nameof(events));
        }
        if (maximumEvents <= 0) {
            throw new ArgumentOutOfRangeException(nameof(maximumEvents));
        }

        long inspected = 0;
        foreach (EventObject eventObject in events) {
            if (inspected >= maximumEvents) {
                return new EventCheckpointBoundaryProbeResult(
                    EventCheckpointBoundaryProbeState.LimitReached,
                    boundaryEvent: null);
            }
            inspected++;
            long? position = EventCheckpointBoundaryIdentity.GetPosition(eventObject);
            if (position < checkpoint) {
                break;
            }
            if (position == checkpoint) {
                return new EventCheckpointBoundaryProbeResult(
                    EventCheckpointBoundaryProbeState.Found,
                    eventObject);
            }
        }

        return new EventCheckpointBoundaryProbeResult(
            EventCheckpointBoundaryProbeState.ExhaustedWithoutMatch,
            boundaryEvent: null);
    }
}
