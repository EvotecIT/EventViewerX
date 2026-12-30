[CmdletBinding()]
param(
    [string] $RepositoryRoot
)

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($RepositoryRoot)) {
    $RepositoryRoot = Split-Path -Parent $PSScriptRoot
}
$RepositoryRoot = [System.IO.Path]::GetFullPath($RepositoryRoot)

$buildModulePath = Join-Path $RepositoryRoot 'Build\Build-Module.ps1'
$tokens = $null
$parseErrors = $null
$buildModuleAst = [System.Management.Automation.Language.Parser]::ParseFile(
    $buildModulePath,
    [ref] $tokens,
    [ref] $parseErrors)
if (@($parseErrors).Count -ne 0) {
    throw 'Build\Build-Module.ps1 must parse before its release defaults are validated.'
}
$runModeParameter = $buildModuleAst.ParamBlock.Parameters | Where-Object {
    $_.Name.VariablePath.UserPath -eq 'RunMode'
}
if ($null -eq $runModeParameter -or
    [string] $runModeParameter.DefaultValue.SafeGetValue() -cne 'Build') {
    throw 'Build\Build-Module.ps1 must default to Build; publication requires an explicit RunMode.'
}

$release = Get-Content -LiteralPath (Join-Path $RepositoryRoot 'Build\release.json') -Raw |
    ConvertFrom-Json
if ([string] $release.GitHub.TokenEnvName -ne 'GITHUB_TOKEN' -or
    -not [string]::IsNullOrWhiteSpace([string] $release.GitHub.TokenFilePath)) {
    throw 'The unified GitHub release must use GITHUB_TOKEN without a machine-specific token path.'
}
if ($null -eq $release.Tools -or $release.GitHub.Publish -ne $true) {
    throw 'The full release must include CLI tools and the unified GitHub release.'
}
$cliBuildScript = Get-Content -LiteralPath `
    (Join-Path $RepositoryRoot 'Build\Build-Cli.ps1') -Raw
if ($cliBuildScript -notmatch 'StageRoot\s*=\s*Join-Path\s+\$repositoryRoot\s+''Artefacts\\UploadReady\\Cli''') {
    throw 'The CLI-only wrapper must use its dedicated Artefacts\UploadReady\Cli staging root.'
}
if ($null -ne $release.Module.PSObject.Properties['ModuleVersion']) {
    throw 'The full release profile must inherit its module version from Build/module.json.'
}
if (@($release.Module.ArtifactPaths | Where-Object { $_ -like '*EventViewerX.Cli.*.nupkg' }).Count -ne 0) {
    throw 'The full release must not publish the deferred EventViewerX.Cli .NET tool package.'
}

$moduleRelease = Get-Content -LiteralPath `
    (Join-Path $RepositoryRoot 'Build\release.module.json') -Raw |
    ConvertFrom-Json
if ($null -ne $moduleRelease.Tools -or
    $moduleRelease.GitHub.Publish -ne $true -or
    [string]::IsNullOrWhiteSpace([string] $moduleRelease.GitHub.TokenFilePath) -or
    $moduleRelease.GitHub.TokenEnvName -ne 'GITHUB_TOKEN' -or
    $moduleRelease.GitHub.GenerateReleaseNotes -ne $true -or
    $moduleRelease.GitHub.TagTemplate -ne 'PSEventViewer-v{Version}') {
    throw 'The module release must publish signed artifacts to GitHub with generated notes and no CLI tools.'
}
if ($moduleRelease.Module.IncludesPackages -ne $true -or
    [string] $moduleRelease.Module.ConfigPath -ne 'Build/module.json') {
    throw 'The module release must include the canonical EventViewerX package configuration.'
}
if ($null -ne $moduleRelease.Module.PSObject.Properties['ModuleVersion']) {
    throw 'The module release profile must inherit its module version from Build/module.json.'
}
if (@($moduleRelease.Module.ArtifactPaths | Where-Object { $_ -like '*EventViewerX.Cli.*.nupkg' }).Count -ne 0) {
    throw 'The module release must not publish the deferred EventViewerX.Cli .NET tool package.'
}
[array] $fullModuleAssets = @($release.Module.ArtifactPaths | Sort-Object)
[array] $moduleOnlyAssets = @($moduleRelease.Module.ArtifactPaths | Sort-Object)
if (($fullModuleAssets -join "`n") -cne ($moduleOnlyAssets -join "`n")) {
    throw 'The full and module-only release profiles must use the same package/module artifact set.'
}
[array] $moduleReleaseValidations = @($moduleRelease.Validation.AfterStaging)
if ($moduleReleaseValidations.Count -ne 1 -or
    [string] $moduleReleaseValidations[0].ConfigPath -ne 'release-validation.module.json') {
    throw 'The module release must validate its exact staged package and module artifacts.'
}
$moduleValidation = Get-Content -LiteralPath `
    (Join-Path $RepositoryRoot "Build/$($moduleReleaseValidations[0].ConfigPath)") -Raw |
    ConvertFrom-Json
if ($null -eq $moduleValidation.Packages -or @($moduleValidation.Modules).Count -ne 1 -or
    $null -ne $moduleValidation.CliArtifacts) {
    throw 'Module-only validation must check packages and the module without requiring CLI artifacts.'
}
[array] $fullReleaseValidations = @($release.Validation.AfterStaging)
if ($fullReleaseValidations.Count -ne 2 -or
    $fullReleaseValidations[0].ConfigPath -cne $moduleReleaseValidations[0].ConfigPath -or
    $fullReleaseValidations[1].ConfigPath -cne 'release-validation.json') {
    throw 'The full release must run the shared package/module contract followed by CLI validation.'
}
$cliValidation = Get-Content -LiteralPath `
    (Join-Path $RepositoryRoot "Build/$($fullReleaseValidations[1].ConfigPath)") -Raw |
    ConvertFrom-Json
if ($cliValidation.CliArtifacts.Target -cne 'EventViewerX.Cli' -or
    $cliValidation.CliArtifacts.PublishConfigPath -cne 'Build/release.json' -or
    $cliValidation.CliArtifacts.ManifestPath -cne '{ReleaseManifestPath}' -or
    $null -ne $cliValidation.Packages -or $null -ne $cliValidation.Modules) {
    throw 'CLI validation must use the full release matrix without duplicating package/module contracts.'
}

$projectBuild = Get-Content -LiteralPath `
    (Join-Path $RepositoryRoot 'Build\project.build.json') -Raw |
    ConvertFrom-Json
if ($null -ne $projectBuild.ExpectedVersionMap.PSObject.Properties['EventViewerX.Cli']) {
    throw 'The EventViewerX.Cli .NET tool package must remain outside the library/module release.'
}
[array] $libraryVersions = @($projectBuild.ExpectedVersionMap.PSObject.Properties.Value |
    Select-Object -Unique)
if ($libraryVersions.Count -ne 1 -or [string] $libraryVersions[0] -ne '5.1.X') {
    throw 'All EventViewerX library packages must use the configured 5.1.X version track.'
}
$sourceRoot = Join-Path $RepositoryRoot 'Sources'
$pathComparison = if ($env:OS -eq 'Windows_NT') { [StringComparison]::OrdinalIgnoreCase } else { [StringComparison]::Ordinal }
foreach ($path in @('EventViewerX.Presentation/EventViewerX.Presentation.csproj', 'EventViewerX.Cli/EventViewerX.Cli.csproj', 'PSEventViewer/PSEventViewer.csproj')) {
    $hostPath = [System.IO.Path]::GetFullPath([System.IO.Path]::Combine($sourceRoot, $path))
    $bindings = @($projectBuild.VersionBindings | Where-Object {
        $bindingPath = [System.IO.Path]::GetFullPath([System.IO.Path]::Combine($sourceRoot, $_.Path))
        [string]::Equals($bindingPath, $hostPath, $pathComparison)
    })
    if ($bindings.Count -ne 1 -or $bindings[0].Project -ne 'EventViewerX' -or
        $bindings[0].Pattern -cne '<VersionPrefix>[^<]+</VersionPrefix>' -or
        $bindings[0].Replacement -cne '<VersionPrefix>{Version}</VersionPrefix>' -or
        [regex]::Matches((Get-Content -LiteralPath $hostPath -Raw), $bindings[0].Pattern).Count -ne 1) {
        throw "The compiled host '$path' must bind its version to the EventViewerX release."
    }
}
$nuGetKeyPath = [string] $projectBuild.PublishApiKeyFilePath
if ([string] $projectBuild.PublishApiKeyEnvName -ne 'NUGET_API_KEY' -or
    [System.IO.Path]::IsPathRooted($nuGetKeyPath) -or
    $nuGetKeyPath -ne '../.secrets/NugetOrgEvotec.txt') {
    throw 'NuGet publication must use the ignored repo-local key path with NUGET_API_KEY as fallback.'
}
if ([string] $projectBuild.GitHubAccessTokenEnvName -ne 'GITHUB_TOKEN' -or
    -not [string]::IsNullOrWhiteSpace([string] $projectBuild.GitHubAccessTokenFilePath)) {
    throw 'Project GitHub authentication must use GITHUB_TOKEN without a machine-specific token path.'
}

$moduleBuild = Get-Content -LiteralPath (Join-Path $RepositoryRoot 'Build\module.json') -Raw |
    ConvertFrom-Json
if ([string] $moduleBuild.Build.Version -ne '5.1.X') {
    throw 'Build/module.json must remain the module version source with the 5.1.X track.'
}
if ($moduleBuild.Install.Enabled -ne $false) {
    throw 'The release configuration must not install the freshly signed module into the user module path.'
}
[array] $excludedDirectories = @($moduleBuild.Build.ExcludeDirectories)
foreach ($requiredExclusion in @(
        '.codex-artifacts'
        '.dotnet'
        '.secrets'
        'Artifacts'
        'BenchmarkDotNet.Artifacts'
    )) {
    if ($excludedDirectories -cnotcontains $requiredExclusion) {
        throw "Module packaging must exclude the repo-local '$requiredExclusion' directory."
    }
}
[array] $gallerySegments = @($moduleBuild.Segments | Where-Object {
    $_.Type -eq 'GalleryNuget' -and $_.Configuration.Enabled -eq $true
})
if ($gallerySegments.Count -ne 1) {
    throw "Expected one enabled PowerShell Gallery publication segment, found $($gallerySegments.Count)."
}
$galleryKeyPath = [string] $gallerySegments[0].Configuration.ApiKeyFilePath
if ([System.IO.Path]::IsPathRooted($galleryKeyPath) -or
    $galleryKeyPath -ne '../.secrets/PowerShellGalleryAPI.txt') {
    throw 'PowerShell Gallery publication must use the ignored repo-local .secrets key path.'
}

[array] $legacyGitHubSegments = @($moduleBuild.Segments | Where-Object {
    $_.Type -eq 'GitHubNuget'
})
if ($legacyGitHubSegments.Count -ne 0) {
    throw 'The legacy module GitHub lane must be absent; the release coordinator owns GitHub publication.'
}
[array] $publishOrder = @($moduleBuild.Segments | Where-Object { $_.Type -eq 'Release' } |
    ForEach-Object { $_.Configuration.PublishOrder })
if (($publishOrder -join ',') -ne 'NuGet,PowerShellGallery') {
    throw 'The module pipeline must publish only to NuGet and PowerShell Gallery.'
}
[pscustomobject] @{
    NuGetCredential = $nuGetKeyPath
    GitHubCredential = 'TokenFilePath or GITHUB_TOKEN'
    PowerShellGalleryCredential = $galleryKeyPath
    LocalRuntimeAndOutputExcluded = $true
    CliStagingIsolated = $true
    FullReleaseIncludesCli = $true
    ModuleReleaseIncludesCli = $false
    CliNuGetPackageIncluded = $false
}
