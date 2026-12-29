using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using EventViewerX.Reporting;

namespace EventViewerX.Cli;

internal static partial class Program {
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    private static JsonSerializerOptions CreateJsonOptions() {
        var options = new JsonSerializerOptions { WriteIndented = false };
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }

    private static JsonElement ParseJsonElement(string json) {
        using JsonDocument document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static async Task<int> Main(string[] args) {
        using var cancellation = new ConsoleCancellation();
        try {
            var options = new CliArguments(args);
            if (options.ShowsHelp) {
                return CliHelp.Show(options.Command, options.Subcommand, GetVersion());
            }
            ExpandPaths(options);
            ValidateFilePaths(options);
            return options.Command switch {
                "query" => await QueryAsync(options, cancellation.Token).ConfigureAwait(false),
                "report" => await ReportAsync(options, cancellation.Token).ConfigureAwait(false),
                "bundle" => VerifyEvidenceBundle(options, cancellation.Token),
                "investigation" => EndpointInvestigation(options, cancellation.Token),
                "diagnostics" => Diagnostic(options, cancellation.Token),
                "measure" => await MeasureAsync(options, cancellation.Token).ConfigureAwait(false),
                "detect" => await DetectAsync(options, cancellation.Token).ConfigureAwait(false),
                "kerberos-impact" => await KerberosImpactAsync(options, cancellation.Token).ConfigureAwait(false),
                "forward" => await ForwardAsync(options, cancellation.Token).ConfigureAwait(false),
                "watch" => await WatchAsync(options).ConfigureAwait(false),
                "store" => await StoreAsync(options, cancellation.Token).ConfigureAwait(false),
                "collector" => Collector(options),
                "provider" => Provider(options),
                "types" => ListTypes(options),
                "schemas" => WriteJson(EventAnalysisContractCatalog.GetContracts().Select(static contract => new {
                    contract.Kind,
                    contract.SchemaVersion,
                    Schema = ParseJsonElement(contract.JsonSchema)
                })),
                "version" => Version(),
                _ => throw new ArgumentException($"Unknown command '{options.Command}'.")
            };
        } catch (OperationCanceledException) {
            Console.Error.WriteLine("Canceled.");
            return 130;
        } catch (CliUsageException exception) {
            Console.Error.WriteLine(exception.Message);
            Console.Error.WriteLine($"Run 'evx {(exception.HelpCommand == null ? string.Empty : exception.HelpCommand + " ")}--help' to see what it accepts.");
            return 1;
        } catch (Exception exception) {
            Console.Error.WriteLine(Describe(exception));
            return 1;
        }
    }

    /// <summary>Returns the message without the name of the .NET parameter, which says nothing to a person at a command line.</summary>
    private static string Describe(Exception exception) => exception is ArgumentException { ParamName.Length: > 0 } argument
        ? argument.Message.Replace($" (Parameter '{argument.ParamName}')", string.Empty, StringComparison.Ordinal)
        : exception.Message;

    private static int WriteJson<T>(T value) {
        Console.WriteLine(JsonSerializer.Serialize(value, JsonOptions));
        return 0;
    }

    private static int WriteRows(EventReport report, CliArguments options, CancellationToken cancellationToken = default) {
        cancellationToken.ThrowIfCancellationRequested();
        if (ShowsViews(options)) {
            WriteReportView(report, options, cancellationToken);
            return CompleteQuery(EventReportSummary.Create(report), options, cancellationToken);
        }
        var sectionsByRow = new Dictionary<EventReportRow, EventReportSection>();
        foreach (EventReportSection section in report.Sections) {
            foreach (EventReportRow row in section.Rows) {
                cancellationToken.ThrowIfCancellationRequested();
                sectionsByRow[row] = section;
            }
        }
        foreach (EventReportRow row in report.Rows) {
            cancellationToken.ThrowIfCancellationRequested();
            sectionsByRow.TryGetValue(
                row,
                out EventReportSection? section);
            IReadOnlyDictionary<string, object?> output =
                EventReportJsonProjection.Project(row, section);
            Console.WriteLine(JsonSerializer.Serialize(output, JsonOptions));
        }
        return CompleteQuery(EventReportSummary.Create(report), options, cancellationToken);
    }

    private static EventType[] ParseTypes(IEnumerable<string> values) => values.Select(static value => Enum.Parse<EventType>(value, ignoreCase: true)).Distinct().ToArray();
    private static int[]? ParseInts(string[] values) => values.Length == 0 ? null : values.Select(value => int.Parse(value, CultureInfo.InvariantCulture)).ToArray();
    private static long[]? ParseLongs(string[] values) => values.Length == 0 ? null : values.Select(value => long.Parse(value, CultureInfo.InvariantCulture)).ToArray();
    private static string[]? NullWhenEmpty(string[] values) => values.Length == 0 ? null : values;
}
