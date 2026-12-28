# The gear page

When Qwinnie starts or resumes, `tools/climb.ps1` publishes her sheets on the named desk
or the read-only `qwinnie` desk by default. It keeps career records in the main checkout's
`cache/avatar/stats/<character-guid>`. A restart continues that character's record. A reset
creates a separate record. New worktrees link the local desk to a fresh folder in the main
checkout so a page already running can discover it. Existing desks retain their files.

For an earlier run split across checkouts, the completed record's `summary.json` and
`samples.ndjson` can sit in a `previous` subfolder of the current character's stats folder.
The page combines them for display when the character, level and XP match at the handoff
and the time periods do not overlap. Neither set of files is rewritten.

A web page that shows what she wears, what her armour does for her, what she carries and what she has put away, and lets the
owner change her armour, pin a piece and discard pieces from any of their own devices. It is served by the MCP server
(`src/Lifestone.Mcp`, [instructions.md](instructions.md) section 7) from its own process, through its own tools.

## What it shows

- **Pack summary** shows burden, current carrying capacity and free main-pack slots. **Heaviest gear** lists
  carried armour, clothing and jewellery in descending order of burden. The subtotal includes only pieces with
  a known weight. It excludes everything worn and other pack contents such as supplies.
- **Cantrips working on her,** below the summary: a row for each tier, Legendary down to Minor, naming each cantrip that works on
  her now with its bonus, the piece and the piece's slot. A tier with none says "None", and a click on a cantrip inspects
  its piece. Under the rows: the cantrips on her that do not work, each with its piece and what it needs; the requirements
  that would open a better Major or higher one she holds, nearest first ("at 204: Major Life Magic Aptitude"); and how many
  pieces have not been looked at closely. Whether a worn one works is the armour sheet's `cantrips_in_effect`; a game build
  without that list is asked for its `buffs` sheet instead. The server sorts them (`Web/GearCantrips.cs`); what each
  cantrip raises and by how much is ACE's spell table (`AceCantripStatMods`).
- **The marks.** They are drawn by the page as inline SVG, and each is told apart by its shape as well as its colour:
  - a cantrip's tier is a gem with more corners at each tier: Minor a green triangle, Major a blue diamond, Epic a purple
    pentagon, Legendary a gold star. A piece with several cantrips shows its highest, and the gem's tooltip names them;
  - a lit flame: its spells work on her (a carried piece: would work if she wore it). A grey, struck-through flame: they do
    not, with the reason in plain words in the tooltip ("it needs Arcane Lore 250 and she has 180", "it is out of mana").
    A piece with no spells shows no flame;
  - a question mark: the piece is not inspected yet, so its spells are not known.

  The marks sit as corner badges on the doll's slots (top right), on the "Armour pieces" buttons, on the simple doll's
  slots and in the inspection window's title. A legend under the doll says what each means. A piece's cantrips come from the
  server's sorting; its flame from the `armour` sheet's `activates`, or from a worn cantrip that is off.
- **The doll view:** her doll beside the inspection window (below, "The doll").
- **The simple doll,** while the game gives no `doll` sheet. The game's slots (`GamePaperDoll.SlotTable`): the jewellery, the weapon, shield and ammunition, the
  shirt and pants, the trinket, the cloak, the three sigils and the nine armour slots. A slot shows the last worn piece
  whose place covers one of the slot's bits, as the game's own doll does, with the piece's icon. The wrists and rings sit left
  or right by the table's side; the other slots' places are the page's own, not retail's pixels. The figure behind them is
  a plain outline labelled "placeholder figure". Once the `doll` sheet is read, the doll view replaces it.
- **Her pieces by slot:** every piece she wears, carries or has put away (her villa chests' pieces and the pieces Koji
  holds for her, with `--mcp-bot-dir`), under the slot it goes in: head, chest, abdomen, upper and lower arms, gloves, upper
  and lower legs, shoes, necklace, bracelets, rings, trinket, cloak, shirt, pants, weapon, shield, ammunition, aetheria.
  - A slot's heading names what she wears there. Buttons above the list jump to a slot, and a slot folds shut.
  - A piece over several parts is listed once, under the first of chest, head, gloves, shoes, upper legs, abdomen, lower
    legs, upper arms and lower arms that it covers, and its row says what it covers.
  - The slot comes from the row's `slot`, else from the parts it covers. A piece with neither is under "Slot not known
    yet": the page guesses nothing from a name.
  - **Browse pieces** jumps to the list. Filter by location or cantrip tier. Villa and Koji have separate
    filters as well as **Put away** for both. Villa shows buttons and counts for chests with listed items.
    Search by item, slot, spell, ID, quest or chest (for example,
    `chest 2`). The page marks earlier villa readings. Worn and carried items take precedence over storage
    records for the same ID. **Heaviest first** sorts across slots, with missing weights last.
    **Clear filters** shows the whole list again and keeps the ticks. Within a slot it puts what she wears first, then
    the best cantrips.
  - A row shows each of the piece's cantrips with its state (**Working**, **Ready to wear**, **Needs Arcane Lore 231 (13
    short)**, **Spare** when she already has one at least as good on), its other spells, why its magic is off or she cannot
    wear it, and for a better cantrip what wearing it would replace and lose.
  - **More** adds the armour level, protections, share of each part, what it gives her and, for a piece she is not wearing,
    what wearing it would take off and change. A villa piece's facts come from her game's own look at it (the `house`
    sheet's `piece`); Koji's as "Koji's pieces" says below.
- **Her armour on each part of the body,** folded away: with her spells, per damage type, the weaker places tinted. A cell's
  tooltip gives it without spells.
- **Tickboxes** on each carried and put-away piece, **Tick all** for those shown, and **Discard all ticked**.
  The ticks stay across reads and filters. The page says how many ticked pieces are outside the filters.
  **Clear selection** unticks every piece, including hidden ones. A piece she puts on or no longer has loses its tick.
- **The orders sent from the page**, each followed until the game answers.
- **The Stats tab** shows her vitals, XP to next level, unassigned XP, pyreals and load from the latest
  status. The run line counts gains, kills, deaths and trips for this run alone. The career section below
  covers her whole life as this character, from the `career` tool: kills in all and by creature, biggest
  first; deaths and by whom; her biggest hit, saying whether it is her own damage or a one-hit kill; her 10 biggest as a bar
  chart, each bar labelled ("Ilservian's Flame on Tusker Guard, critical", or "One-hit kill: Armored Tusker, 312 health,
  140 times": a kill of a creature that took no damage from her before it died, whose hit is its health before the blow, since the game reports
  no damage for a killing blow), and the one-hit kills whose health is not known, counted apart. Kills whose message the game could not read are one
  row, "Kills whose message could not be read", never their raw text; a spell the game knows only by number reads
  "Spell <id> (name not known)"; spells
  cast, fizzled and the fizzle rate; experience gained, experience an hour in the world, and her best hour with its times;
  and two graphs, experience an hour over time and her level over time. The graphs are inline SVG drawn by the page's own
  script. Tap or point at a graph to read the nearest sample and its local time. With the graph focused, the arrow
  keys step through samples and Home and End jump to the first and last. A field the game did not record shows "not recorded";
  with no record at all the tab says that it starts when she next plays on this build. A refusal's own words go to the
  browser's console only; the tab shows a plain sentence.

- **The live view,** at the top of the Stats tab: a bar that starts paused; Play opens her game window as it is now, full
  resolution H.264, with a Full screen button ("The live view", below).

Long creature, killer and spell lists have their own search fields. Refreshing the career preserves those
filters and the selected point on each chart. The final point follows the newest sample.

The header shows when the page last checked the selected tab. It reads gear every 5 s and career data every 30 s
while Stats is open. The career summary also shows when the game last saved the record.

The table, the pieces' effects and the carried pieces come from the `armour` sheet. While a game build has no such sheet,
the `sheet` tool refuses it (`unknown-section`), and the page says the sheet is not built yet. It then lists the worn
pieces from the `equipped` sheet, by name only. The `skills` sheet, for how she holds a boosted skill, is read at most
once a minute.

A sheet is read whole. The `sheet` tool cuts one over 60,000 characters into pages for a model's context, and with some
76 pieces examined the armour sheet is over that; the page takes the same call uncut (`ToolSpec.Whole`).

## What it remembers

The game keeps only its 256 newest appraisals (`AppraisalCache.Capacity`), worn pieces excepted, so a carried piece goes
back to unread while she loots. The page keeps what it saw (`GearSeen`) and fills such a row from the last look:

- its spells, its own armour level and protections, and whether she can wear it, marked "as seen at" with the time;
- a requirement seen unmet, judged against her skill now. Once met it says no more, since the sheet names only the first
  unmet one;
- what wearing it would change, only while she wears what she wore then.

So that it sees a piece while the game still knows it, the server reads the armour sheet once a minute even with no
browser open (`GearApi.LookEvery`). The memory is the server's own: after a restart, a piece shows as not looked at until
the game next appraises it, as it does on each town visit.

## Koji's pieces

A piece in Koji's bank says what a carried piece says. Her game holds none of them, so the facts come in two layers.

- **His record,** the piece's row in his `inventory.json`: what the server described the object with (`item_type`,
  `valid_locations`, `priority`, `icon`) and the `stats` of his own appraisal (`BotItemStats`). From it come the slot, the
  parts covered, the icon, the armour level, the protections, the spells and `lore_needed`, the Arcane Lore the spells need
  (ACE's `ItemDifficulty`, property 109). The armour level here is the piece's base, with none of her spells on it. A row
  without the server's description shows no icon and no slot.
- **Her game's judgement,** while it runs: whether she can wear it, whether its spells would work, what wearing it would
  change, and its armour with her spells. `sheet section=away` sends her game his record of each piece held for her, and
  the game judges it with the code that judges a carried one (`SteerPicture.WriteAwaySheet`). The pieces go in as many
  orders as the desk's size limit needs (`McpTools.AwayBatches`). The page asks at most once a minute, or at once when his
  pieces or her worn gear change (`GearApi.AwayKept`). While her game cannot be asked, the last judgement made against what
  she wears now stands.

With no judgement, `GearKoji` compares `lore_needed` with her skill, once a minute like the skills sheet, and sets
`activates` as the sheet does: short of it, `activation: Arcane Lore 239 < 269`; met, nothing. Other wield requirements
are not read then, and **More** says that her game has not judged what wearing it would do.

**Its window.** The `sheet` tool's `examine` section rebuilds the appraisal from his tables (`BotItemStats.Read`) and draws
the lines with the game's own item-window code, `GameExaminePanel.ItemLines`, so they read as in the game: value, burden,
armour level, protections, spells. It answers `held_by: "koji"`, sends no order and needs no `appraise`. A piece he has not
appraised is refused `not-appraised`. His file has no window layout, so the page takes it from a worn piece's sheet, once,
under the piece's own title.

## The doll

The game's own inventory panel, drawn from the `doll` sheet (`GET /api/doll`), beside a copy of the game's inspection
window for the piece clicked.

- **The panel** is placed at retail's layout: the panel's size and background, the figure's rectangle, and each slot's
  rectangle and background, all read by the game from the dat layout. The page scales the whole panel to fit its column,
  keeping its proportions. A background is drawn at its own size and repeated if the rectangle is larger. When the sheet
  gives `backgrounds: [{image, x, y, w, h}]` (`id` is read too) for the panel or the window, the page draws the list in order, as layers clipped to the box;
  otherwise it draws the single `background`.
- **The figure** is `/doll.png`, the latest picture the game drew of her in combat stance (`doll_render`), placed in the
  figure's rectangle. With none yet, the rectangle says "No picture of her yet."
- **A slot** shows its background and, when it shows a piece, the piece's icon. A click on a piece selects it. A slot
  marked `shown: false` is not drawn: the game's figure view hides the nine armour slots, which sit over the figure.
  Their pieces are listed under the panel as "Armour pieces", each with its icon and name, and a click inspects one. A
  slot with no `shown` field counts as shown.
- **The inspection window** reads `GET /api/examine?guid=` for the piece selected: the window's size and background from
  the dat layout, its title, the piece's icon, and the lines the game's own examine window writes, each in its colour.
  The places of the title, the icon and the lines inside the window, and the colour of a line the game gives none, are
  the page's own. A piece not appraised yet shows a plain sentence and an **Inspect it** button, which sends
  `POST /api/examine` with `appraise:true`.
- **A new picture.** When the doll sheet's `gear` differs from the picture's (the last `doll_render` report this server
  saw, kept in memory; a render that ends after its call answered is read from the run's outbox at the next doll read,
  and a server that has seen none reads the run's newest drawn picture from the outbox's last 50 reports), the page sends `POST /api/doll-render`, at most once a minute. The server also refuses a second
  one within a minute, whichever tab asks (`too-soon`).

The doll sheet is read at most every 15 s. A refusal's own words go to the browser's console; the page shows a plain
sentence.

## Refreshing autopilot from Gear

The **Autopilot** panel shows the selected character's settings file and active revision. **Check changes**
previews the saved INI, generated grounds and paths together. **Reload** reads them again and queues
the validated changes. The panel distinguishes a queued revision from the one in use. A revision with
ground or path changes waits for a safe decision at home. See [the in-game commands](commands.md#editing-autopilot-settings-during-play)
for proof requirements and changes that need a restart.

The controls appear on supported games with orders enabled. The page submits only the displayed
character and game session. A switched character or restarted game refuses a stale request. The owner
page uses the desk's existing settings order, with a dry run for the preview. Neither button writes a file
or sends chat. The page cannot supply a path, and the new action is absent from the model's tool list.

## The orders

The offline view is read-only. With Qwinnie's orders switched off the page hides the controls that require them.
Koji's drop command goes to his own desk. Confirmation for a batch includes the count outside the current filters.
A character change resets the page, including selections and pending dialogs.

The page's panel reads (a `sheet` of armour, equipped or house) are orders too, each with a report in the run's outbox. The desk deletes an ended report an hour after it is written, and never the newest 100 (the doll read above takes the newest 50), so the folder does not grow with the page's polling (steer contract, section 2).

Each order is sent in the owner's role, with the fixed `why` text `the owner's gear page`:

- **Wear:** an `equip` item, optionally pinned.
- **Pin:** for good, until a level, or for some real hours.
- **Unpin.**
- **Discard.** The confirm names where the piece goes:
  - a carried piece: she drops it at her next safe moment;
  - a villa piece: on her next town trip;
  - one Koji holds: Koji drops it at once.

  **Discard all ticked** asks once, with how many pieces go each of those three ways, then sends the ticked pieces in
  orders of at most 26 (`storage_order`'s limit, `McpTools.StorageOrderMax`) and clears the ticks.

While another MCP server holds the run folder's writer lock, every order answers `not-writer` and the page says it can
only look.

## Salvage, tinkering and Wren

The Gear and Stats tabs have a collapsible **Salvage** section. It starts closed on both tabs.
The **Tinkering** tab shows Wren's activity, skills, the items she holds, success rates and the history
of attempts during this climb.
The separate read-only [Wren tab](wren.md#gear-page) shows her own skills, equipment and searchable packs.
These views read the same workshop report from the selected game. The counts are for this session and follow the
latest outcome for each item. A pickup can correct a miss. A salvage counts only after a bag gain is confirmed.
The progress bars compare full bags against each material's goal. Units in partial bags are shown separately.

On a solo run, stored bags include Koji and known villa chests. On a paired run, the other column shows
Wren's full bags, counting each bag once across the two inventories. Her report includes level, leadership,
tinkering skills, job and the casters and work armor she holds. The game accepts only the current run's
verified patron and drops reports over 15 seconds old. Missing values display as a dash. Offline readings
are labeled. Games predating the report show physical bag counts from inventory and storage only.

## Endpoints

| Request | Tool calls |
|---|---|
| `GET /` | The page, with this process's token |
| `POST /api/autopilot/check` | Owner page preview with `{guid, boot}` through the settings order |
| `POST /api/autopilot/reload` | Owner page reload with `{guid, boot}` through the settings order |
| `GET /api/state` | `sheet section=armour`, `sheet section=equipped`, `sheet section=skills` (at most once a minute), `sheet section=buffs` (only when the armour sheet lists no `cantrips_in_effect`), `sheet section=away` (only with pieces in Koji's bank, at most once a minute), `status` (character, `queue.policy` pins and discards, `workshop`, offline), `sheet section=inventory` (only for older games without `workshop`), `storage where=all` (every page), the doll's slot table, and `cantrips` (the sorted table) |
| `POST /api/wear` `{guid, pin?:{}\|{level}\|{hours}}` | `instruct items=[{do:equip, guid, pin:yes?, until_level?\|until_hours?}]` |
| `POST /api/pin` `{guid, level?\|hours?}` | `policy set=pin value=<guid> until_level?\|until_hours?` |
| `POST /api/unpin` `{guid}` | `policy set=unpin value=<guid>` |
| `POST /api/discard` `{guids:[...]}` | `storage_order op=discard items=[...]` |
| `GET /api/stats` | `career`: its answer as it stands, or `{missing}` with its refusal |
| `GET /api/wait?id=` | `wait ids=[id] until=final timeout_s=10` |
| `GET /icon/<id>?u=&o=&t=&e=` | An item's icon as PNG (below) |
| `GET /api/doll` | `sheet section=doll`, as `{sheet, picture}`: the sheet or `{missing}`, and the last picture's report (file, stance, width, height, utc, gear) or null |
| `GET /api/examine?guid=` | `sheet section=examine guid=<guid>`: `{ok:true, answer}` or `{ok:false, refused}`; for a piece in Koji's bank, his own look at it (below, "Koji's pieces"), in a window layout borrowed from a worn piece |
| `POST /api/examine` `{guid, appraise:true}` | `sheet section=examine guid=<guid> appraise=true` |
| `POST /api/doll-render` `{}\|{stance}` | `doll_render`, at most once a minute (`too-soon`) |
| `GET /api/live` | `{ok, available, max_viewers}`: whether the server has a live view (no tool call) |
| `GET /live.mp4` | Her game window as fragmented H.264 until the client leaves (below, "The live view"); the page's token in `X-Gear-Token`, the codec in `X-Video-Codec` |
| `GET /doll.png` | The run folder's `shots/doll-combat.png` as written, or 404 with a plain sentence when there is none |
| `GET /ui/<0x06xxxxxx>.png` | A UI picture by its id as PNG (below); a malformed id is 400, an id the dats lack 404 |

A POST answers `{ok:true, answer}` with the tool's answer, or `{ok:false, refused}` with its refusal. A body the page cannot
read is refused `bad-request` (400) before any tool is called. Every call goes into the run's call log, marked
`"via":"gear-page"`. An order (wear, pin, unpin, discard, a picture) and the wait that follows it are logged with their
answers; a read is logged without its answer, unless it was refused. The tools are the stdio protocol's own, so roles,
checks, budgets and the redactor are the same; only the sheets come uncut.

## The live view

The top of the Stats tab holds her game window, live, at the window's own size (1920 by 1080 as she runs now), H.264, no
sound (her client's audio is a dummy driver). It starts paused: only a bar shows until someone presses Play, and her view
is captured only while someone is playing it.

- **Capture.** `tools/live-view.ps1` finds her window with `tools/WindowCapture.psm1`, as every recording does
  (`docs/hero-video.md` section 9), has ffmpeg read the window itself (Windows Graphics Capture, so a window on top or off
  the screen does not matter), encode it with the GPU's `h264_nvenc` at 30 frames a second in constant-quality mode (`-Quality 32`, capped at
  8,000 kbit/s, so a quiet scene costs less than a busy one), and write fragmented MP4 to a loopback port. A keyframe
  starts each fragment, every 2 s (`-KeyframeSeconds`). `-Quality 0` holds the cap as a constant bit rate instead. The
  script runs at BelowNormal priority and refuses by name when ffmpeg, the encoder or her window is missing.
- **Server.** `Web/ScriptLiveSource.cs` listens on that port (127.0.0.1, an ephemeral one) and runs the script with
  `pwsh`. `Web/GearLive.cs` shares one capture among everyone watching: the first viewer starts it, it ends 5 s after the
  last one leaves, at most 4 watch at once, and a viewer 6 fragments (12 s) behind is dropped, so a slow client never holds the
  others. `Web/Mp4FragmentReader.cs` cuts the stream into the init segment and the fragments, and takes the codec string
  from the init segment's `avcC` box. A viewer gets the init segment, then each fragment from the next one on.
- **The route.** `GET /live.mp4` answers `200` with no `Content-Length`; the body ends when the connection does
  (`PageStream`). A stream has no time limit and takes one of the 16 connections; the server notices a client that left
  and releases its viewer. Like a POST, it needs the page's token, so a page of another site cannot start a capture. The
  page's policy gains `media-src blob:`, which the browser's Media Source needs, and nothing else.
- **The page** plays it through the browser's own Media Source (`MediaSource`, or `ManagedMediaSource` where that is all
  there is), with no library. A fragment is 2 s and reaches the page only when it is complete, so a picture is shown at least 2 s after it
  was taken, and 0.4 s more because the player holds the first picture that long, so a fragment that is a little late does
  not stall it. It jumps to 3 s behind the newest picture when it falls more than 7 s behind. It plays only after **Play**, while the Stats tab is shown and
  the page is visible, and tries again 3 s after the picture stops. Leaving the Stats tab pauses
  it again, so coming back never starts a stream by itself. **Pause** stops it; **Full screen** (or a
  double click) takes the player full screen, or the video alone on a phone whose browser allows nothing more.
- **Starting it.** `tools\gear-page.ps1` turns it on (`-NoLive` leaves it off, `-LiveMatch` names her window, by default
  `account=qwinnie`): it passes `--mcp-live-script=<tools\live-view.ps1>` and `--mcp-live-match=<text>`. The two go
  together (`live-needs-both`) and need `--mcp-web` (`live-needs-port`). Without them `GET /api/live` says
  `available:false` and the page shows no panel.
- **Measured** (her window at 1920 by 1080, 32 logical cores):
  - *The encoder.* `h264_nvenc` used 20 to 30% of one core whatever the settings and the viewers (2026-12-09);
    `libx264` at `veryfast` used 105% of one core for 8.2 Mbit/s. The page server used about 1% of one core.
  - *The setting.* One 20 s clip of her in a cave, recorded near-lossless and re-encoded each way, scored by ffmpeg's
    VMAF against the clip (100 is identical): constant 8,000 kbit/s with a keyframe every 0.5 s (the first setting) 7.9
    Mbit/s, VMAF 95.0; quality 32 with a keyframe every 0.5 s 5.1 Mbit/s, 90.1; quality 32 with a keyframe every 2 s (the
    setting now) 3.7 Mbit/s, 90.8; constant 3,000 kbit/s 3.0 Mbit/s, 78.3, and visibly blurrier. Live, the new setting sent
    4.05 Mbit/s to one viewer, 1.8 GB an hour (2026-12-10). A busy scene rises toward the cap.
  - *The player.* 42 s on a throwaway page: no stalls and no jumps, 0.4 to 2.4 s of video buffered ahead of the playhead.
  - *Not measured:* what the capture costs her game's own frame time, and the delay end to end.

## Icons and UI pictures

An icon is the game's picture: `UiItemIcons.Compose` over the dats (`DatUiImageSource`, no engine), encoded by the page's
own PNG encoder (`Web/PngWriter.cs`, on the runtime's `ZLibStream`). Pictures are kept in memory and in
`cache/gear-page/icons/`, which is gitignored: they are derived from the dats and never committed. With no dats, every icon
is a plain grey placeholder, and the server says so once on stderr.

A UI picture (`/ui/<id>.png`: the panel, slot and window backgrounds) is one RenderSurface read through the same
`DatUiImageSource` and encoded the same way. An X8R8G8B8, R8G8B8 or JPEG picture is written opaque, as the game blits it.
The id is `0x06` and six more hex digits. Pictures are kept in memory and in `cache/gear-page/ui/`. With no dats it is the
same grey placeholder; an id the dats lack is 404. The picture of her (`/doll.png`) is never kept by the page: it is read
from the run folder at each request, and served only when it is a PNG file of at most 4 MB. A cache that cannot be
written is said once on stderr, and the pictures are still served from memory.

## Starting it

Open a second [launcher](../README.md#your-first-visit) and choose **5**. This uses the launcher's SDK
and publishes the current dashboard. Visit [127.0.0.1:8787](http://127.0.0.1:8787/) in a browser.
Ctrl+C in that terminal stops the page. Live window capture requires Windows.
For manual startup with an installed SDK, use PowerShell 7.

```powershell
pwsh -File tools\gear-page.ps1            # publish, then serve the discovered run on http://127.0.0.1:8787/
pwsh -File tools\gear-page.ps1 -Port 8790 -RunDir cache\avatar\<run> -BotDir server\runtime\buffbot\desk
```

The script publishes the server (`tools\mcp-publish.ps1`), then runs it in its window at BelowNormal priority until Ctrl+C:

```
--mcp-web-only --mcp-role=owner --mcp-web=<port> --mcp-runs-root=cache/avatar --mcp-web-run-root=<discovered root>
```

The launcher searches the current checkout and the Git worktrees registered when it starts. In each, it looks for
run folders directly under `cache/avatar`. The page prefers Qwinnie's newest live run when several characters are
running. Without a live Qwinnie, it uses the newest status file across those folders. A heartbeat up to 30 seconds
old counts as live. A run started later in a known worktree appears on the next scan. Use `-RunDir` to pin the page
to a particular run. `-LiveMatch` selects the window for the optional video and has no effect on gear discovery.

A model's own server can serve the page too, beside stdio: add `--mcp-web=<port>` to an owner-role server. The page and
the model then share one process and one writer lock.

The options:

- `--mcp-web=<port>` needs `--mcp-role=owner`, and a server of another role refuses to start (`web-needs-owner`).
- `--mcp-web-only` needs `--mcp-web` (`web-only-needs-port`).
- `--mcp-live-script=<file>` and `--mcp-live-match=<text>` turn the live view on (above, "The live view").

## Reaching it from the tailnet

The server listens on 127.0.0.1 only. To reach it from their own devices, the owner runs this once, themselves:

```
tailscale serve --bg <port>
```

That answers on port 443. Where 443 already serves something else, give the page its own HTTPS port, the same number as
its own (`tailscale serve --bg --https=8787 8787`), and put it in the settings as `tailnet_port`, below.

`tailscale serve` answers on the machine's tailnet name over HTTPS, to tailnet users only. It forwards to the local port
and adds the `Tailscale-User-Login` header. Nothing in the repository runs it or changes any Tailscale, firewall or
system setting; `tools\gear-page.ps1` only prints the line. Binding the tailnet address directly would need a firewall
rule, which is an admin change.

## Settings

The page reads the gitignored `server/runtime/gear-page.json` in the checkout it runs from.
When launching from a separate checkout, set `LIFESTONE_SERVER_RUNTIME` to the absolute path
of the backend's runtime directory. This selects that directory's `gear-page.json` for access
control. A missing file keeps the page local. An invalid file prevents startup.

```json
{"tailnet_host": "<machine>.<tailnet>.ts.net", "allowed_login": "<the owner's tailnet login>", "tailnet_port": 8787}
```

`tailnet_port` is optional, and needs `tailnet_host`: the HTTPS port `tailscale serve` answers on when it is not 443
(`tailscale serve --bg --https=<port> <port>`), so a machine whose 443 serves something else can still serve the page.

- **No file:** the page is local only, and a request carrying `Tailscale-User-Login` is refused.
- **A file with one of the two names but not the other, another key, a value of the wrong kind, or a port outside 1 to 65535:**
  the page does not start (`bad-gear-config`).
- **Privacy:** the login is never logged, printed or written back.

## Security

Every request is checked (`Web/PageGuard.cs`):

- **Host.** The Host header is `127.0.0.1:<port>`, `localhost:<port>`, or the settings' `tailnet_host`, with or without
  `:443` and with `tailnet_port` when the settings name one. Anything else is refused, which stops DNS rebinding.
- **Login.** A request carrying `Tailscale-User-Login`, naming the tailnet host, or carrying a forwarding header (`X-Forwarded-For`, `X-Forwarded-Host`, `X-Forwarded-Proto`, `Forwarded` or `Via`, so a proxy that rewrites the Host to 127.0.0.1 is still seen) must carry exactly the allowed login
  (case-blind). The comparison takes the same time whatever the login.
- **Token.** Every POST, and `GET /live.mp4`, carries `X-Gear-Token`: a random token made at each start and written into the page served. A page
  on another site cannot read it, so it cannot post an order. A refusal never quotes the token or the login.

The page's own headers:

- a Content-Security-Policy of `default-src 'none'`, with only its own nonce'd script, inline styles, and images and
  fetches from itself, and media from `blob:` (the live view's player);
- `X-Frame-Options: DENY`, `Cache-Control: no-store`, `nosniff`, `no-referrer`.

The page fetches nothing from anywhere else.

## The server

`Web/GearWeb.cs` is a `TcpListener` on `IPAddress.Loopback`, never http.sys. It serves one request a connection
(`Connection: close`), GET and POST only, with a body only by `Content-Length` (`Web/PageRequest.cs`).

| Limit | Value |
|---|---|
| Request head | 8 KB |
| Headers | 64 |
| Body | 16 KB |
| Time to send a request | 10 s |
| Time for an answer | 45 s |
| Connections at once | 16 (beyond that, a new one is closed) |

A `PageStream` answer (the live view) is the one exception to the 45 s: it runs until the client leaves, each write bounded by 10 s.

A bad request, a slow client or an answer that throws ends only its own connection.

`ArchitectureTests` allows sockets only in `src/Lifestone.Net` and `src/Lifestone.Mcp/Web`. `LoopbackOnlyTests` scans the
MCP assembly too, for any wildcard address.
