# Wren the Blurry

Wren is Qwinnie's monarch and tinkerer. Koji remains the caster. The paired run uses three separate Player accounts.

Koji ends Qwinnie's hunting rounds with Oswald's Boon, Arcanum Enlightenment VII and Odif's Boon (Fealty Other VII). Her `all` round checks 31 spells. Other hunters keep the ordinary 28. Wren asks separately for Leadership. The switch to self-buffing still counts the ordinary hunting spells.

When Qwinnie buffs herself she uses the highest reliable Fealty Self in her book. Odif's Blessing and Koji's Odif's Boon each give +40 Loyalty for an hour. They cover the same line. A pass beside Koji leaves his round to him. See `BuffBotWire.ForRecipient`, the retail spell table for durations and ACE world `SELECT id, name, stat_Mod_Key, stat_Mod_Val FROM spell WHERE id IN (2270, 3512, 2232, 2233, 951)` for the bonuses.

## Startup

Use the normal sprint or a Qwinnie climb. Preview either script with `-PlanOnly`. A fresh run replaces Wren and Qwinnie. The server mod must include Wren in `CharPurgeRules` for resets. Koji needs a kit built with the Leadership, Loyalty, Armor Tinkering and Weapon Tinkering spells. The sprint prepares Koji. A direct climb expects him to be ready.

For an existing solo Qwinnie whose climb predates Wren, use `-Climber Qwinnie -SkipCreate -SoloResume`. This leaves the character and her progress intact. An existing pairing blocks this option. To bring an offline Koji up to date before starting him, use `--scenario=bot-spells --account=buffbot` on the headless host. It teaches only missing kit spells and preserves his bank, stock, stats and portal ties.

The climb runs the headless host with `--scenario=wren-run --account=wren` and adds `--fresh-character` only for a fresh start. A paired `-SkipCreate` reads the existing run from `server/runtime/wren/current`. It cannot reconstruct a pair from an older solo run. A lock prevents two climbs from operating Wren concurrently. The climb's output includes `wren.log` and `wren.log.err`.

The headless and game hosts share a file adapter for the workshop records. The climb gives both hosts the same directory and launch token. Work orders survive a resume, while the readiness, stop, caster pack, next caster and workshop status records use the current launch token.

Wren begins as an Aluvian woman with specialized Leadership and all four tinkering skills trained. She receives no kit or XP grants. Augmentation gems remain a future task through normal gameplay.

## Spending XP

From level 80, Qwinnie budgets 2% of lifetime XP for Loyalty, including what she spent before level 80. She buys whole ranks within that budget. Koji's temporary bonuses do not count as XP spent.

Wren puts 25% of incoming XP into Leadership until she has spent 100,000,000 XP on it. She compares a quarter of her lifetime earnings with the server's recorded Leadership spending, so small awards accumulate and restarts preserve progress. ACE accepts a partial rank, including the final payment between ranks 186 and 187.

The remaining XP goes to her usual skills and attributes, with Armor Tinkering and Focus first. At 100M the special allocation ends and Leadership returns to its ordinary weight alongside those two. It can still rise through normal spending.

Qwinnie must see Wren as both patron and monarch on the server before her first journey. Wren accepts only Qwinnie's oath. Afterward Wren uses the bot's placement action to reach her spot beside Koji. The Academy exit would otherwise award her direct XP (world emote for object 29324, quest RecallsDisabled, action 62). Qwinnie takes her usual route.

Wren and Qwinnie each collect and keep Monroe's Stipends. The usual wait is six days, with up to four payments per 27-day window. Qwinnie uses `monroe-stipend = auto` under `[Quests]`. Wren's workshop checks her own timer between jobs after the opening Leadership round. It saves the timer under `quests/` in the paired run directory. Wren's Academy placement leaves recall disabled, so she takes the Town Network back to Holtburg even if she restarts in Arwic. Qwinnie uses `/lifestone`.

## Preparing for the villa stones and temple

On a paired start or resume, Wren checks her skills at her post after the oath. She trains Heavy Weapons (6), Healing (6), Melee Defense (10) and Shield (2). Magic Defense and Run start trained. These costs come from the retail skill table. She skips skills already trained or specialized and checks the skill and credit debit after each purchase. An uncertain result stops training until the next login. No specialization is requested.

From the villa schedule's starting level, the XP plan targets 120 purchased ranks each in Heavy Weapons and Melee Defense and 100 each in Healing, Shield, Magic Defense, Run, Quickness and Health. These are preparation targets chosen for Wren. Leadership keeps its share. Workshop spending continues alongside the new skills. Set `LIFESTONE_WREN_MELEE=0` before starting the headless host to disable this training, spending and shopping. Existing ranks and items stay with her.

Once trained and carrying her workshop packs, she shops in Holtburg between jobs. She buys missing items with coins, keeps room for returns and leaves her workshop gear in use. The healer supplies two Handy Healing Kits and five Potions of Healing (the quantities in `FighterKit`). The smith supplies a mace, kite shield, metal cap and studded leather pieces. The complete order costs 5,672 pyreals at the catalog prices. The order prepares her inventory. It does not send her on either trip.

Check the catalog against ACE world and the pricing in `Vendor.GetSellCost` with the following queries.

```sql
SELECT * FROM landblock_instance WHERE guid = 0x7A9B4026;
SELECT object_Id, weenie_Class_Id FROM weenie_properties_create_list
WHERE object_Id IN (712,715) AND destination_Type = 4
AND weenie_Class_Id IN (628,377,331,91,46,42,63,84,89,38,59);
SELECT object_Id, value FROM weenie_properties_int WHERE type = 19
AND object_Id IN (628,377,331,91,46,42,63,84,89,38,59);
SELECT object_Id, value FROM weenie_properties_float WHERE type = 38 AND object_Id IN (712,715);
```

## Gear page

The **Wren** tab is read-only. It shows her current tinkering skills, vitals, burden, XP, attributes, skills,
equipment and the contents of each pack. Filter by pack, item or known tinkering bonus, or sort by burden.
The **Gear** and **Stats** tabs still belong to Qwinnie.

Wren publishes a separate `workshop-sheet` alongside the five-second workshop summary. Qwinnie's
`wren` sheet checks the current run, ready character, oath, character ID and snapshot time before
showing her data. An older client may provide only the summary. Offline readings show the saved time.

## Workshop

In Holtburg, Koji stands at (74.5, 6.0) and Wren at (74.5, 3.5) in cell `0xA9B40019`. Both face 50° northeast toward the lifestone. Wren is 2.5 metres behind and to Koji's right, clear of his two portal locations. After work or shopping each returns to their own spot and heading.

Wren checks Koji's actual distance before whispering. She requests `leadership` on arrival and hourly, retrying a missed cast. Before an armor job she whispers `armor-tinkering` and checks for Focus, Endurance and Armor Tinkering Expertise. For a caster she whispers `weapon-tinkering` and checks for Focus, Strength and Weapon Tinkering Expertise (Koga's Boon). The spell identities and durations are checked against the retail spell table in BuffBotSpellsDatTests.

Koji waives his fee for Wren's three workshop requests and for her `sword` round (also called `melee`). She can ask for the combat buffs before an outing without a Platinum Scarab. Any credits she already has stay in her account. Her other hunting requests follow the usual fee rules.

At Koji's stop, Qwinnie gives Wren full bags. She keeps overflow and partial bags. Bag IDs count once across both characters. Other banking is unchanged. The pair records an outstanding transfer before unequipping an item and records the attempt before applying salvage. On an interrupted attempt, inspect the item before returning it and never repeat the roll.

Wren checks the server’s crafting message for her own failed roll and verifies that both the salvage and the target have left her inventory. Qwinnie closes that exact job on the next check. If an outcome is unclear, she keeps the request open for a late return. Only the visit that began the transfer waits for it. Later visits check the result and continue to Koji immediately.

Only a spare selected by GearKeep may receive ordinary peridot. A worn piece needs foolproof peridot in Wren's inventory and goes back without any risky follow-ups. ACE's RecipeManager.GetTinkerChance uses SkillCheck.GetSkillChance and ShowDialog rounds the percentage. A rounded display cannot guarantee success. The allowlist comes from RecipeManager.foolproofTinkers and the world weenie for rare foolproof peridot (30101). World recipes 4435 and 8016 have zero difficulty, so RecipeManager.HandleRecipe bypasses Proficiency.OnSuccessUse.

### Attempt history

Open the **Tinkering** tab on the Gear page to see this climb's attempts, newest first. The history belongs to the paired climb and survives a resume. It records the item and material, both workmanship readings, time, skill after preparation, unrounded estimated chance and outcome. Foolproof Peridot has guaranteed odds. The displayed percentage is rounded for reading. An asterisk identifies an older entry whose skill was inferred from server odds.

Wren records a row before sending a recipe. A deferred job or a return without a recipe adds no row. A matching appraisal with the intended imbue confirms success. A verified crafting failure with both objects gone confirms destruction. An interrupted attempt stays unconfirmed until verified and is excluded from the success rate. The separate attempt marker continues to prevent a replay.

### Choosing a Peridot target

Armor must be **WM 1–5** for either ordinary or foolproof Peridot. This limit applies to the armor itself. Wren can use a higher-workmanship bag and checks the armor again before starting the recipe.

For ordinary Peridot, Qwinnie compares spare armor in her packs and in Koji's bank. She tests a successful melee defense imbue in the outfit for her current ground, using her present Arcane Lore and the fast combat score. The piece must be wearable and its spells must be usable now. The trial removes overlapping pieces together, keeps pinned pieces and rejects gaps in body coverage. It must survive and beat both her worn outfit and the current outfit pick by more than the normal swap margin. A future ground or higher Lore projection cannot qualify a piece. If nothing qualifies, she leaves the armor where it is.

At handoff, Wren offers her current Armor Tinkering and the workmanship of her best full Peridot bag. Qwinnie ranks available spares by their current equipment gain times their unrounded success probability. Ties favor higher probability, then lower item ID. This values a failure as zero improvement to the planned outfit. Worn, pinned, previously attempted, released and reserved workshop pieces stay out. Wren rechecks the target and logs the chance after Koji's buffs and her work clothes. A returned imbued spare triggers the normal field review when enabled.

When a spare with Koji wins, Qwinnie asks for that one bank number before handing anything to Wren. A qualifying banked spare can prompt a stop even when Qwinnie needs no buffs. She checks the bank record, pack space and burden first. She needs Koji's confirmation and a single new item in her packs. She identifies it again and checks its class, coverage, protections, workmanship, spells, requirements and eligibility against the plan. Only the returned item's real ID can go into a workshop order. A missing return, changed appraisal or new workshop job stops the handoff. Villa items stay out of this review.

ACE `RecipeManager.GetTinkerChance` and `GetMaterialMod` use the same material modifier for Peridot, Red Garnet and White Sapphire. These imbues divide the skill chance by three. Estimates use untouched items and omit augmentation bonuses. The 25% stock planning assumption below is not a minimum for armor. Both caster imbues require at least 25%.

## Tinkering armor

On a paired climb Qwinnie saves useful armor and clothing from her first qualifying drop. The level 20 cutoff applies only to casters. Her own gear review has first choice. An equipped piece, a pin, a planned outfit or an unreviewed upgrade stays with Qwinnie. The ordinary restrictions on bound, retained, rare and defense-gated gear still apply. With `travel_light` on, jewelry with a useful tinkering or attribute bonus also qualifies. A delivery can trigger the pre-sale bank stop even after Qwinnie starts self-buffing. She gives the heaviest qualifying pieces first. Wren can use either free ring or wrist slot.

All tiers from Minor through Legendary count. The client reads the spell's stat and magnitude from the pinned ACE cantrip table. It uses the same attribute formulas checked against the SkillTable in StandInSalvageTests.

| Skill | Direct cantrip | Contributing attributes |
| --- | --- | --- |
| Armor Tinkering | Armor Tinkering Expertise | (Focus + Endurance) / 2 |
| Weapon Tinkering | Weapon Tinkering Expertise | (Focus + Strength) / 2 |
| Item Tinkering | Item Tinkering Expertise | (Focus + Coordination) / 2 |
| Magic Item Tinkering | Magic Item Tinkering Expertise | Focus |

Wren keeps the strongest piece per stat and up to one alternative with lower activation requirements or different coverage, at most 16 distinct pieces. Qwinnie gives her released pieces at Koji's post. Replacements arrive before Wren returns displaced pieces. Wren keeps the armor in her main pack, separate from salvage and spare casters.

After buffs land for an armor or weapon job, Wren checks her own wield and activation requirements and item mana. She wears a compatible combination of the registered pieces, counting each stat's strongest bonus once. She leaves unrelated equipment in place and puts her work clothes away between jobs to conserve mana. Only live skill counts toward the rending chance. Workshop armor is never a recipe target while held by Wren.

## Caster rending

Red Garnet gives Fire Rending. White Sapphire gives Bludgeon Rending for an Olthoi caster. For the latter, collect full bags of material 47 (bag class 21086) and save Blunt Sceptres, Blunt Batons and Blunt Staffs. An existing profile with a `[Salvage]` section needs `white sapphire = 4, 9` in that section. The sprint template includes it.

From **Qwinnie's level 20** on a paired climb, qualifying casters bypass vendor value floors. The usual space and burden limits still apply. Qwinnie checks intrinsic bonuses after removing enchantments. She skips bound, retained, rare, fixed-cleaving, previously tinkered and imbued items.

| Loot base | Minimum to consider |
| --- | --- |
| Fire or Blunt Baton or Sceptre | WM 1–5 and +4% matching damage |
| Fire or Blunt Staff | WM 1–5 and +7% matching damage |

Only native Fire and Blunt implements qualify. Each point of matching damage earns 6 points, each point of melee defense 2 and each point of mana conversion 1. Add 4 for reaching each of the 8/6 defense and mana thresholds and 8 per useful cantrip. Subtract 5 per workmanship. Lower item ID breaks ties.

Qwinnie and Wren share **three reserve places per element**. Each corpse competes with what Qwinnie carries and Wren holds. The same ranking runs again at sale so a displaced item loses its workshop exemption. Wielded gear, usable weapons and other independent gear protections keep their normal rules.

At Koji's post Qwinnie passes only eligible sellable spares to Wren once the sixth pack is present. Wren returns displaced and older ineligible spares one at a time when Qwinnie has room. They remain registered until received. Neither character drops an item to clear a reserve slot.

Wren needs a full matching bag, a verified spare and all three buffs. Qwinnie must still have a usable caster of that element. She prioritizes a missing Bludgeon Rending caster, then a missing Fire Rending caster, then a qualifying Peridot upgrade before another copy of an existing rend. Wren requires an unrounded imbue chance of at least 25%.

The shortlist determines review order. Before consuming a bag, Wren sends Qwinnie the fresh appraisal and the follow-ups she could afford if the imbue succeeded. She uses her current Magic Item Tinkering skill, unreserved full bags and the ordinary planner's 95% minimum survival for the whole follow-up series. Green Garnet adds one point of elemental damage per bag. One Opal can add a point of mana conversion if it saves mana. Wren checks again after each success, so the eventual number of tinks can change.

If Qwinnie lacks a usable rend for that element, she can approve the first one without a score comparison. Otherwise she applies her normal caster judge for that element to the projected weapon. It must be wieldable now and win the swap over her current hand and best usable alternative, including casters in side packs. The visit log records the projection and decision. A rejected spare stays with Wren and another eligible spare can be reviewed during the visit. Each approval is specific to one preview. A missing reply defers the job without spending a bag or recording an attempt.

ACE `CasterWcids` and a world lookup of weenie property 45 give Blunt Sceptre 29260, Blunt Baton 31821 and Blunt Staff 37225, all damage type 4. `RecipeManager_New` maps White Sapphire to world recipe 4453, skill 28 (Weapon Tinkering). `RecipeManager` mutation 0x3800003B sets Bludgeon Rending, bit 0x20 of ImbuedEffect. `WorldObject_Weapon.GetRendDamageType` applies it only to matching spells.

Fire Rending applies to fire spells even on a plain caster. The resistance multiplier is base War Magic divided by 144, bounded between 1 and 2.5. The highest of rending, fixed cleaving and target vulnerability wins. The target-independent gear score assumes no existing vulnerability. At 288 base War Magic a +3% Fire Sceptre with Fire Rending therefore gives 2.06 times a plain caster's fire damage against an otherwise identical unvulned target.

When Qwinnie still needs her first Bludgeon Rending and the pair has a backup, a spare and a full White Sapphire bag,
she gives Wren up to two seconds to offer the spare after the handoff. This covers the gap between the two clients
seeing the last trade. An existing job keeps its place. The offer still has to pass the ordinary safety checks.

## Automatic follow-ups

After a new spare wins Fire Rending, Bludgeon Rending or Melee Defense, Wren checks the result before giving it back. She compares stopping now with using as many of the remaining nine slots as her stock allows. She uses full bags of Steel or Green Garnet with workmanship at least 4. Opal still requires 8. The workshop sets a **95% minimum combined chance of keeping the imbued item** across all follow-ups. The original imbue is already won and is excluded from this risk. Earlier successful follow-ups still count against the limit after a reconnect.

| Newly imbued spare | Improvements Wren considers | How she estimates the benefit |
| --- | --- | --- |
| Native fire or bludgeon caster | Green Garnet for +1 percentage point of matching damage per bag | Relative change in its elemental multiplier, including Qwinnie's known Spirit Drinker |
| Rending caster, including a neutral base | Up to one Opal for +1 percentage point of Mana Conversion | Extra casts per mana bar from Qwinnie's matching bolt, Mana Conversion skill and Hermetic Link, using ManaConversionModel.ExpectedCost |
| Armor with Melee Defense | Steel for +20 armor level per bag | Ratio of damage factors before and after, using ArmorReport.FactorOf on the piece's own armor level at neutral protection |

Armor gain is local to the covered part. It estimates the value of improving a piece already selected by Qwinnie's outfit review. For a caster the two factors multiply to give relative fire damage per mana bar. If the bolt or skill is unknown Wren skips Opal. She tries each possible placement of the Opal among the Green Garnets. For each depth she tries every available mix of lower and higher bags. Within each tier she picks the strongest bags and spends them in ascending order. She chooses the largest benefit factor times the probability of surviving the proposed rolls. Stopping scores 1 and a destruction scores 0.

Once Wren finds the best depth and ingredients, she prefers the plan using the most lower bags at that depth with the same ingredients, provided combined survival is within **0.25 percentage points** of the best plan. The 95% floor and a score above 1 still apply. She favors higher expected value on ties and rechecks the decision after every success. Explicit Green Garnet orders keep their own requirements.

Wren changes her work clothes for the relevant skill, checks her live odds and logs the selected depth. Each roll requires a fresh appraisal showing the correct imbue, tinker count and increased intrinsic stat before she plans again. An unresolved result stops the sequence. Wren's page shows each roll's chance and the estimated survival through the planned slot at that moment. Old items, explicit orders and worn armor do not enter this process. Bags named in an outstanding explicit order stay reserved.

ACE `RecipeManager.GetTinkerChance`, `GetMaterialMod` and `TinkeringDifficulty` give ten slots and material modifiers 12 for Steel and Green Garnet, 11 for Opal. Mutations 0x38000011, 0x3800004B and 0x3800002E give the respective increments. `RecipeManager_New.GetNewRecipe` and `WorldObject.IsEnchantable` restrict Steel to enchantable armor and single-extremity clothing with an armor level. The risk budget, bag threshold and one-Opal allowance are workshop policy.

## Explicit Green Garnet follow-ups

A paired climb can request two ordinary improvements to a fire caster that Wren successfully imbued. Place a JSON record named `green-<Qwinnie GUID in decimal>` in the pairing directory before a paired resume. Both clients need the follow-up build. The fields are case sensitive.

| Fields | Meaning |
| --- | --- |
| `Owner`, `Wren`, `Target`, `Wcid` | Qwinnie, her sworn patron, the caster and its weenie class, all in decimal |
| `Work`, `FireBonus` | Item workmanship and initial intrinsic fire bonus in percentage points |
| `FirstBag`, `SecondBag` | Two distinct full Green Garnet bag IDs in order, both at least workmanship 8 |
| `FirstFloor`, `SecondFloor` | Minimum unrounded success probabilities, each from 0.99 to 1 |

At Koji's post Qwinnie checks the caster, history and remaining bags before other new tinkering jobs. She leaves pinned items alone. If the caster is wielded she needs a usable fire backup and puts the returned caster back on. The caster stays outside the spare roster. Wren requests the usual weapon profile for Focus, dresses for Magic Item Tinkering and checks that skill against each bag. If preparation or the odds check fails she returns the caster without starting that roll.

The first imbue uses slot one. Wren records each later slot before using its bag. A fresh appraisal must show Fire Rending, the new tinker count and one additional point of fire bonus per successful bag. An unresolved attempt cannot be repeated, even after a reconnect. The history closes the order at slot three or on destruction. The gear page lists each attempt separately.

ACE `RecipeManager_New.GetNewRecipe` selects world recipe 5202 for a caster (SELECT skill from recipe where id = 5202 gives Magic Item Tinkering, 30). `RecipeManager.GetTinkerChance`, `GetMaterialMod` and `TinkeringDifficulty` give Green Garnet modifier 12 and multipliers 1.1 and 1.3 for slots two and three. The 0x3800004B mutation adds 0.01 to ElementalDamageMod. The minimum odds and two-bag limit are workshop policy.

## Salvage reserve

Qwinnie's [sprint profile](../tools/templates/Autopilot-Qwinnie.ini) sets a replenishment target across her and Wren's full bags. Workmanship is the minimum on **new salvage inputs**. Part bags stay with Qwinnie. Existing single-tier bags still count. For Steel and Green Garnet she counts each full bag in its actual range and only pours partials into a batch in that same range. Wren reports the bag ID and average workmanship. The workshop page shows separate counts, loose units and targets.

The optional third number in `steel = 8, 16, 6` and `green garnet = 8, 6, 2` sets the WM4 to below WM8 target alongside the WM8+ target. Two-number profiles keep their single target. During migration, unknown workmanship cannot fill either split target or join a split batch. Older two-column manifests still identify reserved bags. Wren refreshes their quality on the next inventory read. The workshop uses ordinary peridot on spare armor and red garnet or white sapphire on eligible spare casters.

| Material | Workmanship | Full bags | Purpose | ACE recipe |
| --- | ---: | ---: | --- | ---: |
| Peridot | 4 | 25 | Four melee defense imbues | 4435 |
| Red garnet | 4 | 20 | Three Fire Rending successes on spare casters | 4452 |
| White sapphire | 4 | 9 | One Bludgeon Rending success on a spare blunt caster | 4453 |
| Zircon | 4 | 9 | One magic defense imbue | 4433 |
| Yellow topaz | 4 | 9 | One missile defense imbue | 4434 |
| Steel | 4 to below 8 | 6 | Early armor improvements | 3860 |
| Steel | 8+ | 16 | Two +20 armor level attempts per armor position | 3860 |
| Green garnet | 4 to below 8 | 2 | Early elemental damage improvements | 5202 |
| Green garnet | 8+ | 6 | Three elemental damage increases per caster on two survivors | 5202 |
| Opal | 8 | 2 | One mana conversion increase on each of those casters | 3979 |
| Linen | 8 | 2 | One 25% burden reduction attempt on each of two heavy pieces | 3854 |

### Why these numbers

Each ordinary attempt consumes one full 100-unit bag. A failure also destroys the item. Each successful imbue or ordinary improvement uses one of the ten tinkers on a piece. Only one imbue is allowed. Plan the imbue first on an expendable replacement. A weapon needs **Weapon Tinkering** for red garnet or white sapphire and **Magic Item Tinkering** for the green garnet and opal follow-ups. The three armor imbues and steel use Armor Tinkering. Linen uses Item Tinkering. A later failed improvement can still destroy an imbued piece.

The reserve assumes independent rolls at **25% per imbue** with sufficient spare items. This is a planning assumption. Wren's actual chance varies with the item, bag and buffed skill. For each desired number of successes `k`, take the smallest bag count `n` for which `1 - sum(comb(n,i) * 0.25**i * 0.75**(n-i) for i in range(k)) >= 0.90`. This gives 25 for four (90.4%), 20 for three (90.9%) and 9 for one (92.5%). The probabilities apply to each material separately. The ordinary improvements are budgets for a first pass, with replenishment after use. They do not assume ten successful tinkers.

The 106 bags weigh 10,600 burden out of 15,000 at 100 Strength before other possessions. They fit in Wren's first five side packs. Moving them changes their location and leaves their burden unchanged.

### Side packs

After the oath and initial Leadership request, Wren walks from Koji to Renald the Elder in Holtburg and returns to her post. She buys only the missing packs with her own pyreals. With her starter sack and five packs at 88 pyreals each, the trip costs 440 pyreals. She checks the shortfall again at the counter. If she is short of coin or container slots she uses the packs she has. A failed trip can retry after an hour.

| Side pack | Contents at the target | Slots used |
| --- | --- | ---: |
| 1 | Peridot | 24 |
| 2 | One more peridot, yellow topaz and zircon | 19 |
| 3 | Red garnet | 20 |
| 4 | Green garnet, opal and white sapphire | 19 |
| 5 | Linen and steel | 24 |
| 6 | Fire and Bludgeon Rending candidates, best first | Up to 6 |

Wren counts real containers in side slot order and skips foci. She groups full salvage bags by material and puts higher workmanship first within each material. She reserves space for other inventory and uses free slots in the first five packs for salvage overflow. Excess stays in her main pack. Sorting yields to buffs and workshop jobs. The saved bag list uses item IDs so a move between packs does not change Qwinnie's stock count.

The starting sack and pyreals come from ACE's `starterGear.json` for Jump, applied by `PlayerFactory.Create`. The Pack price and seller are in `Grounds/profiles/black-spawn-den-aluvian.json`, vendor 718, ware 136. The sack and pack each have 24 slots per `SELECT object_Id, value FROM ace_world.weenie_properties_int WHERE type = 6 AND object_Id IN (136,166)`.

### Workmanship and skill

ACE calculates difficulty as `floor(M × (5 + 2 × itemWM − bagWM × B / 5) × attemptMultiplier)`. B is 2 when the bag matches or exceeds the item, otherwise 1. M is 20 for these imbues, 12 for steel and green garnet, and 11 for linen and opal. Attempt multipliers run from 1 to 4.5. An unaugmented ordinary imbue has chance `1 / (3 × (1 + exp(0.03 × (difficulty − skill))))`. The 25% planning chance takes at least 37 skill above difficulty.

On a fresh workmanship-6 item, a workmanship-6 imbue bag gives difficulty 292 and needs skill 329 for that planning chance. On a workmanship-8 item the same bag gives difficulty 396, falling to 356 with a matching bag. Favor low-workmanship spares. Qwinnie's saved level-65 outfit had five workmanship-6 armor pieces, three workmanship-8 pieces and a workmanship-6 fire baton. Keeping inputs at 4 for imbues admits 99% of tier-4 and tier-5 workmanship rolls. A floor of 8 admits 20% of either tier. A bag averages contributors by item count, so older part bags can dilute the first batch.

### Choosing lower workmanship bags

For ordinary imbues with no augmentation, Wren's logged Weapon Tinkering of 449 gives the following chances. Each column uses the **finished bag's average**.

| Fresh caster | WM4 bag | WM6 bag | WM8 bag |
| --- | ---: | ---: | ---: |
| WM5 | 33.10% | 33.24% | 33.28% |
| WM6 | 32.57% | 33.04% | 33.15% |
| WM8 | 26.47% | 27.69% | 31.40% |

For the first two Green Garnets after a successful imbue, at 412 Magic Item Tinkering on a WM6 baton, two WM4 bags give 98.93% combined survival. WM4 then WM8 gives 99.48%, and two WM8 bags give 99.63%. With one WM4 and two WM8 bags available for these two rolls, the planner starts with WM4 and saves a WM8 bag.

Expected units per 100 otherwise eligible single items of one material, before bag overflows and stock limits, using Qwinnie's observed 160 Salvaging and assuming no salvage augmentations. The estimate weights `1 + floor(160 × workmanship / 194)` by ACE's `Factories/Tables/WorkmanshipChance.cs` probabilities. These are alternative cuts of the same loot.

| Loot tier | WM6+ | WM4+ | WM4–7 alone | WM8+ alone |
| --- | ---: | ---: | ---: | ---: |
| 4 | 464 | 559 | 419 | 140 |
| 5 | 546 | 583 | 438 | 145 |
| 6 | 615 | 639 | 299 | 340 |

### Evidence

- Pinned ACE 95ef426d in Factories/Tables/Wcids/Weapons/CasterWcids.cs, Entity/Mutations/Casters, Entity/Mutations/Recipes/3800003E, WorldObjects/WorldObject_Weapon.cs (GetWeaponResistanceModifier, GetRendingMod and GetBaseSkillImbued) and WorldObjects/Creature_Properties.cs (GetResistanceMod). The reserve thresholds and ranking weights are local policy.

- Pinned ACE `95ef426d`, `Managers/RecipeManager.cs` (`GetTinkerChance`, `GetMaterialMod`, `TinkeringDifficulty`, `HandleRecipe`), `Managers/RecipeManager_New.cs` (`GetNewRecipe`), `WorldObjects/SkillCheck.cs` (`GetSkillChance`) and `Entity/Mutations/Recipes/380000{11,19,2E,37,38,39,3B,3E,4B}*.txt` for the effects and tinker count.
- `Factories/Tables/WorkmanshipChance.cs` (`Roll`), `WorldObjects/Player_Crafting.cs` (`TryAddSalvage`), `WorldObjects/WorldObject_Properties.cs` (`Workmanship`), `WorldObjects/Player_Inventory.cs` (`GetEncumbranceCapacity`).
- Read-only checks against the pinned world and Qwinnie's saved equipment on 2026-12-21. The equipment query shows the current outfit if run again.

```sql
SELECT id, skill, salvage_Type, success_Destroy_Source_Chance, success_Destroy_Source_Amount,
       fail_Destroy_Source_Chance, fail_Destroy_Source_Amount, fail_Destroy_Target_Chance, fail_Destroy_Target_Amount
FROM ace_world.recipe WHERE id IN (3854,3860,3979,4433,4434,4435,4452,4453,5202);
SELECT recipe_Id, stat, value, message FROM ace_world.recipe_requirements_int
WHERE recipe_Id IN (3854,3860,3979,4433,4434,4435,4452,4453,5202) AND stat IN (92,171,179);
SELECT object_Id, type, value FROM ace_world.weenie_properties_int
WHERE (object_Id = 1 AND type = 6)
   OR (object_Id IN (29260,31821,37225) AND type = 45)
   OR (object_Id IN (20987,20993,21050,21065,21066,21069,21086,21088,21089) AND type = 5);
SELECT w.class_Name, p.type, p.value FROM ace_shard.character c
JOIN ace_shard.biota_properties_i_i_d t ON t.value = c.id AND t.type = 3
JOIN ace_shard.biota b ON b.id = t.object_Id
JOIN ace_world.weenie w ON w.class_Id = b.weenie_Class_Id
JOIN ace_shard.biota_properties_int p ON p.object_Id = b.id AND p.type IN (28,105)
WHERE c.name = 'Qwinnie' AND c.is_Deleted = 0;
```

## Live checks for the next fresh run

1. Check the new Wren's zero XP and starting skills in the log. Delay the oath response and confirm Qwinnie stays at level 1 until the profile matches.
2. Check Wren's first XP gain against allegiance pass-up. Confirm she reaches Koji, receives Leadership, and requests it again an hour later.
3. Fill her pack and verify Qwinnie retains a full bag. Free space, hand over the bag and verify the collection count stays constant.
4. Use disposable armor. Verify all three workshop buffs land before the roll. Confirm a lost spare clears the job, a surviving piece comes back and a reconnect never repeats an attempt.
5. At level 20 check a low-value spare against the appraisal log, the sale and the Ust. Verify a better eleventh spare displaces the caster outside the mixed shortlist. Check that a low chance defers the job with both item and bag intact.
6. Check a low-value tinkering cantrip on armor, first as a protected upgrade for Qwinnie and then as a released spare. Verify Wren wears the spare only if she meets its requirements and puts it away after the job.
7. Resume the pair and verify both character IDs and their relationship are unchanged.
8. When a spare Blunt caster and White Sapphire are available, verify the `bludgeon` job requires a usable backup, spends White Sapphire and checks for effect 0x20. Check the returned caster's bludgeon score and follow-up history.
