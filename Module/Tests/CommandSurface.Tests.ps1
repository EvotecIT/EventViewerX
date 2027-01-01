Describe 'PSEventViewer v4 command surface' {
    BeforeAll {
        $ExpectedCommands = @(
            'Add-EVXCollectorSource'
            'Backup-EVXStore'
            'Clear-EVXLog'
            'Compare-EVXDetectionPack'
            'Compare-EVXProviderMessage'
            'Disable-EVXCollectorSubscription'
            'Disable-EVXForwarding'
            'Enable-EVXCollectorSubscription'
            'Enable-EVXForwarding'
            'Export-EVXEvent'
            'Export-EVXInvestigation'
            'Export-EVXProviderMessage'
            'Get-EVXAnalysisContract'
            'Get-EVXCollectorSubscription'
            'Get-EVXDetectionCoverage'
            'Get-EVXDetectionPack'
            'Get-EVXDiagnostic'
            'Get-EVXEvent'
            'Get-EVXForwarding'
            'Get-EVXKerberosImpact'
            'Get-EVXLog'
            'Get-EVXPowerShellScript'
            'Get-EVXProvider'
            'Get-EVXReport'
            'Get-EVXRequirement'
            'Get-EVXStoredEvent'
            'Get-EVXTarget'
            'Get-EVXWatcher'
            'Import-EVXSigmaRule'
            'Install-EVXCollector'
            'Install-EVXProviderPackage'
            'Invoke-EVXDetection'
            'Invoke-EVXInvestigation'
            'Invoke-EVXReport'
            'Invoke-EVXStoreRetention'
            'Measure-EVXEvent'
            'New-EVXCollectorSubscription'
            'New-EVXFilter'
            'New-EVXLog'
            'New-EVXProviderPackage'
            'New-EVXSource'
            'Open-EVXInvestigation'
            'Register-EVXReport'
            'Remove-EVXCollectorSource'
            'Remove-EVXCollectorSubscription'
            'Remove-EVXLog'
            'Remove-EVXSource'
            'Reset-EVXEventCheckpoint'
            'Restore-EVXStore'
            'Send-EVXEvent'
            'Set-EVXCollectorSubscription'
            'Set-EVXLog'
            'Show-EVXEvent'
            'Start-EVXWatcher'
            'Stop-EVXWatcher'
            'Test-EVXCollector'
            'Test-EVXDetectionPack'
            'Test-EVXLog'
            'Test-EVXProviderDefinition'
            'Test-EVXReadiness'
            'Test-EVXSigmaRule'
            'Test-EVXStore'
            'Uninstall-EVXCollector'
            'Uninstall-EVXProviderPackage'
            'Unregister-EVXReport'
            'Update-EVXLogArchive'
            'Watch-EVXEvent'
            'Write-EVXEvent'
        )
    }

    It 'exports only the canonical cmdlets' {
        $Actual = Get-Command -Module PSEventViewer -CommandType Cmdlet |
            Select-Object -ExpandProperty Name |
            Sort-Object

        $Actual | Should -Be ($ExpectedCommands | Sort-Object)
    }

    It 'keeps only deliberate migration aliases' {
        $Aliases = Get-Command -Module PSEventViewer -CommandType Alias |
            Select-Object -ExpandProperty Name |
            Sort-Object

        $Aliases | Should -Be @(
            'Find-WinEvent'
            'Get-EVXFilter'
            'Write-EVXEntry'
        )
        (Get-Alias Find-WinEvent).ResolvedCommandName | Should -Be 'Get-EVXEvent'
        (Get-Alias Get-EVXFilter).ResolvedCommandName | Should -Be 'New-EVXFilter'
        (Get-Alias Write-EVXEntry).ResolvedCommandName | Should -Be 'Write-EVXEvent'
    }

    It 'takes no computer from an unrelated CN property in the pipeline' {
        $Found = foreach ($Command in Get-Command -Module PSEventViewer -CommandType Cmdlet) {
            foreach ($Parameter in $Command.Parameters.Values) {
                if ($Parameter.Aliases -contains 'Cn' -and $Parameter.Attributes.ValueFromPipelineByPropertyName -contains $true) {
                    $Command.Name
                }
            }
        }

        # Directory objects have a CN property, and Remove-EVXLog doesn't ask before it removes a log.
        $Found | Should -BeNullOrEmpty
        (Get-Command Get-EVXEvent).Parameters['MachineName'].Aliases | Should -Contain 'Cn'
    }

    It 'does not re-export superseded duplicate workflows' {
        foreach ($Name in @(
                'ConvertTo-EVXProviderDefinition'
                'Get-EVXEventStatistics'
                'Get-EVXPowerShellScriptExecution'
                'Get-EVXProviderPackage'
            )) {
            Get-Command -Name $Name -Module PSEventViewer -ErrorAction SilentlyContinue |
                Should -BeNullOrEmpty
        }
    }

    It 'leaves architecture selection to the edition-specific runtime loader' {
        $Module = Get-Module PSEventViewer
        $Manifest = Import-PowerShellDataFile -Path (Join-Path $Module.ModuleBase 'PSEventViewer.psd1')

        $Manifest.ProcessorArchitecture | Should -Be 'None'
    }

    It 'uses the expected managed cmdlet architecture for the selected payload' {
        $Module = Get-Module PSEventViewer
        $AssemblyPath = $Module.ExportedCommands['Get-EVXEvent'].ImplementingType.Assembly.Location
        $Assembly = [System.Reflection.Assembly]::LoadFile($AssemblyPath)
        $PEKind = [System.Reflection.PortableExecutableKinds]::NotAPortableExecutableImage
        $Machine = [System.Reflection.ImageFileMachine]::I386
        $Assembly.ManifestModule.GetPEKind([ref] $PEKind, [ref] $Machine)

        ($PEKind -band [System.Reflection.PortableExecutableKinds]::ILOnly) | Should -Not -Be 0
        ($PEKind -band [System.Reflection.PortableExecutableKinds]::Required32Bit) | Should -Be 0
        if ($PSVersionTable.PSEdition -eq 'Core') {
            # The PowerShell 7 payload is architecture-neutral IL. The module
            # runtime selector chooses the matching native asset when needed.
            ($PEKind -band [System.Reflection.PortableExecutableKinds]::PE32Plus) | Should -Be 0
            $Machine | Should -Be ([System.Reflection.ImageFileMachine]::I386)
        } else {
            ($PEKind -band [System.Reflection.PortableExecutableKinds]::PE32Plus) | Should -Not -Be 0
            $Machine | Should -Be ([System.Reflection.ImageFileMachine]::AMD64)
        }
    }

    It 'publishes isolated public contract types to the PowerShell type resolver' {
        [EventViewerX.EventType].IsEnum | Should -BeTrue
        [EventViewerX.Reporting.EventReport].IsClass | Should -BeTrue
        [EventViewerX.Storage.EventStore].IsClass | Should -BeTrue
        [EventViewerX.Sigma.SigmaRuleCompiler].IsClass | Should -BeTrue
        [EventViewerX.Evtx.EvtxSavedEventReader].IsClass | Should -BeTrue
    }

    It 'accumulates piped Sigma files into one versioned detection pack' {
        $FirstPath = Join-Path $PSScriptRoot '..\..\Tests\Fixtures\Sigma\NtlmV1.yml'
        $SecondPath = Join-Path $TestDrive 'NtlmV1-Second.yml'
        $SecondRule = (Get-Content -LiteralPath $FirstPath -Raw).Replace(
            'dddddddd-dddd-4ddd-8ddd-dddddddddddd',
            'eeeeeeee-eeee-4eee-8eee-eeeeeeeeeeee')
        $SecondRule = $SecondRule.Replace(
            'NTLMv1 authentication observed',
            'Second NTLMv1 authentication rule')
        Set-Content -LiteralPath $SecondPath -Value $SecondRule -Encoding UTF8

        $Pack = @($FirstPath, $SecondPath) |
            Import-EVXSigmaRule `
                -AsPack `
                -PackId 'eventviewerx.test.pipeline' `
                -Version '1.0.0'

        $Pack | Should -BeOfType ([EventViewerX.EventDetectionPack])
        $Pack.Rules.Count | Should -Be 2
        @($Pack.Rules.RuleId | Sort-Object -Unique).Count | Should -Be 2
    }

    It 'resolves Sigma correlations across piped files' {
        $BasePath = Join-Path $TestDrive 'cmdlet-correlation-base.yml'
        $CorrelationPath = Join-Path $TestDrive 'cmdlet-correlation.yml'
        @'
title: Failed logon
id: 75757575-7575-4575-8575-757575757575
name: cmdlet_failed_logon
logsource:
  product: windows
  service: security
detection:
  selection:
    EventID: 4625
  condition: selection
'@ | Set-Content -LiteralPath $BasePath -Encoding UTF8
        @'
title: Repeated failed logons
id: 76767676-7676-4676-8676-767676767676
correlation:
  type: event_count
  rules:
    - cmdlet_failed_logon
  group-by:
    - TargetUserName
  timespan: 5m
  condition:
    gte: 2
level: high
'@ | Set-Content -LiteralPath $CorrelationPath -Encoding UTF8

        $Rule = @($BasePath, $CorrelationPath) | Import-EVXSigmaRule

        $Rule.Definition.Kind | Should -Be ([EventViewerX.EventDetectionRuleKind]::Threshold)
        $Rule.Definition.EventIds | Should -Be @(4625)
    }

    It 'tests Sigma correlations across piped files as one compilation unit' {
        $BasePath = Join-Path $TestDrive 'test-correlation-base.yml'
        $CorrelationPath = Join-Path $TestDrive 'test-correlation.yml'
        @'
title: Failed logon
id: 77777777-7777-4777-8777-777777777771
name: tested_failed_logon
logsource:
  product: windows
  service: security
detection:
  selection:
    EventID: 4625
  condition: selection
'@ | Set-Content -LiteralPath $BasePath -Encoding UTF8
        @'
title: Repeated tested failed logons
id: 77777777-7777-4777-8777-777777777772
correlation:
  type: event_count
  rules:
    - tested_failed_logon
  group-by:
    - TargetUserName
  timespan: 5m
  condition:
    gte: 2
level: high
'@ | Set-Content -LiteralPath $CorrelationPath -Encoding UTF8

        $Result = @($BasePath, $CorrelationPath) | Test-EVXSigmaRule

        $Result | Should -BeOfType ([EventViewerX.Sigma.SigmaCompilationResult])
        $Result.IsSupported | Should -BeTrue
        $Result.Rules.Count | Should -Be 1
        $Result.Rules[0].Definition.Kind | Should -Be ([EventViewerX.EventDetectionRuleKind]::Threshold)
    }

    It 'expands wildcard Sigma paths into one versioned detection pack' {
        $Template = Get-Content -LiteralPath (Join-Path $PSScriptRoot '..\..\Tests\Fixtures\Sigma\NtlmV1.yml') -Raw
        $FirstPath = Join-Path $TestDrive 'Wildcard-First.yml'
        $SecondPath = Join-Path $TestDrive 'Wildcard-Second.yml'
        Set-Content -LiteralPath $FirstPath -Value $Template -Encoding UTF8
        $SecondRule = $Template.Replace(
            'dddddddd-dddd-4ddd-8ddd-dddddddddddd',
            'ffffffff-ffff-4fff-8fff-ffffffffffff')
        $SecondRule = $SecondRule.Replace(
            'NTLMv1 authentication observed',
            'Wildcard NTLMv1 authentication rule')
        Set-Content -LiteralPath $SecondPath -Value $SecondRule -Encoding UTF8

        $Pack = Import-EVXSigmaRule `
            -Path (Join-Path $TestDrive 'Wildcard-*.yml') `
            -AsPack `
            -PackId 'eventviewerx.test.wildcard' `
            -Version '1.0.0'

        $Pack.Rules.Count | Should -Be 2
        @($Pack.Rules.RuleId | Sort-Object -Unique).Count | Should -Be 2
    }

    It 'declares both collector subscription result shapes' {
        $OutputTypes = (Get-Command Set-EVXCollectorSubscription).OutputType.Name

        $OutputTypes | Should -Contain 'EventViewerX.CollectorSubscriptionUpdateResult'
        $OutputTypes | Should -Contain 'EventViewerX.CollectorSubscriptionRemovalResult'
        $OutputTypes | Should -Contain 'EventViewerX.CollectorSubscriptionSnapshot'
    }

    It 'has valid and intentional parameter sets on every canonical cmdlet' {
        foreach ($Command in Get-Command -Module PSEventViewer -CommandType Cmdlet) {
            { $Command.ParameterSets.Count } | Should -Not -Throw
            $Command.ParameterSets.Count | Should -BeGreaterThan 0
        }

        (Get-Command Get-EVXEvent).ParameterSets.Name | Sort-Object |
            Should -Be (@('Channel', 'Path', 'Definition', 'Provider', 'Type', 'Preset', 'TypedFilter', 'Hashtable', 'Xml') | Sort-Object)
        $GetEventCommand = Get-Command Get-EVXEvent
        ($GetEventCommand.ParameterSets | Where-Object Name -EQ 'Type').Parameters |
            Where-Object Name -EQ 'Type' |
            Select-Object -ExpandProperty IsMandatory |
            Should -BeTrue
        ($GetEventCommand.ParameterSets | Where-Object Name -EQ 'Preset').Parameters |
            Where-Object Name -EQ 'Preset' |
            Select-Object -ExpandProperty IsMandatory |
            Should -BeTrue
        $GetEventCommand.Parameters.ContextStorePath.ParameterSets.Keys |
            Should -Be @('Type')
        $MeasureCommand = Get-Command Measure-EVXEvent
        $MeasureCommand.Parameters.Preset.ParameterSets.Keys |
            Should -Be @('Store')
        (Get-Command Show-EVXEvent).ParameterSets.Name | Sort-Object |
            Should -Be (@('Type', 'Path', 'Log', 'Definition', 'Input', 'Store') | Sort-Object)
        (Get-Command New-EVXFilter).ParameterSets.Name | Sort-Object |
            Should -Be (@('Object', 'XPath', 'ChannelXml', 'FileXml', 'Type', 'Definition') | Sort-Object)
        (Get-Command Get-EVXPowerShellScript).ParameterSets.Name | Sort-Object |
            Should -Be (@('Script', 'Execution') | Sort-Object)
        (Get-Command Write-EVXEvent).ParameterSets.Name |
            Should -Contain 'Classic'
        $WriteCommand = Get-Command Write-EVXEvent
        ($WriteCommand.ParameterSets |
                Where-Object Name -EQ 'Classic').Parameters.Name |
            Should -Not -Contain 'Version'
        foreach ($Name in 'ByIdPayload', 'ByIdData', 'ByNameData') {
            ($WriteCommand.ParameterSets |
                    Where-Object Name -EQ $Name).Parameters.Name |
                Should -Contain 'Version'
        }
        $WriteCommand.Parameters.ProviderName.Aliases |
            Should -Contain 'Source'
        $WriteCommand.Parameters.ProviderName.Aliases |
            Should -Contain 'Provider'
    }

    It 'expands monitoring presets without opening event sources' {
        $Definitions = @(Get-EVXEvent -Preset AuthenticationHealth -Describe)

        $Definitions.Count | Should -Be 1
        $Definitions[0].Type | Should -Be ([EventViewerX.EventType]::AuthenticationHealth)
        $EventIds = @($Definitions[0].Sources | ForEach-Object EventIds | Sort-Object -Unique)
        $EventIds | Should -Contain 4624
        $EventIds | Should -Contain 4768
        $EventIds | Should -Contain 4769
        $EventIds | Should -Contain 2889
    }

    It 'keeps every command when the module is imported again with -Force' {
        $ModulePath = Convert-Path (Join-Path $PSScriptRoot '..\PSEventViewer.psd1')
        $Code = "`$WarningPreference = 'SilentlyContinue'; 1..2 | ForEach-Object { Import-Module '$ModulePath' -Force; (Get-Module PSEventViewer).ExportedCommands.Count }; (Get-Command Find-WinEvent).Definition"
        $Result = @(& (Get-Process -Id $PID).Path -NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand ([Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($Code))))

        [int] $Result[0] | Should -BeGreaterThan 0
        $Result[1] | Should -Be $Result[0]
        $Result[2] | Should -Be 'Get-EVXEvent'
    }
}
