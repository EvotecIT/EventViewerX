namespace PSEventViewer;

/// <summary>
/// Reads a relative path from the current PowerShell location. .NET uses the folder in which the process started, which
/// <c>Set-Location</c> does not change.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class FileSystemPathAttribute : ArgumentTransformationAttribute {
    /// <summary>The parameter also takes content or a name, so only text that names a file is a path.</summary>
    public bool ExistingFileOnly { get; set; }

    /// <summary>The parameter also takes the name of something in a store.</summary>
    public bool AcceptsNames { get; set; }

    /// <summary>The parameter expands patterns itself, so names with wildcard characters stay as they are.</summary>
    public bool AcceptsPatterns { get; set; }

    /// <inheritdoc />
    public override object Transform(EngineIntrinsics engineIntrinsics, object inputData) {
        object? value = inputData is PSObject wrapper ? wrapper.BaseObject : inputData;
        switch (value) {
            case string path when ExistingFileOnly:
                // With a store, a plain word is the name of a stored definition, even when a file has the same name.
                if (AcceptsNames && path.IndexOfAny(new[] { '\\', '/', '.' }) < 0) { return inputData; }
                string file = Resolve(engineIntrinsics.SessionState, path);
                return File.Exists(file) ? file : inputData;
            case string path:
                return AcceptsPatterns && WildcardPattern.ContainsWildcardCharacters(path) ? path : Resolve(engineIntrinsics.SessionState, path);
            case FileInfo item when !ExistingFileOnly:
                return item.FullName;
            case IEnumerable<object> items when !ExistingFileOnly:
                return items.Select(entry => Transform(engineIntrinsics, entry)).ToArray();
            default:
                return inputData;
        }
    }

    /// <summary>Returns the full path of one file. URIs, network paths and environment variables stay as they are.</summary>
    internal static string Resolve(SessionState session, string path) {
        if (string.IsNullOrWhiteSpace(path) || path[0] == ':' || path.StartsWith(@"\\", StringComparison.Ordinal) || path.Contains("://") ||
            path[0] == '%' && Environment.ExpandEnvironmentVariables(path) != path) {
            return path;
        }
        try {
            string resolved = session.Path.GetUnresolvedProviderPathFromPSPath(path, out ProviderInfo provider, out _);
            // In the registry or another provider, a relative path still means the last file system location.
            string location = session.Path.CurrentFileSystemLocation.ProviderPath;
            return provider.Name == "FileSystem" ? resolved
                : path[0] is '\\' or '/' ? Path.Combine(Path.GetPathRoot(location) ?? location, path.TrimStart('\\', '/'))
                : Path.Combine(location, path);
        } catch (Exception exception) when (exception is System.Management.Automation.DriveNotFoundException or ProviderNotFoundException or NotSupportedException or ArgumentException or PSInvalidOperationException) {
            // The command itself reports a path that cannot be used.
            return path;
        }
    }
}
