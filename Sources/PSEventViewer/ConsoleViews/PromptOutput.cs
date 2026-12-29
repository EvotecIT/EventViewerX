using System.Management.Automation.Host;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using ConsoleMonster.PowerShell.Display;
using EventViewerX.Presentation;

namespace PSEventViewer.ConsoleViews;

/// <summary>Tells whether a command's output would only be shown at the prompt, so that a screen can take its place.</summary>
/// <remarks>PowerShell has no public way to ask. Whatever can't be read counts as "someone uses the objects".</remarks>
internal static class PromptOutput {
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>False for a variable, another command, a file, a job, remoting, a transcript, and consoles without the module's views.</summary>
    internal static bool CanShowScreen(PSCmdlet cmdlet) {
        if (cmdlet.Host?.Name != "ConsoleHost" || !ModuleDefaultViews.IsActive("PSEventViewer") ||
            cmdlet.MyInvocation.PipelinePosition < cmdlet.MyInvocation.PipelineLength ||
            cmdlet.MyInvocation.BoundParameters.ContainsKey("OutVariable") ||
            cmdlet.MyInvocation.BoundParameters.ContainsKey("PipelineVariable")) {
            return false;
        }
        try {
            return FeedsPrompt(cmdlet) && !IsTranscribing(cmdlet.Host) && TerminalSupportsScreen();
        } catch (Exception exception) when (exception is not PipelineStoppedException) {
            return false;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TerminalSupportsScreen() => EventWatchScreen.IsSupported;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool FeedsPrompt(PSCmdlet cmdlet) {
        object? downstream = Member(Member(cmdlet.CommandRuntime, "OutputPipe"), "DownstreamCmdlet");
        return Member(downstream, "CommandInfo") is CommandInfo command &&
               string.Equals(command.Name, "Out-Default", StringComparison.OrdinalIgnoreCase) &&
               (command is CmdletInfo && string.Equals(command.ModuleName, "Microsoft.PowerShell.Core", StringComparison.OrdinalIgnoreCase) ||
                DefaultDisplay.IsOwnedBroker(command));
    }

    private static bool IsTranscribing(PSHost host) {
        object? data = typeof(PSHostUserInterface).GetProperty("TranscriptionData", Flags)?.GetValue(host.UI, null);
        return Member(data, "Transcripts") is not ICollection { Count: 0 } || Member(data, "SystemTranscript") != null;
    }

    private static object? Member(object? value, string name) {
        Type? type = value?.GetType();
        return type?.GetProperty(name, Flags)?.GetValue(value, null) ?? type?.GetField(name, Flags)?.GetValue(value);
    }
}
