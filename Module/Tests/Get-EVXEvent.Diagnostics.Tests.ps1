Describe 'Resolved event query plans and execution diagnostics' {
    It 'explains a populated checkpoint without reading or rewriting an invalid event file' {
        $path = Join-Path $TestDrive 'checkpoint-empty.evtx'
        $checkpoint = Join-Path $TestDrive 'explain-checkpoint.json'
        [IO.File]::WriteAllBytes($path, [byte[]] @())
        @{ 'explain-checkpoint' = [long] 7 } | ConvertTo-Json |
            Set-Content -LiteralPath $checkpoint -Encoding UTF8
        $before = [IO.File]::ReadAllText($checkpoint)
        $plan = Get-EVXEvent -Path $path -RecordIdFile $checkpoint -RecordIdKey 'explain-checkpoint' -Explain
        $plan.Sources.Count | Should -BeGreaterThan 0
        [IO.File]::ReadAllText($checkpoint) | Should -Be $before
    }

    It 'rejects offline wildcard suppression explanation before scanning event contents' {
        $path = Join-Path $TestDrive 'suppression-empty.evtx'
        [IO.File]::WriteAllBytes($path, [byte[]] @())
        { Get-EVXEvent -FilterHashtable @{ Path = $path; SuppressHashFilter = @{ ProviderName = 'Audit*' } } -Explain } |
            Should -Throw '*explicit provider names*'
    }
    It 'explains a raw channel query with consumer result and scan limits' {
        $plan = Get-EVXEvent -LogName System -MaxEvents 3 -MaxEventsScanned 10 -Explain
        $plan.Sources.Count | Should -BeGreaterThan 0
        $plan.ResultLimit | Should -Be 3
        $plan.CandidateLimit | Should -Be 10
    }
    It 'explains a typed query without requiring a predicate' {
        $plan = Get-EVXEvent -Type OSStartup -ReadMode StructuredData -MaxEvents 3 -MaxEventsScanned 10 -Explain
        $plan | Should -BeOfType ([EventViewerX.EventQueryExplanation])
        $plan.Sources.Count | Should -BeGreaterThan 0
        $plan.ManagedStages[0] | Should -Match 'Typed projection'
        $plan.ResultLimit | Should -Be 3
        $plan.CandidateLimit | Should -Be 10
    }

    It 'explains native file queries without reading event contents or requiring Where' {
        $emptyFile = Join-Path $TestDrive 'empty.evtx'
        [IO.File]::WriteAllBytes($emptyFile, [byte[]] @())
        $plan = Get-EVXEvent -Path $emptyFile -EventId 1 -MaxEvents 10 -ReadMode Metadata -Oldest -Explain
        $plan | Should -BeOfType ([EventViewerX.EventQueryExplanation])
        $plan.Sources | Should -HaveCount 1
        $plan.Sources[0].Source | Should -Be $emptyFile
        $plan.Sources[0].NativeFilter | Should -Match 'EventID'
        $plan.Sources[0].ReadMode | Should -Be ([EventViewerX.EventReadMode]::Metadata)
        $plan.Oldest | Should -BeTrue
    }

    It 'reports native reads rejected by a managed message filter' {
        $info = $null
        $path = Join-Path $PSScriptRoot '..\..\Tests\Logs/NamedFilterExamples.evtx'
        $events = @(Get-EVXEvent -Path $path -ReadMode Message -MaxEventsScanned 3 `
            -MessageRegex 'EVX-Test-No-Matching-Message-854291' -ExecutionInfo ([ref] $info))
        $events | Should -HaveCount 0
        $info.NativeEventsRead | Should -Be 3
        $info.ManagedRejections | Should -Be 3
        $info.EventsEmitted | Should -Be 0
        $info.SourceFailures | Should -Be 0
    }

    It 'says whether MaxEvents left out typed events' -ForEach @(
        @{ Source = 'Type' }
        @{ Source = 'Definition' }
    ) {
        $path = Join-Path $PSScriptRoot '..\..\Tests\Logs/NamedFilterExamples.evtx'
        $query = if ($Source -eq 'Type') { @{ Type = 'ServiceStartTypeChanged' } } else {
            $definitionPath = Join-Path $TestDrive 'services.json'
            @{
                Name = 'Services'; Sources = @(@{ LogName = 'System'; EventIds = @(7040); ProviderNames = @('Service Control Manager') })
                Fields = @(@{ Name = 'ServiceName'; Source = 'Data'; SourceName = 'param1' })
            } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $definitionPath -Encoding UTF8
            @{ Definition = $definitionPath }
        }
        foreach ($case in @{ Limit = 2; Left = $true }, @{ Limit = 184; Left = $false }) {
            $info = $null
            $checkpoint = Join-Path $TestDrive "$Source$($case.Limit).json"
            $events = @(Get-EVXEvent @query -Path $path -MaxEvents $case.Limit -Oldest -RecordIdFile $checkpoint -ExecutionInfo ([ref] $info))
            $events | Should -HaveCount $case.Limit
            $info.ResultLimitReached | Should -Be $case.Left
            # The event that was only looked at is the first one of the next run.
            $next = @(Get-EVXEvent @query -Path $path -MaxEvents 1 -Oldest -RecordIdFile $checkpoint)
            if ($case.Left) { $next[0].SourceEvent.RecordId | Should -BeGreaterThan $events[-1].SourceEvent.RecordId } else { $next | Should -HaveCount 0 }
            $all = @(Get-EVXEvent @query -Path $path -MaxEvents 3 -Oldest)
            if ($case.Left) { $next[0].SourceEvent.RecordId | Should -Be $all[2].SourceEvent.RecordId }
        }
    }

    It 'reports the accepted event when a downstream command stops early' {
        $info = $null
        $path = Join-Path $PSScriptRoot '..\..\Tests\Logs/NamedFilterExamples.evtx'
        $events = @(Get-EVXEvent -Path $path -ReadMode Metadata -ExecutionInfo ([ref] $info) | Select-Object -First 1)
        $events | Should -HaveCount 1
        $info.EventsEmitted | Should -Be 1
        $info.ManagedRejections | Should -Be 0
        $info.Completed | Should -BeFalse
    }

    It 'reads the other logs when one of them is a debug log and says how to read that one' {
        $events = @(Get-EVXEvent -LogName System, 'Microsoft-Windows-TaskScheduler/Debug' -MaxEvents 2 -ErrorVariable failed -ErrorAction SilentlyContinue)
        $events | Should -HaveCount 2
        "$failed" | Should -BeLike 'Microsoft-Windows-TaskScheduler/Debug could not be read:*Use -Oldest.'
    }
}
