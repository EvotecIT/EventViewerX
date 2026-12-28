using System.Management.Automation.Internal;

namespace PSEventViewer;

/// <summary>
/// Removes the PowerShell wrapper that cmdlet output carries, so an event
/// writer receives the original value and type.
/// </summary>
internal static class PowerShellEventValue {
    internal static object? Unwrap(object? value) {
        if (ReferenceEquals(value, AutomationNull.Value)) {
            return null;
        }
        while (value is PSObject wrapper &&
               wrapper.BaseObject != wrapper &&
               wrapper.BaseObject is not PSCustomObject) {
            value = wrapper.BaseObject;
        }
        if (value is SwitchParameter option) {
            return option.IsPresent;
        }
        // Typed arrays such as byte[] and string[] cannot hold a wrapper.
        if (value is object?[] or PSObject[] or ArrayList or List<object>) {
            return ((IList)value)
                .Cast<object?>()
                .Select(Unwrap)
                .ToArray();
        }
        return value;
    }
}
