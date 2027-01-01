<#
.SYNOPSIS
    Checks the documentation: every link inside the repository leads somewhere, and code shown from an example is the example's code.

.DESCRIPTION
    A code block that comes from a file has a comment right above it: <!-- from examples/play-clock/Patches.cs -->
    The block must then stand in that file, line for line (leading spaces aside), so a guide cannot show code that no longer builds.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$problems = [System.Collections.Generic.List[string]]::new()

# The name GitHub gives a heading: small letters, no marks, spaces as hyphens.
function Get-Anchors([string]$text) {
    $plain = [regex]::Replace($text, '(?ms)^\s*```.*?^\s*```', '')
    foreach ($heading in [regex]::Matches($plain, '(?m)^#{1,6} +(.+?)\s*$')) {
        $name = $heading.Groups[1].Value -replace '\[([^\]]*)\]\([^)]*\)', '$1'
        ($name.ToLowerInvariant() -replace '[^\p{L}\p{N}_\- ]', '') -replace ' ', '-'
    }
    foreach ($id in [regex]::Matches($plain, '<a id="([^"]+)"')) { $id.Groups[1].Value }
}

function Get-Lines([string]$text) { @($text -split '\r?\n' | ForEach-Object { $_.Trim() } | Where-Object { $_ }) }

function Test-Links([System.IO.FileInfo]$file, [string]$text) {
    $plain = [regex]::Replace($text, '(?ms)^\s*```.*?^\s*```', '')
    foreach ($link in [regex]::Matches($plain, '\]\(([^)\s]+)\)')) {
        $target = $link.Groups[1].Value
        if ($target -match '^[a-z]+:') { continue }
        $path, $anchor = $target -split '#', 2
        $full = if ($path) { Join-Path $file.DirectoryName $path } else { $file.FullName }
        if (-not (Test-Path -LiteralPath $full)) { $problems.Add("$($file.Name): $target does not exist"); continue }
        if ($anchor -and $full -like '*.md' -and (Get-Anchors (Get-Content -LiteralPath $full -Raw)) -cnotcontains $anchor) {
            $problems.Add("$($file.Name): $target has no such heading")
        }
    }
}

function Test-Code([System.IO.FileInfo]$file, [string]$text) {
    foreach ($block in [regex]::Matches($text, '(?ms)<!-- from (\S+) -->\s*^\s*```\w*\r?\n(.*?)^\s*```')) {
        $source = Join-Path $root $block.Groups[1].Value
        if (-not (Test-Path -LiteralPath $source)) { $problems.Add("$($file.Name): $($block.Groups[1].Value) does not exist"); continue }
        $shown = (Get-Lines $block.Groups[2].Value) -join "`n"
        $real = (Get-Lines (Get-Content -LiteralPath $source -Raw)) -join "`n"
        if (-not "`n$real`n".Contains("`n$shown`n")) { $problems.Add("$($file.Name): the code is not what $($block.Groups[1].Value) says") }
        $script:blocks++
    }
}

$blocks = 0
$files = @(Get-ChildItem (Join-Path $root 'docs'), (Join-Path $root 'examples') -Recurse -Filter *.md) +
    @(Get-Item (Join-Path $root 'README.md'), (Join-Path $root 'nuget/README.md'))
foreach ($file in $files) {
    $text = Get-Content -LiteralPath $file.FullName -Raw
    Test-Links $file $text
    Test-Code $file $text
}
if ($problems.Count) { $problems | ForEach-Object { Write-Host "FAIL $_" }; throw "$($problems.Count) problem(s) in the documentation" }
Write-Host "$($files.Count) pages: every link leads somewhere, $blocks code blocks match their example."
