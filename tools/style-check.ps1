<#
.SYNOPSIS
    Checks Keel's code style (.editorconfig) without changing a file: whitespace and line breaks, and no unused usings.
    Runs against the public, hash-pinned references (tools\refs.ps1), so it needs no game files. This is what
    .github\workflows\tests.yml runs. -Fix applies the changes instead of only listing them.
#>
param([switch]$Fix)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'refs.ps1')
$public = Get-PublicRefs $root -IncludeNoesis
# dotnet format takes no build properties: MSBuild reads them from the environment instead.
$env:ManagedDir = $public.ManagedDir
$env:BepInExCore = $public.BepInExCore

$projects = @(
    'src\SeaPowerKeel\SeaPowerKeel.csproj',
    'src\SeaPowerKeel.Stub\SeaPowerKeel.Stub.csproj',
    'src\SeaPowerKeel.Patcher\SeaPowerKeel.Patcher.csproj',
    'src\SeaPowerKeel.Setup\SeaPowerKeel.Setup.csproj',
    'src\SeaPowerKeel.Watcher\SeaPowerKeel.Watcher.csproj',
    'tools\offline-check\SeaPowerKeel.OfflineCheck.csproj',
    'tools\loading-preview\LoadingPreview.csproj',
    'tests\SeaPowerKeel.Tests\SeaPowerKeel.Tests.csproj'
)
# Keel's parts in this repository; one under external\ is checked in its own.
. (Join-Path $PSScriptRoot 'parts.ps1')
$projects += Get-KeelParts $root | ForEach-Object { [IO.Path]::GetRelativePath($root, $_.Project) } | Where-Object { $_ -like 'src*' }
$verify = @()
if (-not $Fix) { $verify += '--verify-no-changes' }
$failed = @()
# dotnet format writes notes to stderr; only its exit code counts
$ErrorActionPreference = 'Continue'
foreach ($p in $projects) {
    $path = Join-Path $root $p
    # Restore first: dotnet format's own restore could not find the dotnet CLI on the GitHub runner (2026-11-30, PR 46).
    dotnet restore $path
    if ($LASTEXITCODE -ne 0) { $failed += $p; continue }
    dotnet format $path --no-restore --severity warn @verify
    if ($LASTEXITCODE -ne 0) { $failed += $p }
}
if ($failed) { throw "Style check failed in: $($failed -join ', '). Run tools\style-check.ps1 -Fix and commit the result." }
