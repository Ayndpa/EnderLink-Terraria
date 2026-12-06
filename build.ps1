# Builds EnderLink for Terraria:
#   vanilla : out\EnderLink.Terraria.exe - the launcher + Terraria-side code, with the 64-bit EOS bridge, the EOS SDK
#             DLL and the EOS credentials embedded
#   tml     : out\EnderLink.tmod - the same Terraria-side code as a tModLoader mod (tml\EnderLink), carrying the same
#             bridge, SDK and credentials, plus the macOS bridge and SDK (out\mac, built on a Mac: -MacHost); also
#             written to tModLoader's Mods folder by tModLoader's own packer
# Requirements: VS 2022 Build Tools (x64 C++), .NET SDK 8+, the EOS C SDK and eos.local.properties (see
#               docs/DEVELOPMENT.md); Terraria (Steam, Windows) for vanilla, tModLoader (Steam) for tml.
# -Target all (default) builds what it finds a game for; naming a target makes a missing game an error.
# -MacHost user@host: build the macOS bridge over ssh (native/build-mac.sh) for the .tmod. Without it an existing
#  out\mac build is used if it was built from the current native/src; otherwise the .tmod is Windows only.
param(
    [ValidateSet('all', 'vanilla', 'tml')]
    [string]$Target = 'all',
    [string]$TerrariaDir = '',
    [string]$TmlDir = '',
    [string]$EosSdk = '',
    [string]$MacHost = '',
    [string]$Out = ''
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$outDir = Join-Path $root 'out'
$tmp = Join-Path $outDir 'tmp'
$creds = Join-Path $root 'eos.local.properties'

# ---------- versions: native/src/version.h is the source; the launcher and the mod must say the same
$version = [regex]::Match((Get-Content -Raw "$root\native\src\version.h"), 'kVersion\s*=\s*"([^"]+)"').Groups[1].Value
$launcherVersion = [regex]::Match((Get-Content -Raw "$root\src\Program.cs"), 'Version\s*=\s*"([^"]+)"').Groups[1].Value
$modVersion = [regex]::Match((Get-Content -Raw "$root\tml\EnderLink\build.txt"), '(?m)^version\s*=\s*(\S+)').Groups[1].Value
if (-not $version -or $version -ne $launcherVersion -or $version -ne $modVersion) {
    throw "version mismatch: native/src/version.h '$version', src/Program.cs '$launcherVersion', tml/EnderLink/build.txt '$modVersion'"
}
Write-Host "EnderLink $version"

# ---------- inputs
if (-not $EosSdk) {
    $EosSdk = @($env:EOS_SDK, (Join-Path $root 'third_party\eos\SDK'), (Join-Path $root '..\Minecraft\third_party\eos\SDK')) |
        Where-Object { $_ -and (Test-Path (Join-Path $_ 'Include\eos_sdk.h')) } | Select-Object -First 1
}
if (-not $EosSdk) {
    throw 'EOS SDK missing: download the C SDK from https://dev.epicgames.com/portal and unzip it to third_party\eos\SDK (or pass -EosSdk)'
}
$EosSdk = (Resolve-Path $EosSdk).Path
if (-not (Test-Path $creds)) { throw "EOS credentials missing: create $creds (see eos.example.properties)" }
foreach ($k in 'product_id', 'sandbox_id', 'deployment_id', 'client_id', 'client_secret') {
    if (-not (Select-String -Path $creds -Pattern "^$k=\S+" -Quiet)) { throw "$creds has no $k" }
}

function Find-SteamGame([string]$folder, [string]$file) {
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    $libs = @()
    if ($steam) {
        $libs += $steam
        $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
        if (Test-Path $vdf) { $libs += [regex]::Matches((Get-Content -Raw $vdf), '"path"\s*"([^"]+)"') | ForEach-Object { $_.Groups[1].Value -replace '\\\\', '\' } }
    }
    $libs | ForEach-Object { Join-Path $_ "steamapps\common\$folder" } | Where-Object { Test-Path (Join-Path $_ $file) } | Select-Object -First 1
}

$doVanilla = $Target -in 'all', 'vanilla'
$doTml = $Target -in 'all', 'tml'
if ($doVanilla) {
    if (-not $TerrariaDir) { $TerrariaDir = $env:TERRARIA_DIR }
    if (-not $TerrariaDir) { $TerrariaDir = Find-SteamGame 'Terraria' 'Terraria.exe' }
    if (-not $TerrariaDir -or -not (Test-Path (Join-Path $TerrariaDir 'Terraria.exe'))) {
        if ($Target -eq 'vanilla') { throw 'Terraria not found (pass -TerrariaDir or set TERRARIA_DIR)' }
        Write-Warning 'Terraria not found: skipping EnderLink.Terraria.exe'
        $doVanilla = $false
    } else {
        $TerrariaDir = (Resolve-Path $TerrariaDir).Path
        Write-Host "Terraria  : $TerrariaDir"
    }
}
if ($doTml) {
    if (-not $TmlDir) { $TmlDir = $env:TML_DIR }
    if (-not $TmlDir) { $TmlDir = Find-SteamGame 'tModLoader' 'tModLoader.dll' }
    if (-not $TmlDir -or -not (Test-Path (Join-Path $TmlDir 'tMLMod.targets'))) {
        if ($Target -eq 'tml') { throw 'tModLoader not found (pass -TmlDir or set TML_DIR)' }
        Write-Warning 'tModLoader not found: skipping EnderLink.tmod'
        $doTml = $false
    } else {
        $TmlDir = (Resolve-Path $TmlDir).Path
        Write-Host "tModLoader: $TmlDir"
    }
}
if (-not $doVanilla -and -not $doTml) { throw 'nothing to build: neither Terraria nor tModLoader was found' }
Write-Host "EOS SDK   : $EosSdk"

if (Test-Path $tmp) { Remove-Item -Recurse -Force $tmp }
New-Item -ItemType Directory -Force $tmp, "$tmp\native", "$tmp\payload", "$tmp\ref" | Out-Null

# ---------- native bridge (x64: the EOS SDK has no 32-bit Windows build)
$vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -property installationPath
$vcvars = Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat'
$cl = "cl /nologo /utf-8 /wd4819 /std:c++17 /O2 /MT /EHsc /W3 /D_CRT_SECURE_NO_WARNINGS " +
      "/I`"$EosSdk\Include`" `"$root\native\src\*.cpp`" /Fo`"$tmp\native\\`" /Fe`"$tmp\native\enderlink-bridge.exe`" " +
      "/link /LIBPATH:`"$EosSdk\Lib`""
cmd /c "call `"$vcvars`" >nul 2>nul && $cl"
if ($LASTEXITCODE -ne 0) { throw 'native build failed' }
Copy-Item "$tmp\native\enderlink-bridge.exe", "$EosSdk\Bin\EOSSDK-Win64-Shipping.dll" "$tmp\payload\"
# credentials ship inside the exe / .tmod (game clients need them); out\ and tml\EnderLink\payload\ are git-ignored
Copy-Item $creds "$tmp\payload\eos.properties"

# ---------- vanilla: EnderLink.Terraria.exe
if ($doVanilla) {
    # ReLogic.dll (compile-time reference): an embedded resource of Terraria.exe
    $exe = Join-Path $TerrariaDir 'Terraria.exe'
    $fs = [IO.File]::OpenRead($exe)
    try {
        $pe = [System.Reflection.PortableExecutable.PEReader]::new($fs)
        $md = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
        $base = 0
        if (-not $pe.PEHeaders.TryGetDirectoryOffset($pe.PEHeaders.CorHeader.ResourcesDirectory, [ref]$base)) { throw 'Terraria.exe has no resources' }
        $found = $false
        foreach ($h in $md.ManifestResources) {
            $r = $md.GetManifestResource($h)
            if ($md.GetString($r.Name) -ne 'Terraria.Libraries.ReLogic.ReLogic.dll') { continue }
            $br = [IO.BinaryReader]::new($fs)
            $fs.Position = $base + $r.Offset
            $len = $br.ReadInt32()
            [IO.File]::WriteAllBytes("$tmp\ref\ReLogic.dll", $br.ReadBytes($len))
            $found = $true
        }
        if (-not $found) { throw 'ReLogic.dll not found in Terraria.exe' }
    } finally { $fs.Dispose() }

    dotnet build "$root\src\EnderLink.Terraria.csproj" -c Release -nologo -v q `
        "-p:TerrariaDir=$TerrariaDir" "-p:RefDir=$tmp\ref" "-p:PayloadDir=$tmp\payload" "-p:OutputPath=$tmp\bin\\" "-p:BaseIntermediateOutputPath=$tmp\obj\\"
    if ($LASTEXITCODE -ne 0) { throw 'C# build failed' }

    $final = if ($Out) { $Out } else { Join-Path $outDir 'EnderLink.Terraria.exe' }
    Copy-Item "$tmp\bin\EnderLink.Terraria.exe" $final -Force
    Write-Host "built $final"
}

# ---------- tModLoader: EnderLink.tmod
if ($doTml) {
    $mod = Join-Path $root 'tml\EnderLink'
    $payload = Join-Path $mod 'payload'
    if (Test-Path $payload) { Remove-Item -Recurse -Force $payload }
    New-Item -ItemType Directory -Force $payload | Out-Null
    Copy-Item "$tmp\payload\*" $payload

    # macOS: the bridge must be built on a Mac. out\mac\source.txt records which native/src it was built from.
    $macDir = Join-Path $outDir 'mac'
    $srcHash = (Get-ChildItem "$root\native\src" -File | Sort-Object Name | ForEach-Object { (Get-FileHash $_.FullName -Algorithm SHA256).Hash }) -join ''
    $srcHash = (Get-FileHash -InputStream ([IO.MemoryStream]::new([Text.Encoding]::ASCII.GetBytes($srcHash))) -Algorithm SHA256).Hash
    if ($MacHost) {
        Write-Host "building the macOS bridge on $MacHost"
        $remote = '~/enderlink-terraria-build'
        $sdkParent = Split-Path $EosSdk -Parent
        $sdkName = Split-Path $EosSdk -Leaf
        cmd /c "tar -cf - -C `"$root`" native/src native/build-mac.sh -C `"$sdkParent`" $sdkName/Include $sdkName/Bin/libEOSSDK-Mac-Shipping.dylib | ssh -o BatchMode=yes $MacHost `"rm -rf $remote && mkdir -p $remote && cd $remote && tar -xf - && sh native/build-mac.sh $sdkName`""
        if ($LASTEXITCODE -ne 0) { throw 'macOS build failed' }
        if (Test-Path $macDir) { Remove-Item -Recurse -Force $macDir }
        New-Item -ItemType Directory -Force $macDir | Out-Null
        scp -q -o BatchMode=yes "${MacHost}:$remote/out/mac/enderlink-bridge" "${MacHost}:$remote/out/mac/libEOSSDK-Mac-Shipping.dylib" "$macDir\"
        if ($LASTEXITCODE -ne 0) { throw 'copying the macOS bridge back failed' }
        Set-Content (Join-Path $macDir 'source.txt') $srcHash
    }
    $stamp = Join-Path $macDir 'source.txt'
    if ((Test-Path $stamp) -and (Get-Content $stamp -Raw).Trim() -eq $srcHash -and (Test-Path "$macDir\enderlink-bridge") -and (Test-Path "$macDir\libEOSSDK-Mac-Shipping.dylib")) {
        Copy-Item "$macDir\enderlink-bridge", "$macDir\libEOSSDK-Mac-Shipping.dylib" $payload
        Write-Host 'macOS     : included'
    } elseif (Test-Path $stamp) {
        Write-Warning 'out\mac was built from an older native/src: the .tmod is Windows only (pass -MacHost to rebuild it)'
    } else {
        Write-Warning 'no macOS bridge (out\mac): the .tmod is Windows only (pass -MacHost user@mac to build it)'
    }

    # tMLMod.targets compiles against tModLoader, then runs "dotnet tModLoader.dll -server -build" to pack the mod
    $log = Join-Path $tmp 'tml-build.log'
    dotnet build "$mod\EnderLink.csproj" -c Release -nologo -v q "-p:tMLDir=$TmlDir" 2>&1 | Tee-Object -FilePath $log
    if ($LASTEXITCODE -ne 0) { throw "tModLoader build failed (see $log)" }

    # the packer writes to <tModLoader save folder>\Mods; it prints where
    $tmod = Select-String -Path $log -Pattern '([A-Za-z]:\\[^"\r\n]*EnderLink\.tmod)' | ForEach-Object { $_.Matches[0].Groups[1].Value } | Select-Object -Last 1
    if (-not $tmod -or -not (Test-Path $tmod)) {
        $tmod = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'My Games\Terraria\tModLoader\Mods\EnderLink.tmod'
    }
    if (-not (Test-Path $tmod)) { throw "EnderLink.tmod not found after the build (see $log)" }
    Copy-Item $tmod (Join-Path $outDir 'EnderLink.tmod') -Force
    Write-Host "built $(Join-Path $outDir 'EnderLink.tmod') (installed: $tmod)"
}
