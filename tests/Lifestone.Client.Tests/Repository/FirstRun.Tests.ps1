#requires -Version 7.0
# All game and server entry points are stand-ins in a disposable checkout.
param([Parameter(Mandatory)] [string]$Fixture)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
Import-Module "$repo/tools/lib/FirstRun.psm1" -DisableNameChecking
$version = (Get-Content "$repo/global.json" -Raw | ConvertFrom-Json).sdk.version
$win = Get-StartPackages windows x64
foreach ($cpu in 'arm64','x64') {
    $mac = Get-StartPackages macos $cpu
    if (!$mac.SDK.url.EndsWith("dotnet-sdk-$version-osx-$cpu.tar.gz") -or
        !$mac.Godot.url.EndsWith('_mono_macos.universal.zip')) { throw "Wrong Mac packages for $cpu" }
}
if (!$win.SDK.url.EndsWith("dotnet-sdk-$version-win-x64.zip")) { throw 'Wrong Windows SDK' }

$root = Join-Path $Fixture 'Game setup'
$data = Join-Path $Fixture 'My AC files'
$cache = Join-Path $root 'cache/launcher'
foreach ($dir in $data, "$root/tools/lib", "$root/server/lib", $cache) {
    [IO.Directory]::CreateDirectory($dir) | Out-Null
}
foreach ($file in 'start.ps1','first-run.json','lib/FirstRun.psm1','lib/Sprint.psm1','lib/Toolchain.psm1') {
    Copy-Item -LiteralPath "$repo/tools/$file" -Destination "$root/tools/$file"
}
# Prove the checksum is tested before extraction, then exercise the real zip reader.
$src = Join-Path $Fixture 'package'
[IO.Directory]::CreateDirectory($src) | Out-Null
[IO.File]::WriteAllText("$src/dotnet.exe", 'fixture')
$zip = Join-Path $Fixture 'tiny.zip'
[IO.Compression.ZipFile]::CreateFromDirectory($src, $zip)
$out = Join-Path $Fixture 'extract'
$unpack = { param($p,$file,$dest) Expand-StartPackage $p $file $dest }
try {
    & (Get-Module FirstRun) $unpack $win.SDK $zip $out
    throw 'Accepted a corrupt download'
} catch {
    if ($_.Exception.Message -notlike 'Checksum mismatch*' -or (Test-Path $out)) { throw }
}
$win.SDK.sha512 = (Get-FileHash -LiteralPath $zip -Algorithm SHA512).Hash
& (Get-Module FirstRun) $unpack $win.SDK $zip $out

foreach ($file in Get-StartDataFiles Explore) { [IO.File]::WriteAllText("$data/$file", '') }
if ((Find-StartData @($data) Explore) -ne $data -or (Find-StartData @($data) Play)) { throw 'Wrong data requirements' }
[IO.File]::WriteAllText("$data/client_local_English.dat", '')
$env:LIFESTONE_DAT_DIR = $data
Import-Module "$repo/server/lib/LifestoneServer.psm1" -DisableNameChecking
if ((Get-LsConfig).DatDir -ne $data) { throw 'ACE and the game must share the selected folder' }

$env:LIFESTONE_DAT_DIR = $env:LIFESTONE_DOTNET_ROOT = $env:LIFESTONE_GODOT = $null
# A fixture inside a checkout must never inherit its main server.
$env:LIFESTONE_SERVER_RUNTIME = [IO.Directory]::CreateDirectory("$root/server/runtime").FullName
$env:FIXTURE_LOG = Join-Path $Fixture 'calls'
$env:FIXTURE_DATA = $data
$packages = if ($IsMacOS) { Get-StartPackages macos ([Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant()) } else { $win }
foreach ($package in $packages.Values) {
    $dir = Get-StartFolder $package $cache
    if ($package.exe -like 'Godot_*.exe') { $dir = Join-Path $dir ([IO.Path]::GetFileNameWithoutExtension($package.url)) }
    $exe = Join-Path $dir $package.exe
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($exe)) | Out-Null
    [IO.File]::WriteAllText($exe, 'not run')
}
Set-Content "$root/server/lib/LifestoneServer.psm1" @'
function Get-LsConfig { @{} }
function Get-LsNativeMariaDbPrefix { 'fixture' }
function Get-LsBackendState { @{ Ace=$false; Stray=@(); MariaDb=$false; ModReady=$false } }
'@
foreach ($name in 'tools/godot','server/setup-server','tools/play','tools/sprint','tools/gear-page') {
    Set-Content "$root/$name.ps1" @'
if ($MyInvocation.MyCommand.Name -ne 'gear-page.ps1' -and $env:LIFESTONE_DAT_DIR -ne $env:FIXTURE_DATA) { exit 4 }
if (!$env:LIFESTONE_DOTNET_ROOT) { exit 5 }
Add-Content $env:FIXTURE_LOG $MyInvocation.MyCommand.Name
'@
}
$pwsh = (Get-Process -Id $PID).Path
$start = "$root/tools/start.ps1"
& $pwsh -NoProfile -NonInteractive -File $start -Mode Check -DatDir $data
if ($LASTEXITCODE -or (Test-Path "$cache/game-folder.txt")) { throw 'Check must not save a path' }
'4','no' | & $pwsh -NoProfile -File $start
if ($LASTEXITCODE -or (Test-Path $env:FIXTURE_LOG)) { throw 'Cancelled sprint must not launch' }
'1',$data | & $pwsh -NoProfile -File $start
if ($LASTEXITCODE) { throw 'Explore failed' }
foreach ($mode in 'Play','Gear') {
    & $pwsh -NoProfile -NonInteractive -File $start -Mode $mode
    if ($LASTEXITCODE) { throw "$mode failed" }
}
if ((Get-Content $env:FIXTURE_LOG) -join ',' -ne 'godot.ps1,setup-server.ps1,play.ps1,gear-page.ps1') {
    throw 'Unexpected launcher steps'
}
Write-Host 'Offline launcher checks passed'
