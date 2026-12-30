namespace PSEventViewer;

/// <summary>Finds the computers to read events from, such as the domain controllers of a domain or forest.</summary>
/// <para>Returns this computer by default. The current domain, the current forest, named domains and forests, and trusted forests are searched only when asked for. A domain that can not be reached is reported, and the others are still returned.</para>
/// <example>
///   <summary>Return the local machine</summary>
///   <code>Get-EVXTarget</code>
///   <para>No Active Directory discovery occurs.</para>
/// </example>
/// <example>
///   <summary>Discover the current forest</summary>
///   <code>Get-EVXTarget -ActiveDirectory CurrentForest</code>
///   <para>Returns the domain controllers, and the domains that could not be read.</para>
/// </example>
/// <example>
///   <summary>Discover a named domain</summary>
///   <code>Get-EVXTarget -ActiveDirectory Domain -Name ad.example.com -Credential (Get-Credential)</code>
///   <para>The credential is used only for this domain.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXTarget.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXReadiness.md">Test-EVXReadiness</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXRequirement.md">Get-EVXRequirement</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXKerberosImpact.md">Get-EVXKerberosImpact</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(VerbsCommon.Get, "EVXTarget")]
[OutputType(typeof(EventTargetDiscoveryResult))]
public sealed class CmdletGetEVXTarget : AsyncPSCmdlet {
    /// <summary>Where to look for computers. Without it, only this computer.</summary>
    [Parameter(Position = 0)]
    public EventTargetDiscoveryScope ActiveDirectory { get; set; } = EventTargetDiscoveryScope.LocalMachine;

    /// <summary>DNS name required by Domain or Forest scope.</summary>
    [Parameter]
    public string? Name { get; set; }

    /// <summary>Traverses forest trusts only when forest discovery was explicitly selected.</summary>
    [Parameter]
    public SwitchParameter IncludeTrustedForests { get; set; }

    /// <summary>Credential used only for a named domain or forest.</summary>
    [Credential]
    [Parameter]
    public PSCredential? Credential { get; set; }

    /// <summary>Total discovery budget in milliseconds.</summary>
    [Parameter]
    [ValidateRange(1, int.MaxValue)]
    public int TimeoutMs { get; set; } = 30000;

    /// <summary>Most domains to look at.</summary>
    [Parameter]
    [ValidateRange(1, int.MaxValue)]
    public int MaximumDomainCount { get; set; } = 64;

    /// <summary>Most computers to return.</summary>
    [Parameter]
    [ValidateRange(1, int.MaxValue)]
    public int MaximumTargetCount { get; set; } = 1024;

    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        var request = new EventTargetDiscoveryRequest {
            Scope = ActiveDirectory,
            Name = Name,
            IncludeTrustedForests = IncludeTrustedForests.IsPresent,
            Credential = Credential?.GetNetworkCredential(),
            Timeout = TimeSpan.FromMilliseconds(TimeoutMs),
            MaximumDomainCount = MaximumDomainCount,
            MaximumTargetCount = MaximumTargetCount
        };
        EventTargetDiscoveryResult result = EventTargetResolver.Resolve(request, CancelToken);
        WriteObject(result);
        return Task.CompletedTask;
    }
}
