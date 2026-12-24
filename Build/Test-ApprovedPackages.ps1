<#
.SYNOPSIS
Fails when a shipped project uses a NuGet package that is not in approved-packages.json.

.DESCRIPTION
Reads the restored dependency graph, so packages that arrive through another package
count too. Restore Sources/EventViewerX.sln first.

"prefixes" covers our own packages and Microsoft.*, a prefix nuget.org reserves for
Microsoft. System.* packages are listed one by one because other publishers use that
prefix. "thirdParty" gives the reason for every other package.
#>
[CmdletBinding()]
param(
    [string] $SourceRoot,
    [string] $ApprovedPackagesPath
)

$ErrorActionPreference = 'Stop'

# Windows PowerShell can leave $PSScriptRoot empty in parameter defaults.
if (-not $SourceRoot) { $SourceRoot = Join-Path $PSScriptRoot '../Sources' }
if (-not $ApprovedPackagesPath) { $ApprovedPackagesPath = Join-Path $PSScriptRoot 'approved-packages.json' }

# Two libraries can differ only by letter case, so the asset file can't be read into objects.
function Read-JsonDictionary {
    param([string] $Path)

    $json = Get-Content -LiteralPath $Path -Raw -Encoding UTF8
    if ($PSVersionTable.PSVersion.Major -ge 6) {
        return ConvertFrom-Json -InputObject $json -AsHashtable
    }
    Add-Type -AssemblyName System.Web.Extensions
    $serializer = [System.Web.Script.Serialization.JavaScriptSerializer]::new()
    $serializer.MaxJsonLength = [int]::MaxValue
    return $serializer.DeserializeObject($json)
}

$approved = Get-Content -LiteralPath $ApprovedPackagesPath -Raw | ConvertFrom-Json
$exact = @($approved.dotnet) + @($approved.thirdParty.PSObject.Properties.Name)
$prefixes = @($approved.prefixes)

# The release configuration names every library, tool and module that ships.
$release = Get-Content -LiteralPath (Join-Path $SourceRoot 'Build/project.build.json') -Raw | ConvertFrom-Json
$projects = @(
    foreach ($name in $release.ExpectedVersionMap.PSObject.Properties.Name) { "$name/$name.csproj" }
    foreach ($binding in $release.VersionBindings) { $binding.Path }
) | Sort-Object -Unique

$used = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
$rejected = foreach ($project in $projects) {
    $assetsPath = Join-Path $SourceRoot (Join-Path (Split-Path $project) 'obj/project.assets.json')
    if (-not (Test-Path -LiteralPath $assetsPath -PathType Leaf)) {
        throw "$project is not restored: $assetsPath is missing."
    }
    $assets = Read-JsonDictionary -Path $assetsPath
    foreach ($target in $assets.targets.GetEnumerator()) {
        foreach ($library in $target.Value.GetEnumerator()) {
            if ($library.Value.type -ne 'package') { continue }
            $id, $version = $library.Key -split '/', 2
            [void] $used.Add($id)
            $isApproved = $id -in $exact -or
                @($prefixes | Where-Object { $id -eq $_ -or $id -like "$_.*" }).Count -gt 0
            if ($isApproved) { continue }

            $parents = @(
                $target.Value.GetEnumerator() |
                    Where-Object { $_.Value.dependencies -and $id -in $_.Value.dependencies.Keys } |
                    ForEach-Object { ($_.Key -split '/', 2)[0] }
            )
            [pscustomobject] @{
                Project   = Split-Path $project
                Framework = $target.Key
                Package   = "$id $version"
                NeededBy  = if ($parents.Count -gt 0) { $parents -join ', ' } else { 'direct reference' }
            }
        }
    }
}

if ($used.Count -eq 0) {
    throw 'No packages were found in the restored projects, so nothing was checked.'
}
if ($rejected) {
    $rejected | Sort-Object Package, Project, Framework | Format-Table -AutoSize | Out-String -Width 220 | Write-Host
    throw "Shipped projects use packages that are not approved: $(($rejected.Package | Sort-Object -Unique) -join ', '). Remove them, or add them to approved-packages.json after review."
}

$unused = @($exact | Where-Object { -not $used.Contains($_) })
if ($unused.Count -gt 0) {
    Write-Host "Approved but no longer used: $($unused -join ', ')"
}
Write-Host "All $($used.Count) packages used by $($projects.Count) shipped projects are approved."
