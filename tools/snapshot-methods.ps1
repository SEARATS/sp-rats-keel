param(
    [Parameter(Mandatory)][string]$BuildVersion,
    [string]$GameDir = $(if ($env:GameDir) { $env:GameDir } else { 'E:\Games\steamapps\common\Sea Power' }),
    [string]$ManagedDir,
    [Alias('BinariesRepo')][string]$HistoryRepo = (Join-Path $PSScriptRoot '..\external\sp-method-history')
)

$ErrorActionPreference = 'Stop'
if (!$ManagedDir) { $ManagedDir = Join-Path $GameDir 'Sea Power_Data\Managed' }
if (!(Test-Path -LiteralPath (Join-Path $HistoryRepo '.git'))) {
    throw 'Initialize external/sp-method-history or pass -HistoryRepo pointing at a SEARATS/sp-method-history checkout.'
}

dotnet run -c Release --project (Join-Path $PSScriptRoot 'offline-check') "-p:GameDir=$GameDir" -- `
    --snapshot-methods $BuildVersion $ManagedDir (Join-Path $HistoryRepo 'keel\method-history-v1')
if ($LASTEXITCODE -ne 0) { throw 'Could not generate the method history snapshot.' }
