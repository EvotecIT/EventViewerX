# to speed up development adding direct path to binaries, instead of the the Lib folder
$Development = $true
$DevelopmentPath = "$PSScriptRoot\..\Sources\PSEventViewer\bin\Debug"
$DevelopmentFolderCore = "net10.0"
$DevelopmentFolderDefault = "net472"
$BinaryModules = @(
    "PSEventViewer.dll"
)

if ($PSEdition -eq 'Core' -and $PSVersionTable.PSVersion -lt [version] '7.6') {
    throw "PSEventViewer requires PowerShell 7.6 or later, or Windows PowerShell 5.1. This is PowerShell $($PSVersionTable.PSVersion)."
}
if ($PSEdition -ne 'Core' -and [IntPtr]::Size -ne 8) {
    throw 'PSEventViewer requires a 64-bit Windows PowerShell 5.1 process. PowerShell 7 uses the architecture-neutral payload.'
}

# Get public and private function definition files.
$Public = @( Get-ChildItem -Path $PSScriptRoot\Public\*.ps1 -ErrorAction SilentlyContinue -Recurse -File)
$Private = @( Get-ChildItem -Path $PSScriptRoot\Private\*.ps1 -ErrorAction SilentlyContinue -Recurse -File)
$Classes = @( Get-ChildItem -Path $PSScriptRoot\Classes\*.ps1 -ErrorAction SilentlyContinue -Recurse -File)
$Enums = @( Get-ChildItem -Path $PSScriptRoot\Enums\*.ps1 -ErrorAction SilentlyContinue -Recurse -File)
$Framework = 'Core'
$FrameworkNet = 'Default'

$BinaryDev = @(
    foreach ($BinaryModule in $BinaryModules) {
        if ($PSEdition -eq 'Core') {
            $Variable = Resolve-Path "$DevelopmentPath\$DevelopmentFolderCore\$BinaryModule"
            $DevelopmentAssemblyFolder = Resolve-Path "$DevelopmentPath\$DevelopmentFolderCore"
        } else {
            $Variable = Resolve-Path "$DevelopmentPath\$DevelopmentFolderDefault\$BinaryModule"
            $DevelopmentAssemblyFolder = Resolve-Path "$DevelopmentPath\$DevelopmentFolderDefault"
        }
        $Variable
        Write-Warning "Development mode: Using binaries from $Variable"
    }
)

# A PowerShell module host does not apply an executable .deps.json native probing policy.
# Preload the bundled SQLite runtime by absolute path so optional EventViewerX storage works
# consistently in Windows PowerShell and PowerShell 7 without a machine-wide SQLite install.
$BinaryRoot = if ($Development) {
    $DevelopmentAssemblyFolder.Path
} elseif ($Framework -and $PSEdition -eq 'Core') {
    Join-Path $PSScriptRoot "Lib\$Framework"
} elseif ($FrameworkNet -and $PSEdition -ne 'Core') {
    Join-Path $PSScriptRoot "Lib\$FrameworkNet"
}
if ($BinaryRoot -and (Test-Path -LiteralPath (Join-Path $BinaryRoot 'DbaClientX.SQLite.dll'))) {
    $NativeArchitecture = if ($PSEdition -eq 'Core') {
        [System.Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture.ToString().ToLowerInvariant()
    } elseif ([IntPtr]::Size -eq 8) {
        'x64'
    } else {
        'x86'
    }
    $NativeCandidates = @(
        (Join-Path $BinaryRoot "runtimes\win-$NativeArchitecture\native\e_sqlite3.dll")
        (Join-Path $PSScriptRoot "Lib\Core\runtimes\win-$NativeArchitecture\native\e_sqlite3.dll")
        (Join-Path $BinaryRoot 'e_sqlite3.dll')
    )
    $NativeSQLite = $NativeCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (-not $NativeSQLite) {
        throw "PSEventViewer storage runtime for win-$NativeArchitecture is missing from $BinaryRoot."
    }
    if ($PSEdition -eq 'Core') {
        [System.Runtime.InteropServices.NativeLibrary]::Load($NativeSQLite) | Out-Null
    } else {
        if (-not ('PSEventViewerNativeLoader' -as [type])) {
            Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class PSEventViewerNativeLoader {
    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadLibrary(string path);
    public static void Load(string path) {
        if (LoadLibrary(path) == IntPtr.Zero) {
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
    }
}
'@
        }
        [PSEventViewerNativeLoader]::Load($NativeSQLite)
    }
}

# if ($Development) {
#     # Preload BCL helper assemblies to avoid version mismatches inside the VSCode PowerShell host (Desktop 5.1).
#     $PreloadAssemblies = @(
#         'Microsoft.Bcl.AsyncInterfaces.dll',
#         'System.Threading.Tasks.Extensions.dll',
#         'System.Memory.dll',
#         'System.Buffers.dll',
#         'System.Numerics.Vectors.dll',
#         'System.Runtime.CompilerServices.Unsafe.dll'
#     )
#     foreach ($Preload in $PreloadAssemblies) {
#         $PreloadPath = Join-Path $DevelopmentAssemblyFolder.Path $Preload
#         if (Test-Path $PreloadPath) {
#             try {
#                 [System.Reflection.Assembly]::LoadFrom($PreloadPath) | Out-Null
#             } catch {
#                 Write-Verbose ("Failed to preload {0}: {1}" -f $PreloadPath, $_.Exception.Message)
#             }
#         }
#     }
# }

if ($PSEdition -eq 'Core') {
    # PowerShell ships its own JsonSchema.Net. Keep the compiled module's dependencies in
    # a separate load context while sharing PowerShell and framework types with the host.
    if (-not ('PSEventViewerAssemblyLoadContext' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;

public sealed class PSEventViewerAssemblyLoadContext : AssemblyLoadContext {
    private static readonly ConcurrentDictionary<string, PSEventViewerAssemblyLoadContext> Contexts =
        new ConcurrentDictionary<string, PSEventViewerAssemblyLoadContext>(StringComparer.OrdinalIgnoreCase);
    private readonly string directory;

    private PSEventViewerAssemblyLoadContext(string directory) : base("PSEventViewer", false) {
        this.directory = directory;
    }

    public static PSEventViewerAssemblyLoadContext GetOrCreate(string directory) {
        return Contexts.GetOrAdd(Path.GetFullPath(directory),
            path => new PSEventViewerAssemblyLoadContext(path));
    }

    public Assembly LoadModule(string path) {
        string fullPath = Path.GetFullPath(path);
        foreach (Assembly assembly in Assemblies) {
            if (string.Equals(assembly.Location, fullPath, StringComparison.OrdinalIgnoreCase)) {
                return assembly;
            }
        }
        return LoadFromAssemblyPath(fullPath);
    }

    protected override Assembly Load(AssemblyName name) {
        string simple = name.Name ?? string.Empty;
        if (simple == "System.Management.Automation" || simple == "netstandard" ||
            simple == "System" ||
            simple.StartsWith("Microsoft.PowerShell.", StringComparison.Ordinal)) {
            return null;
        }
        if (simple == "System.Threading.AccessControl") {
            // PowerShell's host supplies the platform-aware implementation. Build output
            // can contain reference assemblies that report Windows APIs as unsupported.
            foreach (Assembly hostAssembly in AssemblyLoadContext.Default.Assemblies) {
                if (string.Equals(hostAssembly.GetName().Name, simple, StringComparison.OrdinalIgnoreCase)) {
                    return hostAssembly;
                }
            }
            try {
                return AssemblyLoadContext.Default.LoadFromAssemblyName(new AssemblyName(simple));
            } catch (FileNotFoundException) {
                return null;
            }
        }
        string path = Path.Combine(directory, simple + ".dll");
        if (simple == "ConsoleMonster" || simple == "ConsoleMonster.PowerShell.Display") {
            // Modules that draw console views register them in one shared copy, whichever module loaded it first.
            foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies()) {
                if (string.Equals(loaded.GetName().Name, simple, StringComparison.OrdinalIgnoreCase)) {
                    return loaded;
                }
            }
            if (simple != "ConsoleMonster") {
                // The default context can't look in this folder for the copy that the display assembly needs.
                Load(new AssemblyName("ConsoleMonster"));
            }
            return File.Exists(path) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(path) : null;
        }
        if (simple.StartsWith("System.", StringComparison.Ordinal)) {
            // Share a host assembly when it satisfies the requested version. A bundled
            // dependency such as System.Text.Json 10 must remain available when the host has an older one.
            foreach (Assembly hostAssembly in AssemblyLoadContext.Default.Assemblies) {
                if (string.Equals(hostAssembly.GetName().Name, simple, StringComparison.OrdinalIgnoreCase) &&
                    hostAssembly.GetName().Version >= name.Version) {
                    return hostAssembly;
                }
            }
            if (!File.Exists(path)) {
                return null;
            }
        }
        return File.Exists(path) ? LoadFromAssemblyPath(path) : null;
    }
}
'@
    }
    $CoreAssemblyContext = [PSEventViewerAssemblyLoadContext]::GetOrCreate($BinaryRoot)
    $Assembly = @()
} else {
    $Assembly = @(
        if ($Development) {
            Get-ChildItem -LiteralPath $DevelopmentAssemblyFolder.Path -Filter '*.dll' -File
        }
        if ($Framework -and $PSEdition -eq 'Core') {
            Get-ChildItem -Path $PSScriptRoot\Lib\$Framework\*.dll -ErrorAction SilentlyContinue #-Recurse
        }
        if ($FrameworkNet -and $PSEdition -ne 'Core') {
            Get-ChildItem -Path $PSScriptRoot\Lib\$FrameworkNet\*.dll -ErrorAction SilentlyContinue #-Recurse
        }
    ) | Where-Object Name -NE 'e_sqlite3.dll'
}

$FoundErrors = @(
    if ($Development) {
        foreach ($BinaryModule in $BinaryDev) {
            try {
                if ($PSEdition -eq 'Core') {
                    $CompiledModule = $CoreAssemblyContext.LoadModule([string] $BinaryModule)
                    $Imported = Import-Module -Assembly $CompiledModule -Force -PassThru -ErrorAction Stop
                } else {
                    Import-Module -Name $BinaryModule -Force -ErrorAction Stop
                }
            } catch {
                Write-Warning "Failed to import module $($BinaryModule): $($_.Exception.Message)"
                $true
            }
        }
    } else {
        foreach ($BinaryModule in $BinaryModules) {
            try {
                if ($Framework -and $PSEdition -eq 'Core') {
                    $CompiledModule = $CoreAssemblyContext.LoadModule(
                        (Join-Path $BinaryRoot $BinaryModule))
                    $Imported = Import-Module -Assembly $CompiledModule -Force -PassThru -ErrorAction Stop
                }
                if ($FrameworkNet -and $PSEdition -ne 'Core') {
                    Import-Module -Name "$PSScriptRoot\Lib\$FrameworkNet\$BinaryModule" -Force -ErrorAction Stop
                }
            } catch {
                Write-Warning "Failed to import module $($BinaryModule): $($_.Exception.Message)"
                $true
            }
        }
    }
    foreach ($Import in @($Assembly)) {
        try {
            # Write-Warning -Message $Import.FullName
            if ($PSEdition -eq 'Core') {
                Add-Type -Path $Import.Fullname -ErrorAction Stop
            } else {
                # Add-Type reads every type of the file, which takes most of the import time.
                [System.Reflection.Assembly]::LoadFrom($Import.FullName) | Out-Null
            }
        } catch [System.Reflection.ReflectionTypeLoadException] {
            Write-Warning "Processing $($Import.Name) Exception: $($_.Exception.Message)"
            $LoaderExceptions = $($_.Exception.LoaderExceptions) | Sort-Object -Unique
            foreach ($E in $LoaderExceptions) {
                Write-Warning "Processing $($Import.Name) LoaderExceptions: $($E.Message)"
            }
            $true
            #Write-Error -Message "StackTrace: $($_.Exception.StackTrace)"
        } catch {
            Write-Warning "Processing $($Import.Name) Exception: $($_.Exception.Message)"
            $LoaderExceptions = $($_.Exception.LoaderExceptions) | Sort-Object -Unique
            foreach ($E in $LoaderExceptions) {
                Write-Warning "Processing $($Import.Name) LoaderExceptions: $($E.Message)"
            }
            $true
            #Write-Error -Message "StackTrace: $($_.Exception.StackTrace)"
        }
    }
    #Dot source the files
    foreach ($Import in @($Classes + $Enums + $Private + $Public)) {
        try {
            . $Import.Fullname
        } catch {
            Write-Error -Message "Failed to import functions from $($import.Fullname): $_"
            $true
        }
    }
)

if ($FoundErrors.Count -gt 0) {
    $ModuleName = (Get-ChildItem $PSScriptRoot\*.psd1).BaseName
    throw "Importing module $ModuleName failed. Fix errors before continuing."
}

if ($PSEdition -eq 'Core') {
    # PowerShell's type-name resolver only searches its default load context. Publish the
    # EventViewerX type names from the isolated context without loading duplicate assemblies.
    $TypeAccelerators = [psobject].Assembly.GetType('System.Management.Automation.TypeAccelerators')
    $KnownTypes = $TypeAccelerators::Get
    $script:OwnedTypeAccelerators = @{}
    foreach ($Dependency in Get-ChildItem -LiteralPath $BinaryRoot -Filter 'EventViewerX*.dll' -File) {
        $LoadedAssembly = $null
        foreach ($Candidate in $CoreAssemblyContext.Assemblies) {
            if ([string]::Equals($Candidate.Location, $Dependency.FullName,
                    [System.StringComparison]::OrdinalIgnoreCase)) {
                $LoadedAssembly = $Candidate
                break
            }
        }
        if (-not $LoadedAssembly) {
            $LoadedAssembly = $CoreAssemblyContext.LoadModule($Dependency.FullName)
        }
        foreach ($PublicType in $LoadedAssembly.GetExportedTypes()) {
            if ($PublicType.FullName -and -not $KnownTypes.ContainsKey($PublicType.FullName)) {
                $TypeAccelerators::Add($PublicType.FullName, $PublicType)
                $script:OwnedTypeAccelerators[$PublicType.FullName] = $PublicType
            }
        }
    }
    $ExecutionContext.SessionState.Module.OnRemove = {
        $Accelerators = [psobject].Assembly.GetType('System.Management.Automation.TypeAccelerators')
        foreach ($Name in @($script:OwnedTypeAccelerators.Keys)) {
            if ($Accelerators::Get.ContainsKey($Name) -and
                [object]::ReferenceEquals($Accelerators::Get[$Name], $script:OwnedTypeAccelerators[$Name])) {
                $Accelerators::Remove($Name) | Out-Null
            }
        }
    }
}

# PowerShell 7 adds the cmdlets of an assembly to this module only when it imports the assembly for the first time.
# Import-Module -Force would leave the module without commands: https://github.com/PowerShell/PowerShell/issues/20710
$ThisModule = $ExecutionContext.SessionState.Module
if ($PSEdition -eq 'Core' -and $Imported -and $ThisModule.ExportedCmdlets.Count -eq 0) {
    $AddCmdlet = [System.Management.Automation.PSModuleInfo].GetMethod('AddExportedCmdlet', [System.Reflection.BindingFlags] 'Instance, NonPublic')
    foreach ($Cmdlet in $Imported.ExportedCmdlets.Values) { $AddCmdlet.Invoke($ThisModule, @(, $Cmdlet)) | Out-Null }
    foreach ($Alias in $Imported.ExportedAliases.Values) { $ExecutionContext.SessionState.InvokeProvider.Item.Set("Alias:$($Alias.Name)", $Alias.Definition) | Out-Null }
}

Export-ModuleMember -Function '*' -Alias '*' -Cmdlet '*'
