Describe 'Commands behave alike' {
    BeforeAll {
        $Fixture = (Resolve-Path -LiteralPath ([IO.Path]::Combine($PSScriptRoot, '..', '..', 'Tests', 'Logs', 'NamedFilterExamples.evtx'))).ProviderPath
        $Folder = Join-Path ([IO.Path]::GetTempPath()) "evx-unified-$([guid]::NewGuid().ToString('N'))"
        $null = New-Item -ItemType Directory -Path $Folder
        $Bracket = Join-Path $Folder 'saved[1].evtx'
        [IO.File]::Copy($Fixture, $Bracket)
        $Store = Join-Path $Folder 'events.db'
        $null = Show-EVXEvent -Path $Fixture -MaxEvents 5 -StorePath $Store -PassThru
    }

    AfterAll {
        [IO.Directory]::Delete($Folder, $true)
    }

    Context 'saved files' {
        It 'finds a file whose name looks like a pattern, and files behind a pattern' {
            (Show-EVXEvent -Path $Bracket -MaxEvents 1 -CsvPath (Join-Path $Folder 'a.csv') -PassThru).Rows.Count | Should -Be 1
            (Show-EVXEvent -Path (Join-Path $Folder '*.evtx') -MaxEvents 1 -CsvPath (Join-Path $Folder 'b.csv') -PassThru).Rows.Count | Should -Be 1
            (Export-EVXEvent -Path $Bracket -MaxEvents 1 -OutputPath (Join-Path $Folder 'c.jsonl')).EventCount | Should -Be 1
            @(Get-EVXLog -Path (Join-Path $Folder '*.evtx')).Count | Should -Be 1
        }

        It 'reports a missing file and still describes the others' {
            $Result = @(Get-EVXLog -Path (Join-Path $Folder 'missing.evtx'), $Fixture -ErrorVariable Problems -ErrorAction SilentlyContinue)
            $Result.Count | Should -Be 1
            $Problems[0].CategoryInfo.Category | Should -Be 'ObjectNotFound'
        }
    }

    Context 'Export-EVXEvent' {
        It 'takes the format from the extension' {
            (Export-EVXEvent -Path $Fixture -MaxEvents 1 -OutputPath (Join-Path $Folder 'd.csv')).Format | Should -Be 'Csv'
            (Export-EVXEvent -Path $Fixture -MaxEvents 1 -OutputPath (Join-Path $Folder 'e.xml')).Format | Should -Be 'Xml'
            (Export-EVXEvent -Path $Fixture -MaxEvents 1 -Format JsonLines -OutputPath (Join-Path $Folder 'f.csv')).Format | Should -Be 'JsonLines'
        }

        It 'refuses a limit that EVTX files cannot keep' {
            $Target = Join-Path $Folder 'g.evtx'
            { Export-EVXEvent -Path $Fixture -MaxEvents 1 -OutputPath $Target } | Should -Throw '*MaxEvents*'
            Test-Path -LiteralPath $Target | Should -BeFalse
        }

        It 'does nothing when no file comes through the pipeline' {
            $Target = Join-Path $Folder 'none.jsonl'
            @() | Export-EVXEvent -OutputPath $Target -ErrorAction Stop
            Test-Path -LiteralPath $Target | Should -BeFalse
        }

        It 'writes piped files into one export' {
            $Output = Join-Path $Folder 'h.jsonl'
            $Two = Get-Item -LiteralPath $Fixture, $Bracket | Export-EVXEvent -OutputPath $Output
            $Two.EventCount | Should -Be (2 * (Export-EVXEvent -Path $Fixture -OutputPath (Join-Path $Folder 'i.jsonl')).EventCount)
        }
    }

    Context 'names that do not exist' {
        It 'gives an error with -ErrorAction Stop for <Command>' -TestCases @(
            @{ Command = 'Get-EVXLog'; Parameters = @{ LogName = 'EVX-No-Such-Log' } }
            @{ Command = 'Get-EVXProvider'; Parameters = @{ Name = 'EVX-No-Such-Provider' } }
            @{ Command = 'Get-EVXProvider'; Parameters = @{ Name = 'EVX-No-Such-Provider'; NameOnly = $true } }
            @{ Command = 'Reset-EVXEventCheckpoint'; Parameters = @{ Path = 'evx-no-such-checkpoint.json'; Confirm = $false } }
        ) {
            param($Command, $Parameters)
            $Caught = $null
            try { & $Command @Parameters -ErrorAction Stop } catch { $Caught = $_ }
            $Caught.CategoryInfo.Category | Should -Be 'ObjectNotFound'
        }

        It 'does not create a store that is only read' {
            $Missing = Join-Path $Folder 'missing.db'
            { Get-EVXStoredEvent -Path $Missing -ErrorAction Stop } | Should -Throw '*does not exist*'
            Test-Path -LiteralPath $Missing | Should -BeFalse
        }
    }

    Context 'commands that change something' {
        It 'never takes an empty computer name for this computer: <Command>' -TestCases @(
            @{ Command = 'Clear-EVXLog'; Parameters = @{ LogName = 'EVX-No-Such-Log' } }
            @{ Command = 'Remove-EVXLog'; Parameters = @{ LogName = 'EVX-No-Such-Log' } }
            @{ Command = 'Set-EVXLog'; Parameters = @{ LogName = 'EVX-No-Such-Log'; MaximumSizeMB = 64 } }
            @{ Command = 'Remove-EVXSource'; Parameters = @{ SourceName = 'EVX-No-Such-Source' } }
        ) {
            param($Command, $Parameters)
            { & $Command @Parameters -MachineName $null -WhatIf } | Should -Throw '*MachineName*'
            { & $Command @Parameters -MachineName '' -WhatIf } | Should -Throw '*MachineName*'
            { & $Command @Parameters -MachineName 'EVX-NOPE', ' ' -WhatIf -ErrorAction Stop } | Should -Throw '*MachineName*'
        }
    }

    Context 'stored events' {
        It 'filters like Show-EVXEvent' {
            $All = @(Get-EVXStoredEvent -Path $Store)
            $All.Count | Should -Be 5
            $First = $All[0]
            @(Get-EVXStoredEvent -Path $Store -RecordId $First.RecordId).Count | Should -Be 1
            @(Get-EVXStoredEvent -Path $Store -ProviderName 'EVX-No-Such-Provider').Count | Should -Be 0
            @(Get-EVXStoredEvent -Path $Store -SourceComputer 'evx-no-such-computer').Count | Should -Be 0
            @(Get-EVXStoredEvent -Path $Store -Where { $_.EventId -eq -1 }).Count | Should -Be 0
        }

        It 'reads plain numbers as days and removes nothing with -WhatIf' {
            Invoke-EVXStoreRetention -Path $Store -EventRetention 1 -WhatIf
            Invoke-EVXStoreRetention -Path $Store -EventRetention ([uint32]36500) -Confirm:$false
            @(Get-EVXStoredEvent -Path $Store).Count | Should -Be 5
            Invoke-EVXStoreRetention -Path $Store -EventRetention 36500 -Confirm:$false
            @(Get-EVXStoredEvent -Path $Store).Count | Should -Be 5
        }

        It 'explains that stored rows cannot be piped' {
            { Get-EVXStoredEvent -Path $Store | Show-EVXEvent -CsvPath (Join-Path $Folder 'j.csv') -ErrorAction Stop } | Should -Throw '*-FromStore*'
        }
    }

    Context 'filters and definitions' {
        It 'rejects filters that can never match' {
            { New-EVXFilter -EventId 70000 -LogName System -ErrorAction Stop } | Should -Throw '*70000*'
            { New-EVXFilter -LogName System -StartTime '2026-01-02' -EndTime '2026-01-01' -ErrorAction Stop } | Should -Throw '*StartTime*'
        }

        It 'describes an unreadable provider definition as a result' {
            $Broken = Join-Path $Folder 'broken.json'
            Set-Content -LiteralPath $Broken -Value '{ "Name": '
            $Result = Test-EVXProviderDefinition -Path $Broken
            $Result.IsValid | Should -BeFalse
            $Result.Errors.Count | Should -Be 1
        }
    }

    Context 'results from a job or a file' {
        It 'shows their values' {
            $File = Join-Path $Folder 'log.xml'
            Get-EVXLog -LogName Application | Export-Clixml -LiteralPath $File
            Import-Clixml -LiteralPath $File | Out-String | Should -Match 'LogName\s+: Application'
        }
    }

    Context 'watcher groups' {
        It 'takes a name that is no valid pattern as it is written' {
            $Name = "evx-[audit-$([guid]::NewGuid().ToString('N'))"
            $null = Start-EVXWatcher -Name $Name -LogName Application -EventId 60003 -Action { }
            try {
                @(Get-EVXWatcher -Name $Name).Count | Should -Be 1
                Stop-EVXWatcher -Name $Name
                @(Get-EVXWatcher -Name $Name).Count | Should -Be 0
            } finally {
                Get-EVXWatcher | Where-Object Name -EQ $Name | ForEach-Object { Stop-EVXWatcher -Id $_.Id }
            }
        }

        It 'finds and stops every member by the name that was used to start it' {
            $Name = "evx-group-$([guid]::NewGuid().ToString('N'))"
            try {
                foreach ($Index in 0, 1) {
                    $null = Start-EVXWatcher -Name "${Name}:Application:$Index" -LogName Application -EventId (60000 + $Index) -Action { }
                }
                $null = Start-EVXWatcher -Name "$Name-other" -LogName Application -EventId 60002 -Action { }
                $null = Start-EVXWatcher -Name "${Name}:other:Application:0" -LogName Application -EventId 60003 -Action { }
                @(Get-EVXWatcher -Name $Name).Count | Should -Be 2
                @(Get-EVXWatcher -Name "$Name*").Count | Should -Be 4
                (Get-EVXWatcher -Name "$Name-other").EventIds | Should -Be 60002
                Stop-EVXWatcher -Name $Name
                @(Get-EVXWatcher -Name "$Name*").Count | Should -Be 2
            } finally {
                Get-EVXWatcher -Name "$Name*" | ForEach-Object { Stop-EVXWatcher -Id $_.Id }
            }
        }
    }

    Context 'logs that cannot be read' {
        It 'warns that the report is incomplete' {
            $Report = Show-EVXEvent -LogName Application -MachineName 'evx-unreachable.invalid' -MaxEvents 1 -CsvPath (Join-Path $Folder 'k.csv') -PassThru -WarningVariable Warnings -WarningAction SilentlyContinue
            $Report.Rows.Count | Should -Be 0
            "$Warnings" | Should -Match 'evx-unreachable.invalid'
        }
    }
}
