#Requires -Version 7.4
#Requires -RunAsAdministrator
<#
.SYNOPSIS
Compares the ways to write Windows events, in C# and in PowerShell.

.DESCRIPTION
Creates one disposable classic log and one disposable manifest provider with
random names, measures every write path in PowerShell 7 and Windows PowerShell
5.1, reads all events back, and removes both again. It never writes to an
existing log.

.EXAMPLE
.\Invoke-EventWritingBenchmark.ps1 -IterationCount 5
#>
[CmdletBinding()]
param(
    [ValidateRange(20, 100000)]
    [int] $EventCount = 2000,

    [ValidateRange(20, 100000)]
    [int] $OneOffEventCount = 200,

    [ValidateRange(1, 100)]
    [int] $IterationCount = 5,

    # Sustained writes used to count events that Windows accepted but did not record.
    [int[]] $BurstCount = @(50000),

    [string] $OutputRoot,

    [switch] $SkipBuild
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
$moduleRoot = Join-Path $repositoryRoot 'Sources\PSEventViewer\bin\Release'
$fixturePath = Join-Path $PSScriptRoot 'bin\Release\net8.0-windows\EventWriting.BenchmarkFixture.dll'
if ([string]::IsNullOrWhiteSpace($OutputRoot)) {
    $OutputRoot = Join-Path $repositoryRoot 'Ignore\Benchmarks\EventWriting'
}
$null = New-Item -ItemType Directory -Path $OutputRoot -Force
if (-not $SkipBuild) {
    foreach ($project in 'Sources\PSEventViewer\PSEventViewer.csproj',
        'Benchmarks\EventWriting\EventWriting.BenchmarkFixture.csproj') {
        dotnet build (Join-Path $repositoryRoot $project) --configuration Release
        if ($LASTEXITCODE -ne 0) { throw "Building '$project' failed." }
    }
}

Import-Module (Join-Path $moduleRoot 'net8.0\PSEventViewer.dll') -Force
$logName = 'EVXBench' + [guid]::NewGuid().ToString('N').Substring(0, 12)
$providerName = "$logName-Provider"
$packagePath = Join-Path $OutputRoot "$providerName.evxprovider"
$providerInstalled = $false
try {
    $null = [EventViewerX.ClassicEventLogManager]::EnsureLog(
        [EventViewerX.ClassicEventLogConfiguration]@{
            LogName          = $logName
            SourceName       = $logName
            MaximumKilobytes = 131072
            OverflowAction   = [Diagnostics.OverflowAction]::OverwriteAsNeeded
        })
    # The service opens a new classic log with a limit of 1 MB, which a burst would overwrite.
    wevtutil.exe set-log $logName /maxsize:134217728
    if ($LASTEXITCODE -ne 0) { throw "Setting the size of '$logName' failed." }
    $null = New-EVXProviderPackage -OutputPath $packagePath -Confirm:$false -Definition @{
        ProviderName = $providerName
        ProviderGuid = [guid]::NewGuid()
        Version      = '1.0.0'
        Channels     = @{
            Id               = 'Operational'
            Name             = "$providerName/Operational"
            Type             = 'Operational'
            Enabled          = $true
            MaximumSizeBytes = 134217728
        }
        Events       = @{
            Name    = 'Sample'
            Id      = 1000
            Channel = 'Operational'
            Message = 'Sample {Index} of {Marker}.'
            Fields  = [ordered]@{ Marker = 'String'; Index = 'UInt32' }
        }
    }
    $null = Install-EVXProviderPackage -Path $packagePath -Confirm:$false
    $providerInstalled = $true

    $samples = foreach ($shell in @(
            @{ Path = (Get-Process -Id $PID).Path; Framework = 'net8.0'; Name = 'core' }
            @{ Path = "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe"; Framework = 'net472'; Name = 'desktop' }
        )) {
        $outputPath = Join-Path $OutputRoot "samples-$($shell.Name).json"
        $burst = ($BurstCount -join ',')
        $quote = { param($Path) "'" + [Management.Automation.Language.CodeGeneration]::EscapeSingleQuotedStringContent($Path) + "'" }
        $command = "& $(& $quote "$PSScriptRoot\Measure-EventWriting.ps1") -LogName '$logName' -ProviderName '$providerName' " +
            "-ModulePath $(& $quote "$moduleRoot\$($shell.Framework)\PSEventViewer.dll") -FixturePath $(& $quote $fixturePath) " +
            "-EventCount $EventCount -OneOffEventCount $OneOffEventCount -IterationCount $IterationCount " +
            "-BurstCount @($burst) -OutputPath $(& $quote $outputPath)"
        # A child of PowerShell 7 must not inherit its module path.
        $modulePath = $env:PSModulePath
        try {
            if ($shell.Name -eq 'desktop') { $env:PSModulePath = $null }
            & $shell.Path -NoProfile -ExecutionPolicy Bypass -Command $command | Out-Host
            if ($LASTEXITCODE -ne 0) { throw "The $($shell.Name) measurements failed." }
        } finally {
            $env:PSModulePath = $modulePath
        }
        Get-Content -LiteralPath $outputPath -Raw | ConvertFrom-Json
    }
} finally {
    # One failed removal must not leave the other resource behind.
    if ($providerInstalled) {
        try {
            $null = Uninstall-EVXProviderPackage -ProviderName $providerName -RemoveFiles -Confirm:$false
        } catch {
            Write-Error "Remove the provider '$providerName' yourself: $_" -ErrorAction Continue
        }
    }
    try {
        if ([EventViewerX.ClassicEventLogManager]::LogExists($logName)) {
            $null = [EventViewerX.ClassicEventLogManager]::RemoveLog($logName)
        }
    } catch {
        Write-Error "Remove the classic log '$logName' yourself: $_" -ErrorAction Continue
    }
    Remove-Item -LiteralPath $packagePath -Force -ErrorAction SilentlyContinue
    # Windows keeps the files of removed logs. Both names contain this run's random identifier.
    foreach ($file in "$logName.evtx", "$providerName%4Operational.evtx") {
        $path = Join-Path $env:SystemRoot "System32\winevt\Logs\$file"
        for ($attempt = 0; $attempt -lt 20 -and (Test-Path -LiteralPath $path); $attempt++) {
            Remove-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue
            if (Test-Path -LiteralPath $path) { Start-Sleep -Milliseconds 250 }
        }
        if (Test-Path -LiteralPath $path) { Write-Warning "Windows still holds '$path'. Delete it after a restart." }
    }
}

function Get-Median {
    param([double[]] $Value)
    $sorted = @($Value | Sort-Object)
    $middle = [int][Math]::Floor($sorted.Count / 2)
    if ($sorted.Count % 2) { $sorted[$middle] } else { ($sorted[$middle - 1] + $sorted[$middle]) / 2 }
}

$summary = @($samples | Where-Object Kind -EQ 'Speed' | Group-Object Host, Engine | ForEach-Object {
        $median = Get-Median -Value $_.Group.MicrosecondsPer
        [pscustomobject]@{
            Host            = $_.Group[0].Host
            Engine          = $_.Group[0].Engine
            Events          = $_.Group[0].Events
            MedianMicros    = [Math]::Round($median, 1)
            MinimumMicros   = [Math]::Round(($_.Group.MicrosecondsPer | Measure-Object -Minimum).Minimum, 1)
            MaximumMicros   = [Math]::Round(($_.Group.MicrosecondsPer | Measure-Object -Maximum).Maximum, 1)
            EventsPerSecond = [Math]::Round(1000000 / $median)
        }
    } | Sort-Object Host, MedianMicros)
$summary | Format-Table | Out-Host
$burstSamples = @($samples | Where-Object Kind -EQ 'Burst')
$burstSamples | Format-Table Engine, Iteration, Events, Rejected, Recorded, MicrosecondsPer | Out-Host
[pscustomobject]@{ Summary = $summary; Burst = $burstSamples } |
    ConvertTo-Json -Depth 5 |
    Set-Content -LiteralPath (Join-Path $OutputRoot 'summary.json') -Encoding utf8
