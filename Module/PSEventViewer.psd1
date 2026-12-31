@{
    AliasesToExport       = @('Find-WinEvent', 'Get-EVXFilter', 'Write-EVXEntry')
    Author                = 'Przemyslaw Klys'
    CmdletsToExport       = @('Add-EVXCollectorSource', 'Backup-EVXStore', 'Clear-EVXLog', 'Compare-EVXDetectionPack', 'Compare-EVXProviderMessage', 'Disable-EVXCollectorSubscription', 'Disable-EVXForwarding', 'Enable-EVXCollectorSubscription', 'Enable-EVXForwarding', 'Export-EVXEvent', 'Export-EVXInvestigation', 'Export-EVXProviderMessage', 'Get-EVXAnalysisContract', 'Get-EVXCollectorSubscription', 'Get-EVXDetectionCoverage', 'Get-EVXDetectionPack', 'Get-EVXDiagnostic', 'Get-EVXEvent', 'Get-EVXForwarding', 'Get-EVXKerberosImpact', 'Get-EVXLog', 'Get-EVXPowerShellScript', 'Get-EVXProvider', 'Get-EVXReport', 'Get-EVXRequirement', 'Get-EVXStoredEvent', 'Get-EVXTarget', 'Get-EVXWatcher', 'Import-EVXSigmaRule', 'Install-EVXCollector', 'Install-EVXProviderPackage', 'Invoke-EVXDetection', 'Invoke-EVXInvestigation', 'Invoke-EVXReport', 'Invoke-EVXStoreRetention', 'Measure-EVXEvent', 'New-EVXCollectorSubscription', 'New-EVXFilter', 'New-EVXLog', 'New-EVXProviderPackage', 'New-EVXSource', 'Open-EVXInvestigation', 'Register-EVXReport', 'Remove-EVXCollectorSource', 'Remove-EVXCollectorSubscription', 'Remove-EVXLog', 'Remove-EVXSource', 'Reset-EVXEventCheckpoint', 'Restore-EVXStore', 'Send-EVXEvent', 'Set-EVXCollectorSubscription', 'Set-EVXLog', 'Show-EVXEvent', 'Start-EVXWatcher', 'Stop-EVXWatcher', 'Test-EVXCollector', 'Test-EVXDetectionPack', 'Test-EVXLog', 'Test-EVXProviderDefinition', 'Test-EVXReadiness', 'Test-EVXSigmaRule', 'Test-EVXStore', 'Uninstall-EVXCollector', 'Uninstall-EVXProviderPackage', 'Unregister-EVXReport', 'Update-EVXLogArchive', 'Watch-EVXEvent', 'Write-EVXEvent')
    CompanyName           = 'Evotec'
    CompatiblePSEditions  = @('Desktop', 'Core')
    Copyright             = '(c) 2011 - 2026 Przemyslaw Klys @ Evotec. All rights reserved.'
    Description           = 'Windows event logs for PowerShell: ask who failed to sign in, who was locked out and by which computer, or who changed a group, and get readable results in the console, objects for scripts, or HTML, Excel and email reports. More than 160 built-in event types, fast local and remote queries, saved EVTX files, forwarded events, live watching, Sigma and built-in detections, event writing and custom providers. A faster alternative to Get-WinEvent and Get-EventLog.'
    FormatsToProcess      = @('PSEventViewer.Format.ps1xml')
    FunctionsToExport     = @()
    GUID                  = '5df72a79-cdf6-4add-b38d-bcacf26fb7bc'
    ModuleVersion         = '5.1.0'
    PowerShellVersion     = '5.1'
    ProcessorArchitecture = 'None'
    PrivateData           = @{
        PSData = @{
            ExternalModuleDependencies = @()
            IconUri                    = 'https://evotec.xyz/wp-content/uploads/2018/10/PSEventViewer.png'
            ProjectUri                 = 'https://testimox.com/eventviewerx/'
            RequireLicenseAcceptance   = $false
            Tags                       = @('EventLog', 'Events', 'EventViewer', 'WinEvent', 'Windows', 'EVTX', 'ActiveDirectory', 'Security', 'Audit', 'Logon', 'Lockout', 'Monitoring', 'Reporting', 'Sigma', 'Detection', 'DFIR', 'WEF', 'WEC', 'XPath')
        }
    }
    RequiredModules       = @()
    RootModule            = 'PSEventViewer.psm1'
    TypesToProcess        = @('PSEventViewer.Types.ps1xml')
}
