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
        @{ Name = 'a filter object'; Parameters = { @{ LogName = 'System'; Filter = New-EVXFilter -EventId $Newest.Id -StartTime $Since } } }
        @{ Name = 'a provider'; Parameters = { @{ ProviderName = $Newest.ProviderName; StartTime = $Since } } }
    ) {
        $Splat = & $Parameters
        (Watch-EVXEvent @Splat -MaxEvents 1 -TimeOut 00:00:20).LogName | Should -Not -BeNullOrEmpty
    }

    It 'reports a log it cannot open and goes on with the others' {
        $Watched = Watch-EVXEvent -LogName 'EVX-Missing-Log', 'System' -EventId $Newest.Id -StartTime $Since -TimeOut 00:00:03 -ErrorVariable Failed -ErrorAction SilentlyContinue

        $Watched | Should -Not -BeNullOrEmpty
        $Failed | Should -HaveCount 1
        $Failed[0].CategoryInfo.Category | Should -Be 'ObjectNotFound'
        "$($Failed[0])" | Should -BeLike 'EVX-Missing-Log on * is not watched:*'
    }

    It 'ends quietly at its time limit' {
        Watch-EVXEvent -LogName System -EventId 65000 -TimeOut 00:00:01 -ErrorAction Stop | Should -BeNullOrEmpty
    }

    It 'does not accept what cannot be watched' {
        { Watch-EVXEvent -FilterHashtable @{ Path = 'C:\saved.evtx' } } | Should -Throw '*Get-EVXEvent*'
        { Watch-EVXEvent -FilterHashtable @{ LogName = 'System'; EndTime = Get-Date } } | Should -Throw '*EndTime*'
    }
}
