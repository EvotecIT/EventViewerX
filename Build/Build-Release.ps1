[CmdletBinding()]
param(
    [ValidateSet('Plan', 'Build', 'Publish')]
    [string] $RunMode = 'Build',

    [string] $ConfigPath = (Join-Path $PSScriptRoot 'release.json')
)

$ErrorActionPreference = 'Stop'

Import-Module PSPublishModule -Force -ErrorAction Stop

$ConfigPath = (Resolve-Path -LiteralPath $ConfigPath).ProviderPath
$invokeSplat = @{
    ConfigPath    = $ConfigPath
    ModuleRunMode = if ($RunMode -eq 'Build') { 'Build' } else { 'Publish' }
}
if ($RunMode -eq 'Plan') {
    $invokeSplat.Plan = $true
}
$configuration = Get-Content -LiteralPath $ConfigPath -Raw | ConvertFrom-Json
if ($RunMode -ne 'Build' -and $configuration.PSObject.Properties['Tools']) {
    # Published Windows programs are signed. A local build needs no certificate.
    $invokeSplat.Sign = $true
    $invokeSplat.SignThumbprint = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'project.build.json') -Raw | ConvertFrom-Json).CertificateThumbprint
    $invokeSplat.SignTimestampUrl = 'http://timestamp.digicert.com'
    $invokeSplat.SignDescription = 'EventViewerX CLI'
    $invokeSplat.SignUrl = 'https://testimox.com/eventviewerx/'
    $invokeSplat.SignOnMissingTool = 'Fail'
    $invokeSplat.SignOnFailure = 'Fail'
}
if ($RunMode -ne 'Plan') {
    # The release adds files to its folders, and its checks refuse files of an earlier version.
    $uploadRoot = Join-Path (Split-Path -Parent $PSScriptRoot) 'Artefacts/UploadReady'
    $stagingRoot = Join-Path (Split-Path -Parent $ConfigPath) $configuration.Outputs.Staging.RootPath
    foreach ($path in @($stagingRoot) + @('nuget', 'modules', 'metadata' | ForEach-Object { Join-Path $uploadRoot $_ })) {
        if (Test-Path -LiteralPath $path) {
            Remove-Item -LiteralPath $path -Recurse -Force
        }
    }
}

Invoke-PowerForgeRelease @invokeSplat
