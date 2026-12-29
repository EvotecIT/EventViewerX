Describe 'Sigma telemetry profiles' {
    BeforeAll {
        $script:SupportedPath = Join-Path $TestDrive 'supported.yml'
        @'
title: Office starts PowerShell
id: 21212121-2121-4121-8121-212121212121
logsource:
  product: windows
  category: process_creation
detection:
  selection:
    ParentImage|endswith: '\winword.exe'
    CommandLine|contains: 'powershell'
  condition: selection
'@ | Set-Content -LiteralPath $script:SupportedPath -Encoding UTF8
        $script:RefusedPath = Join-Path $TestDrive 'refused.yml'
        @'
title: Renamed PowerShell
id: 31313131-3131-4131-8131-313131313131
logsource:
  product: windows
  category: process_creation
detection:
  selection:
    OriginalFileName: 'PowerShell.EXE'
  condition: selection
'@ | Set-Content -LiteralPath $script:RefusedPath -Encoding UTF8
    }

    It 'maps process creation to the Security log only when asked' {
        (Test-EVXSigmaRule -Path $script:SupportedPath).IsSupported | Should -BeFalse

        $Rule = Import-EVXSigmaRule -Path $script:SupportedPath -TelemetryProfile WindowsSecurity
        $Rule.Definition.Channels | Should -Be 'Security'
        $Rule.Definition.EventIds | Should -Be 4688

        $Sysmon = Import-EVXSigmaRule -Path $script:SupportedPath -TelemetryProfile WindowsSysmonAndPowerShell
        $Sysmon.Definition.EventIds | Should -Be 1
    }

    It 'names the field that the Security log does not hold' {
        $Result = Test-EVXSigmaRule -Path $script:RefusedPath -TelemetryProfile WindowsSecurity
        $Result.IsSupported | Should -BeFalse
        $Result.Diagnostics.Code | Should -Be 'EVXSIGMA025'
        $Result.Diagnostics.Message | Should -Match 'OriginalFileName'
        { Import-EVXSigmaRule -Path $script:RefusedPath -TelemetryProfile WindowsSecurity } |
            Should -Throw -ExpectedMessage '*OriginalFileName*'
    }

    It 'lists what process creation events need' {
        $Keys = (Get-EVXRequirement -Type ProcessCreation).Prerequisites.Key
        $Keys | Should -Contain 'audit:process-creation'
        $Keys | Should -Contain 'configuration:process-creation-command-line'
    }
}
