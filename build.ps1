# Builds out\EnderLink.Terraria.exe: the launcher + Terraria-side code, with the 64-bit EOS bridge, the EOS SDK DLL and
# the EOS credentials embedded.
# Requirements: VS 2022 Build Tools (x64 C++), .NET SDK 6+ (the .NET Framework 4.8 reference assemblies come from
#               NuGet), Terraria (Steam, Windows), the EOS C SDK and eos.local.properties (see docs/DEVELOPMENT.md).
param(
    [string]$TerrariaDir = '',
    [string]$EosSdk = '',
    [string]$Out = ''
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$outDir = Join-Path $root 'out'
$tmp = Join-Path $outDir 'tmp'
$creds = Join-Path $root 'eos.local.properties'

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
if (-not $TerrariaDir) { $TerrariaDir = $env:TERRARIA_DIR }
if (-not $TerrariaDir) {
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    $libs = @()
    if ($steam) {
        $libs += $steam
        $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
        if (Test-Path $vdf) { $libs += [regex]::Matches((Get-Content -Raw $vdf), '"path"\s*"([^"]+)"') | ForEach-Object { $_.Groups[1].Value -replace '\\\\', '\' } }
    }
    $TerrariaDir = $libs | ForEach-Object { Join-Path $_ 'steamapps\common\Terraria' } | Where-Object { Test-Path (Join-Path $_ 'Terraria.exe') } | Select-Object -First 1
}
if (-not $TerrariaDir -or -not (Test-Path (Join-Path $TerrariaDir 'Terraria.exe'))) { throw 'Terraria not found (pass -TerrariaDir or set TERRARIA_DIR)' }
$TerrariaDir = (Resolve-Path $TerrariaDir).Path
Write-Host "Terraria: $TerrariaDir"
Write-Host "EOS SDK : $EosSdk"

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
# credentials ship inside the exe (game clients need them); out\ is git-ignored
Copy-Item $creds "$tmp\payload\eos.properties"

# ---------- ReLogic.dll (compile-time reference): an embedded resource of Terraria.exe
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

# ---------- C#
dotnet build "$root\src\EnderLink.Terraria.csproj" -c Release -nologo -v q `
    "-p:TerrariaDir=$TerrariaDir" "-p:RefDir=$tmp\ref" "-p:PayloadDir=$tmp\payload" "-p:OutputPath=$tmp\bin\\" "-p:BaseIntermediateOutputPath=$tmp\obj\\"
if ($LASTEXITCODE -ne 0) { throw 'C# build failed' }

$final = if ($Out) { $Out } else { Join-Path $outDir 'EnderLink.Terraria.exe' }
Copy-Item "$tmp\bin\EnderLink.Terraria.exe" $final -Force
Write-Host "built $final"
