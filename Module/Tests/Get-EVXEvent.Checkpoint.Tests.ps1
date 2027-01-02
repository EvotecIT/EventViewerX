Describe 'Get-EVXEvent checkpoint compatibility' {
    It 'uses collector targets when validating typed-filter checkpoint boundaries' {
        $Cmdlet = [PSEventViewer.CmdletGetEVXEvent]::new()
        $Cmdlet.Collector = @(' WEC01 ')
        $Cmdlet.MachineName = @('DIRECT01')
        $Method = $Cmdlet.GetType().GetMethod(
            'GetEffectiveCheckpointMachines',
            [Reflection.BindingFlags] 'Instance, NonPublic')

        $Machines = @($Method.Invoke($Cmdlet, $null))

        $Machines | Should -Be @('WEC01')
    }

    It 'continues from a saved key with outer spaces' {
        $Fixture = Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx'
        $CheckpointPath = Join-Path $TestDrive 'padded-key.json'
        $First = Get-EVXEvent -Path $Fixture -Oldest -MaxEvents 1 -ReadMode Metadata
        @{ ' Daily ' = [long] $First.RecordId; 'Daily' = [long] $First.RecordId } |
            ConvertTo-Json -Compress |
            Set-Content -LiteralPath $CheckpointPath -Encoding UTF8
        $Splat = @{ Path = $Fixture; Oldest = $true; RecordIdFile = $CheckpointPath; RecordIdKey = 'Daily'; ReadMode = 'Metadata'; WarningAction = 'SilentlyContinue' }

        $Next = @(Get-EVXEvent @Splat -MaxEvents 1)
        $AfterNext = @(Get-EVXEvent @Splat -MaxEvents 1)

        $Next[0].RecordId | Should -BeGreaterThan $First.RecordId
        $AfterNext[0].RecordId | Should -BeGreaterThan $Next[0].RecordId
    }

    It 'does not skip events of a saved log of several computers<Case>' -TestCases @(
        @{ Case = ''; Reader = @{} }
        @{ Case = ' in the portable reader'; Reader = @{ PortableEvtx = $true } }
    ) {
        # The record IDs are 1000, 50, 50 of another computer, and 1001.
        $Fixture = Join-Path $PSScriptRoot '..\..\Tests\Logs\ForwardedEvents-ArrivalOrder.evtx'
        $CheckpointPath = Join-Path $TestDrive "arrival$($Reader.Count).json"
        $Splat = @{ Path = $Fixture; RecordIdFile = $CheckpointPath; ReadMode = 'Metadata' } + $Reader

        { Get-EVXEvent @Splat -MaxEvents 1 -ErrorAction Stop } | Should -Throw '*events of several computers*'
        Test-Path -LiteralPath $CheckpointPath | Should -BeFalse

        # Version 5.1.0 saved this position. The two events after it were skipped.
        @{ Daily = 1000 } | ConvertTo-Json | Set-Content -LiteralPath $CheckpointPath -Encoding UTF8
        { Get-EVXEvent @Splat -RecordIdKey Daily -ErrorAction Stop } | Should -Throw '*events of several computers*'
        (Get-Content -LiteralPath $CheckpointPath -Raw | ConvertFrom-Json).Daily | Should -Be 1000
    }

    It 'continues a job when the name of another job starts the same way' {
        $Fixture = Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx'
        $CheckpointPath = Join-Path $TestDrive 'two-jobs.json'
        $Splat = @{ Path = $Fixture; RecordIdFile = $CheckpointPath; ReadMode = 'Metadata'; MaxEvents = 1 }
        $First = @(Get-EVXEvent @Splat -RecordIdKey 'Daily')
        $null = Get-EVXEvent @Splat -RecordIdKey 'Daily|Other'

        @(Get-EVXEvent @Splat -RecordIdKey 'Daily')[0].RecordId | Should -BeGreaterThan $First[0].RecordId
    }

    It 'continues a source that a reset left with spaces in its other saved key' {
        $Fixture = (Resolve-Path (Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx')).ProviderPath
        $Second = Join-Path $TestDrive 'second.evtx'
        Copy-Item -LiteralPath $Fixture -Destination $Second
        $CheckpointPath = Join-Path $TestDrive 'both-spellings.json'
        $Splat = @{ Path = $Fixture, $Second; Oldest = $true; RecordIdFile = $CheckpointPath; RecordIdKey = 'Daily'; ReadMode = 'Metadata'; WarningAction = 'SilentlyContinue' }
        $null = Get-EVXEvent @Splat -MaxEvents 4
        # Version 5.0.0 kept each spelling, and reset only the one without spaces.
        $StatePath = [EventViewerX.EventCheckpointStore]::GetStateFilePath($CheckpointPath)
        $State = Get-Content -LiteralPath $StatePath -Raw | ConvertFrom-Json
        $Both = [ordered] @{}
        foreach ($Entry in $State.Checkpoints.PSObject.Properties) {
            $Entry.Value.GenerationId = [string] [guid]::NewGuid()
            $Both[($Entry.Name -replace '^Daily\|', 'Daily |')] = @{ RecordId = 1; GenerationId = [string] [guid]::Empty }
            $Both[$Entry.Name] = $Entry.Value
        }
        @{ Version = 1; Checkpoints = $Both } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $StatePath -Encoding UTF8
        $Before = [EventViewerX.EventCheckpointStore]::Load($CheckpointPath).Records

        $Next = @(Get-EVXEvent @Splat -MaxEvents 4)
        $After = [EventViewerX.EventCheckpointStore]::Load($CheckpointPath).Records

        $Before.Count | Should -BeGreaterThan 0
        ($Next.RecordId | Measure-Object -Minimum).Minimum | Should -BeGreaterThan ($Before.Values | Measure-Object -Minimum).Minimum
        ($After.Values | Measure-Object -Sum).Sum | Should -BeGreaterThan ($Before.Values | Measure-Object -Sum).Sum
    }

    It 'continues the files that are left, and a damaged one later' {
        $Fixture = (Resolve-Path (Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx')).ProviderPath
        $Folder = New-Item -ItemType Directory -Path (Join-Path $TestDrive 'changing')
        foreach ($Name in 'a.evtx', 'b.evtx') { Copy-Item -LiteralPath $Fixture -Destination (Join-Path $Folder $Name) }
        $Splat = @{ Path = (Join-Path $Folder 'a.evtx'), (Join-Path $Folder 'b.evtx'); RecordIdFile = (Join-Path $TestDrive 'changing.json'); RecordIdKey = 'Files'; ReadMode = 'Metadata'; WarningAction = 'SilentlyContinue' }
        $All = @(Get-EVXEvent @Splat)
        $All.Count | Should -BeGreaterThan 0

        [IO.File]::WriteAllBytes((Join-Path $Folder 'b.evtx'), [byte[]]::new(70000))
        @(Get-EVXEvent @Splat -ErrorAction SilentlyContinue -ErrorVariable Problems).Count | Should -Be 0
        @($Problems).Count | Should -BeGreaterThan 0

        Copy-Item -LiteralPath $Fixture -Destination (Join-Path $Folder 'b.evtx') -Force
        @(Get-EVXEvent @Splat).Count | Should -Be 0

        $Splat.Path = Join-Path $Folder 'a.evtx'
        @(Get-EVXEvent @Splat).Count | Should -Be 0
    }

    It 'continues a file with a filter that already needs every condition<Case>' -TestCases @(
        @{ Case = ''; Reader = @{} }
        @{ Case = ' in the portable reader'; Reader = @{ PortableEvtx = $true } }
    ) {
        $Fixture = Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx'
        $Ids = @(Get-EVXEvent -Path $Fixture -ReadMode Metadata | Select-Object -ExpandProperty Id -Unique -First 1) + (60001..60021)
        $Splat = @{ Path = $Fixture; Id = $Ids; RecordIdFile = (Join-Path $TestDrive "full$($Reader.Count).json"); ReadMode = 'Metadata' } + $Reader

        @(Get-EVXEvent @Splat).Count | Should -BeGreaterThan 0
        @(Get-EVXEvent @Splat -ErrorAction Stop).Count | Should -Be 0
    }

    It 'saves a position for a filter object with field values' {
        $Fixture = Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx'
        $Filter = New-EVXFilter -NamedDataFilter @{ param1 = 'Nobody' }

        { Get-EVXEvent -Path $Fixture -Filter $Filter -RecordIdFile (Join-Path $TestDrive 'named.json') -ErrorAction Stop } | Should -Not -Throw
    }

    It 'keeps a stricter typed record boundary when the checkpoint is empty or lower' {
        $Fixture = Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx'
        $CheckpointPath = Join-Path $TestDrive 'typed-filter-boundary.json'
        $First = Get-EVXEvent `
            -Path $Fixture `
            -Oldest `
            -MaxEvents 1 `
            -ReadMode Metadata
        if (-not $First -or -not $First.RecordId) {
            Set-ItResult -Skipped -Because 'The fixture had no checkpointable event.'
            return
        }
        $Filter = New-EVXFilter
        $Filter.MinimumRecordIdExclusive = [long]::MaxValue

        $WithoutSavedCheckpoint = @(
            Get-EVXEvent `
                -Path $Fixture `
                -Filter $Filter `
                -RecordIdFile $CheckpointPath `
                -RecordIdKey 'typed-boundary' `
                -ReadMode Metadata
        )
        @{ 'typed-boundary' = [long] $First.RecordId } |
            ConvertTo-Json -Compress |
            Set-Content -LiteralPath $CheckpointPath -Encoding UTF8
        $WithLowerSavedCheckpoint = @(
            Get-EVXEvent `
                -Path $Fixture `
                -Filter $Filter `
                -RecordIdFile $CheckpointPath `
                -RecordIdKey 'typed-boundary' `
                -ReadMode Metadata
        )

        $WithoutSavedCheckpoint | Should -BeNullOrEmpty
        $WithLowerSavedCheckpoint | Should -BeNullOrEmpty
    }

    It 'preserves SuppressHashFilter for checkpointed channel queries' {
        $CheckpointPath = Join-Path $TestDrive 'suppressed-checkpoint.json'
        $Latest = Get-EVXEvent `
            -LogName System `
            -MaxEvents 1 `
            -ReadMode Metadata
        if (-not $Latest) {
            Set-ItResult -Skipped -Because 'The System event log contained no events.'
            return
        }

        $Events = @(
            Get-EVXEvent `
                -FilterHashtable @{
                    LogName = 'System'
                    StartTime = $Latest.TimeCreated.AddSeconds(-1)
                    EndTime = $Latest.TimeCreated.AddSeconds(1)
                    SuppressHashFilter = @{
                        Id = $Latest.Id
                    }
                } `
                -RecordIdFile $CheckpointPath `
                -RecordIdKey 'suppressed' `
                -MaxEvents 10 `
                -ReadMode Metadata
        )

        $Events.Id | Should -Not -Contain $Latest.Id
    }

    It 'uses each offline file path as its multi-source checkpoint identity' {
        $Fixture = Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx'
        $FirstPath = Join-Path $TestDrive 'first.evtx'
        $SecondPath = Join-Path $TestDrive 'second.evtx'
        Copy-Item -LiteralPath $Fixture -Destination $FirstPath
        Copy-Item -LiteralPath $Fixture -Destination $SecondPath
        $FirstPath = [IO.Path]::GetFullPath($FirstPath)
        $SecondPath = [IO.Path]::GetFullPath($SecondPath)
        $CheckpointPath = Join-Path $TestDrive 'multi-file-checkpoint.json'
        $Checkpoint = @{}
        $Checkpoint["multi-file|$FirstPath|$FirstPath"] = [long]::MaxValue
        $Checkpoint["multi-file|$SecondPath|$SecondPath"] = [long]::MaxValue
        $Checkpoint | ConvertTo-Json -Compress |
            Set-Content -LiteralPath $CheckpointPath -Encoding UTF8

        $Events = @(
            Get-EVXEvent `
                -Path $FirstPath, $SecondPath `
                -RecordIdFile $CheckpointPath `
                -RecordIdKey 'multi-file' `
                -MaxEvents 2 `
                -ReadMode Metadata `
                -WarningAction SilentlyContinue
        )

        $Events.Count | Should -Be 2
        foreach ($Event in $Events) {
            $Event.RecordId | Should -BeLessThan ([long]::MaxValue)
        }
    }

    It 'uses each FilterXml channel as its checkpoint identity' {
        $System = Get-EVXEvent -LogName System -MaxEvents 1 -ReadMode Metadata |
            Select-Object -First 1
        $Application = Get-EVXEvent -LogName Application -MaxEvents 1 -ReadMode Metadata |
            Select-Object -First 1
        if (-not $System -or -not $Application) {
            Set-ItResult -Skipped -Because 'System and Application both require one checkpointable event.'
            return
        }

        [xml] $Query = @"
<QueryList>
  <Query Id="0" Path="System">
    <Select Path="System">*[System[EventRecordID=$($System.RecordId)]]</Select>
  </Query>
  <Query Id="1" Path="Application">
    <Select Path="Application">*[System[EventRecordID=$($Application.RecordId)]]</Select>
  </Query>
</QueryList>
"@
        $CheckpointPath = Join-Path $TestDrive 'filterxml-channels.json'

        $Events = @(
            Get-EVXEvent `
                -FilterXml $Query `
                -RecordIdFile $CheckpointPath `
                -RecordIdKey 'filterxml-channels' `
                -MaxEvents 2 `
                -ReadMode Metadata
        )

        $Events.Count | Should -Be 2
        $Persisted = Get-Content -LiteralPath $CheckpointPath -Raw |
            ConvertFrom-Json
        $Keys = @($Persisted.PSObject.Properties.Name)
        @($Keys | Where-Object { $_ -like 'filterxml-channels|*|System' }).Count |
            Should -Be 1
        @($Keys | Where-Object { $_ -like 'filterxml-channels|*|Application' }).Count |
            Should -Be 1
    }

    It 'applies FilterXml checkpoints before the native scan limit' {
        [xml] $Query = @'
<QueryList>
  <Query Id="0" Path="System">
    <Select Path="System">*</Select>
  </Query>
</QueryList>
'@
        $CheckpointPath = Join-Path $TestDrive 'filterxml-scan-limit.json'

        $First = @(
            Get-EVXEvent `
                -FilterXml $Query `
                -RecordIdFile $CheckpointPath `
                -RecordIdKey 'filterxml-scan-limit' `
                -MaxEventsScanned 1 `
                -ReadMode Metadata
        )
        $Second = @(
            Get-EVXEvent `
                -FilterXml $Query `
                -RecordIdFile $CheckpointPath `
                -RecordIdKey 'filterxml-scan-limit' `
                -MaxEventsScanned 1 `
                -ReadMode Metadata
        )
        if ($First.Count -eq 0 -or $Second.Count -eq 0) {
            Set-ItResult -Skipped -Because 'The System event log did not contain two checkpointable events.'
            return
        }

        [long] $Second[0].RecordId |
            Should -BeGreaterThan ([long] $First[0].RecordId)
    }

    It 'honors legacy default keys instead of replaying records after upgrade' {
        $Latest = Get-EVXEvent -LogName System -MaxEvents 1 -ReadMode Metadata | Select-Object -First 1
        if (-not $Latest -or -not $Latest.RecordId) {
            Set-ItResult -Skipped -Because 'The System event log contained no checkpointable events.'
            return
        }

        $CheckpointPath = Join-Path $TestDrive 'legacy-checkpoint.json'
        $LegacyCheckpoint = @{ 'System|' = [long] $Latest.RecordId } | ConvertTo-Json -Compress
        Set-Content -LiteralPath $CheckpointPath -Value $LegacyCheckpoint -Encoding UTF8

        $Events = @(Get-EVXEvent -LogName System -RecordIdFile $CheckpointPath -MaxEvents 1 -MaxEventsScanned 5 -ReadMode Metadata)

        @($Events | Where-Object { $_.RecordId -le $Latest.RecordId }) | Should -BeNullOrEmpty
    }

    It 'does not restore a legacy checkpoint over an authoritative default-key tombstone' {
        $CheckpointPath = Join-Path $TestDrive 'legacy-tombstone.json'
        @{ 'System|' = 0L } | ConvertTo-Json -Compress |
            Set-Content -LiteralPath $CheckpointPath -Encoding UTF8

        $Initial = @(Get-EVXEvent -LogName System -RecordIdFile $CheckpointPath -MaxEvents 1 -ReadMode Metadata)
        if ($Initial.Count -eq 0) {
            Set-ItResult -Skipped -Because 'The System event log contained no checkpointable events.'
            return
        }
        $State = Get-Content -LiteralPath ($CheckpointPath + '.state.json') -Raw | ConvertFrom-Json
        $DefaultKey = @($State.Checkpoints.PSObject.Properties.Name | Where-Object { $_ -ne 'System|' }) | Select-Object -First 1
        if (-not $DefaultKey) {
            Set-ItResult -Skipped -Because 'The default checkpoint key could not be identified.'
            return
        }

        Reset-EVXEventCheckpoint -Path $CheckpointPath -Key $DefaultKey -Confirm:$false
        @{ 'System|' = [long]::MaxValue } | ConvertTo-Json -Compress |
            Set-Content -LiteralPath $CheckpointPath -Encoding UTF8

        $AfterReset = @(Get-EVXEvent -LogName System -RecordIdFile $CheckpointPath -MaxEvents 1 -ReadMode Metadata -WarningAction SilentlyContinue)

        $AfterReset.Count | Should -Be 1
        [long] $AfterReset[0].RecordId | Should -BeLessThan ([long]::MaxValue)
    }

    It 'does not fan out an aggregate legacy checkpoint across event-type sources' {
        $Baseline = @(Get-EVXEvent -Type OSStartup -MaxEvents 1)
        if ($Baseline.Count -eq 0) {
            Set-ItResult -Skipped -Because 'The local logs contained no OSStartup event-type match.'
            return
        }

        $CheckpointPath = Join-Path $TestDrive 'aggregate-named-checkpoint.json'
        @{ aggregate = [long]::MaxValue } | ConvertTo-Json -Compress |
            Set-Content -LiteralPath $CheckpointPath -Encoding UTF8

        $Events = @(Get-EVXEvent -Type OSStartup -RecordIdFile $CheckpointPath -RecordIdKey aggregate -MaxEvents 1)

        $Events.Count | Should -Be 1
    }

    It 'derives source-specific checkpoint keys from reusable typed filters' {
        $Filter = New-EVXFilter -Type OSStartup
        $Filter.Use($Filter.Fields.EventId.IsNotNull())
        $Baseline = @(Get-EVXEvent -Filter $Filter -MaxEvents 1)
        if ($Baseline.Count -eq 0) {
            Set-ItResult -Skipped -Because 'The local logs contained no OSStartup event-type match.'
            return
        }

        $CheckpointPath = Join-Path $TestDrive 'typed-filter-checkpoint.json'
        $Events = @(Get-EVXEvent `
                -Filter $Filter `
                -RecordIdFile $CheckpointPath `
                -RecordIdKey 'typed-filter' `
                -MaxEvents 1)

        $Events.Count | Should -Be 1
        $Persisted = Get-Content -LiteralPath $CheckpointPath -Raw |
            ConvertFrom-Json
        $Keys = @($Persisted.PSObject.Properties.Name)
        @($Keys | Where-Object { $_ -like 'typed-filter|*|System' }).Count |
            Should -Be 1
        $Keys | Should -Not -Contain 'typed-filter'
    }

    It 'keeps a checkpoint for each log that a preset reads' {
        if (-not @(Get-EVXEvent -Preset RestartHistory -MaxEvents 1)) {
            Set-ItResult -Skipped -Because 'The local logs contained no event of the preset.'
            return
        }
        $CheckpointPath = Join-Path $TestDrive 'preset-checkpoint.json'

        $null = Get-EVXEvent -Preset RestartHistory -RecordIdFile $CheckpointPath -RecordIdKey 'preset' -MaxEvents 1

        $Keys = @((Get-Content -LiteralPath $CheckpointPath -Raw | ConvertFrom-Json).PSObject.Properties.Name)
        @($Keys -like 'preset|*|System').Count | Should -Be 1
        $Keys | Should -Not -Contain 'preset'
    }

    It 'returns events of the other computers when one cannot be read and no checkpoint is used' {
        $Events = @(Get-EVXEvent -ProviderName Microsoft-Windows-Kernel-General -MachineName localhost, evx-missing.invalid `
                -ContinueOnError -MaxEvents 2 -ErrorAction SilentlyContinue -WarningAction SilentlyContinue)

        $Events.Count | Should -Be 2
    }

    It 'uses the same checkpoint layout for equivalent duplicate targets' {
        $CheckpointPath = Join-Path $TestDrive 'normalized-target-checkpoint.json'
        $First = @(Get-EVXEvent -LogName System -MachineName $env:COMPUTERNAME -RecordIdFile $CheckpointPath -RecordIdKey normalized -MaxEvents 1 -ReadMode Metadata)
        $Second = @(Get-EVXEvent -LogName System -MachineName $env:COMPUTERNAME, $env:COMPUTERNAME.ToLowerInvariant() -RecordIdFile $CheckpointPath -RecordIdKey normalized -MaxEvents 1 -ReadMode Metadata)
        if ($First.Count -eq 0 -or $Second.Count -eq 0) {
            Set-ItResult -Skipped -Because 'The System event log did not contain two checkpointable events.'
            return
        }

        [long] $Second[0].RecordId | Should -BeGreaterThan ([long] $First[0].RecordId)
        $Persisted = Get-Content -LiteralPath $CheckpointPath -Raw | ConvertFrom-Json
        @($Persisted.PSObject.Properties.Name) | Should -Contain normalized
        @($Persisted.PSObject.Properties.Name | Where-Object { $_ -like 'normalized|*' }) | Should -BeNullOrEmpty
    }

    It 'derives explicit checkpoint keys for pipeline-bound log sources' {
        $CheckpointPath = Join-Path $TestDrive 'pipeline-source-checkpoint.json'
        $Events = @(
            'System', 'Application' |
                Get-EVXEvent `
                    -RecordIdFile $CheckpointPath `
                    -RecordIdKey 'pipeline-sources' `
                    -MaxEvents 1 `
                    -ReadMode Metadata
        )
        if ($Events.Count -lt 2) {
            Set-ItResult -Skipped -Because 'The System and Application logs did not both contain a checkpointable event.'
            return
        }

        $Persisted = Get-Content -LiteralPath $CheckpointPath -Raw |
            ConvertFrom-Json
        $Keys = @($Persisted.PSObject.Properties.Name)
        @($Keys | Where-Object { $_ -like 'pipeline-sources|*|System' }).Count |
            Should -Be 1
        @($Keys | Where-Object { $_ -like 'pipeline-sources|*|Application' }).Count |
            Should -Be 1
        $Keys | Should -Not -Contain 'pipeline-sources'
    }

    It 'advances the checkpoint for scanned records rejected by MessageRegex' {
        $CheckpointPath = Join-Path $TestDrive 'filtered-progress-checkpoint.json'

        $Events = @(Get-EVXEvent -LogName System -RecordIdFile $CheckpointPath -RecordIdKey 'filtered-progress' -MessageRegex '(?!)' -MaxEventsScanned 1 -ReadMode Message)

        $Events | Should -BeNullOrEmpty
        Test-Path -LiteralPath $CheckpointPath | Should -BeTrue
        $Checkpoint = Get-Content -LiteralPath $CheckpointPath -Raw | ConvertFrom-Json
        [long] $Checkpoint.'filtered-progress' | Should -BeGreaterThan 0
    }

    It 'restarts a checkpoint when the current log record IDs are lower after reset or replacement' {
        $CheckpointPath = Join-Path $TestDrive 'reset-checkpoint.json'
        @{ 'reset-proof' = [long]::MaxValue } | ConvertTo-Json -Compress |
            Set-Content -LiteralPath $CheckpointPath -Encoding UTF8

        $Events = @(Get-EVXEvent -LogName System -RecordIdFile $CheckpointPath -RecordIdKey 'reset-proof' -MaxEvents 1 -ReadMode Metadata -WarningAction SilentlyContinue)

        $Events.Count | Should -Be 1
        $Events[0].RecordId | Should -BeLessThan ([long]::MaxValue)
        $Persisted = Get-Content -LiteralPath $CheckpointPath -Raw | ConvertFrom-Json
        [long] $Persisted.'reset-proof' | Should -Be ([long] $Events[0].RecordId)
    }

    It 'uses distinct default checkpoints for distinct filtered queries' {
        $CheckpointPath = Join-Path $TestDrive 'filter-identities.json'

        $null = @(Get-EVXEvent -LogName System -RecordIdFile $CheckpointPath -MessageRegex '(?!)' -MaxEventsScanned 1 -ReadMode Message)
        $null = @(Get-EVXEvent -LogName System -RecordIdFile $CheckpointPath -MessageRegex '.*' -MaxEventsScanned 1 -ReadMode Message)

        $Persisted = Get-Content -LiteralPath $CheckpointPath -Raw | ConvertFrom-Json
        @($Persisted.PSObject.Properties).Count | Should -Be 2
    }

    It 'uses distinct default checkpoints for distinct fallback message cultures' {
        $CheckpointPath = Join-Path $TestDrive 'fallback-culture-identities.json'

        $null = @(
            Get-EVXEvent `
                -LogName System `
                -RecordIdFile $CheckpointPath `
                -MessageRegex '(?!)' `
                -MessageCulture en-US `
                -FallbackMessageCulture pl-PL `
                -MaxEventsScanned 1 `
                -ReadMode Message
        )
        $null = @(
            Get-EVXEvent `
                -LogName System `
                -RecordIdFile $CheckpointPath `
                -MessageRegex '(?!)' `
                -MessageCulture en-US `
                -FallbackMessageCulture de-DE `
                -MaxEventsScanned 1 `
                -ReadMode Message
        )

        $Persisted = Get-Content -LiteralPath $CheckpointPath -Raw |
            ConvertFrom-Json
        @($Persisted.PSObject.Properties).Count | Should -Be 2
    }

    It 'advances capped polling through a contiguous oldest-first prefix' {
        $CheckpointPath = Join-Path $TestDrive 'contiguous-checkpoint.json'

        $First = @(Get-EVXEvent -LogName System -RecordIdFile $CheckpointPath -RecordIdKey 'contiguous' -MaxEvents 1 -ReadMode Metadata)
        $Second = @(Get-EVXEvent -LogName System -RecordIdFile $CheckpointPath -RecordIdKey 'contiguous' -MaxEvents 1 -ReadMode Metadata)
        if ($First.Count -eq 0 -or $Second.Count -eq 0) {
            Set-ItResult -Skipped -Because 'The System event log did not contain two checkpointable events.'
            return
        }

        [long] $Second[0].RecordId | Should -BeGreaterThan ([long] $First[0].RecordId)
        $Persisted = Get-Content -LiteralPath $CheckpointPath -Raw | ConvertFrom-Json
        [long] $Persisted.contiguous | Should -Be ([long] $Second[0].RecordId)
    }

    It 'keeps a contiguous checkpoint across more than 22 native event-id chunks' {
        $Recent = @(Get-EVXEvent -LogName System -MaxEvents 500 -ReadMode Metadata)
        $PopularIds = @($Recent | Group-Object -Property Id | Sort-Object -Property Count -Descending | Select-Object -First 2 -ExpandProperty Name)
        if ($PopularIds.Count -lt 2) {
            Set-ItResult -Skipped -Because 'The System log did not contain two event IDs for a chunked checkpoint proof.'
            return
        }

        $SparseIds = [Collections.Generic.List[int]]::new()
        $SeenIds = [Collections.Generic.HashSet[int]]::new()
        foreach ($PopularId in $PopularIds) {
            $Value = [int] $PopularId
            if ($SeenIds.Add($Value)) {
                $SparseIds.Add($Value)
            }
        }
        $Value = 30000
        while ($SparseIds.Count -lt 463) {
            if ($SeenIds.Add($Value)) {
                $SparseIds.Add($Value)
            }
            $Value++
        }

        $SparseIds.Count | Should -Be 463

        $CheckpointPath = Join-Path $TestDrive 'chunked-contiguous-checkpoint.json'
        $First = @(Get-EVXEvent -LogName System -EventId $SparseIds -RecordIdFile $CheckpointPath -RecordIdKey 'chunked-contiguous' -MaxEvents 2 -ReadMode Metadata)
        $Second = @(Get-EVXEvent -LogName System -EventId $SparseIds -RecordIdFile $CheckpointPath -RecordIdKey 'chunked-contiguous' -MaxEvents 2 -ReadMode Metadata)
        if ($First.Count -lt 2 -or $Second.Count -lt 2) {
            Set-ItResult -Skipped -Because 'The System log did not contain four events matching the chunked filter.'
            return
        }

        [long] ($Second | Measure-Object -Property RecordId -Minimum).Minimum |
            Should -BeGreaterThan ([long] ($First | Measure-Object -Property RecordId -Maximum).Maximum)
        $Persisted = Get-Content -LiteralPath $CheckpointPath -Raw | ConvertFrom-Json
        [long] $Persisted.'chunked-contiguous' | Should -Be ([long] ($Second | Measure-Object -Property RecordId -Maximum).Maximum)
    }

    It 'creates a missing checkpoint parent without retrying it as lock contention' {
        $CheckpointPath = Join-Path $TestDrive 'missing\parent\checkpoint.json'
        $Elapsed = Measure-Command {
            $null = @(Get-EVXEvent -LogName System -RecordIdFile $CheckpointPath -RecordIdKey 'nested' -MaxEvents 1 -ReadMode Metadata)
        }

        Test-Path -LiteralPath $CheckpointPath | Should -BeTrue
        $Elapsed.TotalSeconds | Should -BeLessThan 5
    }

    It 'rejects corrupt checkpoint JSON instead of silently replaying the log' {
        $CheckpointPath = Join-Path $TestDrive 'corrupt-checkpoint.json'
        Set-Content -LiteralPath $CheckpointPath -Value 'not-json' -Encoding UTF8

        { Get-EVXEvent -LogName System -RecordIdFile $CheckpointPath -MaxEvents 1 -ReadMode Metadata -ErrorAction Stop } |
            Should -Throw
    }

    It 'detects a replaced boundary even when the source has refilled above the checkpoint' {
        $CheckpointPath = Join-Path $TestDrive 'replaced-boundary-checkpoint.json'
        $Initial = @(Get-EVXEvent -LogName System -RecordIdFile $CheckpointPath -RecordIdKey 'replaced-boundary' -MaxEvents 3 -ReadMode Metadata)
        if ($Initial.Count -lt 3) {
            Set-ItResult -Skipped -Because 'The System event log did not contain three checkpointable events.'
            return
        }
        $PreviousBoundary = [long] $Initial[-1].RecordId

        $StatePath = $CheckpointPath + '.state.json'
        $State = Get-Content -LiteralPath $StatePath -Raw | ConvertFrom-Json
        $State.Checkpoints.'replaced-boundary'.BoundaryIdentity = 'SIMULATED-REPLACED-LOG-GENERATION'
        $State | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $StatePath -Encoding UTF8

        $AfterReplacement = @(Get-EVXEvent -LogName System -RecordIdFile $CheckpointPath -RecordIdKey 'replaced-boundary' -MaxEvents 1 -ReadMode Metadata -WarningAction SilentlyContinue)
        $AfterReplacement.Count | Should -Be 1
        [long] $AfterReplacement[0].RecordId | Should -BeLessThan $PreviousBoundary
    }

    It 'creates the same checkpoint boundary identity across read modes' {
        $Full = Get-EVXEvent -LogName System -MaxEvents 1 -ReadMode Full | Select-Object -First 1
        if (-not $Full -or -not $Full.RecordId) {
            Set-ItResult -Skipped -Because 'The System event log contained no checkpointable event.'
            return
        }

        $Metadata = Get-EVXEvent -LogName System -EventRecordId $Full.RecordId -MaxEvents 1 -ReadMode Metadata | Select-Object -First 1
        if (-not $Metadata) {
            Set-ItResult -Skipped -Because 'The selected System event aged out before it could be queried again.'
            return
        }

        [EventViewerX.EventCheckpointBoundaryIdentity]::Create($Full.PSObject.BaseObject) |
            Should -Be ([EventViewerX.EventCheckpointBoundaryIdentity]::Create($Metadata.PSObject.BaseObject))
    }
}

Describe 'Get-EVXEvent checkpoint used by two runs' {
    BeforeAll {
        $File = Convert-Path (Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx')
        $ModulePath = Convert-Path (Join-Path $PSScriptRoot '..\PSEventViewer.psd1')
    }

    It 'refuses the second run with the same key until the first one has ended' {
        $Checkpoint = Join-Path $TestDrive 'two-runs.json'
        $script:Refused = $null
        $script:Other = 0
        $First = @(Get-EVXEvent -Path $File -RecordIdFile $Checkpoint -RecordIdKey job -MaxEvents 3 | ForEach-Object {
                if (-not $script:Refused) {
                    try { Get-EVXEvent -Path $File -RecordIdFile $Checkpoint -RecordIdKey ' JOB ' -ErrorAction Stop } catch { $script:Refused = "$_" }
                    $script:Other = @(Get-EVXEvent -Path $File -RecordIdFile $Checkpoint -RecordIdKey other -MaxEvents 2).Count
                }
                $_
            })

        $First.Count | Should -Be 3
        $script:Refused | Should -BeLike '*Another run*two-runs.json*'
        $script:Other | Should -Be 2
        (Get-EVXEvent -Path $File -RecordIdFile $Checkpoint -RecordIdKey job -MaxEvents 1).RecordId | Should -BeGreaterThan $First[-1].RecordId
    }

    It 'can be used again after a run that was cut short or killed' {
        $Checkpoint = Join-Path $TestDrive 'killed.json'
        Get-EVXEvent -Path $File -RecordIdFile $Checkpoint -RecordIdKey job | Select-Object -First 1 | Should -Not -BeNullOrEmpty
        @(Get-EVXEvent -Path $File -RecordIdFile $Checkpoint -RecordIdKey job -MaxEvents 1).Count | Should -Be 1

        $Shell = (Get-Process -Id $PID).Path
        $Code = "Import-Module '$ModulePath' -WarningAction Ignore; Get-EVXEvent -Path '$File' -RecordIdFile '$Checkpoint' -RecordIdKey job | ForEach-Object { [Console]::Out.WriteLine('reading'); [Console]::Out.Flush(); Stop-Process -Id `$PID -Force }"
        $Script = Join-Path $TestDrive 'killed.ps1'
        Set-Content -LiteralPath $Script -Value $Code -Encoding UTF8
        # The word shows that the run had the checkpoint when it was killed.
        & $Shell -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $Script | Should -Contain 'reading'
        $LASTEXITCODE | Should -Not -Be 0

        @(Get-EVXEvent -Path $File -RecordIdFile $Checkpoint -RecordIdKey job -MaxEvents 1).Count | Should -Be 1
        Get-ChildItem $TestDrive -Filter '*.run' | Should -BeNullOrEmpty
    }
}
