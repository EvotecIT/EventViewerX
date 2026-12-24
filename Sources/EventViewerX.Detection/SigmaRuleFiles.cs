namespace EventViewerX.Sigma;

/// <summary>Finds the rule files that a list of files, folders and wildcards names.</summary>
internal static class SigmaRuleFiles {
    internal static string[] Resolve(IEnumerable<string> paths) => paths
        .Where(static path => !string.IsNullOrWhiteSpace(path))
        .SelectMany(Resolve)
        .Distinct(StringComparer.Ordinal)
        .ToArray();

    private static string[] Resolve(string path) {
        // .NET Framework rejects wildcards in GetFullPath, so the file name is separated first.
        int nameStart = path.LastIndexOfAny(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }) + 1;
        string name = path.Substring(nameStart);
        // Linux and macOS allow these characters in file names. An existing file is always meant literally.
        bool isPattern = name.IndexOfAny(new[] { '*', '?' }) >= 0 && !File.Exists(path);
        string folder = Path.GetFullPath(isPattern ? (nameStart == 0 ? "." : path.Substring(0, nameStart)) : path);
        if (!isPattern && !Directory.Exists(folder)) {
            return new[] { folder };
        }
        string[] files = Directory
            .EnumerateFiles(folder, isPattern ? name : "*", isPattern ? SearchOption.TopDirectoryOnly : SearchOption.AllDirectories)
            .Where(static file => Path.GetExtension(file).ToLowerInvariant() is ".yml" or ".yaml")
            .OrderBy(static file => file, StringComparer.Ordinal)
            .ToArray();
        return files.Length != 0
            ? files
            : throw new FileNotFoundException($"No .yml or .yaml files match Sigma path '{path}'.", path);
    }
}
