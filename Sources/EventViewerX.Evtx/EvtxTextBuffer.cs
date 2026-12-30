namespace EventViewerX.Evtx;

/// <summary>A reusable character buffer that writes escaped text and numbers without creating strings.</summary>
internal sealed class EvtxTextBuffer {
    // Characters below '?' that need no escaping, one bit each. Everything from space to '>' except & < >.
    private const ulong PlainText = 0x2FFF_FFBF_0000_0000;
    private const ulong PlainAttribute = PlainText & ~(1UL << '"');
    private const string LowerHexDigits = "0123456789abcdef";
    private char[] _characters = new char[4096];

    internal int Length { get; private set; }

    /// <summary>
    /// Gets whether the text needs the strict XML parser: it has a character that XML cannot represent,
    /// or markup that <see cref="EvtxEventProjector"/> does not decode.
    /// </summary>
    internal bool IsUnusual { get; private set; }

    /// <summary>Gets the buffer itself. Only the first <see cref="Length"/> characters are valid.</summary>
    internal char[] Characters => _characters;

    internal void Clear() {
        Length = 0;
        IsUnusual = false;
    }

    internal void MarkUnusual() => IsUnusual = true;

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

    internal void Append(string value, char end) {
        Reserve(value.Length + 1);
        value.CopyTo(0, _characters, Length, value.Length);
        Length += value.Length;
        _characters[Length++] = end;
    }

    internal EvtxTextBuffer Append(long value) {
        if (value >= 0) {
            return AppendUnsigned((ulong)value);
        }
        // Negating the unsigned form also covers long.MinValue.
        return Append('-').AppendUnsigned(unchecked(0UL - (ulong)value));
    }

    internal EvtxTextBuffer AppendUnsigned(ulong value) {
        int digits = 1;
        for (ulong rest = value; rest >= 10; rest /= 10) {
            digits++;
        }
        return AppendDigits(value, digits);
    }

    /// <summary>Appends a decimal number with leading zeros. The width must fit every digit.</summary>
    internal EvtxTextBuffer AppendDigits(ulong value, int width) {
        Reserve(width);
        for (int index = Length + width - 1; index >= Length; index--) {
            ulong rest = value / 10;
            _characters[index] = (char)('0' + (int)(value - rest * 10));
            value = rest;
        }
        Length += width;
        return this;
    }

    internal EvtxTextBuffer AppendLowerHex(ulong value) {
        int digits = 1;
        for (ulong rest = value >> 4; rest != 0; rest >>= 4) {
            digits++;
        }
        Reserve(digits);
        for (int index = Length + digits - 1; index >= Length; index--) {
            _characters[index] = LowerHexDigits[(int)(value & 0x0F)];
            value >>= 4;
        }
        Length += digits;
        return this;
    }

    internal EvtxTextBuffer AppendLowerHex(byte value) =>
        Append(LowerHexDigits[value >> 4]).Append(LowerHexDigits[value & 0x0F]);

    /// <summary>Appends UTF-16 text as XML character data.</summary>
    internal void AppendEscaped(byte[] data, int offset, int end, bool isAttribute) {
        Reserve((end - offset) / 2);
        ulong plain = isAttribute ? PlainAttribute : PlainText;
        char[] characters = _characters;
        int length = Length;
        for (int index = offset; index < end; index += 2) {
            char character = (char)(data[index] | data[index + 1] << 8);
            if (character > '>' ? character < '\uD800' : (plain >> character & 1) != 0) {
                characters[length++] = character;
                continue;
            }
            Length = length;
            if (char.IsHighSurrogate(character) && index + 3 < end) {
                char next = (char)(data[index + 2] | data[index + 3] << 8);
                if (char.IsLowSurrogate(next)) {
                    Append(character).Append(next);
                    index += 2;
                } else {
                    AppendEscaped(character, isAttribute);
                }
            } else {
                AppendEscaped(character, isAttribute);
            }
            Reserve((end - index) / 2);
            characters = _characters;
            length = Length;
        }
        Length = length;
    }

    /// <summary>
    /// Appends one character of text. Windows drops or replaces the ones that XML 1.0 cannot represent. Here they become
    /// U+FFFD, and the reader reports the event.
    /// </summary>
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
                if (character < ' ' ? character is not ('\t' or '\n') : char.IsSurrogate(character) || character > '\uFFFD') {
                    IsUnusual = true;
                    character = '\uFFFD';
                }
                Append(character);
                break;
        }
    }

    public override string ToString() => new(_characters, 0, Length);

    /// <summary>Adds the text as UTF-8 to a buffer and returns the number of bytes.</summary>
    internal int CopyUtf8To(ref byte[] buffer, int offset) {
        // Most events contain only ASCII, so the exact size is worth asking for only when the usual one is too small.
        if (buffer.Length - offset < Length * 3L) {
            int required = checked(offset + System.Text.Encoding.UTF8.GetByteCount(_characters, 0, Length));
            if (buffer.Length < required) {
                Array.Resize(ref buffer, (int)Math.Min(int.MaxValue - 64, Math.Max(required, buffer.Length * 2L)));
            }
        }
        return System.Text.Encoding.UTF8.GetBytes(_characters, 0, Length, buffer, offset);
    }

    private void Reserve(int count) {
        if (_characters.Length - Length < count) {
            Array.Resize(ref _characters, Math.Max(_characters.Length * 2, Length + count));
        }
    }
}
