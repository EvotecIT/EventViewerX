using System;
using System.IO;
using System.Management.Automation.Runspaces;
using System.Reflection;
using System.Runtime.ExceptionServices;

/// <summary>
/// OnModuleImportAndRemove is a class that implements the IModuleAssemblyInitializer and IModuleAssemblyCleanup interfaces.
/// This class is used to handle the assembly resolve event when the module is imported and removed.
/// </summary>
public class OnModuleImportAndRemove : IModuleAssemblyInitializer, IModuleAssemblyCleanup {
    /// <summary>
    /// OnImport is called when the module is imported.
    /// </summary>
    public void OnImport() {
        if (IsNetFramework()) {
            AppDomain.CurrentDomain.AssemblyResolve += MyResolveEventHandler;
        }
        PSEventViewer.ConsoleViews.ModuleDefaultViews.Import(
            "PSEventViewer", static () => PSEventViewer.ConsoleViews.EventViewRegistrations.Create(), minimumFeatureLevel: 5);
    }

    /// <summary>
    /// OnRemove is called when the module is removed.
    /// </summary>
    /// <param name="module"></param>
    public void OnRemove(PSModuleInfo module) {
        PSEventViewer.ConsoleViews.ModuleDefaultViews.Remove("PSEventViewer");
        ExceptionDispatchInfo? failure = null;
        Guid runspaceId = Runspace.DefaultRunspace?.InstanceId ?? Guid.Empty;
        try {
            PSEventViewer.PowerShellWatcherRegistry.EndModuleInstance(runspaceId, module);
        } catch (Exception ex) {
            failure = ExceptionDispatchInfo.Capture(ex);
        }
        try {
            if (IsNetFramework()) {
                AppDomain.CurrentDomain.AssemblyResolve -= MyResolveEventHandler;
            }
        } catch (Exception ex) {
            failure = PreserveFirstFailure(failure, ex, "AssemblyResolveCleanup");
        }
        failure?.Throw();
    }

    private static ExceptionDispatchInfo PreserveFirstFailure(
        ExceptionDispatchInfo? failure,
        Exception next,
        string phase) {

        if (failure == null) {
            return ExceptionDispatchInfo.Capture(next);
        }
        failure.SourceException.Data[$"EventViewerX.ModuleCleanup.{phase}"] = next;
        return failure;
    }

    // Windows PowerShell shares one application domain, so only this module's own assemblies get these files.
    private static readonly string LibDirectory = Path.GetDirectoryName(typeof(OnModuleImportAndRemove).Assembly.Location) ?? string.Empty;

    /// <summary>
    /// Finds an assembly beside the module when Windows PowerShell looks for another version than the one that is there.
    /// </summary>
    private static Assembly? MyResolveEventHandler(object? sender, ResolveEventArgs args) {
        if (args.RequestingAssembly is { IsDynamic: false } requester &&
            !requester.Location.StartsWith(LibDirectory, StringComparison.OrdinalIgnoreCase)) {
            return null;
        }
        var wanted = new AssemblyName(args.Name);
        string path = Path.Combine(LibDirectory, wanted.Name + ".dll");
        try {
            return File.Exists(path) && (wanted.Version == null || AssemblyName.GetAssemblyName(path).Version >= wanted.Version)
                ? Assembly.LoadFrom(path)
                : null;
        } catch (BadImageFormatException) {
            return null;
        }
    }

    /// <summary>
    /// Determine if the current runtime is .NET Framework
    /// </summary>
    /// <returns></returns>
    private bool IsNetFramework() {
        return System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription.StartsWith(".NET Framework", StringComparison.OrdinalIgnoreCase);
    }

}
