namespace EventViewerX.Rules.Windows;

/// <summary>A part of Microsoft Defender was switched off, or tamper protection handled a change.</summary>
public sealed class DefenderProtectionChanged : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 5001, 5010, 5012, 5013 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-Windows Defender/Operational";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Windows Defender" };
    /// <inheritdoc />
    public override EventType Type => EventType.DefenderProtectionChanged;

    /// <summary>RealTimeProtection, SpywareScanning, VirusScanning or TamperProtection.</summary>
    public string Protection;
    /// <summary>Disabled, or what tamper protection did in the language of the computer.</summary>
    public string Action;
    /// <summary>Setting that somebody tried to change.</summary>
    public string Setting;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public DefenderProtectionChanged(EventObject source) : base(source, nameof(DefenderProtectionChanged)) {
        Protection = source.Id switch { 5001 => "RealTimeProtection", 5010 => "SpywareScanning", 5012 => "VirusScanning", 5013 => "TamperProtection", _ => string.Empty };
        Action = source.Id == 5013 ? Value("Changed Type") : "Disabled";
        Setting = Value("Value");
    }
}
