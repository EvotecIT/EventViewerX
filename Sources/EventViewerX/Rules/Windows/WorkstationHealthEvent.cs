namespace EventViewerX.Rules.Windows;

/// <summary>Common metadata for workstation application, service, storage, hardware and performance events.</summary>
public abstract class WorkstationHealthEvent : ProviderEventRule {
    /// <summary>Initializes a projection from the original event snapshot. Performance incident times are exposed separately.</summary>
    protected WorkstationHealthEvent(EventObject source, string typeName) : base(source, typeName) { }
}
