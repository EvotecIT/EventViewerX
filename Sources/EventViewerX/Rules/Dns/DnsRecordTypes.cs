using System.Globalization;

namespace EventViewerX.Rules.Dns;

/// <summary>The DNS server writes record types as numbers and their data as hexadecimal bytes.</summary>
internal static class DnsRecordTypes {
    internal static string Name(string value) => value switch {
        "1" => "A", "2" => "NS", "5" => "CNAME", "6" => "SOA", "12" => "PTR", "15" => "MX", "16" => "TXT", "28" => "AAAA",
        "33" => "SRV", "35" => "NAPTR", "39" => "DNAME", "43" => "DS", "46" => "RRSIG", "47" => "NSEC", "48" => "DNSKEY",
        "50" => "NSEC3", "52" => "TLSA", "257" => "CAA", _ => value
    };

    /// <summary>Reads addresses and single names. Everything else stays as Windows writes it.</summary>
    internal static string Data(string type, string value) {
        byte[]? bytes = Bytes(value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? value.Substring(2) : value);
        return bytes == null ? value : Name(type) switch {
            "A" when bytes.Length == 4 => new IPAddress(bytes).ToString(),
            "AAAA" when bytes.Length == 16 => new IPAddress(bytes).ToString(),
            "NS" or "CNAME" or "PTR" or "DNAME" => HostName(bytes) ?? value,
            _ => value
        };
    }

    // Two counters, for the bytes and the labels, come before the labels. Each label starts with its length and a zero ends the name.
    private static string? HostName(byte[] bytes) {
        if (bytes.Length < 3) { return null; }
        var labels = new List<string>();
        int position = 2;
        while (position < bytes.Length && bytes[position] != 0) {
            int length = bytes[position++];
            if (position + length > bytes.Length) { return null; }
            labels.Add(Encoding.UTF8.GetString(bytes, position, length));
            position += length;
        }
        return position == bytes.Length - 1 && labels.Count == bytes[1] ? string.Join(".", labels) : null;
    }

    private static byte[]? Bytes(string text) {
        if (text.Length == 0 || text.Length % 2 != 0) { return null; }
        var bytes = new byte[text.Length / 2];
        for (int index = 0; index < bytes.Length; index++) {
            if (!byte.TryParse(text.Substring(index * 2, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out bytes[index])) { return null; }
        }
        return bytes;
    }
}
