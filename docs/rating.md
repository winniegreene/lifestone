# The rating

The rating answers, in closed form and from what a player's install holds, what the fight simulator answers by playing
fights: what her bolts do to a creature, what it does to her, and how a fight against a group ends. It lives in
`src/Lifestone.Client/Session/Rating/`. It has no engine in it, and rating a kind or a group allocates nothing, so the
game, the walk and the fight can ask it many times a second and the dungeon ranking can run it over every kind.

Sections 1 to 15 speak of a war mage. One who swings a weapon is rated by the same records and the same sums. Section 16
says what differs.

It reads three things only: her sheet, the bestiary (`Session/Bestiary`, the one reader of a creature's facts) and the
dats (the attack animations and the cast gestures). It never runs the simulator and reads no table made for it
(m6-plan.md D146, ruling 7). The simulator stays the measure: section 8 holds the accuracy table.

Every formula below names the ACE function it re-expresses. ACE's source is `vendor-eval/ACE/Source/ACE.Server` at
95ef426d.

## 1. Her sheet

`HerSheet` is her numbers, built once and then only read.

- **`HerSheetLive.FromState`** builds it from the live session state, its fallback bolt seconds from the session's cast cycle meter (`HerTables.WithBoltCycle`).
- **`OutfitSheet.With`** builds it for an outfit she is not wearing ("An outfit's sheet", below).
- **`HerSheetFile.FromJson`** builds it from a `sheet.json`, the file `tools\fight-sim.ps1 sheet --sheet-file` writes
  and `--her-sheet` fights on ([fight-sim.md](fight-sim.md), "Her sheet as a file"). So the rating and the simulator
  can be asked about exactly the same her.
- **`HerTables`** gives both the dats' SpellTable, the vulnerabilities' rows by level and the server's seconds for a cast.

One who swings has one part more, `HerSheet.Swing` (section 16, "His sheet").

| What | From | ACE |
|---|---|---|
| War, Life and Creature magic and Mana Conversion, buffs in | `QualitiesSkills.Current`, each by its own formula; the sheet's `skills` | `CreatureSkill.Current` |
| Mana Conversion as a cost reads it | the skill times the caster's modifier, rounded | `Creature_Magic.CalculateManaUsage` (Creature_Magic.cs:48), `GetWeaponManaConversionModifier` (WorldObject_Weapon.cs:235-263) |
| The three defences | `DefenceRead.Of`; an untrained one of a sheet from her save's skill row, `SkillRules.Compose` and `Modifiers` | `CreatureSkill.Current`, `GetAugBonus_Current` |
| Her Melee Defense's modifier | the caster's WeaponDefense plus the enchantments on it and her aura | `GetWeaponMeleeDefenseModifier` (WorldObject_Weapon.cs:86-108) |
| Her bolts | every War Magic spell of one projectile in her book (`WarProjectileRows`: the bolts, the streaks, the arcs and the named spells of their shapes), each with its damage row, its level, its cast chance (`GearCasts.Chance`), its mean mana (`ManaConversionModel.ExpectedCost`) and its cast seconds | `Spell.MinDamage`, `MaxDamage` (SpellProperties.cs:262-270); `SpellFormula.Level` (SpellFormula.cs:177-190) |
| Her vulnerabilities | Every usable level under the war cap for the hunt picker. The unrestricted damage comparison keeps the highest eligible level per element. | |
| Her cast seconds | `HerTables.ServerCastSeconds`: the windup gestures and the cast gesture at ACE's cast speed, then the fixed second of recoil ACE waits for a player who is not a PK type | `SpellFormula.GetCastTime` (SpellFormula.cs:319-338), `Player.FinishCast` (Player_Magic.cs:982) |
| Her rest | `RestMana.Of`: her mana regeneration and her stamina dance (below) | |
| Her upkeep | every enchantment she cast herself that still stands, on her and on the pieces she wears: its mean mana (`ManaConversionModel.ExpectedCost`) over its duration (below) | `EnchantmentManager` rows: `caster_Object_Id`, `duration` |
| Her caster | `WarFactor` on each element: the elemental modifier, the cleaving, the mastery | `GetCasterElementalDamageModifier` (WorldObject_Weapon.cs:382-401), `GetWeaponResistanceModifier` (461-486), `heritageMod` (SpellProjectile.cs:735) |
| Her armour, by damage type and body part | `ArmorReport.PartArmour` over every layer on the part, with `FightLines.BodyArmour` and the Impenetrability and bane on each piece | `Creature.GetArmorLayers` (Monster_Melee.cs:409), `BodyParts.GetCoverageMask` (BodyPart.cs:115-140), `SkillFormula.CalcArmorMod` |
| Her resistance, by damage type | `FightLines.ResistanceMod` under her natural resistance | `Creature.GetResistanceMod` (Creature_Properties.cs:100-152), `Player.GetNaturalResistance` (Player_Combat.cs:935-960) |
| Her vitals and regeneration | `VitalsPolicy.Regen` at the combat stance | Creature_Vitals.cs:102-236 |
| Her heal | the highest Heal Self she casts at the fight's chance (below), as `FightDrain.Fill`'s `VitalsMeans.Pick`: `MeasuredHeals.SelfSeed`, `HealPick.Sustained` | `HandleCastSpell_Boost` |
| Her health drains | every Drain Health Other level of her book (`DrainPicker.Ids`, as `FightDrain.Fill` offers them), each with ACE's transfer row (`DrainPicker.Rows`), her cast chance and its cast seconds | `HandleCastSpell_Transfer` (WorldObject_Magic.cs:697-760) |
| Her run speed | `CreaturePace.Her` | |
| Her experience modifier | `HerSheetLive.XpModifier`: the strongest experience enchantment on her and her augmentations; the sheet's `xp_modifier` | `Player.GetXPAndLuminanceModifier` (Player_Xp.cs:497-509), `EnchantmentManager.GetXPBonus` (EnchantmentManager.cs:738-754) |

**The fight's chance** (`HerTables.FightCastChance`) is the bar her fight casts at: the level up job's fight takes the
ladder's plan chance, 0.95 (`AutopilotScenario.FightCastChance`, D41), unless a command line gives
`--buff-cast-chance`; a caller whose fight casts at another chance sets it. Her opener, her dance, her refill and her
heal are the levels her book holds at that chance, and the opener, the dance and the refill stay under the fight's
level cap: the highest war level she casts at that chance on her War Magic (`SpellPlan.LevelAt`, `FightScenario.PlanCap`'s
live cap). A stronger level under the bar is never cast, so it opens no kill and rests her not at all: at level 60
Qwinnie's Inferno's Gift casts at 90.4 %, and her fight opens with Fire Vulnerability Other VI (section 8, "The gear
variants").

Three of these rows are ACE's rules that the client's own reads leave out. The rating follows ACE:

- **Underwear is armour.** ACE counts every layer over a part of her body (`Creature.GetArmorLayers` with
  `BodyParts.GetCoverageMask`, underwear bits in it). `ArmorReport.Read` leaves out a piece with no outerwear part;
  `ArmorReport.ReadLayers` adds each such piece on the outerwear parts it lies under (`HerSheet.LayerCoverage`), and the
  rating and the live fight line (`LiveFightLine`: the race, the retreat line, the walk's line, the coming creatures,
  the target switch) read her armour by it. On the level 81 fixture her chest reads 0.0386 with the shirt and 0.0518
  without; fight-sim's working says 0.0386. Dora at the Tusker Armory (a shirt and breeches under the Pathwarden Robe)
  read 0.079 over her body without them and 0.0658 with them, so an Armored Tusker's 2.29 a second fell to 1.92; the
  simulator's ACE working gives 1.97 (`matchup 11540 --her Dora`). `ArmorReport.Read` alone still sizes the health
  floor (`XpSpendRule`) and the buff pass's armour line.
- **Natural resistance.** ACE takes the stronger of her protection and the resistance her base Strength and Endurance
  give, then multiplies by a vulnerability. `FightLines.ResistanceMod` alone is 1 with no protection.
- **The caster's modifiers** on her Mana Conversion and her Melee Defense (`DefenceRead.ModsTodo` names the second).

**Her bolts' rows** are the world database's, in `WarProjectileRows` with their SELECT: the 422 spells that throw one projectile of a physical or elemental damage type, with the projectile weenie's speed. The dats say
which of them are War Magic. A blast, a volley or a ring throws more than one and is not rated, as the simulator's kill does not cast them (`Strikes.BoltsOf`).

**Her cast seconds.** ACE frees a player who is not a PK type a fixed second after the cast's effect
(`Player.FinishCast`, Player_Magic.cs:982: `FastTick` is `IsPKType`, Player_Tick.cs:154). The link from the cast
gesture back to Ready, which differs by gesture (a vulnerability VII's 0.57 s, Heal Self VII's 1.17 s), frees only a PK.
So the rating ends every cast with the cast plan's fixed second (`CastGesturePlanner.RecoilSeconds`): Inferno's Gift
takes 3.73 s, as the simulator's fight plays the opener (`fight-sim matchup 14800`, "its debuff cast seconds 3.73 s").
`fight-sim rate-check`'s `Strikes.CastSeconds` read the link on 2026-11-30 (3.30 s), against its own fight.

**Her rest** (`RestMana`). Between fights her mana comes back by her regeneration and by the stamina dance, played at its means from a full stamina bar by the client's own rules, with the levels the fight is offered: those she casts at the fight's chance under its cap (above; section 8, "Dora at 30"):

- Revitalize Self goes when the fight's refill would send it: the best level, once its top roll fits the stamina she is missing (`VitalsPolicy.DanceRevitalize`). It restores its row's mean.
- Else she presses the Stamina to Mana Self level that nets the most from the stamina she holds (`ManaOrder.BestNetLevel`, ACE's transfer in `BuffStatMods.Transfer`).
- Each cast takes its server seconds, goes at its cast chance and costs its mean mana after her Mana Conversion, or a fizzle's 5.
- Her stamina regenerates through every cast. With no Revitalize Self the presses are fed by that alone.

The rate is the mana the casts net over their seconds once the stamina has settled. The pool is taken as having room for every give, as the simulator's dance takes it (`Economy.BestDance`). The level 82 sheet reads 35.9
mana a second against the simulator's 38.0 (section 8): the simulator plays ACE's own rolls and keeps the best of nine stamina lines, where the rating plays the client's one rule at the means.

**Her upkeep** (`HerSheet.UpkeepManaPerSecond`, `UpkeptSpell.Of`). Her own buffs run out and her fight casts each again as it comes due, so a session owes their mana every second. The sheet sums, over the
enchantments she cast herself (the registry row's caster is her), a cast's mean mana after her Mana Conversion over the row's duration. A category's strongest layer counts once; another caster's
enchantment (the buff bot's) and an item's own spell (no duration) are not hers to keep up. It is taken from her regeneration in a fight (`HerSheet.ManaNetRegen`, which may be under 0) and from her rest
(`HerSheet.RestManaPerSecond`, never under 0). Dora at 30 with Mana Conversion untrained owes 1.43 mana a second against a regeneration of 0.34 and a rest of 2.75; Qwinnie at 87 owes 0.44 against 0.43 and
36.2 (section 8, "The idle and the upkeep"). A cast that fizzles is not counted.

**An outfit's sheet** (`OutfitSheet.With`). `HerSheetLive.ReadOf` is the live read over three inputs: the pieces
whose armour is read, her skills, attributes and vitals (`IGearSkills`), and the registry on her. `FromState` passes
what she has now. `OutfitSheet` passes an outfit's:

- **The pieces:** the outfit's, read by `ArmorReport.ReadLayers` as hers are, each with its own lines, as ACE adds
  them a piece at a time (`GetArmorMod`). A piece carries the Impenetrability and bane the ledger holds on it. A piece
  with an armour level of its own that the ledger holds nothing for carries her lines (the highest the ledger holds on
  what she wears now), because her buff pass casts them on every piece of armour she wears, as
  `WearScore.DamageFactor` prices them. A piece of armour or clothing carries them at armour level 0 too (the pass enchants every worn piece of either, `BuffCycle.CollectExpected`); any other piece carries only what the ledger holds on it.
- **Which spells count:** a piece lit on her now, or one ACE would light, at a given Arcane Lore when one is asked
  (`WearScore.SpellsCount`, the wear pick's own rule).
- **The registry:** hers, less every row cast by a piece coming off, plus one row for each counted spell of a piece
  going on. The row takes its type, key and value from the cantrip extract (`AceCantripStatMods`, the world table's
  `stat_Mod_Type`, `stat_Mod_Key` and `stat_Mod_Val`) and its category and power from the SpellTable. A Creature or
  Life spell goes on her; an Item spell goes on the piece (`Creature.CreateItemSpell`, Creature_Magic.cs:98-134),
  where the appraisal already holds it. ACE's duel keeps one layer of a line, so a second piece of the same line
  changes nothing.
  An attribute cantrip (Major Quickness, Major Coordination, Focus) goes through the same formulas as her buffs: Melee
  Defense (Coordination + Quickness) / 3, Missile Defense / 5, Magic Defense (Focus + Self) / 7, Run on Quickness
  (`OutfitSheetTests`). On a pack of two Armored Tuskers it moves the hour by the rating's own figure, so a swap for it
  alone must clear the swap margin like any other (`LoreWaitTests`: the lore spend reads the same terms).
- **The skills and vitals:** `QualitiesSkills` and `PlayerQualities.TryGetVitalLevelsOver` over that registry, so an
  attribute cantrip reaches each skill and vital by the client's formula tables.

A ward is a multiplicative float row on its resistance key (Major Frost Ward: type 0x5008, key 68 ResistCold, 0.85),
so `FightLines.ResistanceMod` reads it beside her protection, and the sheet's resistance takes the stronger of their
product and her natural resistance. An Armor cantrip is an additive body-armour row (type 0xA080, 20, 40, 60 and 80),
read by `FightLines.BodyArmour` beside her Armor Self. The caster in her hands is read from the state.

| TODO | What is missing |
|---|---|
| `outfit-spell-unread` | A lit spell of a piece going on is not in the SpellTable at hand. It counts as nothing. |
| `outfit-item-spell-values` | A lit Creature or Life spell of a piece going on is no cantrip of the extract, so its stat mod is not at hand. It counts as nothing. |

What a sheet does not read is named in `HerSheet.Todos`:

| TODO | What is missing |
|---|---|
| `rating-cast-seconds` | No dats at hand: the bolt's derived estimate (`KillRate.DerivedBoltSeconds`) stands in for the server's seconds. |
| `rating-mana-drinks` | She holds no Stamina to Mana Self she can cast: her rest is her regeneration alone, and her mana drinks are not counted. |
| `rating-loop-seconds` | The seconds her client's loop adds to a cast are 0 (live 0.2 s, fight-sim.md "How far to trust it"). The calibration fills it from her measured cast cycle when it is applied (section 10). |
| `rating-drain-heals` | Her health drains are played only in the fight with her heals (section 4). The heals her mana pays, and a fight one hit can end, do not read them. |
| `rating-natural-resist-split` | A protection weaker than her natural resistance under a vulnerability is read as their product. |
| `rating-armour-unread` | A worn piece not appraised yet counts as no armour. |
| `rating-sheet-no-save` | A sheet written before fight-sim kept the save: no armour, no caster, no untrained defence. |
| `rating-server-xp-modifier` | A live sheet takes the server's `xp_modifier` as 1, its default (PropertyManager.cs:672): it is not on the wire. A saved sheet holds it. |
| `rating-upkeep-items-live` | A live sheet's upkeep leaves out the banes and Impenetrability on her worn pieces: an appraisal names no caster and no duration. A saved sheet holds them. |
| `rating-damage-rating`, `rating-caster-crit` | Her damage rating and her caster's own critical frequency are not read (0 and ACE's default 5 %). |

## 2. Her bolt on it

For one who swings, his swing stands in the bolt's place (section 16, "His swing at a kind").

`KindRating.Of` evaluates each known projectile on the creature's current health and magic defence,
both plain and with each matching vulnerability. It minimizes expected kill time and breaks ties by
mana cost. The fastest spell on a nearly dead creature can have relatively low sustained damage.
`KindRating.AllLines` records the same comparisons during that pass. Area scoring also includes
the time needed to recover health and mana. The live combat picker still chooses individual casts.

For a hunt, `RatedSpotHer.AttackFor` asks the same picker as the simulator and the live attack.
`CombatAttack.Price` supplies the bolt roll, the eligible levels and the alternatives. `FightPicker.Decide`
compares their cost including mana. `KindRating.Hunt` then prices the chosen bolt and opener for individual
kills and pack risk, including a fight recalculated for a target's wards. The picker reads her current Mana
Conversion skill. The cost of the resulting casts includes the equipped weapon's modifier.
See [the simulator's opener](fight-sim.md) for the timing assumptions.

**The hit** (`KindRating.Hit`; ACE `SpellProjectile.CalculateDamage`, SpellProjectile.cs:378-560):

- the roll is a whole number drawn evenly from MinDamage to MaxDamage, both ends in (`ThreadSafeRandom.Next(int,
  int)`): mean `(min + max) / 2`, variance `((max - min + 1)² - 1) / 12`;
- the skill bonus `MinDamage x (War Magic - Power) / 1000`, when her skill is over the spell's power;
- the critical, at ACE's 5 % (`GetWeaponMagicCritFrequency`), adds half of MaxDamage;
- the sum is multiplied by the caster's elemental modifier, the target's resistance and her damage rating
  (`DamageTarget`, SpellProjectile.cs:729-761).

**The target's resistance** (`Creature.GetResistanceMod`): its own resistance to the element (the bestiary's) times
the stronger of her vulnerability and her caster's cleaving, never their product.

**The chances.** A cast is made at `GearCasts.Chance` (ACE's 0.07 curve on the spell's power). It lands at
`ResistRoll.LandChance` (ACE's 0.03 curve on her War Magic against the kind's Magic Defense).

**The casts a kill** (`KindRating.HitsToKill`): the mean number of hits is the sum over n of the chance that n hits
have not yet taken the health. One hit's chance is exact (the roll's own spread, `OneHitUnder`); from two hits on the
sum of the hits is taken as normal. The casts are the hits over the chance a cast is made and lands. What the kind
regenerates while she casts (its heartbeat's rate) is health she must take too.

**The seconds and the mana a kill:** the casts times the server's cast seconds plus the client's loop seconds, and
times the mean mana. A line with the vulnerability adds the opener: that cast's seconds and mana, over the chance it
is made and lands on her Life Magic.

**The experience:** the bestiary's experience of the kill times her modifier, a kill and a second of killing.

**One copy of each formula.** The fight asks the rating for these, so a rule applies once:

| The fight's number | What it calls |
|---|---|
| `BoltElement.MeanHit`, `WarSpellPicker.MeanHit`, the vitals policy's bolt in hand | `KindRating.Hit`, on the spell's row (`BoltElement.LineOf`). The critical is in every one. |
| the war pick's casts to clear a target (`WarSpellPicker.ExpectedCasts`) | `KindRating.Hit`, `KindRating.OneHitUnder` and `KindRating.HitsToKill`, on one cast's damage with each of its projectiles landing on its own ([session.md](session.md) section 56). |
| her damage rating in the fight | `CasterWar.DamageRating`: the mastery bonus (`GearScore.MasteryBonus`) only with a caster she has mastered read in her hands, as `HerSheet.DamageRating`. No caster, one not appraised yet or one tough to master is 1. |
| a line's hit on a kind (`BoltPick.Expected`) | the same mean on the kind's resistance and `CasterWar.Whole`, ACE's whole factor of the caster on the element. |
| `ApproachCost.BoltKill` (the crossing's cost, a hunt's stock) | `KindRating.Hit`, `KindRating.OneHitUnder` and `KindRating.HitsToKill` over the chance a cast lands. The kind's regeneration is not counted there. |
| a skill check (`Bestiary.SkillChance`, `RouteLockpick.Chance`, `ResistRoll.LandChance`) | `ManaConversionModel.SkillChance`, ACE's `SkillCheck.GetSkillChance` (SkillCheck.cs:7-17) with its single-precision factor. |

`EngineRatchetTests`' `KillModels` concern counts the lines that still work a mean hit or a skill curve out by hand (docs/automation-engine.md section 4).

Still apart from the rating:

| Formula | Difference |
|---|---|
| `WarSpellPicker`'s hit in the fight | No resistance of its target and no element or cleaving of her caster (`WarPickSettings.ResistMod` stays 1): Ilservian's Flame through Qwinnie's wand is 167.2 to the picker and 394.6 to ACE on an Armored Tusker. The line's own pick (`BoltElement.Lines`) reads both. It reads no Magic Defense either: a bolt and a streak are taken to land, while a volley's and a ring's measured hit factors hold the resists they were measured under. |
| `VitalsPolicy.BoltsToKill` | The renewal form: health over the mean plus the mean overshoot. It is the limit of the sum for many hits and overstates a kill of one to three bolts (2.17 against the simulator's 2.05 for the fixture's two-bolt kill; the sum gives 2.08). The rating uses it past 64 hits a kill, and the fight's own plan still uses it. |
| the fight's mana costs | Her Mana Conversion without the caster's modifier (her 274 is 283 with the level 81 fixture's wand). |

**What the fold moved** (2026-11-30; the sheets `dora-after-barracks-40-b.sheet.json` and Qwinnie's of the dungeon-fit run `8541812c42f7`; the simulator beside is `tools\fight-sim.ps1 matchup <kind> --her-sheet <the sheet>`, whose hit that lands is its plain mean and its critical mean at its critical share):

| Her, the kind, her line | The line's hit | The picker's mean | `BoltKill` casts | The simulator |
|---|---|---|---|---|
| Dora (War Magic 287, a caster she has mastered), Tusker Guard 1629, Force Bolt VI | 129.1 to 140.0 | 140.0, as before | 4.63 to 4.61 | 140.1 a hit, 4.58 casts |
| Dora, Nubilous Golem 23082, Lightning Bolt VI | 129.1 to 140.0 | 140.0, as before | 2.80 to 2.78 | 140.0 a hit, 2.80 casts |
| Qwinnie (War Magic 391, a wand tough to master), Nubilous Golem 23082, Alset's Coil | 154.7 to 167.2 | 175.5 to 167.2 | 2.16 to 2.08 | 166.8 a hit, 2.05 casts |
| Qwinnie, Armored Tusker 11540, Ilservian's Flame | 365.2 to 394.6 | 175.5 to 167.2 | 1.66 to 1.80 | 394.1 a hit, 1.81 casts |

- **The line's hit** gained the critical, and the mastery bonus where she has it. Both are the same for every line of one level, and the order of her seven lines is the same before and after on all four rows and on the Tusker Guard at Qwinnie's sheet.
- **The picker's mean** moved only where her caster earns no mastery bonus: the typed 1.05 is now 1 for a wand that is tough to master, for no caster in her hands and for one not appraised yet.
- **Which shape the fight casts** (`WarSpellPicker.Choose`: bolt, streak, volley, blast or ring) is unchanged with a caster she has mastered. With Qwinnie's wand it changed in 29 of 630 situations swept at a level VII bolt (one to five targets of health 60 to 800 at 2, 5 and 15 m, the first at 5 % to 100 %), 12 at VI and 15 at V. Examples: one target of health 400 at 75 %, Infernae to Ilservian's Flame; three of health 275 at 2 m, the first at 75 %, Cassius' Ring of Fire to Flame Bolt VI; one of health 435 at 14 %, Flame Streak VI to Flame Volley VI.
- **A skill check** moved by 1.4e-8 at most over skills and difficulties 0 to 600 (0.7841471892 to 0.7841471827 at 287 against 244; the simulator's 78.4 %): the copies multiplied by 0.03 in double precision, ACE by a single-precision 0.03.

Not read: the target's own protections and the enchantments already on it (`rating-target-enchantments`), a bolt's
flight, and the rounding of each hit to a whole number.

## 3. Its damage on her

`Incoming.Of(her, kind, timing, paces)` rates one creature of a kind on her.

**The rates** are `AttackTiming`'s (`CreatureAttackTimes`, derived from the dats' motion and combat tables): its
attacks a second, the share that are strikes and the share each spell takes.

**Its arms.** `creature-arms.json` holds every outcome of what a creature holds once ACE has built it, each with its
chance ([fight-sim.md](fight-sim.md), "The bestiary"): 2,050 creature weenies hold a weapon, ammunition or a shield in
some outcome. `Incoming.Of` rates a kind over its outcomes, each at its chance, and the kind's numbers are their mean by
chance:

- with a launcher or a thrown weapon in its hands ACE attacks with it alone (`Monster_Combat.GetNextAttackType`): the
  ammunition's damage times the launcher's DamageMod on Coordination, or the thrown weapon's own on Strength, rolled on
  her Missile Defense;
- with a melee weapon, the weapon's damage for every swing (`Creature.GetBaseDamage`, Monster_Melee.cs:385-404);
- with nothing, the body part that hits hardest;
- each outcome has its own damage type, attack skill (`Creature.GetCurrentWeaponSkill`) and attack times
  (`CreatureAttackTimes.ArmedOf`, the outcome's stance in the dats' motion and combat tables).

**The live reads.** The vitals guard's race, the walk's line from the attackers present, the creatures coming on a
travel leg and the fight's target switch price one creature by `LiveFightLine.DerivedOn`, on her live armour and
registry. A kind that holds arms is read over the same outcomes, each at its chance (`LiveFightLine.ArmedOn`):

- each outcome's mean hit with its criticals (`FightLines.MeanHit`), its damage type and its attack times, through
  ACE's evade roll on her defence and her armour and resistance against the type;
- a weapon or creature that states IgnoreMagicArmor meets her pieces with no Impenetrability and no bane, and one that
  states IgnoreMagicResist meets no body armour and none of her protections;
- the largest hit is the largest of any outcome;
- not read there, as before: the creature's ratings, rending and cleaving, and the rounding of a hit.

A kind that never holds anything keeps its one timing (`CreatureAttackTimes.Of`) at its creature-table hit. That one
timing keeps `TODO(m6-attack-timing-approximate)` for a kind of a wielded treasure. The ground's own line
(`LiveFightLine.Read`, a profile's hardest hitter), the approach's cost and the travel dance's lull still read it.

A retired weapon skill a creature still states (Sword, Unarmed Combat and eight more) has ACE's own formula
(`SkillTable.AddRetiredSkills`, ACE.DatLoader): the dats hold none.

**The spells of its items.** ACE casts an item's spells on the creature that wields it: a piece of clothing's as the
creature puts it on (`Creature.TryWieldObjectWithBroadcasting`, Creature_Equipment.cs:339-348), a weapon's, its
ammunition's and a shield's a tenth of a second after (`TryWieldObject`, 282-296), on a creature that may be attacked
(`TryActivateItemSpells`, 301-309). `creature-arms.json` holds them (`worn`, `worn_spells`; [fight-sim.md](fight-sim.md),
"The bestiary"): 781 creature weenies, each outcome of its arms with the spells that stand on it and how many of its
pieces hold the Magic Defense imbue. The generator puts the clothing on as ACE does (`SelectWieldedClothing`,
`SelectWieldedArmor`, Monster_Inventory.cs:36-139), counts a spell ACE turns to the wielder (a creature or life
enchantment, or an item enchantment of a category `Spell.HasItemCategory` names: `Creature.CreateItemSpell`,
Creature_Magic.cs:98-128), and keeps the one of more power of a category.

- **On her bolts:** the kind's health, Magic Defense and resistances are the mean over its spawns
  (`CreatureTable`, `CreatureResists.Of`). An attribute's rise is in the vital's and the skill's formula; ACE adds one
  to Magic Defense for each wielded piece that wards (`Creature.GetEffectiveMagicDefense`, Creature_Magic.cs:172-183).
  The six Acolytes read 250 health, the Master of Wind 215 Magic Defense, as ACE builds them.
- **On its attack,** spawn by spawn (`CreatureArms.Armed`, `AttackTimings`): its attributes; its attack skill with a
  melee weapon's WeaponOffense and the aura on its wielder (`Creature.GetEffectiveAttackSkill`, Creature_Combat.cs:464-475);
  the weapon's damage with the wielder's aura (`BaseDamageMod`, 42-62), for a weapon that takes enchantments; its swing
  at the weapon speed the aura leaves (`GetWeaponSpeed`, WorldObject_Weapon.cs:270-280); its magic skills.
- 687 creature weenies get a damage aura and 717 a speed aura from a weapon in some outcome
  (`creature-arms.json`, `worn`, 2026-11-30).
- **A finding:** the simulator's own creature has none of the weapons' and shields' spells
  offline nothing runs the queue ACE puts them on. `World.WieldedSpells` casts them, on by default since the owner's
  word of 2026-11-30, so the simulator's creature is the server's. A `kills.json` and `packs.json` stored before then
  are of creatures without them, and are made again once.
- Not read: a spell ACE casts on the item itself (a bane, an Impenetrability, a Blood Drinker that is no aura), and a
  wielder's aura on its elemental damage and its mana conversion.

**Its strikes** (ACE `DamageEvent.DoCalculateDamage`):

- a strike lands at `AttackTiming.StrikesLand` on her Melee Defense times her weapon's modifier, rounded to a whole
  number as ACE rounds it (`DamageEvent.GetEvadeChance`, DamageEvent.cs:386-397; `Creature.GetEffectiveDefenseSkill`,
  Creature_Combat.cs:495); a missile, thrown or shot, on her Missile Defense;
- its size is the outcome's hitter (`FightLines.MaxHit`, `CriticalHit`): drawn evenly from `DVal x (1 - DVar)` to
  `DVal`, times the attribute modifier; a critical, at the hitter's chance, is the maximum times its critical factor;
- the creature's own ratings (`creature-arms.json`, `ratings`): every hit and spell times (100 + DamageRating) / 100,
  a critical's rating with its CritDamageRating added, and a hundredth of its CritRating on its chance of a critical
  (DamageEvent.cs:231-280, SpellProjectile.cs:738-748, WorldObject_Weapon.cs:307-308);
- on each part of her body (`ArmorReport.HitShares`) it meets her armour on that part and her resistance, for the one
  of its damage types that leaves most of it;
- ACE rounds the hit to a whole number as it takes it from her health (`Player.TakeDamage`, Player_Combat.cs:422).
  `Incoming.RoundedMean` is the mean after that rounding: a strike of 0.47 to 1.9 means 1.26, not 1.19.

**What the weapon adds** (`creature-arms.json`, `weapons`; the weapon ACE reads is the melee weapon, the launcher or
the thrown weapon: DamageEvent.cs:178):

- an armour rending leaves `1 - (skill - 160) / 400` of her armour level, a missile's `1 - (skill - 144) / 360`
  (`GetArmorRendingMod`, the skill to 400 and 360); an IgnoreArmor on the weapon or the creature leaves
  `1 - (0.1 + 0.05 x the level of its spells)` (`GetArmorCleavingMod`); the lesser stands. IgnoreAllArmor leaves none;
- its ResistanceModifier against its ResistanceModifierType, or the rending of its element at `skill / 160` from 1 to
  2.5, multiplies her resistance (`GetWeaponResistanceModifier`);
- its own IgnoreMagicResist and IgnoreMagicArmor, read beside its wielder's. The Lugians' weapons and rocks state both.
- Not read: a critical-strike or crippling-blow imbue (1 weapon of the 869), and the spells of a weapon's own book,
  which ACE casts on it as it is wielded.

**Its spells:** each spell's share of its attacks, through ACE's resist roll on her Magic Defense and her resistance.

- **One projectile of a cast strikes her** (`Incoming.OneProjectile`). ACE aims the first projectile at her and lays the
  others out beside it (`WorldObject.CalculateProjectileOrigins`, WorldObject_Magic.cs:1569-1672): with a spread angle
  each flies turned away by its own step of the angle (1796-1801); with none they fly side by side, the spell's padding
  apart, which is 0.5 m or more in every such spell of a creature's book and wider than her body's 0.48 m. The
  simulator counts one too. `AttackTiming`'s own mean still counts every projectile, for the live fight's lines.
  `TODO(rating-volley-rows)`: 24 spells stack rows behind one another, counted as one.
- Its size is the spell's range through her resistance; ACE's 5 % critical adds half the top.
- A void spell is resisted against the creature's Void Magic (skill 43, `Creature_Skills.GetCreatureSkill`): it was
  read as landing every time.

**An attack that passes her magic** (IgnoreMagicResist and IgnoreMagicArmor, of the creature or of its weapon):

- IgnoreMagicResist: no resistance of hers answers, protection or natural (`Creature.GetResistanceMod`,
  Creature_Properties.cs:100-107), and her body armour is taken off (Monster_Melee.cs:428-439).
- IgnoreMagicArmor: the Impenetrability and the banes on her pieces are taken off (Monster_Melee.cs:501-516).
- Her sheet holds her armour level in four tables of damage type by body part (`HerSheet.ArmourLevels`): as she
  stands, with no armour magic, with no body armour, with neither. Both readers fill them from her pieces' own level
  and protection (`HerSheetFile`, `HerSheetLive`). A sheet with no levels read rates such a kind against no armour
  (`TODO(rating-ignore-magic-armour)`).
- Minion Leader (12681): 9.85 a second against no armour, 1.98 now, ACE 1.95. Tiatus Raider (8137): 0.79 a second
  with her magic counted against its Lugian weapons, 10.29 now, ACE 11.38 (`fight-sim matchup 8137 --explain`,
  2026-11-30).

**A hit of no damage type** (ACE's DamageType.Undef): a weapon that states no DamageType, or a body part of d_Type 0.
None of her pieces answers it: a piece's armour is its level times its protection against the type, and ACE reads 0
for a type it does not name (`Creature.GetResistance`, Monster_Melee.cs:535-560). Her body armour alone stands, and no
protection (`HerSheet.UntypedArmour`). `creature-arms.json` lists the 13 creature weenies with such a part
(`untyped_parts`); ACE picks the part by the swing, and the rating reads the untyped part when it leaves more of its
hit than the hardest typed one. Obsidian Chittick (22507), which throws a weapon of no type: 4.46 a second, ACE 4.72.

**A damage type outside the seven** (nether): no protection answers it, and the weakest of her seven armours stands in
(`TODO(rating-untyped-damage)`).

**Its debuffs on her** (`Incoming.Laid`; the spell's facts are `creature-arms.json`'s `spell_facts`):

- Read: a vulnerability to one of the seven damage types (her resistance times its value, unless the weapon's own cut
  is larger), an imperil (its value off her body armour), and a debuff of the defence its strikes are rolled against
  or of her Magic Defense.
- Each stands for the share of the fight it has landed by: `1 - (1 - exp(-n r T)) / (n r T)`, where `r` is its casts
  that land a second (its share of the attacks over the attack's seconds, times ACE's resist roll on her Magic
  Defense), `n` how many of the kind cast and `T` the fight's seconds. `RatedSpotHer.ForFight` rates a pack's
  debuffing kinds again over that pack's seconds.
- Asked with no fight, a debuff stands from the first second at the chance one cast lands: the safe side.
- Broodling (33515): 9.64 a second and a fight "won with heals"; the simulator loses 41.5 % of fights with one on her,
  and plays 24.43 a second with its three debuffs on her. The rating now loses that fight.
- Not read: a debuff of her attributes, her regeneration or her own magic; a debuff one kind lays on her on the hits
  of the pack's other kinds.

**Its life spells on her health:**

- a harm takes a whole number from its Boost to its Boost plus BoostVariance (`HandleCastSpell_Boost`,
  WorldObject_Magic.cs:485-491);
- a health drain takes its Proportion of her health as it stands, to its TransferCap (`HandleCastSpell_Transfer`,
  719-727): her full health is read, the most it takes;
- both pass her health-drain resistance, which is her natural resistance for a player with no rating
  (`Creature.GetResistanceMod`, Creature_Properties.cs:207-208). Harm Other IV on Qwinnie: 11 to 24 in the rating and
  in ACE (`fight-sim matchup 27137`).
- **A transfer is read by ACE's flags** (`HandleCastSpell_Transfer`, WorldObject_Magic.cs:697-747; `spell_facts`,
  `transfer_flags`): the source is the target unless the flags name the caster, and a drain is a transfer from the
  target to the caster. Her drain resistance answers a drain alone. A Health to Mana Other moves half her health into
  her own mana: nothing answers it, and the dats do not mark it resistable, so it always lands
  (`WorldObject.TryResistSpell`, 119-124; `spell_facts`, `resistable`). ACE takes no more than fills what the
  destination lacks; her whole mana is read as lacking, the most a cast takes. A spell it casts on itself is no hit on
  her.
- Small Shadow Child (8423): 0.005 a second before, 0.527 now; ACE plays 0.46 with 136 from each Health to Mana
  Other I (`fight-sim matchup 8423 --explain`, 2026-11-30). Eight of them are a fight the rating now refuses.
- **A life projectile** (Martyr's Hecatomb; 50 creature weenies) carries its DrainPercentage of the caster's health
  times its DamageRatio (WorldObject_Magic.cs:1822, SpellProjectile.cs:465-488), through her health-drain resistance;
  the caster's full health is read, the most a cast carries, and ACE's critical adds half.
- **A drain takes no more than its caster lacks** (WorldObject_Magic.cs:735-747). The simulator samples a creature's
  attacks with nobody hurting it, so there its health drain takes nothing (`fight-sim matchup 38144`: Drain Health Other
  VI lands 0 %). In a fight the creature she hits is hurt. The rating reads the most a cast takes: the safe side.

**Its own magic** (`TargetMagic.Of`, from the rates of `AttackTiming`). ACE casts a spell the dats mark SelfTargeted on
the creature itself (`Creature.CastSpell`, Monster_Magic.cs:277-286), and nothing resists it there.

- Its heals, and its transfers of its own stamina or mana to its health, are health a second she must take too, each
  at its mean and as if it were never at full health (`KindRating.With`).
- Her bolts meet its own protection, its raised Magic Defense and its Regeneration for the share of the kill they
  stand: all of it when no fight is given, and over a fight's seconds the mean of 1 - exp(-r t), r its casts of them
  a second (`TargetMagic.Standing`; `RatedSpotHer.ForFight`). The kill is the two kills, with and without, at those
  shares.
- **By the element of her bolt.** `r` counts the enchantments that bolt meets (`TargetMagic.BuffsPerSecondOn`): its
  protection against the bolt's element, and its Regeneration, Magic Defense, Focus and Self, which every bolt meets.
  Its protection against another element is nothing to that bolt. The Virindi Executor (9264) casts five protections
  and Magic Resistance on itself, 2.2 casts a minute of them in all; her fire bolt meets two of the six
  (`fight-sim matchup 9264`, 2026-12-01).
- **The ranking's kill of one** is rated over that kill's own seconds (`RatedSpotHer.Kill`). It was rated with the
  enchantments standing from the first second: 7.2 s for the Executor on Qwinnie's sheet at 87, where ACE's kill of a
  fresh one is 3.5 s (`kills.json` of the run `00bf4bd23042`); it now reads 3.6 s.
- Not read: its mana, which is rated as never running out (the safe side: its spells, its heals and its buffs at a
  fight's opening rate; `TODO(m6-creature-mana)`); a buff of its own attack; what it gains from a drain of her.

**The total** is the strikes that land a second at their mean, plus the spells.

**The sizes.** Each side carries the mean, the mean square and the largest hit that lands. The **p95 hit** is the size
95 hits in 100 that land stay at or under, strikes and spells together, from the mixture of every part's plain strike,
every part's critical and every spell.

**The spread of its hits is its cadence's** (`Incoming.Cadence`). ACE's monster swings on a cadence and each try lands
or not by a chance: a strike by the evade roll, a spell by the resist roll.

- **The cadence** is `AttackTiming`'s: an attack's animation, a delay drawn evenly from 0 to PowerupTime, then the next
  monster tick (`Monster_Melee.MeleeAttack`, Monster_Melee.cs:151-156; `Monster_Tick`, Monster_Tick.cs:10-34;
  Landblock.cs:454-462). `AttackTimings.TickMoments` gives the first three moments of those seconds;
  `AttackTiming.PeriodSpread` is their variance over the square of their mean, and `PeriodSkew` their third central
  moment over its cube.
- **A second of its hits** then has the cumulants of a sum over a renewal count. With y what one try takes (nothing when
  it does not land), l tries a second, c the spread and k the skew: the variance is `l (Var y + c E[y]^2)` and the third
  cumulant `l (k3(y) + 3 c E[y] Var y + (3 c^2 - k) E[y]^3)`.
- **Hits that came as they would** (a Poisson stream) are this at c = 1 and k = 2: the hits' rate times their mean
  square. A timing that is not derived, and a read built with no timing, keep that wider spread.
- **A strike of several hits** counts each hit as a try, on the attack's own spread.

**Its swing at the first second** (`Incoming.OpeningLoss`). A creature in reach attacks at once (`Creature.MeleeReady`,
Monster_Melee.cs:36-39), so over T seconds it makes `T / m + (1 + c) / 2` tries, m the mean seconds between two: the
renewal count of a stream begun with an arrival. A fight's loss holds `(1 + c) / 2` tries at a try's mean for each
creature beyond its damage a second times the fight's seconds. The simulator's fights begin the same way.
That counts the first hit as landing when its attack starts. ACE deals it at a frame of the
animation (`AttackTiming.HitDelaySeconds`), and an attack of several strikes deals them all. Only section 16 reads both.

**Its pace** is `CreaturePace.Speed` on its Run skill, its motion table's run and its scale. **Its wake reach** is its
own range (`Bestiary.OwnAwarenessMetres`).

**Which spawns a pack holds.** A spawn holds one outcome for the whole fight. `Incoming.SpawnVariance` is the variance
of a spawn's damage a second over the outcomes (and `SpawnThird` its third central moment); the hits' own spread
averages out over a fight's seconds and this one does not (section 4).

Not read, each a cause the accuracy check names beside a case (section 8):

- its mana running out, a buff of its own attack and what a drain of her gives it ("Its own magic");
- a dual wield's off hand and ACE's 1.2 dual-wield speed (`m6-attack-timing-approximate`);
- which body part a bare-handed swing uses (`Monster_Melee.GetAttackPart`): the rating reads the hardest;
- her missile defence modifiers, and a shield in the hand of one who casts.

## 4. A group

`GroupRating.Of(her, members, start, deathBar, trivialShare)` rates a fight against a group from her health and mana
at its start. One who swings fights on his stamina and heals with kits (section 16, "His fight").

- **The kill order** is `TargetSwitch`'s: the kinds go by damage a second on her over seconds to kill, the largest
  first; one her bolts do nothing to goes last. The rating orders by `TargetSwitch.Decide`'s own inequality without
  building its log lines, and `GroupRatingTests` proves the order is `TargetSwitch.KillOrder`'s, pick by pick.
- **The health lost** is the weighted-completion sum: each creature hits her from the start until the second it dies,
  so the loss is the sum of each one's damage a second times that second. The variance is the same sum over each one's
  variance a second, and two spreads more:
  - **her kill's seconds.** Each hit of a kill waits a geometric number of casts for one that is made and not
    resisted, and the hits a kill takes spread with their sizes (`BoltRating.SecondsVariance`,
    `KindRating.HitsAndSpread`); the opener waits the same way. Every creature still alive hits her through those
    seconds: the variance of a kill's seconds times the square of their damage a second;
  - **what each spawn rolled** (`Incoming.SpawnVariance`): the variance of its damage a second times the square of
    the second it dies at.
- **The death tail** is the chance the loss reaches her retreat line: the summed hits against her health above the
  line plus her regeneration over the fight. The hits come on each creature's cadence (section 3), and the tail is a
  gamma distribution fitted to the sum's mean, variance and third cumulant (`TailMath.SkewedTail`). A normal tail
  leaves the skew of a few large hits out.
- **Her mana over the fight** is the bar she starts with and her regeneration less her upkeep over its seconds (`HerSheet.ManaNetRegen`, section 1), less the kills'.
- **Her presses inside the fight** (`SessionStart.PressSeconds`). The mana the kills and the heals take beyond the bar
  she starts with she presses for in the fight. First the stamina bar she holds (`FightStart.StaminaShare`), from the
  pool of one bar (`RestMana.PoolMana`): the press that nets the most from the stamina she holds
  (`ManaOrder.BestNetLevel`), again and again until none nets, each at its cast chance and its mean cost after her own
  Mana Conversion. Past the bar, the dance at its rate (`RestMana.PressesPerSecond`, "Her rest" in section 1) when the
  dance casts Revitalize Self. The fight's vitals policy casts it "for the press after it"
  (`VitalsPolicy.RevitalizeFeedsWhy`), and so do the simulator's fights. `fight-sim matchup 14800 --her Qwinnie`
  (`cache/m6/b31-scarabs/sim-q-14800.txt`) plays 1.74 Revitalize Self a fight with two Crystal Golems and 7.62 with
  four, and none of 2,000 fights at one to four runs out of mana. Live, `cache/m6/sprint/run-fresh-m6r7o/step3-levelup.log`
  at 02:00:45.067 shows one in a fight against four, mana 379 of 427, stamina 146 of 392. No kill comes nearer while
  she presses: every creature of the group is taken as alive through those seconds (the safe side), and what they take
  in them is health her heals must give back. Her regeneration over those seconds is not counted (the safe side). A
  sheet with no press that nets and no dance does not pay, and the fight is lost. Each press is one more cast begun at
  the emergency's line, and the played fight casts them before its first kill.
- **Her drinks are not counted.** The simulator's fight plays no potion (its `matchup` lists "health and mana potions"
  among what it does not play). Her kit holds none while the dance pays: the drinks rule sells them
  (`cache/m6/sprint/run-fresh-m6r7p/step3-levelup.log` at 05:05:04.897, "no potion is bought or kept, and those held
  are sold"). A fight lost for mana says so in its reason (`GroupRating.ManaReason`).
- **A kind ACE lets nobody attack** (the bestiary's `attackable`) is no kill. One ACE wakes by its TargetingTactic
  fights her and the fight is lost; another never fights and is left out.
- **The heals her mana pays.** A cast gives its mean heal and costs its seconds, in which every creature still hits
  her and no kill comes nearer (the safe side). She heals whatever the fight takes beyond her health above the
  emergency's safe line. Her mana must pay the heals of the loss only the bar's share of fights exceed, not of the
  mean one.
- **The burst between two heals.** The fight casts a bolt while her health is at or over the emergency's line
  (`FightEmergency.Line` at the fight's own options: the larger of 60 % of her health and three heal casts of their
  damage plus 10 %, cut to 85 %) and heals under it. So the least she holds as a bolt starts is the line, and she dies
  when the hits of that bolt's seconds and of the heal after it reach the line. Every bolt of the fight is one such
  chance, with the creatures alive at it; the sum is her chance of dying with heals. Taking every bolt as started at
  the line is the worst case. A heal that is not cast adds its seconds again: the window is summed over the heals in
  a row at the heal's cast chance, and what each spawn rolled lasts the whole window.
- **The fight with her heals, played** (`HealedFight`). A fight the worst case refuses is played cast by cast from
  her health at its start, and the smaller of the two chances stands. Her health is counted in 64 steps, and each
  cast moves the chance of every step:
  - **The rule is the fight's own,** in the fight's order (`FightScenario.Choose`, as the simulator's `InFightRules`
    plays it): the emergency, then the vitals policy's health drains, then the bolt.
  - **The emergency** (`FightEmergency.Wanted`): once her health has fallen under its line she heals until she is
    back at the safe line (85 %). Each cast is the fight's own pick (`HealPick.ChooseNow`): Heal Self against each
    Drain Health Other level at its source, by the health a landed cast gives her a second; a level after the first
    is offered only when its cast fits the seconds her health lasts (`FightScenario.EmergencySecondsMargin`). Twelve
    such casts in a row that do not bring her to the safe line are a fight not won.
  - **The vitals policy** (`VitalsPolicy.Decide` on the ladder's lines, called and not copied): over the emergency's
    line a health drain goes when the policy sends one, under its health floor or when its whole give fits. Its facts
    are filled as the fight fills them. Three are read at their least: the biggest hit she has taken is 0 (it is not
    one of the chain's states), her mana and stamina are full (the group's rating pays her casts), and the seconds a
    kill are not measured. Thirty-two casts in a row before one bolt are a fight not won.
  - **A drain's source** is the fullest creature a drain takes from (`FightEmergency.Fullest`, `DrainResist.Of`).
    The creatures she has not turned to yet are equally full, so the source is the one of them a drain takes the
    least from, and her target alone once it is the last. What her drains have taken is spread evenly over those
    still waiting, as the fullest is each drain's source. A drain lands at its cast chance times the source's failing
    its resist (`ResistRoll.LandChance` on her Life Magic and its Magic Defense, with what it casts on itself), and
    gives ACE's transfer of the source's health (`BuffStatMods.Transfer`), cut to what she is missing.
  - **What a drain takes from a creature shortens no kill** in the chain: the safe side.
  - **The line is read as the fight reads it:** from the damage it has measured, a plain mean over its last ten
    seconds (`RecentHits.AverageSeconds`). In a fight's first ten seconds that is the elapsed share of what the pack
    does, so the line starts at its floor of 60 %. Her heals' seconds are not on that clock, the safe side. The
    line's own cast seconds are read as her Heal Self's; the fight's are its seed of 1 s until an emergency cast
    lands, then the mean of those that landed (`FightEmergency.CastSeconds`): `TODO(rating-emergency-cast-seconds)`,
    section 8.
  - **The hits of a cast's seconds** are the creatures' alive at it, by the same fitted distribution as the tail
    (`TailMath.SkewedUpper`), rounded to the nearest step. A kill takes its mean casts.
  - **Their debuffs stand from the first second** (`Incoming.LaidPerSecond`): the share of a fight a debuff stands for
    is a mean, and her last casts at a kind meet all of it. Lorfne the Unhinged (38145) takes 6.8 a second from her
    fresh and 20.4 with its imperil and vulnerabilities on her (`fight-sim matchup 38145`, `rate-check --weenie 38145`).
  - **What each spawn rolled** lasts the fight: it is played at seven paces of the pack's damage a second, from the
    mean to three standard deviations of the spawns' rolls over it. A harder pace never kills her less, so each
    stretch between two paces is read at its harder end, and past the hardest she is taken as dead.
  - **Not played when one hit can kill her from the line's floor:** a hit of theirs, with their debuffs on her, of
    60 % of her health or more. Her death is then one hit and not a sum, at that hit's rate over the fight's real
    seconds, which the chain's mean casts do not give (`TODO(rating-drain-heals)`). One Radiant
    Blood Scout (38632) is 41 s of her casts in the rating and 114 s in the simulator, with 47 heals and drains
    (`fight-sim matchup 38632`, 2026-12-01). The worst case stands for such a fight.
  - **Not in it:** her presses and stamina drains (the simulator's fight casts them between bolts), the spread of a
    kill's casts (a kill takes its mean casts), and the roll of a heal (a cast gives its mean).

**The verdict:**

| Verdict | When |
|---|---|
| lose | One of them cannot be killed; or her mana and her presses do not pay the kills; or she starts at or under her retreat line; or the fight is not clean and `LosingRace` reads its first moment as lost; or a heal gives less than they take in its seconds; or her mana does not pay the heals; or the chance of a burst between two heals is over the bar. |
| trivial | The trivial judge says so over the fight's seconds (section 5). |
| win clean | The tail is at or under the bar with no heal. |
| win with heals | Her mana pays the heals, and the chance of a burst between two heals is at or under the bar. |

`LosingRace` is asked with no trend, and only of a fight that is not won clean. It reads every creature's damage as
lasting the whole fight, so of a fight the sum calls clean it would say nothing the sum does not.

The bar is the caller's (`SpotHer.DeathBar` for the spot ranking). Not counted: her drinks, her drains outside the
played fight, the stamina her presses find already spent, and creatures that join a fight under way. For 10 Olthoi Swarm Soldiers the
loss is 640 health with a spread of 77, and her chance of dying 0.14 % (`rate-check --pack "23989x4,46279x6"`,
2026-11-30 23:48 UTC); today's simulator on the same sheet loses none of 1,000 fights (section 8).

**The train test** (ruling 5), `GroupRating.TrainStillWon`: the creatures following her are fought at the far end from
what the run leaves of her. One she outruns hits her until she has opened its wake reach; one that keeps her pace, or
whose pace is not known, hits her the whole way. She runs on while that fight is won.

**The fight at a walk's goal**, `GroupRating.AtGoal`: the creatures still on her when she arrives, together with what
is known to stand at the goal, from what the walk leaves of her health and mana. The trivial judge asks it (section 5).
With nothing arriving with her there is no fight, and what stands at the goal alone is not this call's to rate.

## 5. Trivial

`Trivial` is the owner's test (ruling 1): a creature or a group is trivial when its damage on her, every hit that lands
taken at the p95 size, stays under a cutoff share of her maximum health.

- **The cutoff is 5 % of her maximum health**, the default of `--rating-trivial-share` (`Trivial.DefaultShare`). The
  owner picked it on 2026-11-30 from the history table of section 9.
- **In a fight** (`Trivial.Judge`) the damage is `hits that land a second x the p95 hit x the fight's seconds`.
- **On a walk** (`Trivial.OnWalk`) each creature on her is counted until she has outrun it
  (`Trivial.ExposureSeconds`): the seconds that open its wake reach at the difference of their speeds. One that keeps
  her pace, or whose pace is not known, is on her the whole walk.
- **A creature still on her when she arrives is judged as the fight she has there** (the owner, 2026-11-30). Its
  exposure does not end at arrival. `GroupRating.AtGoal` rates those followers together, with what is known to stand
  at the goal, from what the walk leaves of her. That fight's damage at the p95 hit over its seconds is added to the
  walk's, and the sum is what the cutoff is compared with. A fight at the goal that is not won is never trivial.
- A blocker or a hunted creature is never trivial.
- A caller that gives no cutoff gets the share and no verdict (`Trivial.NotAsked`): the spot ranking and the history
  table read it so.

The fight at the goal counts every creature for all of its seconds, not until its own death, as the group verdict's
trivial read does (section 4): the safe side.

## 6. The ground rating

`RatedSpotHer.Of` hands the spot ranking (`SpotRanking`, [dungeon-maps.md](dungeon-maps.md)) the record it already
reads, `SpotHer`, filled by the rating in place of the simulator's `kills.json` and `packs.json`. One figure of it is the
rating's alone: `SpotKill.ApproachPauseSeconds`, the pause of one who has to walk to a creature. It is 0 for a bolt.

| The ranking reads | The rating gives |
|---|---|
| a kind's experience, seconds and mana a kill | `KindRating.With`'s best line over that kill's own seconds (section 3, "Its own magic") |
| her reach and the bolt's speed | ACE's cast range of that bolt at her War Magic's start level plus ranks (`FightScenario.CastRange`), and the bolt's row (`WarProjectileRows`) |
| her health lost a kill with one on her | `Incoming.PerSecond` times the seconds a kill |
| her death chance with one to six of a kind on her | `GroupRating.Of` from the pull's lines ("A session on a ground", below) with no retreat line, at the ranking's bar: the chance with the heals her mana pays, and 1 for a fight the rating calls lost |
| a mixed pack's death chance, or a pack of more than six | the same, rated when the ranking asks: `SpotHer.PackDeaths` answers every key whose kinds are rated, so no pack is left for a second round |
| a pack's death chance at a pull a place left her idle seconds to wait for | `SpotHer.PackDeathAfterIdle`: the same fight from `SessionStart.AfterIdle` ("A session on a ground"). The simulator's files hold none |
| her health back a second and its mana a point | her Heal Self (`HerSheet.Heal`) |
| her mana back a second at rest | her regeneration and her stamina dance less her upkeep (`HerSheet.RestManaPerSecond`, section 1) |
| a kind's death animation | the dats: its motion table's Ready to Dead (`RatedSpotHer.DeathAnimations`) |

For one who swings the same rows hold his walk to a creature and his stamina ("On a ground", section 16).

`RatedBody` is who she is beside her fight numbers: her name and level, her Run and Jump, her War Magic's start level
plus ranks and her portal quests. `RatedBody.FromSheetJson` reads them from a `sheet.json`.

What the rating cannot tell the ranking, the caller may (`RatedSpotOptions`):

- **Her mana back a second at rest**, in place of the sheet's own.

Which kinds ACE lets be attacked is the bestiary's own column (`attackable`, PropertyBool 19): such a kind has no
fight numbers, and it fights her unharmed when it has a TargetingTactic.

**A session on a ground** (`SessionStart`, `SpotRanking`). A ground is hunted pull after pull, so a ranked fight is not
rated from full bars.

- **A fight starts at the pull's lines.** Between two pulls her fight rests and heals her to the vitals policy's pull
  lines and no further (`FightScenario.PolicyPullRule`: `VitalsPolicy.Lines`, with `ToFloors`): the mana floor and one
  kill's short, and a health within one health drain of full, never under the emergency's line. Dora's log reads them
  at 01:44:38 UTC on 2026-12-01: mana 128 of 288, health 119 of 169. `SessionStart.AtPullLines` fills the policy's
  facts as the fight fills them at rest and calls the policy; a pack takes the least lines of the kinds she may shoot
  first.
- **With no stamina counted at the lines.** The pull's rule holds her to no stamina line (`StaminaPercent` 0; her log:
  "stamina none"), so a session that keeps pulling ends with the bar pressed down: at 02:15:05 UTC she fought at mana 18
  of 288 and stamina 13 of 263. A fight at the lines is paid from the pull's mana and her regeneration less her upkeep
  alone (`FightStart.StaminaShare` 0). A fight asked from full bars presses from the whole bar (section 4).
- **Her Mana Conversion is the sheet's.** A sheet with the skill untrained holds none, and every cast of the dance costs
  its base: Dora at 30 rests at 2.75 mana a second untrained and 8.1 with the trained skill of her level 70 save
  (`kills.json` of the spots verb on each sheet, `mana_per_s`).
- **The slots that notice her come back whether she is ready or not** (`SpotRanking`, a stand's last test). She gets a
  kill's mana back with a pack on her: with the hardest pack the place brings at once on her (where she stands, and
  every mix a shot can bring), a second of her rest nets its mana less what healing that pack's damage takes. Her time
  on the kills of the slots that notice her, each with that recovery, is summed at their return times. When it is more
  than the hour holds they return faster than she kills them from such a pack: it only grows, and the place is not one
  she survives. A round's stops are stands, so the test holds for them.
- **The idle a place leaves her** (`SessionStart.AfterIdle`, `SpotRanking`'s `IdleSecondsAKill`). A place whose slots
  come back slower than she kills them leaves her waiting, and what she regenerates meanwhile she holds at the next pull.
  - *The seconds.* Her hour at a place less her time on every slot in a clear line she can kill (its casts, its rest and
    what lies between two kills), over the kills of that hour. Every such slot is counted, one whose shot is then
    refused too: fewer kills leave her more idle, so the figure is the least. A pull holds one kill at the least, so a
    pull has had that long.
  - *What they give.* Her rest goes to the pull's lines and no further (`GroundPullRest.ToFloors`, which `FightScenario.PolicyPullRule` sets), and with
    nothing to shoot she casts nothing, so above the lines she has her regeneration alone, as the sheet holds it: her
    health's, her mana's less her upkeep, and her stamina's from the empty bar a hard fight leaves. A pull starts at the
    lines plus those, never over full bars and never under the lines. The stamina is what her presses inside the next
    fight take their mana from (section 4).
  - *Which packs.* The packs her shots bring at a place (every mix that can be on her at once) are judged after the
    place's idle. The pack that notices her where she stands, and every pack of her walk in, are judged at the lines:
    she arrives there from a walk, not from a wait.
  - *A round* leaves her idle only while she walks: its walking seconds over its kills. A stop that was judged after
    more idle than that is judged again after the round's (`StandAfter`), and the round is figured with the slots it
    then holds.
  - *One pack is rated once a whole second of idle,* cut to the seconds that fill her bars (`RatedPacks.AfterIdle`).
- **Not read:** `TODO(rating-session-low-bar)`. Her dance is rated at the levels a full enough bar casts: live, Dora
  pressed levels I and II from a bar that could not pay level V (section 8, "Where her mana went").
  `TODO(rating-session-entry)`: the first pack of a walk in is rated at the lines, and she enters above them.

**Asking for it:**

- `pwsh -File tools\dungeon-fit.ps1 -Her <name> -Rating` ranks every dungeon with the rating: the kills and packs
  steps are not run ([dungeon-fit.md](dungeon-fit.md), "Running it").
- `world walk spots --rating-sheet=<sheet.json> --dat-dir=<dats>` is the verb under it (`SpotRated`).

## 7. Cost

Measured by `KindRatingTests.Every_kind_of_the_bestiary_is_rated_against_one_sheet_in_under_a_second` (`Tier=Timing`),
2026-11-30, a Debug build beside other work, 7,848 kinds against a sheet of 42 bolts:

| Pass | Her bolts on every kind | Every kind's damage on her |
|---|---|---|
| first (deriving each kind's attack times from the dats) | 184 ms | 473 ms |
| after | 155 ms | 65 ms |

A fight the worst case refuses is played cast by cast (section 4): 2.1 ms a pack over a run's 37,858 packs with her drains played, measured 2026-12-01 (section 8, "Her drains in the played fight").

For the ranking (`rate-check`, a Release build at BelowNormal, 2026-11-30 17:46 UTC, the report of section 8), on the
run `<repo>\cache\dungeon-fit\runs\Qwinnie\8541812c42f7`:

| What | The rating | The simulator, in that run (its `manifest.json`) |
|---|---|---|
| her numbers against the run's 3,406 kinds, death chances with one to six on her in | 99 ms | 598 s (the kills step, 4 processes) |
| the run's 25,714 packs | 84 ms | 2,559 s (the packs steps, 4 processes) |
| every dungeon ranked (1,066 maps, 8 threads) | 10.8 s, in one round | 246 s (ten rounds, 4 threads) |

`tools\dungeon-fit.ps1 -Her Qwinnie -HerSheet <that run's sheet.json> -Rating` took 51 s in all on 2026-11-30 (20 s
building the world walk, 2 s the sheet, 28 s the ranking on 4 threads, the rating itself 0.7 s), against that run's
4,646 s, 1,236 s of which built the maps.

## 8. Accuracy

The bar is ruling 8: ±10 % on the seconds a kill, ±15 % on the damage taken a second, never worse than the simulator,
on kinds fought at least 20 times live.

**The first fixture** (`KindRatingTests`, `IncomingTests`): the level 81 sheet on the Nubilous Golem (23082) beside
`pwsh -File tools\fight-sim.ps1 matchup "Nubilous Golem" --explain --her-sheet <repo>\cache\dungeon-fit\runs\Qwinnie\cf796d6a0ea7\sheet.json`
(2026-11-30).

| What | Rating | Simulator |
|---|---|---|
| Alset's Coil: a cast, casts, seconds, mana a kill | 166.4, 2.08, 6.99, 18.3 | 166.4, 2.05, 6.9, 18.3 |
| Lightning Bolt VI | 141.6, 2.44, 8.05, 12.7 | 142.0, 2.45, 8.1, 12.8 |
| Frost Bolt VI | 120.4, 2.87, 9.46, 14.9 | 120.4, 2.87, 9.4, 14.7 |
| Force Bolt VI | 14.2, 21.09, 69.5, 109.4 | 14.2, 20.98, 69.2, 109.1 |
| Its strikes a minute, and those that land | 15.1, 5.2 | 15.9, 5.4 |
| Its mean strike that lands | 1.75 | 1.7 |
| Its damage a second: strikes, spells, all | 0.150, 0.019, 0.169 | 0.16, 0.02, 0.17 |
| The same on the sheet of 2026-11-17 (`DerivedIncomingTests`) | 1.546 | 1.53 |

The Golem's three numbers that disagreed (the client 4.3 a second each, the simulator 0.8 to 1.5, her hits 3.6 a second
for a pack, live 2026-11-17 10:42:05 UTC) are one creature on three different hers:

- the simulator's was her sheet with the buff bot's protections on;
- the client's 4.3 was every strike and spell landing with those buffs lapsed;
- the live 3.6 was one hit of 36 in the guard's 10 s window, 2.4 s after five golems woke. A Lightning Bolt IV's plain
  top through the bot's protection is 105 x 0.35 = 36.75.

**The check** is `rate-check`, a verb of the fight simulator ([fight-sim.md](fight-sim.md), "Commands"): ACE's own
functions and the rating in one process, on one pinned dungeon-fit run. Every number below is from one run of it:

```powershell
pwsh -File tools\fight-sim.ps1 rate-check --run-dir <repo>\cache\dungeon-fit\runs\Qwinnie\8541812c42f7 --kinds 1629,22593 `
    --live-run <repo>\.claude\worktrees\m6-one-rfw\cache\dora\barracks-40-a --live-sheet <repo>\cache\rating\dora\dora-after-barracks-40-a.sheet.json
```

- **When:** 2026-11-30 17:46 UTC, 62 s. The report is `<repo>\cache\rating\check-20261130T174616Z.md`, with every
  unsafe case of L2 in `check-20261130T174616Z-unsafe.tsv` beside it.
- **The run** is the newest of Qwinnie's whose `run.json` held the simulator code of the time (fight code `4ed88e00`,
  model `healed-200`, her numbers of 15:34 UTC): level 82, 3,406 kinds (2,343 fought, 996 ACE does not let be
  attacked, 58 the simulator could not fight), 25,714 packs, the ranking at level 82.
- **Drift.** That run's `kills.json` was fought on a her a save later than its `sheet.json` (Run 356 against 340,
  health 275 against 273): dungeon-fit reads the shard for the sheet and again in each kills worker. The rows against
  `kills.json` hold up to that; the rows "in this process" are on the sheet file exactly.
- **An error** is the rating's number less the other's, over the other's. The sampled rows are 40 kinds spread over
  the kinds fought, 1,000 fights of 60 s each.
- **Her side again.** The rows marked (18:16) are from the same command run at 18:16 UTC, after her cast seconds, her
  whole book and her rest were read (`check-20261130T181657Z.md`, 52 s). Her sheet then holds 78 bolts and 37
  vulnerabilities, where it held 42 and 7.

| Level | What | Kinds | Median error | p90 error | Worst kinds | Simulator's own noise |
|---|---|---|---|---|---|---|
| L0 | her cast chance; the kind's resistance by element; the experience a kill; her armour by damage type and body part; her resistance | 50; 16,401; 2,343; 63; 7 pairs | 0.0 % | 0.0 % | none: the largest is 0.0 % | exact |
| L0 | her land chance, the kind's health and Magic Defense | 2,343 | 0.0 % | 0.0 % | the bestiary's row is not ACE's for 8 kinds: six Acolytes (34295 to 34297, 87673 to 87675: health 230 against 250), Master of Wind (87649) and Tanada Nanjou Shou-jen (34014: Magic Defense 381 against 388) | exact |
| L0 | her cast seconds (18:16) | 116 spells | 0.0 % | 0.0 % | none: the largest is 0.0 % | exact |
| L0 | her mean hit by element | 279 pairs | 0.2 % | 0.6 % | +2.5 % (Ilservian's Flame on Tikchti 38385) | a mean of 4,000 casts |
| L0 | the kind's hit chance | 2,085 (258 more have no attack skill read: every strike lands) | 0.0 % | 0.7 % | 435 kinds are over 0.5 % off; Drudge Aviator (30648) 0.999 against ACE's 0.024, Cultist High Priest (189) 0.996 against 0.037 | exact |
| L0 | the kind's strikes a second; its mean strike that lands; its damage a second on her | 41; 38; 42 sampled | 6.2 %; 8.7 %; 10.4 % | 23.5 %; 77.2 %; 87.7 % | Brigand (11500) 0.49 strikes a second against 0.79; Glogluuk (28382) a mean strike of 9.8 against 3.0; Umbral Soldier (33167) 19.9 a second against 4.6 | a second seed moves the damage a second 0.9 % (largest 5.9 %) |
| L1 | seconds a kill, the same spell with no opener, kinds the simulator kills within 60 s (18:16) | 1,558 | 0.8 % | 3.6 % | 99.8 % are within 10 %; the rating holds a line for the simulator's spell on 2,315 of 2,319 kinds | 0.2 % (largest 1.5 %) |
| L1 | the same, against this process's simulator on the sheet itself (18:16) | 41 sampled | 0.5 % | 3.1 % | 8.1 % | the same |
| L1 | mana a kill, the same spell (18:16) | 1,558 | 2.2 % | 5.4 % | | 1.0 % (largest 5.1 %) |
| L1 | seconds a kill, the rating's own spell with no opener against the simulator's (18:16) | 1,558 | 0.8 % | 3.8 % | 99.4 % are within 10 %; the same spell for 749; a bolt and the arc of its level are equal in the rating, and the bolt stands | |
| L1 | mana a kill, the same (18:16) | 1,558 | 2.2 % | 5.6 % | | |
| L1 | her land chance | 2,319 | 0.6 % | 5.2 % | 0.0 % on the sheet itself (23 sampled): the rest is the drift | exact |
| L1 | seconds a kill, the rating's line with its opener against the simulator's spell (18:16) | 1,558 | 1.1 % | 18.9 % | the rating opens with a vulnerability where that is faster; the simulator's kill does not | |
| L1 | mana a kill, the same (18:16) | 1,558 | 2.7 % | 21.1 % | | |
| L1 | health lost a kill with one on her | 586 (the simulator's over half a point) | 22.0 % | 116.0 % | Sickly Maggot (46436) and Giant Maggot (46410): 119 a second from spells in the rating, losses of 5,567 and 4,269 against 254 and 202 | 1.8 % (largest 10.8 %) |
| L1 | health a second with one on her | 36 sampled | 10.4 % | 93.0 % | as L0's damage a second | 0.9 % (largest 5.9 %) |
| L2 | the most of one kind she survives at once | 2,352 | the same for 1,716 | fewer for 241 (the safe side) | **more for 395 (unsafe)**: Tiatus Raider (8137) six against the simulator's one, The Black Breath (8583) six against one | not measured |
| L2 | the run's packs, safe or not | 25,714 | the same for 22,484 | the rating refuses 1,240 the simulator wins | **1,990 it calls safe that the simulator does not** | not measured |
| L3 | the grounds, the rating as it stands (18:16) | 389 open and paying in `fit.tsv` | 387 shared, 3 more; Spearman 0.971 | 6 of the top 10 shared | XP an hour 0.8 % under (median; 2.1 % in size) | |
| L3 | the grounds, the rating given the simulator's mana a second at rest (38.01 against the rating's 35.85) (18:16) | the same | 387 shared; Spearman 0.971 | 6 of the top 10 shared | XP an hour 0.6 % under (median; 2.0 % in size) | |
| L3 | the grounds before her rest was read (17:46: her regeneration's 0.43 a second) | the same | 387 shared; Spearman 0.940 | 3 of the top 10 shared | XP an hour 45.3 % under (median) | |
| L4 | live, the climbs' logs on the sheet nearest her level (below) | 12 kinds on a ground, 20 kills or more | seconds a kill within 10 % for 6 | damage taken a second within 15 % for 8 | 3 further from live than the simulator | |
| L5 | live, Dora at the Tusker Barracks (below) | 1 kind, 73 kills | | | | |

At 18:16 the L2 rows read: the most of one kind the same for 1,723, fewer for 255, more for 374; the packs the same for 22,478, 1,388 refused that the simulator wins, 1,848 called safe that it does not.

**L4, the climbs' logs.** `pwsh -File tools\fight-sim.ps1 climb-check` reads each cycle of a climb (its
`[ladder] at=cycle` line: the ground, her level, the kills, the seconds and the seconds of them walked and rested) and
its fight lines as L5 reads a run, and sets each kind on a ground beside the rating and the simulator's `kills.json`
on the sheet nearest her level in that cycle. That sheet is not her sheet of that hour, which is L4's own error; only
a sheet that records her save is used (`HerSheetFile.NoSaveTodo`), and the oldest of those is level 72. Qwinnie's six
climbs (levels 54 to 85) and Dora's runs, 2026-11-30 21:44 UTC, `<repo>\cache\rating\climb-check-20261130T214447Z.md`:

| Ground and her levels | Sheet | Kills | Kills an hour, net of walk and rest | Kind | Seconds a kill: live, rating, simulator | Damage a second: live, rating, simulator | The bar |
|---|---|---|---|---|---|---|---|
| Tusker Armory, 54 to 73 | 72 | 2,321 | 156 | Armored Tusker | 8.8, 10.6 (+21.4 %), 10.7 (+22.5 %) | 1.34, 1.52 (+13.0 %), 1.84 (+37.2 %) | seconds missed |
| | | | | Nubilous Golem | 8.1, 7.0 (-12.8 %), 6.9 (-14.4 %) | 0.31, 0.27 (-14.6 %), 0.57 (+81.9 %) | seconds missed |
| | | | | Cursed Wisp (21 kills) | 5.5, 7.4 (+33.3 %), 7.4 (+33.2 %) | 0.52, 0.96 (+84.4 %), 1.42 (+172.5 %) | both missed |
| Tusker Barracks, 57 to 73 | 72 | 1,156 | 289 | Tusker Guard | 7.3, 9.6 (+30.7 %), 9.7 (+32.8 %) | 0.95, 0.89 (-5.8 %), 1.07 (+13.2 %) | seconds missed |
| Tusker Armory, 74 to 77 | 75 | 1,999 | 249 | Armored Tusker | 8.1, 8.5 (+5.2 %), 6.4 (-21.6 %) | 1.40, 1.76 (+26.0 %), 2.26 (+61.7 %) | damage missed |
| Tusker Armory, 78 to 80 | 80, two saves | 740 and 1,012 | 261 and 254 | Armored Tusker | 8.2, 8.2 (-0.5 %), 6.0 (-26.8 %); 7.9, 8.2 (+3.7 %), 6.0 (-23.7 %) | 1.14, 1.06 (-6.5 %), 1.34 (+18.1 %); 1.82, 1.06 (-41.6 %), 1.34 (-26.3 %) | met; damage missed |
| Tusker Armory, 81 | 81 | 165 | 215 | Armored Tusker | 7.8, 8.2 (+4.2 %), 6.0 (-23.2 %) | 1.86, 1.27 (-31.9 %), 1.60 (-13.8 %) | damage missed |
| Tusker Armory, 82, and 82 to 85 | 82, two saves | 283 and 1,634 | 276 and 269 | Armored Tusker | 7.7, 8.2 (+6.4 %), 6.0 (-21.6 % and -21.7 %) | 1.34 and 1.32, 1.21 (-10.1 % and -8.6 %), 1.56 (+16.0 %) | met |
| Tusker Barracks, Dora at 40 and 41 | her own | 145 and 108 | 99 and 118 | Tusker Guard | 14.0 and 15.1, 17.6 (+25.8 % and +16.1 %), no file | 1.58 and 1.54, 1.56 and 1.55 (-1.8 % and +0.9 %), no file | seconds missed |

- **Seconds a kill** are met on Qwinnie's sheets within three levels of her (74 to 85): -0.5 % to +6.4 %. Dora's own
  sheets miss by +16.1 % and +25.8 %, as L5 found. The level 72 sheet stands for levels 54 to 73, and both models are
  21 % to 33 % slower than live on it for the Tuskers.
- **Damage taken a second** is missed three times on a near sheet: +26.0 % at 74 to 77, and -41.6 % and -31.9 % in the
  cycles at 78 to 81 where live reads 1.82 and 1.86 a second against 1.14 to 1.40 in the others. What differed in
  those cycles is not known yet: `climb-check` over those cycles alone, with the crowd on her as L5 splits it.
- **A kill line names no weenie class.** A name with several classes (Armored Tusker 11540 and 22611) is rated as the
  mean over the classes the log names.
- **Kills an hour** are the ladder's kills over its seconds less its walk and rest seconds. Her casts at the creatures
  that died are 45 % to 60 % of those seconds on Qwinnie's grounds; the ground's rated kills an hour (`SpotRanking`)
  is not set beside it yet.

**L5, the live run.** Dora at level 41 hunted the Tusker Barracks for 30 minutes
(`<repo>\.claude\worktrees\m6-one-rfw\cache\dora\barracks-40-a\game-logs\lifestone.log`, 16:29 to 17:12 UTC). Her
desk sheets are not in `sheet.json` form, so her sheet is the shard's save after that run, written by
`tools\fight-sim.ps1 sheet --her Dora --sheet-file` and read by the client's own reader: War Magic 287, as the log's fight
states it, and Life Magic 287. She fought one kind, the Tusker Guard, 73 times, casting Flame Bolt V after Fire
Vulnerability Other V.

| Tusker Guard (1629), 73 kills | Live | Rating | Error | Simulator | Error |
|---|---|---|---|---|---|
| seconds a kill (her casts at it) (18:16) | 13.6 | 13.6 | -0.2 % | 13.5 | -1.0 % |
| bolts a kill | 2.92 | 2.77 | -4.9 % | 2.74 | -6.0 % |
| damage taken a second, one on her | 1.48 | 1.55 | +5.1 % | 1.65 | +11.9 % |
| hits that land a second, one on her | 0.408 | 0.397 | -2.7 % | 0.422 | +3.5 % |
| the mean hit that lands | 3.82 | 3.91 | +2.3 % | 3.92 | +2.4 % |

- **Against the bar** (ruling 8): seconds a kill is within 10 % and damage taken a second within 15 %, and both are
  nearer to live than the simulator's on weenie 1629. The three other Tusker Guard weenies (21525, 22592, 22593) rate
  the same -0.2 %; the simulator's sample of each is -0.2 %, -0.3 % and -0.1 %, a spread inside its own noise (0.2 %
  median between two seeds).
- **The opener** is now ACE's 3.30 s in the rating (it was 3.73 s, and the seconds a kill 14.1); live it took 4.85 s
  from its try to its proof.
- **How it was read.** A kill's seconds are the seconds of her casts at that creature, each from its `try` line to her
  next cast's, to the kill, or to the loot step or walk the fight began instead. Damage a second is one creature's: the `hit:` lines' damage over the attacker-seconds the
  fight's `vitals policy` lines read (923 s of read fight, 1,585 attacker-seconds, 647 of her 954 hits).
- **The line she cast is her sheet's** since her whole book is read: Flame Bolt V behind Fire Vulnerability Other V.
  It is not the rating's own line for her. Dora's book holds 321 War Magic spells of one projectile, creature spells
  among them, and the two that do the most damage a second are both Arcane Death (2,000 to 2,500 a hit at a cast
  chance of 29 %): 15.4 s a kill. The rating reads her book as the simulator does; the live fight casts its own lines.

**L5 by the crowd on her** (2026-11-30, `<repo>\cache\rating\check-20261130T195726Z.md` for run A and
`check-20261130T195826Z.md` for run B, the same ground, kind and level:
`<repo>\.claude\worktrees\m6-one-rfw\cache\dora\barracks-40-b`). The crowd over a kill is the mean of the attackers
the fight's `vitals policy` line read as she began each cast at that creature. The rating is 13.6 s and the simulator
13.5 s for every row: neither has a crowd in a kill's seconds, and the logs show none.

| Seconds a kill, live | Run A: kills | live | rating | simulator | Run B: kills | live | rating | simulator |
|---|---|---|---|---|---|---|---|---|
| all | 73 | 13.6 | -0.2 % | -1.0 % | 65 | 14.3 | -5.2 % | -5.9 % |
| one on her | 37 | 13.0 | +4.5 % | +3.7 % | 19 | 15.0 | -9.4 % | -10.1 % |
| two on her | 22 | 14.7 | -7.3 % | -8.1 % | 18 | 13.5 | +0.8 % | 0.0 % |
| three and more on her | 13 | 13.3 | +1.8 % | +1.0 % | 27 | 14.2 | -4.1 % | -4.9 % |

- **The bar** is met in every crowd of at least 20 kills (A one and two, B three and more). In A with one on her the
  rating's 13.6 is 0.1 s further from live than the simulator's 13.5.
- **Run B first read 15.3 s** (-11.2 %). 63 s of that run were looting and walking counted as two casts' seconds: her
  vulnerability at a creature 39 m off with no line landed after 5.3 s, and her next cast came 65 s later, after the
  corpses. The check now ends a cast's seconds at the loot step or walk (`LiveLogReader`, `LiveLogTests`).
- **The opener is left out more in a crowd, and that costs no seconds.** It was left out of 14 of 73 kills in A and 25
  of 65 in B. The rule is the picker's (`FightPicker.Decide` on `FightDebuffs.Evaluate`): a vulnerability is cast when
  the bolts it saves on the health the target has left take longer than its own cast. 11 and 20 of those kills began
  after her own emergency Drain Health at that creature (the fullest in reach, `FightScenario.Drain`), so less health
  was left. Kills not opened took 12.2 s and 13.4 s, opened ones 13.9 s and 14.9 s.
- **Bolts a kill** rise with the opener's share alone: 2.73 and 2.93 opened (the rating 2.77), 3.71 and 4.04 not
  opened. 18 % of her bolts were answered by no damage in both runs, 16 % to 19 % in each crowd (the rating resists
  22 %).
- **Between her casts** nothing grows with the crowd: a bolt took 3.04, 3.07, 3.11 s in A and 3.18, 3.32, 3.15 s in B
  with one, two, three and more on her (the rating 3.36 s; a kill's last bolt ends at the kill). A vulnerability took
  4.55 s and 4.73 s against the rating's 3.30 s: about 1.0 s from the fight's try to her words and 3.87 s from her
  words to the proof, in both runs (`TODO(rating-opener-seconds)`). The two errors offset in the kill's seconds.
- **A defect of the fight's, not the rating's** (closed as `m6-dealt-by-name` in a6c8c14c6: her damage lines go to her cast's own target): the fight credits a damage line,
  which names no guid, to the nearest living creature of that name (`FightScenario.Emergency`,
  `NearestLivingCreatureNamed`). With several Tusker Guards near her, a bolt's hit on a farther one is taken off a
  nearer one, and the picker leaves the opener out of that one on a health it does not have. 4 kills in A and 9 in B
  began so; they took 15.5 s and 17.1 s (4.5 and 4.4 bolts) against 13.5 s and 13.9 s for the others: 0.11 s and
  0.45 s a kill over the run. The rating's bolt alone on a full Tusker Guard is 17.1 s.
- **No crowd term was added to `GroupRating`.** The split shows no cause to derive one from: a factor would be fitted
  to two runs.

**After the creature-side fixes** (2026-11-30 18:32 UTC, the same command on the same run:
`<repo>\cache\rating\check-20261130T183257Z.md`). The table above is the check before them.

| What | Before | After |
|---|---|---|
| L0 the kind's damage a second on her, 42 sampled | median 10.4 %, p90 87.7 % | median 10.4 %, p90 69.0 % |
| L0 the kind's hit chance, kinds over 0.5 % off | 435 of 2,085 | 109 of 2,085 |
| L1 health lost a kill, 586 kinds | median 22.0 %, p90 116.0 % | median 17.7 %, p90 102.8 % |
| L2 the most of one kind at once: the same, fewer, more (unsafe) | 1,716, 241, 395 | 1,630, 638, 84 |
| L2 packs: both safe, both unsafe, the rating refuses, unsafe | 16,594, 5,890, 1,240, 1,990 | 12,980, 7,742, 4,854, 138 |
| L2 kinds ACE does not let be attacked that the rating alone kills | 996 | 0 |
| L3 grounds as it stands: shared, Spearman, top 10 shared | 387, 0.940, 3 | 384, 0.937, 5 |
| L5 Tusker Guard, damage taken a second (live 1.48, simulator 1.65) | 1.55 | 1.55 |

- **What moved them:** one projectile of a cast; the void school's resist roll (the two Maggots: 119 a second to 7,
  ACE 5.6); the kinds whose attacks pass her magic; the skewed tail; the burst between two heals and the mana of a bad
  fight; the bestiary's Attackable column.
- **Every unsafe case is named with its cause** in the report's `-unsafe.tsv` (the column "why the rating is over"):
  what the rating does not read of the kinds in it, from section 3's list. Of the 222, two have no such cause:
  - Putrid Moar (87318): one of its attacking body parts has no damage type (SELECT d_Type FROM
    weenie_properties_body_part WHERE object_Id = 87318: 0 for part 0), which ACE resolves against no protection; the
    bestiary's `damage_types` is the OR of the types and does not show it.
  - 4 and 6 Olthoi Swarm Soldiers (23989, 46279): the simulator loses 12 % of the fights to her death; the rating's
    mana for the heals is within 20 % of what she holds. Not explained further.
- **The cost of the safe side:** the rating now refuses 4,854 packs the simulator wins (1,240 before). The burst is
  rated from the worst case, every bolt started at the emergency's line. Rated from the levels her health passes
  between the safe line and the line, it refuses 3,901 and is unsafe for 230; from the safe line alone, 2,848 and 465
  (the same inputs, worked out beside the check, 2026-11-30). In all three the unsafe packs with no unread kind in
  them stay between 7 and 10. The owner picks.
- **The hit chance's row was partly the check's own:** for the 22 kinds that throw, `Creature.GetCombatType` answered
  Melee on a creature just built, and their strikes were checked against her Melee Defense. ACE's loop attacks with the
  missile (`Monster_Combat.GetNextAttackType`). Of the 435, 198 had a wielded treasure, and for 198 bare-handed kinds
  the difference was her Melee Defense not rounded as ACE rounds it, which the rating and the check now do. 109 are
  still off.
- **The eight bestiary rows that are not ACE's** (finding 7) are named, not fixed. The six Acolytes wear Shou-jen
  Shozoku Trousers (33977), whose Perseverance ACE casts on them as they wield it: Endurance 220 becomes 260, health
  230 becomes 250. The Master of Wind and Tanada Nanjou Shou-jen wear the Mask (33976: Mind Blossom, Self +40) and
  hold a weapon whose modifier `GetEffectiveMagicDefense` multiplies by. The generator reads the weenie's own rows.

**After the creature reads of 2026-11-30** (22:06 UTC, the same command with `--live-run ...\barracks-40-b`:
`<repo>\cache\rating\check-20261130T220621Z.md`; before them `check-20261130T205817Z.md`). Read since: a creature's
arms, what its weapon and its own ratings add to a hit, her armour under a hit that passes her magic, a hit of no
damage type, the retired weapon skills, its debuffs on her and its harms and health drains (section 3).

| What | Before | After |
|---|---|---|
| L0 the kind's hit chance, kinds over 0.5 % off | 109 of 2,085 (258 more with no attack skill read) | 2 of 2,306 (37 more); the largest 0.9 % |
| L0 the kind's strikes a second, 41 sampled | median 6.2 %, p90 23.5 % | 6.3 %, 9.1 % |
| L0 its mean strike that lands, 38 sampled | median 8.7 %, p90 77.2 % | 1.5 %, 18.9 % |
| L0 the kind's damage a second on her, 42 sampled | median 10.4 %, p90 69.0 % | 6.1 %, 17.9 % |
| L1 health lost a kill, 1,167 kinds | median 16.0 %, p90 100.0 %, 35.5 % within 10 % | 9.9 %, 33.8 %, 50.5 % |
| L2 the most of one kind: the rating survives more (unsafe) | 75 | 11 |
| L2 packs: both safe, both unsafe, the rating refuses, unsafe | 12,944, 7,759, 4,890, 121 | 12,406, 7,873, 5,428, 7 |
| L2 unsafe cases with no named cause | 2 | 0 |
| L3 grounds: shared, Spearman, top 10 shared | 384, 0.961, 6 | 380, 0.963, 5 |
| L5 Tusker Guard (run B): seconds a kill, damage taken a second | -5.2 %, -5.3 % | the same |

- **L0 and L1 are asked over the simulator's own seconds.** Its samples keep a debuff on her from the cast that lands
  it to the fight's end, so the rating is asked over a 60 s fight for L0 and over the kill's seconds for L1.
- **The 18 unsafe cases, each with its cause in the `-unsafe.tsv`:** the arms rolled at each spawn (5 kinds, 1 pack:
  Viamontian Hand, Raven Hunter, Viamontian Seeker, Baron Entemarre, Falatacot Consort); an enchantment of the book
  not rated (Corrupted Maiden; 5 packs of Small Shadow Children); the simulator's lost fights being stalls (3 kinds);
  her opener, which the simulator's kill does not cast (Iron Golem: 13.4 s a kill against 24.5 s); the simulator's own
  sampling (Rheaga's Companion: 0.015 against a bar of 0.01); the spread of her kill seconds (10 Olthoi Swarm
  Soldiers).
- **The Putrid Moar (87318)** is no longer among them: its part of no damage type is read (section 3).
- **The cost of the safe side rose:** the rating refuses 5,428 packs the simulator wins (4,890 before). The debuffs
  account for it: with the arms, the armour and the weapons read and no debuff, it refused 4,569 and was unsafe for 12
  packs and 42 kinds (`check-20261130T214136Z.md`); with every debuff standing from the first second, 6,322 and 5 and 8
  (`check-20261130T214651Z.md`).
- **The arms table against ACE:** `bestiary --arms-check 100` builds each of the 2,050 creatures 100 times with ACE's
  own factory; 7 outcomes were over 4 standard errors from the table, each of a chance under 0.06.

**After the last creature reads** (2026-12-01 00:09 UTC, the same command:
`<repo>\cache\rating\check-20261201T000917Z.md`; before them `check-20261130T221450Z.md`). Read since: the spells of a
creature's items, its own heals and enchantments, its transfers and life projectiles, a weapon's WeaponOffense, the
spread of her kill's seconds, what each spawn rolled, and her heals that are not cast (sections 3 and 4).

| What | Before | After |
|---|---|---|
| L0 the kind's health, Magic Defense and her land chance: the largest difference of 2,343 | -8.0 %, -3.3 %, +9.9 % | 0.0 %, 0.0 %, 0.0 % |
| L0 the kind's hit chance, kinds over 0.5 % off | 2 of 2,306, the largest 0.9 % | 1, 0.6 % |
| L0 the kind's resistance by element, 16,401 pairs | 0.0 % | 0.0 % |
| L0 strikes a second; mean strike; damage a second on her (sampled): median, p90 | 6.3 %, 9.1 %; 1.5 %, 18.9 %; 6.1 %, 17.9 % | 6.3 %, 9.1 %; 1.7 %, 18.9 %; 6.1 %, 17.9 % |
| L1 seconds a kill, the same bolt, 1,558 kinds: median, p90, within 10 % | 0.8 %, 3.6 %, 99.8 % | 0.8 %, 3.6 %, 99.6 % |
| L1 health lost a kill, 1,167 kinds: median, p90, within 10 % | 9.9 %, 33.8 %, 50.5 % | 12.0 %, 44.2 %, 43.7 % |
| L2 the most of one kind: the same, fewer, more (unsafe) | 1,615, 726, 11 | 1,568, 778, 6 |
| L2 packs: agree, the rating refuses, unsafe | 20,279, 5,428, 7 | 19,533, 6,180, 1 |
| L2 unsafe cases with no named cause | 0 | 0 |
| L3 grounds: shared, Spearman, top 10 shared, median XP an hour | 380, 0.963, 5 | 378, 0.938, 6, -2.5 % |
| L5 Tusker Guard (run B): seconds a kill, damage taken a second | -5.2 %, -5.3 % | the same |

- **L0 is now against a creature as the server has it:** 496 of the kinds fought have spells cast on them by their
  items, and each is checked as the spawn ACE built, in its combat stance, with its weapons' spells cast
  (`World.WieldedSpells`). All 496 builds are an outcome of the table.
- **L1's health lost and L2 are against the stored run,** whose creatures have no weapon's spell
  (made before `World.WieldedSpells` was on): the rating reads above it for those kinds, and refuses more.
- **The seven unsafe cases, asked of today's simulator on the sheet itself**
  (`fight-sim packs --her-sheet <the run's sheet.json> --healed --healed-fights 1000`, 2026-11-30 23:53 UTC; the run's
  own numbers are of a later save on 200 fights):

  | Case | The run's death | Today's, of 1,000 fights | The rating | What it is |
  |---|---|---|---|---|
  | 1 Iron Golem (197) | 0.025 | 0.017, all deaths | 0.0038 | unsafe: her opener, which the simulator's fight does not cast (13.4 s a kill against 24.5 s) |
  | 1 Burning Pillar (27409) | 1 | 1, no death | 0 | a stall: ACE finds no attack motion for it offline |
  | 2 Falatacot Consorts (34973) | 0.04 | 0.052, no death | 0 | stalls: 52.7 s a kill in the rating |
  | 1 Individuality (36041) | 0.025 | 0.034, 0.003 deaths | 0.0038 | stalls |
  | 2 Viamontian Hands (28655) | 0.015 | 0.009 | 0.0088 | agree: within the bar on both sides |
  | 4 Rheaga's Companions (87078) | 0.015 | 0.009 | 0.0091 | agree |
  | 4 and 6 Olthoi Swarm Soldiers | 0.12 | 0 | 0.0014 | agree: the run's 0.12 is not this sheet's fight |

- **Closed by reading:** the five kinds and the pack whose arms are rolled at each spawn (the spawn spread: Raven
  Hunter, Viamontian Seeker, Baron Entemarre and the Burun Ruuk pack are no longer unsafe); the Corrupted Maiden; the
  five packs of Small Shadow Children (the Health to Mana Other they cast, which was priced as resisted).
- **The cost of the safe side rose:** 6,180 packs refused that the stored run wins (5,428 before).

**L4 after the opener's fix** (`climb-check`, 2026-11-30 23:56 UTC, `<repo>\cache\rating\climb-check-20261130T235633Z.md`).
L4 rated the kill behind the first vulnerability of the element the sheet holds, which is its weakest level; a sheet
holds every level no other outdoes. It now takes the line of the vulnerability she cast most (`RateCheckClimb.OpenerLine`),
as L5 does. Dora's Tusker Guard at 40 reads 13.6 s in both (17.6 s before): L4 -2.7 % over the three runs at level 40
(145 kills) and -10.1 % on the run of 16:29 UTC at 41, L5 -0.2 % and -5.2 % on runs A and B. A log's kills after its
last cycle line are now a cycle of their own, marked "(not closed)".

| Ground and her levels | Sheet | Kills | Kind | Seconds a kill: live, rating, simulator | Damage a second: live, rating, simulator | The bar |
|---|---|---|---|---|---|---|
| Tusker Armory, 54 to 73 | 72 | 2,422 | Armored Tusker | 8.9, 8.5 (-4.1 %), 10.7 (+20.3 %) | 1.34, 1.52 (+13.5 %), 1.84 (+37.9 %) | met |
| | | 501 | Nubilous Golem | 8.1, 7.0 (-12.8 %), 6.9 (-14.4 %) | 0.31, 0.28 (-9.6 %), 0.57 (+81.9 %) | seconds missed |
| Tusker Barracks, 57 to 73 | 72 | 1,153 | Tusker Guard | 7.3, 9.6 (+30.7 %), 9.7 (+32.8 %) | 0.95, 0.89 (-5.8 %), 1.07 (+13.2 %) | seconds missed |
| Tusker Armory, 74 to 77 | 75 | 1,989 | Armored Tusker | 8.1, 7.4 (-8.5 %), 6.4 (-21.6 %) | 1.40, 1.76 (+26.0 %), 2.26 (+61.7 %) | damage missed |
| Tusker Armory, 78 to 80 | 80, two saves | 832 and 1,008 | Armored Tusker | 8.2, 7.1 (-12.9 %), 6.0; 7.9, 7.1 (-9.5 %), 6.0 | 1.14, 1.06 (-6.7 %), 1.34; 1.82, 1.06 (-41.6 %), 1.34 | seconds missed; damage missed |
| Tusker Armory, 81 | 81 | 164 | Armored Tusker | 7.8, 7.1 (-9.1 %), 6.0 (-23.2 %) | 1.86, 1.27 (-31.9 %), 1.60 (-13.8 %) | damage missed |
| Tusker Armory, 82 and on | 82, two saves | 281 and 2,189 | Armored Tusker | 7.7 and 7.6, 7.1 (-7.3 % and -6.8 %), 6.0 | 1.34 and 1.31, 1.21 (-10.1 % and -7.7 %), 1.56 | met |
| Tusker Abode, Dora at 30 (not closed) | her skills and buffs of that run | 34 | Tusker Redeemer | 9.1, 10.3 (+12.6 %), none | 1.50, 1.45 (-3.2 %), none | seconds missed |
| Tusker Barracks, Dora at 40 | her own | 145 | Tusker Guard | 14.0, 13.6 (-2.7 %), none | 1.58, 1.56 (-1.8 %), none | met |
| Tusker Barracks, Dora at 41 | her own | 108 | Tusker Guard | 15.1, 13.6 (-10.1 %), none | 1.54, 1.55 (+0.9 %), none | seconds missed |
| Tusker Quarters, Dora at 70 | her own | 87 | Tusker Slave | 9.0, 8.2 (-8.3 %), 8.2 (-8.3 %) | 1.22, 1.22 (-0.6 %), 1.29 (+5.3 %) | met |

- **The Armory's three damage misses stand as they were** (+26.0 %, -41.6 %, -31.9 %): the fix moved the seconds
  alone. **Their cause is her own protections, run by run.** An Armored Tusker's largest hit on her is 8 in the climb
  of 2026-11-27 (levels 74 to 80, mean hit 2.7), 14 in the climb of 2026-11-30 00:48 to 12:41 UTC (levels 73 to 81,
  mean 4.3 to 4.4), and 10 in every other (mean 3.1), by the `[fight] hit:` lines of each cycle
  (`<repo>\cache\m6\sprint\run-fresh-*\step3-levelup.log`). The crowd on her is the same in all (1.6 to 1.8). The
  sheet nearest her level is one save, of one of those states: L4's own named error.
- **Seconds a kill run 7 % to 13 % under live on the near sheets** with the opener she cast: live a vulnerability
  takes 4.6 s against the rating's 3.3 s (`TODO(rating-opener-seconds)`).
- **Dora's sheets.** Quarters at 70: the shard's save after the run, level 70, War Magic 354 as the run's own sheet
  states (`tools\fight-sim.ps1 sheet --her Dora --sheet-file`, 2026-11-30 23:52 UTC). Abode at 30: her save with that
  run's own base skills, attributes, bars and buffs set in memory (`sheet --set ... --enchant ... --bars`, from
  `<run>\sheet\*.json` and the log's `vitals policy` line: War Magic 252, health 169, mana 288); her gear is the
  same six pieces in both runs. The rating reads such a sheet; the simulator does not build her from it, so that row
  has no simulator. Her Mana Conversion in it is the trained one of level 70 (103 against 35).
- **L5 on the Quarters run** (`<repo>\cache\rating\check-live-quarters-70-a.md`): Tusker Slave, 87 kills, seconds a
  kill live 9.0, rating 8.2 (-8.3 %), simulator 8.2 (-8.3 %); damage taken a second live 1.22, rating 1.22 (-0.6 %),
  simulator 1.29 (+5.3 %). The bar is met on both; with two on her (40 kills) the seconds read -10.2 %.

**The top of the grounds** (2026-12-01; `rate-check --grounds-parts` on the run `00bf4bd23042`, Qwinnie at 87, made
with `World.WieldedSpells` on; before `check-20261201T005218Z.md`, after `check-20261201T020711Z.md`).

Which part moves the grounds, before any change: the ranking fed with one of the simulator's numbers at a time.

| Fed by | Spearman | Top 10 shared | Top 15 shared | XP an hour, median |
|---|---|---|---|---|
| the rating | 0.933 | 3 | 4 | -2.7 % |
| the simulator's numbers through the same ranking | 1.000 | 10 | 15 | 0.0 % |
| the rating with the simulator's death chances | 0.999 | 8 | 12 | -1.0 % |
| the rating with the simulator's seconds, mana or health lost a kill, or its heal | 0.932 to 0.933 | 3 | 4 | -2.3 % to -2.8 % |
| the rating with the simulator's reach and bolt speed | 0.932 | 3 | 4 | -0.2 % |

- **The death chances are the whole of it.** The health lost a kill, and the rest it buys, move no rank.
- **Every refused pack of the simulator's top fifteen was refused by the burst between two heals** taken at its
  worst case, with her mana ample (`rate-check --pack`: 4 Assailers 2.2 % and 6 of them 9.8 %, where the simulator
  loses none of 200; 3 Duplicitous Simulacra 2.2 %; 2 Virindi Adjudicators 1.1 %; 3 Demiliches 2.3 %).
- **The median XP an hour is the bolt's flight.** Flame Arc VII and Ilservian's Flame kill in the same seconds for the
  same mana; the simulator's kill takes whichever its sample favours (924 kinds the arc at 40 m/s, 918 the bolt at
  15 m/s, `kills.json`), the rating always the one its list holds first, the bolt. Not changed: neither is wrong.

| What | Before | After |
|---|---|---|
| L3 Spearman, top 10, top 15 shared, median XP an hour | 0.933, 3, 4, -2.7 % | 0.956, 5, 7, -2.0 % |
| L3 with the simulator's death chances: top 10, top 15 | 8, 12 | 9, 14 |
| L2 the most of one kind: the same, fewer, more (unsafe) | 1,540, 753, 7 | 1,630, 663, 7 |
| L2 packs: both safe, the rating refuses, unsafe | 16,090, 8,676, 4 | 17,741, 7,025, 4 |
| L2 unsafe cases with no named cause | 0 | 0 |
| L1 seconds, mana, health lost a kill (median) | 0.4 %, 1.6 %, 11.7 % | the same |
| L5 Tusker Guard: seconds a kill, damage taken a second | -5.2 %, -5.3 % | the same |
| The run's 37,858 packs rated; its 3,283 kinds | 2.2 s; 0.36 s | 22 s; 2.5 s |

- **What changed:** the fight with her heals is played where the worst case refuses it (section 4), and the ranking's
  kill of a kind that wards itself is rated over its own seconds, by the element of her bolt (section 3). The eleven
  unsafe cases are the same eleven.
- **The cost:** a fight the worst case refuses takes the played fight's time, 0.6 ms a pack over the run's packs. The
  ranking of every dungeon takes 10 s as before.
- **What still parts the two at the top:**
  - *The rating's:* her vitals policy's fills are not played (section 4). 4 Duplicitous Simulacra read 1.4 % against
    none of 200 lost, so The Asteliary, the two Infiltrator Keeps and the packs of four elsewhere stay refused.
    `TODO(rating-drain-heals)` names it: her Drain Health Other and the policy's health floor.
  - *The simulator's:* its fights and its kill hit a creature with none of its own enchantments on it (its bolts'
    damage is sampled on a fresh one: InFight.cs). A Virindi Executor is 3.46 s a kill there with any number on her;
    ACE casts its Fire Protection and Magic Resistance. The Royal Vault, the Power Forge, Aerbax's Holding and the Gold
    Legion Keep hold Virindi, and the Colossus Foundry its statues.
  - *The ranking's:* a round is tried from the best spot only. North Glenden Prison is 20.0 M at its best spot of
    eight Viamontian Tribunes on the simulator's numbers, and 49.2 M as a round of six stops from another spot on
    the rating's; the two agree on the Tribune (three at once, 9.5 s and 9.7 s a kill).
  - *The simulator's sampling:* a pack is 200 fights against a bar of 1 %, so a pack of a true 0.5 % is refused one
    run in twelve, and its ten rounds had 19 packs still to fight at the last (`manifest.json`).

**Dora at 30 on the Tusker Retreat** (2026-12-01, the run `switch-30-a` with `--rating-in-play=on`; her log's
`[rating]`, `[fight] kill` and chat lines from 01:39:57 to 02:00:48 UTC). The in-game rating read the Retreat at
85,027 XP an hour and the Abode at 57,235, and sent her to the Retreat.

| The Retreat's hour | The rating then | Live | The rating now |
|---|---|---|---|
| kills an hour | 34 at its best spot, no round | 190 (33 kills in 625 s) | 252 on a round of 7 stops |
| a Tusker Kin: her casts, then her rest | 3.5 s, then 135 s | 19 s from one kill to the next, walks in | 3.5 s, then 2.8 s |
| her mana back a second at rest | 0.42 | 5.5 from her presses (5,362 mana of 52 in 968 s) | 8.1 |
| XP an hour | 124,456 | 537,000 (2,828 a kill, her desk's tally) | 803,689 |

The rating's columns are `SpotRanking` on that run's map of the Retreat and her sheet `dora-as-abode-30-b.sheet.json`
(level 30, Life Magic 257); the in-game 85,027 was her live sheet's.

- **The cause was her rest.** Her sheet offered the rest every level of Stamina to Mana Self and Revitalize Self she
  holds at any cast chance. The refill's rule takes the highest level it is offered (`VitalsPolicy.DanceRevitalize`),
  so the dance played Revitalize Self VII at her 4.7 %: 102 of them to 26 presses, 0.08 mana a second. Her heal was
  Adja's Intervention at the same 4.7 %.
- **The fight is offered the levels she casts at its bar,** read then as `BuffOptions.DefaultCastChance` and now as the fight's chance (section 1): its dance levels
  (FightScenario.cs:2973), its refill (`FightRefill.Fill`) and its Heal Self (`VitalsMeans.Pick`). Her sheet now
  holds those for her rest and her heal (`HerSheet.Build`): level V of each for Dora, Heal Self V at 98 %.
- **At 87 nothing moves:** Qwinnie casts every level of the three at the bar.
- **What still parts the two:** that sheet's Mana Conversion is the trained 109 of level 70 (L4's note above), and at
  30 hers was not trained, so each press cost its whole base (her log, 01:45:02); her live rest is under the 8.1. The
  live 625 s are her first walk through a full dungeon, and include her walks and loot.
- **The Abode reads 1,092,000 on the same sheet** (60 Tusker Redeemers an hour at 18,200), over the Retreat: with her
  rest read, the pick of 01:39:57 would have kept her there. Not checked live.

**Her drains in the played fight** (2026-12-01; the same run and command; before `check-20261201T020711Z.md`, after
`check-20261201T024616Z.md`). The played fight now casts what her fight casts (section 4): the emergency's pick between Heal Self and
Drain Health Other, and the vitals policy's health drains.

| What | Before | After |
|---|---|---|
| L2 the most of one kind: the same, fewer, more (unsafe) | 1,630, 663, 7 | 1,667, 624, 9 |
| L2 packs: both safe, the rating refuses, unsafe | 17,741, 7,025, 4 | 18,512, 6,254, 7 |
| L2 unsafe cases with no named cause | 0 | 0 |
| L3 Spearman, top 10, top 15 shared, median XP an hour | 0.956, 5, 7, -2.0 % | 0.957, 5, 7, -1.6 % |
| L3 with the simulator's death chances: top 10, top 15 | 9, 14 | 9, 14 |
| L5 Tusker Guard: seconds a kill, damage taken a second | -5.2 %, -5.3 % | the same |
| The run's 37,858 packs rated; its 3,283 kinds | 16.7 s; 1.8 s | 80.8 s; 7.9 s |

- **The unsafe cases rose by two kinds and three packs, each with a named cause.** Four of the five are one creature,
  the Terebrous Hollow Minion (10787 and its twin 16914): four at once, and three packs that hold it. The fifth is 2
  Astyrrian with 2 Pyreal Golem, 0.87 % against the simulator's 3 fights of 200.
- **The Hollow Minion's are the rating's own inputs, not the drains.** The rating reads 0.796 of its hits a second
  and ACE lands 0.872 (`rate-check --weenie 10787`; `fight-sim matchup 10787 --explain`: 52.3 attacks a minute), so
  5.49 health a second against 6.01; and the rating's kill opens with a vulnerability, 8.4 s against the simulator's
  11.0 s with none. Four at once read 0.21 % in the chain and 3.2 % of the simulator's 1,000 fights (1.7 % with the
  policy's fills left out). In an experiment that is not in the code, the chain played with the simulator's damage a
  second reads over 2.4 %, and with the simulator's seconds a kill over 1.3 %: either alone refuses the pack. Before
  the drains were played the chain refused it for want of her heals, which hid the two.
- **The top of the grounds did not move.** 4 Duplicitous Simulacra read 1.05 % (1.37 % before), and the simulator
  loses 0.3 % of 2,000 fights (`fight-sim matchup --pack 46767x4 --healed-fights 2000`; 0.4 % with the policy's fills
  left out). So The Asteliary and both Infiltrator Keeps stay refused. What is left is the rating's:
  - *the spread of the hits* (section 3). A Simulacrum lands 0.92 hits a second, every swing, at a mean of 5.3
    (`rate-check --weenie 46767`). The rating counts hits as they come (a compound Poisson sum: the rate times the
    mean square); a creature that swings on a cadence and always lands spreads by the sizes of its hits alone. In an
    experiment that is not in the code (the hits' variance in place of their mean square, the third cumulant
    halved) the chain reads 0.26 % at the mean pace and 0.85 % over the paces, under the bar;
  - *the paces of the spawns' rolls* (section 4): each stretch is read at its harder end, the 0.26 % to 0.85 % above.
- **The cost:** a played fight is five times dearer, 2.1 ms a pack over the run's packs; the ranking of every dungeon
  takes 9.9 s as before, as it plays few packs.
- **Not done, named:** `TODO(rating-emergency-cast-seconds)`. The chain and the worst case read the emergency's line
  with her Heal Self's cast seconds; the fight reads its seed of 1 s until an emergency cast lands, then the mean of
  those that landed. Read at the seed the line is lower, and the unsafe packs were 8, not 7 (6 Burun Ruuk Fiend, 1
  Lout and 1 Guruk Smasher joined at 0.99 %; `check-20261201T023835Z.md`): a lower line is not the safe side.

**Dora at 30, the whole run** (`switch-30-a`, her log to 02:40 UTC). On the Retreat she made 51 kills in 2,017 s,
from 01:44:45 to 02:18:22 (23 Female Tuskers, 22 Tusker Kin, 6 Male Tuskers): 91 an hour. From 02:18 she stood with
four to six on her at a mana of 0 to 15 of 288 and a stamina of 0, drank 32 health potions (1,050 health), and died at
02:27:10 (`[fight] hit`, `[death]` lines). The rating on `dora-as-abode-30-b.sheet.json` (the spots verb at level 30
on dungeon-fit's maps, 2026-12-01 02:45 UTC) reads the Retreat at 802,710 XP an hour, 275 kills an hour, its largest
pack of 9 survived; and the Abode at 2,101,871 on a round of three stops (its best spot 1,456,000, where the largest
pack is 3 Tusker Redeemers at 0.30 %; the 1,092,000 above is the third spot of this list), so it picks the Abode.

- **The rating and the live run disagree on the Retreat,** and the rating is the unsafe one. She did not die of a
  burst: her mana and stamina ran out with a pack on her. The rating pays a fight's mana from a full bar and rests
  her between fights at 8.1 mana a second; live she pressed 5.5, each press at its whole base cost (her Mana
  Conversion was not trained; that sheet holds the trained 109 of level 70), and the spawns of a full dungeon gave
  her no rest between fights.
- **3 Tusker Redeemers at 30 have no simulator beside them:** the simulator does not build her from that sheet.

**The session, the cadence and the tick** (2026-12-01; the same run and command; before
`check-20261201T024616Z.md`, the cadence and the tick alone `check-20261201T030216Z.md`, after
`check-20261201T033527Z.md`). Read since: the monster tick in the simulator's sampler, the spread of a creature's hits
on its cadence and its swing at the first second (section 3), her presses inside a fight (section 4), and a session's
start and its forced pulls (section 6).

| What | Before | The cadence and the tick alone | After |
|---|---|---|---|
| L0 the kind's strikes a second, 40 sampled: median, p90 | 6.3 %, 9.1 % | 1.9 %, 6.9 % | 1.9 %, 6.9 % |
| L2 the most of one kind: more (unsafe) | 9 | 26 | 5 |
| L2 packs: the rating refuses, unsafe | 6,254, 7 | 5,696, 32 | 10,865, 0 |
| L2 unsafe cases with no named cause | 0 | 0 | 0 |
| L3 Spearman, top 10, top 15 shared, median XP an hour | 0.957, 5, 7, -1.6 % | 0.968, 6, 8, -1.5 % | 0.920, 3, 5, -2.7 % |
| L5 Tusker Guard: seconds a kill, damage taken a second | -5.2 %, -5.3 % | the same | the same |

- **The hits a second were the simulator's.** A Hollow Minion's 0.796 in the rating against 0.872 was the monster tick,
  which `AttackTimings.TickMean` holds and `Blows.Sample` did not ([fight-sim.md](fight-sim.md), "How far to trust
  it", corrected 2026-12-01). With it the simulator reads 5.53 health a second where the rating reads 5.49, and loses
  four of them in 0.8 % of 2,000 fights, under the bar, where it lost 4.5 %. The rating reads 0.16 % from full bars.
- **The stored run is of the sampler before the tick.** Its creatures struck more often than ACE's, so against it the
  cadence alone reads 26 kinds and 32 packs unsafe. It is made again once; the middle column is not a measure.
- **Her kill keeps its opener.** Her fight casts it when it pays (`FightPicker.Decide` on `FightDebuffs.Evaluate`); the
  simulator's fight does not, and its 11.0 s a Hollow Minion against the rating's 8.4 s is that gap, named beside each
  such case.
- **The five unsafe kinds:** Small Shadow Child (five at once against four), and one at once of Banderling Hierophant,
  Falatacot Consort, Corrupted Maiden and Celestial Hand Scout; each has its cause in the `-unsafe.tsv`.
- **4 Duplicitous Simulacra** read 0.08 % from full bars (1.05 % before; the simulator loses 0.3 % of 2,000:
  `rate-check --pack 46767x4`). The spread of their hits was the whole of it: they land every swing.
- **The cost of the session's start.** At the pull's lines with no stamina four Simulacra are not paid (105.5 mana
  for the kills and 9.7 heals at 16.5), so The Asteliary reads 1,071,429 XP an hour on one Peerless Drudge against the
  simulator's 56,785,714, and the two Infiltrator Keeps 6,428,571 and 4,285,714 against 53,571,429 and 28,928,571
  (`check-20261201T033527Z-grounds.tsv`). The simulator's ranking has her 12 % busy there: a ground that leaves her
  full bars between pulls, which `TODO(rating-session-idle)` named ("The idle and the upkeep", below). 10,865 packs are
  refused that the stored run wins (6,254 before).

**The session: Dora at 30 again** (the spots verb at level 30 on dungeon-fit's maps `0b6c62606af0`, 2026-12-01 03:30
UTC). Her sheet is `dora-as-abode-30-b.sheet.json` with its Mana Conversion row taken out, as `fight-sim sheet` writes
an untrained skill: the run's own `sheet\skills.json` holds it at class 1 with no ranks, and her log reads Mana
Conversion 0 at 01:44:41 UTC. Her save is level 70 now, so `fight-sim sheet --her Dora` does not give that her, and
the simulator does not build her from the file.

| On that sheet | Before | After |
|---|---|---|
| her mana back a second at rest | 8.1 | 2.75 |
| the most at once: Male Tusker, Female Tusker, Tusker Kin | 6 and more (a pack of 9 survived) | 3, 4, 4 |
| Tusker Redeemer, the most at once | 3 | 1 |
| Tusker Retreat: XP an hour, and how | 802,710, a round, its largest pack 9 | 168,480, a round of 3 stops; its best spot 99,840 with a largest pack of 4 |
| Tusker Abode: XP an hour, and how | 2,101,871, a round of 3 stops | 728,000, a round of 3 stops; its best spot 364,000 with one Tusker Redeemer at a time |

- **It picks the Abode,** 4.3 times the Retreat.
- **Five and six tuskers at once are refused, and four Male Tuskers.** Four Female Tuskers, or four with Tusker Kin
  among them, are still rated survived (3.2e-27 from the pull's lines). Live she stood with four to six on her at a
  mana of 0 to 15 and a stamina of 0, under the lines her rule pulls at.
- **What was not read then** (`TODO(rating-session-spend)`; "Where her mana went", below). Her log's vitals policy line reads 54.5 mana a kill at 02:15:05
  UTC where her line's bolts are 25.7 to 34.3 (`kills.json` of that run of the spots verb). In the 2,017 s she cast 118
  Revitalize Self and 139 Stamina to Mana Self, most of the presses levels I and II, and 32 banes and Impenetrabilities
  (her log's "You cast" lines, 01:44:45 to 02:18:22 UTC). A fight begun under the pull's lines, by creatures that come
  back at her, is not rated either.

**Where her mana went** (Dora at 30, Mana Conversion untrained, run `switch-30-a`; her log `lifestone.log`, 01:44:45 to
02:18:22 UTC on 2026-12-01: 2,017 s, 51 kills in two stays with a walk failure, a recall and a home buff pass between
them, 01:55:40 to 02:03:48). Every cast cost its base mana (the cap of its `[cast] ... try` line; Mana Conversion 0).

| What | Casts | Mana | A kill |
|---|---|---|---|
| Flame Bolt V | 60 | 1,500 | 29.4 |
| Drain Health Other I to III | 37 | 420 | 8.2 |
| Heal Self V | 11 | 660 | 12.9 |
| Stamina to Mana Self I to V (60, 44, 16, 1 and 18 of them) | 139 | 2,900 | 56.9 |
| Revitalize Self I to V (25, 6, 4, 3 and 80) | 118 | 5,845 | 114.6 |
| Drain Stamina Other IV | 20 | 800 | 15.7 |
| the home buff pass: 39 lines, 70 casts at level V | 44 tries | 3,110 | 61.0 |

- **Her income:** the presses gave 10,549 mana for 9,853 stamina ("You cast Stamina to Mana Self" lines); 99 Mana
  Potions gave 2,475 (72 of them at home during the buff pass, 27 in the second stay, none in the first); her
  regeneration 0.34 a second gave 686; and her bar fell from 282 to 15.
- **The 54.5 mana a kill of her vitals policy's line** (02:15:05 UTC) is `VitalsPolicy.Budget`'s: 1.38 bolts at 25
  (34.5) and the health drains that give back what a kill took of her, 98.4 health over its measured 45.1 s a kill
  with two on her at 2.18 a second (20.0). The rating's 25.7 to 34.3 is the bolts alone, as rated; it prices the heals
  apart, on its own loss a kill (0.47 health a second from one Female Tusker over 4.4 s).
- **The stamina dance netted 1,004 mana** over 277 casts: 9,545 spent on presses, Revitalizes and stamina drains for the
  10,549 given. A press of level I gave 28 mana for 31 stamina and its 10 mana; level II 93 for 93 and 20; level V 145
  for 107 and 50. A Revitalize Self V restored 89 at the mean for 60 mana. Sixty of her 139 presses were level I: with
  10 to 30 mana in hand she could pay no better. The rating plays the dance at the levels a bar with room casts, 2.75
  mana a second with her regeneration (`RestMana.Of` on her sheet): `TODO(rating-session-low-bar)`. Her casts took the
  rated seconds: Revitalize Self V 3.37 s at the mean of 80 against the rating's 3.32, Stamina to Mana Self V 3.78 of
  18, level I 1.53 of 48 against 1.48 (`[cast] ... landed` lines).
- **Her buffs were what the rating did not price at all.** Her sheet's own enchantments cost 1.43 mana a second to keep
  up (`HerSheet.UpkeepManaPerSecond` on `dora-switch-30-a.sheet.json`), four times her regeneration; the live pass cost
  3,110. Priced, her rest is 1.31 mana a second, not 2.75, and a fight loses 1.09 mana a second where it gained 0.34.

**The idle and the upkeep** (2026-12-01; `rate-check --run-dir <repo>\cache\dungeon-fit\runs\Qwinnie\256ee2af68d9 --kinds
1629,22593 --live-run <a worktree>\cache\dora\barracks-40-b --live-sheet
<repo>\cache\rating\dora\dora-after-barracks-40-b.sheet.json --grounds-parts`, the run made after the simulator's
attacks start on the monster tick; before ``idle\fresh-before.md``, after ``idle\fresh-after.md``). Read since: her buffs' upkeep (section 1) and
the idle a place leaves her (section 6).

| What | Before | After |
|---|---|---|
| L2 the most of one kind: the same, fewer, more (unsafe) | 1,439, 858, 3 | 1,387, 912, 1 |
| L2 packs: agree, the rating refuses, unsafe | 26,754, 11,477, 0 | 25,960, 12,271, 0 |
| L2 unsafe cases with no named cause | 0 | 0 |
| L3 Spearman, top 10, top 15 shared, median XP an hour | 0.927, 3, 5, -2.7 % | 0.927, 3, 4, -3.4 % |
| L5 Tusker Guard: seconds a kill, damage taken a second | -5.2 %, -5.3 % | the same |
| every dungeon ranked | 8 s | 12 s |

- **Level 89, 395 dungeons open and paying in the simulator's ranking.** The one unsafe kind left is the Falatacot
  Consort (one at once: 0.01 % against the simulator's 1.5 %, stalled; an enchantment of its book is not rated).
- **The top by its parts** (`idle\fresh-after-grounds.tsv`, XP an hour: the simulator, the rating, the rating with the
  simulator's death chances): Creepy Canyons 134.4 M, 134.4 M, 134.4 M; Banished Assembly 129.9 M, 30.0 M, 123.8 M;
  Mountain Fortress 110.7 M, 6.1 M, 77.7 M; Blighted Grimy Moarsman Tunnels 101.3 M, 37.5 M, 87.8 M; Ancient Masonry
  95.1 M, 52.0 M, 73.8 M; Colossus Foundry 74.3 M, 16.9 M, 67.2 M. With the simulator's death chances the ranking
  reads Spearman 0.987, 6 of the top 10 and 10 of the top 15: the whole gap is which packs she survives.
- **Dora at 30, four Female Tuskers at once: lost.** From her pull's lines (health 121, mana 126 of 288) the four kills
  take 131.2 mana over 17.6 s, in which her regeneration less her upkeep takes 19.2 more: 24.5 short, with no stamina
  counted. Before the upkeep the same fight left 0.8. Three are won clean with 13.1 left; four Tusker Kin are lost too
  (1.1 short). The rating on `dora-switch-30-a.sheet.json`, `GroupRating.Of` from `SessionStart.AtPullLines`.
- **The idle gives her little, and the top of the grounds did not come back.** Above the lines she has her regeneration
  alone (section 6). Qwinnie's is 0.43 mana a second against an upkeep of 0.44, 0.11 health and 0.645 stamina
  (`HerSheet` on the run's sheet). Three Duplicitous Simulacra at once are won after 120 s of idle (a stamina share of
  0.19, which her presses in the fight turn to mana) and four after 480 s (0.74); at the lines three are lost, the
  55.6 mana the kills leave not paying the heals (the level 87 sheet of the run `00bf4bd23042`). The packs of her walk
  in are judged at the lines, so The Asteliary and both Infiltrator Keeps stay shut behind them.
- **The simulator's ranking is the optimistic side here.** It fights every pack from full bars. Her own rules do not
  give her full bars: the pull's rest stops at the lines (`GroundPullRest.ToFloors`), 135 mana of 437 and 189 health of
  279 for a shot at a Simulacrum (`SessionStart.Lines`), and hold no stamina line. What would move the grounds is in
  her rules, not in the rating: a pull's lines that read the pack a pull brings, or a stamina line at a pull.
  `TODO(rating-session-entry)` names the one read still open in the rating: she enters a dungeon from the entry's
  recharge above the lines (her log, 01:44:28 UTC: mana 276 of 288, stamina 222 of 263), and the first pack of a walk
  in is rated as if she did not.

**Open findings** (the lead and the owner decide each; no formula was changed to pass):

1. **Survival was unsafe against the simulator** for 395 kinds and 1,990 packs at the first check (2026-11-30); the
   later checks read 6 kinds and 1 pack (the table of L2 rows with "agree, the rating refuses, unsafe" at 19,533 and
   6,180), and the last (the idle and the upkeep, 2026-12-01) reads 1 kind, the Falatacot Consort, and 0 packs. Each
   unsafe case has its cause in the check's `-unsafe.tsv`.
2. **Her rest is 5.7 % under the simulator's:** 35.85 mana a second against 38.01 (section 1, "Her rest"). The
   grounds' XP an hour is 0.8 % under at the median with it. Inside a fight her presses are still not counted
   (`TODO(rating-mana-dance)` in `GroupRating`).
3. *Closed: the bestiary's `attackable` column.* Before it, alone, the rating rated all 996 of the
   run's kinds ACE does not let be attacked as kinds she kills; `-Rating` no longer reads the fact from a simulated run's file.
4. **A creature's damage on her** is the weakest piece: 10.4 % median and 87.7 % at p90 from ACE over 42 sampled kinds.
   Its parts: the strikes a second (p90 23.5 %), the mean strike that lands (p90 77.2 %), and the hit chance of 435
   kinds. A creature's spells run far over for some kinds (the two Maggots: 119 a second).
5. **Her line leaves the streaks out** by the simulator's two-spell screen (section 2). By the seconds alone a streak
   kills many kinds sooner, at several times the mana; its flight is not read. Whether her line should be priced by
   its mana as the client's war pick prices it is not decided.
6. **A book with creature spells in it** is rated as it stands (L5: Dora's Arcane Death), as the simulator rates it.
7. *Closed: the eight bestiary rows that were not ACE's.* The spells of a creature's items are read (section 3).
8. **`HerSheetLive` is not proved against a live state:** no test builds one.
9. **Dungeon-fit's own drift:** a run's `kills.json` and `sheet.json` can be two saves of a character playing live.
10. *Closed: a creature's health drain* takes nothing in the simulator, where nobody hurts the creature (section 3).
11. *Closed: the spread of her kill seconds* is in a fight's loss (section 4).
12. **A pack's own spawns** are read as a variance of the loss, not pack by pack (section 3).
13. *Closed: the simulator's creatures had no weapon's spell* (687 creature weenies get a damage aura and 717 a speed
    aura from a weapon). `World.WieldedSpells` is on by default (the owner, 2026-11-30); runs stored before it are made
    again once.
14. **A stored run's packs are not its sheet's fight:** 10 Olthoi Swarm Soldiers read 0.12 in the run and 0 of 1,000
    on the sheet itself.
15. **A creature's mana** is not read: its spells, heals and buffs are rated at a fight's opening rate.
16. **The game's own calls** (`McpTools.Rate`, `Session/Rating/Play`) rate a kind with `KindRating.Of`, without what
    it casts on itself; `GroupMember.Of` rates with it.
17. **Kinds her bolts cannot kill** (Qwinnie's sheet of 2026-12-09, level 81, War Magic 384, Life Magic 394; a
    throwaway walk of `Bestiary.All` through `KindRating.Of` and `ResistRoll.LandChance`): of 4,372 kinds ACE lets be
    attacked, 128 have no bolt that kills (`UnkillableReason`, a loss). 62 are no gap: neither school lands 1 % on their
    Magic Defense (the Amploth Raider's 1,012: `fight-sim matchup 7550` reads 0.0 % for all four schools). In 66 a
    school lands 1 % or more and no bolt kills, so what stops the bolt is its health or an element it shrugs off, and a
    Life Magic strike is the open question; in 8 of those Life lands better than War (Mowen Udaun 28.3 % against 22.6 %,
    the White Rabbit 45.5 % against 38.2 %, Asheron 62.5 % against 55.2 %). The Olthoi Hive Eviscerator (72418, Magic
    Defense 486) lands War 4.5 % and Life 6.0 %, and the simulator's kill takes 15,207.3 s (`matchup 72418 --her
    Qwinnie`) where the rating says no kill: they agree. The fall-back to Life Magic is not modelled; the loss is the
    safe side.
18. **The two survival disagreements reported against the simulator are two measures.** The rating's `tail` is her loss
    reaching the retreat line with no heal, and its `healed` is her chance of dying with the heals her mana pays
    (`GroupRating.DeathTail`, `DeathTailHealed`). Against the simulator's death with her heals
    (`matchup --pack <wcid>xN --her Qwinnie`, 2,000 fights, 2026-12-09, level 81, `rate-check --weenie` on the same
    save): Burrowing Grievver (43486) x4 tail 1.0 and healed 0.0013 against 0.0 % dies, and 99.8 % for its bolts-only
    race (the 100 % is the no-heal tail); x3 healed 0.0031 against 0.0 %. Augmented Olthoi (14874) x1 healed 0.0487
    against 5.1 % dies and tail 0.1717 against 3.7 % for its bolts-only race; both refuse it (Lose). On the level 73
    sheet of run 19b7a034bf12 the Grievver x4 reads healed 0.004 against 0.1 % dies, and the Olthoi reads healed 0.0333
    and tail 0.3397 against 18.2 % dies (8.0 % bolts-only): there the rating under-reads the Olthoi's death chance,
    and its verdict (Lose) agrees.

**Wielded treasure** (`IncomingArmsTests`, 2026-12-06). Three kinds whose weapon ACE rolls at spawn
(`WorldObject.GenerateWieldedTreasureSets`, WorldObject_Equipment.cs:42-109; the wield pick,
`Creature.EquipInventoryItems`, Monster_Inventory.cs:200-340) on Dora's level 100 build
(`RatingFixtures.DoraLevel100`), beside `pwsh -File tools\fight-sim.ps1 matchup <wcid> --her-sheet <that sheet>
--build cache\dungeon-fit\builds\qwinnie.json --build-level 100 --seed N`, its "all together" a second on the mean of
its seeds:

| Kind | Over its arms | One timing at the creature-table hit | Simulator | Error |
|---|---|---|---|---|
| Raider Juggernaut (36836) | 30.49 | 2.93 | 33.74 (seeds 0 to 7: 23.73 to 38.45) | -9.6 % |
| Tiatus Raider (8137) | 30.13 | 1.40 | 30.21 (seeds 0 to 3) | -0.3 % |
| Augmented Tumerok (10807) | 2.74 | 2.94 | 2.675 (seeds 0 to 3) | +2.3 % |

- The one timing is what the live reads priced before. Dora's run at Lethe read a Juggernaut at 3.53 a second through
  her armour 0.079 and resistance 0.35 (`cache/dora/lethe-60-lbr/game-logs/lifestone.log`, 05:47:31 UTC); its hits on
  her were 51 and 131.
- The simulator's seed 0 alone reads the Juggernaut at 37.05, -17.7 % from the rating. Its 20 spawns held an axe 11
  times and nothing 3 times, where `creature-arms.json` gives 0.291 and 0.288. Over seeds 0 to 7 the 160 spawns held
  an axe 44 times, a morning star 59, a rock 22 and nothing 35. The simulator's own rates a spawn at the table's
  chances give 30.96 (an axe 43.6, a morning star 43.9, a rock 35.6, bare-handed 3.0): -1.5 %.

**The gear variants** (2026-12-07; `GearVariantPriceTests`). Qwinnie at level 60
(`<repo>\cache\m6\armour-keep\qwinnie-60.sheet.json`) against one Armored Tusker (11540): each variant's experience an
hour all in beside the simulator's `ALL IN WITH HER HEALS` row, one on her
(`<repo>\cache\m6\armour-keep\sim-60\11540-*.txt`: `matchup 11540 --her-sheet <the sheet>` for the base,
`--her Qwinnie --set "..."` for each variant, 2026-12-07 04:23 UTC). The all in is the row's: the fight, then the mana
and the health it leaves owing paid back at her rest's mana a second and her heal's rate. The bar is each gain within
1.5 points of the simulator's, in its order.

| Variant | Rating | Gain | Simulator | Gain |
|---|---|---|---|---|
| as she is | 27.14 M | | 32.34 M | |
| Major War Magic (386) | 27.80 M | +2.4 % | 33.16 M | +2.5 % |
| Epic War Magic (396) | 28.10 M | +3.5 % | 33.33 M | +3.1 % |
| Legendary War Magic (406) | 28.36 M | +4.5 % | 33.92 M | +4.9 % |
| Major Focus and Major Willpower | 27.84 M | +2.6 % | 33.26 M | +2.8 % |
| Major Mana Conversion (263) | 27.53 M | +1.4 % | 32.56 M | +0.7 % |
| Major Endurance | 27.14 M | +0.0 % | 32.42 M | +0.2 % |
| the full suit (7 Majors) | 31.23 M | +15.1 % | 36.97 M | +14.3 % |

Before, the rating read 27.96 M as she is, and priced Major Focus with Willpower at +4.5 % over Legendary War Magic, and
seven points of Life Magic alone at +2.7 % against +1.2 % for seven of War Magic. Three prices were looked at:

- **Life Magic: fixed.** Her sheet offered every vulnerability she can cast at all, so the kill opened with Archer's
  Gift at 90.4 %: 3.96 s an opener, which seven points of Life Magic cut to 3.76. Her fight never casts it. The level up
  job's fight casts at the ladder's plan chance, 0.95 (section 1), and opens with level VI. The simulator does the same
  (`fight-sim matchup 11540`: "Fire Vulnerability Other VI first"), and so does she: in her run of 2026-12-07, with Life
  Magic three ranks over the sheet's (Inferno's Gift at 90.4 % or more), the opener's tries name Fire Vulnerability
  Other VI 1,038 times, V 419 and IV 50, and Inferno's Gift never
  (`<repo>\cache\m6\sprint\run-fresh-m6r5\one-window.log`, the `[cast] fight opener: try 1`
  lines; 04:46:44.817 UTC: the decider's pick names the Gift and the cast is VI). Her sheet now holds the level her
  fight opens with. Seven points of Life Magic are now worth +0.8 % and seven of War Magic +1.3 %. With the full suit's
  Life Magic 380 the Gift reaches the bar, and both open with it (the simulator's full suit: "Inferno's Gift first").
- **Mana: explained.** The rating's Major Mana Conversion saves 0.150 s of rest a kill: 28.8 mana owed falls to 24.6,
  and her rest's 30.66 a second rises to 31.22. The simulator's own parts save 0.117 s: 27.8 mana spent falls to 24.4,
  at a dance of 33.10 and 33.73 a second. That is +1.3 % of its 8.9 s a kill. Its row reads +0.7 % because the same
  run's fight and heal seconds rose 0.06 s: its fight is 7.9 s in both rows, with 16.1 and 16.3 health lost, inside the
  simulator's 3 % spread from run to run. What remains is the rest's mana a second, 7 % under the simulator's: the
  rating plays her refill's rule (section 1, "Her rest"), and the simulator's dance takes its best line ("best when she
  revitalizes below 60 % stamina"), which her fight does not.
- **Her rest's heal: explained; the rating stands.** She heals with Heal Self and her health drains: in the same run
  her fight heals are Heal Self VI 215 times, Adja's Intervention 153 and Heal Self V 70, beside 374 Drain Health Other I
  (`[cast] fight heal: try 1` and `fight drain: try 1` lines; 04:48:44.069 UTC: "try 1 Adja's Intervention (2073),
  level 7 of 7"). She never casts Mana to Health Self, though her book holds level VI: the client has no line for it
  (`VitalsMeans`). The simulator's all in heals with "her fastest heal here: Mana to Health Self VI, 77.0 health a
  second", where the rating heals with Adja's Intervention at 34.0.

**What parts the rates** (the rating 10.61 s a kill all in, the simulator 8.90; the kill is the first four rows, 9.09 s against 7.89; every figure from the runs above):

| What | Rating | Simulator | Why |
|---|---|---|---|
| her bolts | 5.56 s | 5.51 s | 1.656 casts of The Spike against 1.64 of Ilservian's Flame, each 3.36 s whole (the rating rates the two alike) |
| the last cast's wait | 1.0 s | 0 | the simulator's clock ends at the strike that kills ([fight-sim.md](fight-sim.md), "The kill"); `FinishCast` frees her 1.0 s later (`fight-sim cast "The Spike"`: the effect at 2.359 s, the cast 3.36 s) |
| the finishers | 0 | -0.62 s | 0.34 of the simulator's 1.64 bolts a kill are Sizzling Fury, 1.52 s a cast by the rating's cast seconds against 3.36: its decider finishes with a quicker shape ("The finishers"); the rating plays one spell a kill |
| the opener's seconds | 3.53 s | 4.00 s | the rating's 3.24 s a cast over its 0.92 chance to land, against the simulator's 1.09 casts of 3.67 s, which hold its first cast's waits |
| her heal at rest | 0.58 s | 0.21 s | 19.8 health at Adja's Intervention's 34.0 a second, against 16.1 at a Mana to Health Self VI she never casts |
| her mana at rest | 0.94 s | 0.84 s | 28.8 mana at her refill's 30.66 a second (Adja's Intervention's mana in it), against 27.8 at the simulator's best dance, 33.10 |

**One who swings** (section 16). Hazzard at five levels with the bot's round, his plate and the weapon of that level,
beside the simulator on the same him: `tools\fight-sim.ps1 kills --her Hazzard --build <his build> --build-level <n>
--build-buffs bot --wield "<weapon>;<shield>" --wear "<his plate>"`. It plays 20,000 strikes a swing, and 1,000 fights of
60 s for the attacks on him, over 20 spawns. The kinds are spread over the levels he meets there, with kills of 0.3 to
145 s. An error is the rating's figure less the simulator's. Neither side counts a heal here. Both take the swing that
deals the most a second: the rating is asked with `SwingFigures.Margin` at 1.

| Level | Seconds a kill: kinds, median, p90, worst | Health lost a kill, of 0.5 and more: kinds, median, p90 | Chance he dies, one to six on him: fights, median, mean, those over by more than 0.10, those under by more than 0.10 |
|---|---|---|---|
| 12 | 48, 0.5 %, 1.3 %, 1.9 % | 29, 17.8 %, 59.3 % | 288, 0.000, 0.048, 35, 0 |
| 20 | 47, 0.6 %, 1.3 %, 2.6 % | 24, 18.4 %, 64.0 % | 282, 0.000, 0.033, 22, 0 |
| 30 | 41, 0.7 %, 1.4 %, 4.5 % | 34, 28.8 %, 98.3 % | 246, 0.000, 0.063, 38, 0 |
| 40 | 46, 0.4 %, 1.6 %, 3.3 % | 42, 20.7 %, 81.5 % | 276, 0.000, 0.047, 35, 1 |
| 60 | 45, 0.3 %, 0.9 %, 1.4 % | 43, 22.3 %, 87.4 % | 270, 0.000, 0.106, 60, 1 |

The health a second misses as the health a kill does: the median is 18 to 28 %, and in points 0.04 to 0.28 a second. The
most he can hold at once at a chance of 1 % is the simulator's for 188 of the 227 kinds, fewer for 37 and more for 2.

**What the health's misses are** (the 172 kinds above, a level each):

- **A health drain in its book:** 76, median 35.5 %, 72 of them over 10 %. The rating reads the most a drain takes, and in
  the simulator it takes nothing (section 3). The worst of all is one of these: the Crystal Shard (23616) at 60, 15 times
  the simulator's.
- **A body whose parts hit unlike:** 36, median 29.6 %, 23 of them over 10 %. The bestiary holds one part, the hardest.
  ACE takes the part of the attack's animation, or a random one (`GetAttackPart`, Monster_Melee.cs:590-631).
- **Other spells:** 48, median 8.4 %, 22 of them over 10 %. A caster's mana does not run out in the rating
  (`TODO(m6-creature-mana)`), and its heals and protections lengthen the kill, which the simulator's swings do not meet.
  The table's seconds are the kill without them. With them, 376 of the kinds that fall to his Academy Dirk at 40 last
  longer in a fight: 1.07 times in the median, 1.85 at the ninetieth hundredth.
- **None of these:** 12, median 7.2 %, 5 of them over 10 %. They hit him for 1 to 4, and 20 spawns are a small sample of
  the weapons they roll.
- **Read too low by more than 10 %:** kinds he kills within one or two of their casts. The rating counts attacks as the
  long run has them, where the first cast lands whole: for the 0.34 s of the Kilif Zefir (2610) at 20 it has 0.40 health
  and the simulator 0.62. And two Lugians at 40 and 60 (9398, 9397), whose arms ACE shuffles at spawn
  (`FindInventoryWeapon`, Monster_Inventory.cs:262-280): the simulator's 20 spawns held the rock 12 and 13 times.

**With his kits.** The simulator plays no heal of his (`TODO(fight-sim-swing-heals)`), so these fights are held against
lives played for this: 4,000 a fight, each hit and swing at the rating's own figures, a kit's motion, chance and roll as
ACE has them (`Healer.cs:118-300`), and his stamina back in whole heartbeats of 5 s. Of 1,206 fights of 1 to 10 of a
kind that he does not win without a heal, 409 end in "a heal gives less than they take" and were not played. In the
other 797 the rating's chance that he dies is off by 0.049 in the mean, and is 0.002 too high in the median. It calls 237
of them won at the bar of 1 %: 229 are, and the worst is at 4.0 % (ten Vile Scarecrows, 28881, at 30). It refuses 54 that
are under 1 %. `With_kits_he_dies_as_often_as_in_a_played_fight` holds ten of the 797.

## 9. The trivial cutoff's history

The owner picked the cutoff of section 5 from what past walks' fights cost her. `pwsh -File tools\fight-sim.ps1
trivial-history` reads them from the climbs' logs and writes `<repo>\cache\rating\trivial-history-<utc>.md`: every
fight, each walk, the fights by the creatures in them, and the tables below, under the walk's judge and under the
walk alone.

**The owner's two rulings** (2026-11-30, from the first table below):

1. **The cutoff is 5 %** of her maximum health: 158 of 487 walk fights run past, 1,708 s saved, 6 exceptions, 0
   retreats.
2. **A creature that will still be on her when she reaches the walk's goal is judged as the fight she will have
   there.** Its exposure does not end at arrival (section 5).

- **A walk's fight** is one fight-back of the skirmish, which runs only on a walk: a travel leg, a portal hop's walk
  or a quest walk. A hunting ground's fights are not in it. No corpse leg is in these logs: she did not die.
- **What it cost her:** the damage of the server's damage lines on her from the stop until the walk goes on, and the
  seconds between the two.
- **What the rating says:** `Trivial.OnWalk`'s share on the sheet nearest her level then, over
  `Trivial.ExposureSeconds` of the seconds she then ran to that walk's end at the walk's own measured pace. The fight
  at the goal starts from her health at the stop, full mana and the fight's retreat line, and is the followers alone:
  what stood at the goal is not read from the logs.
- **Not read:** whether a creature blocked her way, and what running past it would have cost her. The live cost is of
  the fight she stood and fought.

**The table the owner picked from**, the walk alone. Qwinnie's six climbs (2026-11-26 to 2026-11-30, levels 54 to 85)
and Dora's run B, read 2026-11-30 21:44 UTC (`<repo>\cache\rating\trivial-history-20261130T214444Z.md`): 501 walk
fights, 9,657 s and 9,425 health in all, three retreats and no death. The rating has a number for 487; the other 14
name no creature.

| Cutoff | Fights run past, of 487 | Their live cost: median, worst | Seconds saved | Cost her the cutoff or more live | Retreats among them |
|---|---|---|---|---|---|
| 1 % | 102 (21 %) | 0.0 %, 117.8 % | 1,103 | 14 | 0 |
| 2 % | 118 (24 %) | 0.0 %, 117.8 % | 1,299 | 9 | 0 |
| 5 % | 158 (32 %) | 0.0 %, 117.8 % | 1,708 | 6 | 0 |
| 10 % | 218 (45 %) | 0.0 %, 117.8 % | 2,780 | 11 | 0 |
| 15 % | 258 (53 %) | 0.0 %, 117.8 % | 3,309 | 9 | 0 |
| 20 % | 291 (60 %) | 0.0 %, 117.8 % | 3,978 | 9 | 2 |

Only a sheet that records her save is rated (section 8, L4), so her levels 54 to 73 are read on the level 72 sheet.
Under level 70 that sheet is more than two levels above her: it makes her stronger than she was and the share too
small. The same table for the 282 fights whose sheet is within two levels of her:

| Cutoff | Fights run past, of 282 | Their live cost: median, worst | Seconds saved | Cost her the cutoff or more live | Retreats among them |
|---|---|---|---|---|---|
| 1 % | 45 (16 %) | 0.0 %, 117.8 % | 550 | 9 | 0 |
| 2 % | 50 (18 %) | 0.0 %, 117.8 % | 586 | 6 | 0 |
| 5 % | 68 (24 %) | 0.0 %, 117.8 % | 819 | 3 | 0 |
| 10 % | 103 (37 %) | 0.4 %, 117.8 % | 1,436 | 4 | 0 |
| 15 % | 130 (46 %) | 0.0 %, 117.8 % | 1,798 | 6 | 0 |
| 20 % | 151 (54 %) | 0.0 %, 117.8 % | 2,193 | 6 | 1 |

What the table shows beside its numbers:

- **The seconds of the walk left decide the share.** A creature that keeps her pace is counted for all of them. One
  met at the start of a long walk is over every cutoff; one met a few metres from the goal is under every cutoff.
- **The worst case is at the goal.** Eight Tuskers stopped her 5 m from the Tusker Barracks' entry (m6r1, 02:03:38
  UTC, level 73): no seconds of the walk were left, so the share is 0, and the fight cost her 311 health of 264 with
  heals. Three Stinging Chitticks at an entry front (r3, 2026-11-27 12:35:00, level 76) cost her 27.3 % the same way.
  The walk alone lets her reach the goal with them on her. The owner's second ruling answers it.
- **The retreats.** Dora's (run B, 18:57:50, one Tusker Worshipper, 152 of 196) is rated 18.7 % and cost her 22.4 %;
  her second (19:03:06, a Guard and a Worshipper) 22.9 % and 33.2 %; Qwinnie's (r2, 2026-11-26 14:12:21, two
  Worshippers) 19.0 % and 18.5 %. A cutoff of 15 % or under runs past none of them.
- **The Minor Smoldering Stone walk** (m6r1, 2026-11-30 00:13:23 to 00:16:25, level 72): eight fights, seven of them
  her own pulls, 74 s in all, 3 health lost, her health never under 246 of 263. Six are rated under 1 %; the Shadow
  Wisp is rated 23.9 % and the Wily Monouga 14.0 %, with 82 s and 80 s of the walk left, and neither hit her.

**With the fight at the goal.** The same command at 2026-11-30 22:39 UTC, on Qwinnie's nine climbs' logs and Dora's
runs (`--climb-logs` with the sprint runs and Dora's game logs), both rules on the same fights
(`<repo>\cache\rating\trivial-history-20261130T223948Z.md`): 538 walk fights, 523 with a number, 10,576 s and 10,328
health in all. In 417 of the 523 a creature is still on her when she arrives, and 33 of those fights at the goal are
not won.

| Cutoff | Rule | Fights run past, of 523 | Their live cost: median, worst | Seconds saved | Cost her the cutoff or more live | Retreats among them |
|---|---|---|---|---|---|---|
| 1 % | the walk alone | 63 (12 %) | 0.0 %, 117.8 % | 753 | 8 | 0 |
| | with the fight at the goal | 43 (8 %) | 0.0 %, 10.0 % | 405 | 3 | 0 |
| 2 % | the walk alone | 79 (15 %) | 0.0 %, 117.8 % | 948 | 6 | 0 |
| | with the fight at the goal | 62 (12 %) | 0.0 %, 10.0 % | 617 | 2 | 0 |
| **5 %** | the walk alone | 124 (24 %) | 0.0 %, 117.8 % | 1,433 | 5 | 0 |
| | **with the fight at the goal** | **96 (18 %)** | 0.0 %, 10.0 % | **973** | **1** | 0 |
| 10 % | the walk alone | 189 (36 %) | 0.0 %, 117.8 % | 2,370 | 8 | 0 |
| | with the fight at the goal | 146 (28 %) | 0.0 %, 23.5 % | 1,541 | 2 | 0 |
| 15 % | the walk alone | 248 (47 %) | 0.0 %, 117.8 % | 3,291 | 8 | 0 |
| | with the fight at the goal | 193 (37 %) | 0.0 %, 23.5 % | 2,187 | 1 | 0 |
| 20 % | the walk alone | 277 (53 %) | 0.0 %, 117.8 % | 3,821 | 6 | 0 |
| | with the fight at the goal | 223 (43 %) | 0.0 %, 23.5 % | 2,621 | 1 | 0 |

On the 298 fights whose sheet is within two levels of her, 5 % runs past 26 for 271 s with no exception (worst live
cost 3.0 %), where the walk alone ran past 43 for 583 s with 3.

- **The walk alone reads lower here than at 21:44** (124 of 523 at 5 %, where the owner's table has 158 of 487). Two
  things moved. Three more climbs are read (r1, r4, r5), and m6r4 had run on. And the rating reads more damage from a
  creature since 22:07 UTC (what its weapon adds to a hit, its debuffs on her and its life spells): on the 21:44
  report's own logs the walk alone now runs past 120 of 495 at 5 %, for 1,334 s, with 5 exceptions (the same command
  with `--climb-logs` naming r2, r3, the four m6r climbs and Dora's logs, 2026-11-30 22:47 UTC).
- **The two named exceptions are no longer trivial.** The eight Tuskers (m6r1, 02:03:38 UTC): 0.0 % on the walk
  alone, 372.7 % with the fight at the goal (eight on her, won with heals in 53.3 s, 209.6 health lost on the mean,
  976.4 at the p95 hit); it cost her 117.8 % live. The three Stinging Chitticks (r3, 2026-11-27 12:35:00): 0.0 % on
  the walk alone, 286.8 % with the fight, which is not won (26.2 s, 172.4 lost on the mean); it cost her 27.3 % live.
- **The one exception left at 5 %:** two Glacial Golems on the Minor Sparking Stone walk (r2, 2026-11-26 12:09:01,
  35.8 s of the walk left), rated 0.9 % because she outruns them, cost her 10.0 % in the fight she stood and fought.
- **The retreats** are rated 45.1 % (r2, 14:12:21), 412.6 % and 779.4 % (Dora's run B): none is run past at any
  cutoff in the table.

## 10. Calibration in play

`Calibration` blends three measures of live play into the rating's inputs. It is an extra outside the owner's bar,
which is judged with it off (ruling 8). Nothing in the game asks it: the option that was to switch it
(`--rating-calibrate`) read nowhere, so it is taken out, and a caller will pass the `CalibrationMode`. `Off` logs
nothing; `Report` logs every blend and changes nothing; `Apply` uses the blends.

| Input | Derived | Measured | The rating's own error |
|---|---|---|---|
| Her land share on a kind | `BoltRating.LandChance` | `KillRate.LandShare` from her landings and resists on the kind | 0.6 % (`Calibration.LandError`) |
| Her cast cycle of a spell | The server's cast seconds and her loop's | `CastCycleMeter.TryMoments`: the fight's own cycles, their sum and sum of squares | 0.8 % (`Calibration.CycleError`) |
| A kind's damage a second on her | `Incoming.PerSecond` | The threat board's hits, damage and biggest hit of the kind over the seconds it was on her | 10.4 % (`Calibration.DamageError`) |

The three errors are L1's medians against the simulator in section 8's table (`rate-check`, 2026-11-30 18:16 UTC): "her
land chance", "seconds a kill, the same spell with no opener" (her cycle scales a kill's seconds one to one) and
"health a second with one on her".

- **The samples a measure needs** (`Calibration.Needed`) are the count at which the standard error of its mean is
  under the rating's own error for that input. The error of a mean falls with the square root of the count, so from
  `n` samples with a relative error `r` the count is `n x (r / the rating's error)^2`. It is never under 20
  (`Calibration.MinSamples`): the bar reads live play only for kinds fought at least 20 times (ruling 8).
- **Under that count the input is the derived value.** No blend changes a number with fewer samples.
- **From there** the two are weighted by the inverse of their squared errors: the measure's standard error, and the
  rating's error as a share of the larger of the two values.
- **The measures' errors.** A share's is the square root of `p (1 - p) / n`. A cycle's is its samples' spread over the
  square root of their count. A damage rate's is an upper bound: the hits land as they come, the board keeps no
  squares, and a hit between 0 and the biggest has a mean square of at most the mean times the biggest, so the error
  is at most the square root of `hits x mean hit x biggest hit` over the seconds.
- **The log.** `Blend.Use` writes one line for every blend unless the mode is off: the input, the derived value, the
  measured value with its error, the samples of the samples needed, and what it uses or would use.
- **Into the rating** (`apply` only): `Calibration.Her` sets her loop's seconds to what the cycle holds over the
  server's cast seconds; `Calibration.Kind` scales a kill's bolts, seconds and mana by the derived land chance over
  the blended one, the opener's left as they are; `Calibration.On` scales a kind's hits a second, their sizes and the
  p95 hit left as they are.

Not done: a kind that never hit her has no rate to blend, so the calibration never lowers a kind to nothing; a kind
the rating reads no damage from is left as it is and named (`TODO(rating-calibrate-zero-incoming)`); the kind's own
regeneration over the added casts is not rated again.

## 11. In play

Automatic level-up hunting always uses the live rating. Older `pick` and `--rating-in-play` values
cannot disable it. The standalone report API remains available for diagnostics. See
[Dungeon fit](dungeon-fit.md#automatic-discovery) for how generated areas enter the catalog.

The game and headless client both run `LiveHuntSelection` after the level-up job ticks.
Headless takes its area rules from `--settings-file` when supplied and uses the initial character
settings otherwise. It builds maps in memory. The game can also reuse maps from its user data.

**The tables and the maps** belong to `RatingDesk`. The host creates the desk when the dats are available.
It builds the tables and maps on demand and shares them with the outfit search.

**What runs where**

| Step | Thread | When |
|---|---|---|
| Spell and attack tables (`RatingTables.FromDats`) | Dedicated background thread | Once, on first use |
| Live sheet and body (`HerSheetLive.FromState`, `RatingPlay.BodyOf`) | Game thread | At startup, buff cycles and changes to the character or destination in automatic mode |
| Ground maps (`RatedGroundMaps.For`) | Dedicated background thread per map | One at a time, including ahead of the first departure in automatic mode |
| Scoring and selection (`RatedSpotHer.Of`, `SpotRanking.Rank`, `GroundPickRule.Decide`) | Dedicated background thread per pick | After the last map |

`RatingPlay` waits for each job to finish before submitting the next one. The [movement planner](thinking-thread.md#6-the-loads)
can calculate a walk throughout the pass. The departure check in town still waits for a current pick.

**The maps.** `RatedGroundMaps` builds a dungeon ground's map with the converter's own code (`DungeonMapBuilder`,
`SpotFacts`, `DatSpotWorld`) from the player's dats and the ground's profile: its arrival, its entry and exit, its
generators and slots. It reads no world SQL and nothing under the repository's `cache/`. A map is kept as a file in the
app's user data, `user://rating/maps/<ground>-<hash>.json`; the hash covers the map format's version, the dats'
iterations and the profile's part of the map, so a change to any of them is another file.

- `TODO(rating-map-slot-points)`: a profile's slot names its cell alone, so the map stands each slot at its room's
  middle. The offline maps read each slot's own point from the world SQL.
- `TODO(rating-map-objects)`: a profile places no doors, levers or plates, so the map's ways are the room graph's.
- Outdoors, the estimate uses the circuit distance, run speed, encounter yield and the share of eligible
  kinds that can be killed safely. It assumes equal frequency within the encounter band. Outdoor estimates
  lack the detailed pack and line-of-sight data available for a dungeon.
- A map that is not there yet is a named wait: `rating-pick: waits: ... the pick waits for the maps of N grounds`.
  Today's ground stands meanwhile.

The first build, measured by `RatingPlayTests.Every_hand_ground_s_map_is_built_from_the_dats_and_its_time_is_written_out`
(`Tier=Timing`; a Debug build at below-normal priority on one thread, 2026-11-30): the 18 dungeon grounds of the
embedded profiles took 132.0 s in all, from 2.6 s (tusker-retreat) to 17.2 s (black-spawn-den-aluvian). A map read
back from the user data is rated in the same pass with no build.

**Picking a ground.** The character's `[Grounds]` section controls eligibility. An `auto` entry
is always considered. A level range includes both endpoints. An omitted or `command` entry requires
an order, and `never` blocks the destination. The client checks these rules before loading a map
and again before departure. A quest or explicit command keeps its objective.

The rating checks the whole route from town including the entry portal. Both trips to Tusker Island start at
level 10. The Refuge route permits the Lodge at 10 and the Cave at 12. The Facility Hub route to either opens
at 15. Abode opens at 20, Habitat at 25, Quarters at 30, Barracks at 40 and Armory at 50. These are admission
levels. A switch must also pass the character's gate, the route safety checks and the combat estimate.

The Aluvian Black Spawn Den has a level 20 entrance (world portal 7242). Its first trip goes
through the Town Network to Fort Tethana. The route bends at 0x1C8E002D to reach the descent
to the tie point. This bend applies even at the level cap. A confirmed primary tie and a
usable recall permit a return without the walk. The rating uses the route's straight-line
distance hints for every trip. `DenAccessDatTests` checks the outdoor legs and portal range
on the terrain. It does not test the creatures along the road.

`GroundPickRule` takes the better of a stationary spot and a walking tour at the measured pace (`SpotHer.LivePace`) with a
modeled pack death probability of at most 1%. It estimates net XP per hour using the current run speed, the
admitted route's walking distance, a normal buff cycle and the default town trip duration. A completed hunting
cycle contributes actual combat XP divided by elapsed time including travel, restocking and recovery. The latest
eligible cycle per ground is kept in memory. A full cycle weighs as much as the prediction. Its weight halves
every five levels. Short samples (under five kills or one minute), quest errands, trials, turn-ins, assisted
placements, grants and reconnects are excluded. The log shows the model and any measurement separately.

One who swings is picked for by the same rule. [hazzard.md](hazzard.md), "Where he climbs", has his picks.
His sheet is read only while his weapon and his shield are in his hands and the server has shown them and what he
wears (`HandsSeen`). During a swap for a wand, or right after a login, it would hold no swing: no kind would have a
figure and the pick would be none. A pass waits for his hands, 60 s at most (`RatingPlay.HandsWaitSeconds`). Then he is
rated as he stands, under `TODO(rating-hands-wait)`. A change of what is in his hands asks a new pass, in the field too.

The first choice maximizes net XP per hour among eligible areas. Once hunting, the character
keeps that area until another eligible area improves the estimate by at least 20% or the current
area becomes ineligible. The switch takes effect in town. A trial, a directed hunt or a quest
takes priority.

```
rating-pick: mode=report buff_cycle=N today=<key> today_xp_h=<n> rated=<key> rated_xp_h=<n> gain=+x% bar=+20% survives=yes|no|unknown would=stay|leave acts=no|switch|switch-at-town why=<rule> at=run-start|buff-cycle|asked-again sums_ms= sheet_ms= grounds= rated_grounds= kinds= maps_built= maps_built_ms=
rating-pick: ground=<key> xp_h=<n>|unrated open=yes|no generated=yes|no why=<the ranking's reason, or the named gap>
rating-pick: candidates: buff_cycle=N at=<as above> level=<n> hand_written=<n> generated=<n> (<the grounds folder, or that none was given>); passed over: <key: why; ...>
rating-targets: ground=<key> eligible kinds for level-up hunting=[<wcids>]
rating-targets: ground=<key> report-only: kinds=<n> agree=<n> differ=<n>: <name> (<wcid>): the list fights it, the rating would skip it: <why>; ... (the ground's own list stands; ...)
```

#### Live hunt targets

For each dungeon the planner reads the reachable spawn slots and the character's current kills,
including recovery time. It skips exit NPCs, explicit safety exclusions, unknown and unattackable
creatures. A generated profile's old assessment of a monster expires when the live sheet is rated.
`RatedTargets.Choose` removes kinds that exceed the risk limit or lower XP over a respawn cycle.
The route scorer, respawn schedule and live fight use the same set for voluntary attacks. Other
creatures still contribute to alerts and pack risk, and the character can defend against them.

The hunt needs a usable, surviving plan. Missing data, a failed route or an empty target set
cannot cause a fallback to an authored list. Directed kills, item hunts and fixed-spell jobs retain
their objectives.

**The start pick** (`at=run-start`, `buff_cycle=0`). A run that starts in town has made no buff cycle, and its first
one can be most of an hour away, so the run's start is rated too.

At home the host preloads maps, then reads the buffed sheet before departure. A reconnect
in the field requests an assessment on arrival. A replacement sheet invalidates the previous
departure plan. If the rating never returns an assessment within the measured cold-build
bound of 149.2 seconds, the unverified departure still stops with `failed:no-eligible-hunt`.

A completed assessment with no eligible destination keeps her at home. The live host
rechecks after the same interval or sooner if her sheet changes. A refused hunt or a failed
outbound journey triggers an immediate reassessment with that ground set aside for a buff
cycle. A pending replacement gets its turn before the old ground can block departure.

One who swings asks his stops at home again when none has found a ground for a whole interval
(`FirstPickGate.HomeStopsDue`): the bot's if its round is due, and a pass if lines of his own are.
The next assessment then weighs him with them. Each time is a warning in the log,
`TODO(rating-no-ground)`, with his level and how often it was. His safe grounds hang on lines that run out while he waits
(`CharacterRole.AsksAgainWithoutGround`). A war mage only waits for the next assessment.

A run the host builds after a move counts its buff cycles from 0 again; the rating says so once
(`rating-pick: a new run counts her buff cycles from 0`) and rates at that run's next buff cycle.

- `today` is the ground she would otherwise set off for: the run's ground, or under her own switch the ground her own
  rung choice names (`RungChoice.DisplacedGround`).
- A candidate is a rated ground that is open to her level and that she survives: the ranking scores only spots and
  rounds whose packs she survives at the death bar, judged strict (section 4). A dungeon needs an
  entry in its profile and a usable route. A recall-or-tie route alone cannot establish entry.
  Outdoor grounds can also be reached on foot. Generated grounds
  need a valid proof and a travel route. The log lists each reason a ground was passed over, including
  set aside for a buff cycle, held at launch, under the vitae hold, or not `auto` in her settings file
  ([session.md](session.md) section 220).
- **report** changes nothing she does.

**Her own switch** (`RatedSwitch`, with **on**; the owner's rulings of 2026-11-30 in
[autopilot-rules.md](autopilot-rules.md), "Picking a dungeon"). It has no travel of its own:

1. **In town, with a pick that wants a switch,** it asks the run a hunt order for the ground
   (`AutopilotScenario.AskOrder`; the order's id begins `rating-`, its end is `HuntUntilKind.Rating`). Out of town it
   waits by name. A new level gate can bring the next supply visit forward once at a lull
   under [the early supply visit rule](autopilot-rules.md). An order she leaves town with
   before its take is taken back.
2. **The run takes it as any hunt order** (`HuntTake`, at the known state at home; a trip's end in town makes no way
   back while it waits). The lease it arms steers her rung choice in `RungOwner.Decide`, the one owner of the rung
   (M6 D93), with the reason `order-hunt:rating-<cycle>-<n>`. The host's move-on builds the next run on the ground,
   and the travel and the ground's load are the hunt order's.
3. **The holds bind it.** A shut gate at the take refuses it (`refused:gate-shut:<rung>`). At the way out a shut
   gate, a held approach (a ground set aside among them) or the vitae hold refuses it
   (`RungOwner.SelfSwitchHeldBy`). She chooses again among the remaining eligible grounds. Under the settings file's `gates = ignore` a gate holds it no more than her own rung.
4. **Re-evaluation.** Changes to level, trained skills, gear, enchantments, spells and recent results
   can trigger a new comparison. The current hunt has the switching margin while it remains eligible.
5. **A pick is not carried stale.** Sums made at another level, or weighed against another ground than the one she
   now sets off for, are not acted on, and the grounds are rated again on her live sheet (`RatingPlay.RateAgain`).
   A change in level, XP spent, spell count, enchantments, town gear, recent hunts or fallback destination triggers
   another pass in automatic mode. Returning to town refreshes the comparison before a new switch.
6. **An order outranks it.** A `hunt` order's take ends her switch (`cancelled:hunt-order`, `OrderLeases.YieldsTo`).

```
rating-switch: asked: buff_cycle=N from=<key> from_xp_h=<n> to=<key> to_xp_h=<n> gain=+x% bar=+20% survives=yes (death bar 0.01, rated strict) generated=yes|no why=<the ranking's reason>: the hunt order rating-N-n is asked ...
rating-switch: switched: <the same numbers> order=<id>: ... the ground's own stock lines: ...; warnings at the take: ...
rating-switch: stays|ends|re-based|stale|waits|dropped|refused|over: ...
```

The HUD says it in `AutopilotPlain.SwitchWhy` and `SwitchStory`, from the lease's own numbers: "Moved to the Tusker
Quarters: it pays 28 % more experience an hour than the Armory at her level."

`TODO(rating-switch-live)`: the switch is proved by scripted tests only; no live run has taken one yet. The start
pick and its wait are proved the same way.

On Dora: `pwsh -File tools\dora.ps1 -SkipBuild -OwnMinutes <n> -Rating on` plays her own ladder with no order
([session.md](session.md) section 219).

- The live rating reads Run and Jump from the character. A missing skill keeps routes requiring a jump closed.
  `TODO(rating-live-quests)` still applies to portals requiring quest flags.

**The files for the MCP.** With a steer folder, each pass writes `rating-sheet.json` (her built sheet,
`HerSheetJson`) and `rating-pick.json` (every ground's row, the pick and the named gaps) there. The MCP's `rate` reads
them ([instructions.md](instructions.md), section 7). Of one who swings the sheet's file holds his part too, and `rate`
names his weapon, his attack skill and his stamina, with `his_swing` in place of her bolt. His fight has the stamina it
leaves in place of the mana, and its reason in his own words (`GroupRating.ReasonFor`).

**Generated grounds.** `tools\auto-ground.ps1 -Rating` takes her numbers from the rating on the run's `sheet.json`
(`AutoGroundHost.RatedOf`), and the run's `kills.json` and `packs.json` are not read; without the switch the
simulator's files are read as before ([session.md](session.md) section 217.1).

- **Targets** (`RatedTargets.Choose`, ruling 6): a kind is a target when hunting it does not lower her experience an
  hour. Over one respawn cycle (the slots' mean generator delay) she kills every slot of the kinds she hunts once; the
  hour is that experience over the cycle, or over the seconds the kills take when they take longer. The kind with the
  poorest experience a second is dropped while dropping it raises the figure. A kind she loses to alone, or has no kill
  of, is avoided.
- **Pack cuts**: `AutoGround.PackCuts` is unchanged; the pack verdicts it reads are `GroupRating`'s through
  `RatedSpotHer` (a fight the rating calls lost counts as certain death).
- The picture step of `auto-ground.ps1` still names the run's `kills.json`; with `-Rating` on a run that has none the
  picture is not drawn and the script says so.

## 12. An outfit's score

The default `--outfit-score=on` ranks complete outfits. The first question is whether she survives the ground's
reference pack. At most one fight in a hundred may be lost (`GroundPickRule.DeathBar`). If neither outfit qualifies,
the lower loss rate wins. If both qualify, the larger equipment score wins. The combat simulator still reports XP
per hour and health lost per fight in their own units.

### Equipment points

`Quartermaster/GearRating.cs` defines the mage's preference weights. These are policy choices. The game supplies
the appraisal, skills, activation rules and spell rows. `OutfitTerms.Evaluate` adds the breakdown to the combat verdict
for the resulting outfit. A swap loses the lines on every displaced item and keeps those on everything else, including
the caster in her hands. For a ring or bracelet the single-piece judge tries each unpinned side.

| Contribution | Points |
|---|---|
| Useful cantrip | 100 per tier from Minor (1) through Legendary (4) for an attribute or a useful trained, specialised or planned skill |
| Melee defense imbue | 20 per piece, the same points per skill point as Minor Invulnerability (ACE spell 2550 gives +5). Each stacks independently of mana and Arcane Lore. |
| Other defensive cantrip | 30 per tier for armour, wards, vitals and regeneration |
| Base armour | Up to 10 per covered part, multiplied by `level / (level + ArmorReport.ArmorMod)` using the item's own armour level |
| Resistances | Base armour points times one quarter of the sum of the mean protection across damage types and the mean on the ground, each protection limited to 0–2 |
| Workmanship | `2 / sqrt(workmanship)` per armoured part with known positive workmanship. Lower is easier to tinker. |
| Ordinary beneficial spell | `0.5 × (1 + power / (100 + power))` per built-in line. Even the strongest is worth less than a point because the mage casts her own buffs. |

The live and projected sheets also add one Melee Defense per imbued piece after the weapon modifier, following
ACE `Creature.GetEffectiveDefenseSkill` and `GetDefenseImbues`. The [Peridot selection rule](wren.md#choosing-a-peridot-target)
uses the same scoring for a simulated success as for the returned item.

Only active spell lines count. An already lit piece keeps its magic. Otherwise the item needs current mana above one and
must meet the activation requirements at the lore being evaluated. The strongest tier of each cantrip line and the
strongest ordinary buff of each category count once. Item enchantments that act on individual pieces count separately.
Temporary casts on gear supply no built-in spell points. The armour and resistance terms use the same underlying
item values as the combat sheet. Outdoors, protection is averaged over the damage types of all the planned grounds.

`OutfitScore.Gain` adds the difference in equipment points to ten times the natural log of the ratio of the two
XP rates (new over old). With `--outfit-armour=on` it also adds twice the natural log of the ratio of health lost
per fight (old over new). Each input is floored at one and an unread pair adds zero. This makes the same proportional
change worth the same on every ground. The swap margin applies to the combined point gain. Lore spending converts
the alternative skill training's rate gain to the same units. The survival check always comes first.

Combat-only comparisons, including the simulator calibration below, retain percentage gains and the optional health
tie break. The combat cache can serve two outfits with identical sheets. The equipment comparison still reads each
outfit's own workmanship and spell lines. Frozen searches cache each piece's contributions per lore level, and the
gear keep reuses the search's pool and combat cache.

### Combat estimates

The health contribution uses `Fast` even for exact finalists. The spot ranking itself does not report health.
The incoming model has a known calibration gap. On the Armored Tusker it reads about half of what Qwinnie took live
(m6r6 one-window.log, 2026-12-08 00:26:55 to 00:27:05 UTC, 21 hits for 118 health, compared with a mean hit of 2.7
at 24.8 attacks a minute in `fight-sim matchup 11540 --her Qwinnie`). Whether the gap depends on armour is unknown.

- **`Exact`** ranks the ground's map on the outfit's sheet (`RatedSpotHer.Of` at the death bar, then
  `GroundPickRule.Rate`). It is one spot ranking: seconds of work. Where it reads no death figure it counts 1
  (`TODO(outfit-exact-death)`).
- **`Fast`** rates the ground's reference pack (`GroupRating.Of`) as the spot ranking judged it at its best spot: each kind
  rated for the fight (`RatedSpotHer.ForFight`), her bars at the pull's lines plus what the spot's idle seconds a kill
  give her (`SessionStart.AfterIdle`, `MapSpot.IdleSeconds`). Its floor is then the exact score's judgment of that
  pack on the same sheet, with no tolerance between them (`OutfitScoreTests`). Its seconds are the fight's, her heal casts in it,
  then the mana it leaves owing at her rest's mana a second, and the health it leaves missing at her heal's rate and
  its mana, as the simulator's all in counts them. It allocates nothing beyond its reason line. One who swings owes his
  stamina in place of mana, at his rest in peace, and his kits give the health (`SheetSwing.RestRates`).
- **The reference pack** of a ground is the kinds and counts of the pack the spot ranking judges where she stands at its best
  ranked spot on her sheet as she stands: the creatures that notice her there and the friends they alert, of them the ones
  that reach her (`SpotRanking.StandingPack`, the same `PackOf` that `StandWith` judges before it scores a hit; not
  `MapSpot.Wakes`, which also counts the ones that do not reach her; the spot's hits, one of each, when none reaches her),
  worked out once a ground and level on the
  map's below-normal thread (`OutfitScoreDesk`). The work is begun ahead: the autopilot asks `OutfitScoreDesk.Settle`
  for the ground she is on or setting off for every frame, and the town visit asks it at the gear phase's start. The
  visit's wear judges then wait for it up to `OutfitScoreDesk.WaitSeconds` (the outfit search's bound), before the
  gear phase's wear pick and before the equip pass. Past the wait one line names the ground and the wait
  (`TODO(outfit-score-late)`), and the judges used with the option off decide. No retry.
- **Every judgment says which:** where the terms are not at hand, each verdict the judges used with the option off make
  carries the reason (`outfit score (report): not judged: the reference pack of <ground> is being worked out; ...`;
  `GearContext.OutfitAbsent`), so a report run's judgments each show the score's verdict or why it has none.
- **One who swings has no other judge** (`WearTerms.FightsAlone`): the judges used with the option off price a mage's
  casts. Where the terms are not at hand he keeps what he wears, and each verdict says why.
- **The judges** (`WearScore`, when `GearContext.Outfit` is set): the refusals stand (unappraised, pinned, wield, the
  load's stop, a part left bare, the lore review). The great-cantrip guard, the family order, cantrips first and the
  robe guard are not asked. The single piece's judge takes `Fast`: in a free slot any gain is worn; a swap that gains
  over the swap margin is not made piece by piece. It is a review: the gear keep decides the piece when it acts and has
  judged it (section 14, "The sale"), else the piece is kept for the next visit's review. The set judge takes `Exact`
  where it may run; on the game thread it takes `Fast` (`TODO(outfit-exact-off-thread)`). The gain is
  `OutfitScore.Gain`, the floor first. Its part `outfit` carries both rates and both survive flags. With `report`, the
  score's verdict is written beside the judge's own (`outfit score (report): would ...`), and the judge's own is acted
  on.
- `--outfit-search` is section 13, `--gear-keep` section 14, `--outfit-outdoor` section 15.

**Against the simulator.** The variants were run on Qwinnie's saved sheet at level 60
(`tools\fight-sim.ps1 sheet --her Qwinnie --sheet-file cache\m6\armour-keep\qwinnie-60.sheet.json`). The base is
`matchup 11540 --her-sheet` that file. Each variant is `matchup 11540 --her Qwinnie --set "..."` (`--her-sheet` refuses
`--set`); the base on the shard reads the same within 0.2%. The client is `Fast` on one Armored Tusker on the same
sheet (`OutfitScoreCalibrationTests`), in millions of experience an hour:

| Variant | Client | Simulator, all in with her heals, 1 on her |
|---|---|---|
| as she is | 27.96 | 32.34 |
| Major War Magic | 28.59 (+2.2%) | 33.16 (+2.5%) |
| Epic War Magic | 28.88 (+3.3%) | 33.33 (+3.1%) |
| Legendary War Magic | 29.13 (+4.2%) | 33.92 (+4.9%) |
| Major Focus + Major Willpower | 29.21 (+4.5%) | 33.26 (+2.8%) |
| Major Mana Conversion | 28.36 (+1.4%) | 32.56 (+0.7%) |
| Major Endurance | 27.96 (0%) | 32.42 (+0.2%) |
| full suit (7 Majors) | 31.23 (+11.7%) | 36.97 (+14.3%) |

Every pair the simulator separates by more than its run-to-run spread of 3% is in the same order, and no gain has the
opposite sign. The client column was read before the rating took her opener, presses and heal at the level her fight
casts at its own chance. With those levels the same variants rank in the simulator's order, each within 0.8 points,
and the rest's heal and the mana price are explained there (section 8, "The gear variants").

## 13. The outfit search

### When a change pays for itself

On the Dec 20 Armory visits at 22:12 and 23:15 UTC, second passes took 73 and 80 seconds of casting for
17 casts each. Two hunts lasted 50 and 51 minutes. `OutfitPayback` estimates 4.5 seconds per extra armor line,
once per outfit even if several pieces change. It counts active lines from the worn ledger that the incoming
pieces lack. Lines within two minutes of refresh are already due for the purpose of this estimate. In the field
only the lines the ground maintains count.

Over the shorter of 50 minutes and the next charged refresh, the seconds gained are the interval times
`1 - worn XP/h / proposed XP/h`. Defer a marginal set when those seconds cannot cover the casts. Empty-slot
fills, an improvement from unsafe to safe, a 5% cut in health lost or a 0.1 percentage point reduction in
death chance bypass the delay. Jewelry alone has zero armor casts. Mixed sets stay together because the
score was computed for the entire set.

The keep still evaluates the original winner. For carried armor the field check can wake at the refresh
window or on a new find, with a fresh search and all normal quiet and snapshot checks. A visit reevaluates
all owned pieces. A delayed answer never authorizes a later swap on its own.


`--outfit-search=off|report|on` (default on, by the same proof; it needs `--outfit-score`, and without it logs
`TODO(outfit-search-needs-score)` and reads off). The code is `Session/Quartermaster/OutfitSearch.cs`, the town visit's
hook `Session/Scenarios/Journey/ResupplyStation.ArmourSet.cs`.

- **The pool** is everything she owns (`ArmourStore.ViewAll`): worn, her packs, her book of the bot's bank, and the
  villa's armour book. Armour, clothing and jewellery; the caster stays in every outfit's sheet and is not weighed. Out:
  unappraised, a wield unmet, a defence skill needed. The villa's book records body armour only, so villa jewellery is
  not in the pool.
- **Dominance** (`OutfitVector.Dominates`): within one shape (a coverage, or a jewellery slot set) a piece goes when
  another has at least its strength on every spell line (the extract's value; a multiplier's distance from 1), its armour
  level and protection against each damage type, lights no later, is no heavier and has equally good or better workmanship. A ring or a bracelet goes only when two others dominate
  it. A worn or pinned piece never goes. Equal pieces keep the lower guid.
- **Body coverage.** The search starts with pinned pieces and tries legal covers of all parts she already covers.
  It tries higher-scoring pieces first, up to `ArmourSetRule.MaxSets` covers. A previously armoured part must retain
  armour. If worn gear is unread the visit defers the search.
- **Free places.** For the top `CoversFilled` covers and her own, the search fills bare body parts, underwear and
  jewellery greedily by the positive gain over the current outfit. It then tries single replacements, including each
  body piece of the same coverage now that jewellery may duplicate a line. Pins stay put.
  A mage's free place also takes a piece that only lights a line and lowers nothing. For one who swings it asks a gain
  (`OutfitTerms.FillsOnGain`), so a line his fight does not feel fills nothing.
  The cover limit and greedy fill bound the work, so the result can miss an improvement requiring several simultaneous
  changes.
- **Her empty places:** what she wears, its free places filled the same way with no replacement, is scored too
  (`OutfitProfileRun.Filled`) and joins the finalists. An empty place asks no margin: when no outfit beats hers over
  the margin and the filled one does not lower her score (`Compare` at or above zero), it is the pick
  (`OutfitProfileRun.Fills`), and the plan wears it. Nothing comes off, the swap puts on any new clothing, and the
  single-piece pass puts on the jewellery it names. The log says "for her empty places, which ask no margin".
- **Finalists:** the best `Finalists` by `Fast`, and what she wears; their `Exact` scores follow.
- **Off the game thread.** The game thread only freezes the inputs (`OutfitSearch.Begin`): what she owns and wears,
  the pins, and her state as a sheet reads it (`OutfitScoreDesk.Freeze`, `HerFrame.Frozen`: her qualities copied,
  the caster in her hands, what she wears now, and the ledger's armour lines on every piece she owns for every rated
  damage type). The profiles' terms read their sheets from that frame (`OutfitTerms.Over`), and the pool reads its
  skills. The gear worker builds the pool, runs the search, scores the finalists, picks an outfit
  and prepares its report in one job (`OutfitSearchStart.RunAndPick`, `OutfitScoreDesk.Plan`).
  It reads only the snapshot. A sheet that asks the
  lines of a piece the frame did not list throws `TODO(outfit-frame-unlisted)`. The station begins the job
  (`ResupplyRun.OutfitBegin`) and waits for it at the step that needs its answer (`ResupplyRun.OutfitAwait`), up to
  `OutfitSearch.WaitSeconds` counted from that wait; past it, or when the job throws, she keeps what she wears and the
  log names `TODO(outfit-search-late)` or `TODO(outfit-search-failed)`. The game thread applies only a completed plan.
  The wait logs the overlap (`outfit: overlap at ...`): how long the visit went on after the job began, whether the
  job was done by then, its own run on the thinking thread and the wait, in ms. A piece she came to own, or lost,
  after the snapshot is named in a warning; the plan stands as made over the snapshot, with no rerun.
- **On four cores** (`OutfitSearch.Cores`, the owner's ruling in docs/thinking-thread.md): the job shares its scores
  with three below-normal helper threads (`BelowNormalGang`). The profiles run side by side, the fills of a profile
  side by side, and each step's outfits (the covers to rank, a fill's candidates) are scored on the helpers before
  the step reads them in order; the finalists' exact scores are shared the same way. Every order is read as one
  thread reads it, so the picks, finalists, scores and sheet counts are those of one core
  (`OutfitSearchTimingTests.Four_cores_pick_what_one_picks`). `Compare` picks, and the pick replaces what she wears only over the swap margin (her empty places above
  ask none).
- **The health key** (section 12, `--outfit-armour`): at `on`, every order here (the covers, the fills, the
  finalists, the pick) and the gear keep's worths use the health contribution described above. At `report` each profile is searched
  a second time with the key over the same scored outfits (`OutfitProfileRun.Would`; their exact scores run in the same
  job), and one line gives what it would choose (`outfit armour (report): profile=<p> ground=<g> would choose [...]
  xp_h=<n>, gain <n>% <unit>: health lost a fight <worn> -> <would>; acted on: [...]`), while the search's own pick is
  acted on. At `off` the order is the one above.
- **Profiles:** now (the ground she sets off for), next 1 and next 2 (the ladder's next rungs with a ground), and reach
  (the ground now, pieces lit at the Arcane Lore she buys within 10 levels: her lore plus the ranks that experience
  buys, under `ArmourSetRule.LoreCeiling`; an upper bound, `TODO(outfit-reach-spend-share)`). A ground whose reference
  pack is not worked out yet is left out that visit, and the log says so.
- **The plan** for now is an `ArmourSetPlan`: `Pieces` its armour and clothing, `Jewellery` its jewellery, `Ground` the
  ground's name. `ArmourSetSwap.Run` wears `Pieces` only. `Holds` and `At` read both lists, so the bot's ask-back and
  the villa fetch take the outfit's pieces. A plan that keeps what she wears becomes a lore plan (`ArmourSetKind.Lore`)
  when the reach outfit, with a piece dark now, beats it over the margin.
- **Buffs for the gear check** (`GearBuffs.Project`). The search takes the buffs still active on her, including the
  bot's, and works out which spells she can land from her book at her planning chance. Focus, Willpower and
  the masteries can bring higher spells within reach. The strongest effect in each category counts. The projected
  stats and armour protections belong to the comparison alone. She spends no mana to judge or keep gear.
- **Before equipping** (`GearActivation`). Check all incoming pieces against her actual stats without bonuses from
  pieces coming off. Arcane Lore can turn on a piece's spells. Wield and activation requirements can also involve
  other skills, attributes or vitals. Raw requirements use unbuffed values. She casts only the needed lines,
  including any prerequisites, and checks again after each cast. A failed cast leaves the old gear in place.
  Armour can still earn a place for physical protection when its spells are out of reach.
- **Once a visit** (`ResupplyRun.OutfitStands`). The equip pass runs the search again only when she owns a piece the
  visit's search did not have (a floor buy, a piece back from the bot under its own id), named in the log; otherwise
  the visit's answer stands (`outfit: the visit's answer stands at the equip pass`). Its terms read her kept load
  (`Wardrobe.WithWearTerms`, `keptBurden`), so the sale between two passes changes none of them.
- **With `on`**, the visit plans before the single-piece pass. That pass wears a piece the plan names (in its free
  slot, or for jewellery in place of a worn piece the plan does not name) and nothing the plan does not name
  (`SelfEquipJudge.OutfitNamed`). A banked piece is named again by its name, type and coverage when it comes back with
  a new guid. With `report`, the plan is logged beside the set rule's (`outfit: ... would choose ...`, then `outfit
  search (report): would plan ...`), and the set rule's is acted on.
- **The log** has one `outfit:` line a profile (pool, dominated, covers, finalists, the pick with its rate and floor,
  what she wears, the gain against the margin, the sheets scored), one `outfit: profile=<p> finalists` line a profile
  with each finalist's pieces and verdict (`xp_h`, `survives`, `death`, `health_lost_a_fight`; what she wears marked
  `worn`), and one cost line (the milliseconds of the freeze on the game thread, and of the search and the exact
  scores on the thinking thread).
- **The HUD** says `OutfitWorn`, `OutfitFetched`, `OutfitUndone`, `WardWorn` and, for a lore plan, `KeepsUntilLore`
  (`AutopilotPlain.Gear.cs`).
- **Weighed as she loots** (`OutfitWeighing`): after a corpse's pick-ups, with the search on or in report and a
  rating desk, each appraised armour, clothing or jewellery piece taken (no caster) has its `OutfitVector` worked out
  on the gear worker, her skills frozen at the loot (`FightScenario.WeighFinds`; the log says `outfit weigh:`).
  The pool reads a piece's vector from there while the piece, its appraisal and her numbers (`OutfitWeighing.StampOf`:
  level, heritage, every skill and primary attribute) are the same, and weighs it again otherwise. Nothing waits for
  it. Dominance and the scores are not weighed at loot: they depend on the whole pool and on each outfit
  (`TODO(outfit-weigh-standing)`, docs/session.md).
- **The memo** (`OutfitFastMemo`): `Fast` reads nothing but the sheet and its terms, so each sheet is scored once a
  terms, keyed by the SHA-256 of its numbers (`HerSheetJson.Key`). Outfits that leave her numbers the same (a plain
  ring for another, a cantrip another piece already gives) share a score, and the now and reach profiles share their
  terms, so their outfits with no piece lit only at the reach lore share theirs. On the harness pack 1,454 sheets a
  profile are 568 distinct (`OutfitSearchHarness`, now, next 1 and next 2; 602 for reach). The desk's terms carry
  their reference pack and tables as `OutfitTerms.FastKey`, and the session's memo (`OutfitWeighing.Scores`) keeps
  their scores from one visit to the next: a visit whose sheets are the last one's plays no fight. A search drops the
  scores of every key it does not ask for (a pack her level left behind).
- **Cost.** `OutfitSearchTimingTests.The_town_visit_s_search_is_timed` runs the whole search on
  `OutfitSearchHarness` (66 pieces, the three Tusker grounds' packs, her drains and the dance): 12,294 ms before the
  memo, 4,611 ms with it (Debug build, below-normal priority). The cost is the fights her heals win
  (`HealedFight`, section 4): about 13 ms a sheet against the Tusker Guards, where her mana past the stamina bar is
  paid by the dance (`SessionStart.PressSeconds`); a fight lost for mana costs 0.02 ms. Before the dance paid her
  mana, the same search took 525 ms. `The_harness_pack_s_picks_are_the_recorded_ones` holds the picks and finalists
  the search chose without the memo. The game-thread part on the harness is 0.38 ms
  (`OutfitSearchTimingTests`; `The_game_thread_part_scores_nothing_and_the_run_reads_the_frozen_frame` proves it
  scores no sheet). One outfit sheet is 0.093 ms
  (`OutfitSheetTests.An_outfit_sheet_is_timed_for_the_search`, 300 sheets).
- **The chain's arrays.** `HealedFight.Play` runs on per-thread arrays, its innermost loop written out with no call:
  the game and the tests run a Debug build, where a span's index and `Math.Min` are calls. Same sums in the same
  order, so every pick is unchanged. `OutfitSearchHarness.LiveSized` (every ground's fight one her heals win, the
  Barracks' and the Armory's played by the chain), `OutfitSearchTimingTests.The_town_visit_s_search_is_timed`, Debug,
  below-normal: one core 13,388 ms before, 7,996 ms after; four cores 4,323 ms before, 3,299 ms after; a second visit
  with her numbers the same, 94 ms. `The_live_sized_search_takes_under_five_seconds_on_four_cores` holds the bound.
- **On four cores, and against the live visit.** `OutfitSearchTimingTests.CloseFights` gives the harness a sheet
  whose Tusker Armory fight the healed chain plays (700 health, heals of 200, War Magic 300, body armour 900). Debug,
  below-normal: before the memo 74,789 ms; now 21,784 ms on one core and 8,785 ms on four. The plain harness: 10,248
  ms before, 5,434 ms on one core, 2,007 ms on four. The live visit of run m6r13b
  (`step3-levelup.log`, 2026-12-11T10:59:50.348Z: four profiles over the Tusker Abode, Barracks and Armory, pool 65,
  1,919 to 1,949 sheets a profile) took 669,538 ms on the game thread before the memo: 86 ms a sheet against 11.8 in
  `CloseFights`. The gap is her live sheet: every fight of the visit was won with heals, close enough that the chain
  is played on every ground. It is not the report's second search (the visit ran `--outfit-armour=on`, no "outfit
  armour (report)" line) nor the build (the game and the tests both run Debug). Whether her live search fits the
  30 s wait is not known until a visit's cost line reads it; scaled by the harness's own ratio (74,789 to 8,785
  ms), the visit's 669,538 ms would be 78,600 ms, past the wait, and she keeps what she wears that visit
  (`TODO(outfit-search-late)`), with the game thread free throughout.

## 14. The gear keep

`--gear-keep=off|report|on` (default on; it needs the outfit search, and without it logs
`TODO(gear-keep-needs-search)` and reads off). The code is `Session/Quartermaster/GearKeep.cs`. The keep is made at the
town visit right after the search (`ResupplyStation.ArmourSet.cs`, `KeepPass`) and kept for the trip in
`GearKeepMemory`.

It is the one rule for her armour, clothing and jewellery, wherever a piece is: worn, in any pack, in the buff bot's
bank or in the villa's chests. Each town visit runs it in this order:

1. **Rank.** Every piece she owns is held for an outfit or a job, kept as a spare, or let go, with its reason.
   When the current plan fills a slot with a higher-scoring copy that covers the old piece's lines, the spare is
   redundant. A better active cantrip can outweigh a loss of base armour.
   A paired slot needs both places filled. Pins, explicit keeps, quest items, jobs and other planned outfits keep
   their claim. Worn gear stays off the sale list until it actually comes off.
2. **Take back.** With the answer in and before the sale's list is read, she stops at the bot for the bank alone
   ("The visit", below): what the keep lets go comes back, and what this outfit wears comes back.
3. **Sell.** The sale takes every piece the keep lets go, from the main pack and from the side packs.
4. **Store.** At the stop for her buffs the kept pieces with a Major or better cantrip of use go to the bot; what his
   bank cannot take goes to the villa. Both stores are kept at 80% of their slots or under.

What is kept is bounded by the outfits she plans, not by the room there is: a spare is one stand-in for one planned
piece. Casters are not the keep's: `CasterKeep` keeps one caster an element (docs/session.md section 65).

- **Held**, the first rule that names a piece being its reason: worn (in the pick for the ground she sets off for);
  next ground (in the pick of next 1 or next 2; a piece whose only lines are wards is logged as that ground's ward);
  growth (in the reach pick); utility (the strongest piece on the skill of a planned job's roll, the lower guid on a
  tie); held (a pin, an order's keep, a quest's material: never ranked, never let go). A piece that can never light
  (`OutfitLight.Never`) is not held unless utility names it, or it is in the pick she wears. Everything else is loot.
- **The jobs** are the ladder errands of her band with a recipe roll (`AutopilotScenario.GearKeepJobs`, the Atlan
  wand's Alchemy). A host that reads none logs `TODO(gear-keep-utility-source)`. A piece with a line of a skill in
  `MageTemplate.ClimberCreditsOnNeed` that no planned job names is "utility whose job ended".
- **Worth**, per profile a piece serves: `Fast` of the pick, less `Fast` with the piece replaced by the best other
  pool piece of its shape not in the pick, or by nothing; `OutfitScore.Gain`, never under 0; summed over the profiles.
  A utility piece ranks above worth 0 and under every positive worth (`TODO(gear-keep-utility-worth)`).
- **Spares** (`--gear-spares=off|report|on`, default report; `GearKeep.StandIns`, `SpareOf`). For each piece of each
  planned outfit, the stand-in is the best other piece of its shape that is already kept or that the store may take
  (`CantripRoom.IsUsefulGreatPiece`: no defence skill asked, a Major or better cantrip of use to her). Its share is what it recovers of
  the planned piece: `OutfitScore.Gain` of the outfit with it over the outfit with the slot empty, against the same
  for the planned piece (`GearKeep.Share`; 1 when it is as good). A stand-in is jewellery of the same slots, or armour
  or clothing that covers the same parts or fewer (`GearKeep.StandsFor`), so a smaller piece may back up a larger one.
  If the planned piece gains nothing, the share uses health saved per fight. It is zero if the planned piece also
  saves no health. A stand-in qualifies above the bar or at it. A piece that backs up several outfits gets credit
  for its best showing. A drained item gets no spell points until recharged. This is separate from a permanent
  activation failure.
- **Which stand-ins.** Of a planned piece's stand-ins over the bar she takes the smaller first (fewer parts covered:
  more pieces worn, so more cantrips), then the lower workmanship (a tinker's difficulty rises with the item's
  workmanship, ACE `RecipeManager.GetTinkerChance`), then the higher share; two for a place, so four for a pair of
  rings or bracelets.
- **Two spares a slot** (`GearKeep.SparesPerSlot`, 2, the owner's policy; `GearKeep.SlotSpares`): of the spares of one
  slot (`GearKeep.SlotKey`, the balance's slot) she keeps two, and four where the slot has two places (fingers,
  wrists): the lower workmanship first, then the higher share. The others are let go, each naming the last spare
  kept. The sale says `GearSpareOutdone`.
- **Fantastic pieces** (`GearKeep.Fantastics`, the owner's policy): beside the spares she keeps up to
  `GearKeep.FantasticCount` (10) pieces no other rule holds that her fight score rates as good as a piece she plans
  to wear in their place (a share of 1). They are ranked by what they add to her fight: the higher gain over the
  slot empty, then the more health saved a fight, then the lower workmanship. No cantrip, armour level or ward is
  counted by itself; each counts through the score. A piece past the horizon is not weighed here (it is kept when
  she would wear it at its lore, above). They are held as spares and are the last let go for room; the log says
  `as a fantastic piece`.
- **The bar** (`GearKeep.SpareBar`, 0.5): the cut for what a great piece is at her level (the owner, 2026-12-14). It rises with what she wears, so
  it needs no table of levels. The number is a proposal: `TODO(gear-spare-bar)`, logged at every keep, until the owner
  sets it from a report run's `gear-keep: stand-in for ...` lines, which print every stand-in's share.
- **Too far off** (`GearKeep.HorizonLevels`, 30; the owner, 2026-12-14). A piece whose magic lights only past the
  Arcane Lore she reaches in 30 levels is let go (`GearLetGo.TooFar`), unless at the lore it needs it beats the piece
  of its shape she wears now by more than the swap margin; then it is kept as a spare above every stand-in. The lore
  she reaches is `OutfitSearch.ReachLore` over 30 levels at her own share: the experience she has put in Arcane Lore
  over the experience she has earned (`GearKeep.HorizonLore`). The reach profile's 10 levels are not changed.
- **In report** (`--gear-spares=report`) a piece only the bar or the horizon lets go stays held as the lowest spare
  (`GearKeepPiece.WouldLetGo`), and its line and the discard list say it would be let go; so does a spare the slot's
  limit lets go. With `off` no stand-in is
  kept.
- **With no store** (`GearSpareTerms.Carried`: one who swings and banks nothing) a spare would ride in the pack for good.
  So the only stand-in held is part of a better set: a great piece that covers less than the planned piece and gives as
  much alone (a share of 1). It waits for a piece that covers the rest. No fantastic piece and none past the
  horizon is held. The rule acts with `report` too, for a report run lets nothing go.
- **The let-go order** (`GearKeep.LetGoOrder`): never lights, too far off, dominated, worth 0, utility whose job
  ended, spare (the lowest share first), growth (the lowest worth a point of lore first), then the lowest worth;
  inside a class the balance comes first (below), then that key, then a piece not held, then the guid. `RankOf` is 1
  for the last let go.
- **The balance** (`GearKeep.Balanced`, `GearKeepPiece.Spare`): the bank never fills with one slot. The pieces
  counted are what the bank holds or takes: every banked piece and every held piece in her packs; a pin, an order's
  keep or a quest's material is not counted. A slot (`GearKeep.SlotKey`) is the kind (ItemType Armor or Clothing)
  and the coverage (ClothingPriority) for armour and clothing, and the EquipMask slots for jewellery. Walked from the
  last let go to the first in the order without the balance, the k-th piece met of a slot is its k-th spare. Inside
  a class the higher spare goes first, so the k-th spare of any slot goes before the (k-1)-th of every other: with n
  distinct slots the keep holds a first spare of each before a second of any. A piece not counted ranks as a first
  spare. There is one order: the balance is a term of it, not a second ranking.
- **The bank** (`BankBook.Deposits`) takes held pieces with a useful Major or better cantrip and, with
  `travel_light` on (the default), unworn reserve armour and clothing with burden even without that cantrip.
  `ReserveGear.MayStore` protects bound items and the current outfit. Pins, keeps and quest materials stay with
  her. With no keep acting (none planned yet this session, or the option off or in report) no wearable is banked or
  asked back but the pieces of the set she puts on. At the stop (`BuffBotStation`), between the held list and the
  gives, the room plan (`GearKeep.Room`) runs on the bot's free slots as read: the banked pieces not held are asked
  back, all of them when a vendor follows the stop, else only as many as the deposits need; then the lowest-ranked
  banked piece is let go, only for a deposit ranked above it; then the ceiling (below); a deposit the bank does not
  take goes to the villa when a chest has room, else the sale takes it. The asks go before the gives, the pieces she
  puts on first; an ask needs a free slot in any pack (`PackView.ReceiveRoom`; ACE's `Player.GiveObjectToPlayer` asks
  `Container.CanAddToInventory`, which counts the side packs), and the asks that found none are asked again after the
  gives freed some. `BotBankRoom` still offers nothing into a full pack. A piece asked back, and the guid it comes
  back under, is let go (`GearKeepMemory.Released`) and the sale takes it.
- **The visit** (`ResupplyRun.BankTouch`): the bank touch runs when his bank serves the run, the keep acts, he is in
  view, and he holds a piece the keep lets go or one the outfit for now wears (or, on a run with no later stop at
  him, she carries a piece to leave). It is a stop for the bank alone (`BuffBotStation` with `beforeSale`): no word,
  no credit. A vendor follows it, so every banked piece not held is asked back, as far as the take-back's limits allow
  (`GearKeep.TakesBack`, the owner's numbers: her packs keep `TakeBackFreeSlots`, 5, free, and she stays at
  `TakeBackBurden`, 150%, of her burden capacity or under; a piece she puts on needs one free slot alone); the rest
  wait for a later visit (`bank: <n> piece(s) the sale is to have stay with the bot for a later visit: <why>`). The stop for her buffs stays the visit's last step and banks what the visit kept.
- **The ceiling** (`GearKeep.BankFillTarget`, 0.8, the owner's policy; `GearKeep.TargetSlots`): 80% is a ceiling,
  never a goal. After the room for the deposits is made, while the bank would fill more than 80% of the bot's slots
  after the stop (rounded down; the slots and the free ones are the bot's as read, `BotBankRoom`), the next banked
  piece not held is asked back for the sale; then the spares, banked or offered at this stop, the lowest share first
  (an offered spare is not banked). A held piece that is no spare is never let go for the ceiling; when what is left
  cannot meet it, the log says how many slots are held, pinned, not judged and not hers. With the room not read there
  is no ceiling. A piece let go for it joins `GearKeepMemory.Trimmed`, and the sale says `GearTrimmed`.
- **The discard list**: every piece the stop sends to the sale (asked back for room, let go for a deposit, let go for
  the target, a deposit ranked under everything banked) is a row of the stop's list, which the host appends to
  `gear-discards.log` beside `lifestone.log` in `user://logs` (`GearDiscardStore`, the Godot host's
  `GearDiscardFolder`; the first list of a process moves the last run's file to `gear-discards.1.log`). The stop logs
  where it is. In report the rows say "would" and the header says nothing moved.
- **The full record** (`GearLedger`): each keep writes `gear-ledger.json` beside the discard list, over the last one.
  It lists every piece she owns, worn, in a pack, with the bot or in the villa: where it is, everything the server
  said of it when she read it (`BotItemStats.Write`: workmanship, material, armour level, protections, mana, wield
  requirements, spells by name, and every property table by id), the keep's answer with its reason, and its best
  showing in her fight score (`FightShowing`: the share, the gain over the slot empty, the health saved a fight). A
  question about her gear is answered from this file. The keep's log says where it is.
- **A banked piece's record is whole** (`BankedPiece`, `BankBook.Record`): her book keeps the whole appraisal she read
  before the give. A record made before it did (`BankedPiece.Whole` false) holds only the ints, the data ids and the
  spells, so an armour piece's protections read 0 while the bot holds it (`GearScore.ModVs`). Such an armour piece
  (`BankedPiece.ReadAgain`) is asked back at the bank touch, within the take-back limits, and is not the sale's on
  that judgment: in her pack it is read again. The stop's wear pick then runs the outfit search and the keep over
  what came back, so the visit's sale acts on whole records; where no pick runs, the sale holds the piece as one no
  search has weighed, for the next visit's keep.
- **The wear comes before the sale** (`ResupplyRun.WearBeforeSale`): the bank touch takes the visit's answer as the
  set (`ArmourSetMemory.Plan`), so the bot gives its pieces back and she puts the set on there; then the equip pass
  puts the rest of the outfit on before the sale's list is made, so a piece she takes off for it is sold in
  the same sale.
- **The sale** (`SaleContext.GearKeep`): a piece the keep judged is kept only when it holds it (`armour-set-saved`
  with the keep's reason), and one it does not hold is sold where it lies: a side pack shields no gear the keep let go
  (`SaleVerdict.Of`, the `side-pack-held` row). A pin, an order's keep, a rare, a quest item and a kept scroll come
  first. The review pack holds what the keep holds (`ResupplyRun.ReviewPiece`); a piece no keep has judged yet stays
  there by its great cantrip. The wear pick asks the same answer (`GearKeepMemory.Deciding`): a piece it would keep
  for review that the keep judged is not kept for review (`gear: wear pick: '<name>' 0x<guid> is not kept for a
  review: the gear keep decides it (not held, the sale takes it): <why>`). The gear rows of before the keep (the
  keep-aside match, the wear review, the loot step's note, the set's save, rotation and the leather set) are asked
  only of a piece no keep judged: on a session with no outfit search (the fighters, the gate characters), and for a
  piece not appraised when the search began.
- **The sale asks the score, whatever the mode** (`SaleContext.OutfitHolds`, `GearKeepMemory.OutfitHold`): with
  `--outfit-search` on and a keep made this session, a piece the last visit's keep holds as worn, next ground or
  growth is never sold, nor dropped by the field's make-room rule, with `--gear-keep` at report too (row
  `outfit-held`, after the gear rows used with the option off; no sale memory is written). It only keeps more: the
  keep's sell side stays report. A Minor cantrip and a ward are lines like any other: `OutfitSheet` adds every Creature
  or Life spell of a piece from the extract, and a ward's multiplier stands beside her protection because their spell
  categories differ (the dat's SpellTable: Major and Minor Bludgeoning Ward 401, Bludgeoning Protection Self 103;
  `FightLines.ResistanceMod` and ACE's `EnchantmentManager.GetProtectionResistanceMod` multiply the top layer of each
  category, under her natural resistance as `Creature.GetResistanceMod` takes it). The outfit search runs before every
  sale (`ResupplyStation.SaleReads`, `OutfitBeforeSale`: the trip's visit and the town stop's sale alike), right after
  the gear phase has appraised her pieces and readied the score's terms, so the sale asks this visit's keep: a piece
  looted since the last visit that the keep does not want is sold in this visit. A piece that search did not have (no
  search ran, or it was not appraised when the search began) is kept for the next search before a sale
  (`SaleContext.OutfitUnweighed`, `GearKeepMemory.Unweighed`, row `outfit-held`). Every piece she owns when a search
  begins counts as weighed, whether the search finishes or not (late, or its terms not at hand), so a piece is held for
  one search at most. For one who swings a piece is held so only at a visit whose search was made
  (`GearKeepMemory.SearchStands`), so a search that never runs keeps nothing. A piece the keep released or trimmed for the target is sold. Before a keep is made the sale says
  so once (`sale: the outfit search has made no keep of her outfits this session yet`).
- **Two searches a visit.** The search before the sale decides what she keeps. The equip pass searches again after the
  sale and the buys, with her load read then (`EquipPass`, `WithWearTerms`), for what she wears. The first search reads
  her load with the loot still in her pack. A search takes under a second, against a trip whose held pieces would wait
  a whole visit: the sale of the first visit at level 11 of run m6r10 held 12 pieces for the next visit, and the Foci of
  Artifice waited on the coin they would have brought.
- **The villa** (`AutopilotScenario.VillaStoreList`, `KeepVillaTake`, `GearKeep.Villa`): gear goes to the chests only
  when the keep holds it, it passes the same storage test as the bank
  and the bank cannot take it (off this trip's way, or the room
  plan sent it there), jewellery too. The chests keep the same ceiling, 80% of their item slots (`VillaFacts.ChestItems` a chest): a held piece that
  is no spare is always stored; a spare only while the chests stay at the ceiling or under, the highest share first,
  and one the ceiling refuses is the sale's. Villa pieces the keep does not hold join the storage trip's take-back,
  and over the ceiling the stored spares come out with them, the lowest share first. The last complete count can
  rule out a trip. Deposits require live counts for both chests. A piece the keep stores is recorded in the
  villa's book, and with the keep acting the trip records every weighed wearable it finds in an open chest, so the
  keep judges what the chests hold. With the keep on, gear no keep has judged yet is not stored.
- **The log:** `gear-keep: holds '<name>' <place> as <reason>, worth <w> equipment points (<ground>)`, `gear-keep: not
  held '<name>' <place>: <why>; the sale takes it`, `gear-keep: let go '<name>' #<n> rank <r> (<w> equipment points on
  <ground>) for '<name>' rank <r2>`, `gear-keep: let go '<name>' 0x<guid> #<n> for the fill target: worth <w>
  equipment points (<class>), slot <slot>, spare <k>, rank <r>; the bot's fill <b>% (<u> of <c>) to <a>% (<v> of <c>)` (the
  list's row), `gear-keep: room: <free> of <capacity> free with the bot, <d> to deposit, <k> let go, <m> to the villa,
  <s> to the sale; <q> not held asked back, <t> let go for the fill target; the bot's fill <b>% (<u> of <c>) before,
  <a>% (<v> of <c>) after, target 80% (<x> of <c>)`, `gear-keep: room: the fill target is not met: ...` and
  `gear-keep: the discard list of this stop (<n> piece(s)) is in <path>`. Spares add `gear-keep: holds '<name>' <place> as a spare[ (--gear-spares=report: it would be let
  go)]: <why>`, `gear-keep: stand-in for '<planned>' 0x<guid> (<profile>, <ground>): <piece> recovers <n>% of it (the
  bar 50%): already kept|a spare|under the bar`, `gear-keep: spares: <n> stand-in(s) weighed over <m> piece(s); the horizon: <lore and why>; TODO(gear-spare-bar)...`, `gear-keep: room: the spare <piece> not go to the bot`
  and `gear-keep: villa: ...`. The visit adds `town visit: the bank touch before the sale: check before: ...` and its
  check after. With `report` every line says "would", no gear is banked or stored, and the sale keeps what the keep
  holds for an outfit ("The sale asks the score", above).
- **The HUD** says `GearKept`, `GearLetGo`, `GearTrimmed`, `GearNeverWorks`, `GearTooFar`, `GearWeakSpare` and
  `GearToVilla` (`AutopilotPlain.GearKeep.cs`).
- **Not seen live yet:** the spare rule acting, a fantastic piece named, and the villa's ceiling; scripted tests
  prove them. The bank touch, the asks into side packs, the read-again asks and the full record have run live.

## 15. Outdoors: the all-around outfit

`--outfit-outdoor=off|report|on` (default off, until Dora's report and acting runs; it needs `--outfit-score`, and
without it logs `TODO(outfit-outdoor-needs-score)` and reads off). An outdoor ground has no map
(`RatedGroundMaps.Unmapped`), so it has no reference pack and the score has nothing to rank by there. With the option,
the outfit for an outdoor ground is the all-around one (`OutfitScoreDesk.AllAroundFor`):

- **The grounds** are the ground of the ladder's rung that names the outdoor ground (as its ground or an alternate;
  else her rung now) and the grounds of the two rungs after it, less those with no map
  (`AutopilotScenario.AroundGroundsOf`, `OutfitScoreDesk.AroundOf`). The Holtburg outskirts, the alternate of the rung
  for levels 5 to 9, is ranked by the Holtburg Redoubt, the Tusker Retreat and the Tusker Lodge. With none, one line
  names `TODO(outfit-outdoor-no-dungeon-ahead)` and the judges used with the option off decide.
- **The verdict** of an outfit is `OutfitScore.AllAround` over its verdicts on those grounds: it survives only when it
  survives on each; its rate is the geometric mean of the rates, so a change counts alike on every ground whatever
  that ground's hour earns (`Gain` reads the mean of the grounds' ratios); its death figure is the worst. A ground
  where the ranking scores no spot for her is left out, and the log names it.
- **The wait:** `Settle` begins every ground's pack at once and is done when all are; the visit's wait is the score's
  own (`OutfitScoreDesk.WaitSeconds`). Until then each judgment names the ground it waits for.
- **The search and the keep** use the all-around terms for the profiles now and reach (`fast` and `exact`, the exact
  score the same mean of the grounds' exact scores). The log's profile line names the grounds. With `report`, the
  search's plan and the keep's lines are written with "would" on an outdoor ground, whatever the search's and the
  keep's own modes.
- **The HUD** names the place as "hunting outdoors at <ground>" in `OutfitWorn`, `OutfitFetched` and `OutfitUndone`.

## 16. A swing

One whose role swings a weapon is rated by the same records and the same sums as a war mage. His sheet has one part
more, `HerSheet.Swing` (`SheetSwing`). A rule asks for that part, never for who asks or for a name. A sheet without it is
a war mage's and no number of hers is touched: `WarMageRatingRecordDatTests` holds them bit for bit over the bestiary.

### His sheet

| What | From | ACE |
|---|---|---|
| the weapon in his hand with the auras he has now, his attack skill, the attribute behind its damage, his speed, the burden in his hands, his ratings | `HeldWeapon`: the appraisal live, the save's rows in a saved sheet | [hazzard.md](hazzard.md), "How he fights" |
| his shield's level by damage type, with the magic on it and without | `SwingDefence.LevelOf`: no more than his Shield skill lets count | `Creature.GetShieldMod` (Creature_Combat.cs:643-719) |
| the chance that an attack he evades takes no stamina | `SwingDefence.Spared` | `Player.OnEvade` (Player_Combat.cs:292) |
| what he heals with | the kits and the drinks he carries (`Remedies.Held`), and his Healing | `Healer.cs:118-300`, `Food.cs` |
| his rest's lines, his way home, his swing's margin and how far he looks for a target (`SwingFigures`) | his role and his settings file; a saved sheet has his role's | |

**What another cast on him counts while the hunt can use it** (`HerSheetLive.Lasting`), so that a round about to end
sends him to no ground he needs it for:

- **In town** a line with less left than the re-buff margin (`rebuff_margin_seconds`, 300) is no part of the sheet a
  hunt is picked by. A run that asks no buff bot (`buff_bot = off`) has nobody to renew it before he is home again, so
  there it has to last a whole cycle (`BuffOptions.OneBuffCycleSeconds`, 2700 s). His pass at home lays his own line
  under it first: the server keeps both, and the stronger one counts.
- **In his ground** it counts until the margin at which a fight recasts without a lull (`--buff-hard-margin-s`, 30).
  Then he is rated again, with nothing else changed, and he leaves while the rest of the round still stands.
- **A line of his own** counts past its end when his mana renews it (`HerSheetLive.LineMargins`). In town that is asked
  of every one that ends within the hunt (`BuffOptions.OneBuffCycleSeconds`, 2700 s), in his ground within the same 30 s.
  They are renewed as they end, the first to end first: each has the mana he holds now and what comes back until then
  (`ManaAtOne` and his regeneration), never more than his pool, less what those before it took. A line the pool is short
  for is no part of the sheet. What his pass casts besides is not set against them, because one that has run out goes
  before the lines he lacks: such a cast puts it off by no more than its price takes to come back.
- A war mage's sheet counts every line that stands.

### His swing at a kind

`SwingBook` holds his swing at each kind, worked out once for the figures he has. The swing is the one his fight sends
(`SwingChoice`). Its hits, its time and its stamina are `SwingMath`'s, so the rating has no formula of a swing.

- **A strike stands where a cast does** in `BoltRating`. It lands when it is not evaded, and it takes stamina
  (`StaminaPerKill`) and no mana.
- **The seconds** run to the end of the last swing and its power bar. `AfterSeconds` is the part after the strike that
  kills: the creature hits him no more in it. The simulator's seconds end at that strike.
- **They spread** as a bolt's do, with the strikes that miss and the sizes of those that land.
- **What a creature casts on itself** (section 3, "Its own magic") counts by what a strike meets of it: its armour, its
  Melee Defense with the Quickness and the Coordination behind it, its protection against his element, its Regeneration
  and its heals (`TargetMagic.Of`). A strike meets no Magic Defense, Focus or Self. The swing is chosen without them, as
  his fight does.
- **The share they stand for** is read over the kill as it is without them (`TargetMagic.StandingInKill`), because a kill
  by a sword is long and they make it longer. For one creature that is the mean over the moment of its first cast. In a
  pack a creature casts on itself while the others fall, so its kill is read at every place among theirs. The simulator
  plays none of these spells on a creature, so its figure is the one without them (section 8).
- **With no stamina** he swings without power, as his fight does. The fight counts it ("His fight"), not the kind's rating.

**A kind that may hold armour, a shield, an item for its Melee Defense or one whose spell a strike meets is not rated**
(`TODO(rating-swing-gear)`). The creature tables say only that a build of it may hold one, so a swing at it has a ceiling
and no figure (`SwingAnswer.DamagePerSecond`). They are 1,820 of the bestiary's 7,848 kinds (the `gear` column of
`creature-armour.json`). An item whose spells change nothing a strike on its holder reads marks no kind. Such a kind is no
target, and a pack with one is refused.

**Whether he can beat one is asked with the most it may hold** (`RatedSpotHer.Unbeatable`, `SwingTarget.Armed`): a walk
goes around it, a cave is left out for it and a daily waits for it only when that fight may take his health.

- **658 of these kinds** hold a shield, a parrying weapon or both, and wear no armour. The table's `held` rows say the
  most these do (docs/fight-sim.md, "The bestiary"), so the least his swings do is known, and the longest fight with it.
  The Guardian of the Lost Light holds its shield and its sword in every build: his figures at it are the simulator's
  within 1 % (`SwingSimulatorTests`).
- **For the others** how long a kill takes is not known, but his swings last no longer than his stamina. After that he has
  his way home, with nothing evaded. Each is read as the worst armed of its kind.

### What a kind does to him

- **His shield** takes its part of a blow as his resistance does. A spell meets none. A blow that passes the magic on a
  shield, or a share of the shield, meets what is left (`SwingDefence.Meets`).
- **Where a pack stands around him is not known.** All of them are read as in front of his shield, which covers 90 degrees
  to either side of the one he strikes (`TODO(rating-shield-behind)`).
- **Each attack takes 1 stamina,** less those he evades for nothing.
- **Without stamina** his Melee and Missile Defense are 0. `Incoming.SpentPerSecond` is the damage then.
- **A first hit** lands at its frame of the attack's animation (`AttackTiming.HitDelaySeconds`).

### His fight

`GroupRating` walks his fight kill by kill on his stamina (`SwingFight`). His swings take it and so do the attacks on him.
His heartbeat gives some back, half as much in a combat stance (`GetStanceMod`, Creature_Vitals.cs:210-236).

- **With no heal** (`SwingFight.Walk`). Once his stamina is gone his swings have no power and he evades nothing, but for
  the share of the fight that his heartbeat still pays. What he uses is a sum that spreads, and what he lacks is the mean
  of its part over what he has (`TailMath.Excess`). Lacking it makes the fight longer and dearer. When he dies in no more
  than the bar's share of such fights, the fight is won clean.
- **With his kits** (`SwingFight.Healed`). What a fight takes beyond his safe line he heals back. In those seconds all that
  stand attack him and none falls, and a fifth of what a kit heals comes out of his stamina. A kit gives nothing without
  stamina. So he dies when it runs out while the rest of the fight would take his line, or when a burst between two heals
  does. What he carries must hold the heals of a fight as bad as the bar allows.
- **The heal** is the one his fight uses at that health (`FieldHeal.Choose`). A kit's chance falls with the health
  missing, so it is read at the line he heals at, less what the hit that takes him under it takes on the average.
- **The line** is his fight's own (`FightEmergency.Line`): the largest hit on him lifts it over its floor
  ([hazzard.md](hazzard.md), "How he stays alive"). One function gives it to the fight and to the rating.
- **A kit goes beside a swing,** so each hit on him is a chance of a burst, and not each cast.
- **He stays while his heal keeps up** (`LosingRace.Decide`): his way home takes 15.06 s in which nothing heals him. Such a
  fight is judged by the chance that he dies in it, and no retreat is counted.

### On a ground

`RatedSpotHer.Swung` fills the ranking's record (section 6):

- **His reach** is how far off he looks for a target (`swing_search_metres`, 60 m).
- **Who comes to him costs him no walk.** That is who notices him where he stands and who is called by one that does, of
  them all with a way to his room (`SpotRanking`, `Comes`). The way to any other is part of the kill's price: a pause of
  0.65 s, then three quarters of his run speed. The legs of his round are walked at the same pace, and 2.85 s go by where
  he stands at each kill. All three were measured of him in the Tusker Lodge and the Tusker Cave
  (`SpotPace.MeasuredSwinging`, which has the counts); a mage has her own (`SpotPace.MeasuredLive`).
- **His standing is the same for every ground** (`TODO(dungeon-fit-pace-derived)`), and it goes with what his `[Loot]` line
  keeps of a corpse. At the Redoubt he keeps 1.6 to 1.7 pieces in place of 0.3 to 0.4, and the rating has 13 to 30 percent
  too many kills ([hazzard.md](hazzard.md), "Where he climbs").
- **What it misses of an hour in the Cave at 32** (run `h19-own`), in seconds a kill: his walks are 2.6 in the rating and
  were 2.05, for he drops one when a creature comes into a clear line; his rests are 0.3 and were 0.9, for the rating counts the
  attacks of one creature at a time on his stamina and more were on him.
- **Every figure of mana is his stamina.** It comes back six times as fast while he rests as in a fight: he rests lying down
  (`RestPolicy.NoCaster`), at 3 of `GetStanceMod` to a combat stance's 0.5.
- **His health** comes back by his kits, or by his own regeneration when he carries none.
- **A pull finds him between two rests,** so it starts midway between his rest's lines: 52.5 % of his stamina, and 72.5 %
  of his health with something to heal with or 62.5 % without (`SheetSwing.AtPull`).
- **A level fills his bars.** Each kill counts the share of a level it gives as that share of a refill.
- **His round of a dungeon** is tried from his 24 best spots, and the best round is kept (`SpotHer.TourStarts`). It
  goes on to the nearest stop ([dungeon-fit.md](dungeon-fit.md), "The tour"), so one start may miss the longer round:
  at 12 the Tusker Cave has 100 kills an hour from his best spot alone, and 220 from the best of 24. A mage's
  has one start.
- **A creature is his only with its pull.** What he goes to, and what comes to him where he stands, is judged with all
  that waking it brings, at once: the kin within its hearing, on its storey, through walls too. That is his hunt's own
  count, taken on the map's slots with each standing at its place (`SpotRanking.Pull`, `WakeReach.PullMembers`). One
  whose pull he does not survive is no part of his round. One that comes by itself he cannot leave alone, so a place
  where such a one comes is no stop of his. A mage's pack is judged by the line alone (section 6).
- **Why by the pull.** In nine of his runs in these three grounds (`h13-a` to `h23-own`), 2,201 creatures were on him at
  once whose slot of the map is known. The pack by the line, which judges a mage, holds 33 % of them. The pack by the
  rooms, which says who comes to him, holds 85 %. More were on him than the largest pull among them in 24 of 1,441
  stretches of fighting.

  | Ground | Of those on him, in the pack by the line | By the rooms | Stretches with more on him than the largest pull |
  |---|---|---|---|
  | Tusker Cave | 19 % | 86 % | 12 of 551 |
  | Tusker Lodge | 44 % | 85 % | 8 of 755 |
  | Tusker Abode | 47 % | 76 % | 4 of 135 |

- **All of a pull stand.** What is left of a large one when some of it are dead may be one he survives. The rating does
  not promise him that.
- **The ways between his stops** are judged by the line, as a mage's are. By the pulls of those that come there, the
  Abode would have 40 kills an hour on the sheet of `h13-a`, and he made 229.
- **His hunt's limit** is the largest pull he survives on the ground (`MapTour.LargestPull`), given to it with the
  kinds. He goes to none that is larger (`FightOptions.MostTogether`). It keeps him from nothing he was promised, since
  both count alike. Of the smaller ones, his health and his stamina at that moment decide ([hazzard.md](hazzard.md),
  "How he stays alive"). `fight_rated_pulls = off` in his settings file takes the rule from the rating and from the
  hunt.
- **Not read:** what his kits cost, and that he runs out of them before the next stop in town; the load he carries, which
  his fight counts in a blow (`DefenceRead.LoadFactor`); and his stamina drinks. His fight counts those he holds
  (`AutopilotVitalsGuard.StaminaNow`), as one fight may have them all. Every pack of an hour may not. At level 32, with
  18 of them, it reads four Tusker Redeemers as won, and the rating has him die to four in 57 of 100. The rating is the
  stricter of the two, and the largest pull he survives holds his hunt to it.

The walls of a walk's plan (`UnbeatableWalls`), the race on a leg (`AsTheyCome`, `PullOnPurpose`) and the early daily
(`DailyHuntReadiness`) ask the same rating, so a drudge is no wall to him at level 5. A mage's wall is read once a level.
His is read again whenever his buffs or what is in his hands change, since both make another fighter of him: under the
buff bot's round a Goldenback Tusker (235) is no wall to him at 12, and without a buff it is one. While his hands hold no
weapon the server has shown, no kind is read and what was read before stands.

**An early daily** asks him for the health and the full set of read armour it asks of a mage, and for no spell by name. His
own pass casts only what takes something off a blow, so it never has all of a mage's protections up. The rating of the
hunt's group decides, and everything it counts on him has to last the hunt, his own lines and the buff bot's. No scroll is
bought for it.

| TODO | What is missing |
|---|---|
| `rating-swing-gear` | The armour, the shield or the item for its Melee Defense that a build of the kind may hold. |
| `rating-swing-unknown` | The bestiary lacks the kind's armour, health or Melee Defense. |
| `rating-no-swing`, `rating-no-swing-sheet` | The dats hold no swing of what is in his hand, or a figure every swing reads is not known. No kind is rated. |
| `rating-shield-behind` | Where the others of a pack stand. A blow from behind passes his shield. Of the plain hits on him 25 of 109 and 78 of 300 in the Tusker Cave were that large (4 points and more, where his shield leaves 1 to 3), and 34 of 233 in the Tusker Lodge. |
| `rating-sheet-stand-in` | A saved sheet was written with another weapon or shield in his hands than the save holds. The save's are read. |
