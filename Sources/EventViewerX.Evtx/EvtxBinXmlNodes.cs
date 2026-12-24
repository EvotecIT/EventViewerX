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
    private EvtxBinXmlNode(EvtxBinXmlNodeKind kind, string? markup, int slot, EvtxBinXmlElement? element) {
        Kind = kind;
        Markup = markup;
        Slot = slot;
        Element = element;
    }

    internal EvtxBinXmlNodeKind Kind { get; }
    internal string? Markup { get; }
    internal int Slot { get; }
    internal EvtxBinXmlElement? Element { get; }

    internal static EvtxBinXmlNode FromMarkup(string markup) => new(EvtxBinXmlNodeKind.Markup, markup, 0, null);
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
}

internal sealed class EvtxBinXmlElement {
    internal const int NoDependency = 0xFFFF;

    internal EvtxBinXmlElement(string name, int dependency) {
        Name = name;
        Dependency = dependency;
    }

    internal string Name { get; }
    /// <summary>Substitution slot that removes the element when its value is null.</summary>
    internal int Dependency { get; }
    internal List<EvtxBinXmlAttribute> Attributes { get; } = new(1);
    internal List<EvtxBinXmlNode> Content { get; } = new(1);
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
}

/// <summary>Bytes that do not follow the documented encoding. The record is skipped and reported.</summary>
internal sealed class EvtxDamagedDataException : FormatException {
    internal EvtxDamagedDataException(string message) : base(message) {
    }
}
