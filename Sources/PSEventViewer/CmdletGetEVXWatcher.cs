using System;
using System.Linq;
using System.Management.Automation;
using EventViewerX;

namespace PSEventViewer {
    /// <summary>Lists the running event watchers.</summary>
    /// <para>Shows the log, computer, filters and state of each watcher of this PowerShell session, by ID or name.</para>
    /// <example>
    ///   <summary>List all watchers</summary>
    ///   <code>Get-EVXWatcher</code>
    ///   <para>Shows every currently running watcher.</para>
    /// </example>
    /// <example>
    ///   <summary>Filter by name</summary>
    ///   <code>Get-EVXWatcher -Name SecurityWatcher</code>
    ///   <para>Returns only watchers whose name matches SecurityWatcher.</para>
    /// </example>
    /// <example>
    ///   <summary>Select by Id</summary>
    ///   <code>Get-EVXWatcher -Id 'd9b0e4d1-2d0e-4fa2-9b8f-5b6d2a0ad111'</code>
    ///   <para>Retrieves a specific watcher instance using its identifier.</para>
    /// </example>
    /// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXWatcher.md">Online version</seealso>
    /// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Start-EVXWatcher.md">Start-EVXWatcher</seealso>
    /// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Stop-EVXWatcher.md">Stop-EVXWatcher</seealso>
    /// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Watch-EVXEvent.md">Watch-EVXEvent</seealso>
    /// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
    [Cmdlet(VerbsCommon.Get, "EVXWatcher")]
    [OutputType(typeof(WatcherInfo))]
    public sealed class CmdletGetEVXWatcher : PSCmdlet {
        /// <summary>
        /// Identifiers of watchers to retrieve.
        /// </summary>
        [Parameter(Position = 0, ValueFromPipelineByPropertyName = true)]
        public Guid[] Id { get; set; } = Array.Empty<Guid>();

        /// <summary>
        /// Name of the watcher to return.
        /// </summary>
        [Parameter]
        [ArgumentCompleter(typeof(WatcherNameCompleter))]
        public string? Name { get; set; }

        /// <summary>
        /// Outputs watcher information matching the provided parameters.
        /// </summary>
        protected override void ProcessRecord() {
            var watchers = string.IsNullOrWhiteSpace(Name) ? WatcherManager.GetWatchers() : PowerShellWatcherSelection.Find(Name!);
            if (watchers == null) {
                return;
            }
            if (Id != null && Id.Length > 0) {
                watchers = watchers.Where(w => Id.Contains(w.Id)).ToList();
            }
            foreach (var watcher in watchers) {
                WriteObject(watcher);
            }
        }
    }
}
