using System.Globalization;

namespace EventViewerX.Evtx;

/// <summary>A reusable character buffer. It copies UTF-16 runs in bulk, which a StringBuilder cannot do on every target.</summary>
internal sealed class EvtxTextBuffer {
    private char[] _characters = new char[4096];

    internal int Length { get; private set; }

    internal void Clear() => Length = 0;

    internal EvtxTextBuffer Append(char value) {
        Reserve(1);
        _characters[Length++] = value;
        return this;
    }

    internal EvtxTextBuffer Append(string value) {
        Reserve(value.Length);
        value.CopyTo(0, _characters, Length, value.Length);
        Length += value.Length;
        return this;
    }

    internal EvtxTextBuffer Append(long value) {
        if (value is >= 0 and < 10) {
            return Append((char)('0' + value));
        }
        return Append(value.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Appends UTF-16 text as XML character data.</summary>
    internal void AppendEscaped(byte[] data, int offset, int end, bool isAttribute) {
        Reserve((end - offset) / 2);
        for (int index = offset; index < end; index += 2) {
            char character = (char)(data[index] | data[index + 1] << 8);
            if (character > '>') {
                _characters[Length++] = character;
            } else {
                AppendEscaped(character, isAttribute);
                Reserve((end - index) / 2);
            }
        }
    }

    // Characters that XML 1.0 cannot represent stay as they are, so that the strict document
    // parser rejects the record instead of returning altered text.
    internal void AppendEscaped(char character, bool isAttribute) {
        switch (character) {
            case '&':
                Append("&amp;");
                break;
            case '<':
                Append("&lt;");
                break;
            case '>':
                Append("&gt;");
                break;
            case '"' when isAttribute:
                Append("&quot;");
                break;
            case '\t' when isAttribute:
                Append("&#x9;");
                break;
            case '\n' when isAttribute:
                Append("&#xA;");
                break;
            case '\r':
                Append("&#xD;");
                break;
            default:
                Append(character);
                break;
        }
    }

    public override string ToString() => new(_characters, 0, Length);

    private void Reserve(int count) {
        if (_characters.Length - Length < count) {
            Array.Resize(ref _characters, Math.Max(_characters.Length * 2, Length + count));
        }
    }
}
