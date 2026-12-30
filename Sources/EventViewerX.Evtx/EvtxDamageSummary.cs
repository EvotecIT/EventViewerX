namespace EventViewerX.Evtx;

/// <summary>Counts the damage of a file by its kind, so that a badly damaged file does not take more memory.</summary>
internal sealed class EvtxDamageSummary {
    // Some messages contain positions, so a crafted file could have a different one in every record.
    private const int MaximumMessages = 50;
    private readonly Dictionary<(EvtxDamageKind Kind, string Message), (long Count, EvtxDamage First)> _groups = new();

    internal void Add(EvtxDamage damage) {
        var key = (damage.Kind, damage.Kind == EvtxDamageKind.Record ? damage.Message : string.Empty);
        if (!_groups.TryGetValue(key, out (long Count, EvtxDamage First) group) && _groups.Count >= MaximumMessages) {
            key = (damage.Kind, "They are damaged in other ways.");
            if (!_groups.TryGetValue(key, out group)) {
                damage = new EvtxDamage(damage.Kind, damage.RecordNumber, damage.FileOffset, key.Item2);
            }
        }
        _groups[key] = (group.Count + 1, group.Count == 0 || IsBefore(damage, group.First) ? damage : group.First);
    }

    // The reports name the first damage in the file, whichever end was read first.
    private static bool IsBefore(in EvtxDamage left, in EvtxDamage right) => left.Kind == EvtxDamageKind.Record && left.RecordNumber != right.RecordNumber
        ? left.RecordNumber < right.RecordNumber
        : left.FileOffset < right.FileOffset;

    internal void Report(Action<SavedEventReadDiagnostic>? diagnosticHandler) {
        if (diagnosticHandler == null) { return; }
        foreach ((long count, EvtxDamage first) in _groups.Values
                     .OrderBy(static item => item.First.Kind == EvtxDamageKind.Record)
                     .ThenBy(static item => item.First.Kind == EvtxDamageKind.Record ? item.First.RecordNumber : item.First.FileOffset)) {
            (string code, string message) = first.Kind switch {
                EvtxDamageKind.Record => ("EVXEVTX202", $"The parser skipped {count} record(s); first record number {first.RecordNumber}: {first.Message}"),
                EvtxDamageKind.ReplacedText => ("EVXEVTX203", $"{count} event(s) contain characters that XML cannot represent, first record number {first.RecordNumber}. Each such character was replaced by U+FFFD."),
                _ => (first.Kind == EvtxDamageKind.ChunkLayout ? "EVXEVTX003" : "EVXEVTX006", $"{count} chunk(s) are damaged: {first.Message} Parseable records were retained.")
            };
            diagnosticHandler(new SavedEventReadDiagnostic {
                Code = code,
                Severity = SavedEventReadDiagnosticSeverity.Warning,
                Message = message,
                FileOffset = first.FileOffset,
                Recovered = true,
                AffectsCompleteness = first.Kind is EvtxDamageKind.Record or EvtxDamageKind.ChunkLayout
            });
        }
    }
}
