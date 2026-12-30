using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace EventViewerX;

/// <summary>A file with the message texts of providers from one or more computers.</summary>
public sealed class EventMessageFile {
    private const int CurrentFormat = 1;
    // The texts of all providers of a computer take about a tenth of it.
    private const long MaximumSize = 256L * 1024 * 1024;

    /// <summary>Extension of the files.</summary>
    public const string Extension = ".evxmessages";

    /// <summary>Version of the file format.</summary>
    public int Format { get; set; } = CurrentFormat;

    /// <summary>The providers. One can be here more than once, with other texts or in another language.</summary>
    public List<EventProviderMessages> Providers { get; set; } = new();

    /// <summary>
    /// Adds the texts of a provider. They replace the earlier ones of the same computers, and computers with the same
    /// texts share them. When something could not be read, the earlier texts of these computers fill the gaps.
    /// </summary>
    /// <param name="messages">The texts of one provider.</param>
    public void Add(EventProviderMessages messages) {
        if (messages == null) { throw new ArgumentNullException(nameof(messages)); }
        if (messages.Events.Count == 0 || Providers.Contains(messages)) { return; }
        bool IsRead(string name) => messages.Computers.Contains(name, StringComparer.OrdinalIgnoreCase);
        EventProviderMessages[] earlier = Providers.Where(messages.IsSameProvider).ToArray();
        // The gaps are filled before anything is compared or removed, so the order of the providers makes no difference.
        if (messages.Diagnostics.Count > 0) {
            foreach (EventProviderMessages item in earlier.Where(item => item.Computers.Any(IsRead))) {
                messages.FillFrom(item);
            }
        }
        foreach (EventProviderMessages item in earlier) {
            item.Computers.RemoveAll(IsRead);
        }
        EventProviderMessages? shared = earlier.FirstOrDefault(item => item.HasSameTexts(messages));
        if (shared != null) {
            shared.Computers.AddRange(messages.Computers);
            if (messages.CapturedUtc > shared.CapturedUtc) { shared.CapturedUtc = messages.CapturedUtc; }
        }
        Providers.RemoveAll(item => item != shared && item.Computers.Count == 0 && item.IsSameProvider(messages));
        if (shared == null) {
            Providers.Add(messages);
        }
    }

    /// <summary>
    /// Finds the texts that have an event: first by language, then those of its own computer, then the newest ones. A
    /// message in another language is better than none. Without a text for the event, the names of levels and tasks still help.
    /// </summary>
    internal EventProviderMessages? Find(string provider, Guid? providerId, string? computer, string language, string? fallbackLanguage, int id, byte? version, ushort? qualifiers) {
        EventProviderMessages? best = null;
        int bestRank = -1;
        foreach (EventProviderMessages item in Providers) {
            if (!string.Equals(item.ProviderName, provider, StringComparison.OrdinalIgnoreCase)
                || item.ProviderId != Guid.Empty && providerId is { } wanted && wanted != Guid.Empty && wanted != item.ProviderId) { continue; }
            int rank = (item.Has(id, version, qualifiers) ? 100 : 0) + LanguageRank(item.Culture, language, fallbackLanguage) * 2 + (item.Computers.Any(name => SameComputer(name, computer)) ? 1 : 0);
            if (rank > bestRank || rank == bestRank && item.CapturedUtc > best!.CapturedUtc) {
                (best, bestRank) = (item, rank);
            }
        }
        return best;
    }

    private static int LanguageRank(string culture, string language, string? fallback) =>
        string.Equals(culture, language, StringComparison.OrdinalIgnoreCase) ? 4
        : SameLanguage(culture, language) ? 3
        : string.Equals(culture, fallback, StringComparison.OrdinalIgnoreCase) ? 2
        : fallback != null && SameLanguage(culture, fallback) ? 1 : 0;

    internal static bool SameLanguage(string left, string right) =>
        string.Equals(left.Split('-')[0], right.Split('-')[0], StringComparison.OrdinalIgnoreCase);

    /// <summary>Events have the full name of a computer, and somebody may have saved it by the short one.</summary>
    private static bool SameComputer(string left, string? right) => right != null
        && (string.Equals(left, right, StringComparison.OrdinalIgnoreCase)
            || (left.IndexOf('.') < 0 || right.IndexOf('.') < 0) && string.Equals(left.Split('.')[0], right.Split('.')[0], StringComparison.OrdinalIgnoreCase));

    /// <summary>The values of an event in the order in which its text counts them.</summary>
    internal static IReadOnlyList<string> ReadValues(string xml) {
        try {
            foreach (XElement part in XDocument.Parse(xml).Root!.Elements()) {
                if (part.Name.LocalName == "EventData") {
                    return part.Elements().Where(static item => item.Name.LocalName is "Data" or "ComplexData").Select(static item => item.Value).ToArray();
                }
                if (part.Name.LocalName == "UserData") {
                    return part.Elements().FirstOrDefault()?.Elements().Select(static item => item.Value).ToArray() ?? Array.Empty<string>();
                }
            }
        } catch (XmlException) {
            // A damaged event keeps its text with the places of the values.
        }
        return Array.Empty<string>();
    }

    /// <summary>Opens a file.</summary>
    /// <param name="path">Path of the file.</param>
    public static EventMessageFile Open(string path) {
        using FileStream stream = File.OpenRead(path);
        EventMessageFile? file;
        try {
            using var unpacked = new GZipStream(stream, CompressionMode.Decompress);
            using var limited = new LimitedStream(unpacked, MaximumSize);
            file = JsonSerializer.Deserialize(limited, EventJsonContext.Default.EventMessageFile);
        } catch (Exception exception) when (exception is JsonException or InvalidDataException) {
            throw new InvalidDataException($"'{path}' isn't a file with event messages, or it is damaged.", exception);
        }
        if (file?.Providers == null || file.Format < 1 || file.Providers.Any(static item => item?.IsComplete != true)) {
            throw new InvalidDataException($"'{path}' isn't a file with event messages.");
        }
        return file.Format <= CurrentFormat ? file
            : throw new InvalidDataException($"'{path}' was written by a newer version of EventViewerX.");
    }

    /// <summary>A small packed file can hold gigabytes of nothing. A file that is too large to open isn't written either.</summary>
    private sealed class LimitedStream : Stream {
        private readonly Stream _source;
        private long _left;

        internal LimitedStream(Stream source, long limit) => (_source, _left) = (source, limit);

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => _source.CanWrite;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) {
            int read = _source.Read(buffer, offset, count);
            return (_left -= read) >= 0 ? read : throw new InvalidDataException("The file has more data than message texts need.");
        }

        public override void Flush() => _source.Flush();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) {
            if ((_left -= count) < 0) { throw new InvalidDataException("These are more message texts than one file can hold. Save them in several files."); }
            _source.Write(buffer, offset, count);
        }
    }

    /// <summary>Saves the file. An existing one is only replaced once the new one is complete.</summary>
    /// <param name="path">Path of the file.</param>
    public void Save(string path) => Save(path, MaximumSize);

    internal void Save(string path, long maximumSize) {
        string full = Path.GetFullPath(path);
        string temporary = $"{full}.{Guid.NewGuid():N}.tmp";
        try {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            using (var packed = new GZipStream(stream, CompressionLevel.Optimal))
            using (var limited = new LimitedStream(packed, maximumSize)) {
                JsonSerializer.Serialize(limited, this, EventJsonContext.Default.EventMessageFile);
            }
            FilePublication.Promote(temporary, full, overwrite: true);
        } finally {
            File.Delete(temporary);
        }
    }
}
