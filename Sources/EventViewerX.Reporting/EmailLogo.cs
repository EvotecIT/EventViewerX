using HtmlForgeX;
using HtmlForgeX.Email;

namespace EventViewerX.Reporting;

/// <summary>Reads the type and the size of a logo. Outlook shows an image without a size as large as it is.</summary>
internal static class EmailLogo {
    internal const int MaximumBytes = 1024 * 1024;
    private const int MaximumWidth = 200;
    private const int MaximumHeight = 80;

    /// <summary>Returns the MIME type and the file extension, or null when the bytes are not a PNG, JPG or GIF image.</summary>
    internal static (string MimeType, string Extension)? Identify(byte[] data) {
        if (data.Length > 24 && data[0] == 0x89 && data[1] == 'P' && data[2] == 'N' && data[3] == 'G') { return ("image/png", ".png"); }
        if (data.Length > 10 && data[0] == 'G' && data[1] == 'I' && data[2] == 'F' && data[3] == '8') { return ("image/gif", ".gif"); }
        return data.Length > 4 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF ? ("image/jpeg", ".jpg") : null;
    }

    internal static Image Create(byte[] data, string alternative) {
        (string mimeType, string extension) = Identify(data) ?? throw new ArgumentException("The logo has to be a PNG, JPG or GIF image.", nameof(data));
        var image = new Image { Alt = alternative };
        image.EmbedFromBytes(data, mimeType, "logo" + extension);
        if (ReadSize(data) is { Width: > 0, Height: > 0 } size) {
            double scale = Math.Min(1, Math.Min((double)MaximumWidth / size.Width, (double)MaximumHeight / size.Height));
            image.Width = Math.Max(1, (int)Math.Round(size.Width * scale));
            image.Height = Math.Max(1, (int)Math.Round(size.Height * scale));
        } else {
            image.Width = MaximumWidth;
        }
        return image;
    }

    private static (int Width, int Height)? ReadSize(byte[] data) {
        switch (Identify(data)?.Extension) {
            case ".png":
                return ((data[16] << 24) | (data[17] << 16) | (data[18] << 8) | data[19], (data[20] << 24) | (data[21] << 16) | (data[22] << 8) | data[23]);
            case ".gif":
                return (data[6] | (data[7] << 8), data[8] | (data[9] << 8));
        }
        // A JPG has its size in the first "start of frame" segment.
        for (int index = 2; index + 8 < data.Length && data[index] == 0xFF;) {
            byte marker = data[index + 1];
            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC)) {
                return ((data[index + 7] << 8) | data[index + 8], (data[index + 5] << 8) | data[index + 6]);
            }
            index += 2 + ((data[index + 2] << 8) | data[index + 3]);
        }
        return null;
    }
}
