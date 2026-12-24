namespace PSEventViewer;

internal static class SigmaTelemetryProfile {
    internal static SigmaCompilationOptions? Resolve(string name) => name.ToLowerInvariant() switch {
        "strict" => null,
        "windowssecurity" => new SigmaCompilationOptions {
            LogSourceProfile = SigmaLogSourceProfile.WindowsSecurity
        },
        "windowssysmonandpowershell" => new SigmaCompilationOptions {
            LogSourceProfile = SigmaLogSourceProfile.WindowsSysmonAndPowerShell
        },
        _ => throw new PSArgumentException($"Unknown Sigma telemetry profile '{name}'.", nameof(name))
    };
}
