namespace PSEventViewer;

/// <summary>Converts PowerShell predicate inputs into the canonical EventViewerX model.</summary>
internal static class PowerShellEventPredicateAdapter {
    /// <summary>Returns the path when the value names a file instead of holding the content itself.</summary>
    internal static string? GetFile(object? value) {
        while (value is PSObject wrapper && wrapper.BaseObject != value) {
            value = wrapper.BaseObject;
        }
        return value is string text && File.Exists(text) ? text : null;
    }

    internal static EventPredicate? Resolve(
        object? value,
        string parameterName,
        EventPredicateBuilder? builder = null) {

        while (value is PSObject wrapper && wrapper.BaseObject != value) {
            value = wrapper.BaseObject;
        }
        if (value == null) {
            return null;
        }
        EventPredicate predicate = value switch {
            EventPredicate typed => typed,
            PowerShellEventPredicateBuilder filterBuilder => filterBuilder.Build(),
            ScriptBlock scriptBlock => PowerShellEventPredicateAstParser.Parse(scriptBlock, builder),
            string text when File.Exists(text) => EventPredicate.Load(text),
            string text => EventPredicate.ParseJson(text),
            _ => throw new PSArgumentException(
                $"{parameterName} must be a typed filter builder, EventPredicate, restricted ScriptBlock, predicate JSON, or predicate JSON file path.",
                parameterName)
        };
        predicate.Validate();
        return predicate;
    }
}
