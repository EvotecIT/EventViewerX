namespace EventViewerX.Cli;

internal enum CliOptionKind {
    /// <summary>On when it is named. "true" or "false" can follow.</summary>
    Switch,
    Text,
    Number,
    Duration,
    Time,
    Choice
}

/// <summary>
/// One option of a command. The same entry checks the command line and writes the help, so the two always agree.
/// </summary>
/// <param name="Name">The documented name, without dashes.</param>
/// <param name="Kind">What the option accepts.</param>
/// <param name="Placeholder">What stands for the value in the help. Empty for a switch.</param>
/// <param name="Description">What the option does.</param>
internal sealed record CliOption(string Name, CliOptionKind Kind, string Placeholder, string Description) {
    /// <summary>Heading in the help.</summary>
    internal string Group { get; init; } = string.Empty;

    /// <summary>What happens without the option, when the description doesn't say it.</summary>
    internal string? Default { get; init; }

    /// <summary>Several values, separated by commas or by naming the option again.</summary>
    internal bool IsList { get; init; }

    internal bool IsRequired { get; init; }

    /// <summary>The option has no effect without one of these.</summary>
    internal string[] Needs { get; init; } = [];

    /// <summary>Other accepted spellings, mainly the parameter names of the PowerShell module. The help leaves them out.</summary>
    internal string[] Aliases { get; init; } = [];

    /// <summary>The accepted values of a choice.</summary>
    internal string[] Choices { get; init; } = [];

    /// <summary>The enumeration behind a choice, which also accepts its numbers.</summary>
    internal Type? ChoiceType { get; init; }

    /// <summary>Too many choices to list them. This says where to find them.</summary>
    internal string? ChoiceHint { get; init; }

    internal long Minimum { get; init; }

    internal long Maximum { get; init; } = int.MaxValue;

    /// <summary>How the option is written: "--log LOG[,LOG]".</summary>
    internal string Syntax => Kind == CliOptionKind.Switch
        ? "--" + Name
        : $"--{Name} {Placeholder}{(IsList ? $"[,{Placeholder}]" : string.Empty)}";

    internal static CliOption Switch(string name, string description) => new(name, CliOptionKind.Switch, string.Empty, description);

    internal static CliOption Text(string name, string placeholder, string description) => new(name, CliOptionKind.Text, placeholder, description);

    internal static CliOption File(string name, string description) => Text(name, "FILE", description);

    internal static CliOption List(string name, string placeholder, string description) => Text(name, placeholder, description) with { IsList = true };

    internal static CliOption Number(string name, string description, long minimum = 0, long maximum = int.MaxValue) =>
        new(name, CliOptionKind.Number, "N", description) { Minimum = minimum, Maximum = maximum };

    internal static CliOption Duration(string name, string description) => new(name, CliOptionKind.Duration, "TIME", description);

    internal static CliOption Time(string name, string description) => new(name, CliOptionKind.Time, "DATE", description);

    internal static CliOption Choice(string name, string placeholder, string description, params string[] choices) =>
        new(name, CliOptionKind.Choice, placeholder, description) { Choices = choices };

    internal static CliOption Choice<T>(string name, string placeholder, string description) where T : struct, Enum =>
        Choice(name, placeholder, description, Enum.GetNames<T>()) with { ChoiceType = typeof(T) };
}
