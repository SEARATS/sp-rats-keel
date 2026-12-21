# Offline CLI regression check. Pass the path to a packaged KeelSetup.exe with its starter and patcher.
param([Parameter(Mandatory)][string]$SetupExe)
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ("KeelSetup-" + [guid]::NewGuid())
$game = Join-Path $root 'Sea Power'
$exe = Join-Path $root 'KeelSetup.exe'

function Invoke-SetupCheck([string]$Command, [string]$Answer, [int]$Expected, [string]$Pattern) {
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = $exe
    $info.Arguments = $Command + ' --game-dir "' + $game + '\\"'
    $info.UseShellExecute = $false
    $info.RedirectStandardInput = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $process = [Diagnostics.Process]::Start($info)
    if ($Answer.Length) { $process.StandardInput.Write($Answer) }
    $process.StandardInput.Close()
    if (!$process.WaitForExit(10000)) {
        $process.Kill()
        throw "Timed out running $Command"
    }
    $output = $process.StandardOutput.ReadToEnd() + $process.StandardError.ReadToEnd()
    if ($process.ExitCode -ne $Expected -or $output -notmatch $Pattern) {
        throw "$Command exited $($process.ExitCode): $output"
    }
    Write-Host "Passed $Command (exit $Expected)"
}

New-Item -ItemType Directory -Path $root | Out-Null
try {
    Copy-Item -LiteralPath $SetupExe -Destination $exe
    $package = Split-Path (Resolve-Path $SetupExe).Path
    foreach ($file in 'copy-to-BepInEx-plugins\SeaPowerKeel.Stub.dll', 'SeaPowerKeel.Patcher.dll') {
        $destination = Join-Path $root $file
        New-Item -ItemType Directory -Path (Split-Path $destination) -Force | Out-Null
        Copy-Item -LiteralPath (Join-Path $package $file) -Destination $destination
    }
    foreach ($file in 'Sea Power\Sea Power.exe', 'Sea Power\winhttp.dll', 'Sea Power\BepInEx\core\BepInEx.dll',
        'Sea Power\BepInEx\plugins\AnchorChain.Preloader.dll') {
        New-Item -ItemType File -Path (Join-Path $root $file) -Force | Out-Null
    }
    foreach ($answer in @("no`n", "`n", "")) {
        Invoke-SetupCheck install $answer 3 '(?s)Rename .*AnchorChain.*Proceed.*Cancelled'
        if (Test-Path "$game\keel-setup.txt") { throw 'Cancelled install wrote a manifest' }
    }
    Invoke-SetupCheck 'install --dry-run --force' '' 2 'KeelSetup.exe'
    Invoke-SetupCheck 'install --dry-run' '' 0 '(?s)Add .*Stub.*Dry run complete'
    if (Test-Path "$game\keel-setup.txt") { throw 'Dry run wrote a manifest' }
    Invoke-SetupCheck 'install --force --yes' '' 2 'KeelSetup.exe'
    Invoke-SetupCheck install "YES`n" 0 'Installed Keel'
    Invoke-SetupCheck restore "n`n" 3 '(?s)Move .*AnchorChain.*Delete .*Stub.*Cancelled'
    Invoke-SetupCheck status '' 0 '(?s)Keel starter installed: True.*patcher installed: True.*Installation complete: True'
    $stub = Join-Path $game 'BepInEx\plugins\SeaPowerKeel.Stub.dll'
    $patcher = Join-Path $game 'BepInEx\patchers\SeaPowerKeel.Patcher.dll'
    Remove-Item -LiteralPath $patcher
    Invoke-SetupCheck status '' 0 '(?s)patcher installed: False.*Installation complete: False'
    Set-Content -LiteralPath $patcher -Value 'broken'
    Invoke-SetupCheck status '' 0 '(?s)patcher installed: False.*Installation complete: False'
    Invoke-SetupCheck restore "y`n" 0 'Restore complete'
    Invoke-SetupCheck 'install --yes' '' 0 '(?s)Planned changes:.*Installed Keel'
    Invoke-SetupCheck 'restore --force' '' 0 '(?s)Planned changes:.*Restore complete'
    Invoke-SetupCheck restore '' 0 'Nothing to restore'
    if (!(Test-Path "$game\BepInEx\plugins\AnchorChain.Preloader.dll")) { throw 'Missing restored preloader' }

    New-Item -ItemType File -Path $stub -Value 'manual starter' -Force | Out-Null
    New-Item -ItemType File -Path $patcher -Value 'manual patcher' -Force | Out-Null
    $original = (Get-FileHash -LiteralPath $stub,$patcher).Hash -join ','
    Invoke-SetupCheck 'install --dry-run' '' 0 '(?s)Back up .*Stub.*Back up .*Patcher.*Dry run complete'
    if ((Test-Path "$stub.keel-backup") -or (Test-Path "$patcher.keel-backup")) { throw 'Dry run created backups' }
    Invoke-SetupCheck 'install --force' '' 0 'Backed up'
    Invoke-SetupCheck 'install --yes' '' 0 'Installed Keel'
    Invoke-SetupCheck 'restore --dry-run' '' 0 '(?s)Restore .*Patcher.*Restore .*Stub.*Dry run complete'
    Invoke-SetupCheck status '' 0 'Installation complete: True'
    Move-Item -LiteralPath "$stub.keel-backup" -Destination "$stub.hidden"
    Invoke-SetupCheck 'restore --force' '' 1 'Cannot restore original'
    Invoke-SetupCheck status '' 0 'Installation complete: True'
    Move-Item -LiteralPath "$stub.hidden" -Destination "$stub.keel-backup"
    Invoke-SetupCheck 'restore --yes' '' 0 'Restore complete'
    if (((Get-FileHash -LiteralPath $stub,$patcher).Hash -join ',') -ne $original) { throw 'Manual DLLs changed' }
    if ((Test-Path "$stub.keel-backup") -or (Test-Path "$patcher.keel-backup")) { throw 'Backups left behind' }
}
finally {
    Remove-Item -LiteralPath $root -Recurse -Force
}
