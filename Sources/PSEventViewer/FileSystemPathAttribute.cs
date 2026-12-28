namespace PSEventViewer;

/// <summary>
/// Reads a relative path from the current PowerShell location. .NET uses the folder in which the process started, which
/// <c>Set-Location</c> does not change.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class FileSystemPathAttribute : ArgumentTransformationAttribute {
    /// <summary>The parameter also takes content or a name, so only text that names a file is a path.</summary>
    public bool ExistingFileOnly { get; set; }

    /// <inheritdoc />
    public override object Transform(EngineIntrinsics engineIntrinsics, object inputData) {
        object? value = inputData is PSObject wrapper ? wrapper.BaseObject : inputData;
        switch (value) {
            case string path:
                string resolved = Resolve(engineIntrinsics.SessionState, path);
                return ExistingFileOnly && !File.Exists(resolved) ? inputData : resolved;
            case object[] items when !ExistingFileOnly:
                return items.Select(item => Transform(engineIntrinsics, item)).ToArray();
            case string[] paths:
                return paths.Select(path => Resolve(engineIntrinsics.SessionState, path)).ToArray();
            default:
                return inputData;
        }
    }

    /// <summary>Returns the full path. Patterns, URIs, environment variables and full paths stay as they are.</summary>
    internal static string Resolve(SessionState session, string path) {
        string text = path?.Trim().Trim('"', '\'') ?? string.Empty;
        if (text.Length == 0 || text[0] is '\\' or ':' or '%' || text.Contains("://") ||
            text.Length > 2 && text[1] == ':' && text[2] is '\\' or '/' ||
            WildcardPattern.ContainsWildcardCharacters(text)) {
            return path!;
        }
        try {
            string resolved = session.Path.GetUnresolvedProviderPathFromPSPath(text, out ProviderInfo provider, out _);
            // In the registry or another provider, a relative path still means the last file system location.
            return provider.Name == "FileSystem" ? resolved : Path.Combine(session.Path.CurrentFileSystemLocation.ProviderPath, text);
        } catch (Exception exception) when (exception is System.Management.Automation.DriveNotFoundException or ProviderNotFoundException or NotSupportedException or ArgumentException or PSInvalidOperationException) {
            // The command itself reports a path that cannot be used.
            return path!;
        }
    }
}
