namespace PSEventViewer;

/// <summary>Finds saved logs the same way in every command.</summary>
internal static class PowerShellEventFiles {
    /// <summary>Returns the full paths of files and patterns, each file once. A file whose name looks like a pattern is found too.</summary>
    internal static string[] Expand(
        SessionState session,
        IEnumerable<string> values,
        string parameterName) {

        var paths = new HashSet<string>(FileSystemPathIdentity.Comparer);
        string[] requestedPaths = FileSystemPathIdentity.NormalizeUnresolvedPaths(values);
        if (requestedPaths.Length == 0) {
            throw new PSArgumentException(
                $"Parameter '{parameterName}' requires at least one non-empty value.");
        }
        foreach (string value in requestedPaths) {
            string pathValue = value.Trim().Trim('"', '\'');
            // A file whose name has wildcard characters comes before the files that match the name as a pattern.
            string literal = FileSystemPathAttribute.Resolve(session, pathValue);
            string wildcardCandidate =
                FileSystemPathIdentity.GetWildcardCandidate(pathValue);
            if (!WildcardPattern.ContainsWildcardCharacters(wildcardCandidate) || File.Exists(literal)) {
                paths.Add(FileSystemPathIdentity.GetFullPath(
                    literal));
                continue;
            }
            if (FileSystemPathIdentity.IsWindowsExtendedLengthPath(pathValue)) {
                foreach (string resolved in PowerShellExtendedPathExpander.Expand(
                             pathValue)) {
                    paths.Add(resolved);
                }
                continue;
            }
            ProviderInfo provider;
            foreach (string resolved in
                     session.Path.GetResolvedProviderPathFromPSPath(
                         pathValue,
                         out provider)) {
                if (!string.Equals(
                        provider.Name,
                        "FileSystem",
                        StringComparison.OrdinalIgnoreCase)) {
                    throw new PSArgumentException(
                        $"Path pattern '{value}' resolved through provider '{provider.Name}', but event log paths must use FileSystem.");
                }
                paths.Add(FileSystemPathIdentity.GetFullPath(resolved));
            }
        }
        if (paths.Count == 0) {
            throw new ItemNotFoundException(
                $"No event log files matched parameter '{parameterName}'.");
        }
        return paths
            .OrderBy(static path => path, FileSystemPathIdentity.Comparer)
            .ToArray();
    }
}
