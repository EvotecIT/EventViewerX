using System.Security.Cryptography;
using System.Text;
using EventViewerX.Sigma;
using OfficeIMO.Yaml;

namespace EventViewerX.SigmaAudit;

internal static class SigmaCorpusCompiler {
    internal static SigmaFileResult[] Audit(
        string corpusRoot,
        string scopeRoot,
        IReadOnlyList<string> paths,
        SigmaCompilationOptions options) {

        var files = new List<CorpusFile>(paths.Count);
        var documents = new List<CorpusDocument>();
        // The parsed files stay open until compilation has read their nodes.
        var sources = new List<YamlDocument>(paths.Count);
        try {
            foreach (string path in paths) {
                CorpusFile file = ReadFile(corpusRoot, scopeRoot, path, documents.Count, sources);
                files.Add(file);
                documents.AddRange(file.Documents);
            }

            return Compile(files, documents, options);
        } finally {
            foreach (YamlDocument source in sources) {
                source.Dispose();
            }
        }
    }

    private static SigmaFileResult[] Compile(
        IReadOnlyList<CorpusFile> files,
        IReadOnlyList<CorpusDocument> documents,
        SigmaCompilationOptions options) {

        if (documents.Count == 0) {
            return files.Select(static file => ResultForUnreadableFile(file)).ToArray();
        }

        SigmaCompilationResult compilation = SigmaRuleCompiler.Compile(
            documents.Select(static document => document.Root).ToArray(),
            options);
        Dictionary<string, EventDetectionRuleDefinition> compiledRules = compilation.Rules.ToDictionary(
            static rule => rule.Definition.SourceId,
            static rule => rule.Definition,
            StringComparer.OrdinalIgnoreCase);

        return files.Select(file => ResultForFile(
            file,
            compilation,
            compiledRules)).ToArray();
    }

    private static CorpusFile ReadFile(
        string corpusRoot,
        string scopeRoot,
        string path,
        int firstDocumentIndex,
        ICollection<YamlDocument> sources) {

        string relativePath = Path
            .GetRelativePath(corpusRoot, path)
            .Replace(Path.DirectorySeparatorChar, '/');
        string category = Path
            .GetRelativePath(scopeRoot, path)
            .Replace(Path.DirectorySeparatorChar, '/')
            .Split('/')[0];
        try {
            YamlDocument source = SigmaYaml.Parse(File.ReadAllText(path));
            sources.Add(source);
            if (source.Documents.Count == 0) {
                throw new InvalidDataException("Sigma YAML contains no documents.");
            }

            CorpusDocument[] documents = source.Documents
                .Select((document, index) => CreateDocument(
                    document.Root,
                    firstDocumentIndex + index))
                .ToArray();
            return new CorpusFile(relativePath, category, documents, null);
        } catch (Exception exception) when (
            exception is IOException or
            UnauthorizedAccessException or
            ArgumentException or
            InvalidDataException) {

            return new CorpusFile(
                relativePath,
                category,
                Array.Empty<CorpusDocument>(),
                exception.Message);
        }
    }

    private static CorpusDocument CreateDocument(YamlNode root, int index) {
        string? sourceId = null;
        if (root is YamlMapping mapping &&
            (SigmaYaml.TryGet(mapping, "detection", out _) || SigmaYaml.TryGet(mapping, "correlation", out _))) {

            sourceId = SigmaYaml.TryGet(mapping, "id", out YamlNode? id) && id is YamlScalar scalar
                ? scalar.AsString().Trim()
                : null;
            if (string.IsNullOrWhiteSpace(sourceId)) {
                sourceId = "generated-" + Hash(SigmaYaml.CanonicalText(root))[..24].ToLowerInvariant();
            }
        }
        return new CorpusDocument(index, sourceId, root);
    }

    private static SigmaFileResult ResultForFile(
        CorpusFile file,
        SigmaCompilationResult compilation,
        IReadOnlyDictionary<string, EventDetectionRuleDefinition> compiledRulesById) {

        if (file.Error != null) {
            return ResultForUnreadableFile(file);
        }

        var documentIndexes = new HashSet<int>(
            file.Documents.Select(static document => document.Index));
        SigmaDiagnostic[] sourceDiagnostics = compilation.Diagnostics
            .Where(item => documentIndexes.Contains(item.DocumentIndex))
            .ToArray();
        SigmaFileDiagnostic[] diagnostics = sourceDiagnostics
            .Select(item => new SigmaFileDiagnostic {
                Code = item.Code,
                Severity = item.Severity.ToString(),
                Message = item.Message,
                DocumentIndex = item.DocumentIndex - file.Documents[0].Index
            })
            .ToArray();
        var failedDocumentIndexes = new HashSet<int>(sourceDiagnostics
            .Where(static item => item.Severity == SigmaDiagnosticSeverity.Error)
            .Select(static item => item.DocumentIndex));
        EventDetectionRuleDefinition[] compiledRules = file.Documents
            .Where(document => document.SourceId != null &&
                compiledRulesById.ContainsKey(document.SourceId) &&
                !failedDocumentIndexes.Contains(document.Index))
            .Select(document => compiledRulesById[document.SourceId!])
            .ToArray();
        bool errors = sourceDiagnostics.Any(static item =>
            item.Severity == SigmaDiagnosticSeverity.Error);
        bool warnings = sourceDiagnostics.Any(static item =>
            item.Severity == SigmaDiagnosticSeverity.Warning);
        return new SigmaFileResult {
            Path = file.RelativePath,
            Category = file.Category,
            Status = errors
                ? SigmaFileStatus.Unsupported
                : warnings
                    ? SigmaFileStatus.SupportedWithWarnings
                    : SigmaFileStatus.Supported,
            CompiledRules = compiledRules.Length,
            Channels = compiledRules.Select(DescribeChannels).ToArray(),
            Diagnostics = diagnostics
        };
    }

    private static SigmaFileResult ResultForUnreadableFile(CorpusFile file) =>
        new() {
            Path = file.RelativePath,
            Category = file.Category,
            Status = SigmaFileStatus.Unsupported,
            CompiledRules = 0,
            Channels = Array.Empty<string>(),
            Diagnostics = new[] {
                new SigmaFileDiagnostic {
                    Code = "EVXSIGMAAUDIT001",
                    Severity = "Error",
                    Message = file.Error ?? "Sigma YAML contains no compilable documents.",
                    DocumentIndex = 0
                }
            }
        };

    private static string DescribeChannels(EventDetectionRuleDefinition definition) {
        // One step without a channel makes the whole correlation accept events from any log.
        if (definition.Steps.Any(static step => step.Channels.Count() == 0)) {
            return "(not restricted)";
        }
        string[] channels = definition.Channels
            .Concat(definition.Steps.SelectMany(static step => step.Channels))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(static channel => channel, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return channels.Length == 0 ? "(not restricted)" : string.Join(", ", channels);
    }

    private static string Hash(string value) {
        using SHA256 sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(Encoding.UTF8.GetBytes(value)));
    }

    private sealed record CorpusFile(
        string RelativePath,
        string Category,
        IReadOnlyList<CorpusDocument> Documents,
        string? Error);

    private sealed record CorpusDocument(
        int Index,
        string? SourceId,
        YamlNode Root);
}
