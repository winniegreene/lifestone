<#
.SYNOPSIS
    Captures her game window and sends it as fragmented H.264 to a loopback port: the gear page's live view.

.DESCRIPTION
    The gear page's server runs this (docs/gear-page.md, "The live view") with the loopback port it listens on and starts it only while someone
    watches. It finds the game window with tools\WindowCapture.psm1, as every recording does (docs/hero-video.md section 9), has ffmpeg read
    the window itself (Windows Graphics Capture, at the window's own size), encode it on the GPU and connect to 127.0.0.1:<Port>, and ends when
    ffmpeg ends. A keyframe starts each fragment (two seconds), so a viewer can join at any one. Any problem ends it at once, said on stderr.

.PARAMETER Port
    The loopback port the page's server is listening on.

.PARAMETER Match
    Text her game's command line holds, which picks the window (for example account=qwinnie).

.PARAMETER Fps
    Frames a second (default 30).

.PARAMETER BitrateKbps
    The most the video may use, in kilobits a second (default 8000). With -Quality 0 it is the constant bit rate instead.

.PARAMETER Quality
    h264_nvenc's constant-quality level, 1 to 51, higher is smaller and softer (default 32: the picture costs what the scene needs, 3.7 Mbit/s
    on a quiet cave and up to the cap on a busy one; docs/gear-page.md, "The live view", has the measurements). 0 holds -BitrateKbps constantly.
    libx264 always holds -BitrateKbps.

.PARAMETER KeyframeSeconds
    Seconds between keyframes, and so the length of each fragment (default 2). A longer interval saves bandwidth and adds that much delay.

.PARAMETER Encoder
    The ffmpeg H.264 encoder (default h264_nvenc, the GPU's encoder; libx264 is the software one and costs about a core at 1080p).
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [ValidateRange(1, 65535)] [int] $Port,
    [Parameter(Mandatory)] [string] $Match,
    [ValidateRange(1, 60)] [int] $Fps = 30,
    [ValidateRange(500, 50000)] [int] $BitrateKbps = 8000,
    [ValidateRange(0, 51)] [int] $Quality = 32,
    [ValidateRange(1, 10)] [int] $KeyframeSeconds = 2,
    [string] $Encoder = 'h264_nvenc'
)

$ErrorActionPreference = 'Stop'
(Get-Process -Id $PID).PriorityClass = 'BelowNormal' # ffmpeg below inherits it

Import-Module (Join-Path $PSScriptRoot 'WindowCapture.psm1') -Force
$check = Test-WindowCaptureFfmpeg
if ($check.Problems.Count -gt 0) {
    [Console]::Error.WriteLine("live-view: $($check.Problems -join '; ')")
    exit 2
}

if (-not (& $check.Path -hide_banner -encoders 2>$null | Select-String -Pattern "\s$([regex]::Escape($Encoder))\s" -Quiet)) {
    [Console]::Error.WriteLine("live-view: the ffmpeg on PATH has no encoder $Encoder")
    exit 2
}

$window = Find-LifestoneGameWindow -CommandLineLike $Match -TimeoutSeconds 15 -StableSeconds 1
if (-not $window) {
    [Console]::Error.WriteLine('live-view: no game window of her was found (is she running?)')
    exit 3
}

$gop = $Fps * $KeyframeSeconds
$arguments = @('-hide_banner', '-loglevel', 'warning') + (Get-WindowCaptureInput -Hwnd "$($window.Hwnd)" -Fps $Fps) + @(
    '-an', '-vf', 'crop=trunc(iw/2)*2:trunc(ih/2)*2,format=yuv420p',
    '-c:v', $Encoder, '-maxrate', "${BitrateKbps}k", '-bufsize', "$([int]($BitrateKbps / 2))k",
    '-g', "$gop", '-bf', '0')
if ($Encoder -eq 'h264_nvenc' -and $Quality -gt 0) {
    $arguments += @('-rc', 'vbr', '-cq', "$Quality", '-b:v', '0', '-spatial-aq', '1')
} else {
    $arguments += @('-b:v', "${BitrateKbps}k")
}
if ($Encoder -eq 'h264_nvenc') {
    $arguments += @('-preset', 'p4', '-tune', 'll', '-forced-idr', '1')
} elseif ($Encoder -eq 'libx264') {
    $arguments += @('-preset', 'veryfast', '-tune', 'zerolatency', '-x264-params', "keyint=${gop}:scenecut=0")
}

$arguments += @('-movflags', '+frag_keyframe+empty_moov+default_base_moof', '-f', 'mp4', "tcp://127.0.0.1:$Port")
& $check.Path @arguments
exit $LASTEXITCODE
