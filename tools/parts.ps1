# Dot-sourced by package.ps1 and style-check.ps1: Keel's parts, found and never named. A part is a project with a KeelPartId
# (docs\keel-parts.md), under src\ or in a submodule under external\.

# Every submodule that was not cloned is left out with a warning. Only the contract cannot be: Keel itself is built against it.
function Test-Submodules([string]$root) {
    foreach ($line in Select-String -LiteralPath (Join-Path $root '.gitmodules') -Pattern '^\s*path\s*=\s*(.+?)\s*$') {
        $path = $line.Matches[0].Groups[1].Value
        $folder = Join-Path $root $path
        if ((Test-Path -LiteralPath $folder) -and (Get-ChildItem -LiteralPath $folder -Force | Select-Object -First 1)) { continue }
        if ($path -eq 'external/keel-contract') { throw "$path is missing. Run git submodule update --init first." }
        Write-Warning "$path was skipped. Run git submodule update --init to include it."
    }
}

function Get-KeelParts([string]$root) {
    $contract = Join-Path $root 'external/keel-contract'
    foreach ($folder in 'src', 'external') {
        Get-ChildItem (Join-Path $root $folder) -Recurse -Filter *.csproj | Sort-Object FullName |
            Where-Object { -not $_.FullName.StartsWith($contract) } | ForEach-Object {
                $group = ([xml](Get-Content -LiteralPath $_.FullName)).Project.PropertyGroup
                if (-not ($group.KeelPartId | Where-Object { $_ })) { return }
                $name = $group.AssemblyName | Where-Object { $_ } | Select-Object -First 1
                if (-not $name) { $name = $_.BaseName }
                $built = Join-Path $_.DirectoryName "bin/Release/netstandard2.1/$name"
                [pscustomobject]@{ Project = $_.FullName; Files = "$built.dll", "$built.part.ini" }
            }
    }
}
