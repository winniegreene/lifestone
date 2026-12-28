# Lifestone: notes for coding agents

Lifestone is a faithful, single-player Asheron's Call. It is a Godot 4.7 (.NET, C#) client that:
- renders the user's own retail dats;
- talks the AC protocol to a bundled ACE server on localhost;
- plays the game by itself: the automation is part of the client.

The milestone under way is **M6, "the level ladder"**: Qwinnie, a fresh mage, climbs from level 1 to 80 on its own over
varied grounds, cheat-free, and gets the Atlan wand and the villa (M6 D151). M1 to M5 are complete.

## What to read

1. This file. Every standing rule is here or in a file it names; none is defined only in a finished milestone's plan.
2. [Current M6 acceptance criteria](docs/milestones/m6-finalization.md#current-acceptance-criteria).
   For the authorized consolidation and sprint, prioritize the shared decisions and live blockers. The older
   checklist provides background for individual issues. Its historical approval and batch quotas are superseded
   for these phases. [The M6 plan](docs/milestones/m6-plan.md) records earlier decisions.
3. For work on the automation, [docs/autopilot-rules.md](docs/autopilot-rules.md): the owner's standing rules for how
   a character plays.
4. `cache/m6/now.md`, when it exists (untracked, this machine only): what is running now and the unmerged branches.
   Open questions are rows of the finalization list.

Read by section. Never read `docs/milestones/m6-plan.md` or `docs/session.md` whole; `docs/session.md` opens with a
map by topic. `README.md`, `TECHNICAL.md` and `docs/goals.md` describe the project for people. The finished
milestones' plans under `docs/milestones/` are history.

## Hard rules

### Machine safety comes first

- **Elevation.** Never cause an elevation (UAC) prompt without first telling the owner exactly what it is (program,
  publisher, purpose) and getting their go-ahead in chat.
- **Installs.** Per-user, no-admin installs only. Make no service, scheduled-task, registry, firewall, PATH, persistent
  environment, certificate or file-association changes.
- **Network.**
  - Servers bind to 127.0.0.1 only.
  - The gear page reaches the tailnet only through `tailscale serve`; nothing binds another address.
  - Never connect to game servers or other machines on the local network.
  - Use the internet only for pinned downloads, package restore and reading public sources.
- **Third-party code.**
  - Pin every download (version and SHA-256) and verify it.
  - Read third-party code before building or running it.
  - Add no NuGet package without the owner's approval.
- **.NET.** For every `dotnet` process:
  - set `DOTNET_CLI_TELEMETRY_OPTOUT=1`, `DOTNET_NOLOGO=1`, `DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=false` and
    `DOTNET_GENERATE_ASPNET_CERTIFICATE=false`. Otherwise the SDK's first run edits the user PATH and creates a
    certificate;
  - pass `--disable-build-servers`.
- **Git and signing.**
  - Don't run `gpg` or `git verify-commit`, which create a keyring. Check signatures with `gh api` instead.
  - Never use `git stash`: parallel worktrees share it.
  - Worktrees need `git config core.longpaths true`.

### The repository is public

- **No personal details.** Tracked files never contain:
  - paths outside the repository;
  - user, machine or account names;
  - IP addresses, e-mail addresses or handles;
  - quotes from conversations.

  Write `<repo>` for the checkout.
- **Private files.** Files listed in `.git/info/exclude` are the owner's private files. Never open, read, quote or
  commit them.
- **Credentials.**
  - They live only in `server/runtime/secrets.json` (gitignored).
  - Never print, log, record or commit a password.
  - ACE's packet log writes the login password in clear text, so it stays under `server/runtime/`.
- **Commits and pushes.**
  - Commit through `tools/commit.ps1`, which sets `TZ=UTC` and uses the repository's configured identity.
  - Push only `master`, only when the owner asks, and never with `--all` or `--mirror`.

### Data and sources

- Never commit retail dats or anything derived from them: images, audio, dumps, fixtures, screenshots or videos.
  Derived data may go in `cache/` (gitignored).
- Never paste decompiled Turbine code. Re-express the behaviour, and cite the function name and its 11.6096 address.
- Ported code carries a header naming the source repository, commit, path and licence, and is listed in
  `docs/third-party/`.
- The owner's knowledge corpus (a sibling checkout, outside the repository) is read-only, and nothing from it is
  committed.

### Numbers come from the corpus

Everything about how the game behaves is on this machine: ACE's source, the world and shard databases, the retail dats
and the live logs. A chance, a rate, a hit size, a kill time, a spawn count or a "can she..." is looked up or simulated
before it is said or written. It is never guessed, hoped, expected or rounded from memory.

- **Ask the server first.** `pwsh -File tools\fight-sim.ps1` runs ACE's own combat code offline on the real creature and
  the character as last saved ([docs/fight-sim.md](docs/fight-sim.md)). Any agent runs it, from any worktree; it starts
  nothing and writes no database.
  - `matchup <creature>`: whether her spells land, what they hit for, the casts and seconds a kill takes, what the
    creature does to her, how many at once she survives.
  - `rank`: every placed creature and ground, ranked for her, with the way in.
  - `her`, `creature <name>`, `cast <spell>`: the facts about her, a creature and a cast.
  - `--set "War Magic=420,health=300,level=80"` on any command: the same with a what-if sheet, in memory only.
- **Which dungeons a character can run:** `pwsh -File tools\dungeon-fit.ps1 -Her <name>` ([docs/dungeon-fit.md](docs/dungeon-fit.md)).
  It ranks every dungeon of the world by the experience an hour at its best spot, with her heals counted, and caches
  each step in `cache\dungeon-fit\`, so a sheet already worked out costs seconds.
- **What it does not answer, read at the source:**
  - a rule or formula: `vendor-eval/ACE/Source/ACE.Server`, cited by file and function;
  - a creature, item, spell, spawn, portal or quest fact: a read-only SELECT through `server\runtime\mariadb-ace.cnf`;
  - geometry, animations and the spell table: the dats through `Lifestone.Data`;
  - what happened: the live log, cited by file and time.
- **Every number names its source** in notes, briefs, commit messages and code comments: the simulator's command, the
  ACE function, the SELECT, or the log line. A game number with no source is a defect. In chat with the owner the number
  is stated plainly, and the source goes in the notes.
- **A guess is a defect.** "I hope", "should be able to", "probably", "I expect", "about half", "seems to" and
  "roughly" do not belong in a sentence about game behaviour. Replace the sentence with the number, or with "not known
  yet" and the command or query that answers it, and run that before going on.
- **In code,** a constant that stands for a game fact is derived where it is used (the creature table, the spell table,
  the live state), or it is a named `TODO(...)` that logs loudly. A hand-typed game number is never a resting place.
- **Before** a new ground, a new fight rule, a change to one, or a claim to the owner about a fight: the simulator's
  output for it is in the note.
- **When the simulator and a live log disagree,** that is a finding. Stop and report both numbers.

### Running Godot

Automated runs go through `pwsh -File tools\godot.ps1 -Run -Offscreen -IsolateUserData -TimeoutSeconds <n>`. Keep
`-IsolateUserData` and `-TimeoutSeconds`. A visible window is fine: `-Offscreen` stays the documented flag but does not
hide the window. Tests, checks and review frames run at 800x600; larger sizes are opt-in.

Video: every recording is of the game window itself, never a screen region. Use `tools/WindowCapture.psm1` (ffmpeg
`gfxcapture`, Windows Graphics Capture); never gdigrab or ddagrab (`docs/hero-video.md` §9).

### Rules for agent sessions

Every brief cites this section instead of restating it. All of these are in force for every agent, lead or slice.

- **Database:** no writes of any kind. Read-only SELECTs only, through the existing `server\runtime\mariadb-ace.cnf`, or
  through `tools\fight-sim.ps1`, whose reads are ACE's own queries (it never initialises ACE's writer, so no save can
  run).
- **Backend:** it runs only from the main checkout, and only the lead of the live work starts and stops it.
  - Never `-AllowStaleMod`.
  - `server\setup-server.ps1 -ModOnly` (the server mod's reinstall) is pre-approved for an item's lead. Any other run
    of `setup-server.ps1` needs the owner's go-ahead.
  - Slices never run `server\*.ps1`, `tools\play.ps1` against a live server, Loopback or Soak tests, or
    `smoke.ps1 -Backend require|start`. Loopback tests they write must compile and say what they prove, and the lead
    runs them.
- **Live runs:** never stop, pause, kill or restart a live run (a climb, a sprint, a soak, the buff bot) without the
  owner's go-ahead in chat, even when it is stuck. Report what happened, and write the fix in a worktree. Dora's runs
  are one exception (Accounts, below). The buff bot is the other: the lead may stop it to rebuild the main checkout and
  starts it again at once (the owner, 2026-12-02), saying so in chat.
  - **The lead of the M6 finalization** (M6 D152) may start, stop and restart the backend (`server\start-server.ps1`,
    `server\stop-server.ps1`), Koji, Qwinnie and Dora at will, saying so in chat (the owner, 2026-12-08). A restart of
    Qwinnie is a reload of the same character (`climb.ps1 -SkipCreate`); re-creating her, and so resetting Koji, stays
    the owner's word. Any `setup-server.ps1` run but `-ModOnly` still needs the owner's go-ahead.
  - **A sprint runs with no intervention** (the owner, 2026-12-11). Once a fresh Qwinnie's sprint is launched, nothing
    stops, reloads or restarts her, Koji or the backend until it ends or the owner says so in chat: not for a merged fix,
    not for a rebuild. A fix lands on master and waits for the next fresh run.
  - Every build, test and simulator run starts at BelowNormal priority, beside a live run or not:
    `pwsh -NoProfile -Command "(Get-Process -Id $PID).PriorityClass = 'BelowNormal'; dotnet test ..."`. Test hosts
    also lower themselves and keep to cores 16 to 31 (`tests/Shared/TestHostLimits.cs`). While iterating, run the
    tests a change touches by `--filter`; the whole suite is for the slice check and the gates.
  - At most three heavy runs at a time. A slow frame with other builds running is the machine: rerun before blaming
    the code.
- **Accounts:** automation uses only the accounts `test`, `test-melee`, `test-archer`, `test-tools`, `qwinnie`,
  `buffbot`, `dora`, `wren` and `hazzard`. Who lives where is the table in [docs/development.md](docs/development.md), "Live tests and
  the live gate".
  - **Baseline, never reset or levelled:** `Lifestone Smoke` and `Lifestone Loopback`.
  - **Gate characters:** `BSD Mage`, `Holtburg Hunter`, `Holtburg Brawler` and `Holtburg Archer` are levelled only by
    their build scenarios and their loops' kills, and are never reset or purged. One exception: each live gate deletes
    and re-creates `BSD Mage`, the Brawler and the Archer at its start (`--fresh-character`), and the new copy purges
    the old one. `Holtburg Hunter` is never re-created.
  - **Climbers, never granted anything:** `Winnie` (on `test`; re-created at each gate the same way, and run alone on
    `test` after the gate's lanes), `Qwinnie` (on `qwinnie`; in no gate's lane; only she and her own tools run on
    that account) and `Hazzard` (on `hazzard`; the swordsman, [docs/hazzard.md](docs/hazzard.md); in no gate's lane;
    only he and his own tools run on that account; a start keeps him while he lives, and only `climb.ps1 -Recreate`
    deletes him). A gate above the ladder's reach runs on a character built to the level, never on a climber.
  - **The buff bot:** `Koji the Enchanter` (on `buffbot`) is a real character with a granted kit. Only its own
    windowless client and its own tools run on that account, and it is in no gate's lane. A copy of a climber on
    `dora` (`-CopyOf`) visits him as its source does: tells and gives from her own account, never a login to his
    (the owner, 2026-12-10).
    - **Reset with Qwinnie** (the owner, 2026-12-07): when Qwinnie is re-created, Koji is reset before her new run
      starts. While he runs, `pwsh -File tools\koji-reset.ps1` drops every piece any Qwinnie banked with him. Then he
      is stopped, `tools\koji-reset.ps1 -Kit` tops his tapers back to a full stack and his trade notes back to 50, and he is started again on the
      build the sprint runs.
  - **The live test character:** `Dora` (on `dora`; the owner, 2026-11-30, M6 D146) is the agents' to control in full.
    Only she and her own tools run on that account, and she is in no gate's lane.
    - **Her runs** need no further go-ahead: her lead starts and stops them at will, at 1920x1080 in Qwinnie's view.
      They use the backend as it stands, and nothing done for her restarts it while another live run is up.
    - **Cheats are allowed:** granted stats, re-creation and hops, through the server mod's own verbs as the buff
      bot's kit is. No agent writes the database for her.
    - **Her build:** every player spell, each spell a scroll in the world teaches (her skill decides what she can
      cast; no spell is held back by her level), the
      Pathwarden set a climber starts in for armour, under her own buffs, and no buff bot; or, with `-CopyOf <character>`,
      an exact copy of that character's sheet, spellbook and worn items (the owner, 2026-12-10). With `-CopyOf`, she
      also asks Koji for buffs and may use his summoned portals, but never his bank (the owner, 2026-12-10). She fights
      real spawns only, by the player's rules.
    - **Beside Qwinnie:** she may run while Qwinnie's run goes, and may share her ground (the owner, 2026-12-02).
  - **Free to level or purge:** only `Lifestone Throwaway` (on `test-tools`) and `Dora`. `Lifestone Tools` (on
    `test-tools`) is the Throwaway's purge caller: created once when absent, never levelled or reset.
  - A new test character or account is the owner's decision.
- **Off limits:** never open or print the user profile's `.lifestone-secrets` key file, the values in
  `server\runtime\secrets.json`, or the files listed in `.git/info/exclude`.
- **Godot:** at most three Godot runs at a time across all agents, so a frame-time failure is likely contention:
  rerun once, then report it.
- **Git:** work on your own branch, in your own worktree. Never touch master or another worktree; the one exception
  is an item's lead merging the item branch to master at the end of the item's gates. Leave existing worktrees alone
  unless a decision names them.
- **Numbers:** a report states each game number with its source and holds no guess. `tools\fight-sim.ps1` is not a
  server script: a slice runs it.
- **Checks:**
  - No silent retries. A judged verdict field reads what it names on screen or in the state. A new judge is
    report-only in its first gate.
  - New behaviour or policy (a new rule of play, a new judge) lands on by default, with an option, a key in her
    settings file where the rule has figures or words, to turn it off or change it (the owner, 2026-12-17). One Dora
    run afterwards confirms it. This replaces "lands with its option off by default": an option already left off keeps
    its default until the owner rules on it (the finalization list's built-off rows).
  - A bug fix whose cause is proved (a log line, an ACE function, an offline walk or a test that fails before and passes
    after) lands on by default, and one Dora run afterwards confirms it (the owner, 2026-12-02).
  - No test depends on luck, and every wait is bounded and named.
  - No stand-in or tool-spawned creature in any test, check or stand-in world. Fights, loot and heals are proved live
    against real spawns, or by scripted tests that draw nothing.
  - Test coverage, not test count. The baseline count is a floor that a slice never lowers. The lead lowers it only
    for deletions it names, each with where the behaviour is proved now. One table test beats many near-identical rows.
- **Sessions:** one agent leads an item. It holds the plan, the slices, the live runs and the owner's channel; there
  are no separate coordinator, lead and watcher sessions.
  - One go-ahead from the owner for an item lets its lead run every slice, the review, the gates and the merge.
  - The lead asks the owner only what these rules reserve (a scope cut, a rule change here, a new test character, an
    install, a push, stopping a live run), in batches, with the recommendation first.
  - For M6, the lead owns integration, final checks and test readiness. Give independent tasks to short-lived
    subagents with a focused brief and a separate worktree for edits. Prefer GPT-6 Luna on low for log searches
    and GPT-6.2 Sol on low or medium for focused fixes when available. Keep complex debugging with the lead.
  - Separate topics may run in their own sessions, each in its own worktree.
- **Roadmap:** at every slice or phase transition, a compact done / now / next roadmap.

### Quality

- **Fidelity.** Reproduce retail's art and behaviour, but not its glitches. Each glitch fix is the documented default,
  and a flag restores retail (`docs/milestones/m1-explore-dereth.md`, "Fidelity rules").
- **Loud stubs.** An unknown is a named, logged TODO that fails visibly, never a silent guess.
- **Placeholders.** Say when something on screen is a placeholder.
- **Visible results.** The owner judges progress by what is on screen, so get real visuals in early.
- **Inspect every frame** before accepting it: name what the player holds and every creature shown. A frame that
  contradicts its log line is a fix, not a note.
- **One rule for every path, never a special case** (the owner, 2026-12-10). A fix to how she fights, walks or counts
  lands in the one place every caller shares: the ladder's hunt, a quest's or a daily's step, an order, a trip, the villa,
  Dora's runs. No branch on which caller asked (`if (daily)`, `if (villa)`); a second copy of a rule is folded into the
  one. Its tests prove it through at least two callers.
- **Check, act, check.** Every automated action reads the state for what it needs, acts, then reads the state for the
  result. "Confirmed" or "no error" is not proof. A missing precondition is fixed first or fails at once by name; a
  failure gets one named recovery, then a safe stop.
- **Log everything in long runs.** The log file gets every server chat line, the vitals on a timer, every picker
  decision with its scores, every cast and its outcome. The console stays light.

## Writing

### Comments

A comment says what the code cannot: where a number or rule comes from, why the code does something unexpected, a quirk
of the server or retail, a unit, an open TODO. History and plans live in git and the docs, not in the code.

- **Keep:** the source of a game number or rule (the ACE function, the 11.6096 address, the SELECT, the log line); the
  measured reason for a constant; a server, wire or retail quirk; a unit; a named `TODO(...)`.
- **Leave out:** milestone, item, slice, run or branch tags; dates and who asked; what the code used to do; anything
  git or a doc already records. A decision number appears only where it is the source of a value, once, at that value.
- **No echo.** No doc comment that only repeats the name or type (`<param name="guid">The guid.</param>`). A member
  whose name and type say it all gets none. A member's `<param>` tags go together: the build fails when some
  parameters are documented and others are not (CS1573). Drop them all when all are echoes; otherwise keep them all,
  each as short as it can be.
- **Short class notes.** A type's summary says what it is for in a few lines and points to its doc section. The
  walk-through of the design lives in the doc.
- **Plain sentences.** One idea a sentence; no brackets inside brackets; point to one place, not a chain of them.
- **Same commit.** A change that makes a comment wrong fixes or deletes it in the same commit.
- **Old code** is cleaned when a file is next touched, not in a sweep: a sweep collides with every open branch.

### Notes and docs

- **One home for each fact.** A rule or a number is written in one file, and the others link to it.
- **Docs describe the code as it is.** A change edits the section that owns the topic. `docs/session.md` gets a new
  section only for a new topic, with the next number clear of every open branch, and a line in its topic map.
- **The story of a fix goes to the record,** not the reference: the run, the times, the findings and the test lists
  belong in the commit message, or in `docs/session-log.md` under the section's number.
- **A decision that replaces another marks it** (`Superseded by D136.`) in the same commit. A decision number from
  another milestone carries its milestone: `M5 D88`.
- **Status has two homes:** [docs/milestones/m6-finalization.md](docs/milestones/m6-finalization.md) for everything
  open in M6 and what was left for later (M6 D150; a new open item becomes a row there and nowhere else), and
  `cache/m6/now.md` for what is running on this machine. That note is rewritten in place, not appended to. No status goes in this file or in code.
- **No hand-off files in `docs/`.** A slice hands back through its report and its commit message.
- **A new owner ruling** on how characters play goes into `docs/autopilot-rules.md` in the change that builds it. A
  new rule for agents goes here.

### Player-facing text

What the autopilot HUD shows is written for a player, not a developer ([docs/session.md](docs/session.md) section 212).

- **No jargon on screen.** No internal names ("rung", "station", "keeper", "cycle", "verdict"), option or argument
  keys, hex ids, decision or milestone numbers, or TODOs. `AutopilotPlain.Jargon` is the check, and the HUD tests run
  it over every sentence.
- **The why comes first.** Each move says why she made it, with the place, the supply or the count by name: "Left
  Crater Caves: low on Prismatic Tapers (n left)."
- **Every new move has its sentence** in `AutopilotPlain`, in the change that adds the move. A move with none shows
  "Not explained yet." and logs `TODO(hud-plain-why)`, and that is a defect to fix, not a resting place.
- **The numbers on screen** are read from the live state, never typed in.

## Build and test

```powershell
# PowerShell 7, from the repository root; the first line is only needed for a per-user .NET SDK that is not on PATH
$env:DOTNET_ROOT = "$env:LOCALAPPDATA\Microsoft\dotnet"; $env:PATH = "$env:DOTNET_ROOT;$env:PATH"
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'; $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'; $env:DOTNET_NOLOGO = '1'
dotnet build Lifestone.slnx --disable-build-servers
dotnet test Lifestone.slnx --disable-build-servers --filter "Category!=Loopback&Tier!=Soak&Tier!=Exhaustive&Tier!=Timing&Tier!=Tool&Status!=KnownFailure"
pwsh -File tools\slice-check.ps1   # a slice's one check command
pwsh -File tools\smoke.ps1
```

```bash
# Git Bash
export DOTNET_ROOT="$(cygpath -u "$LOCALAPPDATA")/Microsoft/dotnet"; export PATH="$DOTNET_ROOT:$PATH"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=false DOTNET_GENERATE_ASPNET_CERTIFICATE=false
```

The build treats warnings as errors. Tests that need the dats skip when the dats are missing.
[docs/development.md](docs/development.md) owns the rest: the test tiers and their filters, the slice check, the live
gate, the accounts and the smoke suite.

## Layout

- **`src/Lifestone.Data`:** dat decoding and retail algorithms, with no engine.
- **`src/Lifestone.Client`:** engine-agnostic client logic.
- **`src/Lifestone.Game`:** the Godot project, which is presentation only. The AC → Godot conversion happens only in
  `scripts/Core/AcToGodot.cs`.
- **Options.** Every command-line option is registered in `src/Lifestone.Client/Options/OptionCatalog.cs`.
- **`src/Lifestone.Mcp/Web/`:** the owner's gear page, served by the MCP server on 127.0.0.1 (`tools/gear-page.ps1`,
  [docs/gear-page.md](docs/gear-page.md)).
- **`server/`:** the localhost ACE and MariaDB backend (`server/README.md`).
- **`tools/`:** the Godot launcher, the smoke suite and helpers; `tools/fight-sim.ps1`, ACE's own combat code run
  offline ("Numbers come from the corpus"); `tools/dungeon-fit.ps1`, which dungeons a character can run.
- **`docs/`:** design docs, milestones and research. `docs/session.md` is the reference for the session and
  automation layers, and `docs/session-log.md` its record.
