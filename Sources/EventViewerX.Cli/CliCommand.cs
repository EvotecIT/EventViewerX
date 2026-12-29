namespace EventViewerX.Cli;

/// <summary>One command: its options, and what its help says.</summary>
/// <param name="Name">First word, such as "query" or "store".</param>
/// <param name="Subcommand">Second word, such as "prune", or empty.</param>
/// <param name="Summary">One line for the list of commands.</param>
internal sealed record CliCommand(string Name, string Subcommand, string Summary) {
    /// <summary>What follows the name, one entry for each way to use the command.</summary>
    internal string[] Usage { get; init; } = [];

    internal CliOption[] Options { get; init; } = [];

    /// <summary>What an example does, and its command line.</summary>
    internal (string Title, string Code)[] Examples { get; init; } = [];

    /// <summary>More about the command, one entry for each paragraph.</summary>
    internal string[] Notes { get; init; } = [];

    internal string FullName => Subcommand.Length == 0 ? Name : Name + " " + Subcommand;

    internal CliOption? Find(string option) => Array.Find(Options, item =>
        string.Equals(item.Name, option, StringComparison.OrdinalIgnoreCase) || item.Aliases.Contains(option, StringComparer.OrdinalIgnoreCase));
}
