namespace EventViewerX.Cli;

/// <summary>A command line that can't be understood. The message is followed by where to find help.</summary>
internal sealed class CliUsageException : ArgumentException {
    internal CliUsageException(string message, string? command = null) : base(message) => HelpCommand = command;

    /// <summary>The command whose help explains the problem, or null for the list of commands.</summary>
    internal string? HelpCommand { get; }
}
