namespace EventViewerX.Evtx;

/// <summary>Renders EVTX records as event XML by applying substitutions to parsed BinXML.</summary>
internal sealed class EvtxBinXmlRenderer {
    private const int MaximumXmlCharacters = 4 * 1024 * 1024;
    // A template can refer to one value many times. Bound the bytes read, not only the text produced.
    private const int MaximumValueBytes = 4 * MaximumXmlCharacters;
    // Records can share one large template, so a small chunk can still describe a lot of text.
    private const int MaximumChunkCharacters = 8 * MaximumXmlCharacters;
    private readonly EvtxBinXmlParser _parser = new();
    private readonly EvtxTextBuffer _output = new();
    private readonly EvtxEventProjector _projector;
    private readonly EvtxRenderPlanBuilder _plans = new();
    private List<EvtxBinXmlTemplateInstance> _fragments = new();
    private int _valueBytes;
    private long _chunkIndex = -1;
    private long _chunkCharacters;

    internal EvtxBinXmlRenderer() => _projector = new EvtxEventProjector(_output);

    /// <summary>Gets the fields of the last rendered record.</summary>
    internal EvtxEventProjector Projector => _projector;

    /// <summary>Gets the number of characters in the last rendered record.</summary>
    internal int RenderedLength => _output.Length;

    /// <summary>Gets the XML of the last rendered record.</summary>
    internal string GetXml() => _output.ToString();

    internal int CopyUtf8To(ref byte[] buffer, int offset) => _output.CopyUtf8To(ref buffer, offset);

    /// <summary>Parses a record so that a filter can check it before rendering.</summary>
    internal void Load(in EvtxRecord record) {
        if (_chunkIndex != record.ChunkIndex) {
            _chunkIndex = record.ChunkIndex;
            _chunkCharacters = 0;
        }
        _parser.BeginRecord(record);
        _fragments = _parser.ReadFragments(record.PayloadStart, record.PayloadEnd);
        if (_fragments.Count != 1) {
            throw new EvtxDamagedDataException("The record does not contain exactly one event.");
        }
    }

    /// <summary>
    /// Writes only the System values with these names, so that a filter can reject the event early.
    /// Returns false for an unusual shape, which needs the complete event.
    /// </summary>
    internal bool TryRenderSystem(string[] names) {
        EvtxBinXmlTemplateInstance record = _fragments[0];
        _output.Clear();
        _projector.Clear();
        _valueBytes = 0;
        EvtxBinXmlElement? system = FindChild(record.Root, "System", record.Values);
        if (system == null || system.Name != "System" || system.HasAttributeSubstitution ||
            system.HasContentSubstitution || IsOmitted(system, record.Values)) {
            return false;
        }
        // The complete event counts these tokens again.
        int tokens = _parser.TokensWithoutDefinitions;
        int root = _projector.BeginElement(record.Root.Name);
        int parent = _projector.BeginElement(system.Name);
        foreach (EvtxBinXmlAttribute attribute in system.Attributes) {
            if (attribute.FixedValue == null) {
                return false;
            }
            _projector.AddAttribute(attribute.Name, attribute.FixedValue);
        }
        foreach (EvtxBinXmlNode node in system.Content) {
            if (node.Element is { } element && (Contains(names, element.Name) || element.IsUnusual)) {
                RenderElement(element, record.Values, 2);
            }
        }
        _projector.EndElement(parent);
        _projector.EndElement(root);
        _parser.TokensWithoutDefinitions = tokens;
        return _projector.IsReadable;
    }

    // Filters name a few values, and every record compares them.
    private static bool Contains(string[] names, string name) {
        foreach (string item in names) {
            if (item == name) {
                return true;
            }
        }
        return false;
    }

    /// <summary>Writes the event XML into the reusable buffer and records where its elements are.</summary>
    internal void Render() {
        _output.Clear();
        _projector.Clear();
        _valueBytes = 0;
        // The event itself always stays, even if an optional slot next to System is null.
        EvtxBinXmlTemplateInstance record = _fragments[0];
        if (!_projector.ReadsOnlySystem || !TryRenderPlan(record)) {
            RenderElement(record.Root, record.Values, 0, -1, default);
        }
        _chunkCharacters += _output.Length;
        if (_chunkCharacters > MaximumChunkCharacters) {
            throw new InvalidDataException("The rendered records of one EVTX chunk exceed their character bound.");
        }
    }

    private void RenderFragment(in EvtxBinXmlTemplateInstance fragment, int depth) =>
        RenderElement(fragment.Root, fragment.Values, depth);

    /// <summary>
    /// Writes the event from the plan of its template. Returns false, with nothing written, when a value needs the
    /// general way. That includes damaged ones, so that they are always reported in the same way.
    /// </summary>
    private bool TryRenderPlan(in EvtxBinXmlTemplateInstance record) {
        if (record.Root.GetPlan(_plans, isEvent: true) is not { } plan) {
            return false;
        }
        int tokens = _parser.TokensWithoutDefinitions;
        _projector.Stop();
        bool isWritten = false;
        try {
            isWritten = TryRun(plan, record.Values, 0) && _projector.HasEventId;
        } catch (Exception exception) when (exception is EvtxDamagedDataException or InvalidDataException) {
            // The general way finds the same problem again.
        }
        if (!isWritten) {
            _output.Clear();
            _projector.Clear();
            _parser.TokensWithoutDefinitions = tokens;
            _valueBytes = 0;
        }
        return isWritten;
    }

    private bool TryRun(EvtxRenderPlan plan, EvtxBinXmlValue[] values, int depth) {
        if (depth + plan.Depth >= EvtxBinXmlParser.MaximumDepth) {
            return false;
        }
        _parser.CountTokens(plan.Tokens);
        EvtxRenderStep[] steps = plan.Steps;
        int eventIdStart = -1;
        for (int index = 0; index < steps.Length; index++) {
            ref readonly EvtxRenderStep step = ref steps[index];
            switch (step.Kind) {
                case EvtxRenderStepKind.Text:
                    _output.Append(step.Text!);
                    break;
                case EvtxRenderStepKind.ContentValue:
                case EvtxRenderStepKind.AttributeValue:
                    EvtxBinXmlValue value = GetValue(values, step.Slot);
                    if (value.Type >= EvtxValueType.BinXml) {
                        if (step.Kind != EvtxRenderStepKind.ContentValue || value.Type != EvtxValueType.BinXml ||
                            eventIdStart >= 0) {
                            return false;
                        }
                        CountValueBytes(value.Length);
                        if (!TryRunFragments(value, depth + step.Depth + 1)) {
                            return false;
                        }
                        break;
                    }
                    CountValueBytes(value.Length);
                    EvtxValueFormatter.Append(_output, _parser.Chunk, value.Offset, value.Length, value.Type,
                        step.Kind == EvtxRenderStepKind.AttributeValue);
                    CheckOutputLength();
                    break;
                case EvtxRenderStepKind.SkipIfNull:
                    if (GetValue(values, step.Slot).IsNull) {
                        _parser.CountTokens(-step.SkippedTokens);
                        index = step.Target - 1;
                    }
                    break;
                case EvtxRenderStepKind.SkipIfDependencyNull:
                    if (step.Slot < values.Length && values[step.Slot].IsNull) {
                        _parser.CountTokens(-step.SkippedTokens);
                        index = step.Target - 1;
                    }
                    break;
                case EvtxRenderStepKind.BeginEventId:
                    eventIdStart = _output.Length;
                    break;
                case EvtxRenderStepKind.EndEventId:
                    _projector.SetEventId(eventIdStart, _output.Length - eventIdStart);
                    eventIdStart = -1;
                    break;
            }
        }
        CheckOutputLength();
        return true;
    }

    private bool TryRunFragments(in EvtxBinXmlValue nested, int depth) {
        foreach (EvtxBinXmlTemplateInstance fragment in
                 _parser.ReadFragments(nested.Offset, nested.Offset + nested.Length)) {
            if (fragment.Root.GetPlan(_plans, isEvent: false) is not { } plan) {
                RenderFragment(fragment, depth);
            } else if (!TryRun(plan, fragment.Values, depth)) {
                return false;
            }
        }
        return true;
    }

    private void RenderElement(EvtxBinXmlElement element, EvtxBinXmlValue[] values, int depth) {
        if (element.OnlySlot >= 0) {
            bool isOmitted = element.Dependency < values.Length && values[element.Dependency].IsNull;
            if (!isOmitted) {
                EvtxBinXmlValue value = GetValue(values, element.OnlySlot);
                isOmitted = element.IsOnlySlotOptional && value.IsNull;
                if (!isOmitted && value.Type < EvtxValueType.BinXml) {
                    RenderValueElement(element, value, depth);
                    return;
                }
            }
            if (isOmitted) {
                _parser.CountTokens(2);
                return;
            }
        } else if (IsOmitted(element, values)) {
            _parser.CountTokens(1 + element.Nodes.Length);
            return;
        }
        int arraySlot = element.HasContentSubstitution || element.HasAttributeSubstitution
            ? FindArraySlot(element, values)
            : -1;
        if (arraySlot < 0) {
            RenderElement(element, values, depth, -1, default);
            return;
        }

        // [MS-EVEN6] 3.1.4.7.5: an array repeats the element that contains it.
        EvtxBinXmlValue array = values[arraySlot];
        byte itemType = (byte)(array.Type & ~EvtxValueType.ArrayFlag);
        int offset = array.Offset;
        int end = array.Offset + array.Length;
        do {
            int size = 0;
            int length = 0;
            if (offset < end) {
                size = EvtxValueFormatter.GetArrayItemLength(_parser.Chunk, offset, end - offset, itemType, out length);
            }
            RenderElement(element, values, depth, arraySlot,
                new EvtxBinXmlValue(size == 0 ? EvtxValueType.Null : itemType, offset, length));
            offset += size;
        } while (offset < end);
    }

    /// <summary>Writes an element with a fixed start tag and one plain value, which is what most events consist of.</summary>
    private void RenderValueElement(EvtxBinXmlElement element, in EvtxBinXmlValue value, int depth) {
        _parser.CountToken(depth);
        _parser.CountTokens(element.FixedStartTokens + 1);
        if (element.IsUnusual) {
            _output.MarkUnusual();
        }
        if (_projector.IsStopped) {
            _output.Append(element.FixedStart!, '>');
            CountValueBytes(value.Length);
            EvtxValueFormatter.Append(_output, _parser.Chunk, value.Offset, value.Length, value.Type, isAttribute: false);
            _output.Append(element.FixedEnd!);
            CheckOutputLength();
            return;
        }
        int parent = _projector.BeginElement(element.Name);
        _projector.SetValueType(value.Type);
        foreach (EvtxBinXmlAttribute attribute in element.Attributes) {
            _projector.AddAttribute(attribute.Name, attribute.FixedValue!);
        }
        _output.Append(element.FixedStart!, '>');
        _projector.BeginContent();
        CountValueBytes(value.Length);
        EvtxValueFormatter.Append(_output, _parser.Chunk, value.Offset, value.Length, value.Type, isAttribute: false);
        _projector.EndContent();
        _output.Append(element.FixedEnd!);
        _projector.EndElement(parent);
        CheckOutputLength();
    }

    private void RenderElement(
        EvtxBinXmlElement element,
        EvtxBinXmlValue[] values,
        int depth,
        int arraySlot,
        EvtxBinXmlValue arrayItem) {

        _parser.CountToken(depth);
        if (element.IsUnusual) {
            _output.MarkUnusual();
        }
        int parent = _projector.BeginElement(element.Name);
        if (element.FixedStart != null) {
            _parser.CountTokens(element.FixedStartTokens);
            _output.Append(element.FixedStart);
            foreach (EvtxBinXmlAttribute attribute in element.Attributes) {
                _projector.AddAttribute(attribute.Name, attribute.FixedValue!);
            }
            CheckOutputLength();
        } else {
            RenderStart(element, values, arraySlot, arrayItem);
        }
        if (element.Nodes.Length == 0) {
            _output.Append(" />");
            _projector.EndElement(parent);
            return;
        }
        _output.Append('>');
        _projector.BeginContent();
        EvtxBinXmlNode[] nodes = element.Nodes;
        if (nodes.Length == 1 && nodes[0].IsSubstitution) {
            _projector.SetValueType(nodes[0].Slot == arraySlot ? arrayItem.Type : GetValue(values, nodes[0].Slot).Type);
        }
        for (int index = 0; index < nodes.Length; index++) {
            ref readonly EvtxBinXmlNode node = ref nodes[index];
            _parser.CountToken(depth);
            if (node.Kind == EvtxBinXmlNodeKind.Element) {
                RenderElement(node.Element!, values, depth + 1);
            } else if (node.Kind != EvtxBinXmlNodeKind.Markup && node.Slot != arraySlot &&
                       GetValue(values, node.Slot).Type == EvtxValueType.BinXml) {
                EvtxBinXmlValue nested = values[node.Slot];
                CountValueBytes(nested.Length);
                foreach (EvtxBinXmlTemplateInstance fragment in
                         _parser.ReadFragments(nested.Offset, nested.Offset + nested.Length)) {
                    RenderFragment(fragment, depth + 1);
                }
            } else {
                RenderText(node, values, arraySlot, arrayItem, isAttribute: false);
            }
        }
        _projector.EndContent();
        _output.Append("</").Append(element.Name).Append('>');
        _projector.EndElement(parent);
        CheckOutputLength();
    }

    private void RenderStart(
        EvtxBinXmlElement element,
        EvtxBinXmlValue[] values,
        int arraySlot,
        in EvtxBinXmlValue arrayItem) {

        _output.Append('<').Append(element.Name);
        CheckOutputLength();
        foreach (EvtxBinXmlAttribute attribute in element.Attributes) {
            _parser.CountTokens(1 + attribute.Value.Count);
            if (HasNullOptionalValue(attribute.Value, values)) {
                continue;
            }
            _output.Append(' ').Append(attribute.Name).Append("=\"");
            int start = _output.Length;
            foreach (EvtxBinXmlNode node in attribute.Value) {
                RenderText(node, values, arraySlot, arrayItem, isAttribute: true);
            }
            byte type = attribute.Value.Count != 1 || !attribute.Value[0].IsSubstitution ? EvtxValueType.String
                : attribute.Value[0].Slot == arraySlot ? arrayItem.Type : GetValue(values, attribute.Value[0].Slot).Type;
            _projector.AddAttribute(attribute.Name, start, type);
            _output.Append('"');
            CheckOutputLength();
        }
    }

    private void RenderText(
        in EvtxBinXmlNode node,
        EvtxBinXmlValue[] values,
        int arraySlot,
        in EvtxBinXmlValue arrayItem,
        bool isAttribute) {

        if (node.Kind == EvtxBinXmlNodeKind.Markup) {
            if (node.IsUnusual) {
                _output.MarkUnusual();
            }
            _output.Append(node.Markup!);
        } else {
            EvtxBinXmlValue value = node.Slot == arraySlot ? arrayItem : GetValue(values, node.Slot);
            CountValueBytes(value.Length);
            EvtxValueFormatter.Append(
                _output, _parser.Chunk, value.Offset, value.Length, value.Type, isAttribute);
        }
        CheckOutputLength();
    }

    private void CountValueBytes(int count) {
        _valueBytes += count;
        if (_valueBytes > MaximumValueBytes) {
            throw new InvalidDataException("The EVTX record repeats its values beyond the size bound.");
        }
    }

    private void CheckOutputLength() {
        if (_output.Length > MaximumXmlCharacters) {
            throw new InvalidDataException("Rendered EVTX XML exceeds its character bound.");
        }
    }

    // [MS-EVEN6] 3.1.4.7.2: a null optional substitution removes its enclosing element or attribute.
    private static bool IsOmitted(EvtxBinXmlElement element, EvtxBinXmlValue[] values) =>
        (element.Dependency < values.Length && values[element.Dependency].IsNull) ||
        (element.HasContentSubstitution && HasNullOptionalValue(element.Content, values));

    private static bool HasNullOptionalValue(List<EvtxBinXmlNode> nodes, EvtxBinXmlValue[] values) {
        foreach (EvtxBinXmlNode node in nodes) {
            if (node.Kind == EvtxBinXmlNodeKind.OptionalSubstitution && GetValue(values, node.Slot).IsNull) {
                return true;
            }
        }
        return false;
    }

    private static int FindArraySlot(EvtxBinXmlElement element, EvtxBinXmlValue[] values) {
        foreach (EvtxBinXmlNode node in element.Content) {
            if (IsArray(node, values)) {
                return node.Slot;
            }
        }
        foreach (EvtxBinXmlAttribute attribute in element.Attributes) {
            foreach (EvtxBinXmlNode node in attribute.Value) {
                if (IsArray(node, values)) {
                    return node.Slot;
                }
            }
        }
        return -1;
    }

    private static bool IsArray(in EvtxBinXmlNode node, EvtxBinXmlValue[] values) =>
        node.IsSubstitution &&
        (GetValue(values, node.Slot).Type & EvtxValueType.ArrayFlag) != 0;

    private static EvtxBinXmlValue GetValue(EvtxBinXmlValue[] values, int slot) =>
        slot < values.Length
            ? values[slot]
            : throw new EvtxDamagedDataException("A substitution refers to a missing value.");

    /// <summary>
    /// Finds the only child with this name. Repeated names give null, because a filter can match any of them.
    /// A nested value can add another child with the same name, so its root elements count as well.
    /// </summary>
    private EvtxBinXmlElement? FindChild(EvtxBinXmlElement parent, string name, EvtxBinXmlValue[] values) {
        EvtxBinXmlElement? match = null;
        foreach (EvtxBinXmlNode node in parent.Content) {
            if (node.Element != null && HasLocalName(node.Element, name)) {
                if (match != null) {
                    return null;
                }
                match = node.Element;
            } else if (node.IsSubstitution &&
                       GetValue(values, node.Slot) is { Type: EvtxValueType.BinXml } nested &&
                       ContainsRoot(nested, name)) {
                return null;
            }
        }
        return match;
    }

    /// <summary>Filters ignore a prefix, so an element such as x:EventID has the name EventID here too.</summary>
    private static bool HasLocalName(EvtxBinXmlElement element, string name) =>
        element.Name == name ||
        (element.Name.EndsWith(name, StringComparison.Ordinal) && element.Name[element.Name.Length - name.Length - 1] == ':');

    private bool ContainsRoot(in EvtxBinXmlValue nested, string name) {
        CountValueBytes(nested.Length);
        foreach (EvtxBinXmlTemplateInstance fragment in _parser.PeekFragments(nested.Offset, nested.Offset + nested.Length)) {
            if (HasLocalName(fragment.Root, name)) {
                return true;
            }
        }
        return false;
    }
}
