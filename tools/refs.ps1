# Both local packaging and CI build against the same hash-pinned BepInEx, Unity and Noesis references.
. (Join-Path $PSScriptRoot 'bepinex.ps1')

$UnityVersion = '6000.0.84'
$UnitySha256 = '25c5a5009b775e727729acc28e0d9d910735ec4f4a2312d49a1c9235ccb152c6'
# Keel Audio (src\SeaPowerKeel.Audio) also needs the audio and web request modules: it plays clips and loads sound files.
$UnityRefs = 'UnityEngine.dll', 'UnityEngine.ImageConversionModule.dll', 'UnityEngine.CoreModule.dll', 'UnityEngine.IMGUIModule.dll', 'UnityEngine.TextRenderingModule.dll',
    'UnityEngine.AudioModule.dll', 'UnityEngine.UnityWebRequestModule.dll', 'UnityEngine.UnityWebRequestAudioModule.dll'
$NoesisVersion = '4.0.1'
$NoesisSha256 = 'cf9d89c8d17ef602353dc55fb60d0c9801ee8740efbc78033ea3317f54257cbe'

function New-NoesisReference([string]$root, [string]$core, [string]$destination) {
    $cache = Join-Path $root 'obj\noesis'
    New-Item -ItemType Directory -Force $cache | Out-Null
    $name = "noesis.gui.$NoesisVersion.nupkg"
    $nupkg = Join-Path $cache $name
    if (-not (Test-Path -LiteralPath $nupkg)) {
        $ProgressPreference = 'SilentlyContinue'
        Invoke-WebRequest -UseBasicParsing "https://api.nuget.org/v3-flatcontainer/noesis.gui/$NoesisVersion/$name" -OutFile $nupkg
    }
    $hash = (Get-FileHash -LiteralPath $nupkg -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -ne $NoesisSha256) { throw "Noesis.GUI $NoesisVersion is not the pinned package (SHA-256 $hash). Delete $nupkg and build again." }

    # Load from memory so a later packaging run can refresh the BepInEx cache in this PowerShell process.
    [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $core 'Mono.Cecil.dll'))) | Out-Null
    $bytes = [System.IO.MemoryStream]::new()
    try {
        $zip = [System.IO.Compression.ZipFile]::OpenRead($nupkg)
        try {
            $entry = $zip.GetEntry('lib/netstandard2.0/Noesis.GUI.dll').Open()
            try { $entry.CopyTo($bytes) } finally { $entry.Dispose() }
        } finally { $zip.Dispose() }
        $bytes.Position = 0
        $assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($bytes)
        try {
            # The public SDK and the Unity player use different assembly identities for these APIs.
            $assembly.Name.Name = 'Noesis.NoesisGUI'
            $assembly.Name.Version = [version]'0.0.0.0'
            $module = $assembly.MainModule
            $module.Name = 'Noesis.NoesisGUI.dll'
            $attribute = [Mono.Cecil.TypeReference]::new('System.Runtime.CompilerServices', 'ReferenceAssemblyAttribute', $module, $module.TypeSystem.CoreLibrary)
            $constructor = [Mono.Cecil.MethodReference]::new('.ctor', $module.TypeSystem.Void, $attribute)
            $constructor.HasThis = $true
            $assembly.CustomAttributes.Add([Mono.Cecil.CustomAttribute]::new($constructor))
            foreach ($type in $module.GetTypes()) {
                foreach ($method in $type.Methods) {
                    if ($method.HasBody) {
                        $method.Body = $null
                        $method.IsRuntime = $true
                    }
                }
            }
            $writer = [Mono.Cecil.WriterParameters]::new()
            $writer.Timestamp = 0
            $assembly.Write($destination, $writer)
        } finally { $assembly.Dispose() }
    } finally { $bytes.Dispose() }
}

# The loader needs Noesis. The starter, patcher and executables build with Unity and BepInEx alone.
function Get-PublicRefs([string]$root, [switch]$IncludeNoesis) {
    $core = Join-Path (Get-OfficialBepInEx $root) 'BepInEx\core'
    $cache = Join-Path $root 'obj\unity'
    New-Item -ItemType Directory -Force $cache | Out-Null
    $nupkg = Join-Path $cache "unityengine.modules.$UnityVersion.nupkg"
    if (-not (Test-Path $nupkg)) {
        $ProgressPreference = 'SilentlyContinue'
        Invoke-WebRequest "https://nuget.bepinex.dev/v3/package/unityengine.modules/$UnityVersion/unityengine.modules.$UnityVersion.nupkg" -OutFile $nupkg
    }
    $hash = (Get-FileHash $nupkg -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -ne $UnitySha256) { throw "UnityEngine.Modules $UnityVersion is not the pinned package (SHA-256 $hash). Delete $nupkg and build again." }
    $unpacked = Join-Path $cache 'unpacked'
    if (Test-Path $unpacked) { Remove-Item -Recurse -Force $unpacked }
    # Expand-Archive of Windows PowerShell 5.1 refuses any extension but .zip
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::ExtractToDirectory($nupkg, $unpacked)
    $managed = Join-Path $cache 'managed'
    New-Item -ItemType Directory -Force $managed | Out-Null
    foreach ($name in $UnityRefs) {
        # one fixed flavour of the package: a different folder would change the references written into the DLL
        Copy-Item (Join-Path $unpacked "lib\netstandard2.0\$name") $managed -Force
    }
    if ($IncludeNoesis) { New-NoesisReference $root $core (Join-Path $managed 'Noesis.NoesisGUI.dll') }
    return @{ ManagedDir = $managed; BepInExCore = $core }
}
