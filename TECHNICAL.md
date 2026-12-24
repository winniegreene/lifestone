# Lifestone: the technical guide

The [README](README.md) says what Lifestone is. This is everything else: where the project stands, how to set it up,
the controls, how it's put together, how to build and test it, and the licences.

**Asheron's Call, rebuilt for one player: a new Godot client that draws Dereth from your own game files and plays
against a local ACEmulator server.**

> **M6 · The level ladder.** Qwinnie reached level 80 in [29:29:36](README.md#qwinnies-run) with her
> Atlan wand and villa. The sprint continues to 126 by default. The [verdict](docs/milestones/m6-finalization.md#current-acceptance-criteria)
> checks the entire run, including the stop and any outside orders.

Lifestone is a new client for Asheron's Call as it stood when the official servers closed in January 2017 (client
11.6096). It's written in C# on Godot 4.7.2 .NET and reads the `.dat` files from your own copy of the game. The game
rules come from [ACEmulator](https://github.com/ACEmulator/ACE) (ACE), the community's open-source server, which runs
on your machine. The things Decal plugins used to bolt on are part of the client: auto-buff is built in, and the
autopilot hunts, loots, sells, buys, does quests and levels a mage while you watch.

It is **not** an official product, it contains **none** of the game's files or code, and it is **not** an online
client: everything runs on your computer, the server listens on 127.0.0.1 only, and there's no multiplayer.

## Where it stands

| Milestone | State | What it brought |
|---|---|---|
| M1: Explore Dereth | Done | The whole world, rendered from your dats, to fly and walk through |
| [M2: Log in](docs/milestones/m2-log-in.md) | Done | The local server, retail login and portal space, the retail interface |
| [M3: Fights and sound](docs/milestones/m3-lights-and-sound.md) | Done | Magic in all three schools, projectiles, lights and the game's own sound |
| [M4: Fights and loot](docs/milestones/m4-fights-and-loot.md) | Done | Melee and missile, looting, kits and potions, vendors, auto-buff, a wayfinder |
| [M5: The first dungeon](docs/milestones/m5-first-dungeon.md) | Done | A mage that plays the Black Spawn Den by itself for hours (one run: ten hours, 1,910 kills, no deaths) |
| [M6: The level ladder](docs/milestones/m6-the-ladder.md) | Level 80 reached | Qwinnie earns her Atlan wand and villa on the climb. The timer freezes at 80. |
| M7 | Preview | Continue to 126 and try new quests and hunting grounds as they become available |

**What you can do today.** Explore Dereth at any time of day, cast spells in the spell viewer, log in
through the character screens, fight, trade and use the fellowship and house tabs. Qwinnie has bought a
villa on a live climb.

**The climb.** Qwinnie starts in the Training Academy and hunts around Holtburg. Her level, travel time,
equipment, spells and survival estimates influence which quest or dungeon she tries next. Koji buffs her
and holds deposits. [Wren](docs/wren.md) works on spare equipment. Qwinnie casts from her spell bar,
drinks from her hotbar and recovers her corpse after a death. In ordinary play, chat commands let you
steer her. The timed sprint disables outside orders.

**Still in development.** Many quests, NPC conversations, crafting recipes, housing and fellowship features
and some interface panels remain unfinished. Creatures that crowd you can still jump back to where the
server has them ([physics](docs/physics.md)).

## Highlights

- **Retail visuals.** Terrain blending, scenery placement, buildings, interiors and the sky all follow retail's own
  algorithms, checked against reference renders. Only the cells you can see are drawn.
- **Smooth streaming.** Landblocks load around you in the background, so a 200 m/s flight from Holtburg to Arwic
  holds vsync.
- **The retail interface, rebuilt from the dats:** the same windows, fonts, icons and key map.
- **One action API.** The interface, the tests and the autopilot all act through it, and every action is checked
  against the server's answer.
- **A survival layer.** Keeping her alive comes first, over every fight, walk and trip: she fights back against
  anything that attacks her, manages her mana and stamina, drains and heals, and outruns creatures on the road.
- **A fight simulator.** `tools\fight-sim.ps1` runs ACE's own combat code offline against a real creature and her
  saved character. Every fight number in the project comes from it, from ACE's source or from the live logs
  ([fight simulator](docs/fight-sim.md)).
- **A wayfinder that's been everywhere.** It's checked by walking every landblock in Dereth offline, indoors and out
  ([world walk](docs/milestones/world-walk.md)).

## Quick start

Follow the [Windows](README.md#windows) or [Mac](README.md#mac) steps to install Git and PowerShell 7
and clone the repository. Open **`Start.cmd`** or **`Start.command`** from that checkout. Both use
[tools/start.ps1](tools/start.ps1). You can also use the launcher from a terminal.

```powershell
pwsh -NoProfile -File tools/start.ps1 -Mode Check
pwsh -NoProfile -File tools/start.ps1 -Mode Explore -DatDir "path to your game folder"
pwsh -NoProfile -File tools/start.ps1 -Mode Play
pwsh -NoProfile -File tools/start.ps1 -Mode Gear
pwsh -NoProfile -File tools/start.ps1 -Mode Sprint -PlanOnly
```

**Check** reports the prerequisites for local play. A missing tool returns a nonzero exit code. Select
Explore or Play to accept the local SDK and editor downloads. **Gear** needs Git and the SDK only. The
[package list](tools/first-run.json) pins downloads to hashes from the [.NET release index](https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/10.0/releases.json)
and [Godot release](https://github.com/godotengine/godot/releases/tag/4.7.2-stable).
The launcher checks each file before unpacking it into `cache/launcher/`. Tool paths apply to this launch
and its children. The menu never changes your system PATH.

For a new game folder, pass `-DatDir` to Explore or Play. Otherwise the launcher checks `LIFESTONE_DAT_DIR`,
then the path saved in `cache/launcher/game-folder.txt`, then `client/`. The client and ACE setup both
receive the same absolute path. To change the server’s data location, use the new folder on a launch
with the backend stopped so setup can rewrite its configuration.

### Manual setup

Use these instructions to manage the tools yourself. The direct scripts below need access to the tools
outside the launcher's private environment. Run commands from the checkout root (`<repo>`).

**1. Install the tools.** Mac users can follow the [Mac guide](docs/macos.md).

- Git for building the server.
- Windows 10 or 11 (x64) and a GPU with Direct3D 12 or Vulkan.
- [PowerShell 7](https://learn.microsoft.com/powershell/scripting/install/installing-powershell-on-windows).
- The [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (see [`global.json`](global.json)). A per-user
  install in `%LOCALAPPDATA%\Microsoft\dotnet` is found by itself.
- Godot 4.7.2, .NET edition (`Godot_v4.7.2-stable_mono_win64.zip` from
  [godotengine/godot](https://github.com/godotengine/godot/releases)). Unzip it into a `Tools` folder beside your clone,
  so it ends up at `<repo>\..\Tools\Godot_v4.7.2-stable_mono_win64\`. Anywhere else, set `$env:LIFESTONE_GODOT` to the
  executable or pass `-GodotExe <path>`.

**2. Add your game files.** Set `LIFESTONE_DAT_DIR` to the absolute path of your own Asheron’s Call
folder for this shell, or copy the files to `<repo>/client`. Git ignores that directory.

| File | Needed | Contents |
|---|---|---|
| `client_portal.dat` | Required | Models, textures, spells and animations (iteration 2072) |
| `client_cell_1.dat` | Required | Landblocks, buildings and dungeons (iteration 982) |
| `client_local_English.dat` | To play | Strings and the interface layouts (iteration 994) |
| `client_highres.dat` | Recommended | High-resolution textures (iteration 497) |

They're opened read-only. At start-up the log's `dats open` line should read `iterations=p2072-c982-l994-h497`; other
versions are untested.

**3. Explore Dereth.**

```powershell
pwsh -File tools\godot.ps1 -Run                                    # fly around Holtburg
pwsh -File tools\godot.ps1 -Run -GameArgs:'--start=arwic --walk'   # start on foot in Arwic
pwsh -File tools\godot.ps1 -Run -GameArgs:'--scene=spellviewer'    # the spell viewer
pwsh -File tools\godot.ps1 -Run -GameArgs:'--help'                 # every option
```

**4. Play on the local server.** [Server setup](server/README.md) builds ACE, prepares MariaDB and loads the world.

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File server\setup-server.ps1
pwsh -File tools\play.ps1
```

`play.ps1` starts the server if it isn't running, signs you in (the password never goes on a command line) and stops
what it started when you quit.

**5. Preview the sprint.** `pwsh -File tools/sprint.ps1` prints the plan and checks prerequisites
without making changes. `-PlanOnly` skips the checks as well. Use `-Platform macos -PlanOnly` to inspect
the Mac plan on another machine.

**Only in a dedicated world**, use the launcher’s Fresh sprint option to run it. The direct
`tools/sprint.ps1 -Go` command authorizes the reset without a second prompt. It replaces Qwinnie and Wren,
resets Koji’s bank for Qwinnie and clears the previous villa’s linked storage. `-TargetLevel 80` ends at
the timed goal instead of continuing to 126. See [run history](docs/sprint-history.md) and the
[verdict criteria](docs/milestones/m6-finalization.md#current-acceptance-criteria).

## Controls

**Exploring**

| Input | Action |
|---|---|
| `W` `A` `S` `D`, `E` / `Q` | Move; up / down when flying |
| Hold `Shift` / `Ctrl`, mouse wheel | Faster / slower; flying speed |
| Hold right mouse button, or `Tab` | Look around (`Esc` releases the mouse) |
| `F` | Fly or walk |
| `T`, `F7` | Teleport panel; next curated interior |
| `F3`, `F1`, `F9` | Performance overlay; About and licences; draw every loaded cell |

**Playing.** Retail's own key map, read from your dats. Lifestone adds:

| Input | Action |
|---|---|
| `1`-`9` | Cast from the spell bar in Magic mode; use a shortcut slot otherwise (`Alt` for slots 10-18) |
| `F7` | Lifestone's tools: search and teleport, where am I, add XP |
| `Scroll Lock` | The automation inspector (read-only) |
| `Pause` | Auto-buff on or off |
| `/auto`, `/stop` | Hand the controls to the autopilot, or take them back where it stands |
| `/trip`, `/rebuff`, `/quest <key>`, `/ladder`, `/home`, `/status` | Orders to a running autopilot ([commands](docs/commands.md)) |
| `Shift`+`Esc` | Log off |

Retail's chat commands work as they did (`/tell`, `/reply`, `/say`, `/afk`, `/lifestone`, `/marketplace` and so on).

## How it works

```mermaid
flowchart LR
    dats[("Your .dat files")]
    subgraph lifestone ["Lifestone"]
        data["Lifestone.Data<br/>dat decoding, retail algorithms"]
        client["Lifestone.Client<br/>client logic, automation"]
        game["Lifestone.Game<br/>Godot presentation"]
        net["Lifestone.Net<br/>AC protocol"]
    end
    subgraph server ["Local server"]
        ace["ACEmulator<br/>game rules"]
        db[("MariaDB<br/>world database")]
    end
    dats --> data --> client --> game
    data --> game
    net -.-> client
    dats -.-> ace
    ace --- db
    net -.->|"UDP on 127.0.0.1"| ace
```

- **Lifestone.Data** decodes the dats and holds the retail algorithms: textures, models, terrain, scenery, cells,
  animation, particles and spells. No engine.
- **Lifestone.Client** decides what to load and show, holds the game state and the action API, and runs the
  automation. No engine, no sockets, no file access, so it's tested directly.
- **Lifestone.Game** is the Godot project, presentation only. AC's Z-up world becomes Godot's Y-up world in one
  place, `scripts/Core/AcToGodot.cs`.
- **Lifestone.Net** speaks the AC network protocol ([protocol](docs/protocol.md)).
- **The server** (`server/`) builds ACE from a pinned release and runs it with MariaDB as your user, on 127.0.0.1.
  AC was server-authoritative, so this is where the rules live. Lifestone's own server mod adds a few tools and the
  buff bot.

## Principles

- **Faithful, with sources.** Every algorithm and constant names where it came from: ACE, a retail client function,
  OpenAC, ACViewer or WorldBuilder. No retail code is copied. Unknowns are logged as named TODOs, never guessed.
- **Without retail's glitches.** Where retail had a visible bug, Lifestone fixes it and a flag brings it back
  (`--retail-normals`, `--retail-sky-anchor`).
- **Your machine stays yours.** No admin rights, installers, services or system settings. The game downloads nothing
  at runtime; only server setup goes online, for pinned, checksummed downloads. The client loads no outside code.
- **Automation plays fair.** It sends only the actions a player could, and only to a local server.

## Development

Build and run the tests (the full guide, with the live gate, the slice check and the smoke suite, is in
[docs/development.md](docs/development.md)):

```powershell
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'; $env:DOTNET_NOLOGO = '1'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'; $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
dotnet build Lifestone.slnx --disable-build-servers
dotnet test Lifestone.slnx --disable-build-servers --filter "Category!=Loopback&Tier!=Soak&Tier!=Exhaustive&Tier!=Timing&Tier!=Tool&Status!=KnownFailure"
```

Warnings are errors. Tests that need the dats skip without them. That filter leaves out the tests that need the
local server, the long soaks, the full dat sweeps, the lead-run tools, the wall-clock tests
(`[Trait("Tier","Timing")]`, run alone on a quiet machine) and any known failure (`[Trait("Status","KnownFailure")]`,
none today). `pwsh -File tools\smoke.ps1` runs the whole integration suite off-screen.

**Layout:** `src/` holds the seven projects, `tests/` their tests, `server/` the local backend and the mod, `tools/` the
launcher and scripts, and `docs/` the design notes, milestones and [third-party sources](docs/third-party/). Start with
the [goals](docs/goals.md), the [session model](docs/session.md) and the [automation engine](docs/automation-engine.md).

**Contributing.** Issues and pull requests are welcome, under the repository's licence. Name the source of every
retail behaviour you add, never commit retail data or anything rendered from it, keep the build at zero warnings, and
check rendering changes against the golden viewpoints. Coding agents follow [`CLAUDE.md`](CLAUDE.md).

## FAQ

**Do I need the original game?** Yes, its data files. Lifestone includes none of them; it reads yours without
changing them.

**Can I play online or with friends?** No. It's single-player, and the server only listens on your own machine.

**Why not run the retail client against a local ACE?** You can. Lifestone is for what that can't give you: a modern
engine, retail visuals without retail's glitches, a client you can read and change, and automation built in.

**Why Godot?** It's open source, runs C# well and is small to ship. Everything but the presentation lives in plain
.NET libraries, so the engine could be swapped.

**Linux or macOS?** The scripts, the server setup and the game have macOS support, but Lifestone is built and tested
on Windows and has not been run on a Mac end to end. See [docs/macos.md](docs/macos.md). Linux is untried.

## License

Lifestone is free software under the **GNU Affero General Public License v3.0** (see [LICENSE](LICENSE)) and comes
with **no warranty**. The grant is "AGPL-3.0-or-later" and the copyright holder is the Lifestone authors;
the two data files taken from ACE's world database are AGPL-3.0-only. The same notices are in the game's About panel (`F1`).

Lifestone builds on these works, which keep their own licenses:

| Work | License | Used for |
|---|---|---|
| ACEmulator (ACE) | AGPL-3.0 | the bundled server; game rules and algorithms ported from its source |
| ACE-World-16PY-Patches | AGPL-3.0 | the world database: places, portals and spell visuals |
| OpenAC | MIT | terrain blending code (TexMerge); network transport and message codecs |
| Chorizite DatReaderWriter | MIT | reading the dat files |
| WorldBuilder | MIT | landscape and terrain blending reference |
| ACViewer | GPL-3.0 | terrain blending, named locations and test oracles |
| Godot Engine | MIT | the game engine |

Server setup also builds ACE and downloads MariaDB Server 11.4 (GPL-2.0) on your machine; neither is stored here or
redistributed ([server/README.md](server/README.md#licensing)). NuGet packages come from nuget.org only:
Chorizite.DatReaderWriter 2.1.9 (MIT), the Godot C# SDK 4.7.2 (MIT), and xunit, its runner and the test SDK for
tests (Apache-2.0 / MIT).

Asheron's Call and its data files belong to their owners. Lifestone isn't affiliated with or endorsed by them, and
this repository holds no retail game data: you must supply your own client files. That is also why there are no
screenshots here: every render shows retail game data.

The people whose work Lifestone stands on are thanked in the [README](README.md#thank-you).
