Describe 'Event analysis PowerShell surface' {
    It 'warns when events were read without the fields that rules need' {
        $file = Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx'

        $null = Get-EVXEvent -Path $file -MaxEvents 2 | Invoke-EVXDetection -WarningVariable without -WarningAction SilentlyContinue
        $null = [EventViewerX.EventTypeRecord]::new((Get-EVXEvent -Path $file -MaxEvents 1)) | Invoke-EVXDetection -WarningVariable typed -WarningAction SilentlyContinue
        $null = Get-EVXEvent -Path $file -MaxEvents 2 -ReadMode StructuredDataAndMessage | Invoke-EVXDetection -WarningVariable with -WarningAction SilentlyContinue

        @($without) | Should -HaveCount 1
        "$without" | Should -BeLike '*-ReadMode StructuredDataAndMessage*'
        @($typed) | Should -HaveCount 1
        @($with) | Should -HaveCount 0
    }

    It 'does not run the built-in packs in place of an empty rule list' {
        { Invoke-EVXDetection -Rule @() -Explain } | Should -Throw -ExpectedMessage '*no detection rule*'
        (Invoke-EVXDetection -Rule @() -IncludeBuiltIn -Explain).Rules.Count | Should -BeGreaterThan 0
    }

    It 'accepts typed and custom Get-EVXEvent records through the detection pipeline' {
        $Fixture = Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx'
        $Raw = Get-EVXEvent -Path $Fixture -Oldest -MaxEvents 1
        $Typed = [EventViewerX.EventTypeRecord]::new($Raw)
        $DefinitionPath = Join-Path $TestDrive 'pipeline-definition.json'
        @{
            Name = 'ServiceStartTypeChange'
            Sources = @(@{
                    LogName = 'System'
                    EventIds = @(7040)
                    ProviderNames = @('Service Control Manager')
                })
            Fields = @(@{
                    Name = 'ServiceName'
                    Source = 'Data'
                    SourceName = 'param1'
                })
        } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $DefinitionPath -Encoding UTF8
        $Custom = Get-EVXEvent -Definition $DefinitionPath -Path $Fixture -Oldest -MaxEvents 1

        { $null = @($Typed | Invoke-EVXDetection -ErrorAction Stop) } | Should -Not -Throw
        { $null = @($Custom | Invoke-EVXDetection -ErrorAction Stop) } | Should -Not -Throw
        # Fails before the connection when the record type is not supported.
        { $Raw, $Typed, $Custom | Send-EVXEvent -SyslogServer 'localhost' -WhatIf -ErrorAction Stop } | Should -Not -Throw
    }

    It 'refuses to count <Field> of events that were read without it' -ForEach @(
        @{ Field = 'param1'; Without = 'Message'; With = 'StructuredData'; Expected = 10 }
        @{ Field = 'Message'; Without = 'StructuredData'; With = 'Message'; Expected = 14 }
    ) {
        $Fixture = Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx'
        { Get-EVXEvent -Path $Fixture -ReadMode $Without | Measure-EVXEvent -Measure "DistinctCount:${Field}:Values" -ErrorAction Stop } |
            Should -Throw "*'$Field'*-ReadMode*"
        $Result = Get-EVXEvent -Path $Fixture -ReadMode $With | Measure-EVXEvent -Measure "DistinctCount:${Field}:Values"
        $Result.Rows[0].Measures['Values'] | Should -Be $Expected
    }

    It 'accepts mixed string and hashtable measures through the pipeline' {
        $Schema = [EventViewerX.Reporting.EventReportSectionSchema]::new()
        $Schema.Name = 'Generic'
        $Schema.DisplayName = 'Events'
        $Schema.Kind = [EventViewerX.Reporting.EventReportSectionKind]::Generic
        $Rows = foreach ($Index in 1..2) {
            $Row = [EventViewerX.Reporting.EventReportRow]::new()
            $Row.Type = 'Generic'
            $Row.TimeCreated = [datetime]::SpecifyKind(
                [datetime] "2026-08-01T0$($Index):00:00",
                [DateTimeKind]::Utc)
            $Row.EventId = 4624
            $Row.RecordId = $Index
            $Row.Provider = 'Microsoft-Windows-Security-Auditing'
            $Row.SourceLog = 'Security'
            $Row.ContainerLog = 'Security'
            $Row.SourceComputer = "AD$Index"
            $Row.CollectorComputer = 'WEC1'
            $Row
        }
        $Report = [EventViewerX.Reporting.EventReportEngine]::CreateStored(
            [EventViewerX.Reporting.EventReportRow[]] $Rows,
            [EventViewerX.Reporting.EventReportSectionSchema[]] @($Schema))

        $Result = $Report | Measure-EVXEvent `
            -GroupBy Type `
            -Measure 'Count::Events', @{
                Operation  = 'DistinctCount'
                Field      = 'SourceComputer'
                OutputName = 'Sources'
            }

        $Result.IsComplete | Should -BeTrue
        $Result.InputRows | Should -Be 2
        $Result.Rows.Count | Should -Be 1
        $Result.Rows[0].Measures['Events'] | Should -Be 2
        $Result.Rows[0].Measures['Sources'] | Should -Be 2
    }

    It 'reads the unit of a rate as evx does' {
        $Events = Get-EVXEvent -Path (Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx') -ReadMode Metadata

        $Row = ($Events | Measure-EVXEvent -Bucket Month -Measure 'Rate::Day:24:00:00', 'Rate::Text:1d', 'Rate::Hour:1h', 'Rate::Default').Rows[0]

        $Row.Measures['Day'] | Should -Be $Row.Measures['Text']
        $Row.Measures['Default'] | Should -Be $Row.Measures['Hour']
        [math]::Round($Row.Measures['Day'] / $Row.Measures['Hour'], 6) | Should -Be 24
        { $Events | Measure-EVXEvent -Measure 'Rate::R:soon' -ErrorAction Stop } | Should -Throw '*accepts a time such as*'
    }

    It 'keeps occurrence grouping non-destructive for supplied events' {
        $Event = Get-EVXEvent `
            -Path (Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx') `
            -Oldest `
            -MaxEvents 1

        @($Event).Count | Should -Be 1

        $Result = $Event | Show-EVXEvent -DuplicateMode Transport -PassThru

        $Result | Should -BeOfType ([EventViewerX.Reporting.EventOccurrenceResult])
        $Result.Groups.Count | Should -Be 1
        $Result.Groups[0].Observations.Count | Should -Be 1
        $Result.Groups[0].Representative.RecordId | Should -Be $Event.RecordId
    }

    It 'retains direct source incompleteness in occurrence pass-through results' {
        $Result = Show-EVXEvent `
            -Path (Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx') `
            -Oldest `
            -MaxEvents 1 `
            -DuplicateMode Transport `
            -PassThru

        $Result | Should -BeOfType ([EventViewerX.Reporting.EventOccurrenceResult])
        $Result.IsComplete | Should -BeFalse
        $Result.ObservationsEvaluated | Should -Be 1
        $Result.Diagnostic | Should -Match 'source query was incomplete|MaxEvents'
    }

    It 'accepts report rows directly and keeps pipeline completeness unknown' {
        $Row = [EventViewerX.Reporting.EventReportRow]::new()
        $Row.Type = 'Generic'
        $Row.TimeCreated = [datetime]::UtcNow
        $Row.Provider = 'Provider'
        $Row.SourceLog = 'Security'
        $Row.SourceComputer = 'DC1'

        $Result = $Row | Measure-EVXEvent -GroupBy ProviderName

        $Result.InputCompleteness | Should -Be ([EventViewerX.Reporting.EventAggregationInputCompleteness]::Unknown)
        $Result.IsComplete | Should -BeFalse
        $Result.Rows.Count | Should -Be 1
        $Result.Rows[0].Group['ProviderName'] | Should -Be 'Provider'
    }
}
