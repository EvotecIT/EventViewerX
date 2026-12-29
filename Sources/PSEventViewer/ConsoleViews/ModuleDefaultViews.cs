using System.Management.Automation.Runspaces;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace PSEventViewer.ConsoleViews;

/// <summary>Turns the console views on and off with the module. An older ConsoleMonster that another module loaded keeps native formatting.</summary>
/// <remarks>No renderer type may appear here, because an older copy could fail to load the code that uses it.</remarks>
internal static class ModuleDefaultViews {
    private static readonly ConditionalWeakTable<Runspace, Imports> Sessions = new();
    private static readonly Version MinimumCore = new(2, 1, 1);

    internal static void Import(string moduleName, Func<IDisposable> factory, int minimumFeatureLevel) {
        Runspace? runspace = Runspace.DefaultRunspace;
        if (runspace == null || Environment.GetEnvironmentVariable("CONSOLEMONSTER_DEFAULT_VIEWS") == "0") return;
        // Loading the views takes a few hundred milliseconds. Scripts and scheduled tasks never show them.
        if (!Environment.UserInteractive || Console.IsOutputRedirected) return;
        Imports state = Sessions.GetValue(runspace, _ => new Imports());
        if (state.Leases.ContainsKey(moduleName)) return;
        try {
            string? reason = Incompatibility(minimumFeatureLevel);
            if (reason != null) { Diagnostic(state, moduleName, reason); return; }
            state.Leases.Add(moduleName, factory());
        }
        catch (Exception exception) when (exception is not PipelineStoppedException) {
            Diagnostic(state, moduleName, exception.Message);
        }
    }

    internal static void Remove(string moduleName) {
        Runspace? runspace = Runspace.DefaultRunspace;
        if (runspace == null || !Sessions.TryGetValue(runspace, out Imports? state)) return;
        if (!state.Leases.TryGetValue(moduleName, out IDisposable? lease)) return;
        state.Leases.Remove(moduleName);
        lease.Dispose();
    }

    internal static bool IsActive(string moduleName) =>
        Runspace.DefaultRunspace is Runspace runspace && Sessions.TryGetValue(runspace, out Imports? state) && state.Leases.ContainsKey(moduleName);

    private static string? Incompatibility(int minimumFeatureLevel) {
        Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
        Assembly[] core = assemblies.Where(assembly => assembly.GetName().Name == "ConsoleMonster").ToArray();
        Assembly[] display = assemblies.Where(assembly => assembly.GetName().Name == "ConsoleMonster.PowerShell.Display").ToArray();
        if (core.Length > 1 || display.Length > 1) return "multiple renderer copies are already loaded";
        if (core.Length == 1 && PackageVersion(core[0]) < MinimumCore) return "the loaded ConsoleMonster copy is older than 2.1.1";
        if (display.Length == 1) {
            Type? contract = display[0].GetType("ConsoleMonster.PowerShell.Display.DefaultDisplay", false);
            object? epoch = contract?.GetField("AbiEpoch", BindingFlags.Public | BindingFlags.Static)?.GetRawConstantValue();
            object? feature = contract?.GetField("FeatureLevel", BindingFlags.Public | BindingFlags.Static)?.GetRawConstantValue();
            if (!(epoch is int epochValue) || epochValue != 1 || !(feature is int featureValue) || featureValue < minimumFeatureLevel)
                return "the loaded display runtime does not implement the required ABI epoch and feature level";
        }
        return null;
    }

    private static Version PackageVersion(Assembly assembly) {
        CustomAttributeData? metadata = assembly.GetCustomAttributesData().FirstOrDefault(attribute =>
            attribute.AttributeType.FullName == "System.Reflection.AssemblyInformationalVersionAttribute");
        string? text = metadata?.ConstructorArguments.FirstOrDefault().Value as string;
        string? version = text?.Split('+', '-')[0];
        return Version.TryParse(version, out Version? result) ? result! : new Version(0, 0);
    }

    private static void Diagnostic(Imports state, string moduleName, string reason) {
        if (!state.Diagnostics.Add(moduleName)) return;
        try {
            using System.Management.Automation.PowerShell shell = System.Management.Automation.PowerShell.Create(RunspaceMode.CurrentRunspace);
            shell.AddCommand("Microsoft.PowerShell.Utility\\Write-Verbose")
                .AddParameter("Message", $"{moduleName} uses native default views because {reason}. Update ConsoleMonster and start a new session.")
                .Invoke();
        } catch (Exception exception) when (exception is not PipelineStoppedException) {
            // A display diagnostic must never prevent importing the data cmdlets.
        }
    }

    private sealed class Imports {
        internal Dictionary<string, IDisposable> Leases { get; } = new(StringComparer.OrdinalIgnoreCase);
        internal HashSet<string> Diagnostics { get; } = new(StringComparer.OrdinalIgnoreCase);
    }
}
