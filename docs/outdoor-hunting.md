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

## Adding another circuit

1. Start with [crystalline-crag.json](../src/Lifestone.Client/Session/Grounds/profiles/crystalline-crag.json).
   Give the file and its key the same name. Set the landblocks, first arrival, level band and
   ordered `outdoor.cells`. Use a distinct outdoor cell for each stop, a walkable spot in each
   cell and a path back from the last stop to the first. Put ranged stops outside the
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
