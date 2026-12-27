# Whispering Blade

All profiles default to `whispering-blade = command` under `[Quests]` while Dora tests the route. Each explicit order attempts the next eligible stage. **The permanent faction choice at level 100 still requires `whispering-blade = auto`.** The client checks this after reading the character's progress. It refuses a Sanamar or Rossu Morta character or an unreadable quest registry.

On each check for errands at home the climber can take one eligible stage. At departure the client reads the server registry and uses the character's saved quest timers and carried trophies. A late start at level 93 can complete the first four stages in order. A level 140 start still begins with Eleonora's Heart if the character has no progress. Later required hand-ins count as proof of the earlier ones. Vissidal access alone proves no faction progress.

| Minimum level | Errand | Evidence from ACE |
| --- | --- | --- |
| 5 | Eleonora's Heart to Grand Mother in Silyun | `SilyunFlagged` |
| 40 | Knights of Karlun, Ring of Karlun to Grand Mother | `KnightsOfKarlunCompleteSilyun` |
| 50 | Marauder's Lair, jaw to Grand Mother | `MarauderLairComplete` |
| 80 | Shade Iron for Mekhmet | `ShadeIronComplete` |
| 100 | Chapterhouse Access for Harkwull | `AccessWhisperingBladeChapterhouse` and the ring used for entry |
| 120 | Pheraion's Sanctum for Hassim, once | `PheraionsSanctumQuest_Wait` |
| 130 | Gateway to the Deep if still needed | `VissFlagComplete` |
| 140 | Tracking Grael for Varlanna | Vargol's head accepted and token claim granted |

Sanctum is optional. After a failed attempt the next eligible island or finale trip takes priority. Gateway collects the yellow jewel, fallen creature drop, Pyreal Bar and Swamp Stone as needed. The first trip via Aerlinthe needs a 50,000 trade note or funds to buy it. Paid stages and shards are reused. A failed material circuit can resume on a later outing. The client uses ordinary travel, combat, crafting, purchases and hand-ins. It only reads the server's quest registry.

Tracking Grael checks Vissidal access before starting. The Altar Nest entrance is at 75.9N, 69.4E. ACE awards 98,000,000 base XP, the Chapterhouse Recall Orb and the right to take a Silveran token. The client permanently closes the route after hand-in, even if token collection or the purchase is interrupted. A 20-hour wait stamp expiring never schedules a repeat.

## Silveran rewards

The choice favors specialized skills, then the highest unbuffed skill. The general-purpose choices for War Magic, Two Handed Combat, Heavy, Light, Finesse and Missile Weapons are the slashing wand, greatsword, spear, sword, axe and bow. Eddred the Wolf converts the table token into the Quartermaster's currency. The counter checks the vendor, stock, one-token price and inventory changes before the ingot is used. If none of the skills are trained the character keeps the token.

Changes in training or specialization prompt another assessment. Buffs, equipment changes and normal XP spending do not. For a change of weapon skill the client checks the replacement at the Quartermaster and returns a single unpinned weapon to Eddred. It stops on ambiguous ownership. A token or ingot already in the character's pack can resume the purchase without a second trade.

## Verification

Look for `whispering-blade: level=` and per-stage entries beginning with `whispering-blade-` in the character's quest log and timers. The client tests cover selection, character binding, scripted hand-ins, server refusal, reward recovery and vendor checks.

Level-90 Dora verified the first stage in two live sessions on ACE World v0.9.296. She spent one key charge on the Torture Chamber Door and collected Eleonora's Heart. The first hand-in failed at street level. On retry she kept the Heart through resupply, skipped the dungeon and climbed to the landing in room `0x27EC010F`. Grand Mother took the Heart, gave her the Friend of Silyun Token and awarded 30,000 XP. The client saved `SilyunFlagged` and returned home. The later stages still need live tests. Qwinnie's level target remains 126.
