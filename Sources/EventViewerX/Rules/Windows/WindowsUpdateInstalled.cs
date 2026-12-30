namespace EventViewerX.Rules.Windows;

/// <summary>Windows installed an update.</summary>
public sealed class WindowsUpdateInstalled : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 19 };
    /// <inheritdoc />
    public override string LogName => "System";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-WindowsUpdateClient" };
    /// <inheritdoc />
    public override EventType Type => EventType.WindowsUpdateInstalled;

    /// <summary>Name of the update.</summary>
    public string UpdateTitle;
    /// <summary>Knowledge base article in the name, if there is one.</summary>
    public string KB;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public WindowsUpdateInstalled(EventObject source) : base(source, nameof(WindowsUpdateInstalled)) {
        UpdateTitle = Value("updateTitle");
        KB = System.Text.RegularExpressions.Regex.Match(UpdateTitle, @"KB\d+").Value;
    }
}
