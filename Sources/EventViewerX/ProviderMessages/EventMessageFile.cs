using System.IO.Compression;
using System.Text.Json;

namespace EventViewerX;

/// <summary>A file with the message texts of providers from one or more computers.</summary>
public sealed class EventMessageFile {
    private const int CurrentFormat = 1;

    /// <summary>Extension of the files.</summary>
    public const string Extension = ".evxmessages";

    /// <summary>Version of the file format.</summary>
    public int Format { get; set; } = CurrentFormat;

    /// <summary>The providers. One can be here more than once, with other texts or in another language.</summary>
    public List<EventProviderMessages> Providers { get; set; } = new();

    /// <summary>
    /// Adds the texts of a provider. They replace the earlier ones of the same computers, and computers with the same
    /// texts share them.
    /// </summary>
    /// <param name="messages">The texts of one provider.</param>
    public void Add(EventProviderMessages messages) {
        if (messages == null) { throw new ArgumentNullException(nameof(messages)); }
        foreach (EventProviderMessages earlier in Providers.Where(messages.IsSameProvider).ToArray()) {
            earlier.Computers.RemoveAll(name => messages.Computers.Contains(name, StringComparer.OrdinalIgnoreCase));
            if (earlier.HasSameTexts(messages)) {
                earlier.Computers.AddRange(messages.Computers);
                messages = earlier;
            } else if (earlier.Computers.Count == 0) {
                Providers.Remove(earlier);
            }
        }
        if (!Providers.Contains(messages)) {
            Providers.Add(messages);
        }
    }

    /// <summary>Opens a file.</summary>
    /// <param name="path">Path of the file.</param>
    public static EventMessageFile Open(string path) {
        using FileStream stream = File.OpenRead(path);
        EventMessageFile? file;
        try {
            using var unpacked = new GZipStream(stream, CompressionMode.Decompress);
            file = JsonSerializer.Deserialize(unpacked, EventJsonContext.Default.EventMessageFile);
        } catch (Exception exception) when (exception is JsonException or InvalidDataException) {
            throw new InvalidDataException($"'{path}' isn't a file with event messages, or it is damaged.", exception);
        }
        if (file?.Providers == null || file.Format < 1) {
            throw new InvalidDataException($"'{path}' isn't a file with event messages.");
        }
        return file.Format <= CurrentFormat ? file
            : throw new InvalidDataException($"'{path}' was written by a newer version of EventViewerX.");
    }

    /// <summary>Saves the file. An existing one is only replaced once the new one is complete.</summary>
    /// <param name="path">Path of the file.</param>
    public void Save(string path) {
        string full = Path.GetFullPath(path);
        string temporary = $"{full}.{Guid.NewGuid():N}.tmp";
        try {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            using (var packed = new GZipStream(stream, CompressionLevel.Optimal)) {
                JsonSerializer.Serialize(packed, this, EventJsonContext.Default.EventMessageFile);
            }
            FilePublication.Promote(temporary, full, overwrite: true);
        } finally {
            File.Delete(temporary);
        }
    }
}
