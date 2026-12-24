# The launcher owns only its private cache. The existing play and sprint scripts own the world.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Get-StartPackages([string]$Platform, [string]$Architecture) {
    $pins = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../first-run.json') -Raw | ConvertFrom-Json -AsHashtable
    $rid = switch ($Platform) {
        windows { 'win-x64' } # Godot and the portable server are x64 on Windows.
        macos { "osx-$Architecture" }
        default { throw 'Use the manual setup in TECHNICAL.md on this system.' }
    }
    if (!$pins.Contains($rid)) { throw "No pinned SDK for $rid." }
    [ordered]@{ SDK = $pins[$rid]; Godot = $pins[$Platform] }
}

function Get-StartDataFiles([string]$Mode) {
    if ($Mode -eq 'Gear') { return }
    'client_portal.dat'
    'client_cell_1.dat'
    if ($Mode -ne 'Explore') { 'client_local_English.dat' }
}

function Find-StartData([string[]]$Folders, [string]$Mode) {
    foreach ($folder in $Folders) {
        if (!$folder) { continue }
        $missing = Get-StartDataFiles $Mode | Where-Object {
            !(Test-Path -LiteralPath (Join-Path $folder $_) -PathType Leaf)
        }
        if (!$missing) { return (Get-Item -LiteralPath $folder).FullName }
    }
}

function Find-StartExecutable($Package, [string]$Folder) {
    $exe = Join-Path $Folder $Package.exe
    if (Test-Path -LiteralPath $exe -PathType Leaf) { return $exe }
    # Godot's Windows zip has a top-level versioned folder.
    $nested = Join-Path (Join-Path $Folder ([IO.Path]::GetFileNameWithoutExtension($Package.url))) $Package.exe
    if (Test-Path -LiteralPath $nested -PathType Leaf) { return $nested }
}

function Get-StartFolder($Package, [string]$Cache) {
    # Different releases and CPU architectures never overwrite each other.
    Join-Path $Cache ([IO.Path]::GetFileName($Package.url) + '.files')
}

function Expand-StartPackage($Package, [string]$Archive, [string]$Folder) {
    $algorithm = if ($Package.Contains('sha512')) { 'sha512' } else { 'sha256' }
    if ((Get-FileHash -LiteralPath $Archive -Algorithm $algorithm).Hash -ne $Package[$algorithm]) {
        throw "Checksum mismatch for $($Package.url). Refusing to extract it."
    }
    [IO.Directory]::CreateDirectory($Folder) | Out-Null
    if ($Package.url.EndsWith('.tar.gz')) {
        & /usr/bin/tar -xzf $Archive -C $Folder
        if ($LASTEXITCODE) { throw 'Could not unpack the .NET SDK.' }
    } elseif ($Package.exe.Contains('.app/')) {
        & /usr/bin/ditto -x -k $Archive $Folder
        if ($LASTEXITCODE) { throw 'Could not unpack Godot.' }
    } else {
        [IO.Compression.ZipFile]::ExtractToDirectory($Archive, $Folder)
    }
    if (!(Find-StartExecutable $Package $Folder)) { throw "Missing $($Package.exe) after extraction." }
}

function Install-StartPackage($Package, [string]$Cache) {
    $destination = Get-StartFolder $Package $Cache
    if (Test-Path -LiteralPath $destination) { throw "Incomplete installation. Move $destination aside and try again." }
    $work = Join-Path $Cache ([guid]::NewGuid().ToString('N'))
    $archive = Join-Path $work ([IO.Path]::GetFileName($Package.url))
    $content = Join-Path $work 'content'
    [IO.Directory]::CreateDirectory($work) | Out-Null
    try {
        Write-Host "Downloading $($Package.url)"
        $ProgressPreference = 'SilentlyContinue'
        Invoke-WebRequest -Uri $Package.url -OutFile $archive
        Write-Host 'Checking the download and unpacking it...'
        Expand-StartPackage $Package $archive $content
        [IO.Directory]::Move($content, $destination)
        Find-StartExecutable $Package $destination
    } finally {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($work)) -eq [IO.Path]::GetFullPath($Cache)) {
            Remove-Item -LiteralPath $work -Recurse -Force
        }
    }
}

Export-ModuleMember -Function Get-StartPackages, Get-StartDataFiles, Find-StartData, Get-StartFolder, Find-StartExecutable, Install-StartPackage
