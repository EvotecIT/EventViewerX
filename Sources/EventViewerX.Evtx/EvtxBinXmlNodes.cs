namespace EventViewerX.Evtx;

internal enum EvtxBinXmlNodeKind {
    /// <summary>Static markup that is already escaped.</summary>
    Markup,
    Substitution,
    OptionalSubstitution,
    Element
}

/// <summary>One parsed piece of element content or of an attribute value.</summary>
internal readonly struct EvtxBinXmlNode {
    private EvtxBinXmlNode(
        EvtxBinXmlNodeKind kind, string? markup, int slot, EvtxBinXmlElement? element, bool isUnusual = false) {

        Kind = kind;
        IsUnusual = isUnusual;
        Markup = markup;
        Slot = slot;
        Element = element;
    }

    internal EvtxBinXmlNodeKind Kind { get; }
    internal string? Markup { get; }
    internal int Slot { get; }
    internal EvtxBinXmlElement? Element { get; }
    /// <summary>Whether the markup needs the strict XML parser.</summary>
    internal bool IsUnusual { get; }
    internal bool IsSubstitution => Kind is EvtxBinXmlNodeKind.Substitution or EvtxBinXmlNodeKind.OptionalSubstitution;

    internal static EvtxBinXmlNode FromMarkup(string markup, bool isUnusual = false) =>
        new(EvtxBinXmlNodeKind.Markup, markup, 0, null, isUnusual);
    internal static EvtxBinXmlNode FromElement(EvtxBinXmlElement element) =>
        new(EvtxBinXmlNodeKind.Element, null, 0, element);
    internal static EvtxBinXmlNode FromSubstitution(int slot, bool optional) =>
        new(optional ? EvtxBinXmlNodeKind.OptionalSubstitution : EvtxBinXmlNodeKind.Substitution, null, slot, null);
}

internal sealed class EvtxBinXmlAttribute {
    internal EvtxBinXmlAttribute(string name, List<EvtxBinXmlNode> value) {
        Name = name;
        Value = value;
    }

    internal string Name { get; }
    internal List<EvtxBinXmlNode> Value { get; }
    /// <summary>Gets the decoded value when it is the same in every record.</summary>
    internal string? FixedValue { get; private set; }

    internal void Seal() {
        if (Value.Count == 0) {
            FixedValue = string.Empty;
        } else if (Value.Count == 1 && Value[0] is { Kind: EvtxBinXmlNodeKind.Markup, IsUnusual: false } text) {
            FixedValue = EvtxEventProjector.Decode(text.Markup!);
        }
    }
}

internal sealed class EvtxBinXmlElement {
    internal const int NoDependency = 0xFFFF;
    private const int MaximumFixedStartLength = 1024;
    private const int MaximumComparedAttributes = 32;
    private const int UsesBeforePlan = 2;
    private EvtxRenderPlan? _plan;
    private bool _isEventPlan;
    private int _uses;

    internal EvtxBinXmlElement(string name, int dependency) {
        Name = name;
        Dependency = dependency;
    }

    internal string Name { get; }
    /// <summary>Substitution slot that removes the element when its value is null.</summary>
    internal int Dependency { get; }
    internal List<EvtxBinXmlAttribute> Attributes { get; } = new(1);
    internal List<EvtxBinXmlNode> Content { get; } = new(1);
    internal bool HasContentSubstitution { get; private set; }
    internal bool HasAttributeSubstitution { get; private set; }
    /// <summary>Whether the name or the attributes need the strict XML parser.</summary>
    internal bool IsUnusual { get; private set; }
    /// <summary>Gets the start tag up to its end when it is the same in every record.</summary>
    internal string? FixedStart { get; private set; }
    /// <summary>Gets the end tag when the start tag is fixed.</summary>
    internal string? FixedEnd { get; private set; }
    /// <summary>Gets the substitution slot when a fixed start tag and one value are the whole element, otherwise -1.</summary>
    internal int OnlySlot { get; private set; } = -1;
    /// <summary>Gets whether a null value in <see cref="OnlySlot"/> removes the element.</summary>
    internal bool IsOnlySlotOptional { get; private set; }
    /// <summary>
    /// Gets the content for rendering. Every record walks it, and an array costs less than the list it comes from.
    /// </summary>
    internal EvtxBinXmlNode[] Nodes { get; private set; } = Array.Empty<EvtxBinXmlNode>();
    /// <summary>Gets the tokens that <see cref="FixedStart"/> stands for.</summary>
    internal int FixedStartTokens { get; private set; }

    /// <summary>
    /// Gets the plan for writing this element, or null when the general way has to be used. Creating a plan takes
    /// longer than writing the element once, so the first records do without.
    /// </summary>
    internal EvtxRenderPlan? GetPlan(EvtxRenderPlanBuilder builder, bool isEvent) {
        if (_plan == null && _uses <= UsesBeforePlan && ++_uses > UsesBeforePlan) {
            _isEventPlan = isEvent;
            _plan = builder.TryCreate(this, isEvent);
        }
        return _isEventPlan == isEvent ? _plan : null;
    }

    /// <summary>Records what stays the same in every record that uses this element.</summary>
    internal void Seal() {
        IsUnusual = Name.IndexOf(':') >= 0 || Attributes.Count > MaximumComparedAttributes;
        bool isFixed = true;
        int length = Name.Length + 1;
        for (int index = 0; index < Attributes.Count; index++) {
            EvtxBinXmlAttribute attribute = Attributes[index];
            attribute.Seal();
            isFixed &= attribute.FixedValue != null;
            FixedStartTokens += 1 + attribute.Value.Count;
            length += attribute.Name.Length + 4 + (attribute.Value.Count == 1 ? attribute.Value[0].Markup?.Length ?? 0 : 0);
            HasAttributeSubstitution |= attribute.Value.Exists(static node => node.IsSubstitution);
            IsUnusual = IsUnusual || attribute.Name.IndexOf(':') >= 0 || IsRepeated(index) ||
                // XML reserves two namespace names that no declaration may use.
                (attribute.Name == "xmlns" &&
                 attribute.FixedValue?.StartsWith("http://www.w3.org/", StringComparison.Ordinal) != false);
        }
        Nodes = Content.ToArray();
        HasContentSubstitution = Content.Exists(static node => node.IsSubstitution);
        // Names are stored once per chunk, so many elements could otherwise repeat a very long one.
        if (isFixed && length <= MaximumFixedStartLength) {
            FixedStart = "<" + Name + string.Concat(Attributes.Select(static attribute =>
                $" {attribute.Name}=\"{(attribute.Value.Count == 0 ? string.Empty : attribute.Value[0].Markup)}\""));
            FixedEnd = "</" + Name + ">";
            if (Content.Count == 1 && HasContentSubstitution) {
                OnlySlot = Content[0].Slot;
                IsOnlySlotOptional = Content[0].Kind == EvtxBinXmlNodeKind.OptionalSubstitution;
            }
        }
    }

    private bool IsRepeated(int index) {
        for (int other = 0; other < index; other++) {
            if (Attributes[other].Name == Attributes[index].Name) {
                return true;
            }
        }
        return false;
    }
}

/// <summary>A substitution value located inside the chunk buffer.</summary>
internal readonly struct EvtxBinXmlValue {
    internal EvtxBinXmlValue(byte type, int offset, int length) {
        Type = type;
        Offset = offset;
        Length = length;
    }

    internal byte Type { get; }
    internal int Offset { get; }
    internal int Length { get; }
    internal bool IsNull => Type == EvtxValueType.Null;
}

/// <summary>A template definition together with the values of one instance.</summary>
internal readonly struct EvtxBinXmlTemplateInstance {
    internal EvtxBinXmlTemplateInstance(EvtxBinXmlElement root, EvtxBinXmlValue[] values) {
        Root = root;
        Values = values;
    }

    internal EvtxBinXmlElement Root { get; }
    internal EvtxBinXmlValue[] Values { get; }
}

/// <summary>Value types from [MS-EVEN6] 2.2.12.</summary>
internal static class EvtxValueType {
    internal const byte Null = 0x00;
    internal const byte String = 0x01;
    internal const byte AnsiString = 0x02;
    internal const byte Int8 = 0x03;
    internal const byte UInt8 = 0x04;
    internal const byte Int16 = 0x05;
    internal const byte UInt16 = 0x06;
    internal const byte Int32 = 0x07;
    internal const byte UInt32 = 0x08;
    internal const byte Int64 = 0x09;
    internal const byte UInt64 = 0x0A;
    internal const byte Real32 = 0x0B;
    internal const byte Real64 = 0x0C;
    internal const byte Bool = 0x0D;
    internal const byte Binary = 0x0E;
    internal const byte Guid = 0x0F;
    internal const byte SizeT = 0x10;
    internal const byte FileTime = 0x11;
    internal const byte SystemTime = 0x12;
    internal const byte Sid = 0x13;
    internal const byte HexInt32 = 0x14;
    internal const byte HexInt64 = 0x15;
    internal const byte BinXml = 0x21;
    internal const byte ArrayFlag = 0x80;

    internal static bool IsWholeNumber(byte type) => type is >= Int8 and <= UInt64 or SizeT or HexInt32 or HexInt64;
}

/// <summary>Bytes that do not follow the documented encoding. The record is skipped and reported.</summary>
internal sealed class EvtxDamagedDataException : FormatException {
    internal EvtxDamagedDataException(string message) : base(message) {
    }
}
