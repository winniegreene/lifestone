# Clear villa storage once on a paired resume

The normal `tools/climb.ps1 -Climber Qwinnie -SkipCreate` resume preserves storage. Add `-ClearVillaChests` once to request a cleanup, or queue one in advance. The option refuses character creation, solo runs and other climbers. A queued request is local to this repository and shared by its worktrees. A fresh run does not consume it.

## Queue while the sprint runs

Use PowerShell 7 and the game data directory for the **running** build. The example assumes `$runtime` is the ACE runtime directory and `$checkout` is the running checkout.

```powershell
Import-Module ./tools/lib/Climb.psm1 -DisableNameChecking
Import-Module ./tools/lib/VillaResume.psm1
$store = Get-VillaResumeStore $checkout
$pair = [guid][IO.File]::ReadAllText((Join-Path $runtime 'wren/current'))
New-VillaResumePlan -Store $store -Pair $pair -UserData (Get-ClimbUserDataFolder -RepoRoot $checkout)
```

The command creates `cache/villa-resume/Qwinnie.next.json` without replacing any pending request. Supply `-House` with the known root object GUID to pin that too. Review the file against the intended contents. Before activation you can cancel by moving the pending file out of the queue while the launcher is idle. ACE does not watch this directory.

## Resume

1. Use the matching launcher and updated server mod at the planned restart. Install the mod with the normal `server/setup-server.ps1 -ModOnly` procedure while ACE is stopped and start the backend. Keep the same character, paired run and checkpoint.
2. Add `-PlanOnly` to the usual paired resume to preview the cleanup without starting anything. A pending request needs no extra switch. Use the same resume arguments without `-PlanOnly` to proceed.
3. After taking the pairing lock, the launcher checks both chest views. ACE checks that Qwinnie is offline, owns the villa and has exactly two closed, linked chests. Each item ID, type, count and chest must agree across the plan, checkpoint, loaded world and shard. A pack or other nested container stops the operation.
4. The launcher saves the full item records and a checkpoint copy under `cache/villa-resume/history/<owner>/<request>/`. It reads the archive back, checks the records and sends its SHA-256 receipt. ACE checks the same contents again before clearing, then verifies both chests in memory and on the shard. The launcher removes only the stale chest views from the checkpoint, files the request alongside the backup and starts the pair.

## Checking pack slots

ACE's `Container.CountPackItems` and `Container.CountContainers` separate regular slots from items with `UseBackpackSlot`. The villa storage described in `src/Lifestone.Client/Session/Housing/VillaFacts.cs` has 26 regular slots and one pack slot per chest. These come from `PropertyInt.ItemsCapacity` and `PropertyInt.ContainersCapacity` on storage class 9687. Capacity alone says nothing about whether a pack is present. The mod reads each live chest's item capacity and checks every object, including containers and anything requiring a pack slot.

## If the resume stops

A pending `Qwinnie.next.json` means clearance was never authorized. Check any mismatch, missing mod or stale checkpoint before trying again. An unexpected runtime `villa-resume.request` is never overwritten.

A `Qwinnie.started.json` means clearance might have begun. Further paired resumes stop. Inspect both chests, the backup and `verified.txt` if present. Reconcile any partial result and the checkpoint before retiring the started request. The archive contains the original item records. Restoration requires separate operator action.
