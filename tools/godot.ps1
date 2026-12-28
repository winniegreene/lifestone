<#
.SYNOPSIS
    Opens the Lifestone Godot project in the Godot 4.7.2 .NET editor, or runs the game.

.DESCRIPTION
    Builds src/Lifestone.Game with the per-user .NET SDK and launches Godot on it.

    Environment changes (DOTNET_ROOT, PATH, opt-outs, ...) are applied ONLY to the child processes this script
    starts (dotnet, Godot). Nothing is written to the user or machine environment, the registry, or this
    PowerShell session.

    Godot runs in self-contained mode when a file named '._sc_' sits next to the Godot executable (editor settings
    and caches then live in <godot dir>\editor_data instead of %APPDATA%\Godot).

.PARAMETER Run
    Run the game (main scene) instead of opening the editor. Waits for Godot to exit and returns its exit code.

.PARAMETER Wait
    Editor mode: wait for Godot to exit and return its exit code (implied by -Run). Useful with
    -GodotArgs "--headless --build-solutions --quit" to build the C# solution the way the editor does.

.PARAMETER NoBuild
    Skip 'dotnet build' of the Godot project before launching. With -Run the build in place must be this checkout's:
    its source stamp is checked against the working tree, and a build from other sources is refused by name
    (stale-build) with the command that builds it (docs/development.md, "The build stamp").

.PARAMETER AllowStaleBuild
    With -Run -NoBuild: run the build in place even when its source stamp differs from the working tree (an older
    build run on purpose). The stamp line still says stale.

.PARAMETER Console
    Use the *_console.exe wrapper so Godot's log is printed in this terminal (default for -Run).

.PARAMETER Driver
    Rendering driver override: d3d12 (Godot 4.6+ default on Windows), vulkan or opengl3.

.PARAMETER Resolution
    Window size for -Run, e.g. 1280x720.

.PARAMETER FullScreen
    With -Run: Godot's --fullscreen: the window fills the screen and draws at the screen's own size in pixels
    (on macOS too: the project keeps Godot's HiDPI default). The game takes the window as given at the start, whatever
    its Config tab saved, as with -Resolution.

.PARAMETER DatDir
    Folder holding the retail dats (client_portal.dat, client_cell_1.dat). Passed as LIFESTONE_DAT_DIR.
    Default: the game uses LIFESTONE_DAT_DIR if set, else <repo>\client (the checkout's client folder; a git worktree
    inside a checkout uses the enclosing checkout's).

.PARAMETER IsolateUserData
    Point APPDATA/LOCALAPPDATA of the Godot process at <repo>\cache\godot\ so user:// data, logs and shader caches
    stay inside the repo (gitignored). Useful for automated runs. macOS/Linux have neither variable and Godot 4
    has no --user-path there, so the process gets HOME=<repo>/cache/godot/home instead.

.PARAMETER UserDataSlot
    With -IsolateUserData: a short name (a-z, 0-9, at most 8) that moves the isolated user data to <repo>\cache\godot\slot-<name>
    instead of <repo>\cache\godot\. Two Godot runs at once need two slots: the game's log file (user://logs) is opened
    exclusively, so a second process in the same folder would lose its file log (smoke -Parallel, M3 4.2 p5a). The default
    (no slot) is unchanged, and a frame-judged run keeps it.

.PARAMETER Offscreen
    With -Run: open the game window far off-screen (--position -20000,-20000) so automated runs (screenshots,
    fly-path measurements) render normally without popping up on the user's desktop. Use it for every automated run.
    It also makes the run silent (--audio-driver Dummy, owner decision D8): Godot's audio server still runs, on a
    driver that outputs nothing. -Audio keeps the normal driver; an --audio-driver in -GodotArgs wins over both.

.PARAMETER OnScreen
    With -Offscreen: leave the window where the window manager puts it, so the run can be watched. Every other rule of -Offscreen
    stays (silent, the test accounts). Some window managers clamp the off-screen position back on screen and others do
    not, so a run meant to be watched passes this.

.PARAMETER Audio
    With -Offscreen: keep Godot's normal audio driver, so an off-screen run can be heard.

.PARAMETER TimeoutSeconds
    With -Run: kill Godot (whole process tree) if it has not exited after this many seconds. 0 = no timeout.

.PARAMETER WorkstationGC
    Run Godot with .NET's default workstation garbage collector. By default this script gives the Godot process (only
    it) DOTNET_gcServer=1 with 8 heaps (DOTNET_GCHeapCount=8, M5 7 D151): server GC collects in parallel and cut the GC pauses by a third to a half in
    the performance measurements (docs/game-core.md section 7). The Godot editor binary ignores the project's runtimeconfig, so an
    environment variable is the only way to select it for editor and -Run launches.

.PARAMETER GodotExe
    Path to the Godot 4.7.2 .NET editor executable. Default, the first that exists (tools\lib\Toolchain.psm1):
      1. $env:LIFESTONE_GODOT;
      2. Godot_v4.7.2-stable_mono_win64.exe, then godot.exe, on PATH (only a 4.7.2 .NET build is accepted);
      3. <repo>\..\Tools\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe, i.e. a Tools folder next
         to the checkout (for a git worktree inside a checkout, next to the enclosing checkout too).
    A path given with -GodotExe or LIFESTONE_GODOT must exist. When nothing is found the error lists what was tried.

.PARAMETER DotnetRoot
    The .NET SDK root (the folder holding dotnet.exe). Default, the first that exists: $env:LIFESTONE_DOTNET_ROOT, the
    per-user install %LOCALAPPDATA%\Microsoft\dotnet, $env:DOTNET_ROOT, then the folder of dotnet.exe on PATH.

.PARAMETER GodotArgs
    Extra engine arguments, space separated (e.g. "--verbose").

.PARAMETER Screenshot
    Implies -Run. The main scene waits until the place is complete (streaming, objects, the interiors' cells), renders
    -Frames frames and at least 2 s (for the living statics), saves the viewport as PNG to this path and quits.
    Relative paths are resolved from this PowerShell location.

.PARAMETER Frames
    Frames to render before the screenshot (default 30).

.PARAMETER GameArgs
    Extra game arguments, space separated (a double-quoted run keeps its spaces: --character="Lifestone Smoke" is one argument); passed after '--' (read in C# with OS.GetCmdlineUserArgs()).
    Use a single string; with 'pwsh -File' bind it with a colon so the leading dashes are not read as a
    parameter name, e.g. -GameArgs:'--dat-dir=D:/AC'. (Bare '-- --x' style arguments do not work with
    'pwsh -File', hence the explicit -Screenshot/-Frames/-DatDir parameters.)
    -GameArgs:'--help' prints every option the game knows (Lifestone.Client/Options/OptionCatalog.cs) and quits.
    Relative paths in game arguments (--screenshot, --golden-viewpoints, --interior-tour, ...) are taken from the
    repository root (the game makes it the working directory at start-up; Godot itself starts in src\Lifestone.Game).

.EXAMPLE
    pwsh -File tools\godot.ps1
    Builds and opens the editor.

.EXAMPLE
    pwsh -File tools\godot.ps1 -Screenshot docs\screenshots\m1\holtburg.png -Offscreen -IsolateUserData -TimeoutSeconds 120
    Builds, runs the main scene at Holtburg off-screen, saves a screenshot once streaming is idle and exits.

.EXAMPLE
    pwsh -File tools\godot.ps1 -Run -Offscreen -IsolateUserData -NoBuild -TimeoutSeconds 60 -GameArgs:'--help'
    Prints every command-line option of every scene.

.EXAMPLE
    pwsh -File tools\smoke.ps1
    The integration suite (build, tests, every Godot check harness, a secret scan) with a summary table.
#>
[CmdletBinding()]
param(
    [switch] $Run,
    [switch] $Wait,
    [switch] $NoBuild,
    [switch] $AllowStaleBuild,
    [switch] $Console,
    [ValidateSet('', 'd3d12', 'vulkan', 'opengl3', 'metal')]
    [string] $Driver = '',
    [ValidatePattern('^(\d+x\d+)?$')]
    [string] $Resolution = '',
    [string] $DatDir = '',
    [switch] $IsolateUserData,
    [ValidatePattern('^[a-z0-9]{0,8}$')]
    [string] $UserDataSlot = '',
    [switch] $Offscreen,
    [switch] $OnScreen,
    [switch] $FullScreen,
    [switch] $Audio,
    [int] $TimeoutSeconds = 0,
    [switch] $WorkstationGC,
    [string] $GodotExe = '',
    [string] $DotnetRoot = '',
    [string] $GodotArgs = '',
    [string] $Screenshot = '',
    [ValidateRange(1, 100000)]
    [int] $Frames = 30,
    [string] $GameArgs = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$projectDir = Join-Path (Join-Path $repoRoot 'src') 'Lifestone.Game'
$projectFile = Join-Path $projectDir 'Lifestone.Game.csproj'

Import-Module (Join-Path $PSScriptRoot $(if (([System.Environment]::OSVersion.Platform -eq 'Win32NT')) { 'lib\Toolchain.psm1' } else { 'lib/Toolchain.psm1' })) -Force
if ($Run -and $NoBuild) {
    # The build in place is what runs: one older than the checkout's sources would play other code than the run's log names.
    Import-Module (Join-Path (Join-Path $PSScriptRoot 'lib') 'BuildStamp.psm1') -Force
    $stamp = Test-LifestoneBuildStamp -RepoRoot $repoRoot -Target game
    if (-not $stamp.Ok -and -not $AllowStaleBuild) { Write-Host "[godot.ps1] REFUSED $($stamp.Refusal) (or give -AllowStaleBuild)"; exit 1 }
    Write-Host "[godot.ps1] build stamp: $($stamp.Line)$(if (-not $stamp.Ok) { ' (run all the same: -AllowStaleBuild)' })"
}
$GodotExe = Find-LifestoneGodot -GodotExe $GodotExe -RepoRoot $repoRoot
$DotnetRoot = Find-LifestoneDotnetRoot -DotnetRoot $DotnetRoot
$dotnetExe = Join-Path $DotnetRoot $(if (([System.Environment]::OSVersion.Platform -eq 'Win32NT')) { 'dotnet.exe' } else { 'dotnet' })
if (-not (Test-Path -LiteralPath $projectFile)) { throw "Not found: $projectFile" }

if ($Screenshot) { $Run = [switch]$true }
$useConsole = $Console -or $Run
$launchExe = $GodotExe
if ($useConsole -and ([System.Environment]::OSVersion.Platform -eq 'Win32NT')) {
    $consoleExe = [IO.Path]::Combine([IO.Path]::GetDirectoryName($GodotExe),
        [IO.Path]::GetFileNameWithoutExtension($GodotExe) + '_console.exe')
    if (Test-Path -LiteralPath $consoleExe) { $launchExe = $consoleExe }
}

# Environment for child processes only.
$pathSep = if (([System.Environment]::OSVersion.Platform -eq 'Win32NT')) { ';' } else { ':' }
$childEnv = [ordered]@{
    DOTNET_ROOT                        = $DotnetRoot
    PATH                               = "$DotnetRoot$pathSep$env:PATH"
    DOTNET_CLI_TELEMETRY_OPTOUT        = '1'
    DOTNET_NOLOGO                      = '1'
    DOTNET_SKIP_FIRST_TIME_EXPERIENCE  = '1'
    # Never let the SDK edit the user PATH or create/trust an HTTPS dev certificate.
    DOTNET_ADD_GLOBAL_TOOLS_TO_PATH    = 'false'
    DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
    # No MSBuild nodes / compiler servers left running after builds.
    MSBUILDDISABLENODEREUSE            = '1'
    DOTNET_CLI_USE_MSBUILD_SERVER      = '0'
    UseSharedCompilation               = 'false'
}
if ($DatDir) { $childEnv['LIFESTONE_DAT_DIR'] = (Resolve-Path -LiteralPath $DatDir).Path }

function Start-Child {
    param(
        [string] $FileName,
        [string[]] $Arguments,
        [System.Collections.IDictionary] $Environment,
        [string] $WorkingDirectory
    )
    $psi = [System.Diagnostics.ProcessStartInfo]::new($FileName)
    foreach ($a in $Arguments) { $psi.ArgumentList.Add($a) }
    $psi.UseShellExecute = $false   # CreateProcess: no shell verbs, no elevation, inherits this console
    $psi.WorkingDirectory = $WorkingDirectory
    foreach ($key in $Environment.Keys) { $psi.Environment[$key] = [string]$Environment[$key] }
    return [System.Diagnostics.Process]::Start($psi)
}

if (-not $NoBuild) {
    Write-Host "[godot.ps1] dotnet build $projectFile"
    $build = Start-Child -FileName $dotnetExe -Environment $childEnv -WorkingDirectory $repoRoot `
        -Arguments @('build', $projectFile, '-c', 'Debug', '--disable-build-servers', '-nologo', '-v', 'minimal')
    $build.WaitForExit()
    if ($build.ExitCode -ne 0) { throw "dotnet build failed with exit code $($build.ExitCode)" }
}

$godotEnv = [ordered]@{}
foreach ($key in $childEnv.Keys) { $godotEnv[$key] = $childEnv[$key] }
# Performance: server GC for the Godot process only (see -WorkstationGC). Set either way, so a value in the
# calling shell cannot change a measurement silently.
$godotEnv['DOTNET_gcServer'] = if ($WorkstationGC) { '0' } else { '1' }
# M4 P4 g3fix (TODO(m4-throwaway-teleport-frame)): cap the gen-0 budget at 32 MB (hex bytes) for the Godot process only. The arrival at Holtburg after a teleport allocates a burst of survivors; with server GC's default
# budget the one gen-0 collection that follows paused 50-58 ms (gc_pause_ms on the slow-frame line, process time 4.6 ms), the frame the 75 ms rule and the offline 50 ms check judge. Not set by WorkstationGC, which has its own budget.
# M4 P5b: the cap did not cure it. The cause was the shell's no-GC window, whose end left gen 0 the region's budget (up to 512 MiB); NoGcWindow now closes a held window with one gen-0 collection.
# The cap stays as it is (not measured on its own since).
if (-not $WorkstationGC) { $godotEnv['DOTNET_GCgen0MaxBudget'] = '2000000' }
# M5 7 D151 (TODO(login-burst-frame)): a fixed 8 server-GC heaps for the Godot process (which turns DATAS, the dynamic heap count, off). Under DATAS the heap count at login varied, and the
# collection that closes the shell's no-GC window (NoGcWindow) took 11 to 108 ms (75 and 135 ms on 2026-10-31's item-end gate): 3 of 8 logins over 50 ms. With 8 heaps, 8 of 8 logins at most 39 ms, that
# collection 7 to 22 ms, the login's GC pause in all 11 to 31 ms against 55 to 221 ms, for about 150 MB more managed memory (managed_mb 251-340 against 125-174). docs/game-core.md section 7.
if (-not $WorkstationGC) { $godotEnv['DOTNET_GCHeapCount'] = '8' }
if ($IsolateUserData) {
    # Windows: APPDATA/LOCALAPPDATA point the Godot process into the repo. macOS/Linux ignore those, and Godot 4
    # editor binaries have no --user-path, so there the run gets HOME=<dataRoot>/home: Godot then keeps its user
    # data under HOME/Library/Application Support (verified with 4.7.2 mono on macOS).
    $godotCache = Join-Path (Join-Path $repoRoot 'cache') 'godot'
    $dataRoot = if ($UserDataSlot) { Join-Path $godotCache "slot-$UserDataSlot" } else { $godotCache }
    $roaming = Join-Path $dataRoot 'roaming'
    $local = Join-Path $dataRoot 'local'
    New-Item -ItemType Directory -Force -Path $roaming, $local | Out-Null
    $isolatedHome = $null
    if (([System.Environment]::OSVersion.Platform -eq 'Win32NT')) {
        $godotEnv['APPDATA'] = $roaming
        $godotEnv['LOCALAPPDATA'] = $local
    } else {
        $isolatedHome = Join-Path $dataRoot 'home'
        New-Item -ItemType Directory -Force -Path $isolatedHome | Out-Null
        $godotEnv['HOME'] = $isolatedHome
    }
}

$arguments = [System.Collections.Generic.List[string]]::new()
$arguments.Add('--path'); $arguments.Add($projectDir)
if (-not $Run) { $arguments.Add('--editor') }
if ($Driver) { $arguments.Add('--rendering-driver'); $arguments.Add($Driver) }
if ($Resolution) { $arguments.Add('--resolution'); $arguments.Add($Resolution) }
if ($FullScreen -and $Run) { $arguments.Add('--fullscreen') }
# A window that is merely off-screen (not minimised) is still drawn by Godot and DWM, so captures stay valid.
if ($Offscreen -and $Run -and -not $OnScreen) { $arguments.Add('--position'); $arguments.Add('-20000,-20000') }
# Automated runs are silent (D8). With the Dummy driver the audio server still runs; nothing reaches a device.
if ($Offscreen -and $Run -and -not $Audio -and $GodotArgs -notmatch '(^|\s)--audio-driver(\s|=|$)') {
    $arguments.Add('--audio-driver'); $arguments.Add('Dummy')
}
if ($GodotArgs) { foreach ($a in (Split-LifestoneArguments $GodotArgs)) { $arguments.Add($a) } }
# M5 item 0 c3 (m5-log-triple): Godot's own godot.log is off in project.godot (lifestone.log is the file, the console the other copy).
# --log-copies=all in the game arguments asks for the old three copies, so give the engine its --log-file (the same file it wrote before).
if ($Run -and $GameArgs -match '(^|\s)--log-copies(=|\s+)all(\s|$)' -and $GodotArgs -notmatch '(^|\s)--log-file(\s|=|$)') {
    if (([System.Environment]::OSVersion.Platform -eq 'Win32NT')) {
        $godotLogRoot = if ($IsolateUserData) { $roaming } else { $env:APPDATA }
        $godotLogFile = Join-Path $godotLogRoot 'Godot\app_userdata\Lifestone\logs\godot.log'
    } else {
        # Isolated runs set HOME=<cache>/godot/[slot-x]/home (-IsolateUserData); without it Godot uses ~/Library/Application Support/Godot.
        $godotLogRoot = if ($IsolateUserData) { Join-Path $isolatedHome 'Library/Application Support/Godot/app_userdata/Lifestone' } else { Join-Path $HOME 'Library/Application Support/Godot/app_userdata/Lifestone' }
        $godotLogFile = Join-Path (Join-Path $godotLogRoot 'logs') 'godot.log'
    }
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $godotLogFile) | Out-Null
    $arguments.Add('--log-file'); $arguments.Add($godotLogFile)
}
$userArgList = [System.Collections.Generic.List[string]]::new()
if ($Screenshot) {
    # Resolve relative to this PowerShell location; Godot prefers forward slashes.
    $screenshotPath = $PSCmdlet.GetUnresolvedProviderPathFromPSPath($Screenshot) -replace '\\', '/'
    $userArgList.Add("--screenshot=$screenshotPath")
    $userArgList.Add("--frames=$Frames")
}
if ($GameArgs) { foreach ($a in (Split-LifestoneArguments $GameArgs)) { $userArgList.Add($a) } }
if ($userArgList.Count -gt 0) {
    $arguments.Add('--')
    foreach ($a in $userArgList) { $arguments.Add($a) }
}

Write-Host "[godot.ps1] $launchExe $($arguments -join ' ')"
$godot = Start-Child -FileName $launchExe -Arguments $arguments -Environment $godotEnv -WorkingDirectory $projectDir
Write-Host "[godot.ps1] started Godot (pid $($godot.Id))"

if (-not ($Run -or $Wait)) { return }

if ($TimeoutSeconds -gt 0) {
    if (-not $godot.WaitForExit($TimeoutSeconds * 1000)) {
        Write-Warning "[godot.ps1] Godot did not exit within $TimeoutSeconds s; killing process tree $($godot.Id)"
        $godot.Kill($true)
        $godot.WaitForExit()
        exit 124
    }
}
$godot.WaitForExit()
Write-Host "[godot.ps1] Godot exited with code $($godot.ExitCode)"
exit $godot.ExitCode
