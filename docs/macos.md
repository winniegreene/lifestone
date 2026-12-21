# Lifestone on a Mac

The scripts, the local server and the game have macOS support. **It has not been run on a Mac end to end**, so expect to
meet a first fault or two. Each step stops by name; send back what it printed.

## What you need

- **PowerShell 7** ([Microsoft's install guide](https://learn.microsoft.com/powershell/scripting/install/installing-powershell-on-macos)).
- **Git.**
- **The .NET 10 SDK** ([global.json](../global.json)). A per-user install in `~/.dotnet` is found by itself.
- **Godot 4.7.2, the .NET (mono) edition**, macOS download. Put its `Godot_mono.app` in a `Tools` folder beside your
  clone: `<repo>/../Tools/Godot_v4.7.2-stable_mono_macos/Godot_mono.app`. Or set `LIFESTONE_GODOT` to the executable.
- **MariaDB:** `brew install mariadb`. The pinned server is a Windows build, so a Mac runs its own. The setup warns when
  the series is not the pinned one, and goes on. `LIFESTONE_MARIADB_PREFIX` names a folder holding `bin/mariadbd`.
- **Your own Asheron's Call data files**, copied into `<repo>/client`: `client_portal.dat`, `client_cell_1.dat` and
  `client_local_English.dat`; `client_highres.dat` is recommended. Lifestone includes none of them.

## The sprint in one command

The sprint starts a fresh Qwinnie with Koji the buff bot beside her. Her clock starts at creation and freezes
when she reaches or passes level 80. She keeps playing in the same window until level 126.
The [M6 verdict](milestones/m6-finalization.md#current-acceptance-criteria) requires the wand and villa.
Use `-TargetLevel 80` to end at the timed milestone. Both runs turn off outside orders.

```bash
pwsh -File tools/sprint.ps1          # looks only: prints the plan and says what is missing
pwsh -File tools/sprint.ps1 -Go      # runs it
```

`-Go` deletes and recreates Qwinnie. The launcher uses the main checkout's backend for setup, accounts and play.
It reuses a healthy server and refuses a partial start. The game, headless client and template come from the checkout
where you run the sprint. Both builds must match before Koji's reset.

For a fresh sprint, Koji drops Qwinnie's previous deposits while online. The launcher checks the empty bank,
stops the identified bot, replenishes his kit and starts him on the sprint build. If he was offline, it first runs
the kit and logs him in to inspect the bank. It checks the new process, opening taper stack and trade notes before
starting the climb. A failed check leaves Qwinnie uncreated or unchanged. A resumed climb skips this reset.

Her own potion purchase and automatic hunt switches appear as `autopilot decision` in the log.
The M6 verdict still rejects any accepted external order, including an older acceptance line with no origin.

While it runs:

- Her settings file is `Autopilot-Qwinnie.ini` in the game's user data, copied from
  [tools/templates/Autopilot-Qwinnie.ini](../tools/templates/Autopilot-Qwinnie.ini). Its `[Display]` section holds the
  Mac's window and UI scale (`mac_window`, `mac_ui_scale`).
- **End it cleanly** by creating the file `cache/avatar/fresh/stop`. She goes home and logs off.
- Koji keeps running after she stops. The sprint folder holds his process ID in `koji.pid`.
- The Mac is held awake with `caffeinate` while she climbs. Nothing in your settings changes.
- Logs are in `cache/sprint/<time>/`. The [character archive](sprint-history.md) in `history/` includes per-level FightSim saves.

## What is not proved on a Mac

- The complete fresh run through the level-80 verdict, including the new Koji handoff, still needs live verification.
- **Video:** the recording uses Windows' own screen capture, so a Mac sprint is not recorded.
- Linux has the same code paths as macOS but is untried.
