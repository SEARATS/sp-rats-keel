<#
.SYNOPSIS
    Builds every mod in examples\ against the package in dist\nuget (tools\pack-nuget.ps1 makes it).

.DESCRIPTION
    The guides in docs\modding take their code from these mods, so a change to Keel's public API that breaks an author's mod
    shows here. Each mod is built in a copy, and its folder may hold nothing but its own DLL and the files of its mod\ folder.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$package = @(Get-ChildItem (Join-Path $root 'dist/nuget') -Filter 'Keel.ModLoader.*.nupkg' -ErrorAction SilentlyContinue)
if ($package.Count -ne 1) { throw 'dist\nuget needs exactly one Keel.ModLoader package: run tools\pack-nuget.ps1 first' }
$version = $package[0].BaseName -replace '^Keel\.ModLoader\.'

$work = Join-Path $root 'obj/examples'
if (Test-Path $work) { Remove-Item -Recurse -Force $work }
# Its own package folder, like the sample of pack-nuget.ps1: NuGet would take a package of the same version it has seen before.
$packages = Join-Path $work 'packages'
foreach ($example in Get-ChildItem (Join-Path $root 'examples') -Directory) {
    $copy = Join-Path $work $example.Name
    Copy-Item $example.FullName $copy -Recurse
    foreach ($dir in 'bin', 'obj', 'dist') {
        if (Test-Path (Join-Path $copy $dir)) { Remove-Item -Recurse -Force (Join-Path $copy $dir) }
    }
    $project = Get-ChildItem $copy -Filter *.csproj
    dotnet build $project.FullName -c Release -warnaserror "-p:KeelVersion=$version" "-p:RestorePackagesPath=$packages" `
        "-p:RestoreConfigFile=$(Join-Path $root 'examples/fresh.config')"
    if ($LASTEXITCODE -ne 0) { throw "The example $($example.Name) does not build against Keel.ModLoader $version" }

    $made = @(Get-ChildItem (Join-Path $copy "dist/$($project.BaseName)") -Recurse -File | ForEach-Object Name | Sort-Object)
    $expected = @("$($project.BaseName).dll") + @(Get-ChildItem (Join-Path $copy 'mod') -Recurse -File | ForEach-Object Name) | Sort-Object
    if ("$made" -ne "$expected") { throw "The mod folder of $($example.Name) holds '$made', expected '$expected'" }
}
Write-Host "Every example builds against Keel.ModLoader $version."
