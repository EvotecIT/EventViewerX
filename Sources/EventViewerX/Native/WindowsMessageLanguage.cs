using System.Globalization;

namespace EventViewerX.Native;

/// <summary>Windows chooses message texts by a number that mixtures such as English (Germany) don't have.</summary>
internal static class WindowsMessageLanguage {
    private const int NoNumber = 0x1000;

    /// <summary>Gets the number of the language, 0 for no choice, or null when Windows has no texts in this language.</summary>
    internal static int? Find(CultureInfo? culture) {
        if (culture == null) {
            return 0;
        }
        if (culture.LCID != NoNumber) {
            return culture.LCID;
        }
        // English (Germany) reads the texts of English.
        for (CultureInfo parent = culture.Parent; parent.Name.Length > 0; parent = parent.Parent) {
            if (parent.LCID != NoNumber && CultureInfo.CreateSpecificCulture(parent.Name).LCID is int number and not NoNumber) {
                return number;
            }
        }
        return null;
    }

    /// <summary>Gets the number of a language that somebody chose.</summary>
    internal static int Choice(CultureInfo? culture) => Find(culture) ??
        throw new CultureNotFoundException(nameof(culture), culture!.Name, "Windows has no event messages in this language.");

    /// <summary>Gets the number of a fallback. One without texts is the same as none.</summary>
    internal static int Fallback(CultureInfo? culture) => Find(culture) ?? 0;
}
