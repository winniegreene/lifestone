# A character's autopilot settings file as the launchers read it before the game starts (docs/session.md section 220, "Read at the start"): its [Settings], [Grounds] and [Display] lines.
# The game's own reader (AutopilotSettingsFile.Parse) is the one that judges the file and names a bad line; this reads what a launcher needs and leaves a value it cannot read to the launcher's own default.
# Nothing here starts a process or writes a file.

Set-StrictMode -Version Latest

function Read-AutopilotSettingsFile {
    <#
      The [Settings], [Grounds] and [Display] values of the file at -Path: @{ Found; Path; Settings = @{ key = value }; Display = @{ key = value } }. Keys and words are lower-cased, a comment (';' or '#') is cut, the first
      line of a key wins, and a file that is not there reads as Found = $false with no values.
    #>
    param([string] $Path)
    $read = @{ Found = $false; Path = $Path; Settings = @{}; Display = @{}; Grounds = @{} }
    if (-not $Path -or -not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $read }
    $read.Found = $true
    $section = $null
    foreach ($raw in (Get-Content -LiteralPath $Path)) {
        $line = $raw.Trim()
        if (-not $line -or $line[0] -in ';', '#') { continue }
        if ($line[0] -eq '[') {
            $name = ($line -split '[;#]')[0].Trim().TrimStart('[').TrimEnd(']').Trim().ToLowerInvariant()
            $section = if ($name -in 'settings', 'display', 'grounds') { $name } else { $null }
            continue
        }
        if (-not $section) { continue }
        $eq = $line.IndexOf('=')
        if ($eq -lt 1) { continue }
        $key = $line.Substring(0, $eq).Trim().ToLowerInvariant()
        $value = ($line.Substring($eq + 1) -split '[;#]')[0].Trim().ToLowerInvariant()
        $table = $read[$section]
        if (-not $table.ContainsKey($key)) { $table[$key] = $value }
    }
    return $read
}

# Only these keys request preparation. The game applies the current level, locks and proof checks.
function Get-AutopilotGeneratedGround {
    param([hashtable] $File)
    if (-not $File) { return }
    foreach ($key in ($File.Grounds.Keys | Sort-Object)) {
        if ($key -notmatch '^auto-[a-z0-9]+(-[a-z0-9]+)*-[a-f0-9]{4}$') { continue }
        $use = $File.Grounds[$key]
        if ($use -eq 'auto' -or ($use -match '^([0-9]+)\s*-\s*([0-9]+)$' -and [double]$Matches[1] -ge 1 -and [double]$Matches[2] -ge [double]$Matches[1])) {
            $key
        }
    }
}

function Get-AutopilotSettingsSystem {
    <# Which system's [Display] values a launcher reads: 'mac' on macOS, 'pc' on Windows and Linux. -Platform (windows, macos, linux) is for the tests; without it the machine's own. #>
    param([string] $Platform = '')
    $os = if ($Platform) { $Platform } elseif ($IsMacOS) { 'macos' } else { 'other' }
    if ($os -eq 'macos') { return 'mac' }
    return 'pc'
}

function Get-AutopilotDisplayPlan {
    <#
      The window and the UI scale a launcher gives the game for -System ('pc' or 'mac'), from the file read by Read-AutopilotSettingsFile, unless a launcher switch was given (-Resolution, -FullScreen, -UiScale), which
      wins and is noted as an override. Returns @{ Window = @('-Resolution', 'WxH') | @('-FullScreen') | @(); UiScale = <n> | $null; Notes = @() }. A value the file does not hold, or holds in a form
      the game would keep out, leaves the launcher's default (-DefaultWindow), noted.
    #>
    param($File, [ValidateSet('pc', 'mac')] [string] $System, [string] $Resolution = '', [switch] $FullScreen, [int] $UiScale = 0, [string[]] $DefaultWindow = @())
    $plan = @{ Window = @($DefaultWindow | Where-Object { $_ }); UiScale = $null; Notes = @() }
    $name = if ($File -and $File.Path) { Split-Path -Leaf $File.Path } else { 'the settings file' }
    $windowKey = "${System}_window"
    $scaleKey = "${System}_ui_scale"
    $fileWindow = if ($File -and $File.Found -and $File.Display.ContainsKey($windowKey)) { $File.Display[$windowKey] } else { $null }
    $fileScale = if ($File -and $File.Found -and $File.Display.ContainsKey($scaleKey)) { $File.Display[$scaleKey] } else { $null }
    if ($Resolution -or $FullScreen) {
        $plan.Window = if ($FullScreen) { @('-FullScreen') } else { @('-Resolution', $Resolution) }
        if ($fileWindow) { $plan.Notes += "the window: $(if ($FullScreen) { '-FullScreen' } else { "-Resolution $Resolution" }) overrides $name's $windowKey = $fileWindow" }
    }
    elseif ($fileWindow -eq 'fullscreen') { $plan.Window = @('-FullScreen') }
    elseif ($fileWindow -match '^(\d+)\s*x\s*(\d+)$' -and [int]$Matches[1] -ge 800 -and [int]$Matches[2] -ge 600 -and [int]$Matches[1] -le 16384 -and [int]$Matches[2] -le 16384) { $plan.Window = @('-Resolution', "$([int]$Matches[1])x$([int]$Matches[2])") }
    elseif ($fileWindow) { $plan.Notes += "the window: $name's $windowKey = $fileWindow is not WxH (at least 800x600) or fullscreen; the launcher's own window stands (the game names the line)" }
    if ($UiScale -gt 0) {
        $plan.UiScale = $UiScale
        if ($fileScale) { $plan.Notes += "the UI scale: -UiScale $UiScale overrides $name's $scaleKey = $fileScale" }
    }
    elseif ($fileScale -match '^\d+$' -and [int]$fileScale -ge 1 -and [int]$fileScale -le 16) { $plan.UiScale = [int]$fileScale }
    elseif ($fileScale) { $plan.Notes += "the UI scale: $name's $scaleKey = $fileScale is not a whole number 1 to 16; the game's own scale stands (the game names the line)" }
    return $plan
}

function Test-AutopilotSettingDecides {
    <# True when the file holds -Key in [Settings]: the file decides that switch, and the launcher passes no option for it unless one of its own switches was given. #>
    param($File, [string] $Key)
    return [bool]($File -and $File.Found -and $File.Settings.ContainsKey($Key))
}

Export-ModuleMember -Function Read-AutopilotSettingsFile, Get-AutopilotGeneratedGround, Get-AutopilotSettingsSystem, Get-AutopilotDisplayPlan, Test-AutopilotSettingDecides
