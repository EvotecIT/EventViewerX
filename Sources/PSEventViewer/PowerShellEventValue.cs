using System.Management.Automation.Internal;

namespace PSEventViewer;

/// <summary>
/// Removes the PowerShell wrapper that cmdlet output carries, so an event
/// writer receives the original value and type.
/// </summary>
internal static class PowerShellEventValue {
    private const int MaximumDepth = 32;

    internal static object? Unwrap(object? value) => Unwrap(value, depth: 0);

    private static object? Unwrap(object? value, int depth) {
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
            if (depth == MaximumDepth) {
                throw new ArgumentException(
                    $"Event values can hold at most {MaximumDepth} nested arrays. An array may contain itself.",
                    nameof(value));
            }
            return ((IList)value)
                .Cast<object?>()
                .Select(item => Unwrap(item, depth + 1))
                .ToArray();
        }
        return value;
    }
}
