# One paired resume, with no persistent command in ACE's runtime directory.
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

function Get-VillaResumeStore([string] $RepoRoot) {
    # The launcher may run from a new detached worktree on the next build.
    $common = & git -C $RepoRoot rev-parse --path-format=absolute --git-common-dir 2>$null
    if ($LASTEXITCODE -eq 0 -and $common) {
        $RepoRoot = Split-Path -Parent $common
    }
    Join-Path $RepoRoot 'cache/villa-resume'
}

function Write-VillaFile([string] $Path, [string] $Text) {
    $file = [IO.File]::Open($Path, 'CreateNew', 'Write', 'None')
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes($Text)
        $file.Write($bytes, 0, $bytes.Length)
        $file.Flush($true)
    } finally {
        $file.Dispose()
    }
    if ([IO.File]::ReadAllText($Path) -cne $Text) { throw "Villa file failed verification at $Path" }
}

function Get-VillaSignature($Chests) {
    if ($Chests.Length -ne 2) { throw 'Both villa chest views are required.' }
    $seen = [Collections.Generic.HashSet[uint32]]::new()
    $entries = foreach ($chest in $Chests) {
        $key = [uint32]$chest.guid
        if (!$key -or !$seen.Add($key) -or $null -eq $chest.items) {
            throw 'Missing or duplicate villa chest view.'
        }
        "$key"
        foreach ($item in $chest.items) {
            if (![uint32]$item.guid -or !$seen.Add($item.guid) -or ![uint32]$item.wcid -or [int]$item.count -lt 1) {
                throw 'Invalid or duplicate villa item.'
            }
            "$key/$($item.guid)/$($item.wcid)/$($item.count)"
        }
    }
    ($entries | Sort-Object) -join ','
}

function New-VillaResumePlan {
    param([string] $Store, [string] $UserData, [guid] $Pair, [uint32] $House = 0)
    $path = Join-Path $UserData 'autopilot/qwinnie.json'
    $view = [IO.File]::ReadAllText($path) | ConvertFrom-Json
    if ($view.character -cne 'Qwinnie' -or ![uint32]$view.characterGuid -or $Pair -eq [guid]::Empty) {
        throw 'A paired Qwinnie checkpoint is required.'
    }
    $null = Get-VillaSignature $view.chests
    $plan = [ordered]@{
        pair = $Pair.ToString('N')
        owner = $view.characterGuid
        house = $House
        chests = @($view.chests | Select-Object guid, items)
    }
    [void][IO.Directory]::CreateDirectory($Store)
    $temp = Join-Path $Store ([guid]::NewGuid().ToString('N') + '.tmp')
    Write-VillaFile $temp (ConvertTo-Json -InputObject $plan -Depth 8)
    [IO.File]::Move($temp, (Join-Path $Store 'Qwinnie.next.json'))
}

function Assert-VillaArchive($Archive, $Plan, [string] $Id) {
    if ($Archive.format -cne 'lifestone-villa-v1' -or $Archive.id -cne $Id -or $Archive.owner -ne $Plan.owner -or
        ![uint32]$Archive.house -or ($Plan.house -and $Archive.house -ne $Plan.house) -or
        (Get-VillaSignature $Archive.chests) -cne (Get-VillaSignature $Plan.chests)) {
        throw 'Villa archive does not match the requested owner, house or inventory.'
    }
    # ACE.Entity.Enum.Properties: PropertyInstanceId.Container, PropertyInt.StackSize
    # and WeenieType.Container. Verify the full rows independently of the requested index.
    $records = @{}
    foreach ($row in $Archive.items) {
        $key = [string]$row.id
        $container = @($row.biota_properties_iid | Where-Object type -eq 2)
        $size = @($row.biota_properties_int | Where-Object type -eq 12)
        if ($records.ContainsKey($key) -or $container.Length -ne 1 -or $size.Length -gt 1 -or $row.weenie_type -eq 21) {
            throw "Invalid or nested villa record $key"
        }
        $count = if ($size.Length) { $size[0].value } else { 1 }
        $records.Add($key, "$($container[0].value)/$($row.weenie_class_id)/$count")
    }
    foreach ($chest in $Plan.chests) {
        foreach ($item in $chest.items) {
            $key = [string]$item.guid
            if ($records[$key] -cne "$($chest.guid)/$($item.wcid)/$($item.count)") {
                throw "Incomplete villa archive for item $key"
            }
            $records.Remove($key)
        }
    }
    if ($records.Count) { throw 'Extra items in villa archive.' }
}

function Read-VillaReply($Reader) {
    $line = $Reader.ReadLineAsync().WaitAsync([TimeSpan]::FromSeconds(95)).GetAwaiter().GetResult()
    if (!$line) { throw 'ACE disconnected during villa cleanup.' }
    if ($line.StartsWith('{"error":')) { throw ($line | ConvertFrom-Json).error }
    $line
}

function Invoke-VillaResume {
    param([string] $Runtime, [string] $UserData, [string] $Store, [guid] $Pair, [switch] $ClearVillaChests)
    $pending = Join-Path $Store 'Qwinnie.next.json'
    $started = Join-Path $Store 'Qwinnie.started.json'
    if (Test-Path -LiteralPath $started) {
        throw "An earlier villa cleanup needs review. Check $started and $Store/history before resuming."
    }
    if (!(Test-Path -LiteralPath $pending)) {
        if (!$ClearVillaChests) { return }
        New-VillaResumePlan -Store $Store -UserData $UserData -Pair $Pair
    }

    $json = [IO.File]::ReadAllText($pending)
    $plan = $json | ConvertFrom-Json
    $checkpoint = Join-Path $UserData 'autopilot/qwinnie.json'
    $before = [IO.File]::ReadAllText($checkpoint)
    $view = $before | ConvertFrom-Json
    if ($Pair -eq [guid]::Empty -or $plan.pair -cne $Pair.ToString('N') -or $view.character -cne 'Qwinnie' -or
        $plan.owner -ne $view.characterGuid -or (Get-VillaSignature $plan.chests) -cne (Get-VillaSignature $view.chests)) {
        throw "Villa request differs from the paired Qwinnie checkpoint. Review $pending."
    }
    $after = [Text.Json.Nodes.JsonNode]::Parse($before).AsObject()
    if (!$after.Remove('chests')) { throw 'Cannot invalidate the saved chest views.' }

    $id = [guid]::NewGuid().ToString('N')
    $signal = Join-Path $Runtime 'villa-resume.request'
    $folder = Join-Path $Store "history/$($plan.owner)/$id"
    $options = [IO.Pipes.PipeOptions]::Asynchronous -bor [IO.Pipes.PipeOptions]::CurrentUserOnly
    $pipe = [IO.Pipes.NamedPipeServerStream]::new("ls-villa-$id", 'InOut', 1, 'Byte', $options)
    $reader = $writer = $null
    $sent = $false
    try {
        $temp = "$signal.$id"
        Write-VillaFile $temp $id
        [IO.File]::Move($temp, $signal)
        $sent = $true
        try {
            $pipe.WaitForConnectionAsync().WaitAsync([TimeSpan]::FromSeconds(15)).GetAwaiter().GetResult() | Out-Null
        } catch {
            throw "ACE did not answer. Start ACE with the updated Lifestone mod before resuming. Request retained at $pending."
        }
        $reader = [IO.StreamReader]::new($pipe, [Text.Encoding]::UTF8, $false, 4096, $true)
        $writer = [IO.StreamWriter]::new($pipe, [Text.UTF8Encoding]::new($false), 4096, $true)
        $writer.AutoFlush = $true
        $writer.WriteLine((ConvertTo-Json -InputObject $plan -Compress -Depth 8))
        $archive = Read-VillaReply $reader
        Assert-VillaArchive ($archive | ConvertFrom-Json -Depth 100) $plan $id

        [void][IO.Directory]::CreateDirectory($folder)
        $backup = Join-Path $folder 'chests.json'
        Write-VillaFile $backup $archive
        Write-VillaFile (Join-Path $folder 'checkpoint.before.json') $before
        $hash = (Get-FileHash -LiteralPath $backup -Algorithm SHA256).Hash
        if ([IO.File]::ReadAllText($checkpoint) -cne $before -or [IO.File]::ReadAllText($pending) -cne $json) {
            throw 'The checkpoint or villa request changed during backup.'
        }

        # From this point an interruption needs inspection, never an automatic retry.
        [IO.File]::Move($pending, $started)
        $writer.WriteLine("archived $id $hash")
        if ((Read-VillaReply $reader) -cne "verified $id") { throw "ACE could not verify empty chests. Check $folder." }
        Write-VillaFile (Join-Path $folder 'verified.txt') "verified $id $hash"
        $temp = "$checkpoint.$id"
        Write-VillaFile $temp ($after.ToJsonString())
        if ([IO.File]::ReadAllText($checkpoint) -cne $before) { throw "Checkpoint changed. Check $folder." }
        [IO.File]::Move($temp, $checkpoint, $true)
        [IO.File]::Move($started, (Join-Path $folder 'request.json'))
        "Both villa chests verified empty. Backup at $folder"
    } finally {
        try {
            if ($sent -and [IO.File]::Exists($signal) -and [IO.File]::ReadAllText($signal) -ceq $id) {
                [IO.File]::Delete($signal)
            }
        } finally {
            try {
                if ($reader) { $reader.Dispose() }
                if ($writer) { $writer.Dispose() }
            } finally {
                $pipe.Dispose()
            }
        }
    }
}

Export-ModuleMember -Function Get-VillaResumeStore, New-VillaResumePlan, Invoke-VillaResume
