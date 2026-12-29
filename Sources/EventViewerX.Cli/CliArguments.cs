using System.Globalization;

namespace EventViewerX.Cli;

/// <summary>A command line, checked against the options of its command.</summary>
internal sealed class CliArguments {
    private static readonly string[] HelpNames = ["--help", "-h", "-?", "/?"];
    private readonly Dictionary<string, List<string>> _options = new(StringComparer.OrdinalIgnoreCase);
    private readonly CliCommand? _command;

    internal CliArguments(string[] args) {
        string first = args.Length > 0 ? args[0].Trim() : "help";
        bool asksForHelp = IsHelp(first) || string.Equals(first, "help", StringComparison.OrdinalIgnoreCase);
        string[] words = asksForHelp ? args.Skip(1).Where(static word => !IsHelp(word)).ToArray() : args;
        ShowsHelp = asksForHelp || args.Skip(1).Any(IsHelp);
        if (words.Length == 0) { return; }

        CliCommand[] commands = CliCommands.Named(words[0].Trim());
        if (commands.Length == 0) {
            throw new CliUsageException(words[0].StartsWith('-')
                ? $"Start with a command, not with '{words[0]}'."
                : $"'{words[0]}' is not an evx command." + DidYouMean(CliValues.Closest(words[0], CliCommands.Names)));
        }
        Command = commands[0].Name;
        int start = 1;
        if (commands[0].Subcommand.Length == 0) {
            _command = commands[0];
        } else if (words.Length > 1 && !words[1].StartsWith('-') && !IsHelp(words[1])) {
            string[] names = commands.Select(static command => command.Subcommand).ToArray();
            _command = Array.Find(commands, command => string.Equals(command.Subcommand, words[1].Trim(), StringComparison.OrdinalIgnoreCase)) ??
                throw new CliUsageException(CliValues.Closest(words[1], names) is string closest
                    ? $"'{words[1]}' is not a command of evx {Command}. Did you mean {closest}?"
                    : $"'{words[1]}' is not a command of evx {Command}. Use {CliValues.Join(names)}.", Command);
            start = 2;
        } else if (!ShowsHelp) {
            throw new CliUsageException($"evx {Command} needs one of its commands: {CliValues.Join(commands.Select(static command => command.Subcommand).ToArray())}.", Command);
        }
        Subcommand = _command?.Subcommand ?? string.Empty;
        if (ShowsHelp) { return; }
        Read(words, start);
        CliOption? missing = Array.Find(_command!.Options, option => option.IsRequired && !Has(option.Name));
        if (missing != null) {
            throw new CliUsageException($"evx {_command.FullName} needs {missing.Syntax}.", _command.FullName);
        }
        CliOption? alone = Array.Find(_command.Options, option => option.Needs.Length > 0 && Has(option.Name) && !option.Needs.Any(Has));
        if (alone != null) {
            throw new CliUsageException($"--{alone.Name} needs {string.Join(" or ", alone.Needs.Select(static name => "--" + name))}.", _command.FullName);
        }
        if (Has("start") && Has("since")) {
            throw new CliUsageException("--start and --since both say where to begin. Use one of them.", _command.FullName);
        }
    }

    /// <summary>First word of the command, or empty for the general help.</summary>
    internal string Command { get; } = string.Empty;
    internal string Subcommand { get; } = string.Empty;

    /// <summary>Whether the help is wanted instead of the command.</summary>
    internal bool ShowsHelp { get; }

    /// <summary>Whether an option was given. A switch that is set to false counts as not given.</summary>
    internal bool Has(string name) => _options.ContainsKey(name);

    internal string? Get(string name) => _options.TryGetValue(name, out List<string>? values) ? values[^1] : null;

    internal string Require(string name) => Get(name) ??
        throw new CliUsageException($"{_command?.Find(name)?.Syntax ?? "--" + name} is missing.", _command?.FullName);

    /// <summary>Returns every value of a list option.</summary>
    internal string[] GetMany(string name) => _options.TryGetValue(name, out List<string>? values) ? values.ToArray() : [];

    internal int GetInt(string name, int fallback = 0) => Get(name) is string value ? int.Parse(value, CultureInfo.InvariantCulture) : fallback;

    internal long GetLong(string name, long fallback = 0) => Get(name) is string value ? long.Parse(value, CultureInfo.InvariantCulture) : fallback;

    internal TimeSpan? GetDuration(string name) => Get(name) is string value ? CliValues.ParseDuration(value, "--" + name) : null;

    internal DateTime? GetTime(string name) => Get(name) is string value && CliValues.TryParseTime(value, out DateTime time) ? time : null;

    /// <summary>Returns where to begin, from --start or --since.</summary>
    internal DateTime? GetStart() => GetDuration("since") is TimeSpan since
        ? since < DateTime.UtcNow - DateTime.MinValue
            // Elapsed time: a local time would lose or gain an hour when the clocks change in between.
            ? DateTime.UtcNow.Subtract(since).ToLocalTime()
            : throw new CliUsageException($"--since '{Get("since")}' goes back too far.", _command?.FullName)
        : GetTime("start");

    /// <summary>Returns a value of an enumeration. The value was checked with the command line.</summary>
    internal T GetEnum<T>(string name, T fallback) where T : struct, Enum => Get(name) is string value ? Enum.Parse<T>(value, ignoreCase: true) : fallback;

    internal T? GetEnum<T>(string name) where T : struct, Enum => Get(name) is string value ? Enum.Parse<T>(value, ignoreCase: true) : null;

    /// <summary>Replaces the values of a list option, such as a folder with its files.</summary>
    internal void Set(string name, IEnumerable<string> values) => _options[name] = values.ToList();

    private void Read(string[] words, int start) {
        CliOption? previous = null;
        for (int index = start; index < words.Length; index++) {
            string word = words[index];
            if (!word.StartsWith("--", StringComparison.Ordinal)) { throw Unexpected(word, previous); }
            int equals = word.IndexOf('=');
            string name = equals < 0 ? word[2..] : word[2..equals];
            CliOption option = _command!.Find(name) ?? throw Unknown(name);
            string? value = equals < 0 ? null : word[(equals + 1)..];
            string? next = value == null && index + 1 < words.Length ? words[index + 1] : null;
            if (option.Kind == CliOptionKind.Switch) {
                if (value == null && bool.TryParse(next, out _)) {
                    value = next;
                    index++;
                }
                if (value != null && !bool.TryParse(value, out _)) {
                    throw new CliUsageException($"--{option.Name} is a switch. It accepts true or false, not '{value}'.", _command.FullName);
                }
                // The last one counts, as with other options.
                if (value == null || bool.Parse(value)) { _options[option.Name] = ["true"]; } else { _options.Remove(option.Name); }
            } else {
                if (value == null) {
                    if (next == null || next.StartsWith("--", StringComparison.Ordinal)) {
                        throw new CliUsageException($"--{option.Name} needs a value: {option.Syntax}.", _command.FullName);
                    }
                    value = next;
                    index++;
                }
                Add(option, value);
            }
            previous = option;
        }
    }

    private void Add(CliOption option, string value) {
        string[] parts = option.IsList
            ? value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : [value];
        if (parts.Length == 0 || parts.Any(string.IsNullOrWhiteSpace)) {
            throw new CliUsageException($"--{option.Name} needs a value: {option.Syntax}.", _command!.FullName);
        }
        if (!_options.TryGetValue(option.Name, out List<string>? values)) {
            _options[option.Name] = values = [];
        }
        values.AddRange(parts.Select(part => CliValues.Check(option, part, _command!.FullName)));
    }

    private CliUsageException Unknown(string name) {
        string? closest = CliValues.Closest(name, _command!.Options.SelectMany(static option => option.Aliases.Prepend(option.Name)));
        return new CliUsageException($"evx {_command.FullName} has no option --{name}." +
            DidYouMean(closest == null ? null : "--" + _command.Find(closest)!.Name), _command.FullName);
    }

    private CliUsageException Unexpected(string word, CliOption? previous) {
        string hint = word.StartsWith('-') && _command!.Find(word.TrimStart('-')) is CliOption dashed
            ? $" Did you mean --{dashed.Name}?"
            : previous is { Kind: CliOptionKind.Switch }
                ? $" --{previous.Name} is a switch and takes no value."
                : previous is { IsList: true }
                    ? $" Separate several values with commas and no spaces: {previous.Syntax}."
                    : previous != null
                        ? $" --{previous.Name} takes one value. Put quotation marks around a value with spaces."
                        : " Options start with two dashes.";
        return new CliUsageException($"Unexpected '{word}'.{hint}", _command!.FullName);
    }

    private static string DidYouMean(string? name) => name == null ? string.Empty : $" Did you mean {name}?";

    private static bool IsHelp(string word) => HelpNames.Contains(word.Trim(), StringComparer.OrdinalIgnoreCase);
}
