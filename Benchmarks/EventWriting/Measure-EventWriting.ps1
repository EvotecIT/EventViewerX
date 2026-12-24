<#
.SYNOPSIS
Measures the event write paths available in the current PowerShell edition.

.DESCRIPTION
Worker of Invoke-EventWritingBenchmark.ps1. It writes only to the disposable
log and provider passed by that script, clears that log before every sample,
and reads every event back before it accepts a measurement.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^EVXBench[0-9a-f]{12}$')]
    [string] $LogName,

    [Parameter(Mandatory)]
    [ValidatePattern('^EVXBench[0-9a-f]{12}-Provider$')]
    [string] $ProviderName,

    [Parameter(Mandatory)]
    [string] $ModulePath,

    [string] $FixturePath,

    [Parameter(Mandatory)]
    [int] $EventCount,

    [Parameter(Mandatory)]
    [int] $OneOffEventCount,

    [Parameter(Mandatory)]
    [int] $IterationCount,

    [int[]] $BurstCount = @(),

    [Parameter(Mandatory)]
    [string] $OutputPath
)

$ErrorActionPreference = 'Stop'
$ConfirmPreference = 'None'
Import-Module $ModulePath -Force
$IsDesktop = $PSVersionTable.PSEdition -eq 'Desktop'
$HostName = if ($IsDesktop) { 'PowerShell 5.1' } else { "PowerShell $($PSVersionTable.PSVersion)" }
$ChannelName = "$ProviderName/Operational"

function Get-RecordedEvent {
    param([string] $Name, [string] $Marker, [int] $Expected)

    # Channel delivery is asynchronous, so wait until the count stops growing.
    $previous = -1
    $quiet = 0
    while ($quiet -lt 15) {
        $information = [Diagnostics.Eventing.Reader.EventLogSession]::GlobalSession.GetLogInformation(
            $Name, [Diagnostics.Eventing.Reader.PathType]::LogName)
        $recorded = [long] $information.RecordCount
        if ($recorded -ge $Expected) { break }
        if ($recorded -eq $previous) { $quiet++ } else { $quiet = 0 }
        $previous = $recorded
        Start-Sleep -Milliseconds 200
    }

    $seen = [Collections.Generic.HashSet[long]]::new()
    $invalid = 0
    $query = [Diagnostics.Eventing.Reader.EventLogQuery]::new(
        $Name, [Diagnostics.Eventing.Reader.PathType]::LogName, '*[System[EventID=1000]]')
    $reader = [Diagnostics.Eventing.Reader.EventLogReader]::new($query)
    try {
        while ($null -ne ($record = $reader.ReadEvent())) {
            $values = $record.Properties
            if ($values.Count -eq 1) {
                $actualMarker, $index = ([string] $values[0].Value).Split('|')
            } else {
                $actualMarker = [string] $values[0].Value
                $index = $values[1].Value
            }
            if ($actualMarker -ne $Marker -or [long] $index -lt 0 -or
                [long] $index -ge $Expected -or -not $seen.Add([long] $index)) {
                $invalid++
            }
            $record.Dispose()
        }
    } finally {
        $reader.Dispose()
    }
    [pscustomobject]@{ Valid = $seen.Count; Invalid = $invalid }
}

$Engines = [ordered]@{}
if (-not $IsDesktop) {
    Add-Type -Path $FixturePath
    foreach ($Name in 'ClassicOneOff', 'DotNetEventLogOneOff', 'ManifestOneOff', 'ManifestDefinition',
        'ClassicWriter', 'DotNetEventLogReused', 'ManifestDictionary', 'ManifestTyped') {
        $Engines["CSharp/$Name"] = @{
            OneOff  = $Name -like '*OneOff'
            Classic = $Name -like 'Classic*' -or $Name -like 'DotNet*'
            Fixture = $Name
        }
    }
} else {
    $Engines['Write-EventLog'] = @{
        Classic = $true
        Script  = {
            param($Marker, $Count)
            for ($i = 0; $i -lt $Count; $i++) {
                Write-EventLog -LogName $LogName -Source $LogName -EventId 1000 -Message "$Marker|$i"
            }
        }
    }
}
$Engines['Write-EVXEvent classic, one call each'] = @{
    OneOff  = $true
    Classic = $true
    Script  = {
        param($Marker, $Count)
        for ($i = 0; $i -lt $Count; $i++) {
            Write-EVXEvent -LogName $LogName -ProviderName $LogName -Id 1000 -Message "$Marker|$i"
        }
    }
}
$Engines['Write-EVXEvent classic, piped'] = @{
    Classic = $true
    Script  = {
        param($Marker, $Count)
        & { for ($i = 0; $i -lt $Count; $i++) { "$Marker|$i" } } |
            Write-EVXEvent -LogName $LogName -ProviderName $LogName -Id 1000
    }
}
$Engines['New-WinEvent'] = @{
    OneOff = $true
    Script = {
        param($Marker, $Count)
        for ($i = 0; $i -lt $Count; $i++) {
            New-WinEvent -ProviderName $ProviderName -Id 1000 -Payload $Marker, ([uint32] $i)
        }
    }
}
$Engines['Write-EVXEvent manifest, one call each'] = @{
    OneOff = $true
    Script = {
        param($Marker, $Count)
        for ($i = 0; $i -lt $Count; $i++) {
            $null = Write-EVXEvent -ProviderName $ProviderName -Id 1000 -Data @{ Marker = $Marker; Index = $i }
        }
    }
}
$Engines['Write-EVXEvent manifest, piped'] = @{
    Script = {
        param($Marker, $Count)
        & { for ($i = 0; $i -lt $Count; $i++) { @{ Marker = $Marker; Index = $i } } } |
            Write-EVXEvent -ProviderName $ProviderName -Id 1000 | Out-Null
    }
}

function Invoke-Sample {
    param([string] $Name, [int] $Count, [int] $Iteration, [string] $Kind)

    $engine = $Engines[$Name]
    $target = if ($engine.Classic) { $LogName } else { $ChannelName }
    [Diagnostics.Eventing.Reader.EventLogSession]::GlobalSession.ClearLog($target)
    $marker = [guid]::NewGuid().ToString('N')
    [GC]::Collect()
    $rejected = 0
    if ($engine.Fixture) {
        $sample = [EventWritingBenchmarkFixture]::Run($engine.Fixture, $Count, $marker, $LogName, $ProviderName)
        $elapsed = $sample.ElapsedMilliseconds
        $rejected = $sample.Rejected
    } else {
        $stopwatch = [Diagnostics.Stopwatch]::StartNew()
        & $engine.Script $marker $Count
        $elapsed = $stopwatch.Elapsed.TotalMilliseconds
    }
    $recorded = Get-RecordedEvent -Name $target -Marker $marker -Expected $Count
    if ($recorded.Invalid -ne 0) {
        throw "$Name recorded $($recorded.Invalid) events with unexpected values."
    }
    if ($Kind -ne 'Burst' -and $recorded.Valid -ne $Count) {
        throw "$Name wrote $Count events but the log contains $($recorded.Valid)."
    }
    [pscustomobject]@{
        Host            = if ($engine.Fixture) { [Runtime.InteropServices.RuntimeInformation]::FrameworkDescription } else { $HostName }
        Engine          = $Name
        Kind            = $Kind
        Iteration       = $Iteration
        Events          = $Count
        Rejected        = $rejected
        Recorded        = $recorded.Valid
        Milliseconds    = $elapsed
        MicrosecondsPer = $elapsed * 1000 / $Count
    }
}

$Names = @($Engines.Keys)
$Samples = @(
    # Iteration 0 warms every path up and is not reported.
    foreach ($Iteration in 0..$IterationCount) {
        for ($Offset = 0; $Offset -lt $Names.Count; $Offset++) {
            $Name = $Names[($Offset + $Iteration) % $Names.Count]
            $Count = if ($Engines[$Name].OneOff) { $OneOffEventCount } else { $EventCount }
            if ($Iteration -eq 0) { $Count = [Math]::Min(20, $Count) }
            $Sample = Invoke-Sample -Name $Name -Count $Count -Iteration $Iteration -Kind Speed
            if ($Iteration -gt 0) { $Sample }
        }
    }
    if (-not $IsDesktop) {
        foreach ($Count in $BurstCount) {
            foreach ($Name in 'CSharp/ManifestTyped', 'CSharp/ClassicWriter') {
                foreach ($Iteration in 1..3) {
                    Invoke-Sample -Name $Name -Count $Count -Iteration $Iteration -Kind Burst
                }
            }
        }
    }
)
ConvertTo-Json -InputObject $Samples -Depth 4 | Set-Content -LiteralPath $OutputPath -Encoding UTF8
