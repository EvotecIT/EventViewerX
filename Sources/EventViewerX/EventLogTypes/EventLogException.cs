using System.ComponentModel;

namespace EventViewerX;

/// <summary>An error of the Windows Event Log. The low 16 bits of <see cref="Exception.HResult"/> are the Windows error code.</summary>
public class EventLogException : Exception {
    /// <summary>Creates the exception without details.</summary>
    public EventLogException() {
    }

    /// <summary>Creates the exception with a message.</summary>
    /// <param name="message">What went wrong.</param>
    public EventLogException(string message)
        : base(message) {
    }

    /// <summary>Creates the exception with a message and its cause.</summary>
    /// <param name="message">What went wrong.</param>
    /// <param name="innerException">Error that caused this one.</param>
    public EventLogException(string message, Exception innerException)
        : base(message, innerException) {
    }

    private protected EventLogException(int errorCode)
        : base(new Win32Exception(errorCode).Message) {

        HResult = unchecked((int)0x80070000) | (errorCode & 0xffff);
    }

    /// <summary>Returns the exception that stands for a Windows error code.</summary>
    internal static Exception FromError(int errorCode) => errorCode switch {
        2 or 3 or 15002 or 15007 or 15027 or 15028 => new EventLogNotFoundException(errorCode),
        13 or 15005 => new EventLogInvalidDataException(errorCode),
        1223 or 1818 => new OperationCanceledException(),
        15037 => new EventLogProviderDisabledException(errorCode),
        5 => new UnauthorizedAccessException(),
        _ => new EventLogException(errorCode)
    };
}

/// <summary>A log, provider or message that doesn't exist.</summary>
public sealed class EventLogNotFoundException : EventLogException {
    /// <summary>Creates the exception without details.</summary>
    public EventLogNotFoundException() {
    }

    /// <summary>Creates the exception with a message.</summary>
    /// <param name="message">What was not found.</param>
    public EventLogNotFoundException(string message)
        : base(message) {
    }

    /// <summary>Creates the exception with a message and its cause.</summary>
    /// <param name="message">What was not found.</param>
    /// <param name="innerException">Error that caused this one.</param>
    public EventLogNotFoundException(string message, Exception innerException)
        : base(message, innerException) {
    }

    internal EventLogNotFoundException(int errorCode)
        : base(errorCode) {
    }
}

/// <summary>Data of an event or provider that Windows can't read.</summary>
public sealed class EventLogInvalidDataException : EventLogException {
    internal EventLogInvalidDataException(int errorCode)
        : base(errorCode) {
    }
}

/// <summary>A provider that is turned off.</summary>
public sealed class EventLogProviderDisabledException : EventLogException {
    internal EventLogProviderDisabledException(int errorCode)
        : base(errorCode) {
    }
}
