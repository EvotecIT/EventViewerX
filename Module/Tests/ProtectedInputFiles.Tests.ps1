Describe 'Commands never write over their input files' {
    BeforeAll {
        $script:ProtectCliPath = @($env:EVX_CLI_PATH,
            (Join-Path $PSScriptRoot '..\..\Sources\EventViewerX.Cli\bin\Release\net10.0\evx.exe'),
            (Join-Path $PSScriptRoot '..\..\Sources\EventViewerX.Cli\bin\Debug\net10.0\evx.exe')) |
            Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
        if (-not $script:ProtectCliPath) { throw 'Build EventViewerX.Cli for net10.0 or set EVX_CLI_PATH.' }
    }

    BeforeEach {
        # The check comes before any reading, so the content does not have to be valid.
        $script:File = Join-Path $TestDrive 'original.yml'
        Set-Content -LiteralPath $script:File -Value 'original' -NoNewline
        $script:Folder = Join-Path $TestDrive 'rules'
        $null = New-Item -ItemType Directory -Path $script:Folder -Force
        $script:Rule = Join-Path $script:Folder 'rule.yml'
        Set-Content -LiteralPath $script:Rule -Value 'original' -NoNewline
    }

    It 'evx <Command> keeps <InputOption> when <OutputOption> names the same file' -TestCases @(
        @{ Command = 'query'; InputOption = '--path'; OutputOption = '--summary-file' }
        @{ Command = 'query'; InputOption = '--portable-evtx-executable'; OutputOption = '--summary-file' }
        @{ Command = 'report'; InputOption = '--path'; OutputOption = '--html' }
        @{ Command = 'report'; InputOption = '--definition'; OutputOption = '--excel' }
        @{ Command = 'report'; InputOption = '--where'; OutputOption = '--bundle' }
        @{ Command = 'report'; InputOption = '--store'; OutputOption = '--csv' }
        @{ Command = 'report'; InputOption = '--context-store'; OutputOption = '--email-html' }
        @{ Command = 'report'; InputOption = '--privacy-key-file'; OutputOption = '--html' }
        @{ Command = 'report'; InputOption = '--path'; OutputOption = '--write-store' }
        @{ Command = 'measure'; InputOption = '--store'; OutputOption = '--html' }
        @{ Command = 'measure'; InputOption = '--path'; OutputOption = '--csv' }
        @{ Command = 'detect'; InputOption = '--path'; OutputOption = '--jsonl' }
        @{ Command = 'detect'; InputOption = '--sigma'; OutputOption = '--sigma-skipped-jsonl' }
        @{ Command = 'detect'; InputOption = '--pack'; OutputOption = '--trace-jsonl' }
        @{ Command = 'detect'; InputOption = '--tuning'; OutputOption = '--report-html' }
        @{ Command = 'detect'; InputOption = '--coverage'; OutputOption = '--report-csv' }
        @{ Command = 'detect'; InputOption = '--store'; OutputOption = '--report-excel' }
        @{ Command = 'detect'; InputOption = '--path'; OutputOption = '--write-findings-store' }
        @{ Command = 'watch'; InputOption = '--definition'; OutputOption = '--ready-file' }
        @{ Command = 'watch'; InputOption = '--checkpoint-store'; OutputOption = '--jsonl' }
        @{ Command = 'provider build'; InputOption = '--definition'; OutputOption = '--output'; Extra = '--force' }
        @{ Command = 'provider build'; InputOption = '--baseline'; OutputOption = '--output'; Extra = '--force', '--definition', 'other.json' }
        @{ Command = 'store backup'; InputOption = '--path'; OutputOption = '--output'; Extra = '--force' }
        @{ Command = 'store restore'; InputOption = '--backup'; OutputOption = '--path' }
        @{ Command = 'investigation create'; InputOption = '--log'; OutputOption = '--html'; Extra = '--directory', 'other' }
    ) {
        param($Command, $InputOption, $OutputOption, $Extra)
        $Options = @($Command -split ' ') + $InputOption, $script:File, $OutputOption, $script:File + @($Extra | Where-Object { $_ })
        # Windows PowerShell shows redirected error text as error records and wraps it inside words.
        $ErrorActionPreference = 'Continue'
        $Output = & $script:ProtectCliPath @Options 2>&1 | Out-String
        $LASTEXITCODE | Should -Be 1
        $Output -replace '\s' | Should -Match "${OutputOption}cannotwriteto.*because${InputOption}usesthesamefile"
        Get-Content -LiteralPath $script:File -Raw | Should -Be 'original'
    }

    It 'evx detect keeps a rule that a folder supplies' {
        $ErrorActionPreference = 'Continue'
        $null = & $script:ProtectCliPath detect --log System --sigma $script:Folder --jsonl $script:Rule 2>&1
        $LASTEXITCODE | Should -Be 1
        Get-Content -LiteralPath $script:Rule -Raw | Should -Be 'original'
    }

    It 'evx refuses one file for two outputs before it creates it' {
        $Shared = Join-Path $TestDrive 'shared.jsonl'
        $ErrorActionPreference = 'Continue'
        $Output = & $script:ProtectCliPath detect --path $script:File --include-built-in --jsonl $Shared --trace-jsonl $Shared 2>&1 | Out-String
        $LASTEXITCODE | Should -Be 1
        $Output -replace '\s' | Should -Match '--trace-jsonlcannotwriteto.*because--jsonlusesthesamefile'
        Test-Path -LiteralPath $Shared | Should -BeFalse
    }

    It '<Name> keeps its input' -TestCases @(
        @{ Name = 'Show-EVXEvent'; Options = 'Path', 'HtmlPath' }
        @{ Name = 'Show-EVXEvent'; Options = 'Path', 'StorePath' }
        @{ Name = 'Show-EVXEvent'; Options = 'FromStore', 'ExcelPath' }
        @{ Name = 'Show-EVXEvent'; Options = 'Definition', 'CsvPath' }
        @{ Name = 'Show-EVXEvent'; Options = 'Where', 'HtmlPath'; Fixed = @{ Type = 'ADUserLogonFailed' } }
        @{ Name = 'Export-EVXEvent'; Options = 'Path', 'OutputPath'; Fixed = @{ Format = 'JsonLines'; Force = $true } }
        @{ Name = 'Export-EVXEvent'; Options = 'FilterXml', 'OutputPath'; Fixed = @{ Format = 'JsonLines'; Force = $true } }
        @{ Name = 'Get-EVXEvent'; Options = 'Path', 'RecordIdFile' }
        @{ Name = 'Get-EVXEvent'; Options = 'Definition', 'RecordIdFile' }
        @{ Name = 'Get-EVXEvent'; Options = 'Where', 'RecordIdFile'; Fixed = @{ Type = 'ADUserLogonFailed' } }
        @{ Name = 'Get-EVXEvent'; Options = 'FilterXml', 'RecordIdFile' }
        @{ Name = 'Get-EVXEvent'; Options = 'FilterHashtable', 'RecordIdFile' }
        @{ Name = 'New-EVXProviderPackage'; Options = 'DefinitionPath', 'OutputPath'; Fixed = @{ Force = $true } }
        @{ Name = 'Backup-EVXStore'; Options = 'Path', 'Destination'; Fixed = @{ Force = $true } }
        @{ Name = 'Restore-EVXStore'; Options = 'BackupPath', 'Path'; Fixed = @{ Confirm = $false } }
    ) {
        param($Name, $Options, $Fixed)
        $Parameters = if ($Fixed) { $Fixed.Clone() } else { @{} }
        foreach ($Option in $Options) {
            $Parameters[$Option] = switch ($Option) {
                'FilterXml' { '<QueryList><Query Path="file://{0}"><Select Path="file://{0}">*</Select></Query></QueryList>' -f $script:File }
                'FilterHashtable' { @{ Path = $script:File -replace 'original', 'origina[l]' } }
                default { $script:File }
            }
        }
        { & $Name @Parameters -ErrorAction Stop } |
            Should -Throw -ExpectedMessage "*-$($Options[1]) cannot write to*because -$($Options[0]) uses the same file*"
        Get-Content -LiteralPath $script:File -Raw | Should -Be 'original'
    }

    It 'Get-EVXEvent keeps a filter file that has the name of its state file' {
        $Filter = $script:File + '.state.json'
        Set-Content -LiteralPath $Filter -Value 'original' -NoNewline
        { Get-EVXEvent -Type ADUserLogonFailed -Where $Filter -RecordIdFile $script:File -ErrorAction Stop } |
            Should -Throw -ExpectedMessage '*state file) cannot write to*because -Where uses the same file*'
        Get-Content -LiteralPath $Filter -Raw | Should -Be 'original'
    }
}
