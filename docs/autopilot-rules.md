# The autopilot's standing rules

The owner's rulings on how an automated character plays. They hold for every character and every ground unless a line
says otherwise. Each line gives the rule and where its mechanics are written: a decision in a milestone plan, or a
section of [session.md](session.md).

- A new ruling is added here in the change that builds it.
- A ruling that replaces another replaces its line here.
- The method behind all of them is CLAUDE.md, "Numbers come from the corpus": every creature's facts are in the world
  database, so nothing about a fight is guessed.

## How she is judged

- **By the screen.** The owner judges the autopilot by what is on screen: a player's game that plays itself. What a
  player could not do with the retail interface, the autopilot does not do.
- **No limits on the interface** (2026-11-22). The whole retail interface is the player's at every moment. The
  automation never holds a page up or keeps one shut, and nothing on screen shows only at certain times. The panel
  director opens a page and yields to the player's own action (`AutopilotPanelDirector`). The level-up page hold of
  2026-11-18 is withdrawn.
- **A player's rules** (2026-11-11; `--autopilot-player-rules`, on by default). Every spell she casts is on her spell
  bar, and what she drinks is on the shortcut bar. A new automated action goes through the path a person's would
  (a bar, a panel, a shortcut) and shows on screen.
- **Legal movement** (2026-11-15). She moves by key presses through the client's own movement and collision code. A
  position is never written to the server.
- **Retail travel first** (2026-10-23). Where retail has a travel spell (Lifestone Recall, a portal tie and recall),
  she uses it, or walks on the wayfinder, before any server hop.
- **The controls** (M5 D145). `/stop` and `/auto`, typed in chat and never sent to the server, are the only hand-off.
  While the autopilot runs, the movement keys do nothing. After `/stop` the game is the player's. `/auto` checks every
  state a fight needs, then resumes.
- **An order may risk her** (2026-11-22; [instructions.md](instructions.md), the owner's ruling 5). A model's order
  through the MCP may ask for anything, even what could get her killed. No safety guard refuses it: a check that
  refuses only for risk is a named warning in the order's report and the log, and the order runs. An order is still
  refused for a fact it cannot run against, a person's hold and the kill switch still win, and the player's rules stay.
  Her reflexes stay on while she carries out an order: she heals, fights back and retreats as the survival layer says.
  This is about orders only: her own choices keep every rule here.

## One picture of the world

- **What the client draws, the automation knows** (2026-11-12). The automation reads the same value the screen uses,
  never a second, older copy. The fight reads a creature's on-screen position, not the server's last report. Before
  a failure is explained as "she did not know X", check whether another part of the client knows X, and read ACE's
  source for what the server sends.
- **There is no unknown creature** (2026-11-15). A creature's maximum health and its other facts come from the world
  database (the ground profiles, then the full creature table). Its current health is that maximum less the damage
  her own lines report.
- **Solid objects** (2026-11-21; session.md section 130). Every object that is not Ethereal and has a shape in the
  walking band is a body, outdoors and in rooms. It is read from the live object state and the Setup's shape, never
  from a hand list of types. `IgnoreCollisions` does not make an object walkable.
- **A lull means no hits** (2026-11-15). A lull is no damage notice from any creature inside the window, whatever
  list the creature is on. A creature she left that hits her again is fought. Every "lull" or "no attacker" log line
  names the last hit heard.

## General rules, not hand-sized ones

- **Profiles hold facts only** (2026-11-13). A ground's profile holds its layout, its creatures' world stats with
  their sources, the entry, the exit, the routes, the home and the vendors. Every number about how a character
  fights, or what it carries, is computed at run time from the live character and the creatures' facts. A constant
  that remains is general, one line, with its reason.
- **Rules are audited for her level** (2026-11-06). Before a new rung or ground, every fight, vitals, buff and trip
  rule is checked against what she really has at that level (the spell learned, the item, the skill, the stock), and
  a live log shows that it fired. A rule that silently does nothing looks the same as one that works.
- **A share borrowed from another build is checked** (2026-11-05, 2026-11-08). Survival stats get a rule from the
  ground's real hit sizes. Maximum Health, and any one attribute, takes about 5% of the experience spent and never
  more than 10%. The real spend is read from the log's `xp: raise` lines.
- **Every attribute gets experience** (2026-11-23; session.md section 67, "Every attribute"). No attribute is
  worthless, Coordination included: each of the six is raised to a floor of a quarter of the attribute cap, 2.5% of
  the experience earned, before the shares. The caps and the allocation's account still hold, so a floor fills over
  several allocations. The `xp: attributes:` line names what a point of each attribute gives her.
- **Every trained skill gets experience** (2026-11-24; session.md section 67, "Every skill"). No trained or
  specialised skill stays at no points, Jump and Loyalty included: each is raised to at least 0.5% of the
  experience earned (the first rank at or over it), after the every-attribute floor and before the shares, the least-spent skill first. A skill
  already over the floor gets nothing from it; an untrained skill, or one at its rank cap, is skipped by name on the
  `xp: skills:` line.

## Staying alive

- **Survival sits above every activity** (2026-11-09; M6 D119; [automation-engine.md](automation-engine.md)). One
  layer decides go, wait or leave for fights, quests, walks and trips alike.
- **Vitals** (M5 D88). In a fight mana may run down to its floor, and stamina is kept near full. At the floor she
  presses Stamina to Mana until it lands, then Revitalize Self, then fights on. She never waits for mana. Mana costs
  time, not stock, so fights are compared in all-in seconds a kill.
- **Choices are made at cast time** from her live skills and vitals (which drain level, a bolt or a vulnerability
  first), never fixed when the character is built.
- **Low health in a fight.** She drains an attacker when the drain heals more a second than Heal Self, and casts Heal
  Self otherwise. The choice comes from the spell data, her skill and the target's known health.
- **She answers every attacker** (M5 D88), even a creature the ground marks as avoided. Travel legs are the one
  exception (see "Moving").
- **A line before every bolt** (2026-11-23; session.md section 215). Off a mapped ground (travel, a quest's walk and
  kill, the pull on a walk) she checks her line before each War Magic bolt. With none, she steps once to a spot that
  has one; still none, she pays for no bolt and Life Magic takes the target.
- **The aggro-aware walk is for outdoors** (2026-11-23; session.md section 200.6). Indoors she runs to where she is
  going and fights only what attacks her: no pull and no reroute round a group asleep on the way. A quest's hunt,
  below, is the one exception.
- **A quest's dungeon is hunted when its file says so** (2026-11-24; session.md section 80, "A hunt in the quest's
  dungeon"). On Worcer's Missing Heirlooms, in the Holtburg Redoubt, she shoots every drudge she sees, not only the
  ones that attack her: a creature in the dungeon, within her cast range, with a clear line. She walks toward none.
  She does not take the way out until handing the quest in would bring her to the level its ladder band ends at
  (10): she hunts the Redoubt first, touring the quest's own places, then walks out and hands it in. Already there,
  she leaves at once. A stretch with nothing in sight and no experience gained, as long as the file's bound, ends the
  hunt, and she hands in anyway. Her vitals and retreat rules are unchanged. The rule is the quest file's `hunt`, so
  another quest takes it by its own file.
- **Held back while winning is not stuck** (2026-11-24; `WalkStops`). A walk that gains nothing over three stops of
  fights recalls her only when those fights kill nothing, or when it has also gained nothing over six stops. Fights she
  wins may pull her back a few metres without ending the trip.
- **A trip that turns back picks another ground** (2026-11-24). When a trip out to a ground retreats and she is home
  alive, that ground is set aside for one buff cycle and the ladder picks another. It does not use up a recovery or end
  the run.
- **No looting under fire** (2026-11-22). Corpses she put off wait until the fight is over.
- **The way out has no mana reserve** (2026-11-24; session.md section 112; `ManaWayOut`). No fight path refuses a bolt,
  a heal or a buff for the way out's mana, and none leaves a fight on a mana line: she spends her mana freely. This
  replaces the reserve of Lifestone Recall and one heal (M6 7 BE), the travel legs' Heal Self reserve (the audit's
  finding 8, 2026-11-19) and the rule that the last attacker's kill may spend below the reserve (2026-11-22). The way
  out is the recall itself, in one of two ways:
  - **Under level 32, or with Mana Conversion untrained**, one Mana Potion is kept for Lifestone Recall. No drink for
    mana takes the last one. When a way out is due and her mana is under the recall's cost, she drinks, checks that
    her mana rose, then casts.
  - **From level 32 with Mana Conversion trained**, no potion is kept. When a way out is due she casts Lifestone
    Recall and casts it again after a fizzle or a refusal for mana until it lands, as many times as her mana pays a
    fizzle.
- **A missing supply never stops the climb** (2026-11-24). A supply she lacks calls a trip like any short line. When
  a buy fails she goes on without it. With too little mana to recall and no potion, she does what she can, and may
  die.
- **Retreat on real danger only** (2026-11-22; session.md section 201). She leaves a fight when the next hit can kill
  her, no heal is payable, the emergency drain is set aside, or the race reads lost. A loss of health the race read
  says she holds is no reason to leave.
- **The race counts kills about to land** (2026-11-24; session.md section 140). An attacker is counted dead when her
  bolts in flight and the casts she can finish before her health reaches the safety line cover its health left. The
  race is then judged on the survivors' incoming. The hard safety lines do not move.
- **The health floor counts her armour** (2026-11-22; session.md section 201). Her base health must take two of the
  hardest hits of her ground as they land through the armour she wears, with no buff counted. The floor is lowered
  this way; the cap is not raised. Strength keeps its 10% cap.
- **Rebuffing** is done in the lull after a kill. Under fire she recasts only a line that has lapsed or is about to.
  On the ground she stays in the magic stance.
- **She resumes from nearly any state.** At every start she checks her lifestone bind, her portal tie, her components
  and kit, a corpse of her own, her vitae and her buffs, and fixes each.
- **Before a long run, an edge-case pass**, proved offline by tests first: coin stacks, leftovers no vendor buys, a
  death with a full pack, vitae, a stop while dead or busy, a failed trip, a reconnect.

## Buffs and spells

- **She buffs everything herself** (2026-11-06): every base attribute and every school. The order is Focus, Willpower
  and Creature Enchantment Mastery at level II, the same three at III, then the rest. Each level is chosen from her
  buffed skill, read again after each step.
- **Cast chance.** A buff may be cast at a 75% chance. The 95% line is for combat only (amends M6 D4 and D41).
- **Her hands come back before the next cast** (2026-11-23; session.md section 214). She sends a cast only once her
  last gesture, her return to Ready and any change of stance have played, so each spell lands at the end of its own hand
  raise. A person's cast goes at once, as in retail.
- **She keeps pushing.** At every level-up and town stop she checks the next buff level each school can reach, buys
  it, and aims experience at it.
- **Every bar full.** She enters a dungeon, and starts each fight, with mana full, and keeps Regeneration,
  Rejuvenation and Mana Renewal up. Stamina is filled only to what the next leg needs (amended 2026-11-23).
- **Her rest to recharge** (the owner, 2026-11-23, amended 2026-11-24; session.md section 108). Mana comes from Stamina
  to Mana and mana drinks; stamina from her own Revitalize Self or a Stamina Potion. Under level 36 with Mana Conversion
  untrained, a bar none of these fills may be rested for, lying down. From level 36, or with Mana Conversion trained,
  she never sits or lies down to recharge, and when none of these fills a bar she goes on. Either way a rest goes only
  to the bar's need, never to a full bar for its own sake, and she stands before any other action. A bar within one
  cast or one drink of its need is no reason to stop. Stamina is waited for only to its need: a leg needs one jump's
  stamina at most, and under the vitals policy the fight's pull holds no stamina line. The rule holds for every rest
  that waits for a bar: the keeper's, the travel wait, the fight's rest before a pull, the buff pass's wait and the
  door's recharge; a ground's profile names no posture. From level 36 her stamina comes from her own Revitalize Self,
  so she learns it by then; a missing spell or supply never stops the run: she goes on, warned by name. (Amended
  2026-11-24: it was "she never sits or lies down to recharge" at every level.)
- **Her own buffs, not the bot's** (2026-11-17). In a long hunt she renews lapsing lines herself between kills. A
  quest hunt never leaves for a trip to the buff bot. The bot helps; she does not depend on it.
- **Once she casts every spell the bot does, she stops visiting it** (2026-11-23; session.md section 201). When her
  book holds each of the bot's lines at its level or higher, her own skill lands it and she holds or can buy its
  components, she plans no stop at the bot (no trip for its buffs, no fee stop) and buffs herself wherever she is.
  The Platinum Scarabs she holds stay; only the fee's buying stops. While any line falls short, the bot's stop stays.
- **She recasts every buff the bot gives her that she knows** (2026-11-22; session.md section 201). The bot's lines
  she holds a level of are lines of her own pass, at the level her book holds.
- **She casts her own buffs while the bot casts** (2026-11-22; session.md section 201). At the bot she casts her own
  pass during its round, where she stands, and leaves its lines to it.
- **The bot in view** (2026-11-22, interim; session.md section 201). For the bot's round she stands back from it and
  turns her body, not the camera, so that it shows on screen beside her.
- **She labels what she banks, and the bot gives back by the label** (2026-11-24; session.md section 216). Before each
  piece she hands the bot, she inscribes it with its material, its cantrips and its name, in lower case
  (`gold major focus shirt`); a part not known is left out, never guessed. A piece that cannot be inscribed is banked
  anyway. The bot's commands stay single words except the give-back's argument: `giveback <n>`, `giveback all`, or
  `giveback` and words of a piece's inscription. Words that name exactly one of the teller's pieces give it; none or
  several are answered so, and nothing is given. His list and his notebook show each label. Pieces banked before stay
  unlabelled.
- **She backs off after paying the bot** (2026-11-23; session.md section 201). Handing him the fee's Platinum Scarab
  brings her up to him. She then steps back to stand 4 to 5 m from him before his round, not 1 m away.
- **She buys every spell she might cast** (2026-11-16; amended 2026-11-20 and 2026-11-22; session.md section 194):
  every castable spell of her trained schools, as her coin allows above a reserve, ordered by use. She does not buy
  the lines that only weaken a target or its armour; buffs for others are still bought. Upgrades ride on trips she
  makes anyway. Only a spell a gate needs calls a trip of its own.
- **A target her bolts cannot hurt** (2026-11-16), such as one hovering out of a projectile's reach, is fought with
  Life Magic's direct damage (Harm Other, the drains), which has no projectile.
- **A Mastery before a roll** (2026-11-23; session.md section 213). Before a recipe's roll she casts the strongest
  Mastery Self of the roll's skill that she knows, and her chance is weighed with it counted.
- **Alchemy** (M6 D136; confirmed 2026-11-22). Her level-up credits bank. She trains Alchemy from them only when a job
  she takes needs it (the Atlan wand is the first). It is never trained at creation and never granted.

## Gear and supplies

The mechanics are in [pack-rules.md](pack-rules.md).

- **Cantrips first** (2026-11-15). The aim is a Minor or better cantrip for her core attributes and skills in every
  armour and jewellery slot. A piece's other built-in spells, and even its armour numbers, come second. A built-in
  spell that is not a cantrip is never counted as a gain or a loss: her own lines sit over it.
- **Great cantrips are kept.** A piece with a Major or better cantrip is kept even while her Arcane Lore cannot light
  it. A piece whose activation needs a skill she lacks is kept too, but she wears the best piece that works for her.
  A defence skill is the exception (next line).
- **A piece that needs a defence skill is never picked up** (2026-11-22; session.md section 201): Melee, Missile or
  Magic Defense, to wield it or for its magic. A quest's want is the one exception. One she already holds is sold.
- **A cantrip piece may come off** for a named reason (2026-11-18). The log line names it. An explicit equip order is
  such a reason (see "An order may risk her"): the piece it takes off is named with its cantrips, as a warning.
- **Pins and keeps** (2026-11-22; docs/instructions.md section 16, slice S7). A pinned piece, worn or in the pack, is
  never taken off, sold, dropped for room or banked by her own choices or a model's order. A weenie an order bought or
  fetched, or the owner keeps, is never sold, dropped for room or banked. Pins and keeps are set and ended by the
  owner's role or a person alone: a director's order cannot set a pin, though its buy, get or hunt keeps what it
  fetches. They limit the automation, never a person: a person's own wear and own sale always win. Her reflexes stay
  on.
- **Unpin all** (2026-11-24). An unpin may name a scope in place of a piece: `worn` ends the pins of the pieces she
  wears, `carried` those of every other piece, and `all` both.
- **Retrieve and discard** (2026-11-24; [instructions.md](instructions.md) sections 3 and 4; session.md section 117,
  "Retrieve and discard"). The owner's role alone, or a person, may order named pieces out of the villa's chests. A
  retrieved piece is held, pinned, until it is released (an unpin). A discarded piece is held on the discard list and
  dropped on the ground at home on her next town trip, where it decays; a pin or a keep holds it back until the owner
  ends that. The buff bot's pieces are discarded by the bot himself (his own drop order), never by her. A quest
  material is never discarded.
- **A worn, lit piece is never judged by her lore now**: a dip in lore does not make it dark.
- **Arcane Lore** rises by experience. She spends on it when gear she holds needs more lore to light.
- **Foci first** (2026-11-20). A missing focus of a trained school heads the trip's list. Single components are sold
  only once all four foci are held.
- **Consumables are sized to about 75 minutes** of measured use, and to her carrying capacity, so that town trips
  fall about once an hour and loot has room (2026-11-19).
- **She carries a lot of Platinum Scarabs** (2026-11-23; session.md section 69). They pay the buff bot's fee and are the
  component of her level VII spells. She keeps 100, and 250 while that is easily affordable: while her spare money (her
  coin and trade notes above the coin floor and every reserve, the villa's money among them) covers the 150 more twice
  over. At Uziz's 15,500 each that is 4,650,000. She does not buy them all at once: each visit to Uziz's archmage buys
  one lot of at most 25, about six hours of the bot's rounds, so she reaches the keep over many visits. A lot is bought
  whenever her way passes him, and when she holds under an hour of the bot's fees the stop at the bot goes there first.
  A buy never spends the villa's money.
- **Mana Scarabs go on her shopping list** (2026-11-24; session.md section 194). Every level VIII spell burns one.
  She lists them only while her book holds a spell that burns them, at the list's usual count: two casts of each line
  that burns them. Her home sells none, so the list names the cheapest seller away from home that a trip reaches. No
  such trip exists yet: the one seller without a gate is Gilly in Candeth Keep, which none of her routes reach. Until
  one does, each visit home says so as a warning, and her level VIII lines cast level VII.
- **Potions** are supplies only until the stamina dance covers her mana, and are dropped then (2026-11-19). While
  they are dropped she loots no drinks, and a drink she does not drink is never looted to sell (2026-11-22;
  session.md section 191).
- **Blackmoor's Favor** stays active: used at home, never dropped or sold.
- **Weight is fine** (2026-11-22). Burden over 100% is not a fault, and the load line is never lowered. Loot left
  behind for want of a free slot is the real cost.
- **Side packs.** She buys them and uses them.
- **Packs, then a villa** (2026-11-15; session.md sections 117 and 118). The finds she keeps go into a villa's storage
  chests once her packs are full. She buys the villa with her own money.
- **The villa waits for level 50** (2026-11-24; `VillaSchedule.FromLevel`). Under level 50, with no house owned, no villa
  step runs: no Crude Lockpick, no writ stones, no purchase. A house she already owns keeps its rent and storage at
  any level.
- **Quest materials stay with her** (2026-11-23; session.md section 117). Quest materials never go into storage, and
  any found there come back: an item a quest she may still run uses stays in her packs, and before such a quest's
  errand she fetches what the villa's chests hold of it, so what she counts is all she has.
- **The villa is the owner's to buy** (2026-11-23; instructions.md section 16, slice S8). A model's order never buys
  the villa: it may run the schedule's other steps at the schedule's own pace, and at the purchase it is refused by
  name. Her own schedule and a person's `/villa` still buy it.
- **Villa 1423 at Mire Hill** (2026-11-22). The survey of every villa through the trip planner
  (`cache/m6/villa/survey/survey.md`) found them all one building at one price. Of those whose storage walk plans,
  1423 stands nearest a dungeon she ranks well: 346.1 m from the Incunabula Vault's entrance.
- **Armour.** A mage wears leather armour, not the robe and not plate (2026-11-12).

## Moving

- **Move with purpose** (M5 D47). Every walk has a named reason, logged when it starts. With none, she holds where
  the next respawn is due. What she sees updates what she believes: a spawn spot in view with no creature is empty.
- **A walk must be worth it** (2026-11-22; `--fight-walk-worth`, on by default; session.md section 195). A tour walk
  goes only when its kill comes sooner than the next respawn she can reach without walking.
- **Walking that looks bad is a defect**, even when it arrives. A swinging or oscillating camera stops the run.
  Steering is proved offline on the headless walker before any live run.
- **Being surrounded is fine for a mage** (M5 D94). She fights where she stands and then resumes the walk.
- **Travel legs** (M6 D137; amended 2026-11-22; session.md section 196). She runs past what she can outpace. She
  fights an attacker that keeps pace and keeps hitting, or one in her way. Creatures that will catch her anyway, and
  whose race she wins, are fought as they come. She leaves only when the race reads lost.
- **Wake reach on the way** (2026-11-22; M6 D145; `--travel-aggro`, pull by default; session.md section 200). On a
  travel leg or a quest walk she works out, from the world database, where each sleeping creature on the route would
  wake on her, and keeps out of every one she can. A group the route cannot keep out of is judged by the survival
  race with all of it on her. One she wins, she pulls on purpose with her bolt from a spot she picks. One she does not,
  she walks round, or takes in pieces from its edge. Only when none of these works does the travel legs' rule above
  stand. Waiting never clears the way: a sleeping creature never moves.
- **No loot on travel legs** (2026-11-22; log tag `m6-travel-no-loot`).
- **Heal to full before walking on** (2026-11-24; session.md section 123, rule d). After a fight on a travel leg, in the
  lull, she heals to full with Heal Self before she walks on, beside topping off her mana and stamina.
- **Run speed is weighed by walking time** (2026-11-23; session.md section 67). Run, and Quickness through Run, are
  worth the walking minutes an hour a rank saves her. Those minutes are measured from her own record and ACE's run-rate
  formula. The spend buys a rank while those minutes, hunted at her measured experience an hour, bring more than the
  same experience would bring her kills through the magic skills. Quickness keeps the 10% attribute cap.
- **The corpse trip** starts with full vitals, and fights what is near its path before looting.

## Runs and reviews

- **Long runs loot** (`--fight-loot=on`; M5 D155). The option's default, and the gate's journeys, stay off.
- **Long runs log everything** (CLAUDE.md, "Quality").
- **The villa and the Atlan wand are part of the run** (2026-11-23; session.md section 213). A run that names them
  (`--autopilot-finish`) gets them even when that is not efficient. Its level stop waits until the wand is done and
  the house is hers. Neither is ever dropped for having failed or for being slow. Under the stop level's hold she
  works them: a step that can start takes her home at the next lull, and while they wait she hunts. A kill task whose
  kills are complete is worked the same way. A held trophy alone holds nothing: the stop's way home hands it in. Only
  a goal the stop level puts out of reach is left undone, and the run says so at its start. A stop request and a time
  limit stop the run as always. With no goal named the level stops it at once.
- **A stop ends a hunt between kills** (2026-11-23; session.md section 54, "A pending stop request"). An exit, or
  any other stop request, does not wait out a hunt. A hunt for a quest's items, a kill task's or an ordered hunt is
  cut between kills: no creature on her or in her fight, the last corpse looted, her health and mana over the fight's
  own retreat lines. Then she goes home and the run stops. What the hunt gathered is kept: the items stay in her packs,
  and the next call goes on from what she holds. A walk, a portal hop, a quest's other steps (a give, a combine, a
  talk) and a fight in progress still end at their own end first.
- **No failing for ever** (2026-11-23; session.md section 213). The worst a failure does is set its objective aside
  for one full buff cycle, spent doing something else. Then it is weighed again by its own rules, as if fresh. This
  holds for a quest errand, a turn-in, a kill task, a villa step and a stone cave, and after a death in one of them.
  It holds too for a supply stop in town that kept failing, the stop for the buff bot's fee, and a way to a hunting
  ground she gave up because the race was lost. After a death she does not go back while the death's weakness is
  still on her. A ground the launch holds stays held.
- **Reviewing a run** (2026-11-22). Wastes are ranked by minutes lost: town trips, standing still, wasted casts (a
  dead target, a fizzle), waiting, spinning. Burden is not one of them.
- **Reporting her state.** A report that she is safe, or in a lull, is checked against the damage lines for that
  moment first. The log's own verdict is not passed on unchecked.
- **Reading a fight log.** The game prints "1 point" in the singular, and prints no damage line for a killing blow.
- **The owner's retail memories are general.** A recollection of how retail was is never pinned to one dungeon, trap
  or creature unless the owner named it. Where ACE's data has a gap, it stays as ACE has it until there is evidence.
