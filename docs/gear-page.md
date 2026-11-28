# The gear page

A web page that shows what she wears, what her armour does for her, what she carries and what she has put away, and lets the
owner change her armour, pin a piece and discard pieces from any of their own devices. It is served by the MCP server
(`src/Lifestone.Mcp`, [instructions.md](instructions.md) section 7) from its own process, through its own tools.

## What it shows

- **The doll view,** at the top: her doll beside the inspection window (below, "The doll").
- **The simple doll,** while the game gives no `doll` sheet. The game's slots (`GamePaperDoll.SlotTable`): the jewellery, the weapon, shield and ammunition, the
  shirt and pants, the trinket, the cloak, the three sigils and the nine armour slots. A slot shows the last worn piece
  whose place covers one of the slot's bits, as the game's own doll does, with the piece's icon. The wrists and rings sit left
  or right by the table's side; the other slots' places are the page's own, not retail's pixels. The figure behind them is
  a plain outline labelled "placeholder figure". Once the `doll` sheet is read, the doll view replaces it.
- **Her armour on each part of the body**, per damage type: with her spells now, and bare.
- **The worn pieces:** armour level (base, and now), protections, spells, each part's share and what the piece does to her
  stats.
- **What she carries** (armour, clothing, jewellery): the same facts, whether she can wear it, and what wearing it would
  change and take off.
- **What she has put away:** her villa chests' pieces and the pieces Koji holds for her (with `--mcp-bot-dir`), each with
  its armour level, protections and spells when known: a villa piece's from her game's own look at it (the `house` sheet's
  `piece`, so a piece her game has not looked at closely this session says so), and Koji's from his own appraisal (his
  `inventory.json`). Koji's armour level is the piece's base, with none of her spells on it.
- **Tickboxes** on each carried and put-away piece, a "Tick all" for each of the two lists, and **Discard all ticked**.
  The ticks stay across the page's reads and drop a piece no longer listed.
- **The orders sent from the page**, each followed until the game answers.
- **The Stats tab:** her whole life as this character, from the `career` tool: kills in all and by creature, biggest
  first; deaths and by whom; her biggest hit, saying whether it is her own damage or a one-hit kill; her 10 biggest as a bar
  chart, each bar labelled ("Ilservian's Flame on Tusker Guard, critical", or "One-hit kill: Armored Tusker, 312 health,
  140 times": a kill of a creature that took no damage from her before it died, whose hit is its health before the blow, since the game reports
  no damage for a killing blow), and the one-hit kills whose health is not known, counted apart. Kills whose message the game could not read are one
  row, "Kills whose message could not be read", never their raw text; a spell the game knows only by number reads
  "Spell <id> (name not known)"; spells
  cast, fizzled and the fizzle rate; experience gained, experience an hour in the world, and her best hour with its times;
  and two graphs, experience an hour over time and her level over time. The graphs are inline SVG drawn by the page's own
  script, with labelled axes and times in the viewer's local time. A field the game did not record shows "not recorded";
  with no record at all the tab says that it starts when she next plays on this build. A refusal's own words go to the
  browser's console only; the tab shows a plain sentence.

It reads everything again every 5 s, the Stats tab at most every 30 s and only while it is open.

The table, the pieces' effects and the carried pieces come from the `armour` sheet. While a game build has no such sheet,
the `sheet` tool refuses it (`unknown-section`), and the page says the sheet is not built yet. It then lists the worn
pieces from the `equipped` sheet, by name only.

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

## The orders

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

## Endpoints

| Request | Tool calls |
|---|---|
| `GET /` | The page, with this process's token |
| `GET /api/state` | `sheet section=armour`, `sheet section=equipped`, `status` (character, `queue.policy` pins and discards, offline), `storage where=all` (every page), and the doll's slot table |
| `POST /api/wear` `{guid, pin?:{}\|{level}\|{hours}}` | `instruct items=[{do:equip, guid, pin:yes?, until_level?\|until_hours?}]` |
| `POST /api/pin` `{guid, level?\|hours?}` | `policy set=pin value=<guid> until_level?\|until_hours?` |
| `POST /api/unpin` `{guid}` | `policy set=unpin value=<guid>` |
| `POST /api/discard` `{guids:[...]}` | `storage_order op=discard items=[...]` |
| `GET /api/stats` | `career`: its answer as it stands, or `{missing}` with its refusal |
| `GET /api/wait?id=` | `wait ids=[id] until=final timeout_s=10` |
| `GET /icon/<id>?u=&o=&t=&e=` | An item's icon as PNG (below) |
| `GET /api/doll` | `sheet section=doll`, as `{sheet, picture}`: the sheet or `{missing}`, and the last picture's report (file, stance, width, height, utc, gear) or null |
| `GET /api/examine?guid=` | `sheet section=examine guid=<guid>`: `{ok:true, answer}` or `{ok:false, refused}` |
| `POST /api/examine` `{guid, appraise:true}` | `sheet section=examine guid=<guid> appraise=true` |
| `POST /api/doll-render` `{}\|{stance}` | `doll_render`, at most once a minute (`too-soon`) |
| `GET /doll.png` | The run folder's `shots/doll-combat.png` as written, or 404 with a plain sentence when there is none |
| `GET /ui/<0x06xxxxxx>.png` | A UI picture by its id as PNG (below); a malformed id is 400, an id the dats lack 404 |

A POST answers `{ok:true, answer}` with the tool's answer, or `{ok:false, refused}` with its refusal. A body the page cannot
read is refused `bad-request` (400) before any tool is called. Every call goes into the run's call log, marked
`"via":"gear-page"`. The tools are the stdio protocol's own, so roles, checks, budgets and the redactor are the same.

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

```powershell
pwsh -File tools\gear-page.ps1            # publish, then serve cache\avatar's newest run on http://127.0.0.1:8787/
pwsh -File tools\gear-page.ps1 -Port 8790 -RunDir cache\avatar\<run> -BotDir server\runtime\buffbot\desk
```

The script publishes the server (`tools\mcp-publish.ps1`), then runs it in its window at BelowNormal priority until Ctrl+C:

```
--mcp-web-only --mcp-role=owner --mcp-web=<port> --mcp-runs-root=cache/avatar
```

A model's own server can serve the page too, beside stdio: add `--mcp-web=<port>` to an owner-role server. The page and
the model then share one process and one writer lock.

The options:

- `--mcp-web=<port>` needs `--mcp-role=owner`, and a server of another role refuses to start (`web-needs-owner`).
- `--mcp-web-only` needs `--mcp-web` (`web-only-needs-port`).

## Reaching it from the tailnet

The server listens on 127.0.0.1 only. To reach it from their own devices, the owner runs this once, themselves:

```
tailscale serve --bg <port>
```

`tailscale serve` answers on the machine's tailnet name over HTTPS, to tailnet users only. It forwards to the local port
and adds the `Tailscale-User-Login` header. Nothing in the repository runs it or changes any Tailscale, firewall or
system setting; `tools\gear-page.ps1` only prints the line. Binding the tailnet address directly would need a firewall
rule, which is an admin change.

## Settings

`server/runtime/gear-page.json`, gitignored, in the checkout the server runs from:

```json
{"tailnet_host": "<machine>.<tailnet>.ts.net", "allowed_login": "<the owner's tailnet login>"}
```

- **No file:** the page is local only, and a request carrying `Tailscale-User-Login` is refused.
- **A file with one of the two keys, another key, or a non-string value:** the page does not start (`bad-gear-config`).
- **Privacy:** the login is never logged, printed or written back.

## Security

Every request is checked (`Web/PageGuard.cs`):

- **Host.** The Host header is `127.0.0.1:<port>`, `localhost:<port>`, or the settings' `tailnet_host`, with or without
  `:443`. Anything else is refused, which stops DNS rebinding.
- **Login.** A request carrying `Tailscale-User-Login`, naming the tailnet host, or carrying a forwarding header (`X-Forwarded-For`, `X-Forwarded-Host`, `X-Forwarded-Proto`, `Forwarded` or `Via`, so a proxy that rewrites the Host to 127.0.0.1 is still seen) must carry exactly the allowed login
  (case-blind). The comparison takes the same time whatever the login.
- **Token.** Every POST carries `X-Gear-Token`: a random token made at each start and written into the page served. A page
  on another site cannot read it, so it cannot post an order. A refusal never quotes the token or the login.

The page's own headers:

- a Content-Security-Policy of `default-src 'none'`, with only its own nonce'd script, inline styles, and images and
  fetches from itself;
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

A bad request, a slow client or an answer that throws ends only its own connection.

`ArchitectureTests` allows sockets only in `src/Lifestone.Net` and `src/Lifestone.Mcp/Web`. `LoopbackOnlyTests` scans the
MCP assembly too, for any wildcard address.
