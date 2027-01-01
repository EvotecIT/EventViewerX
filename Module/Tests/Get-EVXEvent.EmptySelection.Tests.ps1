Describe 'Empty and unclear selections' {
    BeforeAll {
        $File = Convert-Path (Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx')
        $Total = 184
    }

    It 'refuses <Name> in -FilterHashtable when it is empty' -TestCases @(
        'Id', 'Level', 'Keywords', 'ProviderName', 'UserID', 'StartTime', 'EndTime', 'Data', 'RecordId', 'LogName', 'Path', 'param1' |
            ForEach-Object { @{ Name = $_ } }
    ) {
        $Table = @{ Path = $File }
        $Table[$Name] = @()
        { Get-EVXEvent -FilterHashtable $Table -ErrorAction Stop } | Should -Throw "*'$Name' is empty*"
        $Table[$Name] = $null
        { Get-EVXEvent -FilterHashtable $Table -ErrorAction Stop } | Should -Throw "*'$Name'*null*"
        if ($Name -ne 'Path') {
            $Table[$Name] = @($null)
            { Get-EVXEvent -FilterHashtable $Table -ErrorAction Stop } | Should -Throw "*'$Name'*null*"
        }
    }

    It 'refuses an empty key inside SuppressHashFilter, and excludes nothing with an empty one' {
        foreach ($Name in 'Id', 'Level', 'ProviderName', 'param1') {
            { Get-EVXEvent -FilterHashtable @{ Path = $File; SuppressHashFilter = @{ $Name = @() } } -ErrorAction Stop } |
                Should -Throw "*'$Name' is empty*"
        }
        @(Get-EVXEvent -FilterHashtable @{ Path = $File; SuppressHashFilter = @{} }).Count | Should -Be $Total
    }

    It 'takes numbers only as Get-WinEvent writes them or as hexadecimal' {
        foreach ($Number in 7040, '7040', ' 7040 ', '7040.0', 7040.0, '0x1B80') {
            $Found = @(Get-EVXEvent -FilterHashtable @{ Path = $File; Id = $Number })
            $Found.Count | Should -BeGreaterThan 0
            $Found.Id | Sort-Object -Unique | Should -Be 7040
        }
        foreach ($Number in 7040.4, '7040.4', '70,40', '+7040', $true, 'seven') {
            { Get-EVXEvent -FilterHashtable @{ Path = $File; Id = $Number } -ErrorAction Stop } | Should -Throw '*whole numbers*'
        }
        foreach ($Number in 7040.4, '70,40') {
            { Get-EVXEvent -Path $File -EventId $Number -ErrorAction Stop } | Should -Throw '*whole number*'
        }
        @(Get-EVXEvent -Path $File -EventId '0x1B80').Count | Should -Be @(Get-EVXEvent -Path $File -EventId 7040).Count
    }

    It '<Command> refuses an empty -<Name>' -TestCases @(
        foreach ($Name in 'EventId', 'EventRecordId', 'ProviderName', 'Keywords', 'Level', 'UserId', 'StartTime', 'EndTime', 'TimePeriod', 'NamedDataFilter') {
            @{ Command = 'Get-EVXEvent'; Name = $Name; With = @{ Path = 'File'; MaxEvents = 1 } }
        }
        foreach ($Name in 'MachineName', 'EventId', 'ProviderName') { @{ Command = 'Get-EVXEvent'; Name = $Name; With = @{ LogName = 'System'; MaxEvents = 1 } } }
        foreach ($Name in 'Path', 'LogName', 'Type') { @{ Command = 'Get-EVXEvent'; Name = $Name; With = @{ MaxEvents = 1 } } }
        foreach ($Name in 'EventId', 'MachineName') { @{ Command = 'Watch-EVXEvent'; Name = $Name; With = @{ LogName = 'System'; MaxEvents = 1; TimeOut = [timespan]::FromSeconds(1) } } }
        foreach ($Name in 'MachineName', 'EventId') { @{ Command = 'Show-EVXEvent'; Name = $Name; With = @{ LogName = 'System'; MaxEvents = 1 } } }
        foreach ($Name in 'MachineName', 'EventId') { @{ Command = 'Export-EVXEvent'; Name = $Name; With = @{ LogName = 'System'; MaxEvents = 1; OutputPath = 'TestDrive:\never.evtx' } } }
        foreach ($Name in 'EventId', 'RecordId', 'ProviderName', 'UserId', 'Level', 'StartTime') { @{ Command = 'New-EVXFilter'; Name = $Name; With = @{} } }
        @{ Command = 'Test-EVXLog'; Name = 'MachineName'; With = @{ LogName = 'System' } }
        @{ Command = 'Get-EVXLog'; Name = 'MachineName'; With = @{ LogName = 'System' } }
        @{ Command = 'Get-EVXProvider'; Name = 'MachineName'; With = @{} }
    ) {
        # A parameter that doesn't exist or doesn't fit would also fail.
        (Get-Command $Command).Parameters.Keys | Should -Contain $Name
        $Arguments = @{ ErrorAction = 'Stop' }
        foreach ($Key in $With.Keys) { $Arguments[$Key] = if ($With[$Key] -eq 'File') { $File } else { $With[$Key] } }
        foreach ($Empty in @(, @()), $null) {
            $Arguments[$Name] = if ($Name -eq 'NamedDataFilter' -and $null -ne $Empty) { @{} } elseif ($null -eq $Empty) { $null } else { @() }
            $Thrown = { & $Command @Arguments } | Should -Throw -PassThru
            $Thrown.FullyQualifiedErrorId | Should -BeLike 'ParameterArgument*'
            "$Thrown" | Should -BeLike "*$Name*"
        }
    }

    It 'still excludes nothing with an empty exclusion' {
        @(Get-EVXEvent -Path $File -NamedDataExcludeFilter @{}).Count | Should -Be $Total
    }

    It 'refuses the unclear date <Date> in -Where' -TestCases @(@{ Date = '05/06/2026' }, @{ Date = '5.6.2026 08:00' }) {
        { Get-EVXEvent -Path $File -Type ServiceStartTypeChanged -Where ([scriptblock]::Create("`$_.TimeCreated -gt '$Date'")) -ErrorAction Stop } |
            Should -Throw "*accepts a date such as 2026-01-31*'$Date'*"
    }

    It 'refuses objects with a provider mixed with files or logs, whichever comes first' {
        $Provider = [pscustomobject]@{ ProviderName = 'Microsoft-Windows-Kernel-General' }
        $Saved = [pscustomobject]@{ Path = $File }
        { $Provider, $Saved | Get-EVXEvent -MaxEvents 200 -ErrorAction Stop } | Should -Throw '*separate commands*'
        { $Saved, $Provider | Get-EVXEvent -MaxEvents 200 -ErrorAction Stop } | Should -Throw '*separate commands*'
    }
}

Describe 'Get-EVXEvent compared with Get-WinEvent' {
    BeforeAll {
        function Get-Positions([scriptblock] $Read) {
            try { @(& $Read | ForEach-Object RecordId | Sort-Object) -join ',' } catch {
                if ($_.FullyQualifiedErrorId -like 'NoMatchingEventsFound*') { '' } else { throw }
            }
        }
    }

    # Conditions are made from events of the files, so that each one has something to find and something to leave out.
    It 'finds the same events in <Name> with Windows and with the portable reader' -TestCases @(
        @{ Name = 'NamedFilterExamples.evtx' }, @{ Name = 'ForwardedEvents-Literal-Sanitized.evtx' }, @{ Name = 'ForwardedEvents-ArrivalOrder.evtx' }
    ) {
        $File = Convert-Path (Join-Path $PSScriptRoot "..\..\Tests\Logs\$Name")
        $All = @(Get-WinEvent -Path $File -Oldest)
        $Picked = @($All[0], $All[[int] ($All.Count / 2)], $All[-1]) | Sort-Object RecordId -Unique
        $Compared = 0
        foreach ($Entry in $Picked) {
            # Get-WinEvent cuts times to whole seconds. Get-EVXEvent keeps the time as it was given.
            $Second = $Entry.TimeCreated.AddTicks( - ($Entry.TimeCreated.Ticks % [timespan]::TicksPerSecond))
            $Filters = @(
                @{ Id = $Entry.Id }
                @{ Id = $Entry.Id, 1 }
                @{ ProviderName = $Entry.ProviderName }
                @{ Id = $Entry.Id; SuppressHashFilter = @{ StartTime = $Second } }
                @{ StartTime = $Second }
                @{ EndTime = $Second }
                @{ StartTime = $Second.AddSeconds(1) }
                @{ StartTime = $Second; EndTime = $Second.AddSeconds(1) }
                if ($null -ne $Entry.Level) { @{ Level = [int] $Entry.Level } }
                if ($Entry.Keywords) { @{ Keywords = $Entry.Keywords } }
            )
            foreach ($Filter in $Filters) {
                # Windows PowerShell takes SuppressHashFilter for the name of a field.
                if ($Filter.SuppressHashFilter -and $PSEdition -eq 'Desktop') { continue }
                # A provider that isn't on this computer is an error of Get-WinEvent only.
                if ($Filter.ProviderName -and -not (Get-WinEvent -ListProvider $Filter.ProviderName -ErrorAction SilentlyContinue)) { continue }
                $Filter.Path = $File
                $Text = ($Filter.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join '; '
                $Expected = Get-Positions { Get-WinEvent -FilterHashtable $Filter -ErrorAction Stop }
                Get-Positions { Get-EVXEvent -FilterHashtable $Filter -ErrorAction Stop } | Should -Be $Expected -Because $Text
                # The portable reader refuses a condition on keywords.
                if (-not $Filter.SuppressHashFilter -and -not $Filter.Keywords) {
                    $Portable = @{ PortableEvtx = $true; ErrorAction = 'Stop' }
                    foreach ($Key in $Filter.Keys) { $Portable[$(if ($Key -eq 'Id') { 'EventId' } else { $Key })] = $Filter[$Key] }
                    Get-Positions { Get-EVXEvent @Portable } | Should -Be $Expected -Because "portable $Text"
                }
                $Compared++
            }
        }
        $Compared | Should -BeGreaterThan 7
    }

    It 'keeps the fraction of a second that Get-WinEvent drops' {
        $File = Convert-Path (Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx')
        $Last = Get-WinEvent -Path $File -MaxEvents 1
        $After = $Last.TimeCreated.AddMilliseconds(1)

        Get-EVXEvent -Path $File -StartTime $After | Should -BeNullOrEmpty
        Get-EVXEvent -Path $File -StartTime $After -PortableEvtx | Should -BeNullOrEmpty
        (Get-EVXEvent -Path $File -EndTime $Last.TimeCreated -MaxEvents 1).RecordId | Should -Be $Last.RecordId
    }
}
