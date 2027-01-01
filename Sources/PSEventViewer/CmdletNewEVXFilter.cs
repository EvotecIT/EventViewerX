namespace PSEventViewer;

/// <summary>Creates a filter that can be used again, or the query text for other tools.</summary>
/// <para>With -Type or -Definition the filter knows the fields of the event type, such as Who or IPAddress, and offers conditions for them. The other EventViewerX commands accept it with -Filter.</para>
/// <para>With -AsXPath, -LogName or -Path it returns query text for Get-WinEvent, Event Viewer or an event subscription.</para>
/// <example>
///   <summary>Create a filter for failed sign-ins</summary>
///   <code>$filter = New-EVXFilter -EventId 4625 -TimePeriod Last24Hours</code>
///   <para>Returns a filter that Get-EVXEvent, Watch-EVXEvent and others accept with -Filter.</para>
/// </example>
/// <example>
///   <summary>Create XPath for Get-WinEvent</summary>
///   <code>Get-WinEvent -LogName Security -FilterXPath (New-EVXFilter -EventId 4625 -AsXPath)</code>
///   <para>Returns the filter as XPath text.</para>
/// </example>
/// <example>
///   <summary>Create QueryList XML for a custom view or WEC</summary>
///   <code>New-EVXFilter -LogName Security -EventId 4625 -NamedDataExcludeFilter @{ TargetUserName = 'svc_legacy' }</code>
///   <para>Returns QueryList XML with native Select and Suppress clauses.</para>
/// </example>
/// <example>
///   <summary>Filter by the fields of an event type</summary>
///   <code>$filter = New-EVXFilter -Type ADUserLogonFailed; $filter.AllOf($filter.Fields.ObjectAffected.In('EVOTEC\Alice', 'EVOTEC\Bob'), $filter.Fields.IPAddress.MatchesSubnet('10.0.0.0/8')); Get-EVXEvent -Filter $filter -TimePeriod Last7Days</code>
///   <para>The filter knows its event type, so the query needs no -Type.</para>
/// </example>
/// <example>
///   <summary>See where a condition is applied</summary>
///   <code>New-EVXFilter -Type ADUserLogonFailed -Where { $_.ObjectAffected -like 'EVOTEC\*' } -Explain</code>
///   <para>Shows which part Windows filters and which part EventViewerX does, without reading events.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXFilter.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXEvent.md">Get-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Show-EVXEvent.md">Show-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Watch-EVXEvent.md">Watch-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Export-EVXEvent.md">Export-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(VerbsCommon.New, "EVXFilter", DefaultParameterSetName = "Object")]
[Alias("Get-EVXFilter")]
[OutputType(typeof(EventFilter), ParameterSetName = new[] { "Object" })]
[OutputType(typeof(string), ParameterSetName = new[] { "XPath", "ChannelXml", "FileXml" })]
[OutputType(typeof(PowerShellEventPredicateBuilder), ParameterSetName = new[] { "Type", "Definition" })]
public sealed class CmdletNewEVXFilter : PSCmdlet {
    /// <summary>Built-in event type whose fields the filter offers.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "Type")]
    [Selection]
    public EventType? Type { get; set; }

    /// <summary>Your own event definition, or its JSON file, whose fields the filter offers.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "Definition")]
    [FileSystemPath(ExistingFileOnly = true)]
    [Selection]
    public object? Definition { get; set; }

    /// <summary>Condition on the fields, as a script block. Only comparisons are allowed.</summary>
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Definition")]
    [FileSystemPath(ExistingFileOnly = true)]
    [Selection]
    public object? Where { get; set; }

    /// <summary>Returns the native and managed execution plan for Where instead of the reusable filter.</summary>
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Definition")]
    public SwitchParameter Explain { get; set; }

    /// <summary>Event identifiers to include.</summary>
    [Alias("Id")]
    [Parameter(ParameterSetName = "Object")]
    [Parameter(ParameterSetName = "XPath")]
    [Parameter(ParameterSetName = "ChannelXml")]
    [Parameter(ParameterSetName = "FileXml")]
    [WholeNumbers]
    [Selection]
    public int[]? EventId { get; set; }

    /// <summary>Event record identifiers to include.</summary>
    [Alias("EventRecordId")]
    [Parameter(ParameterSetName = "Object")]
    [Parameter(ParameterSetName = "XPath")]
    [Parameter(ParameterSetName = "ChannelXml")]
    [Parameter(ParameterSetName = "FileXml")]
    [WholeNumbers]
    [Selection]
    public long[]? RecordId { get; set; }

    /// <summary>Provider names to include.</summary>
    [Parameter(ParameterSetName = "Object")]
    [Parameter(ParameterSetName = "XPath")]
    [Parameter(ParameterSetName = "ChannelXml")]
    [Parameter(ParameterSetName = "FileXml")]
    [Selection]
    public string[]? ProviderName { get; set; }

    /// <summary>Numeric Windows event levels to include.</summary>
    [Parameter(ParameterSetName = "Object")]
    [Parameter(ParameterSetName = "XPath")]
    [Parameter(ParameterSetName = "ChannelXml")]
    [Parameter(ParameterSetName = "FileXml")]
    [WholeNumbers(AcceptsNames = true)]
    [Selection]
    public EventViewerX.Level[]? Level { get; set; }

    /// <summary>Windows keyword masks to include.</summary>
    [Parameter(ParameterSetName = "Object")]
    [Parameter(ParameterSetName = "XPath")]
    [Parameter(ParameterSetName = "ChannelXml")]
    [Parameter(ParameterSetName = "FileXml")]
    [WholeNumbers]
    [Selection]
    public long[]? Keywords { get; set; }

    /// <summary>Absolute beginning of the time range.</summary>
    [Alias("DateFrom")]
    [Parameter(ParameterSetName = "Object")]
    [Parameter(ParameterSetName = "XPath")]
    [Parameter(ParameterSetName = "ChannelXml")]
    [Parameter(ParameterSetName = "FileXml")]
    [Selection]
    public DateTime? StartTime { get; set; }

    /// <summary>Absolute end of the time range.</summary>
    [Alias("DateTo")]
    [Parameter(ParameterSetName = "Object")]
    [Parameter(ParameterSetName = "XPath")]
    [Parameter(ParameterSetName = "ChannelXml")]
    [Parameter(ParameterSetName = "FileXml")]
    [Selection]
    public DateTime? EndTime { get; set; }

    /// <summary>Named relative time range.</summary>
    [Parameter(ParameterSetName = "Object")]
    [Parameter(ParameterSetName = "XPath")]
    [Parameter(ParameterSetName = "ChannelXml")]
    [Parameter(ParameterSetName = "FileXml")]
    [Selection]
    public TimePeriod? TimePeriod { get; set; }

    /// <summary>User security identifiers to include.</summary>
    [Parameter(ParameterSetName = "Object")]
    [Parameter(ParameterSetName = "XPath")]
    [Parameter(ParameterSetName = "ChannelXml")]
    [Parameter(ParameterSetName = "FileXml")]
    [Selection]
    public string[]? UserId { get; set; }

    /// <summary>Unnamed EventData values to include.</summary>
    [Parameter(ParameterSetName = "Object")]
    [Parameter(ParameterSetName = "XPath")]
    [Parameter(ParameterSetName = "ChannelXml")]
    [Parameter(ParameterSetName = "FileXml")]
    [Selection(AllowEmptyText = true)]
    public string[]? Data { get; set; }

    /// <summary>Named EventData values to include.</summary>
    [Parameter(ParameterSetName = "Object")]
    [Parameter(ParameterSetName = "XPath")]
    [Parameter(ParameterSetName = "ChannelXml")]
    [Parameter(ParameterSetName = "FileXml")]
    [Selection]
    public Hashtable? NamedDataFilter { get; set; }

    /// <summary>Named EventData values to suppress.</summary>
    [Parameter(ParameterSetName = "Object")]
    [Parameter(ParameterSetName = "XPath")]
    [Parameter(ParameterSetName = "ChannelXml")]
    [Parameter(ParameterSetName = "FileXml")]
    [Selection(AllowEmpty = true, LeaveOutTo = "exclude nothing")]
    public Hashtable? NamedDataExcludeFilter { get; set; }

    /// <summary>Event identifiers to suppress.</summary>
    [Alias("ExcludeId")]
    [Parameter(ParameterSetName = "Object")]
    [Parameter(ParameterSetName = "XPath")]
    [Parameter(ParameterSetName = "ChannelXml")]
    [Parameter(ParameterSetName = "FileXml")]
    [WholeNumbers]
    [Selection(AllowEmpty = true, LeaveOutTo = "exclude nothing")]
    public int[]? ExcludeEventId { get; set; }

    /// <summary>Returns one native XPath expression.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "XPath")]
    public SwitchParameter AsXPath { get; set; }

    /// <summary>Channel used to produce QueryList XML.</summary>
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "ChannelXml")]
    [Selection]
    public string[] LogName { get; set; } = Array.Empty<string>();

    /// <summary>Offline event-log files used to produce QueryList XML.</summary>
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "FileXml")]
    [Alias("PSPath")]
    [FileSystemPath(AcceptsPatterns = true)]
    [Selection]
    public string[] Path { get; set; } = Array.Empty<string>();

    /// <inheritdoc />
    protected override void ProcessRecord() {
        if (ParameterSetName is "Type" or "Definition") {
            WriteTypedBuilder();
            return;
        }
        EventFilter filter = PowerShellEventFilterAdapter.CreateFilter(
            EventId,
            RecordId,
            ProviderName,
            Level,
            Keywords,
            StartTime,
            EndTime,
            TimePeriod,
            UserId,
            Data,
            NamedDataFilter,
            NamedDataExcludeFilter,
            ExcludeEventId);
        if (filter.StartTime?.ToUniversalTime() > filter.EndTime?.ToUniversalTime()) {
            throw new PSArgumentException("StartTime is later than EndTime.");
        }
        if ((EventId ?? Array.Empty<int>()).Concat(ExcludeEventId ?? Array.Empty<int>()).Where(static id => id is < 0 or > 65535).ToArray() is { Length: > 0 } invalid) {
            throw new PSArgumentException($"Event IDs are between 0 and 65535, so {string.Join(", ", invalid)} can't match.");
        }
        if (ParameterSetName == "Object") {
            WriteObject(filter);
            return;
        }

        EventFilterCompiler.SplitNamedDataExclusions(
            filter,
            out EventFilter? select,
            out EventFilter? suppression);
        IReadOnlyList<EventFilter> partitions =
            EventFilterPartitioner.Partition(select!);
        IReadOnlyList<EventFilter> suppressions =
            EventFilterPartitioner.PartitionNamedDataSuppression(suppression);
        if (ParameterSetName == "XPath") {
            if (suppressions.Count > 0) {
                throw new PSArgumentException(
                    "Named-data exclusions require QueryList XML. Supply LogName or Path instead of AsXPath.");
            }
            if (partitions.Count != 1) {
                throw new PSArgumentException(
                    "The filter exceeds one native XPath expression. Supply LogName or Path to generate partitioned QueryList XML.");
            }
            WriteObject(EventFilterCompiler.BuildXPath(partitions[0]));
            return;
        }

        string queryXml = ParameterSetName == "ChannelXml"
            ? EventFilterCompiler.BuildChannelUnionQueryXml(
                LogName,
                partitions,
                suppressions)
            : EventFilterCompiler.BuildFileUnionQueryXml(
                Path.SelectMany(path => WildcardPattern.ContainsWildcardCharacters(path) ? PowerShellEventFiles.Expand(SessionState, new[] { path }, nameof(Path)) : new[] { System.IO.Path.GetFullPath(path) }),
                partitions,
                suppressions);
        WriteObject(queryXml);
    }

    private void WriteTypedBuilder() {
        EventDefinition? definition = ParameterSetName == "Definition"
            ? ResolveDefinition()
            : null;
        EventPredicateBuilder builder = definition == null
            ? EventPredicateBuilder.ForType(Type!.Value)
            : EventPredicateBuilder.ForDefinition(definition);
        var filter = new PowerShellEventPredicateBuilder(builder, Type, definition);
        EventPredicate? predicate = PowerShellEventPredicateAdapter.Resolve(
            Where,
            nameof(Where),
            builder);
        if (predicate != null) {
            filter.Use(predicate);
        }
        if (Explain.IsPresent) {
            if (predicate == null) {
                throw new PSArgumentException("Explain requires Where so there is a typed predicate to plan.");
            }
            WriteObject(filter.Explain());
            return;
        }
        WriteObject(filter);
    }

    private EventDefinition ResolveDefinition() {
        object? value = PowerShellEventInput.Unwrap(Definition);
        return value switch {
            EventDefinition typed => typed,
            string path => EventDefinition.Load(path),
            _ => throw new PSArgumentException(
                "Definition must be an EventDefinition instance or a JSON file path.",
                nameof(Definition))
        };
    }
}
