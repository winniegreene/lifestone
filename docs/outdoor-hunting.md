# Outdoor hunting

For one hour of ordinary hunting, use `/hunt crystalline-crag minutes 60`. The timer starts
with the first kill. For the daily, use `/quest oorjit-crystalline-wisp-kill-task` or let
her take it at a home pass. The hunt order alone does not sign her up for the reward.

## Qwinnie's settings

The [template](../tools/templates/Autopilot-Qwinnie.ini) uses these entries. Existing settings
files have their own overrides. Merge lines into the corresponding sections when needed.

```ini
[Settings]
daily_quests = on

[Grounds]
crystalline-crag = command

[Quests]
oorjit-crystalline-wisp-kill-task = command
zahir-elemental-kill-task = 45-126
```

Both the ground and the daily stay available by order. Qwinnie's speed run skips both. For a later
preview, `oorjit-crystalline-wisp-kill-task = 80-126` lets her take the daily after the clock stops.
The [Resonant Portal](../src/Lifestone.Client/Session/Travel/travel-routes.json) opens at level 50.
The [task](../src/Lifestone.Client/Session/Quests/quests/oorjit-crystalline-wisp-kill-task.json)
starts at 80 because pairs of wisps are dangerous on the younger build.

She takes the Town Network to Fort Tethana and runs over the north ridge and through the valley to the portal. Its lower entrance and upper
landing share a landblock. She checks the landing height, talks to Oorjit and approaches the
first group from the west. The circuit targets six kinds of roaming wisp from casting positions
about 46 m from the generators. She leaves the interactive crystals alone and looks for singles
and pairs. She still fights back when larger groups attack.
At 100 credited kills she walks back to Oorjit. His reward is 20% of the XP between levels
at turn-in, capped at 20 million, with a 20-hour wait. See the task's ACE World sources.

For [Zahir](../src/Lifestone.Client/Session/Quests/quests/zahir-elemental-kill-task.json),
`tools/climb.ps1` prepares the generated Malignant Tabernacle ground when his task is enabled
with dailies on or in report mode. This uses the same local discovery and walk proof as other
generated grounds. A custom `-GroundsDir` must already contain `auto-malignant-tabernacle-536c`.
Use `-PlanOnly` to inspect the choice without starting a run. A quest visit limits voluntary
attacks to qualifying kinds. She can still defend herself against other attackers.
Zahir's hunt loops through the first 11 stops, from the arrival down to z = −18.
The route and monster selection for an ordinary Tabernacle hunt stay unchanged.

## Aidene's Chittick hunt

Use `/quest aidene-iron-spined-chittick-kill-task` for a full round. The [quest](../src/Lifestone.Client/Session/Quests/quests/aidene-iron-spined-chittick-kill-task.json)
is available with `daily_quests = on` and `aidene-iron-spined-chittick-kill-task = auto`
or a level window such as `53-126`. A saved `command` entry still requires an order.
Qwinnie's sprint keeps Aidene at `command`. Both hunting grounds can stay at
`command` for a daily that uses the shore.

From level 53 through 89, the home pass checks for at least 220 maximum health,
90% current health, a complete appraised
outfit, a reliable piercing bolt and heal of rank VI or higher, and at least 22 minutes
of rank VI or better protection, including the armour on every piece. The bolt needs
a 60% chance to land per cast and the vulnerability an 80% chance to land
within two casts against the target. The live fight estimate for
two Chitticks with a Tusker Reaper must clear the usual 1% death bar with healing.

Aidene stands in Oolutanga's Refuge. Her counter needs 50 Iron Spined Chitticks.
Obsidian Chitticks give no credit. The [circuit](../src/Lifestone.Client/Session/Grounds/profiles/tusker-island-chitticks.json)
crosses the shallows south of the Tusker Barracks drop to avoid the camps on the
direct route. From the west beach she hunts the EC7E and EC7D stretch, turns back
before the southwest bend and follows the northwest shore to E97D and back.
The circuit has 50 stops. The casting stops are at
least 36 m from the mapped encounter generators. Actual creatures can move closer.
She opens on at most three enemies including any that would answer the target's
call. She still defends herself against attackers. Encounters roll a mixture of
creatures, so a stop can be empty.

After a full circuit of completed patrol legs without new quest credit, she leaves
at a lull. Her ordinary hunt gets five minutes before the armed daily can take
priority again, even at the same level. Resupplying in Holtburg sends her back
through the Barracks route. Neither break clears the counter.
The client follows the server's count and waits for Aidene's final line after the
59,000,000 XP award. Her repeat timer is 20 hours (ACE World quest 3416, emote 51801).

### Testing Tusker Food Storage at level 80

Talk to Kleeoh once on this character with `/quest kleeoh-waterfall-access`.
Wait for the last clue about reading the signs. Behind the Waterfall checks both
level 80 and the permanent `KingOolutangaEnter` flag. A copy made from a save
without that flag must visit Kleeoh first.

For a separate dungeon trial, enable dailies and use these entries before the
next round.

```ini
[Quests]
aidene-iron-spined-chittick-kill-task = 80-126

[Grounds]
tusker-island-chitticks = never
tusker-food-storage = command
```

The daily selects Food Storage when the shore is disabled and Storage is allowed.
An active round keeps its choice. The route runs from the Barracks drop to
Behind the Waterfall and through Tusker Warrior's Lair. Only ten of the mapped
Chitticks in Storage count toward Aidene's fifty. The fifty Obsidian Chitticks
and the Tusker Reapers cost time without advancing the quest. The portal route
and the kill rate both need live testing before enabling this for a sprint.

## Adding another circuit

1. Start with [crystalline-crag.json](../src/Lifestone.Client/Session/Grounds/profiles/crystalline-crag.json).
   Give the file and its key the same name. Set the landblocks, first arrival, level band and
   ordered `outdoor.cells`. Give consecutive stops distinct outdoor cells, a walkable spot
   in each cell and a path back from the last stop to the first. A return leg can use
   a different spot in a previously visited cell. Put ranged stops outside the
   creatures' sight radius and within spell range. Check the shots with
   `OutdoorFightWalk.ClearOverTerrain`. If a fight interrupts the walk, she resumes the
   same leg unless she reached its cell. A blocked stop gets time to clear.
2. List the desired creatures, spawn probabilities and expected yield. Keep interactive objects
   out of the creature list. Optionally set `outdoor.max_pull_size` to limit voluntary attacks.
   The count includes the target and nearby creatures that would answer its call for help.
   Omitting the field lets her engage groups of any size. For a mage, `town_kit_from` names a self-contained embedded
   profile supplying home, vendors, spell plan, components, supplies and town stock. To specify
   those sections locally, omit that key. Document the sources in the new profile.
3. Add a route under the same key in the travel file. Ordinary portal edges can end with a
   walk to the first stop. For an object that casts a teleport when used, give the `use`
   edge its spell, entrance, destination and level gate. Put necessary bends in `walk_in`.
   The client reads terrain heights along the approach. Check the route and circuit against
   the terrain as in [the Crag walk test](../tests/Lifestone.Client.Tests/Session/Journey/TownNetworkWalkDatTests.Outdoor.cs).
4. Rebuild and send `/hunt <key> minutes 60`. Set permissions in the character's settings.
   A regular circuit needs no quest. To add a daily, provide its quest profile, register
   its key in `DailyQuests` and give it an appropriate window.

For a fair XP comparison, time a whole daily from departure through the reward, including
recovery and supplies. Measure ordinary hunting separately during the cooldown.
