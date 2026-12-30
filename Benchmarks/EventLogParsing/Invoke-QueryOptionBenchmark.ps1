<#
.SYNOPSIS
Measures how the options of Get-EVXEvent change the time of one query.
.DESCRIPTION
Every row except the one for an event ID reads the same events of one log, and changes one option. The order rotates in each iteration, one unmeasured
round comes first, and a row that reads other events stops the run. The result is the median.
.EXAMPLE
./Invoke-QueryOptionBenchmark.ps1 -ModulePath ./Module/PSEventViewer.psd1 -LogName System -MaxEvents 5000 -MarkdownPath ./options.md
.EXAMPLE
./Invoke-QueryOptionBenchmark.ps1 -ModulePath ./Module/PSEventViewer.psd1 -MachineName DC01 -MaxEvents 5000
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $ModulePath,
    [string] $LogName = 'System',
    [ValidateRange(100, 1000000)] [int] $MaxEvents = 5000,
    [ValidateRange(3, 100)] [int] $Iterations = 5,
    [string] $MachineName,
    # A language that is not installed on the computer that writes the messages.
    [cultureinfo] $MissingLanguage = 'fo-FO',
    [cultureinfo] $InstalledLanguage = 'en-US',
    [string] $MarkdownPath
)
$ErrorActionPreference = 'Stop'
Import-Module $ModulePath -Force

$Common = @{ LogName = $LogName; MaxEvents = $MaxEvents }
if ($MachineName) { $Common.MachineName = $MachineName }
# The newest events change while the test runs, so every row ends at the same time.
$Newest = @{ LogName = $LogName; MaxEvents = 1; ReadMode = 'Metadata' }
if ($MachineName) { $Newest.MachineName = $MachineName }
$Common.EndTime = (Get-EVXEvent @Newest).TimeCreated
# Oldest has to read the same events, so every row also starts with the oldest event of the sample.
$Common.StartTime = (Get-EVXEvent @Common -ReadMode Metadata | Measure-Object TimeCreated -Minimum).Minimum
$Common.Remove('MaxEvents')
$Sample = @(Get-EVXEvent @Common -ReadMode Metadata)
$Common.MaxEvents = $Sample.Count
$SampleIds = ($Sample.RecordId | Sort-Object) -join ','
$Id = ($Sample | Group-Object Id | Sort-Object Count -Descending | Select-Object -First 1).Name -as [int]

$Rows = [ordered]@{
    'Default (message, without fields)'           = @{}
    'ReadMode Metadata'                           = @{ ReadMode = 'Metadata' }
    'ReadMode RawXml'                             = @{ ReadMode = 'RawXml' }
    'ReadMode StructuredData'                     = @{ ReadMode = 'StructuredData' }
    'ReadMode Message'                            = @{ ReadMode = 'Message' }
    'ReadMode Full'                               = @{ ReadMode = 'Full' }
    'MessageCulture not installed, with fallback' = @{ MessageCulture = $MissingLanguage; FallbackMessageCulture = $InstalledLanguage }
    'DisableParallel'                             = @{ DisableParallel = $true }
    'Oldest'                                      = @{ Oldest = $true }
    'IncludeBookmark'                             = @{ IncludeBookmark = $true }
    # The most frequent event, so this row reads fewer and more similar events than the rest.
    'EventId, most frequent event'                = @{ EventId = $Id }
    'MessageRegex that matches every message'     = @{ MessageRegex = '(?s).*' }
}
if ($MachineName) { $Rows['RemoteMessageText'] = @{ RemoteMessageText = $true } }

$Names = @($Rows.Keys)
$Times = @{}; $Counts = @{}; $Texts = @{}
foreach ($Name in $Names) { $Times[$Name] = [Collections.Generic.List[double]]::new() }
for ($Iteration = 0; $Iteration -le $Iterations; $Iteration++) {
    for ($Index = 0; $Index -lt $Names.Count; $Index++) {
        $Name = $Names[($Index + $Iteration * 5) % $Names.Count]
        $Options = $Rows[$Name]
        [GC]::Collect(); [GC]::WaitForPendingFinalizers()
        $Clock = [Diagnostics.Stopwatch]::StartNew()
        $Events = @(Get-EVXEvent @Common @Options)
        $Clock.Stop()
        if ($Iteration -eq 0) {
            $Counts[$Name] = $Events.Count
            $Texts[$Name] = @($Events | Where-Object Message).Count
            if (-not $Options.EventId -and (($Events.RecordId | Sort-Object) -join ',') -ne $SampleIds) { throw "'$Name' read other events than the sample." }
        } else {
            if ($Events.Count -ne $Counts[$Name]) { throw "'$Name' returned $($Events.Count) events instead of $($Counts[$Name])." }
            $Times[$Name].Add($Clock.Elapsed.TotalMilliseconds)
        }
    }
}
$Name = 'MessageCulture not installed, with fallback'
if ($Texts[$Name] -ne $Texts[$Names[0]]) { throw "'$Name' has $($Texts[$Name]) messages instead of $($Texts[$Names[0]])." }

function Get-Median([double[]] $Values) { 
    $Sorted = @($Values | Sort-Object)
    ($Sorted[[int][math]::Floor(($Sorted.Count - 1) / 2)] + $Sorted[[int][math]::Floor($Sorted.Count / 2)]) / 2
}
$Reference = (Get-Median $Times[$Names[0]]) / $Counts[$Names[0]]
$Result = foreach ($Name in $Names) {
    $Median = Get-Median $Times[$Name]
    [pscustomobject]@{
        Option          = $Name
        Events          = $Counts[$Name]
        Milliseconds    = [math]::Round($Median)
        EventsPerSecond = [math]::Round($Counts[$Name] / $Median * 1000)
        # Time for each event, because a filter can return fewer events.
        Relative        = [math]::Round(($Median / $Counts[$Name]) / $Reference, 2)
    }
}
if ($MarkdownPath) {
    $Lines = @('| Option | Events | Time | Events per second | Compared with the default |', '| --- | ---: | ---: | ---: | ---: |') +
        @($Result | ForEach-Object { [string]::Format([cultureinfo]::InvariantCulture, '| {0} | {1:N0} | {2:N0} ms | {3:N0} | {4:0.00}x |', $_.Option, $_.Events, $_.Milliseconds, $_.EventsPerSecond, $_.Relative) })
    Set-Content -LiteralPath $MarkdownPath -Value $Lines -Encoding utf8
}
$Result
