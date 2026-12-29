using ConsoleMonster;
using ConsoleMonster.Help;
using ConsoleMonster.Widgets;

namespace EventViewerX.Cli;

/// <summary>Writes the help from the table of commands. In a file or another program it is plain text.</summary>
internal static class CliHelp {
    /// <summary>Longer lists of values make the help hard to read. 'evx types' and the error messages show them.</summary>
    private const int MostListedChoices = 20;

    /// <summary>Shows the help of a command, or the list of commands when it is empty.</summary>
    internal static int Show(string command, string subcommand, string version) {
        CliCommand[] commands = CliCommands.Named(command);
        HelpTopic topic = command.Length == 0
            ? Overview(version)
            : Array.Find(commands, item => item.Subcommand == subcommand) is CliCommand selected
                ? Describe(selected)
                : DescribeParts(command, commands);
        Terminal.Write(new HelpView(topic));
        return 0;
    }

    private static HelpTopic Overview(string version) {
        var topic = new HelpTopic("evx") {
            Synopsis = $"EventViewerX {version}",
            CommandLine = new CommandLineHelp { Program = "evx", Usage = "evx COMMAND [options]\nevx COMMAND --help", ValuesHeading = "Exit codes" }
        };
        foreach (IGrouping<string, CliCommand> command in CliCommands.All.GroupBy(static item => item.Name)) {
            string summary = Array.Find(CliCommands.Families, family => family.Name == command.Key).Summary ?? command.First().Summary;
            topic.CommandLine.Commands.Add(new HelpCommand(command.Key, summary));
        }
        foreach ((string code, string meaning) in new[] {
                     ("0", "Done."),
                     ("1", "Failed, or the command line has a mistake."),
                     ("2", "Finished, but something is missing or a check failed. query, report and measure use it only with --require-complete."),
                     ("130", "Canceled with Ctrl+C.")
                 }) {
            topic.CommandLine.Values.Add(new HelpValue(code, meaning));
        }
        foreach ((string title, string code) in new[] {
                     ("Errors and warnings of the last day", "evx query --log System,Application --level Error,Warning --since 24h"),
                     ("Locked accounts and where the wrong passwords came from", "evx query --preset AccountLockouts --machine DC01 --since 24h"),
                     ("Look for suspicious activity in saved files", "evx detect --path .\\Logs\\*.evtx"),
                     ("Get JSON for another program", "evx query --type ADUserLogonFailed --since 1h --json")
                 }) {
            topic.Examples.Add(new HelpExample(title, code));
        }
        return topic;
    }

    private static HelpTopic DescribeParts(string command, CliCommand[] parts) {
        string name = parts[0].Name;
        var topic = new HelpTopic(name) {
            Synopsis = Array.Find(CliCommands.Families, family => family.Name == name).Summary,
            CommandLine = new CommandLineHelp { Program = "evx", Usage = $"evx {name} COMMAND [options]\nevx {name} COMMAND --help" }
        };
        foreach (CliCommand part in parts) {
            topic.CommandLine.Commands.Add(new HelpCommand(part.FullName, part.Summary));
            topic.Examples.Add(new HelpExample(part.Examples[0].Title, part.Examples[0].Code));
        }
        return topic;
    }

    private static HelpTopic Describe(CliCommand command) {
        var topic = new HelpTopic(command.FullName) {
            Synopsis = string.Join("\n", command.Notes.Prepend(command.Summary)),
            CommandLine = new CommandLineHelp {
                Program = "evx",
                Usage = string.Join('\n', command.Usage.Select(usage => $"evx {command.FullName} {usage}".TrimEnd()))
            }
        };
        foreach (CliOption option in command.Options) {
            topic.Parameters.Add(new HelpParameter("-" + option.Name) {
                Syntax = option.Syntax,
                Type = option.Kind == CliOptionKind.Switch ? null : option.Placeholder,
                Group = option.Group,
                Required = option.IsRequired,
                Default = option.Default,
                Description = option.Kind == CliOptionKind.Choice && option.ChoiceHint == null && option.Choices.Length <= MostListedChoices
                    ? $"{option.Description} {CliValues.Join(option.Choices)}."
                    : option.Description
            });
        }
        foreach ((string title, string code) in command.Examples) {
            topic.Examples.Add(new HelpExample(title, code));
        }
        return topic;
    }
}
