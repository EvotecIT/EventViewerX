using System.Text.Json;
using EventViewerX.Sigma;

namespace EventViewerX.Cli;

internal static partial class Program {
    /// <summary>What the rules of a detect command are made of.</summary>
    /// <param name="Rules">Rules of all packs and Sigma files.</param>
    /// <param name="Packs">Detection packs.</param>
    /// <param name="Tuning">Changes to the rules.</param>
    /// <param name="IncompleteSigma">Says which Sigma rules can't run, or null.</param>
    private sealed record DetectionContent(
        List<IEventDetectionRule> Rules, List<EventDetectionPack> Packs, EventDetectionTuning? Tuning, string? IncompleteSigma);

    private static async Task<DetectionContent> LoadDetectionContentAsync(CliArguments options) {
        EventDetectionTuning? tuning = options.Get("tuning") is string tuningPath
            ? JsonSerializer.Deserialize<EventDetectionTuning>(
                await File.ReadAllTextAsync(Path.GetFullPath(tuningPath)).ConfigureAwait(false),
                JsonOptions) ?? throw new InvalidDataException($"Detection tuning '{tuningPath}' is empty.")
            : null;
        var rules = new List<IEventDetectionRule>();
        var packs = new List<EventDetectionPack>();
        string[] packPaths = options.GetMany("pack");
        string[] sigmaPaths = options.GetMany("sigma");
        SigmaCompilationOptions? sigmaOptions = ResolveSigmaCompilationOptions(
            options.Get("sigma-profile"),
            sigmaPaths.Length > 0);
        string? skippedSigmaPath = options.Get("sigma-skipped-jsonl");
        if (sigmaPaths.Length == 0 && (skippedSigmaPath != null || options.Has("sigma-require-all"))) {
            throw new ArgumentException("--sigma-require-all and --sigma-skipped-jsonl require at least one --sigma input.");
        }
        string? incompleteSigma = null;
        bool explicitContent = packPaths.Length > 0 || sigmaPaths.Length > 0;
        if (!explicitContent || options.Has("include-built-in")) {
            EventDetectionPack[] builtIn = EventDetectionCatalog.GetBuiltInPacks().ToArray();
            packs.AddRange(builtIn);
            rules.AddRange(builtIn.SelectMany(static pack => pack.GetRules()));
        }
        foreach (string packPath in packPaths) {
            EventDetectionPack pack = EventDetectionPack.Load(packPath);
            EventDetectionPackValidationResult validation = pack.Validate();
            if (!validation.IsValid) {
                throw new InvalidDataException(
                    $"Detection pack '{packPath}' failed validation: {string.Join(" ", validation.Diagnostics)}");
            }
            packs.Add(pack);
            rules.AddRange(pack.GetRules());
        }
        if (sigmaPaths.Length > 0) {
            SigmaCompilationResult result = SigmaRuleCompiler.Load(
                sigmaPaths,
                sigmaOptions);
            foreach (SigmaDiagnostic diagnostic in result.Diagnostics) {
                if (diagnostic.Severity != SigmaDiagnosticSeverity.Error) {
                    Console.Error.WriteLine($"{diagnostic.Severity} {diagnostic.Code}: {diagnostic.Message}");
                }
            }
            foreach (SigmaSkippedRule rule in result.SkippedRules) {
                Console.Error.WriteLine(rule);
            }
            WriteSkippedSigmaRules(result.SkippedRules, skippedSigmaPath);
            Console.Error.WriteLine(result.Summary);
            if (result.SkippedRules.Count > 0) {
                if (options.Has("sigma-require-all")) {
                    throw new InvalidDataException("--sigma-require-all was set and not every Sigma rule can run.");
                }
                incompleteSigma = result.Summary;
            }
            rules.AddRange(result.GetRules(requireAll: false));
        }
        return new DetectionContent(rules, packs, tuning, incompleteSigma);
    }

    private static void WriteSkippedSigmaRules(IReadOnlyList<SigmaSkippedRule> rules, string? path) {
        using StreamWriter? writer = CreateJsonLinesWriter(path);
        if (writer == null) {
            return;
        }
        foreach (SigmaSkippedRule rule in rules) {
            writer.WriteLine(JsonSerializer.Serialize(new {
                path = rule.Path,
                title = rule.Title,
                id = rule.Id,
                code = rule.Code,
                reason = rule.Reason,
                malformed = rule.IsMalformed
            }, JsonOptions));
        }
    }

    private static SigmaCompilationOptions? ResolveSigmaCompilationOptions(
        string? profile,
        bool hasSigmaInput) {

        if (profile == null) {
            return null;
        }
        if (!hasSigmaInput) {
            throw new ArgumentException("--sigma-profile requires at least one --sigma input.");
        }
        return profile.Trim().ToLowerInvariant() switch {
            "strict" => null,
            "windows-security" => new SigmaCompilationOptions {
                LogSourceProfile = SigmaLogSourceProfile.WindowsSecurity
            },
            "windows-sysmon-powershell" => new SigmaCompilationOptions {
                LogSourceProfile = SigmaLogSourceProfile.WindowsSysmonAndPowerShell
            },
            _ => throw new ArgumentException(
                "--sigma-profile must be 'strict', 'windows-security' or 'windows-sysmon-powershell'.")
        };
    }
}
