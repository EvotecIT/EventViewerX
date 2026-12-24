using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using OfficeIMO.Yaml;

namespace EventViewerX.Sigma;

/// <summary>Parses, validates, and compiles supported Sigma 2.x YAML into native EventViewerX detections.</summary>
public static class SigmaRuleCompiler {
    /// <summary>Compiles one or more YAML documents separated by <c>---</c>.</summary>
    public static SigmaCompilationResult CompileYaml(string yaml) => CompileYaml(yaml, null);

    /// <summary>Compiles one or more YAML documents using explicitly selected compilation options.</summary>
    public static SigmaCompilationResult CompileYaml(string yaml, SigmaCompilationOptions? options) {
        if (string.IsNullOrWhiteSpace(yaml)) {
            throw new ArgumentException("Sigma YAML cannot be empty.", nameof(yaml));
        }
        return Compile(new[] { new KeyValuePair<string?, string>(null, yaml) }, options);
    }

    // Each text is parsed on its own, so one malformed file does not hide the rules of the others.
    private static SigmaCompilationResult Compile(
        IEnumerable<KeyValuePair<string?, string>> textsByPath,
        SigmaCompilationOptions? options) {

        var sources = new List<SourceDocument>();
        // The parsed files stay open until compilation has read their nodes.
        var parsed = new List<YamlDocument>();
        try {
            foreach (KeyValuePair<string?, string> text in textsByPath) {
                try {
                    YamlDocument document = SigmaYaml.Parse(text.Value);
                    parsed.Add(document);
                    if (document.Documents.Count == 0 || string.IsNullOrWhiteSpace(text.Value)) {
                        throw new InvalidDataException("It contains no YAML document.");
                    }
                    sources.AddRange(document.Documents.Select(part => new SourceDocument(part.Root, text.Key)));
                } catch (InvalidDataException exception) {
                    sources.Add(new SourceDocument(text.Key, "Sigma YAML is invalid: " + exception.Message));
                }
            }
            return Compile(sources, options);
        } finally {
            foreach (YamlDocument document in parsed) {
                document.Dispose();
            }
        }
    }

    /// <summary>Compiles already parsed document roots as one unit; diagnostics refer to positions in the list.</summary>
    internal static SigmaCompilationResult Compile(IReadOnlyList<YamlNode> documents, SigmaCompilationOptions? options) =>
        Compile(documents.Select(static root => new SourceDocument(root, null)).ToArray(), options);

    private static SigmaCompilationResult Compile(IReadOnlyList<SourceDocument> documents, SigmaCompilationOptions? options) {
        var diagnostics = new List<SigmaDiagnostic>();
        var baseRules = new List<CompiledBaseRule>();
        var correlations = new List<CompiledCorrelation>();
        var invalidSchemaDocuments = new HashSet<int>();
        for (int index = 0; index < documents.Count; index++) {
            if (documents[index].Error is string error) {
                diagnostics.Add(Error("EVXSIGMA001", error, index));
                continue;
            }
            if (documents[index].Root is not YamlMapping root) {
                diagnostics.Add(Error("EVXSIGMA002", "A Sigma document root must be a mapping.", index));
                continue;
            }
            bool correlation = TryGet(root, "correlation", out _);
            bool schemaValid;
            try {
                schemaValid = SigmaSchemaCatalog.Validate(root, correlation);
            } catch (InvalidDataException exception) {
                diagnostics.Add(Error(
                    "EVXSIGMA004",
                    "The Sigma document cannot be represented by the supported schema profile: " + exception.Message,
                    index));
                invalidSchemaDocuments.Add(index);
                continue;
            }
            if (!schemaValid) {
                diagnostics.Add(Error(
                    "EVXSIGMA004",
                    $"The document does not satisfy the bundled EventViewerX Sigma {SigmaSchemaCatalog.SupportedSpecificationVersion} " +
                    $"{(correlation ? "correlation" : "detection")} JSON Schema profile.",
                    index));
                invalidSchemaDocuments.Add(index);
                continue;
            }
            if (TryGet(root, "detection", out _)) {
                TryCompileBaseRule(root, index, options, diagnostics, baseRules);
            } else if (!correlation) {
                diagnostics.Add(Error(
                    "EVXSIGMA003",
                    "EventViewerX supports Sigma detection and correlation documents; filters must be expressed as EVX tuning suppressions.",
                    index));
            }
        }

        SigmaSkippedRule[] skippedBaseRules = SkippedDocuments(documents, diagnostics);
        for (int index = 0; index < documents.Count; index++) {
            if (documents[index].Root is not YamlMapping root || !TryGet(root, "correlation", out _)) {
                continue;
            }
            if (!invalidSchemaDocuments.Contains(index)) {
                TryCompileCorrelation(root, index, documents, baseRules, skippedBaseRules, diagnostics, correlations);
            }
        }

        // On its own, a base rule would report every single event that its correlation only counts.
        IReadOnlyDictionary<CompiledBaseRule, string> correlationOnly = FindCorrelationOnlyRules(documents, baseRules);
        var used = new HashSet<CompiledBaseRule>(correlations.SelectMany(static correlation => correlation.ReferencedRules));
        foreach (SigmaDiagnostic diagnostic in diagnostics) {
            diagnostic.Path = documents[diagnostic.DocumentIndex].Path;
        }
        SigmaSkippedRule[] skipped = SkippedDocuments(documents, diagnostics)
            .Concat(correlationOnly.Where(item => !used.Contains(item.Key)).Select(item => Skipped(
                documents,
                item.Key.DocumentIndex,
                "EVXSIGMA211",
                $"Only skipped correlations use this rule: {item.Value}.")))
            .OrderBy(static rule => rule.DocumentIndex)
            .ToArray();
        IEventDetectionRule[] rules = baseRules
            .Where(rule => !correlationOnly.ContainsKey(rule))
            .Select(static rule => (IEventDetectionRule)new EventDetectionRule(rule.Definition))
            .Concat(correlations.Select(static correlation =>
                (IEventDetectionRule)new EventDetectionRule(correlation.Definition)))
            .ToArray();
        return new SigmaCompilationResult(rules, diagnostics, skipped, documents.Count);
    }

    private static SigmaSkippedRule[] SkippedDocuments(
        IReadOnlyList<SourceDocument> documents,
        IEnumerable<SigmaDiagnostic> diagnostics) => diagnostics
            .Where(static item => item.Severity == SigmaDiagnosticSeverity.Error)
            .GroupBy(static item => item.DocumentIndex)
            .Select(group => Skipped(
                documents,
                group.Key,
                group.First().Code,
                string.Join(" ", group.Select(static item => item.Message))))
            .ToArray();

    private static SigmaSkippedRule Skipped(
        IReadOnlyList<SourceDocument> documents,
        int index,
        string code,
        string reason) {

        var root = documents[index].Root as YamlMapping;
        return new SigmaSkippedRule(
            documents[index].Path,
            index,
            root == null ? string.Empty : OptionalText(root, "title"),
            root == null ? string.Empty : OptionalText(root, "id"),
            code,
            reason);
    }

    /// <summary>
    /// Returns the rules that do not run on their own, with the titles of the correlations that name them. These are the
    /// rules that at least one correlation names, when none of those correlations sets generate to true. It makes no
    /// difference whether a correlation runs or is skipped, or in which order the documents are.
    /// </summary>
    private static IReadOnlyDictionary<CompiledBaseRule, string> FindCorrelationOnlyRules(
        IReadOnlyList<SourceDocument> documents,
        IReadOnlyList<CompiledBaseRule> baseRules) {

        var titles = new Dictionary<CompiledBaseRule, string>();
        var generated = new HashSet<CompiledBaseRule>();
        foreach (SourceDocument document in documents) {
            if (document.Root is not YamlMapping root ||
                !TryGet(root, "correlation", out YamlNode? node) || node is not YamlMapping correlation) {
                continue;
            }
            string[] references = ReadableReferences(correlation);
            bool isGenerated = bool.TryParse(OptionalText(correlation, "generate"), out bool generate) && generate;
            string title = $"'{OptionalText(root, "title")}'";
            foreach (CompiledBaseRule rule in baseRules.Where(rule => references.Any(rule.IsNamed))) {
                if (isGenerated) {
                    generated.Add(rule);
                }
                titles[rule] = titles.TryGetValue(rule, out string? others) ? others + ", " + title : title;
            }
        }
        foreach (CompiledBaseRule rule in generated) {
            titles.Remove(rule);
        }
        return titles;
    }

    // The correlation is refused when its list also holds something else, but it still names these rules.
    private static string[] ReadableReferences(YamlMapping correlation) {
        if (!TryGet(correlation, "rules", out YamlNode? node)) {
            return Array.Empty<string>();
        }
        IEnumerable<YamlNode> items = node is YamlSequence sequence ? sequence : new[] { node! };
        return items.Select(SigmaYaml.Resolve)
            .OfType<YamlScalar>()
            .Select(static item => item.AsString().Trim())
            .Where(static item => item.Length > 0)
            .ToArray();
    }

    /// <summary>Loads and compiles Sigma YAML from disk.</summary>
    public static SigmaCompilationResult Load(string path) {
        if (string.IsNullOrWhiteSpace(path)) {
            throw new ArgumentException("Sigma path cannot be empty.", nameof(path));
        }
        return Load(path, null);
    }

    /// <summary>
    /// Loads and compiles Sigma YAML from disk using explicitly selected compilation options. The path can be a file, a
    /// wildcard for files in one folder, or a folder, which is read with its subfolders.
    /// </summary>
    public static SigmaCompilationResult Load(string path, SigmaCompilationOptions? options) {
        if (string.IsNullOrWhiteSpace(path)) {
            throw new ArgumentException("Sigma path cannot be empty.", nameof(path));
        }
        return Load(new[] { path }, options);
    }

    /// <summary>Loads several Sigma YAML files as one compilation unit so correlations can resolve across files.</summary>
    public static SigmaCompilationResult Load(IEnumerable<string> paths) {
        return Load(paths, null);
    }

    /// <summary>
    /// Loads several Sigma YAML files as one compilation unit using explicitly selected compilation options. Each path can
    /// be a file, a wildcard for files in one folder, or a folder, which is read with its subfolders.
    /// </summary>
    public static SigmaCompilationResult Load(IEnumerable<string> paths, SigmaCompilationOptions? options) {
        if (paths == null) {
            throw new ArgumentNullException(nameof(paths));
        }
        string[] resolved = SigmaRuleFiles.Resolve(paths);
        if (resolved.Length == 0) {
            throw new ArgumentException("At least one Sigma path is required.", nameof(paths));
        }
        return Compile(resolved.Select(static path => new KeyValuePair<string?, string>(path, File.ReadAllText(path))), options);
    }

    /// <summary>Creates a native integrity-protected pack from fully supported Sigma input.</summary>
    public static EventDetectionPack CompilePack(
        string yaml,
        string packId,
        string version,
        IEnumerable<string>? authors = null,
        string? license = null) {

        return CompilePack(yaml, packId, version, authors, license, null);
    }

    /// <summary>Creates a native integrity-protected pack from fully supported Sigma input using explicit compilation options.</summary>
    public static EventDetectionPack CompilePack(
        string yaml,
        string packId,
        string version,
        IEnumerable<string>? authors,
        string? license,
        SigmaCompilationOptions? options) {

        SigmaCompilationResult result = CompileYaml(yaml, options);
        return EventDetectionPack.Create(
            packId,
            version,
            result.GetRules(requireAll: true).Select(static rule => rule.Definition),
            authors,
            license);
    }

    private static void TryCompileBaseRule(
        YamlMapping root,
        int documentIndex,
        SigmaCompilationOptions? options,
        ICollection<SigmaDiagnostic> diagnostics,
        ICollection<CompiledBaseRule> rules) {

        try {
            string title = RequiredText(root, "title");
            string sourceId = OptionalText(root, "id");
            string name = OptionalText(root, "name");
            string sourceHash = Hash(SigmaYaml.CanonicalText(root));
            if (sourceId.Length == 0) {
                sourceId = "generated-" + sourceHash.Substring(0, 24).ToLowerInvariant();
                diagnostics.Add(new SigmaDiagnostic(
                    "EVXSIGMA010",
                    SigmaDiagnosticSeverity.Warning,
                    $"Sigma rule '{title}' has no id; a deterministic source-derived ID was assigned.",
                    documentIndex));
            }
            YamlMapping detection = Mapping(root, "detection");
            EventPredicate predicate = CompileDetection(detection, null);
            LogSourceSelectors selectors = CompileLogSource(root, predicate, options, documentIndex, diagnostics);
            if (selectors.Contract != null) {
                selectors.Contract.RequireFields(Selections(detection).Select(static item => item.Value));
                predicate = SigmaKnownDataPredicate.Create(CompileDetection(detection, selectors.Contract));
            }
            string status = OptionalText(root, "status");
            var definition = new EventDetectionRuleDefinition {
                RuleId = "SIGMA-" + sourceId,
                Version = "1.0.0",
                Title = title,
                Description = OptionalText(root, "description"),
                Severity = ParseSeverity(OptionalText(root, "level")),
                Confidence = Confidence(status),
                SourceKind = "Sigma",
                SourceId = sourceId,
                SourceStatus = status,
                SourceHash = sourceHash,
                License = OptionalText(root, "license"),
                Kind = EventDetectionRuleKind.Stateless,
                Channels = selectors.Channels,
                Providers = selectors.Providers,
                EventIds = selectors.EventIds,
                Predicate = predicate,
                Tags = TextList(root, "tags"),
                FalsePositives = TextList(root, "falsepositives"),
                References = TextList(root, "references")
            };
            if (rules.Any(rule => string.Equals(
                    rule.Definition.RuleId,
                    definition.RuleId,
                    StringComparison.OrdinalIgnoreCase))) {
                diagnostics.Add(Error(
                    "EVXSIGMA013",
                    $"Sigma rule ID '{sourceId}' is duplicated in the compilation unit.",
                    documentIndex));
                return;
            }
            rules.Add(new CompiledBaseRule(documentIndex, sourceId, name, definition, selectors.Contract));
        } catch (SigmaConditionException exception) {
            diagnostics.Add(Error(exception.Code, exception.Message, documentIndex));
        } catch (InvalidDataException exception) {
            diagnostics.Add(Error("EVXSIGMA011", exception.Message, documentIndex));
        } catch (ArgumentException exception) {
            diagnostics.Add(Error("EVXSIGMA012", exception.Message, documentIndex));
        }
    }

    private static IEnumerable<KeyValuePair<string, YamlNode>> Selections(YamlMapping detection) {
        foreach (YamlMappingEntry item in detection) {
            string name = Scalar(item.Key, "Sigma detection key");
            if (!string.Equals(name, "condition", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(name, "timeframe", StringComparison.OrdinalIgnoreCase)) {
                yield return new KeyValuePair<string, YamlNode>(name, item.Value);
            }
        }
    }

    private static EventPredicate CompileDetection(YamlMapping detection, SigmaFieldContract? contract) {
        var selections = new Dictionary<string, EventPredicate>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, YamlNode> item in Selections(detection)) {
            selections.Add(item.Key, SigmaSelectionCompiler.Compile(item.Value, contract));
        }
        return SigmaConditionCompiler.Compile(RequiredText(detection, "condition"), selections);
    }

    private static void TryCompileCorrelation(
        YamlMapping root,
        int documentIndex,
        IReadOnlyList<SourceDocument> documents,
        IReadOnlyList<CompiledBaseRule> baseRules,
        IReadOnlyList<SigmaSkippedRule> skippedBaseRules,
        ICollection<SigmaDiagnostic> diagnostics,
        ICollection<CompiledCorrelation> correlations) {

        try {
            string title = RequiredText(root, "title");
            string sourceId = OptionalText(root, "id");
            string documentHash = Hash(SigmaYaml.CanonicalText(root));
            if (sourceId.Length == 0) {
                sourceId = "generated-" + documentHash.Substring(0, 24).ToLowerInvariant();
            }
            YamlMapping correlation = Mapping(root, "correlation");
            if (TryGet(correlation, "aliases", out _)) {
                throw new SigmaConditionException(
                    "EVXSIGMA200",
                    "Sigma correlation aliases are rejected until EVX can preserve per-step alias joins exactly.");
            }
            string[] references = TextList(correlation, "rules");
            if (references.Length == 0) {
                throw new InvalidDataException("Sigma correlation.rules requires at least one rule reference.");
            }
            RequireNoSkippedRule(references, documents, baseRules, skippedBaseRules);
            CompiledBaseRule[] related = references.Select(reference => ResolveBaseRule(baseRules, reference)).ToArray();
            string sourceHash = Hash(
                documentHash + "\n" +
                string.Join("\n", related.Select(static rule =>
                    rule.SourceId + ":" + rule.Definition.SourceHash)));
            string type = RequiredText(correlation, "type").ToLowerInvariant();
            TimeSpan window = ParseTimespan(RequiredText(correlation, "timespan"));
            string[] groupBy = TextList(correlation, "group-by");
            if (groupBy.Length > 1) {
                throw new SigmaConditionException(
                    "EVXSIGMA201",
                    "EventViewerX currently supports exactly one Sigma correlation group-by field; multiple fields are rejected.");
            }
            EventDetectionRuleDefinition definition = CorrelationDefinition(
                root,
                correlation,
                sourceId,
                sourceHash,
                title,
                type,
                window,
                groupBy.SingleOrDefault(),
                related);
            if (baseRules.Any(rule => string.Equals(
                    rule.Definition.RuleId,
                    definition.RuleId,
                    StringComparison.OrdinalIgnoreCase)) ||
                correlations.Any(correlationRule => string.Equals(
                    correlationRule.Definition.RuleId,
                    definition.RuleId,
                    StringComparison.OrdinalIgnoreCase))) {
                diagnostics.Add(Error(
                    "EVXSIGMA013",
                    $"Sigma rule ID '{sourceId}' is duplicated in the compilation unit.",
                    documentIndex));
                return;
            }
            correlations.Add(new CompiledCorrelation(definition, related));
        } catch (SigmaConditionException exception) {
            diagnostics.Add(Error(exception.Code, exception.Message, documentIndex));
        } catch (InvalidDataException exception) {
            diagnostics.Add(Error("EVXSIGMA202", exception.Message, documentIndex));
        } catch (ArgumentException exception) {
            diagnostics.Add(Error("EVXSIGMA203", exception.Message, documentIndex));
        }
    }

    private static EventDetectionRuleDefinition CorrelationDefinition(
        YamlMapping root,
        YamlMapping correlation,
        string sourceId,
        string sourceHash,
        string title,
        string type,
        TimeSpan window,
        string? groupBy,
        IReadOnlyList<CompiledBaseRule> related) {

        var definition = new EventDetectionRuleDefinition {
            RuleId = "SIGMA-" + sourceId,
            Version = "1.0.0",
            Title = title,
            Description = OptionalText(root, "description"),
            Severity = ParseSeverity(OptionalText(root, "level")),
            Confidence = Confidence(OptionalText(root, "status")),
            SourceKind = "Sigma",
            SourceId = sourceId,
            SourceStatus = OptionalText(root, "status"),
            SourceHash = sourceHash,
            License = OptionalText(root, "license"),
            Window = window,
            GroupBy = MapCorrelationField(groupBy, related),
            Tags = TextList(root, "tags"),
            FalsePositives = TextList(root, "falsepositives"),
            References = TextList(root, "references")
        };
        if (type is "temporal" or "temporal_ordered") {
            definition.Kind = type == "temporal"
                ? EventDetectionRuleKind.Temporal
                : EventDetectionRuleKind.OrderedTemporal;
            definition.Steps = related.Select(rule => new EventDetectionStepDefinition {
                Name = string.IsNullOrWhiteSpace(rule.Name) ? rule.SourceId : rule.Name,
                EventTypes = rule.Definition.EventTypes,
                EventIds = rule.Definition.EventIds,
                Channels = rule.Definition.Channels,
                Providers = rule.Definition.Providers,
                Predicate = RequireRecorded(rule, definition.GroupBy)
            }).ToArray();
            return definition;
        }
        if (related.Count != 1) {
            throw new SigmaConditionException(
                "EVXSIGMA204",
                "Event-count and value-count correlations with multiple base rules are rejected to avoid selector cross-product weakening.");
        }
        CompiledBaseRule source = related[0];
        definition.EventTypes = source.Definition.EventTypes;
        definition.EventIds = source.Definition.EventIds;
        definition.Channels = source.Definition.Channels;
        definition.Providers = source.Definition.Providers;
        (int threshold, string? distinctField) = ParseCorrelationCondition(correlation, type);
        definition.Threshold = threshold;
        if (type == "event_count") {
            definition.Kind = EventDetectionRuleKind.Threshold;
        } else if (type == "value_count") {
            definition.Kind = EventDetectionRuleKind.DistinctValue;
            definition.DistinctBy = MapCorrelationField(distinctField, related);
        } else {
            throw new SigmaConditionException(
                "EVXSIGMA205",
                $"Sigma correlation type '{type}' is unsupported. Supported types: event_count, value_count, temporal, temporal_ordered.");
        }
        definition.Predicate = RequireRecorded(source, definition.GroupBy, definition.DistinctBy);
        return definition;
    }

    // Events whose correlation field was left empty are unrelated, not one group or one distinct value.
    private static EventPredicate? RequireRecorded(CompiledBaseRule rule, params string?[] fields) {
        EventPredicate? predicate = rule.Definition.Predicate;
        if (rule.Contract == null || predicate == null) {
            return predicate;
        }
        EventPredicate[] recorded = fields
            .Where(static field => field != null && !SigmaFieldContract.IsSystemField(field))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(static field => SigmaKnownDataPredicate.IsNotEmpty(field!))
            .ToArray();
        return recorded.Length == 0
            ? predicate
            : EventPredicate.AllOf(new[] { predicate }.Concat(recorded).ToArray());
    }

    private static (int Threshold, string? Field) ParseCorrelationCondition(
        YamlMapping correlation,
        string type) {

        YamlMapping condition = Mapping(correlation, "condition");
        string? field = OptionalText(condition, "field");
        int? threshold = null;
        foreach (string comparison in new[] { "gte", "gt", "eq", "lt", "lte", "neq" }) {
            if (!TryGet(condition, comparison, out YamlNode? node)) {
                continue;
            }
            if (threshold.HasValue) {
                throw new InvalidDataException("Sigma correlation.condition must contain exactly one comparison.");
            }
            if (!int.TryParse(Scalar(node!, "Sigma correlation threshold"), NumberStyles.None, CultureInfo.InvariantCulture, out int value) ||
                value < 1) {
                throw new InvalidDataException("Sigma correlation threshold must be a positive integer.");
            }
            threshold = comparison switch {
                "gte" => value,
                "gt" when value < int.MaxValue => value + 1,
                _ => throw new SigmaConditionException(
                    "EVXSIGMA206",
                    $"Sigma correlation comparison '{comparison}' cannot be preserved by the EVX at-least threshold engine.")
            };
        }
        if (!threshold.HasValue) {
            throw new InvalidDataException("Sigma correlation.condition requires gte or gt.");
        }
        if (type == "value_count" && string.IsNullOrWhiteSpace(field)) {
            throw new InvalidDataException("Sigma value_count correlation requires condition.field.");
        }
        return (threshold.Value, field);
    }

    private static LogSourceSelectors CompileLogSource(
        YamlMapping root,
        EventPredicate predicate,
        SigmaCompilationOptions? options,
        int documentIndex,
        ICollection<SigmaDiagnostic> diagnostics) {

        if (!TryGet(root, "logsource", out YamlNode? node) || node is not YamlMapping logSource) {
            diagnostics.Add(new SigmaDiagnostic(
                "EVXSIGMA020",
                SigmaDiagnosticSeverity.Warning,
                "Sigma rule has no logsource; EVX will rely on exact managed predicate verification.",
                documentIndex));
            return new LogSourceSelectors(
                Array.Empty<string>(),
                Array.Empty<string>(),
                SigmaSelectionCompiler.GetGuaranteedEventIds(predicate));
        }
        string product = OptionalText(logSource, "product");
        if (product.Length != 0 && !string.Equals(product, "windows", StringComparison.OrdinalIgnoreCase)) {
            throw new SigmaConditionException(
                "EVXSIGMA021",
                $"Sigma logsource product '{product}' is not supported by the Windows event observation adapter.");
        }
        string service = OptionalText(logSource, "service");
        string category = OptionalText(logSource, "category");
        string? channel = service.ToLowerInvariant() switch {
            "security" => "Security",
            "system" => "System",
            "application" => "Application",
            "powershell" => "Microsoft-Windows-PowerShell/Operational",
            "powershell-classic" => "Windows PowerShell",
            "windefend" or "defender" => "Microsoft-Windows-Windows Defender/Operational",
            "sysmon" => "Microsoft-Windows-Sysmon/Operational",
            "" => null,
            _ => throw new SigmaConditionException(
                "EVXSIGMA022",
                $"Sigma Windows logsource service '{service}' has no lossless EventViewerX channel mapping.")
        };
        int[] eventIds = SigmaSelectionCompiler.GetGuaranteedEventIds(predicate);
        string[] channels = channel == null ? Array.Empty<string>() : new[] { channel };
        string[] providers = Array.Empty<string>();
        SigmaFieldContract? contract = null;
        if (category.Length != 0 && eventIds.Length == 0) {
            SigmaLogSourceProfile? profile = options?.LogSourceProfile;
            if (profile == null || !profile.TryGetMapping(category, out SigmaLogSourceMapping mapping)) {
                throw new SigmaConditionException(
                    "EVXSIGMA023",
                    $"Sigma category '{category}' cannot be preserved losslessly without an explicit EventID constraint on every matching branch or an explicitly selected telemetry profile mapping.");
            }
            if (channel != null && !mapping.Channels.Contains(channel, StringComparer.OrdinalIgnoreCase)) {
                throw new SigmaConditionException(
                    "EVXSIGMA024",
                    $"Sigma category '{category}' resolves to telemetry that conflicts with service '{service}' in profile '{profile.ProfileId}' version '{profile.Version}'.");
            }
            channels = channel == null
                ? mapping.Channels.ToArray()
                : new[] { channel };
            providers = mapping.Providers.ToArray();
            eventIds = mapping.EventIds.ToArray();
            if (mapping.Fields.Count != 0) {
                contract = new SigmaFieldContract(profile, mapping, explicitEventId: false);
            }
        } else if (category.Length != 0 &&
            options?.LogSourceProfile is SigmaLogSourceProfile selected &&
            selected.TryGetMapping(category, out SigmaLogSourceMapping selectedMapping) &&
            selectedMapping.Fields.Count != 0 &&
            eventIds.All(selectedMapping.EventIds.Contains) &&
            (channel == null || selectedMapping.Channels.Contains(channel, StringComparer.OrdinalIgnoreCase))) {
            // The rule names the same event the profile would choose, so the same fields are available.
            channels = channel == null ? selectedMapping.Channels.ToArray() : channels;
            providers = selectedMapping.Providers.ToArray();
            contract = new SigmaFieldContract(selected, selectedMapping, explicitEventId: true);
        }
        return new LogSourceSelectors(channels, providers, eventIds, contract);
    }

    // Checked before the reference is resolved: a supported rule with the same name must not take the place of a skipped one.
    private static void RequireNoSkippedRule(
        IReadOnlyCollection<string> references,
        IReadOnlyList<SourceDocument> documents,
        IReadOnlyList<CompiledBaseRule> baseRules,
        IEnumerable<SigmaSkippedRule> skippedBaseRules) {

        foreach (SigmaSkippedRule rule in skippedBaseRules) {
            if (documents[rule.DocumentIndex].Root is not YamlMapping root) {
                continue;
            }
            string name = OptionalText(root, "name");
            // The first rule with a duplicated ID still runs. A reference that also names that rule is fine.
            CompiledBaseRule? first = rule.Code == "EVXSIGMA013"
                ? baseRules.FirstOrDefault(item => string.Equals(
                    rule.Id.Length == 0 ? item.Name : item.SourceId,
                    rule.Id.Length == 0 ? name : rule.Id,
                    StringComparison.OrdinalIgnoreCase))
                : null;
            if (references.Any(reference =>
                    (string.Equals(rule.Id, reference, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(name, reference, StringComparison.OrdinalIgnoreCase)) &&
                    first?.IsNamed(reference) != true)) {
                throw new SigmaConditionException(
                    "EVXSIGMA210",
                    $"The correlation needs the rule '{(rule.Title.Length == 0 ? rule.Id : rule.Title)}', which is skipped. {rule.Code}: {rule.Reason}");
            }
        }
    }

    private static CompiledBaseRule ResolveBaseRule(
        IEnumerable<CompiledBaseRule> rules,
        string reference) {

        CompiledBaseRule[] matches = rules.Where(rule => rule.IsNamed(reference)).ToArray();
        return matches.Length switch {
            1 => matches[0],
            0 => throw new InvalidDataException($"Sigma correlation references unknown rule '{reference}'."),
            _ => throw new InvalidDataException($"Sigma correlation reference '{reference}' is ambiguous.")
        };
    }

    private static TimeSpan ParseTimespan(string value) {
        if (value.Length < 2 ||
            !int.TryParse(value.Substring(0, value.Length - 1), NumberStyles.None, CultureInfo.InvariantCulture, out int count) ||
            count <= 0) {
            throw new InvalidDataException($"Sigma timespan '{value}' is invalid.");
        }
        char unit = value[value.Length - 1];
        int maximum = unit switch {
            's' => 30 * 24 * 60 * 60,
            'm' => 30 * 24 * 60,
            'h' => 30 * 24,
            'd' => 30,
            'w' => 4,
            _ => throw new SigmaConditionException(
                "EVXSIGMA207",
                "EventViewerX supports bounded Sigma timespans in seconds, minutes, hours, days, or weeks; months and years are rejected.")
        };
        if (count > maximum) {
            throw new SigmaConditionException("EVXSIGMA208", "Sigma correlation timespan exceeds the 30-day EVX safety bound.");
        }
        return unit switch {
            's' => TimeSpan.FromSeconds(count),
            'm' => TimeSpan.FromMinutes(count),
            'h' => TimeSpan.FromHours(count),
            'd' => TimeSpan.FromDays(count),
            'w' => TimeSpan.FromDays(count * 7D),
            _ => throw new InvalidOperationException("The Sigma timespan unit was validated before conversion.")
        };
    }

    private static EventDetectionSeverity ParseSeverity(string value) => value.ToLowerInvariant() switch {
        "informational" or "" => EventDetectionSeverity.Informational,
        "low" => EventDetectionSeverity.Low,
        "medium" => EventDetectionSeverity.Medium,
        "high" => EventDetectionSeverity.High,
        "critical" => EventDetectionSeverity.Critical,
        _ => throw new InvalidDataException($"Sigma level '{value}' is not supported.")
    };

    private static int Confidence(string status) => status.ToLowerInvariant() switch {
        "stable" => 90,
        "test" => 70,
        "experimental" => 50,
        "deprecated" or "unsupported" => 20,
        _ => 60
    };

    private static string? MapCorrelationField(string? field, IReadOnlyList<CompiledBaseRule> related) {
        if (string.IsNullOrWhiteSpace(field)) {
            return null;
        }
        if (related.Any(static rule => rule.Contract != null)) {
            string?[] mapped = related
                .Select(rule => rule.Contract == null ? MapCorrelationField(field) : rule.Contract.MapField(field!))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            return mapped.Length == 1
                ? mapped[0]
                : throw new SigmaConditionException(
                    "EVXSIGMA209",
                    $"Sigma correlation field '{field}' has different names in the related events ({string.Join(", ", mapped)}), so they cannot be joined.");
        }
        return MapCorrelationField(field);
    }

    private static string? MapCorrelationField(string? field) {
        if (string.IsNullOrWhiteSpace(field)) {
            return null;
        }
        return field!.ToLowerInvariant() switch {
            "targetusername" => "TargetUserName",
            "username" or "user" => "Who",
            "computer" or "computername" => "SourceComputer",
            "sourceip" or "ipaddress" => "IpAddress",
            _ => field.Trim()
        };
    }

    private static YamlMapping Mapping(YamlMapping parent, string key) {
        if (!TryGet(parent, key, out YamlNode? node) || node is not YamlMapping mapping) {
            throw new InvalidDataException($"Sigma {key} must be a mapping.");
        }
        return mapping;
    }

    private static string RequiredText(YamlMapping mapping, string key) {
        string value = OptionalText(mapping, key);
        if (value.Length == 0) {
            throw new InvalidDataException($"Sigma {key} is required.");
        }
        return value;
    }

    private static string OptionalText(YamlMapping mapping, string key) =>
        TryGet(mapping, key, out YamlNode? node) && node is YamlScalar scalar
            ? scalar.AsString().Trim()
            : string.Empty;

    private static string[] TextList(YamlMapping mapping, string key) {
        if (!TryGet(mapping, key, out YamlNode? node)) {
            return Array.Empty<string>();
        }
        if (node is YamlScalar scalar) {
            string scalarValue = scalar.AsString();
            return string.IsNullOrWhiteSpace(scalarValue) ? Array.Empty<string>() : new[] { scalarValue.Trim() };
        }
        if (node is not YamlSequence sequence) {
            throw new InvalidDataException($"Sigma {key} must be a scalar or list.");
        }
        return sequence.Select(item => Scalar(item, $"Sigma {key} item").Trim()).ToArray();
    }

    private static bool TryGet(YamlMapping mapping, string key, out YamlNode? value) =>
        SigmaYaml.TryGet(mapping, key, out value);

    private static string Scalar(YamlNode node, string description) {
        if (SigmaYaml.Resolve(node) is not YamlScalar scalar) {
            throw new InvalidDataException(description + " must be a scalar.");
        }
        return scalar.AsString();
    }

    private static string Hash(string value) {
        using SHA256 algorithm = SHA256.Create();
        return string.Concat(algorithm.ComputeHash(Encoding.UTF8.GetBytes(value))
            .Select(static item => item.ToString("X2", CultureInfo.InvariantCulture)));
    }

    private static SigmaDiagnostic Error(string code, string message, int documentIndex) =>
        new(code, SigmaDiagnosticSeverity.Error, message, documentIndex);

    private sealed class SourceDocument {
        internal SourceDocument(YamlNode root, string? path) {
            Root = root;
            Path = path;
        }

        internal SourceDocument(string? path, string error) {
            Path = path;
            Error = error;
        }

        internal YamlNode? Root { get; }
        internal string? Path { get; }
        internal string? Error { get; }
    }

    private sealed class CompiledBaseRule {
        internal CompiledBaseRule(
            int documentIndex,
            string sourceId,
            string name,
            EventDetectionRuleDefinition definition,
            SigmaFieldContract? contract) {

            DocumentIndex = documentIndex;
            SourceId = sourceId;
            Name = name;
            Definition = definition;
            Contract = contract;
        }

        internal int DocumentIndex { get; }
        internal string SourceId { get; }
        internal string Name { get; }
        internal EventDetectionRuleDefinition Definition { get; }
        internal SigmaFieldContract? Contract { get; }

        internal bool IsNamed(string reference) =>
            string.Equals(SourceId, reference, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(Name, reference, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class CompiledCorrelation {
        internal CompiledCorrelation(
            EventDetectionRuleDefinition definition,
            IReadOnlyList<CompiledBaseRule> referencedRules) {

            Definition = definition;
            ReferencedRules = referencedRules;
        }

        internal EventDetectionRuleDefinition Definition { get; }
        internal IReadOnlyList<CompiledBaseRule> ReferencedRules { get; }
    }

    private readonly struct LogSourceSelectors {
        internal LogSourceSelectors(string[] channels, string[] providers, int[] eventIds, SigmaFieldContract? contract = null) {
            Channels = channels;
            Providers = providers;
            EventIds = eventIds;
            Contract = contract;
        }

        internal string[] Channels { get; }
        internal string[] Providers { get; }
        internal int[] EventIds { get; }
        internal SigmaFieldContract? Contract { get; }
    }
}
