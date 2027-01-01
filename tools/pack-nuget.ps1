<#
.SYNOPSIS
    Builds the NuGet package Keel.ModLoader into dist\nuget and proves it with a sample mod.

.DESCRIPTION
    Keel is built against the public, hash-pinned references (tools\refs.ps1), so it needs no game files. The package gets the
    reference assemblies of Keel and Keel Audio (their public API without code). Then nuget\sample is built against the fresh package; its output
    may hold nothing but its own DLL. This is what .github\workflows\nuget.yml runs. It publishes nothing.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'refs.ps1')
$refs = Get-PublicRefs $root -IncludeNoesis

$loader = Join-Path $root 'src/SeaPowerKeel'
$version = ([xml](Get-Content (Join-Path $loader 'SeaPowerKeel.csproj'))).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$harmony = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $refs.BepInExCore '0Harmony.dll')).Version.ToString(3)

dotnet build (Join-Path $loader 'SeaPowerKeel.csproj') -c Release -p:Deploy=false -p:ProduceReferenceAssembly=true `
    "-p:ManagedDir=$($refs.ManagedDir)" "-p:BepInExCore=$($refs.BepInExCore)"
if ($LASTEXITCODE -ne 0) { throw 'Build failed: SeaPowerKeel' }
$audio = Join-Path $root 'src/SeaPowerKeel.Audio'
dotnet build (Join-Path $audio 'SeaPowerKeel.Audio.csproj') -c Release -p:Deploy=false -p:ProduceReferenceAssembly=true `
    "-p:ManagedDir=$($refs.ManagedDir)" "-p:BepInExCore=$($refs.BepInExCore)"
if ($LASTEXITCODE -ne 0) { throw 'Build failed: SeaPowerKeel.Audio' }

$out = Join-Path $root 'dist/nuget'
if (Test-Path $out) { Remove-Item -Recurse -Force $out }
# NuGet names a packed file after its source, so the library gets its real name back first (.bin only hides it from mod scanners).
$anchorChain = Join-Path $root 'obj/nuget/AnchorChain.dll'
New-Item -ItemType Directory -Force (Split-Path -Parent $anchorChain) | Out-Null
Copy-Item (Join-Path $root 'lib/AnchorChain.keel.bin') $anchorChain -Force

dotnet pack (Join-Path $root 'nuget/Keel.ModLoader.csproj') -c Release "-p:KeelVersion=$version" "-p:HarmonyXVersion=$harmony" `
    "-p:KeelReference=$(Join-Path $loader 'obj/Release/netstandard2.1/ref/SeaPowerKeel.dll')" `
    "-p:AudioReference=$(Join-Path $audio 'obj/Release/netstandard2.1/ref/SeaPowerKeel.Audio.dll')" `
    "-p:AudioTexts=$(Join-Path $audio 'obj/Release/netstandard2.1/SeaPowerKeel.Audio.xml')" "-p:AnchorChainReference=$anchorChain"
if ($LASTEXITCODE -ne 0) { throw 'Pack failed: Keel.ModLoader' }

# Its own package folder: NuGet keeps a version it has seen, and would test yesterday's package again.
$sample = Join-Path $root 'nuget/sample'
$packages = Join-Path $root 'obj/nuget-sample'
if (Test-Path (Join-Path $packages 'keel.modloader')) { Remove-Item -Recurse -Force (Join-Path $packages 'keel.modloader') }
foreach ($dir in 'bin', 'obj') {
    if (Test-Path (Join-Path $sample $dir)) { Remove-Item -Recurse -Force (Join-Path $sample $dir) }
}
dotnet build (Join-Path $sample 'SampleMod.csproj') -c Release "-p:KeelVersion=$version" "-p:RestorePackagesPath=$packages"
if ($LASTEXITCODE -ne 0) { throw 'The sample mod does not build against the package' }
$dlls = @(Get-ChildItem (Join-Path $sample 'bin') -Recurse -Filter *.dll | ForEach-Object Name)
if ("$dlls" -ne 'SampleMod.dll') { throw "The package put DLLs into the mod's build: $dlls" }

Write-Host "Packed Keel.ModLoader $version (HarmonyX $harmony) into $out; the sample mod builds against it."
