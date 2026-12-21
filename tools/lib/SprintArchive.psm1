# One local pipe per sprint. The mod never receives a path to write to.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Start-SprintArchive([string]$Runtime, [string]$OutDir, [string]$Character, [int]$TargetLevel) {
    $id = [Guid]::NewGuid().ToString('N')
    $root = Join-Path $OutDir 'history'
    [void][IO.Directory]::CreateDirectory($root)
    if (!$IsWindows) { [IO.File]::SetUnixFileMode($root, [IO.UnixFileMode]448) }
    $request = Join-Path $Runtime 'sprint-capture.json'
    if (Test-Path $request) {
        throw "A sprint already requested capture. Check $request and its launcher before starting another sprint."
    }
    $metadata = @{id=$id;launcher=$PID;character=$Character;target=$TargetLevel;utc=[DateTime]::UtcNow.ToString('o');version=1}
    $versions = Join-Path (Split-Path $Runtime -Parent) 'versions.json'
    if (Test-Path $versions) {
        $pins = Get-Content $versions -Raw | ConvertFrom-Json
        $metadata.ace = $pins.ace.commit
        $metadata.world = $pins.world.tag
    }
    $metadata | ConvertTo-Json | Set-Content (Join-Path $root 'manifest.json')
    $job = Start-ThreadJob -ArgumentList $id,$root,$Character -ScriptBlock {
        param($id,$root,$name)
        $ErrorActionPreference = 'Stop'
        $pipe = [IO.Pipes.NamedPipeServerStream]::new("ls-sprint-$id", [IO.Pipes.PipeDirection]::In, 1,
            [IO.Pipes.PipeTransmissionMode]::Byte, [IO.Pipes.PipeOptions]::CurrentUserOnly -bor [IO.Pipes.PipeOptions]::Asynchronous)
        try {
            $timeout = [Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds(20))
            try { $pipe.WaitForConnectionAsync($timeout.Token).GetAwaiter().GetResult() | Out-Null } finally { $timeout.Dispose() }
            $reader = [IO.StreamReader]::new($pipe)
            if ($reader.ReadLine() -cne $id) { throw 'Wrong sprint capture handshake' }
            $id | Set-Content (Join-Path $root 'ready')
            $seq = 0
            $saved = 0
            $missed = 0
            while ($null -ne ($line = $reader.ReadLine())) {
                if (!$line) { continue }
                $json = [Text.Json.JsonDocument]::Parse([string]$line, [Text.Json.JsonDocumentOptions]::new())
                try {
                    $row = $json.RootElement
                    $n = $row.GetProperty('sequence').GetInt64()
                    $level = $row.GetProperty('level').GetInt32()
                    $who = $row.GetProperty('player_row').GetProperty('id').GetUInt32()
                    $reason = $row.GetProperty('reason').GetString()
                    if ($row.GetProperty('format').GetString() -cne 'lifestone-live-character-v1' -or
                        $row.GetProperty('sprint').GetString() -cne $id -or $row.GetProperty('character').GetString() -ine $name -or
                        $level -lt 1 -or $who -eq 0 -or $reason -cnotin @('login','level','build','death','quest','logout') -or $n -le $seq) {
                        throw 'Invalid or out-of-order character snapshot'
                    }
                    $dir = Join-Path $root ('{0:X8}/level-{1:D3}' -f $who,$level)
                    [void][IO.Directory]::CreateDirectory($dir)
                    $file = Join-Path $dir ('{0:D7}-{1}.json' -f $n,$reason)
                    [IO.File]::WriteAllText("$file.tmp",$line)
                    [IO.File]::Move("$file.tmp",$file)
                    $index = @{sprint=$id;seq=$n;guid=$who;level=$level;previous=$row.GetProperty('previous_level').GetInt32()
                        xp=$row.GetProperty('xp').GetInt64();reason=$reason;utc=$row.GetProperty('utc').GetString()
                        file=[IO.Path]::GetRelativePath($root,$file);missed=$n-$seq-1}
                    [IO.File]::AppendAllText((Join-Path $root 'captures.ndjson'), ($index | ConvertTo-Json -Compress) + "`n")
                    $missed += $index.missed
                    $saved++
                    $seq = $n
                } finally { $json.Dispose() }
            }
            if (Test-Path (Join-Path $root 'ready')) {
                @{sprint=$id;saves=$saved;missed=$missed;utc=[DateTime]::UtcNow.ToString('o')} |
                    ConvertTo-Json | Set-Content (Join-Path $root 'closed.json')
            }
        } finally { $pipe.Dispose() }
    }
    $archive = @{Id=$id;Job=$job;Request=$request;Root=$root}
    try {
        $metadata | ConvertTo-Json | Set-Content "$request.$id"
        [IO.File]::Move("$request.$id",$request)
        $deadline = [DateTime]::UtcNow.AddSeconds(20)
        while (!(Test-Path (Join-Path $root 'ready'))) {
            if ($job.State -in 'Failed','Completed','Stopped') { Receive-Job $job; throw 'Capture listener exited' }
            if ([DateTime]::UtcNow -ge $deadline) { throw 'No live capture handshake. The local backend needs the current Lifestone server mod for per-level saves.' }
            Start-Sleep -Milliseconds 100
        }
        return $archive
    } catch {
        $failure = $_
        try { Stop-SprintArchive $archive } catch { Write-Warning $_ }
        throw $failure
    }
}

function Stop-SprintArchive($Archive) {
    $request = $Archive.Request
    if ((Test-Path $request) -and (Get-Content $request -Raw | ConvertFrom-Json).id -eq $Archive.Id) {
        [IO.File]::Delete($request)
    }
    $job = $Archive.Job
    try {
        if (!(Wait-Job $job -Timeout 8)) { throw 'Sprint capture did not drain within eight seconds' }
        Receive-Job $job -ErrorAction Stop
        $closed = Join-Path $Archive.Root 'closed.json'
        if (Test-Path $closed) {
            $summary = Get-Content $closed -Raw | ConvertFrom-Json
            if (!$summary.saves -or $summary.missed) { Write-Warning "Incomplete character archive. Check $closed" }
        }
    } finally { Remove-Job $job -Force }
}

Export-ModuleMember -Function Start-SprintArchive, Stop-SprintArchive
