using System.ComponentModel;

namespace PSEventViewer;

/// <summary>Turns what Windows and .NET report into sentences, categories and stable error IDs.</summary>
internal static class EventReadError {
    internal static string Reason(Exception exception) => WindowsCode(exception) switch {
        5 => "access is denied. Reading it needs administrator rights or membership in Event Log Readers.",
        50 when exception.Message.StartsWith("Failed to query", StringComparison.Ordinal) ||
                exception.Message.StartsWith("Windows reads the analytic or debug log", StringComparison.Ordinal) =>
            "Windows reads an analytic or debug log only from its oldest event. Use -Oldest.",
        15009 or 50 => "Windows can't send its events live, as with every analytic and debug log. Get-EVXEvent can read it.",
        1500 or 38 => new Win32Exception(WindowsCode(exception)!.Value).Message.TrimEnd('.', ' ') + ". Get-EVXEvent -PortableEvtx can read past damaged parts.",
        int code when exception is Win32Exception => new Win32Exception(code).Message,
        _ => WithoutParameterName(exception)
    };

    internal static ErrorCategory Category(Exception exception) => WindowsCode(exception) switch {
        5 => ErrorCategory.PermissionDenied,
        2 or 3 or 15007 => ErrorCategory.ObjectNotFound,
        15009 or 50 => ErrorCategory.InvalidOperation,
        _ => exception switch {
            TimeoutException => ErrorCategory.OperationTimeout,
            FileNotFoundException or DirectoryNotFoundException => ErrorCategory.ObjectNotFound,
            UnauthorizedAccessException => ErrorCategory.PermissionDenied,
            InvalidDataException => ErrorCategory.InvalidData,
            ArgumentException => ErrorCategory.InvalidArgument,
            EventLogSessionException or Win32Exception => ErrorCategory.ResourceUnavailable,
            IOException when exception.Message.Contains("already exists") => ErrorCategory.ResourceExists,
            IOException => ErrorCategory.ResourceUnavailable,
            _ => ErrorCategory.NotSpecified
        }
    };

    /// <summary>Describes one source that could not be read while the others go on.</summary>
    internal static ErrorRecord ForSource(Exception exception, string id, string source, string? machine, string problem = "could not be read") {
        string target = string.IsNullOrWhiteSpace(machine) ? source : $"{source} on {machine}";
        return new ErrorRecord(exception, id, Category(exception) is ErrorCategory.NotSpecified ? ErrorCategory.ReadError : Category(exception), target) {
            ErrorDetails = new ErrorDetails($"{target} {problem}: {Reason(exception)}")
        };
    }

    /// <summary>Describes an exception that ends the command, or returns null when PowerShell already shows it well.</summary>
    internal static ErrorRecord? ForCommand(Exception exception, object? target) {
        ErrorCategory category = Category(exception);
        if (category == ErrorCategory.NotSpecified || exception is IContainsErrorRecord) { return null; }
        string reason = Reason(exception);
        if (WindowsCode(exception) is int code && new Win32Exception(code).Message is { } plain &&
            exception.Message.LastIndexOf(plain.TrimEnd('.', ' '), StringComparison.Ordinal) is int place and >= 0) {
            // The part before the reason names the log or file.
            reason = exception.Message.Substring(0, place) + reason;
        }
        return new ErrorRecord(exception, "EVX" + category, category, target) {
            ErrorDetails = new ErrorDetails(char.ToUpperInvariant(reason[0]) + reason.Substring(1))
        };
    }

    internal static int? WindowsCode(Exception exception) => (exception as Win32Exception ?? exception.InnerException as Win32Exception)?.NativeErrorCode;

    private static string WithoutParameterName(Exception exception) => exception is ArgumentException { ParamName: { } name }
        ? exception.Message.Replace($" (Parameter '{name}')", string.Empty).Replace($"{Environment.NewLine}Parameter name: {name}", string.Empty)
        : exception.Message.Length == 0 ? exception.GetType().Name : exception.Message;
}
