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

The sprint is a fresh Qwinnie, with Koji the buff bot beside her, from level 1 to 80 in one game window.
The [M6 verdict](milestones/m6-finalization.md#current-acceptance-criteria) requires the wand and villa.
Use `-TargetLevel 126` for the optional extended run. Both runs turn off outside orders.

```bash
pwsh -File tools/sprint.ps1          # looks only: prints the plan and says what is missing
pwsh -File tools/sprint.ps1 -Go      # runs it
```

`-Go` sets up the local server (the first time is long: it builds the server and loads the world), adds the two accounts,
builds the game, starts the server, creates Koji, leaves him running in the background, then creates Qwinnie and lets her
climb. Run it again and the steps already done are skipped. It deletes a Qwinnie that is already on that server.

While it runs:

- Her settings file is `Autopilot-Qwinnie.ini` in the game's user data, copied from
  [tools/templates/Autopilot-Qwinnie.ini](../tools/templates/Autopilot-Qwinnie.ini). Its `[Display]` section holds the
  Mac's window and UI scale (`mac_window`, `mac_ui_scale`).
- **End it cleanly** by creating the file `cache/avatar/fresh/stop`. She goes home and logs off.
- Koji keeps running after she stops. The launcher printed his process id and how to stop him.
- The Mac is held awake with `caffeinate` while she climbs. Nothing in your settings changes.
- Logs are in `cache/sprint/<time>/`.

## What is not proved on a Mac

- The sprint itself: nobody has run it on a Mac. Parts of the support have been tried there (Godot keeps its user data
  where `tools/godot.ps1` expects it); the launcher has not.
- The offline fight simulator (`tools/fight-sim.ps1`).
- **Video:** the recording uses Windows' own screen capture, so a Mac sprint is not recorded.
- Linux has the same code paths as macOS but is untried.
