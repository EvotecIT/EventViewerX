namespace EventViewerX.Forwarding;

/// <summary>Describes a system that receives events and findings from an <see cref="EventForwarder"/>.</summary>
public abstract class EventForwardTarget {
    private protected EventForwardTarget() { }

    /// <summary>Short description for logs and confirmation prompts. It never contains a secret.</summary>
    public abstract string Description { get; }

    internal abstract IEventForwardTransport CreateTransport(EventForwarderOptions options);
}

/// <summary>Encodes records for one target and delivers complete batches to it.</summary>
internal interface IEventForwardTransport : IDisposable {
    /// <summary>Largest batch the target accepts, before compression.</summary>
    int MaximumBatchBytes { get; }

    /// <summary>Largest single record the target accepts.</summary>
    int MaximumRecordBytes { get; }

    void WriteEvent(MemoryStream output, EventObject source, EventForwardDetail detail);

    void WriteFinding(MemoryStream output, EventDetectionFinding finding);

    /// <summary>Adds an encoded record to a batch together with the separators the target expects.</summary>
    void Append(EventForwardBatch batch, MemoryStream record);

    /// <summary>Makes one delivery attempt. Failures are reported as <see cref="EventForwardException"/>.</summary>
    Task SendAsync(EventForwardBatch batch, CancellationToken cancellationToken);
}

/// <summary>Amount of an event that is encoded. Later values are used when a record is too large for the target.</summary>
internal enum EventForwardDetail {
    WithXml,
    WithMessage,
    WithoutMessage
}

/// <summary>Reusable buffer with the encoded records of one delivery.</summary>
internal sealed class EventForwardBatch {
    internal MemoryStream Content { get; } = new();

    /// <summary>End offset of each record, for targets that send records separately.</summary>
    internal List<int> RecordEnds { get; } = new();

    internal int Count => RecordEnds.Count;

    internal void Add(MemoryStream record) {
        Content.Write(record.GetBuffer(), 0, checked((int)record.Length));
        RecordEnds.Add(checked((int)Content.Length));
    }

    internal void Clear() {
        Content.SetLength(0);
        RecordEnds.Clear();
    }
}
