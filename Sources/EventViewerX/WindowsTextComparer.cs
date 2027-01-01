namespace EventViewerX;

/// <summary>Compares text the way an event query does: Windows ignores the case of the letters A to Z, but not of letters such as Ü.</summary>
internal sealed class WindowsTextComparer : IEqualityComparer<string> {
    internal static readonly WindowsTextComparer Instance = new();

    public bool Equals(string? x, string? y) {
        if (x == null || y == null || x.Length != y.Length) {
            return ReferenceEquals(x, y);
        }
        for (int index = 0; index < x.Length; index++) {
            if (x[index] != y[index] && Fold(x[index]) != Fold(y[index])) {
                return false;
            }
        }
        return true;
    }

    public int GetHashCode(string value) {
        uint hash = 0;
        foreach (char character in value) {
            hash = unchecked(hash * 31 + Fold(character));
        }
        return unchecked((int)hash);
    }

    /// <summary>Compares two texts of the same length character by character.</summary>
    internal static int Compare(string x, string y) {
        for (int index = 0; index < x.Length; index++) {
            int order = Fold(x[index]).CompareTo(Fold(y[index]));
            if (order != 0) { return order; }
        }
        return 0;
    }

    /// <summary>Returns the text with a to z in place of A to Z, from a position on.</summary>
    internal static string ToLower(string value, int start = 0) {
        for (int index = start; index < value.Length; index++) {
            if (value[index] is >= 'A' and <= 'Z') {
                char[] characters = value.ToCharArray();
                for (; index < characters.Length; index++) {
                    characters[index] = Fold(characters[index]);
                }
                return new string(characters);
            }
        }
        return value;
    }

    private static char Fold(char character) =>
        character is >= 'A' and <= 'Z' ? (char)(character + 32) : character;
}
