using System.ComponentModel;
using System.Security;

namespace PSEventViewer;

/// <summary>Reads the names and computers of the commands that change logs and sources, and names a target the same way everywhere.</summary>
internal static class EventLogCommandTargets {
    /// <summary>Trims the names and drops empty and repeated ones.</summary>
    internal static string[] Names(string[]? names, string parameter) {
        string[] found = (names ?? Array.Empty<string>())
            .Select(static name => name?.Trim() ?? string.Empty)
            .Where(static name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return found.Length > 0 ? found : throw new PSArgumentException($"{parameter} requires at least one name.");
    }

    /// <summary>Returns each computer once. Null stands for the local one.</summary>
    internal static IReadOnlyList<string?> Computers(string[]? machineNames, PSCredential? credential = null) {
        if (machineNames?.Any(string.IsNullOrWhiteSpace) == true) {
            throw new PSArgumentException("MachineName contains an empty name. Leave MachineName out for this computer.");
        }
        IReadOnlyList<string?> machines = EventLogTarget.NormalizeMachineNames(machineNames);
        if (credential != null && machines.Any(static machine => machine == null)) {
            throw new PSArgumentException("Credential can only be used when every MachineName is remote.");
        }
        return machines;
    }

    internal static string Describe(string name, string? machine) => machine == null ? name : $"{machine}\\{name}";

    /// <summary>Describes a failure for one target, so that the command can go on with the next one.</summary>
    internal static ErrorRecord Error(Exception exception, string id, string target, string? machine) {
        bool denied = exception is SecurityException or UnauthorizedAccessException ||
                      exception is Win32Exception { NativeErrorCode: 5 } ||
                      exception.InnerException is Win32Exception { NativeErrorCode: 5 } or UnauthorizedAccessException or SecurityException;
        var record = new ErrorRecord(exception, id, denied ? ErrorCategory.PermissionDenied : ErrorCategory.InvalidOperation, target);
        string advice = !denied || exception.Message.StartsWith("Run PowerShell as administrator", StringComparison.Ordinal) ? string.Empty : machine == null
            ? " Run PowerShell as administrator."
            : $" Your account needs administrator rights on {machine}.";
        record.ErrorDetails = new ErrorDetails($"{target}: {exception.Message}{advice}");
        return record;
    }
}
