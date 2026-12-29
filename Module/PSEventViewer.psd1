@{
    AliasesToExport       = @('Find-WinEvent', 'Get-EVXFilter', 'Write-EVXEntry')
    Author                = 'Przemyslaw Klys'
    CmdletsToExport       = @('Backup-EVXStore', 'Clear-EVXLog', 'Compare-EVXDetectionPack', 'Export-EVXEvent', 'Export-EVXInvestigation', 'Get-EVXAnalysisContract', 'Get-EVXCollectorSubscription', 'Get-EVXDetectionCoverage', 'Get-EVXDetectionPack', 'Get-EVXDiagnostic', 'Get-EVXEvent', 'Get-EVXKerberosImpact', 'Get-EVXLog', 'Get-EVXPowerShellScript', 'Get-EVXProvider', 'Get-EVXRequirement', 'Get-EVXStoredEvent', 'Get-EVXTarget', 'Get-EVXWatcher', 'Import-EVXSigmaRule', 'Install-EVXProviderPackage', 'Invoke-EVXDetection', 'Invoke-EVXInvestigation', 'Invoke-EVXStoreRetention', 'Measure-EVXEvent', 'New-EVXCollectorSubscription', 'New-EVXFilter', 'New-EVXLog', 'New-EVXProviderPackage', 'New-EVXSource', 'Open-EVXInvestigation', 'Remove-EVXLog', 'Remove-EVXSource', 'Reset-EVXEventCheckpoint', 'Restore-EVXStore', 'Send-EVXEvent', 'Set-EVXCollectorSubscription', 'Set-EVXLog', 'Show-EVXEvent', 'Start-EVXWatcher', 'Stop-EVXWatcher', 'Test-EVXDetectionPack', 'Test-EVXLog', 'Test-EVXProviderDefinition', 'Test-EVXReadiness', 'Test-EVXSigmaRule', 'Test-EVXStore', 'Uninstall-EVXProviderPackage', 'Update-EVXLogArchive', 'Write-EVXEvent')
    CompanyName           = 'Evotec'
    CompatiblePSEditions  = @('Desktop', 'Core')
    Copyright             = '(c) 2011 - 2026 Przemyslaw Klys @ Evotec. All rights reserved.'
    Description           = 'High-performance typed Windows Event Log queries, reports, exports, watchers, WEC, custom providers, diagnostics, and administration for PowerShell.'
    FormatsToProcess      = @('PSEventViewer.Format.ps1xml')
    FunctionsToExport     = @()
    GUID                  = '5df72a79-cdf6-4add-b38d-bcacf26fb7bc'
    ModuleVersion         = '5.0.0'
    PowerShellVersion     = '5.1'
    ProcessorArchitecture = 'None'
    PrivateData           = @{
        PSData = @{
            ExternalModuleDependencies = @()
            IconUri                    = 'https://evotec.xyz/wp-content/uploads/2018/10/PSEventViewer.png'
            ProjectUri                 = 'https://github.com/EvotecIT/EventViewerX'
            RequireLicenseAcceptance   = $false
            Tags                       = @('Events', 'Viewer', 'Windows', 'XML', 'XPATH', 'EVTX', 'WEC', 'Reporting')
        }
    }
    RequiredModules       = @()
    RootModule            = 'PSEventViewer.psm1'
    TypesToProcess        = @('PSEventViewer.Types.ps1xml')
}
