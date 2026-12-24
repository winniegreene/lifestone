# Lifestone

**Asheron’s Call for one player.** Walk out of Holtburg again, play a character of your own, or pull up a chair
and watch a mage learn her way around Dereth.

**M6 · The level ladder** &nbsp; **29:29:36** from character creation to level 80.
By then Qwinnie owned a villa and had made her Minor Smoldering Atlan Wand.

[Start on Windows](#windows) · [Start on Mac](#mac) · [Follow the climb](#qwinnies-run) · [Controls](TECHNICAL.md#controls) · [Technical guide](TECHNICAL.md)

## Welcome back

If you remember the purple swirl of a portal, you probably remember the sinking feeling of seeing your
health bar disappear on the other side. And then trying to remember *exactly* where you’d left your corpse.

Lifestone is a new Godot client that draws the world from your own Asheron’s Call files. A private
[ACEmulator](https://github.com/ACEmulator/ACE) server runs on the same computer. You can fly over the
landscape without a server, log in through the old character screens, or hand the controls to an autopilot.
There’s no public account to create or subscription to buy.

## Get started

Use a Git checkout and your own **end-of-retail Asheron’s Call files**. The first build needs internet access.
The launcher can download and verify the .NET SDK and Godot for this folder with your permission.
The game files stay where you keep them.

### Windows

On Windows 10 or 11 x64, install Git and PowerShell 7 from Windows Terminal if you need them.

```powershell
winget install --id Git.Git --source winget
winget install --id Microsoft.PowerShell --source winget
```

Open a **new** terminal and run these commands, or double-click **`Start.cmd`** in an existing checkout.

```powershell
git clone https://github.com/winniegreene/lifestone.git
cd lifestone
.\Start.cmd
```

### Mac

On Apple silicon or Intel, use [Homebrew](https://brew.sh/) in Terminal. You can leave out `mariadb` for Explore.

```bash
brew install git powershell mariadb
git clone https://github.com/winniegreene/lifestone.git
cd lifestone
./Start.command
```

Next time, double-click **`Start.command`** in Finder. You can also run `bash Start.command` from the checkout.
The Mac launch paths have offline checks. A full run on Mac hardware still needs verification.
See the [Mac guide](docs/macos.md) for manual setup and limitations.

### Your first visit

Choose **1 · Explore**. Paste the path to your game folder when asked. On Windows, it’s the folder
with `acclient.exe`. The launcher remembers the path for next time. You can also put the files in
`client/` inside the checkout.

| Choose | What happens |
| --- | --- |
| **1 · Explore** | Start over Holtburg. Hold the right mouse button to look around, use `WASD` to move and press `F` to land. |
| **2 · Play** | Set up the local world, then log in and create or select a character. In chat, `/auto` hands over control and `/stop` gives it back. |
| **3 · Check** | Check for the tools and files needed to play. Nothing gets installed or launched. |
| **4 · Fresh sprint** | Start Qwinnie’s timed climb after confirming the reset. Read the warning below first. |
| **5 · Gear, Stats and Wren** | Open a second launcher while she plays, choose 5, then visit [the dashboard](http://127.0.0.1:8787/). |

Explore needs `client_portal.dat` and `client_cell_1.dat`. Play and Sprint also need `client_local_English.dat`.
Add `client_highres.dat` for sharper textures. [File versions and manual setup](TECHNICAL.md#quick-start)
are in the technical guide. The first Play or Sprint builds ACE and loads the world database, so give it time.

> [!WARNING]
> **Fresh sprint is a reset.** Typing `FRESH` authorizes replacing Qwinnie and Wren, clearing Koji’s bank
> for her and clearing the previous villa’s linked chests. Use a dedicated world. To return to your own
> character, choose **Play**. Never use Fresh sprint to resume a climb.

## Qwinnie’s run

At level 39, Qwinnie went to see Corporal Massein about some Mosswarts. She walked away with
**15,599,999 XP**. The next level message said **45**. That’s why the timer watches for the first
message *at or above* 80. A good quest can skip the number altogether.

These are the splits from [M6 Candidate #2](docs/milestones/m6-finalization.md#m6-candidate-2). The clock starts when the character is created.
Shopping, portal trips, buff rounds and corpse runs all cost time.

| Elapsed | What happened |
| ---: | --- |
| 00:00:00 | Qwinnie entered the world at level 1. |
| 01:06:12 | Level 20. |
| 05:09:56 | Massein’s reward took her from 39 to 45. |
| 12:48:16 | Level 60. |
| 18:07:44 | The server confirmed she owned her villa. |
| 18:51:38 | She set the Minor Smoldering Stone in her Atlan Wand. |
| **29:29:36** | **Level 80. The on-screen clock froze.** |

Qwinnie has already made the climb to 80 unattended. The next challenge is to beat her time.
For a [full sprint verdict](docs/milestones/m6-finalization.md#current-acceptance-criteria), the run
must also finish in one window with the wand, the villa, no outside orders and a clean stop.
Candidate #2 needed a restart during the preview, after the clock had stopped at 80.

**M7 preview.** By default she keeps playing in the same window until 126, with the time to 80 still on
screen. Lady Aerfalle, Olthoi Chasm and Crystalline Crag are works in progress. The preview gives us
room to try them without changing the timed course.

## How she gets there

- **Qwinnie** starts in the Training Academy. She weighs travel time, quest rewards, the spells she can
  cast and the fights she can survive. She’ll buy supplies, switch damage types, salvage unwanted loot
  and keep gear she can grow into. When a hunt goes badly, she has to deal with vitae and find her corpse.
- **Koji** runs the buff and banking desk in Holtburg. Qwinnie pays for a round, picks up supplies and
  leaves things she won’t need on the next hunt. A trip back to town has to earn its keep.
- **[Wren the Blurry](docs/wren.md)** is her monarch and tinkerer. She turns salvage into upgrades, weighs
  the chance of losing a piece and hands gear back. Her own skills, equipment and packs have a read-only
  tab on the [gear page](docs/gear-page.md).

The [autopilot settings](tools/templates/Autopilot-Qwinnie.ini) give quests a level range. They leave the
choice of what to do next to the planner. Each sprint also keeps a private [character history](docs/sprint-history.md).
We can load Qwinnie as she was at 35, buffs and gear included, and try a dangerous fight in the
[fight simulator](docs/fight-sim.md) before risking another climb.

### Behind the stopwatch

Moving development from Claude to OpenAI Codex has shortened the time between noticing a delay, finding
it in a log and testing a fix. One small example was the pause just inside a portal network. Qwinnie used to
stand there after she arrived. Now she can start moving as soon as the game confirms her arrival.
Her running speed stayed the same.

## What’s still unfinished

This is a single-player fan project. You can fight with magic, a sword or a bow. The unattended climb
focuses on a mage. Many quests and NPC conversations, parts of crafting, fellowships and housing, and
some interface panels are unfinished. For the current details, see the [technical guide](TECHNICAL.md),
[chat commands](docs/commands.md) and [design notes](docs/).

Asheron’s Call belongs to its owners. Lifestone is independent and has no official affiliation or endorsement.
The repository contains no retail game files or screenshots. Lifestone is free software under the
[GNU Affero General Public License v3.0](LICENSE) and comes with no warranty.

## Thank you

Dereth is still here because the Asheron’s Call community kept working on it.

- The [ACEmulator](https://github.com/ACEmulator/ACE) team built the server and recovered the
  [world database](https://github.com/ACEmulator/ACE-World-16PY-Patches).
- [Chorizite](https://github.com/Chorizite) built [DatReaderWriter](https://github.com/Chorizite/DatReaderWriter)
  and [WorldBuilder](https://github.com/Chorizite/WorldBuilder).
- [OpenAC](https://github.com/eriknihlen/OpenAC), [ACViewer](https://github.com/ACEmulator/ACViewer) and
  [Mag-nus/acclient-AI-RE](https://github.com/Mag-nus/acclient-AI-RE) helped us understand the original client.
- The [Godot Engine](https://godotengine.org) contributors made the new client possible.

And thank you to Turbine’s original team for giving us Dereth in the first place.
