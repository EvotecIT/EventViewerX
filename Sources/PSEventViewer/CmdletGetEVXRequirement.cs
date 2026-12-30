namespace PSEventViewer;

/// <summary>Shows which logs, event IDs and audit policies an event type needs.</summary>
/// <para>Use it to find out what has to be turned on before events can be collected. Test-EVXReadiness checks the same requirements on real computers.</para>
/// <example>
///   <summary>Inspect weak-authentication requirements</summary>
///   <code>Get-EVXRequirement -Type ADUserLogonNTLMv1, KerberosServiceTicket</code>
///   <para>Returns the required channels, event IDs, audit outcomes, volume guidance, and Microsoft references.</para>
/// </example>
/// <example>
///   <summary>Inspect every built-in type</summary>
///   <code>Get-EVXRequirement</code>
///   <para>Returns one requirement object for each leaf and composite definition.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXRequirement.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXReadiness.md">Test-EVXReadiness</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXTarget.md">Get-EVXTarget</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXKerberosImpact.md">Get-EVXKerberosImpact</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(VerbsCommon.Get, "EVXRequirement")]
[OutputType(typeof(EventTypeRequirement))]
public sealed class CmdletGetEVXRequirement : AsyncPSCmdlet {
    /// <summary>Built-in event types to inspect. Omit to return every type.</summary>
    [Parameter(Position = 0, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    public EventType[] Type { get; set; } = Array.Empty<EventType>();

    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        IReadOnlyList<EventTypeRequirement> requirements = Type.Length == 0
            ? EventRequirementCatalog.GetRequirements()
            : Type.Distinct().Select(EventRequirementCatalog.GetRequirement).ToArray();
        foreach (EventTypeRequirement requirement in requirements) {
            CancelToken.ThrowIfCancellationRequested();
            WriteObject(requirement);
        }
        return Task.CompletedTask;
    }
}
