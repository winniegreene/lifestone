# Lifestone on a Mac

## Start here

The [Mac quick start](../README.md#mac) uses [Homebrew](https://brew.sh/) for
[Git](https://formulae.brew.sh/formula/git), [PowerShell 7](https://formulae.brew.sh/formula/powershell)
and [MariaDB](https://formulae.brew.sh/formula/mariadb). From the Git checkout, open **`Start.command`**
or run `bash Start.command` in Terminal. It looks in the Apple silicon and Intel Homebrew folders.
The scripts have offline tests. The full game and server still need a run on Mac hardware.

Start with **Explore**. Paste the path of the folder containing your Asheron’s Call files. You can also
supply a path from Terminal. Quote spaces as shown here.

```bash
./Start.command -Mode Explore -DatDir "$HOME/Games/Asheron's Call"
```

The launcher can fetch and check the correct .NET 10 SDK for your processor and the universal Godot
4.7.2 .NET editor. It keeps them in `cache/launcher/`. Choose **Play** when you want to log in.
Server setup uses its own data directory and port. Installing MariaDB is enough. You do not need to
start a Homebrew database service.

### If you manage the tools yourself

- [PowerShell 7](https://learn.microsoft.com/powershell/scripting/install/installing-powershell-on-macos) and Git must be on your PATH.
- Install the [.NET 10 SDK](../global.json) in `~/.dotnet` or set `LIFESTONE_DOTNET_ROOT`.
- Set `LIFESTONE_GODOT` to the executable inside the .NET edition of Godot 4.7.2, or use
  `<repo>/../Tools/Godot_v4.7.2-stable_mono_macos/Godot_mono.app/Contents/MacOS/Godot`.
- If setup misses MariaDB, set `LIFESTONE_MARIADB_PREFIX` to the folder containing `bin/mariadbd`.
- Set `LIFESTONE_DAT_DIR` to your absolute [game folder](../TECHNICAL.md#quick-start), or put the files in `client/`.

## Watching the sprint

Use **Fresh sprint** in the launcher to use the tools it installed. This command shows a plan
without starting anything.

```bash
./Start.command -Mode Sprint -PlanOnly
```

The sprint starts a fresh Qwinnie, with Koji and Wren waiting in Holtburg. Her clock starts at creation and freezes
when she reaches or passes level 80. She keeps playing in the same window until level 126.
The [M6 verdict](milestones/m6-finalization.md#current-acceptance-criteria) requires the wand and villa.
Both runs turn off outside orders. With manually installed tools, the direct script accepts
`-TargetLevel 80` to end at the timed milestone. The direct `-Go` flag confirms the reset immediately.

```bash
pwsh -File tools/sprint.ps1          # looks only: prints the plan and says what is missing
pwsh -File tools/sprint.ps1 -Go      # runs it
```

**`-Go` authorizes a fresh reset** of Qwinnie, Wren, Koji’s bank for Qwinnie and the previous villa’s linked storage.
Use a dedicated world. The launcher uses the main checkout's backend for setup, accounts and play.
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

- The full climb, Koji handoff and final verdict still need live verification.
- The live video feed and sprint recording require Windows screen capture.
- Linux has the same code paths as macOS but is untried.
