Describe 'Sigma rule sets with unsupported rules' {
    BeforeAll {
        $script:Folder = Join-Path $TestDrive 'rules'
        $null = New-Item -ItemType Directory -Path $script:Folder
        foreach ($Product in 'windows', 'linux') {
            @"
title: Rule for $Product
id: $([guid]::NewGuid())
logsource:
  product: $Product
  service: system
detection:
  selection:
    EventID: 7040
  condition: selection
"@ | Set-Content -LiteralPath (Join-Path $script:Folder "$Product.yml") -Encoding UTF8
        }
    }

    It 'imports the supported rules and warns about the others' {
        $Rule = Import-EVXSigmaRule -Path $script:Folder -WarningVariable Warnings -WarningAction SilentlyContinue
        $Rule.Definition.Title | Should -Be 'Rule for windows'
        "$Warnings" | Should -Match 'linux\.yml.*EVXSIGMA021'
        "$Warnings" | Should -Match '1 of 2 Sigma rules run'

        $Skipped = (Test-EVXSigmaRule -Path $script:Folder).SkippedRules
        $Skipped.Title | Should -Be 'Rule for linux'
    }

    It 'fails when every rule is required' {
        { Import-EVXSigmaRule -Path $script:Folder -RequireAll } | Should -Throw -ExpectedMessage '*EVXSIGMA021*'
    }
}
