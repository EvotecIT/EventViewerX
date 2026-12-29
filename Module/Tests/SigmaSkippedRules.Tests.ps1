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
        "$Warnings" | Should -Match '1 of 2 Sigma rules can run'

        $Skipped = (Test-EVXSigmaRule -Path $script:Folder).SkippedRules
        $Skipped.Title | Should -Be 'Rule for linux'
    }

    It 'warns about every rule before it fails because none can run' {
        $Unsupported = Join-Path $TestDrive 'unsupported'
        $null = New-Item -ItemType Directory -Path $Unsupported
        foreach ($Number in 1..4) {
            (Get-Content -LiteralPath (Join-Path $script:Folder 'linux.yml')) -replace '^id: .*', "id: $([guid]::NewGuid())" |
                Set-Content -LiteralPath (Join-Path $Unsupported "rule$Number.yml") -Encoding UTF8
        }
        { Import-EVXSigmaRule -Path $Unsupported -WarningVariable script:AllWarnings -WarningAction SilentlyContinue } |
            Should -Throw -ExpectedMessage '*No Sigma rule can run*'
        foreach ($Number in 1..4) {
            "$script:AllWarnings" | Should -Match "rule$Number\.yml"
        }
    }

    It 'fails when every rule is required' {
        { Import-EVXSigmaRule -Path $script:Folder -RequireAll } | Should -Throw -ExpectedMessage '*EVXSIGMA021*'
    }
}
