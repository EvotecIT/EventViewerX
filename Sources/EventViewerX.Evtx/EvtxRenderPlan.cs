namespace EventViewerX.Evtx;

internal enum EvtxRenderStepKind {
    Text,
    ContentValue,
    AttributeValue,
    /// <summary>Continues at <see cref="EvtxRenderStep.Target"/> when an optional value is null.</summary>
    SkipIfNull,
    /// <summary>Does the same for the value that an element depends on, which an instance may leave out.</summary>
    SkipIfDependencyNull,
    BeginEventId,
    EndEventId
}

/// <summary>One step of a plan. Which members it uses depends on the kind.</summary>
internal struct EvtxRenderStep {
    internal EvtxRenderStepKind Kind;
    internal string? Text;
    internal int Slot;
    /// <summary>The depth of a value below the element that the plan writes.</summary>
    internal int Depth;
    internal int Target;
    /// <summary>The tokens that a skipped part does not count.</summary>
    internal int SkippedTokens;
}

/// <summary>
/// A template element as a flat list of steps, for writing XML without locating any field but the event ID. Text that
/// is the same in every record is joined, so most of an event is copied in few pieces.
/// <see cref="EvtxBinXmlRenderer"/> writes the same text from the element itself, and does so when there is no plan.
/// </summary>
internal sealed class EvtxRenderPlan {
    internal EvtxRenderPlan(EvtxRenderStep[] steps, int tokens, int depth) {
        Steps = steps;
        Tokens = tokens;
        Depth = depth;
    }

    internal EvtxRenderStep[] Steps { get; }
    /// <summary>Gets the tokens of the element when nothing is skipped.</summary>
    internal int Tokens { get; }
    /// <summary>Gets how many elements the deepest one is below the first.</summary>
    internal int Depth { get; }
}

/// <summary>
/// Creates plans. Every chunk repeats the templates it uses, so one builder for the whole file can share their text.
/// </summary>
internal sealed class EvtxRenderPlanBuilder {
    // Names are stored once per chunk, so many elements could otherwise repeat a very long one.
    private const int MaximumTextLength = 32 * 1024;
    private const int PoolSize = 1024;
    private const int MaximumPooledLength = 1024;
    private readonly List<EvtxRenderStep> _steps = new();
    private readonly string?[] _pool = new string?[PoolSize];
    private char[] _text = new char[1024];
    private int _pending;
    private int _textLength;
    private int _tokens;
    private int _depth;

    /// <summary>
    /// Creates the plan, or returns null for an element that needs the general way. The first element of a record is
    /// written even if its values are null, and needs an event ID directly inside a System element that comes first.
    /// </summary>
    internal EvtxRenderPlan? TryCreate(EvtxBinXmlElement element, bool isEvent) {
        EvtxBinXmlElement? eventId = null;
        if (isEvent) {
            if (element.Name == "System" || element.Nodes.Length == 0 || element.Nodes[0].Element is not { Name: "System" } system) {
                return null;
            }
            // A value inserted before the event ID can contain another one, which then counts.
            eventId = Array.Find(system.Nodes, static node => node.IsSubstitution || node.Element is { Name: "EventID" }).Element;
            if (eventId is not { Nodes: { Length: 1 } nodes } || nodes[0].Element != null) {
                return null;
            }
        }
        _steps.Clear();
        _pending = _textLength = _tokens = _depth = 0;
        if (!TryAdd(element, eventId, depth: 0, canBeOmitted: !isEvent)) {
            return null;
        }
        EndText();
        return new EvtxRenderPlan(_steps.ToArray(), _tokens, _depth);
    }

    private bool TryAdd(EvtxBinXmlElement element, EvtxBinXmlElement? eventId, int depth, bool canBeOmitted) {
        if (element.IsUnusual) {
            return false;
        }
        _depth = Math.Max(_depth, depth);
        int tokens = _tokens;
        int firstSkip = _steps.Count;
        int skips = 0;
        if (canBeOmitted) {
            if (element.Dependency != EvtxBinXmlElement.NoDependency) {
                AddSkip(EvtxRenderStepKind.SkipIfDependencyNull, element.Dependency, ref firstSkip, ref skips);
            }
            foreach (EvtxBinXmlNode node in element.Nodes) {
                if (node.Kind == EvtxBinXmlNodeKind.OptionalSubstitution) {
                    AddSkip(EvtxRenderStepKind.SkipIfNull, node.Slot, ref firstSkip, ref skips);
                }
            }
        }
        AddText("<");
        AddText(element.Name);
        _tokens += 1 + element.Nodes.Length;
        foreach (EvtxBinXmlAttribute attribute in element.Attributes) {
            if (!TryAdd(attribute, depth)) {
                return false;
            }
        }
        if (element.Nodes.Length == 0) {
            AddText(" />");
        } else {
            AddText(">");
            if (ReferenceEquals(element, eventId)) {
                AddStep(new EvtxRenderStep { Kind = EvtxRenderStepKind.BeginEventId });
            }
            foreach (EvtxBinXmlNode node in element.Nodes) {
                if (node.Element != null
                        ? !TryAdd(node.Element, eventId, depth + 1, canBeOmitted: true)
                        : !TryAdd(node, EvtxRenderStepKind.ContentValue, depth)) {
                    return false;
                }
            }
            if (ReferenceEquals(element, eventId)) {
                AddStep(new EvtxRenderStep { Kind = EvtxRenderStepKind.EndEventId });
            }
            AddText("</");
            AddText(element.Name);
            AddText(">");
        }
        // An omitted element counts itself and its content, but not what is inside that.
        EndSkips(firstSkip, skips, _tokens - tokens - 1 - element.Nodes.Length);
        return _textLength <= MaximumTextLength;
    }

    private bool TryAdd(EvtxBinXmlAttribute attribute, int depth) {
        // Omitting the attribute would also skip its other values. One of them can be an array, which repeats the element.
        if (attribute.Value.Count > 1 &&
            attribute.Value.Exists(static node => node.Kind == EvtxBinXmlNodeKind.OptionalSubstitution)) {
            return false;
        }
        _tokens += 1 + attribute.Value.Count;
        int firstSkip = _steps.Count;
        int skips = 0;
        foreach (EvtxBinXmlNode node in attribute.Value) {
            if (node.Kind == EvtxBinXmlNodeKind.OptionalSubstitution) {
                AddSkip(EvtxRenderStepKind.SkipIfNull, node.Slot, ref firstSkip, ref skips);
            }
        }
        AddText(" ");
        AddText(attribute.Name);
        AddText("=\"");
        foreach (EvtxBinXmlNode node in attribute.Value) {
            if (!TryAdd(node, EvtxRenderStepKind.AttributeValue, depth)) {
                return false;
            }
        }
        AddText("\"");
        EndSkips(firstSkip, skips, skippedTokens: 0);
        return true;
    }

    private bool TryAdd(in EvtxBinXmlNode node, EvtxRenderStepKind kind, int depth) {
        if (node.IsUnusual) {
            return false;
        }
        if (node.IsSubstitution) {
            AddStep(new EvtxRenderStep { Kind = kind, Slot = node.Slot, Depth = depth });
        } else {
            AddText(node.Markup!);
        }
        return true;
    }

    private void AddSkip(EvtxRenderStepKind kind, int slot, ref int firstSkip, ref int skips) {
        EndText();
        if (skips++ == 0) {
            firstSkip = _steps.Count;
        }
        _steps.Add(new EvtxRenderStep { Kind = kind, Slot = slot });
    }

    private void EndSkips(int firstSkip, int skips, int skippedTokens) {
        if (skips == 0) {
            return;
        }
        // The text after the skipped part has to start with its own step.
        EndText();
        for (int index = firstSkip; index < firstSkip + skips; index++) {
            EvtxRenderStep step = _steps[index];
            step.Target = _steps.Count;
            step.SkippedTokens = skippedTokens;
            _steps[index] = step;
        }
    }

    private void AddStep(in EvtxRenderStep step) {
        EndText();
        _steps.Add(step);
    }

    private void AddText(string text) {
        _textLength += text.Length;
        if (_textLength > MaximumTextLength) {
            return;
        }
        if (_text.Length - _pending < text.Length) {
            Array.Resize(ref _text, Math.Max(_text.Length * 2, _pending + text.Length));
        }
        text.CopyTo(0, _text, _pending, text.Length);
        _pending += text.Length;
    }

    private void EndText() {
        if (_pending > 0) {
            _steps.Add(new EvtxRenderStep { Kind = EvtxRenderStepKind.Text, Text = GetText() });
            _pending = 0;
        }
    }

    private string GetText() {
        if (_pending > MaximumPooledLength) {
            return new string(_text, 0, _pending);
        }
        uint hash = (uint)_pending;
        for (int index = 0; index < _pending; index++) {
            hash = unchecked(hash * 31 + _text[index]);
        }
        ref string? slot = ref _pool[hash % PoolSize];
        if (slot == null || !EvtxEventProjector.IsSame(slot, _text, 0, _pending)) {
            slot = new string(_text, 0, _pending);
        }
        return slot;
    }
}
