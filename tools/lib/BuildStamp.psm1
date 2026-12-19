# The build stamp (docs/development.md, "The build stamp"): whether the game or the headless host that a launch with -NoBuild would run was built from this checkout's sources. Each stamped assembly
# embeds Lifestone.SourceStamp.txt (Directory.Build.props, the target LifestoneSourceStamp); this reads it back and hashes the same files in the working tree. Nothing here builds or starts anything.

Set-StrictMode -Version Latest

Add-Type -AssemblyName System.Reflection.Metadata

$script:StampResource = 'Lifestone.SourceStamp.txt'

# What each launch runs: the folder its host loads the assemblies from, under the checkout, and the stamped assemblies, each built from src/<name>/<name>.csproj.
$script:BuildTargets = @{
    game     = @{ Name = 'the game'; Folder = 'src/Lifestone.Game/.godot/mono/temp/bin/Debug'; Assemblies = @('Lifestone.Game', 'Lifestone.Client', 'Lifestone.Data', 'Lifestone.Net')
        Command = 'dotnet build src/Lifestone.Game/Lifestone.Game.csproj -c Debug --disable-build-servers (the build tools\godot.ps1 makes without -NoBuild)' }
    headless = @{ Name = 'the headless host'; Folder = 'src/Lifestone.Headless/bin/Debug/net10.0'; Assemblies = @('Lifestone.Headless', 'Lifestone.Client', 'Lifestone.Data', 'Lifestone.Net')
        Command = 'dotnet build src/Lifestone.Headless/Lifestone.Headless.csproj --disable-build-servers (in the main checkout the buff bot runs this host: the lead builds it on purpose)' }
}

function Get-LifestoneStampHash([string[]] $Lines) {
    $sorted = [string[]]@($Lines)
    [Array]::Sort($sorted, [StringComparer]::Ordinal)
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes(($sorted -join "`n")))).ToLowerInvariant()
}

function ConvertTo-LifestoneStampPath([string] $Path) { return $Path.Replace('\', '/') }

function Read-LifestoneBuildStamp {
    <#
      The stamp an assembly was built with: a hashtable of path (relative to its project's folder, forward slashes) to SHA-256 (upper-case hex), or $null when the assembly embeds none. Read with
      System.Reflection.Metadata from a shared read, so a running game keeps its file and this process loads nothing.
    #>
    param([Parameter(Mandatory)] [string] $Assembly)
    $stream = [IO.File]::Open($Assembly, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete)
    try {
        $pe = [Reflection.PortableExecutable.PEReader]::new($stream)
        try {
            $metadata = [Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
            foreach ($handle in $metadata.ManifestResources) {
                $resource = $metadata.GetManifestResource($handle)
                if ($metadata.GetString($resource.Name) -ne $script:StampResource) { continue }
                # An embedded resource is its length (4 bytes, little-endian) then its bytes, at its offset into the CLI header's resources directory (ECMA-335 II.24.2.4).
                $block = $pe.GetSectionData($pe.PEHeaders.CorHeader.ResourcesDirectory.RelativeVirtualAddress + [int]$resource.Offset)
                $head = [byte[]]::new(4)
                $block.GetContent(0, 4).CopyTo($head)
                $bytes = [byte[]]::new([BitConverter]::ToInt32($head, 0))
                $block.GetContent(4, $bytes.Length).CopyTo($bytes)
                $stamp = @{}
                foreach ($line in ([Text.Encoding]::UTF8.GetString($bytes) -split "`r?`n")) {
                    if (-not $line.Trim()) { continue }
                    $at = $line.LastIndexOf('=')
                    if ($at -lt 1) { throw "build stamp: $Assembly holds a line that is not path=SHA-256: '$line'" }
                    $stamp[(ConvertTo-LifestoneStampPath $line.Substring(0, $at))] = $line.Substring($at + 1).Trim().ToUpperInvariant()
                }
                return $stamp
            }
            return $null
        }
        finally { $pe.Dispose() }
    }
    finally { $stream.Dispose() }
}

function Get-LifestoneGlobFiles {
    <# The files a project item's include names, relative to -Folder with forward slashes: a literal path as written, a pattern ('*', '?', '**') by MSBuild's rules, hidden files counted. #>
    param([string] $Folder, [string] $Include)
    $segments = @((ConvertTo-LifestoneStampPath $Include) -split '/' | Where-Object { $_ -ne '' -and $_ -ne '.' })
    $star = -1
    for ($i = 0; $i -lt $segments.Count; $i++) { if ($segments[$i] -match '[*?]') { $star = $i; break } }
    if ($star -lt 0) { return , ($segments -join '/') }
    $base = if ($star -gt 0) { $segments[0..($star - 1)] -join '/' } else { '' }
    $root = [IO.Path]::GetFullPath((Join-Path $Folder $base))
    if (-not (Test-Path -LiteralPath $root -PathType Container)) { return , @() }
    $pattern = '^' + ((@($segments[$star..($segments.Count - 1)]) | ForEach-Object {
                if ($_ -eq '**') { '(?:[^/]+/)*' } else { ([regex]::Escape($_) -replace '\\\*', '[^/]*' -replace '\\\?', '[^/]') + '/' }
            }) -join '') -replace '/$', '$'
    $options = [IO.EnumerationOptions]::new()
    $options.RecurseSubdirectories = $segments.Count - $star -gt 1
    $options.AttributesToSkip = [IO.FileAttributes]::None
    $files = [Collections.Generic.List[string]]::new()
    foreach ($file in [IO.Directory]::EnumerateFiles($root, '*', $options)) {
        $under = ConvertTo-LifestoneStampPath ([IO.Path]::GetRelativePath($root, $file))
        if ($under -match $pattern) { $files.Add((ConvertTo-LifestoneStampPath ([IO.Path]::GetRelativePath($Folder, $file)))) }
    }
    return , $files.ToArray()
}

function Get-LifestoneSourceStamp {
    <#
      The stamp a build of -Project would embed now: the same files as the target LifestoneSourceStamp (the default '**/*.cs' and '**/*.resx' outside bin, obj and folders whose name starts with '.', the
      project's Compile, EmbeddedResource and LifestoneWalkProofSource includes, the project file and the Directory.Build.props above it), each hashed as it is in the working tree. A literal include that
      is gone reads 'missing'. A project that removes, excludes or conditions those items is refused by name: this reads includes only, and BuildStampScriptTests checks it against a real build.
      -Hashes caches a file's hash by its full path across calls.
    #>
    param([Parameter(Mandatory)] [string] $Project, [hashtable] $Hashes = @{})
    $projectPath = [IO.Path]::GetFullPath($Project)
    $folder = Split-Path -Parent $projectPath
    [xml] $xml = Get-Content -LiteralPath $projectPath -Raw
    $names = @('Compile', 'EmbeddedResource', 'LifestoneWalkProofSource')
    $paths = [Collections.Generic.List[string]]::new()
    foreach ($node in @($xml.SelectNodes('//*[local-name()="EnableDefaultItems" or local-name()="EnableDefaultCompileItems" or local-name()="EnableDefaultEmbeddedResourceItems"]'))) {
        throw "build stamp: $Project sets $($node.LocalName); Get-LifestoneSourceStamp reads the default items only as the SDK's defaults"
    }
    foreach ($name in $names) {
        foreach ($node in @($xml.SelectNodes("//*[local-name()=""$name""]"))) {
            $unread = @(@('Remove', 'Exclude', 'Condition') | Where-Object { $node.HasAttribute($_) }) + @(if ($node.ParentNode.HasAttribute('Condition')) { 'item group Condition' })
            if ($unread.Count -gt 0) { throw "build stamp: $Project has a $name item with $($unread -join ', '); Get-LifestoneSourceStamp reads unconditioned includes only" }
            if (-not $node.HasAttribute('Include')) { continue }
            foreach ($include in ($node.GetAttribute('Include') -split ';')) {
                $include = $include.Trim()
                # A path the build derives ($(BaseIntermediateOutputPath)...) is under obj, which the stamp leaves out.
                if (-not $include -or $include -match '[$@%]\(') { continue }
                $paths.AddRange([string[]](Get-LifestoneGlobFiles -Folder $folder -Include $include))
            }
        }
    }
    foreach ($default in @('**/*.cs', '**/*.resx')) {
        foreach ($path in (Get-LifestoneGlobFiles -Folder $folder -Include $default)) {
            $first = ($path -split '/')[0]
            if ($first -in @('bin', 'obj') -or $path -match '(^|/)\.[^/]*/') { continue }
            $paths.Add($path)
        }
    }
    $paths.Add((Split-Path -Leaf $projectPath))
    $above = $folder
    while ($above) {
        if (Test-Path -LiteralPath (Join-Path $above 'Directory.Build.props') -PathType Leaf) { $paths.Add((ConvertTo-LifestoneStampPath ([IO.Path]::GetRelativePath($folder, (Join-Path $above 'Directory.Build.props'))))); break }
        $above = Split-Path -Parent $above
    }
    $stamp = @{}
    foreach ($path in $paths) {
        $full = [IO.Path]::GetFullPath((Join-Path $folder $path))
        $relative = ConvertTo-LifestoneStampPath ([IO.Path]::GetRelativePath($folder, $full))
        if ($stamp.ContainsKey($relative)) { continue }
        if (-not $Hashes.ContainsKey($full)) {
            $Hashes[$full] = if (Test-Path -LiteralPath $full -PathType Leaf) { [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([IO.File]::ReadAllBytes($full))) } else { 'missing' }
        }
        $stamp[$relative] = $Hashes[$full]
    }
    return $stamp
}

function Compare-LifestoneStamp {
    <#
      A built stamp against the working tree's, each a hashtable of assembly name to its stamp (path to SHA-256; $null: the build embeds none). Returns @{ Build; Tree; Differences }: the two values
      (SHA-256 over every 'assembly:path=hash' line, in ordinal order; 'none' when an assembly has no stamp) and one line a file that differs, in order.
    #>
    param([Parameter(Mandatory)] [hashtable] $Built, [Parameter(Mandatory)] [hashtable] $Tree)
    $builtLines = [Collections.Generic.List[string]]::new()
    $treeLines = [Collections.Generic.List[string]]::new()
    $differences = [Collections.Generic.List[string]]::new()
    $unstamped = $false
    foreach ($assembly in @($Tree.Keys | Sort-Object)) {
        $ours = $Tree[$assembly]
        $theirs = $Built[$assembly]
        foreach ($path in $ours.Keys) { $treeLines.Add("${assembly}:$($path.ToLowerInvariant())=$($ours[$path])") }
        if ($null -eq $theirs) { $unstamped = $true; $differences.Add("$assembly has no source stamp (built before stamps)"); continue }
        foreach ($path in $theirs.Keys) { $builtLines.Add("${assembly}:$($path.ToLowerInvariant())=$($theirs[$path])") }
        # Paths compare without case: Windows' MSBuild keeps an include's case as written, the disk may differ.
        $treeByKey = @{}; foreach ($path in $ours.Keys) { $treeByKey[$path.ToLowerInvariant()] = $path }
        $builtByKey = @{}; foreach ($path in $theirs.Keys) { $builtByKey[$path.ToLowerInvariant()] = $path }
        foreach ($key in @($treeByKey.Keys | Sort-Object)) {
            $path = $treeByKey[$key]
            if (-not $builtByKey.ContainsKey($key)) { $differences.Add("$assembly $path is new"); continue }
            if ($ours[$path] -eq 'missing') { $differences.Add("$assembly $path is gone"); continue }
            if ($theirs[$builtByKey[$key]] -ne $ours[$path]) { $differences.Add("$assembly $path changed") }
        }
        foreach ($key in @($builtByKey.Keys | Sort-Object)) { if (-not $treeByKey.ContainsKey($key)) { $differences.Add("$assembly $($builtByKey[$key]) is gone") } }
    }
    $buildValue = if ($unstamped) { 'none' } else { Get-LifestoneStampHash $builtLines.ToArray() }
    return @{ Build = $buildValue; Tree = (Get-LifestoneStampHash $treeLines.ToArray()); Differences = @($differences) }
}

function Test-LifestoneBuildStamp {
    <#
      Whether the build a launch with -NoBuild would run was built from -RepoRoot's working tree. -Target game or headless names the folder and the assemblies (or -Folder and -Assemblies for another;
      each assembly's project is src/<name>/<name>.csproj under -RepoRoot). Returns @{ Ok; Build; Tree; Line; Refusal }: Build and Tree are the first 12 hex digits of the two values ('none' for a
      build with no stamp, 'absent' for no build), Line the log's words, Refusal the stale-build refusal with the command that builds it ('' when Ok).
    #>
    param(
        [Parameter(Mandatory)] [string] $RepoRoot,
        [ValidateSet('game', 'headless', '')] [string] $Target = '',
        [string] $Folder = '',
        [string[]] $Assemblies = @(),
        [string] $Name = '',
        [string] $Command = ''
    )
    if ($Target) {
        $spec = $script:BuildTargets[$Target]
        if (-not $Folder) { $Folder = $spec.Folder }
        if ($Assemblies.Count -eq 0) { $Assemblies = $spec.Assemblies }
        if (-not $Name) { $Name = $spec.Name }
        if (-not $Command) { $Command = $spec.Command }
    }
    if (-not $Folder -or $Assemblies.Count -eq 0) { throw 'build stamp: give -Target, or -Folder and -Assemblies' }
    if (-not $Name) { $Name = 'the build' }
    if (-not $Command) { $Command = 'dotnet build Lifestone.slnx --disable-build-servers' }
    $folderFull = if ([IO.Path]::IsPathRooted($Folder)) { $Folder } else { Join-Path $RepoRoot $Folder }
    $where = if ($folderFull.StartsWith($RepoRoot, [StringComparison]::OrdinalIgnoreCase)) { ConvertTo-LifestoneStampPath ([IO.Path]::GetRelativePath($RepoRoot, $folderFull)) } else { $folderFull }
    $buildIt = "to build it: $Command"
    $absent = @($Assemblies | Where-Object { -not (Test-Path -LiteralPath (Join-Path $folderFull "$_.dll") -PathType Leaf) })
    if ($absent.Count -gt 0) {
        $why = "stale-build: $Name is not built in $where (no $(($absent | ForEach-Object { "$_.dll" }) -join ', ')); $buildIt"
        return @{ Ok = $false; Build = 'absent'; Tree = ''; Line = "$Name build=absent"; Refusal = $why }
    }
    $hashes = @{}
    $builtStamps = @{}
    $treeStamps = @{}
    foreach ($assembly in $Assemblies) {
        $builtStamps[$assembly] = Read-LifestoneBuildStamp -Assembly (Join-Path $folderFull "$assembly.dll")
        $treeStamps[$assembly] = Get-LifestoneSourceStamp -Project (Join-Path $RepoRoot "src/$assembly/$assembly.csproj") -Hashes $hashes
    }
    $compare = Compare-LifestoneStamp -Built $builtStamps -Tree $treeStamps
    $buildShort = if ($compare.Build -eq 'none') { 'none' } else { $compare.Build.Substring(0, 12) }
    $treeShort = $compare.Tree.Substring(0, 12)
    if ($compare.Differences.Count -eq 0) {
        return @{ Ok = $true; Build = $buildShort; Tree = $treeShort; Line = "$Name build=$buildShort matches the checkout"; Refusal = '' }
    }
    $shown = @($compare.Differences | Select-Object -First 5)
    $more = if ($compare.Differences.Count -gt $shown.Count) { ", and $($compare.Differences.Count - $shown.Count) more" } else { '' }
    $why = "stale-build: $Name in $where was not built from this checkout: build stamp $buildShort, checkout $treeShort ($($compare.Differences.Count) file$(if ($compare.Differences.Count -ne 1) { 's' }) differ: $($shown -join '; ')$more); $buildIt"
    return @{ Ok = $false; Build = $buildShort; Tree = $treeShort; Line = "$Name build=$buildShort checkout=$treeShort stale"; Refusal = $why }
}

function Get-LifestoneHeadlessAssembly {
    param([Parameter(Mandatory)] [string] $RepoRoot)
    Join-Path (Join-Path $RepoRoot $script:BuildTargets.headless.Folder) 'Lifestone.Headless.dll'
}

Export-ModuleMember -Function Read-LifestoneBuildStamp, Get-LifestoneSourceStamp, Compare-LifestoneStamp, Test-LifestoneBuildStamp, Get-LifestoneHeadlessAssembly
