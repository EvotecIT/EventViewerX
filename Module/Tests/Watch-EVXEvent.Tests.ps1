Describe 'Watch-EVXEvent' {
    BeforeAll {
        $script:Newest = Get-EVXEvent -LogName System -MaxEvents 1
        $script:Since = $script:Newest.TimeCreated.AddSeconds(-1)
    }

    It 'returns the same objects as Get-EVXEvent to a variable' {
        $Read = Get-EVXEvent -LogName System -EventId $Newest.Id -StartTime $Since -Oldest -MaxEvents 1
        $Watched = Watch-EVXEvent -LogName System -EventId $Newest.Id -StartTime $Since -MaxEvents 1 -TimeOut 00:00:20

        $Watched.RecordId | Should -Be $Read.RecordId
        $Watched.Message | Should -BeExactly $Read.Message
    }

    It 'follows <Name>' -ForEach @(
        @{ Name = 'a hashtable'; Parameters = { @{ FilterHashtable = @{ LogName = 'System'; Id = $Newest.Id; StartTime = $Since } } } }
        @{ Name = 'a hashtable with exclusions'; Parameters = { @{ FilterHashtable = @{ LogName = 'System'; StartTime = $Since; SuppressHashFilter = @{ Id = 65000 } } } } }
        @{ Name = 'a wildcard with a provider pattern to leave out'; Parameters = { @{ FilterHashtable = @{ LogName = 'Syste?'; Id = $Newest.Id; StartTime = $Since; SuppressHashFilter = @{ ProviderName = 'EVX-No-Such-*' } } } } }
        @{ Name = 'every event so far'; Parameters = { @{ LogName = 'System'; EventId = $Newest.Id; TimePeriod = 'Everything' } } }
        @{ Name = 'a filter object'; Parameters = { @{ LogName = 'System'; Filter = New-EVXFilter -EventId $Newest.Id -StartTime $Since } } }
    ) {
        $Splat = & $Parameters
        $Watched = Watch-EVXEvent @Splat -MaxEvents 1 -TimeOut 00:00:20
        # An event that is already in the log, not one that arrived during the test.
        $Watched.RecordId | Should -BeGreaterThan 0
        $Watched.RecordId | Should -BeLessOrEqual $Newest.RecordId
    }

    It 'follows a provider and leaves out its analytic and debug logs' {
        # Windows refuses subscriptions to them. The Security log may also be refused, because it needs more rights.
        $null = Watch-EVXEvent -ProviderName Microsoft-Windows-Eventlog -EventId 65000 -TimeOut 00:00:02 -ErrorVariable Failed -ErrorAction SilentlyContinue

        "$Failed" | Should -Not -Match '/(Analytic|Debug)'

        # Another log beside the provider changes nothing about that.
        $null = Watch-EVXEvent -FilterHashtable @{ ProviderName = 'Microsoft-Windows-Eventlog'; Id = 65000 }, @{ LogName = 'System'; Id = 65000 } -TimeOut 00:00:02 -ErrorVariable Failed -ErrorAction SilentlyContinue
        "$Failed" | Should -Not -Match '/(Analytic|Debug)'
    }

    It 'says that a debug log cannot be watched when it is asked for' {
        $null = Watch-EVXEvent -LogName Microsoft-Windows-EventLog/Debug -TimeOut 00:00:20 -ErrorVariable Failed -ErrorAction SilentlyContinue

        "$Failed" | Should -BeLike '*Microsoft-Windows-EventLog/Debug on * is not watched: Windows can*'
    }

    It 'reports a log it cannot open and goes on with the others' {
        $Watched = Watch-EVXEvent -LogName 'EVX-Missing-Log', 'System' -EventId $Newest.Id -StartTime $Since -TimeOut 00:00:03 -ErrorVariable Failed -ErrorAction SilentlyContinue

        $Watched | Should -Not -BeNullOrEmpty
        $Failed | Should -HaveCount 1
        $Failed[0].CategoryInfo.Category | Should -Be 'ObjectNotFound'
        "$($Failed[0])" | Should -BeLike 'EVX-Missing-Log on * is not watched:*'
    }

    It 'keeps every hashtable that can be watched' {
        $Watched = Watch-EVXEvent -FilterHashtable @{ LogName = 'EVX-Missing-*' }, @{ LogName = 'System'; Id = $Newest.Id; StartTime = $Since } -TimeOut 00:00:03 -ErrorVariable Failed -ErrorAction SilentlyContinue

        $Watched | Should -Not -BeNullOrEmpty
        "$Failed" | Should -BeLike 'EVX-Missing-`* on * is not watched: No event log matches*'
    }

    It 'returns old events only for the hashtable that has a start time' {
        $Watched = Watch-EVXEvent -FilterHashtable @{ LogName = 'System'; Id = $Newest.Id; StartTime = $Since }, @{ LogName = 'Application' } -TimeOut 00:00:03

        $Watched.LogName | Should -Contain 'System'
        $Watched | Where-Object { $_.LogName -eq 'Application' -and $_.TimeCreated -lt $Since } | Should -BeNullOrEmpty
    }

    It 'leaves out providers that match a pattern' {
        $Suppressed = @{ LogName = 'System'; Id = $Newest.Id; StartTime = $Since; SuppressHashFilter = @{ ProviderName = '*' } }
        Watch-EVXEvent -FilterHashtable $Suppressed -TimeOut 00:00:03 -ErrorAction Stop | Should -BeNullOrEmpty
    }

    It 'ends quietly at its time limit' {
        Watch-EVXEvent -LogName System -EventId 65000 -TimeOut 1s -ErrorAction Stop | Should -BeNullOrEmpty
        { Watch-EVXEvent -LogName System -EventId 65000 -TimeOut 1 -ErrorAction Stop } | Should -Throw '*such as 30m*'
    }

    It 'does not accept what cannot be watched' {
        { Watch-EVXEvent -FilterHashtable @{ Path = 'C:\saved.evtx' } } | Should -Throw '*Get-EVXEvent*'
        { Watch-EVXEvent -FilterHashtable @{ LogName = 'System'; EndTime = Get-Date } } | Should -Throw '*EndTime*'
    }

    It 'refuses a read mode without what <Name> needs' -ForEach @(
        @{ Name = 'MessageRegex'; Extra = @{ MessageRegex = 'x' }; Expected = '*-MessageRegex requires*' }
        @{ Name = 'ExpandData'; Extra = @{ ExpandData = $true }; Expected = '*-ExpandData requires*' }
    ) {
        { Watch-EVXEvent -LogName Application -ReadMode Metadata @Extra -MaxEvents 1 -ErrorAction Stop } | Should -Throw $Expected
        { Watch-EVXEvent -Type OSCrash -ReadMode Metadata @Extra -MaxEvents 1 -ErrorAction Stop } | Should -Throw $Expected
    }

    It 'refuses a filter for other providers than -ProviderName' {
        $Filter = New-EVXFilter -ProviderName EventLog -EventId 7040
        { Watch-EVXEvent -ProviderName 'Service Control Manager' -Filter $Filter -MaxEvents 1 -TimeOut 00:00:05 -ErrorAction Stop } |
            Should -Throw '*Filter.ProviderNames*'
    }

    It 'refuses a condition on a message that is not read' {
        $Saved = Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx'
        { Get-EVXEvent -Path $Saved -Type ServiceStartTypeChanged -Where { $_.Message -eq '' } -ReadMode StructuredData -ErrorAction Stop } |
            Should -Throw '*-ReadMode must be StructuredDataAndMessage*'
        { Watch-EVXEvent -Type ServiceStartTypeChanged -Where { $_.Message -eq '' } -ReadMode StructuredData -MaxEvents 1 -ErrorAction Stop } |
            Should -Throw '*-ReadMode must be StructuredDataAndMessage*'
        @(Get-EVXEvent -Path $Saved -Type ServiceStartTypeChanged -Where { $_.Message -eq '' }) | Should -HaveCount 0
    }

    It 'refuses a read mode without the fields of typed events' {
        { Watch-EVXEvent -Type OSCrash -ReadMode Message -MaxEvents 1 -ErrorAction Stop } | Should -Throw '*Typed events need their fields*'
        $Saved = Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx'
        { Get-EVXEvent -Type ServiceStartTypeChanged -Path $Saved -ReadMode Message -ErrorAction Stop } | Should -Throw '*Typed events need their fields*'
    }
}
