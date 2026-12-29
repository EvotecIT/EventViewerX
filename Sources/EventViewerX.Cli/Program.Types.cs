using System.Text.Json;
using EventViewerX.Presentation;

namespace EventViewerX.Cli;

internal static partial class Program {
    private static int ListTypes(CliArguments options) {
        if (options.Get("definition") is string definitionPath) {
            if (options.Has("type")) {
                throw new ArgumentException("types accepts either --type or --definition, not both.");
            }
            EventDefinition custom = EventDefinition.Load(definitionPath);
            EventPredicateBuilder customBuilder = EventPredicateBuilder.ForDefinition(custom);
            if (ShowsViews(options)) {
                return WriteView(EventConsoleViews.Type(custom.Name, custom.DisplayName, custom.Description, null, custom.Sources.Select(static source => (source.LogName, source.EventIds, source.ProviderNames)), customBuilder.Fields));
            }
            return WriteJson(new {
                custom.Name,
                custom.DisplayName,
                custom.Description,
                custom.Category,
                IsComposite = false,
                Sources = custom.Sources.Select(static source => new {
                    source.LogName,
                    source.EventIds,
                    source.ProviderNames
                }),
                Fields = DescribeFields(customBuilder.Fields)
            });
        }
        EventType[] selected = ParseTypes(options.GetMany("type"));
        IEnumerable<EventTypeDefinition> definitions = selected.Length == 0
            ? EventTypeCatalog.GetDefinitions()
            : selected.Select(EventTypeCatalog.GetDefinition);
        if (ShowsViews(options) && selected.Length == 0) {
            return WriteView(EventConsoleViews.Types(definitions.ToArray()));
        }
        foreach (EventTypeDefinition definition in definitions) {
            EventPredicateBuilder builder = EventPredicateBuilder.ForType(definition.Type);
            if (ShowsViews(options)) {
                WriteView(EventConsoleViews.Type(definition.Name, definition.DisplayName, definition.Description, definition.UnavailableReason, definition.Sources.Select(static source => (source.LogName, source.EventIds, source.ProviderNames)), builder.Fields));
                continue;
            }
            Console.WriteLine(JsonSerializer.Serialize(new {
                definition.Name,
                definition.DisplayName,
                definition.UnavailableReason,
                definition.Description,
                definition.Category,
                definition.IsComposite,
                Sources = definition.Sources.Select(static source => new { source.LogName, source.EventIds, source.ProviderNames }),
                Fields = DescribeFields(builder.Fields)
            }, JsonOptions));
        }
        return 0;
    }

    private static object[] DescribeFields(IReadOnlyList<EventPredicateField> fields) => fields
        .Select(static field => (object)new {
            field.Name,
            field.DisplayName,
            field.Definition.Description,
            ValueType = field.Definition.ValueType.FullName,
            field.Definition.IsCommon,
            field.Definition.IsFilterable,
            field.Definition.Aliases,
            field.Definition.FilterStage,
            field.Definition.SupportedOperators
        })
        .ToArray();
}
