namespace EventViewerX.Forwarding;

/// <summary>A target did not accept a batch.</summary>
public sealed class EventForwardException : Exception {
    internal EventForwardException(
        string message,
        bool isTransient,
        int? statusCode = null,
        TimeSpan? retryAfter = null,
        Exception? innerException = null)
        : base(message, innerException) {

        IsTransient = isTransient;
        StatusCode = statusCode;
        RetryAfter = retryAfter;
    }

    /// <summary>Whether the same batch can succeed later, for example after a network failure or throttling.</summary>
    public bool IsTransient { get; }

    /// <summary>HTTP status code, when the target answered with one.</summary>
    public int? StatusCode { get; }

    /// <summary>Wait requested by the target before another attempt.</summary>
    public TimeSpan? RetryAfter { get; }
}
