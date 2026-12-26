# Chasing Oswald

Use `chasing-oswald` as a quest order at level 90 or higher. This is a one-time skill-credit errand. The Huntsman of Silyun accepts either an Abhorrent or a Ravenous Eater Jaw. The errand uses a held Abhorrent jaw first, then a held Ravenous jaw, and otherwise seeks an Abhorrent Eater in Abhorrent Vault. The Insatiable Eater Jaw is reserved for Fiun Rehlyun's augmentation route.

The quest reads the character's existing flags before travelling. Each field trip takes the exact evidence item from the dungeon corpse and returns it to the Huntsman.

| Milestone | Evidence |
| --- | --- |
| Lugian Ice Tunnels access | The Huntsman takes an eligible jaw and sets `ChasingOswaldDungeonFlag`. |
| Ruschk Icehold access | Note to Alvirre from Lugian Ice Tunnels, then `ChasingOswaldRuschkIceHold`. |
| Viamontian Royal Prison access | Varette's Orders from Ruschk Icehold, then `ChasingOswaldViamontPrison`. |
| Journal | Oswald's Prison Journal from the Prison Warden's Chest, then `OswaldJournal`. |
| Skill credit | Seven Habits of Effective Adventurers from the same chest, then `OswaldManualCompleted` and exactly one additional available skill credit. |

The first two dungeons are reached through the Plains of Ruin portal from Silyun. The prison entrance is north of Eastwatch. Normal walking handles the linked prison lever and intervening doors. If the Warden's chest is locked, the errand gets the Warden's key or uses the one already held, then takes the missing books in one opening. The guard corpse and the optional jump across the acid pit provide extra lore outside the skill-credit path.

If an action fails, the client reports the affected stage and tries `/lifestone` when the character remains present after travel. A later order reads the flags and held items again, and a completed flag prevents any new hand-in. The log distinguishes a pre-existing completion from a newly observed credit. The routes and creature fights still need a full server trial.
