using System.Globalization;

namespace EventViewerX.Native;

/// <summary>Windows chooses message texts by a number that mixtures such as English (Germany) don't have.</summary>
internal static class WindowsMessageLanguage {
    /// <summary>What .NET returns for a language that Windows has no number for.</summary>
    internal const int NoNumber = 0x1000;

    /// <summary>Gets the number of the language, 0 for no choice, or <see cref="NoNumber"/> when Windows has no texts in it.</summary>
    internal static int Number(CultureInfo? culture) {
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
        return NoNumber;
    }
}
