# Outdoor hunting

## Crystalline Crag

Use `/quest oorjit-crystalline-wisp-kill-task` to check in with Oorjit, hunt in the
[level 70 Crystalline Portal](../src/Lifestone.Client/Session/Grounds/profiles/crystalline-portal-70.json)
and collect the reward. Oorjit's 100-kill task accepts the same six kinds of ordinary wisp
inside and outside. His in-progress reply keeps an existing count. The next server kill
message supplies the number. The client waits for the completion message before returning.

For an hour of hunting alone, use `/hunt crystalline-portal-70 minutes 60` inside or
`/hunt crystalline-crag minutes 60` on the plateau. The hour starts on the first kill.
A hunt order skips sign-up and the reward trip. Use `/stop` to interrupt a commanded task.
The server keeps the credit. With the quest set to `command`, `/auto` can resume ordinary
leveling. Request the quest again to finish it.

### Qwinnie's settings

The [template](../tools/templates/Autopilot-Qwinnie.ini) keeps both grounds and Oorjit
available by order. Merge the following lines into their respective sections in an
existing file. Check changes with `/auto check` and apply them with `/auto reload` on a
client that knows the dungeon. The first loot pair applies with Koji's buffs and the second
with self buffs. Each pair sets minimum payout and minimum payout per unit of burden.
The keep rules for upgrades, salvage and quest items still apply.

```ini
[Settings]
daily_quests = on

[Grounds]
crystalline-crag = command
crystalline-portal-70 = command

[Loot]
crystalline-crag = 12500, 10 | 21000, 20
crystalline-portal-70 = 12500, 10 | 21000, 20

[Quests]
oorjit-crystalline-wisp-kill-task = command
zahir-elemental-kill-task = 45-126
```

To try it once on a resume, add `-StartQuest oorjit-crystalline-wisp-kill-task` to the
usual `tools/climb.ps1 -SkipCreate` invocation. Omit it on subsequent launches.
An automatic schedule such as `oorjit-crystalline-wisp-kill-task = 80-126` lets the planner
consider repeats. The [quest profile](../src/Lifestone.Client/Session/Quests/quests/oorjit-crystalline-wisp-kill-task.json)
starts at 80 for combat readiness. The Resonant Portal opens at 50 and the dungeon at 70.

### Route and tie

The first trip goes through Fort Tethana and the Resonant Portal to Oorjit on the upper
landing. From there the [route](../src/Lifestone.Client/Session/Travel/travel-routes.json)
follows the plateau for about 643 m. The sixth bend runs east of a spot where roaming
golems and Gotrok blocked two approaches. Qwinnie casts Primary Portal Tie at the dungeon
entry before going through. **This replaces any previous primary tie.** A confirmed tie
and a castable Primary Portal Recall let her skip the long approach on a return.
If something else takes the slot, she must make the approach again.

When a full quest order retries in the same session with a confirmed partial count
and a usable tie, it resumes at the hunt. After reconnecting, the normal order visits
Oorjit to verify quest status. If you have already confirmed the active task on that
character, `/quest-step oorjit-crystalline-wisp-kill-task 3` starts at the hunt and
includes both turn-ins. Starting at step 3 without signing up earns no quest credit.

The entrance floor has 83 ordinary wisp placements in 54 patrol rooms. The route avoids
intentional crystal activations, pillars as hunting targets and drops to lower floors.
The 70+ exit leads back to the **lower** landing. The nearby Resonant Portal lifts her
32 m to Oorjit. The outdoor circuit remains separate.

Before a quest fight reached by Primary Portal Recall, she checks that she can
pay for the spell and land with the fight's 50% mana minimum. This matters at the Crag
because enemies at the landing can prevent a safe recharge.

### Drawing a group around a corner

A dungeon hunt or quest remembers the last room where incoming damage forced a
`losing-race` retreat against a group. For 15 minutes in that session, the same character
at the same level can try one pull when she sees the same mix of creatures there again.
She recognizes a pursuer that has crossed the doorway if it is still on the same floor and
within 6 m of its previous position. An ordinary first approach, a lone enemy or a change in
the group keeps the usual attack.

She looks 12–21 m back along her own path for a spot on the same floor hidden from the
whole group, including hazards such as the Shivering Pillar. If she finds cover, she runs
back for at most five seconds. At cover she waits up to three seconds for a pursuer to
come into view. The normal combat picker then takes over. If the self-defense timer expires
while Harm is landing, she can spend up to two more casts from that spot to finish a nearly
dead target. Emergency healing and recall can interrupt the maneuver. Look for `corner:`
in the fight log.

### Reward accounting

| Source | Base reward |
|---|---|
| Ordinary wisp | 125,000 XP, tier 6 loot, 20% chance of an ordinary shard and 3% chance of a Sturdy Iron Key |
| Oorjit at 100 credits | 20% of the level interval up to 20M XP and Wisp Whipper, on a 20-hour timer |
| Tokashi Ando | 50,000 XP per ordinary shard, up to 20 per 20 hours |
| Ando with 10 Rare Crystalline Shards | 20% up to 75M XP |
| Ando with an Aggregate or Large Aggregate shard | 20% up to 75M or 100M XP, respectively |

After Oorjit pays, Qwinnie walks over to Ando if she has a complete exchange. She waits
for the NPC's reply, XP increase and exact item decrease. A refusal or an uncertain exchange
leaves Oorjit's completion intact. She keeps incomplete rare sets across trips.

The three Aggregate Wisps are below the entrance floor. The activated crystals spawn
the rare-shard enemies. Neither reward belongs in the entrance-floor estimate. The first
five markers need lower rooms too. Check the total time from departure to hand-in before
enabling automatic repeats.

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
