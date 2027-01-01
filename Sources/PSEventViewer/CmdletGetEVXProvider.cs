using System.Globalization;
using EventViewerX.Providers;

namespace PSEventViewer;

/// <summary>Lists event providers and the events they can write.</summary>
/// <para>Finds the providers that are registered on this computer or on another one. Patterns list the providers at once, and the details of one are read when they are used for the first time. An exact name, -AsResult and -IncludeEvents read a provider before it is returned, except for its help link.</para>
/// <para>The package parameter sets look into a portable .evxprovider file, or list the custom providers that EventViewerX installed on this computer.</para>
/// <example>
///   <summary>Inspect providers and linked channels</summary>
///   <code>Get-EVXProvider -Name '*Security*' | Select-Object Name, LogLinks</code>
///   <para>Returns the providers with the logs they write to.</para>
/// </example>
/// <example>
///   <summary>Retain the historical string-only output</summary>
///   <code>Get-EVXProvider -Name '*IIS*' -NameOnly</code>
///   <para>Outputs only provider names for scripts that need strings.</para>
/// </example>
/// <example>
///   <summary>Inspect one portable provider package</summary>
///   <code>Get-EVXProvider -Path .\Contoso.Scanner-1.0.0.evxprovider</code>
///   <para>Checks the package and returns its events and its signature.</para>
/// </example>
/// <example>
///   <summary>List EventViewerX-managed installed packages</summary>
///   <code>Get-EVXProvider -InstalledPackage | Select-Object ProviderName, PackageVersion, IsActive, IsRegistered</code>
///   <para>Uses the package inventory parameter set of the same provider catalog command.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXProvider.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXProviderPackage.md">New-EVXProviderPackage</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Install-EVXProviderPackage.md">Install-EVXProviderPackage</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Uninstall-EVXProviderPackage.md">Uninstall-EVXProviderPackage</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXProviderDefinition.md">Test-EVXProviderDefinition</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Custom-Providers.md">Custom provider guide</seealso>
[Cmdlet(VerbsCommon.Get, "EVXProvider", DefaultParameterSetName = "Registered")]
[OutputType(typeof(EventProviderMetadataSnapshot))]
[OutputType(typeof(EventProviderCatalogResult))]
[OutputType(typeof(EventProviderPackage))]
[OutputType(typeof(InstalledEventProviderPackage))]
[OutputType(typeof(string))]
public sealed class CmdletGetEVXProvider : AsyncPSCmdlet {
    /// <summary>Provider names or wildcard patterns.</summary>
    [Parameter(Position = 0, ParameterSetName = "Registered")]
    [ArgumentCompleter(typeof(ProviderNameCompleter))]
    public string[] Name { get; set; } = new[] { "*" };

    /// <summary>Portable .evxprovider package to verify and inspect.</summary>
    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true, ParameterSetName = "Package")]
    [Alias("FullName", "OutputPath", "PackagePath")]
    public string? Path { get; set; }

    /// <summary>Lists providers installed through EventViewerX packages.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "InstalledPackage")]
    public SwitchParameter InstalledPackage { get; set; }

    /// <summary>Remote computer name. Omit for the local computer.</summary>
    [Parameter(ParameterSetName = "Registered")]
    [Alias("ComputerName", "Cn", "ServerName")]
    [Selection(LeaveOutTo = "use this computer")]
    public string? MachineName { get; set; }

    /// <summary>Credentials for a remote provider catalog.</summary>
    [Credential]
    [Parameter(ParameterSetName = "Registered")]
    public PSCredential? Credential { get; set; }

    /// <summary>Authentication package for the remote session.</summary>
    [Parameter(ParameterSetName = "Registered")]
    public EventLogAuthentication Authentication { get; set; }

    /// <summary>Maximum time for remote RPC preflight and session establishment.</summary>
    [Parameter(ParameterSetName = "Registered")]
    [Alias("SessionTimeoutMs")]
    [ValidateRange(1, int.MaxValue)]
    public int TimeoutMs { get; set; } = 5000;

    /// <summary>Culture used for provider display metadata.</summary>
    [Parameter(ParameterSetName = "Registered")]
    public CultureInfo? Culture { get; set; }

    /// <summary>Includes all provider event definitions and templates.</summary>
    [Parameter(ParameterSetName = "Registered")]
    public SwitchParameter IncludeEvents { get; set; }

    /// <summary>Returns provider names instead of metadata snapshots.</summary>
    [Parameter(ParameterSetName = "Registered")]
    public SwitchParameter NameOnly { get; set; }

    /// <summary>Returns one success/failure result for every matching provider.</summary>
    [Parameter(ParameterSetName = "Registered")]
    public SwitchParameter AsResult { get; set; }

    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        if (ParameterSetName == "Package") {
            try {
                WriteObject(
                    EventProviderPackageReader.Open(
                        FileSystemPathAttribute.Resolve(SessionState, Path!)));
            } catch (Exception exception) {
                WriteError(new ErrorRecord(
                    exception,
                    "EVXProviderPackageReadFailed",
                    ErrorCategory.InvalidData,
                    Path));
            }
            return Task.CompletedTask;
        }
        if (ParameterSetName == "InstalledPackage") {
            WriteObject(
                EventProviderPackageManager.GetInstalled(),
                enumerateCollection: true);
            return Task.CompletedTask;
        }

        if (NameOnly && AsResult) {
            throw new PSArgumentException(
                "NameOnly and AsResult are mutually exclusive.");
        }
        if (NameOnly && IncludeEvents) {
            throw new PSArgumentException(
                "IncludeEvents cannot be combined with NameOnly.");
        }
        var query = new EventLogCatalogQuery {
            MachineName = MachineName,
            Credential = Credential?.GetNetworkCredential(),
            Authentication = Authentication,
            ConnectionTimeoutMilliseconds = TimeoutMs,
            Culture = Culture,
            IncludeEvents = IncludeEvents,
            // A pattern can match more than a thousand providers. Whoever names one wants to know now what is wrong with it.
            ReadDetailsOnDemand = !AsResult && !IncludeEvents && Name?.All(WildcardPattern.ContainsWildcardCharacters) == true
        };
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (NameOnly) {
            foreach (string providerName in
                     EventLogCatalog.GetProviderNames(
                         query,
                         Name,
                         CancelToken)) {
                found.Add(providerName);
                WriteObject(providerName);
            }
            ReportMissing(found);
            return Task.CompletedTask;
        }
        foreach (EventProviderCatalogResult result in
                 EventLogCatalog.GetProviders(
                     query,
                     Name,
                     CancelToken)) {
            CancelToken.ThrowIfCancellationRequested();
            found.Add(result.ProviderName);
            if (AsResult) {
                WriteObject(result);
                continue;
            }
            if (!result.Success) {
                WriteError(new ErrorRecord(
                    result.Exception!,
                    "EVXProviderMetadataFailed",
                    ErrorCategory.ReadError,
                    result.ProviderName));
                continue;
            }
            // Get-EVXEvent takes this name from the pipeline, as Get-WinEvent does.
            var provider = new PSObject(result.Provider);
            provider.Properties.Add(new PSAliasProperty("ProviderName", nameof(EventProviderMetadataSnapshot.Name)));
            WriteObject(provider);
        }
        ReportMissing(found);
        return Task.CompletedTask;
    }

    private void ReportMissing(HashSet<string> found) {
        foreach (string name in (Name ?? Array.Empty<string>()).Where(name => !string.IsNullOrWhiteSpace(name) && !WildcardPattern.ContainsWildcardCharacters(name) && !found.Contains(name.Trim()))) {
            string computer = string.IsNullOrWhiteSpace(MachineName) ? Environment.MachineName : MachineName!;
            WriteError(new ErrorRecord(new ItemNotFoundException($"No provider named '{name}' is registered on {computer}."), "EVXProviderNotFound", ErrorCategory.ObjectNotFound, name));
        }
    }
}
