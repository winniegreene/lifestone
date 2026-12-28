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
- **One walking rule.** Shopping, pickup runs, hunts and quests use the [shared room planner](wayfinding.md).
  Every step of a detour must pass the same obstruction check, including shortcuts through a room.
- **Solid objects** (2026-11-21; session.md section 130). Every object that is not Ethereal and has a shape in the
  walking band is a body, outdoors and in rooms. It is read from the live object state and the Setup's shape, never
  from a hand list of types. `IgnoreCollisions` does not make an object walkable.
- **Supplies in a fight-back** (2026-11-26; session.md section 111, "The keeper rule"). A fight-back still reads her
  supplies. A line under its stop line sends her home at once by Lifestone Recall. A trip she owes (she was leaving for
  one, or a line is under its trip line) waits for a lull at most 45 s, then she recalls home. Either way she leaves only
  while the recall can be paid; otherwise she fights on and goes at the lull.
- **The limit of an owed trip's wait** (the owner, 2026-12-15; `trip_wait_seconds` in her settings file, `none` by
  default). A trip she owes while she hunts (a line under its trip line, a sale, the hour, a lapsed buff
  line) waits for a lull with attackers on her. `none` = as long as it takes. With a number of seconds, 10 to 600, she
  leaves by Lifestone Recall once the wait has run that long, on the same terms as above: only while the recall can be
  paid, otherwise she fights on and goes at the lull. The number is the fight-back's limit too, in place of its 45 s.
  Her file is the only place it is set; it is `none` by default and 45 in Qwinnie's file, after the test character
  left a fight by the recall at the limit. A return for bot buffs follows the spell timer described below.
- **A lull means no hits** (2026-11-15). A lull is no damage notice from any creature inside the window, whatever
  list the creature is on. A creature she left that hits her again is fought. Every "lull" or "no attacker" log line
  names the last hit heard. One read answers it for the trip and the keeper alike (session.md section 111): a trip
  leaves in the lull, and her rest, buffs and stations before it are not stopped by a creature that only stands near.
  A hit stops them; she fights back, and goes on at the next lull.

## General rules, not hand-sized ones

- **Profiles hold facts only** (2026-11-13). A ground's profile holds its layout, its creatures' world stats with
  their sources, the entry, the exit, the routes, the home and the vendors. Every number about how a character
  fights, or what it carries, is computed at run time from the live character and the creatures' facts. A constant
  that remains is general, one line, with its reason. The loot floors are the one exception the owner made
  (2026-12-17): they are her own figures in her settings file ("Her loot floors"), and no profile holds one.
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
- **Defense and enchantments share XP.** The climber keeps the planned War and Life ranks. Item Enchantment,
  Creature Enchantment, Magic Defense and Melee Defense share the enchantment budget equally once trained.
  Required spell ranks take priority and count toward each skill's total. At each ordinary raise she buys
  the next affordable rank for the skill with the least lifetime XP below its target. A newly trained
  defense can catch up over several levels. See the four individual totals in the `xp: shares:` line.
- **Qwinnie's Loyalty** uses the ordinary skill floor through level 79. With `loyalty_from_level = 80`,
  she then buys the highest whole rank within 2% of lifetime XP, counting all XP already spent on Loyalty.
  She uses available XP at the normal spending passes. At level 80 that buys rank 127 for 9,217,523 XP.
  An existing sprint file gets the setting on its next launch if missing. An explicit `none` keeps the
  ordinary floor, as in the default Winnie and Dora files.

## The swordsman

Every rule in this file holds for Hazzard too, unless a line here says otherwise; "she" is the character. His design and
its figures are [hazzard.md](hazzard.md).

- **What he is** (the owner, 2026-12-23): an Aluvian man with a sword and a shield. He starts with 100 Strength, 100
  Coordination and 100 Focus. Melee Defense and Heavy Weapons are specialised at his creation. The other skills come in
  this order: Shield, Healing, Item Enchantment, Life Magic, Creature Enchantment. The first three are trained at his
  creation, and the last two as soon as his levels pay for them ("What his credits buy").
- **His experience goes to Heavy Weapons first, then to Melee Defense** (the owner, 2026-12-23). The limit of 10% of the
  experience for Maximum Health, and for any one attribute, is his too. His plan aims at that limit and hers at 5%, since
  a swing and a blow taken lean on both ("How he spends experience").
- **The buff bot gives him buffs and nothing else** (the owner, 2026-12-23). He asks for the fighter's round, `sword`. He
  banks nothing with the bot and asks for no banked piece.
- **His hands hold a weapon and a shield** after every start, death and town trip: the best of his weapon skill that he may
  wield and the best shield, by one rule ("What his hands hold"). A sword, or the dirk his Academy made, goes before any
  other weapon of that skill, and that dirk is never sold or dropped. He keeps one wand in the pack where she keeps two.
- **He is a swordsman: a sword goes before speed.** While he holds neither a sword nor his dirk he takes the first sword of
  his skill that he may wield off a corpse, though he kills slower with it than with what is in his hand.
- **He takes a better sword or shield off a corpse, whatever it sells for,** and has it in hand before the next fight.
  Better is a sword that fells the creatures of his ground faster, and a shield that stops more of a blow there ("What his
  hands hold"). One better sword that he can wield within ten levels is kept for then, and the one an errand's hunt needs
  until that hunt is over. `found_weapons` in his settings file
  turns all of it off.
- **His first armour is the starting chest's plate** ("His first armour"). The robe and the leather set are hers. A piece of
  it goes when a better one is worn in its place, and no part of him is left bare for it ("What he wears"). It then goes
  back to the man who gave it.
- **He wears what his own fight gains by,** and nothing for its lines alone: a line that changes nothing in his fight is
  worth nothing, on a free finger too. The loot, the town trip, the keep and the sale ask that one question ("What he wears").
  A piece that asks for Melee Defense is judged like any other, for he trains it. One that asks for Missile or Magic Defense
  is never picked up.
- **He carries no spare gear.** He banks nothing, so what he does not wear is sold on the next trip. A great piece that covers a
  part of the body better than his whole piece there waits for its other half.
- **He casts his own buffs where the bot's round ends:** the armour lines on what he wears and on the shield. Sword and
  shield go to the pack for it, only where nothing can attack him ("His own buffs"). No trip is made for tapers, scarabs or a
  scroll: a visit made for another reason buys what those buffs burn, and nothing for a bolt or for mana. The Platinum Scarab
  is only the buff bot's fee to him, from level 60.
- **He heals with kits and drinks and does not run short of them** ("What he carries"). He buys the kit and the drinks of his
  home town's healer that give back the most a second where he heals, their chance counted, of those his money pays. He takes
  them off corpses too, whatever their value, while he holds less than a sale leaves him, and they count like bought ones. He
  carries what his own hunts use between two trips, and never less than a model's hour takes. `healing_kits_to_carry`,
  `stamina_drinks_to_carry` and `health_drinks_to_carry` in his settings file (`own`) name another count, and 0 is none.
- **A healing kit heals him, then a health drink,** in a fight and out of one: he casts nothing in the field ("How he
  stays alive"). Under attack no kit takes the last of his stamina: a stamina drink goes before it.
- **Less than half a kit's uses calls a trip,** and so does the last stamina drink gone, since at no stamina a kit heals
  nothing. With no kit and no health drink left it does not wait, when his hunts there ask for heals. The loot he carries counts as money for it. A trip that this money cannot use is not made, and with nothing
  left that heals him all of it may go on kits. In town he sells first. The coin he then holds chooses the kit and the
  drinks, and they are bought before a focus and a scroll.
- **A sale leaves him two trips' worth of both.** The kit that heals him worst goes first, and of two alike the emptier
  ([pack-rules.md](pack-rules.md)).
- **He turns health into stamina, heals himself and fights on** (the owner), once he has Healing and Life Magic.
  Between fights the spell goes before a rest, and a rest before a drink. In a fight it goes only where he would fall without
  it: to win, or to come nearest to that when he can not get home either ("His stamina").
- **He rests before a pull** with his stamina under 30% or his health under 50%, until both are at 75%, on every ground
  and at every level ("How he stays alive").
- **He takes on as many at once** as his health, his stamina and the uses left in his kits last to the last kill ("How a
  hunt goes").
- **He leaves a fight** only when he would not live through it and his health still pays for the way home. With less he
  fights on ("How he stays alive").
- **His way home is the /lifestone command,** 15 seconds in which he can do nothing else. What he can beat of those
  after him he fights first ("How he stays alive").
- **He is kept.** A start never deletes him while he lives; only `climb.ps1 -Recreate` does ("What a start refuses").
- **His villa is 1422 at Mire Hill, beside Qwinnie's, and never another** (the owner, 2026-12-23; `villa_house` in his
  settings file). While somebody else owns it he waits and buys none ("The villa beside Qwinnie's").

## Staying alive

- **Survival sits above every activity** (2026-11-09; M6 D119; [automation-engine.md](automation-engine.md)). One
  layer decides go, wait or leave for fights, quests, walks and trips alike.
- **She stays and fights** (the owner, 2026-12-17). A walk and a hunt leave a fight by one rule. A fight that looks
  lost does not send her home while the damage that has landed leaves her health high; she fights until it is low. What
  she takes on is still judged beforehand: the group she pulls, and the creatures she stands for on a walk. A walk has
  no health line of its own: under her retreat line it asks the hunt's reasons to leave ("Retreat on real danger only"),
  so health under the line alone sends her nowhere.
- **Vitals** (M5 D88). In a fight mana may run down to its floor, and stamina is kept near full. At the floor she
  presses Stamina to Mana until it lands, then Revitalize Self, then fights on. She never waits for mana. Mana costs
  time, not stock, so fights are compared in all-in seconds a kill. Under the vitals policy (the climber) the policy
  alone decides each fill in a fight, Revitalize Self included: after it chooses the bolt she casts the bolt, and the
  refill goes only when the policy hands the step to the mana order (2026-12-07; session.md section 119).
- **Her mana dance in a fight is Revitalize Self, then Stamina to Mana Self** (the owner's restatement, 2026-12-08).
  She keeps her stamina up with Revitalize Self so her mana never runs dry: when her mana runs short and her stamina is
  too low for a press, she casts Revitalize Self, and the press follows. Under the vitals policy the policy casts the
  Revitalize itself, only when its whole roll fits the stamina she is missing (session.md section 119).
  Hunting, quest kills and fights on a walk use the same rules for stamina drains, transfers, refills and drinks.
  With Mana Conversion untrained she can still turn a surplus of stamina into mana. She makes a useful transfer
  before a drink and before a shot that would leave her unable to afford the transfer. A cheaper finishing shot
  counts at its own cost. When no recovery action pays under attack, she checks for a cheaper bolt before giving
  up the shot. A route can stop to rest only when it is safe.
- **Choices are made at cast time** from her live skills and vitals (which drain level, a bolt or a vulnerability
  first), never fixed when the character is built.
- Hunting, quest steps and travel use the same attack picker. Once a fight starts, she considers every
  active attacker in reach, including those outside the group that stopped her walk. She keeps a target
  she can still hit. When she needs another, she weighs the damage each attacker can do while she kills
  the others. Only eligible targets with a usable line contribute to an area spell. A ring aims at the
  healthiest of those within its reach.
- She compares bolts, other War spells, the matching vulnerability and Drain Health Other. A drain must
  fit the missing health even if a bolt in the air misses. She skips an optional attack drain when the
  bolt's lowest hit can finish the target, counting a vulnerability only if it lasts until impact.
  She counts travel time once when comparing
  a run of bolts with a vulnerability first. After a resist she checks the updated health and costs
  before retrying within the same attempt limit. Each retry of a projectile checks the line again.
- Once the cast animation finishes and her hands are ready, she can start a second bolt while the first
  travels. She waits if the target's health is unknown or the first bolt is expected to kill. Each shot
  still needs its own answer. She chooses a cheaper finishing bolt of the same element only if its lowest
  ordinary hit covers the estimated health left after shots in flight. She counts extra damage from a
  vulnerability only after its cast is confirmed and only while it will still be active when the bolt hits.
  Once she sees the projectile she updates both the arrival time and the expected damage from its speed.
- **The vulnerability matches the bolt** (2026-11-26; session.md section 56, "The opener"). Each element has its own
  vulnerability spell, and only the one of the bolt she will cast next is scored: Lightning Vulnerability before a
  lightning bolt, Acid before acid, and so on. A bolt whose element is not read gets none.
- **Low health in a fight.** Hunting and the travel guard use the same emergency and safe lines. They check
  for a usable health drink, then compare Heal Self with affordable drain levels on the fullest reachable
  creature with a clear line. Among creatures within one percentage point of each other, the nearer one wins.
  Each health drain needs at least a **95% chance to land** on that creature. She multiplies the chance
  of casting that spell level by the chance of beating its Magic Defense. If no drain qualifies when she
  needs health she uses an affordable self-heal. This also applies to quest fights and optional health
  drains between bolts. An emergency drain must pass the observed success check as well. The creature's
  health drain resistance affects the amount she gets back. Stamina transfers have their own rules.
  The choice accounts for time until the next hit, missing health, drain resistance, spell speed and observed
  success. A finishing bolt can take priority when it will stop the only attacker in time or no heal can save her.
- **She answers every attacker** (M5 D88), even a creature the ground marks as avoided. Travel decides when
  to run past or stop. Once stopped, she considers all active attackers.
- **A line before every projectile.** She checks the selected spell and target, including a ring's new
  aim. If she moves, waits to land or retries a cast, she checks again. A clear attacker takes priority
  over one behind a wall. If she needs a better line, she can try up to two positions and check again.
  A retreat keeps moving. A direct Life Magic spell can work where a projectile cannot.
- **The aggro-aware walk is for outdoors** (2026-11-23; session.md section 200.6). Indoors she runs to where she is
  going and fights only what attacks her: no pull and no reroute round a group asleep on the way. A hostile that
  blocks her only way and a quest's hunt, both below, are the two exceptions.
- **She fights a hostile that blocks her only way** (2026-11-25; session.md section 80, "A hostile in the lane"). When
  a living hostile creature stands where her walk cannot go round, indoors or out, she fights it even if it has not
  attacked her, then walks the same way again. Each creature is fought once a walk. A peaceful NPC in the way is never
  fought: she waits for it or steps aside.
- **A quest's dungeon is hunted when its file says so.** For a quest with a hold before the exit,
  fight and loot on the way to the pickups. Defend first. While short of XP or supplies, take clear
  shots on the same floor without pursuing an optional target through a wall. Finish the nearby pack,
  loot the nearest corpse first, then resume the pickup. Keep the pickup itself free of optional fights.
  In the Redoubt, take the Handbell and the Wedding Band before descending for the Mug and Goblet.
  At Worcer's last pickup, count all eight rewards with her active XP enchantment. The trinket raises
  the base 36,000 to 37,440. Level 10 opens the Town Network route to the island. If she is short,
  approach living enemies on the current floor first. Keep walking toward a blocked target until a clear
  shot opens or she is close enough to fight around the obstruction. When none are visible, search the next spawn
  room on the ground tour. A completed collection point is never itself a hunting destination.
  For ordinary sale loot, divide the missing pyreals by the burden she can still carry. Use that payout
  per unit of burden or the ground's `[Loot]` minimum, whichever is higher. Recalculate for each corpse.
  During collection, a cash shortfall permits up to three seconds to approach a corpse within
  the usual 15 m loot radius on the same floor. Stop looting once the supply budget is covered.
  **She hunts only while she lacks what the quest is for** (the owner, 2026-12-11). The quest checks her current XP
  before choosing another target, continuing a hunting tour or taking loot. When the hand-in reaches its level and
  her coin with the loot's payout pays the next rung's way in (`[QuestCash]`), she ends these detours, even halfway
  through a walk. Attackers still take priority. During a corpse approach she defers fresh optional targets until
  she finishes looting. She still collects every required quest item, then recalls with `/lifestone`. A recall the server
  answers "too busy" (her last action still runs) is asked again once a second for 10 s before she walks out.
  While the coin still falls short she may carry loot past her burden, up to 150% of her capacity (ACE halves her
  speed there); the load calls no recall and no trip.
- **Held back while winning is not stuck** (2026-11-24; `WalkStops`). A walk that gains nothing over her tries before she moves
  on (`tries_before_moving_on`, 3) stops of fights recalls her only when those fights kill nothing, or when it has also
  gained nothing over twice that many. Fights she
  wins may pull her back a few metres without ending the trip. A quest walk's stops, her own pulls among them, are
  judged the same way and not by their count.
- **An automatic hunt needs a way in.** The [live rating](rating.md#11-in-play) checks the hunt's entry and
  route before ranking it. This covers every eligible ground, including generated grounds and outdoor walks.
  If a hunt is refused, the trip out fails, or she cannot confirm arrival, she sets that destination aside
  and picks the highest-rated remaining option from home. If none qualify, she waits at home and checks again.
  Manual orders keep their own limits and quest requirements still apply.
- **A ground that fails her is set aside once for a buff cycle** (the owner, 2026-12-15; session.md section 213.4). Any
  failure to reach or hold a ground she chose herself, the ladder's choice or an errand's (a daily kill task's ground,
  the wand's hunt), sets it aside for one full buff cycle (45 minutes) at the first failure. There is no counter and no
  second try for her own choice. When an armed daily wins the ground choice again, she ends the fallback hunt at
  the next lull and checks the route with the existing counter. She can return at the same level, without a shopping
  trip. Other grounds are reconsidered at a departure from town. Every failure is treated the same: a retreat on the ground, a retreat on the trip out from
  home (she is home and alive, so no recovery is spent and the run goes on), a race lost on the way in, the walk giving
  up, the vitals guard's leave from the ground, and a death there; for a kill task's ground also a station of the way
  there or of the hunt there that ends in a failure of its own. A death's set-aside does not hold the trip for her
  body. An ordered ground, an order from the keyboard or the MCP to hunt somewhere, gives up at its first failure: the
  order ends, failed, by name (`failed:hunt:<ground>:<kind>`); an order has one try unless it passes `tries N` (the
  owner, 2026-12-15; 1 to 10, `/hunt <ground> kills 200 tries 3` or the item's `tries`): then each failure of its ground,
  of every kind above, counts one of its tries, she goes home alive and the order sends her back to the ground, which
  stays set aside for the ladder, and the Nth failure ends the order as the first does. The count is the order's own and
  is saved with it. The den run (`/den`) is an order of one attempt and no ground the ladder chooses (the den is `command`
  in her settings file and in no rung), so a death on it ends the order by name (`den-run:died:<stage>`) and sets no
  ground aside. When the ladder chose the ground,
  the log says once what the way out's check and the rating said of it and what happened (`ladder: calibration miss`).
  This replaces the earlier bounds: "A trip that turns back picks another ground" (2026-11-24, the first retreat out
  was tried once more), the second retreat from one ground in a cycle (2026-11-25), the trip out "tried once more"
  (2026-11-26) and the settings key `leave_after_retreats`.
- **No looting under fire** (2026-11-22). Corpses she put off wait until the fight is over.
- **The next fight's mana check** (2026-12-22, session.md section 211). Between fights she can spend
  her mana on recovery. If she needs a heal and can pay its cost, she heals first. A stamina refill
  for a conversion only needs to leave enough to try that conversion. She checks the mana left after
  recovery against the next fight's starting threshold before engaging.
- **The way out has no mana reserve** (2026-11-24; session.md section 112; `ManaWayOut`). No fight path refuses a bolt,
  a heal or a buff for the way out's mana, and none leaves a fight on a mana line: she spends her mana freely. This
  The one leave outside a fight (attacked, no heal payable, health under its line) is to drop its mana condition too (the
  owner, 2026-12-09, F-0088): her settings file's `leave_without_mana` is `off` until her run proves it.
  replaces the reserve of Lifestone Recall and one heal (M6 7 BE), the travel legs' Heal Self reserve (the audit's
  finding 8, 2026-11-19) and the rule that the last attacker's kill may spend below the reserve (2026-11-22). The way
  out is the recall itself, in one of two ways, chosen by her level alone (the owner, M6 D151 R4; Mana Conversion's
  training no longer enters the choice):
  - **At or under her settings file's `potions_max_level`**, a held Mana Potion is drunk when a way out is due and her
    mana is under the recall's cost: she drinks, checks that her mana rose, then casts. No count is reserved for it.
  - **With no potion held, or over that level**, she casts Lifestone Recall and casts it again after a fizzle or a
    refusal for mana until it lands (the pound rule), as many times as her mana pays a fizzle.
  - **The press, with no potion** (the owner, 2026-12-09; it supersedes the owner's earlier ruling that the mana
    order's dance may pay the recall, M6 D151 R4, which is gone). When she must leave by Lifestone Recall, her mana
    is under the recall's cost and she holds no Mana Potion (at or under `potions_max_level` with none left, or at
    any level over it), she leaves the fight and presses Lifestone Recall again and again, 3 to 4 tries a second,
    until a cast starts (she leaves) or she dies (the death handler takes over). No dance, no fighting on. ACE refuses
    a cast whose rolled cost is over her mana and takes nothing, and the cost is rolled again each try, so a try may
    land at any mana. `recall_dance` in her settings file keeps its name: `on` (the default, by the owner's ruling),
    `report` (the press is only logged, `would press Lifestone Recall again`, and she fights on as before) or `off`.
- **A missing supply never stops the climb** (2026-11-24). A supply she lacks calls a trip like any short line. When
  a buy fails she goes on without it. With too little mana to recall and no potion, she does what she can, and may
  die.
- **A lost focus is replaced** (2026-11-25; session.md, "The foci audit"). Her War and Life foci leave the pack
  only when something major has happened (a death's drop, a sale). The moment she finds one missing, at the start or
  in a fight, she goes home by Lifestone Recall (under fire, the urgent recall) and buys it back there; the trip's end
  checks that it is in the pack. If it cannot be replaced (no seller, too little coin after the trip's sale, or the
  trip failed), the replacement is set aside for one buff cycle and she plays on without that school's spells (she
  buys no components for it: "Components: Prismatic Tapers and scarabs only"); after the cycle she tries again.
- **A run never ends for doing badly** (2026-11-25; session.md section 213.4). Only the owner's stop, the time limit,
  the goal level, or the game being unable to go on (out of the world with every reconnect failed, a state the code
  has no way out of) ends it. Every other failure sets its objective aside for one buff cycle: a ground that fails her is set
  aside at its first failure and the ladder picks another (the rule above), whether or not the ground records its
  approach; a town trip that failed twice, or on a stop of its own, is given up for the cycle; buffs the bot and her
  own casts could not land are named and she goes on without them, at home or in a trip; a caster she cannot buy is
  named and she goes on with what she holds; a refused training at a level-up is tried again after the cycle. The
  death count is no stop: she goes for her body, and only two failed tries stop the run (`body-lost`; `BodyRecovery`, always on: no setting turns it off). `AutopilotStopCatalogTests` lists every failure stop with
  its reason and fails on a new one.
- **Survival is rated strict** (2026-11-30; M6 D146; docs/rating.md section 4). When she chooses a fight ahead
  (a ground, a group on her way, a creature to run past) its survival is judged from the worst burst between two
  heals. A case the rating still gets wrong is closed by reading more of the creature and of her, never by
  loosening the burst. This is about choosing: once she is in a fight, "Retreat on real danger only" decides the
  leave.
- **Retreat on real danger only** (2026-11-22; session.md section 201). She leaves a fight when the next hit can kill
  her, no heal is payable, the emergency drain is set aside, or the race reads lost. A loss of health the race read
  says she holds is no reason to leave.
- **The way in counts only the creatures that turned on her** (2026-11-26; m6-derived-rules.md, "The line from the
  attackers present"). A sleeping creature of an attacker's name is not priced, and a caster's spell margin is its
  plain top hit; its critical's chance is in its average. A trip out that retreats sets that ground aside at once
  (session.md section 213.4).
- **The race counts kills about to land** (2026-11-24; session.md section 140). An attacker is counted dead when her
  bolts in flight and the casts she can finish before her health reaches the safety line cover its health left. The
  race is then judged on the survivors' incoming. The hard safety lines do not move.
- **The health floor counts her armour** (2026-11-22; session.md section 201). Her base health must take two of the
  hardest hits of her ground as they land through the armour she wears, with no buff counted. The floor is lowered
  this way; the cap is not raised. Strength keeps its 10% cap.
- **Slots kept free** (the owner, 2026-12-09; her settings file's `pack_slots_kept_free`, 0 to 10, default 3): plain sell loot never takes the last slots of the main pack, so coin, a scroll she can learn, a great cantrip, a quest's wanted item, a wear upgrade and the kit's mana stones always find one; sell loot may still trade with lower sell loot. A find that had to be taken may use the reserve; the next corpse's plan then drops the sell loot of the lowest value until the reserve is whole (a wearable held only for the next outfit search counts as sell loot here), and a pick-up the server refuses for room drops one piece the same way and tries once more (docs/session.md section 145.5).
- **Portal gems live in the components pack** (the owner, 2026-12-13; docs/session.md, the packs section). A portal gem she keeps (the Aphus Lassel gem of each tusk quest, which stacks to 25, and the Facility Hub's) is put in the components pack, not the main pack, and so is Blackmoor's Favor, the eternal buff gem she keeps and uses at home. Where she holds part stacks of one gem she merges them first, so five single gems take one slot, then moves the stack in at the same moments the packs are sorted (the start, after a death, each town visit). With no free slot in the components pack the gem stays where it is, named in the log.
- **The fights answer alike.** She picks the highest Harm Other level her skill and components allow.
  A creature left behind for range becomes eligible again after a fresh attack within reach. When
  several share a name, she uses their motion to identify the attackers. If none can be identified,
  all matching creatures in reach become eligible again.
- **Rebuffing** is done in the lull after a kill. Under fire she recasts only a line that has lapsed or is about to.
  On the ground she stays in the magic stance.
- **She resumes from nearly any state.** At every start she checks her lifestone bind, her portal tie, her components
  and kit, a corpse of her own, her vitae and her buffs, and fixes each.
- **Before a long run, an edge-case pass**, proved offline by tests first: coin stacks, leftovers no vendor buys, a
  death with a full pack, vitae, a stop while dead or busy, a failed trip, a reconnect.

## Buffs and spells

- **Scrolls she carries** (2026-12-11; session.md section 70). A scroll of a spell a scrivener sells that her book
  lacks is carried unread, never sold and never banked, whether ACE would let her read it now or not. ACE's rule is
  `CanReadScroll` with `magicSkillCheckMargin` (Player_Skills.cs): a spell of power 50 to 299 is read only with the
  school trained and its current skill at or over power less 50; power under 50 or from 300 (levels I, VII, VIII) is
  read by anyone. The power is the spell table's. After every skill raise (the experience spend, a level-up) she reads
  each carried scroll the rule now allows, and the book holding the spell is the check after. Each read is logged, and
  each scroll still unreadable is logged with her skill and the threshold.
  **Only a trained school (2026-12-12, the owner):** she does not pick up or buy scrolls in schools she has not
  trained yet. A school is trained by `FociPlan.Trained`. A scroll of an untrained school is left on the corpse (logged
  with the school and why) and is bought by no path (the learn plan, the gates' scrolls, the every-spell step, scroll
  kits); one already in her packs is sold as loot and never banked. A gate that wants such a spell waits for the
  school's training. Scrolls of a trained school keep the rule above.
  **Only spells she casts (2026-12-17, the owner; on, with no switch):** below level VII she does not pick up, keep or
  read a scroll of a spell she never casts: one that only weakens a target or its items (no Beneficial flag in the spell
  table, an enchantment) and is none of the debuff lines her fight scores (`EverySpellPlan.CastDebuffLines`), or a buff or
  heal aimed at another character (beneficial, not self-targeted, Creature Enchantment or Life Magic). The flag alone is
  not the test: the armour Banes and Impenetrability are not self-targeted either, but she casts them on her own gear.
  Every scroll of level VII (power 300 and up) is kept and read whatever it does, because no vendor sells one. The
  check is `ScrollKeepRule.OutsideKit`, asked by the keep rule, the carry rule and the between-fights read; the loot rules judge such
  a scroll by its price, and one held for its price is sold, not read. The every-spell step asks the same test for what she
  buys (2026-12-18, the owner; on, with no switch): a buff or heal aimed at another character is `NotCast` there too, so
  the scriveners' Other lines of Creature Enchantment and Life Magic are no longer bought. The weapon auras on another
  character (Aura of ... Other, Item Enchantment) are not told from her own gear's banes by the flags, so they are still
  bought.
- **She buffs everything herself** (2026-11-06): every base attribute and every school. The order is Focus, Willpower
  and Creature Enchantment Mastery at level II, the same three at III, then the rest. Each level is chosen from her
  buffed skill, read again after each step.
- **Cast chance.** A buff may be cast at a 75% chance. The 95% line is for combat only (amends M6 D4 and D41). It
  holds in every fight: a fight-back on the walk or at a quest step casts the bolt level her ground fight casts, at the
  same chance (2026-12-07; session.md section 85).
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
  2026-11-24: it was "she never sits or lies down to recharge" at every level.) The fight's and the keeper's stamina moves follow these rules and the Vitals rules, by one owner, `VitalsPolicy.StaminaStep`: Revitalize Self before a rest; no rest from level 36 or with Mana Conversion trained; lying down under it, in a fight too; a hit ends a rest, which resumes at the lull; under the vitals policy no drain re-pick. There is no setting for it (session.md section 108).
- **No top-off above 75%** (2026-11-26; session.md section 123, "The start line"). On a walk she stops to recharge her
  mana only when it is under 75% of her maximum; then she fills it as before. A heal still stops the walk. Supersedes the
  top-off of 2026-11-15 at every lull.
- **Her own buffs, not the bot's** (2026-11-17). In a long hunt she renews lapsing lines herself between kills. A
  quest hunt never leaves for a trip to the buff bot. The bot helps; she does not depend on it.
- **Once she casts every spell the bot does, she stops visiting it** (2026-11-23; session.md section 201). When her
  book holds each of the bot's lines at its level or higher, her own skill lands it and she holds or can buy its
  components, she plans no stop at the bot (no trip for its buffs, no fee stop) and buffs herself wherever she is.
  The Platinum Scarabs she holds stay; only the fee's buying stops. While any line falls short, the bot's stop stays.
- **The cut-over at 75%** (2026-11-27): see "The cut-over from the buff bot", below.
- **The buff bot's portals** (the owner, 2026-12-10; session.md sections 171 and 172). Koji keeps two portals, set in
  his settings file (`portal_left`, `portal_right`, each a portal weenie and a name players use; none by default). His
  kit ties each one: the server mod gives him the Primary (left) or Secondary (right) tie in place, with no teleport
  and no cast, and the tie is read back. A tie is given again only when the setting's portal changes.
  A tell `portal left`, `portal right` or `portal <name>` opens one: he faces the lifestone, turns a quarter turn to
  that side, casts the summon, sees the gateway appear, faces the lifestone again and answers with the portal's name
  and how long it stands. He refuses by name: no portal there, not tied, low mana, or its gateway still standing. One
  portal at a time, in the order asked, after the round in hand. He answers any player; Dora may use his portals, but
  never his bank (the owner, 2026-12-10).
- **The buff bot shops for itself** (the owner, 2026-12-17; session.md section 176). Koji's kit holds 50 Trade Notes of 250,000 beside his purse.
  Under 250 Prismatic Tapers, once no customer has said or given him anything for 35 s, he walks to Archmage Cindrue, buys back up to 1,000 and
  walks back to his post. He never asks the climber for tapers, and she hands him none.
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
- **Koji adds Lockpick, Salvaging and Loyalty for Qwinnie.** His hunting rounds for her end with
  Oswald's Boon (+40 Lockpick), Arcanum Enlightenment VII (+40 Salvaging) and Odif's Boon (+40 Loyalty)
  for the usual fee. These spells leave the threshold for switching to self-buffs unchanged.
  When she buffs herself she uses the highest reliable Arcanum Salvaging Self and Fealty Self she knows.
  An active stronger spell still counts. When they cast together, she leaves Koji's lines to him.
- **Sword fighters** can tell Koji `sword` or `melee`. For an automated visit use
  `--autopilot-buff-bot-word=sword` and read `BuffBotWire.Sword` for the expected spells.
  This round uses Heavy Weapons, the existing melee fighter's skill. It adds Healing, Shield,
  Dual Wield, Dirty Fighting, Recklessness and Sneak Attack. It retains all six attributes, all
  seven protections, Armor, the three defenses, health and stamina recovery, Run, Jump and Arcane Lore.
  Koji also casts the level VII Blood Drinker, Heart Seeker, Swift Killer and Defender auras on the
  fighter. The sword stays in the fighter's hands. Armor enchantments remain the fighter's job.
  Koji gives Wren the Blurry this round for free. Other fighters pay the usual price.
  The default hunting word remains `all`.
- **Koji's spellbook** includes ACE's player spells and those taught by world scrolls. His kit
  supplies components only for his configured rounds, his own buffs and portal work. On an existing
  Koji, `--scenario=bot-spells --account=buffbot` teaches missing spells while his desk is offline
  and leaves his bank, skills, equipment and portal ties alone.
- **Paying Koji** (2026-12-21). When he reports zero credits, Koji waits eight seconds before starting
  another buff on himself. He can serve a customer immediately. If the server says either player is busy,
  she waits two seconds before trying again, up to four attempts in total. A response from Koji, a
  receipt or a change to the scarab stack stops the retry. She never repeats a visit to resend an
  unconfirmed payment. The count of scarabs given records confirmed transfers.
- **She backs off after paying the bot** (2026-11-23; session.md section 201). Handing him the fee's Platinum Scarab
  brings her up to him. She then steps back to stand 4 to 5 m from him before his round, not 1 m away.
- **Qwinnie buys planned spells only** (owner, 2026-12-21). Her sprint uses `every_spell = off`. She still
  buys gate scrolls and can combine planned purchases on a trip to a scrivener. The war mage skips purchases
  of Imperil Other and plain Vulnerability Other because they help physical attacks. Her element's vulnerability
  and Magic Yield Other remain in the plan. If she knows a higher rank of the same spell and can cast it
  now at the plan's required success chance, she skips the lower scroll. A stronger spell she cannot yet
  cast reliably still leaves room for a usable lower rank.
- **With `every_spell = on`** (session.md section 194), she buys
  every castable spell of her trained schools, as her coin allows above a reserve, ordered by use. She does not buy
  the lines that only weaken a target or its armour, nor the buffs and heals aimed at another character (2026-12-18).
  Upgrades ride on trips she
  makes anyway. Only a spell a gate needs calls a trip of its own.
- **A school ordered by name is bought whole, or not at all** (2026-12-17, the owner; `/learn school <school>`, the
  instruction `learn` with `school`). The order buys every unknown spell of one trained school, every level (what
  her home scriveners sell on the home walk, levels V and VI in the towns the Town Network takes her to, one town a
  trip; the owner ruled on 2026-12-18 that the levels sold off home are part of the order), and the order is refused when her purse (coin and the faces
  of her trade notes) does not pay for all of it, the towns' scrolls included: she never buys part of a school she was told to buy whole. The rule above, which leaves out
  the lines that only weaken, is the automatic rule's; the order asks for every spell. The coin the trip keeps for
  her supplies, the buff bot's fee and the villa does not refuse it: a price that dips into it is a warning.
- **Her portal tie and its recall** (2026-12-10; session.md sections 68 and 76; on by default). She learns Primary
  Portal Tie and Primary Portal Recall once her Item Enchantment casts them, and uses them at once: on the way in to a
  ground whose entry portal she can tie to, she ties there, and on the way back from town she recalls to it instead of
  walking, while the server's answer says the tie stands. The secondary tie is not bought.
  For Blue Aetheria, buy Portal Recall (2645) for a return to the Upper Level after a retreat.
  Use it only after a confirmed Upper Level entry followed by a single trip home in this session.
  After a confirmed return, allow one more direct return only if a new directional field was credited.
  Leave both ties alone. A further crossing or reconnect invalidates the shortcut.
- **A gate's spells at the first town stop she can pay** (2026-12-06; session.md section 194, `--autopilot-gate-scrolls-first`,
  on by default). The spells the next ground's gate needs are bought at the first visit to town whose purse pays them, ahead
  of her other optional buys: the hourly trip and the minimum time in the field do not make them wait, and she buys them
  before leaving town rather than on a later trip. When a visit opens the gate, she decides her next ground in town, after
  her buffs are cast, and goes straight there with its supplies bought, not back to the old ground. A trip to another
  town's scrivener is made only when a spell there is due and paid for.
- **Her level's spells on any ground she hunts** (2026-12-07; session.md section 68). On a ground no rung names (an
  alternate, a trial's or a job's ground) her spell plan is the plan of the rung of her level, so a trip from there buys
  what her next ground needs.
- **A level she holds serves the line** (2026-12-07; session.md section 68). A higher level of a line that she already
  holds, and casts at the plan's chance, stands in for the level the plan would buy: no trip and no scroll for the lower
  one. This holds for the dance's best level, a buff's level IV when she holds its V or VI, and the owner's first
  scrolls (a held Armor Self VI stands in for Armor Self IV). A level she cannot cast at the chance never stands in, so
  the plan's own level is still bought. For buffs, the planner also checks the full spell line at her current skill.
  This covers spells learned from loot and spells she can renew while buffed. When she loses the buffs, the
  planner can ask for a lower level if she needs it to start again. At home she checks whether she can take
  over her buffs before requesting another round from Koji. The level-66 Armory log on 2026-12-22 at
  00:41:47 UTC showed the old plan recalling for Focus Self II with VI and VII in the book.
  Each level of a drain or a heal is a tool of its own and is bought for itself.
- **Combat scrolls before the villa** (2026-11-26; `EverySpellPlan.IsCombatLine`). A spell she casts in combat (a
  damage line, or a debuff her fight casts) has no limit but what she can pay: its scroll is paid from her coin and
  trade notes above her supply money, and the villa's savings do not hold it back. Every other scroll still waits for
  coin above the whole reserve.
- **Debuffs by their score** (2026-11-26; session.md section 56, "The opener"). No ground forbids a debuff. On every
  creature the fight scores each debuff she knows, at the highest level she holds up to the fight's cap, against her
  bolt, and casts it when it kills faster. A creature's file may still name one to cast first. Supersedes the earlier
  hand-set rule that a Tusker Guard gets bolts only.
- **A target her bolts cannot hurt** (2026-11-16), such as one hovering out of a projectile's reach, is fought with
  Life Magic's direct damage (Harm Other, the drains), which has no projectile.
  Two unanswered bolts from the same position also trigger a fallback. A flying bolt can miss a moving
  target on a clear line. If the target closes appreciably or she moves, she checks the line again from
  the new position. Shots stopped by the world still follow the obstruction rules.
- **A Mastery before a roll** (2026-11-23; session.md section 213). Before a recipe's roll she casts the strongest
  Mastery Self of the roll's skill that she knows, and her chance is weighed with it counted.
- **Alchemy** (M6 D136; confirmed 2026-11-22). Her level-up credits bank. She trains Alchemy from them only when a job
  she takes needs it (the Atlan wand is the first). It is never trained at creation and never granted.
- **Qwinnie's M7 skill change** uses `downgrade-alchemy = 79` in `[Quests]` and
  `melee_defense_from_level = 80` in `[Settings]`. At 79 she banks XP, including the Alchemy refund.
  Once the Atlan wand is recorded complete and Alchemy is trained, the next eligible errand takes her
  through Eastham and Midhill Cottages to the Temple of Forgetfulness. The usual quest and gear checks
  still apply. Completing a one-time recipe removes it from the credit order.
  At 80 she resumes spending. The credit plan trains Melee Defense when she has its ten credits.
  Melee Defense joins the enchantment budget as soon as training succeeds. If the trip finishes at 80 or later, she checks her
  credits again that level. A completed downgrade stays completed across logins.
- **Temple retries.** Once she is ready to make a skill change, the character's quest file reserves
  the Guardian's herbs across attempts and logins. Her DROP rules apply again after the confirmed refund.
  If a hostile creature blocks a jump or drop, she fights it using the quest walk's usual limits,
  then checks the route and landing again. A failed attempt never counts as a skill refund.
- **Lockpick** stays quest-only by default. Qwinnie's queued profile sets `lockpick_from_level = 110` in
  `[Settings]`. Starting at level 110 she checks for the six training credits at each level-up spend.
  The queue spends no XP, never lowers another skill and never starts Lady Aerfalle. Setting the level to `none`
  cancels pending training. An ordered quest still checks its own skill requirement before spending XP.
- **Downgrading a skill** (2026-11-27; session.md section 80, "Downgrading a skill"). She lowers a skill one step
  (specialized to trained, or trained to untrained) when ordered by name (`downgrade-<skill>`), at the Temple of
  Forgetfulness. The Lockpick order never does it for her: short of credits it only refuses. A downgrade is refused,
  with nothing spent, when the skill is untrained, when the game keeps it trained, when an augmentation holds it
  specialized, when a quest she may still run needs it, when she wields something that needs it, and when the
  warden has no gem for her that week. After a downgrade her climb goes on as before (2026-11-27): her credit order
  may train the skill again when credits allow, and her experience spend may buy back ranks in any skill still
  trained. Only a role's credit plan specializes a skill later: a mage's names none, the swordsman's names Shield
  (session.md section 80, "Specializing a skill").
- **Lady Aerfalle on demand** (2026-11-27; session.md section 218). She runs the Lady Aerfalle quest only when ordered
  (an order, the menu, a start quest), never on her own climb. The easy version is the one written; the hard and uber
  versions come later as their own orders. Its Lockpick follows the Lockpick rule above, and a downgrade afterwards is
  a separate order. She sells spare picks during the climb. During the quest she tops up to three full
  Excellent Lockpicks at Geldeb Finol in Crater Lake Village and keeps that grade until the run ends.
  The order prices the ranks needed for **319 current Lockpick** with the buffs she has. Each pick adds
  10 for the roll. Six locks need up to 104 of the 105 uses at a 99% target per lock. If her skill drops
  below 319, she stops before spending another use on a locked door.
- **The Atlan wand from 60** (2026-11-25, amended 2026-11-26; session.md section 131). The wand's job runs from level
  60, when her sixth skill credit since level 40 pays Alchemy's 6. Her
  level-up spend reaches the wand's wield requirement by then. The requirement is the job file's (`ladder.wield`, the
  wand's own base War Magic); the spend gets there along a path over the levels before, not all at once, so her heals
  and Mana Conversion keep the rest.
- **The Atlan wand waits for its wield** (2026-11-26; session.md section 131). The wand's job does not start until her
  base War Magic is at what the made wand asks to be wielded (the job file's `ladder.wield`). She never makes a wand
  she cannot hold. A run that must finish the wand keeps buying toward it while it waits.
- **One shopping walk a trip, for the ground she goes to** (2026-12-07; session.md section 149). When a town trip finds
  she is moving on to another ground hunted from the same town, it shops once, for that ground: it sells by that
  ground's keep and buys its supplies and its spells. It makes no stop for the ground she leaves. A trip sells once: a
  later stop of the same trip (a ground her new spells opened) buys and sells nothing,
  so she never walks back to a shop to sell again. The next rung's stock walks to no vendor: the one visit bought for every
  ground she can reach, the gate and errand grounds included (2026-12-11).
- **A hunt's stock** (2026-11-26; session.md section 131, "The hunt's stock"). Before a ladder errand hunts for an
  item that drops by chance (the Atlan wand's 16 Pyreal Motes is the first), she brings enough Prismatic Tapers to
  nearly guarantee the whole count in one hunt: a chance of 0.99. The trip before the errand buys the tapers to their
  trip line plus what that hunt burns, in place of the 75 minutes of her use. At home and short of it, a trip buys
  first. Her load line and her purse's own rules cap the buy; a capped buy is named in the log with the chance it
  leaves her.

## Gear and supplies

The mechanics are in [pack-rules.md](pack-rules.md).

**Rare finds** (the owner, 2026-12-14; `RareItems`: an item with the rare underlay ACE puts on every rare). She always
picks one up: no value floor, load line or other loot rule leaves it. She never sells, drops, banks or stores it. It is
held in the first slots of her last side pack, and anything else moved into that pack goes in behind the rares. The
autopilot window names a new find at the right of its title line until it is clicked. A rare that is gear may still be
put on by her gear picks. Rares are never removed, so they fill that pack's 24 slots over time.

**Wren the Blurry.** A fresh Qwinnie climb starts Wren on her own headless account. Both characters begin at level 1. Qwinnie waits for the server to identify Wren as her direct patron and monarch before starting the Academy. A paired resume verifies the same relationship and keeps both characters. Qwinnie saves [armor with tinkering cantrips](wren.md#tinkering-armor) from the first useful drop, giving her own gear review first choice. See [Wren’s setup and checks](wren.md).

**Salvage** (2026-12-14; `salvage = on` in her settings file; [session.md](session.md) section 223). She salvages from the level `salvage_from_level` names; under it nothing is picked up for salvage and nothing is salvaged. The sprint's file has `salvage = on` from level 40 (the owner, 2026-12-16). Her Ust is never sold or dropped, whether salvage is on or off. Her `[Salvage]`
section sets the minimum input workmanship and target full bags. [Wren’s salvage reserve](wren.md#salvage-reserve)
sets Qwinnie’s targets for eight materials. Used bags reopen the corresponding collection goal.
A pickup makes the next safe pack check due immediately. Healing, loot settlement, failure backoff and gear review still apply.
Open salvage inputs are excluded from room swaps even during outfit review. Automated drops recheck the reservation.
With field outfit checks and the gear keep enabled, she salvages eligible gear as soon as the completed review
rules it out for her current and upcoming hunts, higher Arcane Lore, planned jobs and spares. Changing clothes
waits for quiet. Salvaging can proceed in combat after the usual health and loot checks. A failed, incomplete
or stale review releases nothing. Town keeps, pins, orders and quest items remain protected.
Run python tools/salvage-accounting.py LOG [MORE_LOGS] in time order for one climb. The ledger covers items visible
to corpse planning and qualifying pack inputs. A late pickup corrects a miss. Only a matching bag gain after a press
credits consumed inputs. Unconfirmed removals need review. She stops collecting when the full bags in her packs and storage reach the target. With an Ust in her pack she picks up
an open material's item at or over its line, whatever the value floors say. She salvages only what the sale would sell:
a pinned piece, an order's keep, a rare, a quest item and gear the keep or an outfit holds are never salvaged. On a paired Qwinnie climb, only Wren the Blurry receives full bags. Qwinnie holds overflow and counts each full bag once across both packs. Other runs send full bags to the buff bot or villa. Full bags are never sold. A
part bag stays with her to be filled. She buys an Ust in town when she has none. In the field she salvages in a fight as
well as between kills, so long as her health is over her heal line: a press is one window open, one press and one check
(1.08 s in Dora's log of 2026-12-15 at 15:24:55 UTC) and ACE asks for no quiet (the owner, 2026-12-15). `salvage = off` is the code's default, and `report` only logs what she
would salvage.

The first five rules are the gear redesign of 2026-12-06. Each is behind its own option, off by default, and applies
with that option on until Dora's proof flips the default. Each option needs the one before it. A rule marked "with
`--option` on, superseded by" another still stands while that option is off.

- **One score for an outfit** ([rating.md](rating.md#equipment-points), `--outfit-score`). Among outfits she
  survives in, active cantrips carry the most weight. A duplicated line counts once at its strongest tier. Armour
  level, resistances, lower workmanship for tinkering and hunting rate also matter. Ordinary built-in buffs earn
  little because she casts her own. The survival floor is at most one fight in a hundred lost.
- **From corpse to vendor.** Hunts and quest kills appraise wearables and compare the result of wearing each one.
  A clear upgrade can use reserved space ahead of sale loot, even when the swap waits for a complete outfit in town.
  While she carries it, the review protects it until the gear keep decides. Once a slot is filled with a better copy
  that covers the old piece's lines, the vendor can take the old one after it comes off. Both places must be filled
  for rings and bracelets. Another planned outfit, a utility job, a pin, an order or a quest can still keep it.
- **Whole outfits, the robe one candidate** (2026-12-06; [rating.md](rating.md) section 13; `--outfit-search`). At
  each town visit she plans whole outfits, armour, jewellery and wards together, over everything she owns wherever it
  is: worn, her packs, the buff bot's bank and the villa. The robe is one piece among the rest, with no rule of its
  own. She plans an outfit for the ground she sets off for, one for each of her next two grounds, and one for the
  Arcane Lore she reaches within 10 levels (`OutfitSearch.ReachLevels`). She wears the outfit for her ground now when
  it beats what she wears by more than the swap margin.
- **Outdoors, her best all-around outfit** (2026-12-07; [rating.md](rating.md) section 15; `--outfit-outdoor`, on in
  the sprint; the owner counts run m6r7b as its proof, 2026-12-08, M6 C-2). An outdoor ground has no map to fit an outfit to, so she wears the outfit that does best across
  the dungeon grounds on the current rung and the next two rungs. She must survive on every ground. Protection
  earns points across their damage types. The hunting rate contribution uses the geometric mean of the rates.
- **An empty slot takes any improvement.** Filling a gap needs a positive gain, even one below the swap margin.
  A pinned piece stays on and a previously armoured body part retains armour.
- **She keeps what a planned outfit or job uses** (2026-12-06; [rating.md](rating.md) section 14; `--gear-keep`). A
  piece is kept when one of her planned outfits wears it, or when it is the one utility piece for a line a planned job
  names (the Atlan wand's Alchemy). Pins, an order's keep and quest materials are kept as before. The rest is sold.
  The option's own default is report, and the sprint runs it acting: the owner counts run m6r7b as its proof
  (2026-12-08, M6 C-2). The one score and the whole-outfit search act (on by default since Dora's proof, 2026-12-07). Superseded by "Her
  gear store is trimmed by score".
  Wards count: one for each damage type her planned grounds' casters throw. A ward is kept when the outfit planned for
  such a ground wears it.
- **Her gear store is trimmed by score** (2026-12-07; [rating.md](rating.md) section 14, "The fill target" and "The
  balance"; `--gear-keep`). At each stop at the buff bot, she lets go the lowest-scored pieces she keeps there until
  his bank is 80% full or less (`GearKeep.BankFillTarget`), as his slots read at the stop. A piece an outfit she plans
  wears, for now, her next grounds or the lore she reaches, is never let go for this. The pieces she keeps are spread
  over the body's slots and the kinds of piece, so the bank never fills with one slot: a second spare of one slot goes
  before a first spare of another. Every piece let go is written to the stop's discard list, which the owner reads
  after the run, not before. The 80% line is a ceiling, never a goal ("One gear store", below). The keep is on by
  default (2026-12-14).
- **She leaves town light** (2026-12-09; [rating.md](rating.md) section 14; `--gear-keep`; session.md section 175). Every
  piece she carries and does not wear now goes to the buff bot at the town stop: the pieces the keep holds, and the great
  pieces no outfit she plans wears that the keep does not hold, unless the piece is pinned, kept by an order or in the
  armour set she is putting on. Leaving town near full burden is not necessary. The bank's own fill target (80% of its
  slots) and the bot's free slots bound it; a full bot keeps today's behaviour, and the stop says how many wait. A piece
  that can never light for her stays the sale's. Spare casters are not new here: a great caster she does not wield is
  banked when she keeps two others; a plain caster is loot. Pieces come back by the existing give-back when a set or an
  outfit names them. At every town visit the outfit search makes the keep before the first sale (the owner, 2026-12-10:
  no piece waits a visit to be weighed, and the coin it brings is in the purse before the buys; [rating.md](rating.md),
  "The sale"), so the one sale sells what the keep does not hold and the bank at the bot's stop takes the great pieces
  it holds; no sale follows the bank. What she carries out of town is what she wears, the kit, what an order or pin
  keeps, and any great piece the bank had no room for. Superseded in part by "One gear store" (2026-12-14): the great
  pieces no outfit wears are banked only as spares, and the others are sold.
- **One gear store: one rank, one cut, one sale** (the owner, 2026-12-14; [rating.md](rating.md) section 14;
  `--gear-keep`, `--gear-spares`). Her armour, clothing and jewellery are judged by one rule wherever they are: worn,
  her packs, the buff bot's bank and the villa's chests. Storage must never fill.
  - **She keeps the best spares, and 80% is a ceiling, not a goal.** A spare is the best stand-in for one piece of an
    outfit she plans. Free space alone gives her no reason to keep a piece.
  - **The cut is what a great piece is for her level.** A stand-in is kept only when it recovers a set share of what
    the planned piece gives her; the bar rises with what she wears. The share is 50% as a proposal, which the owner
    sets from a report run's list.
  - **Two backups for each slot,** four for rings and for bracelets; the others are sold. His bank is not to fill with
    one kind of piece. Among backups she prefers the smaller piece (more pieces worn carry more spells), then the
    lower workmanship (easier to tinker).
  - **Fantastic pieces.** Up to ten more pieces are kept beside the backups: the ones her fight score rates as good
    as what she plans to wear, ranked by the gain they add to her outfit.
  - **Too far off is let go.** A piece whose magic needs more Arcane Lore than she reaches in 30 levels is sold,
    unless at that lore she would wear it over what she wears now.
  - **She takes back before she sells.** Once the armour math has answered she stops at the buff bot for the bank
    alone, so what the keep lets go is sold on that visit and what the outfit wears is put on in it. His buffs stay
    the visit's last step. She takes back for the sale only while her packs keep 5 slots free and she stays at 150% of
    her burden capacity or under; the rest wait for a later visit. A piece she puts on needs only a slot.
  - **The weakest go first.** Over the ceiling, in his bank or in the chests, the spares go, the lowest first. A piece
    an outfit or a job uses is never let go for room.
  - **A side pack shields nothing the keep lets go.** The sale reads every pack.
  - **Before a keep exists nothing is banked or stored.** Gear rides with her until a town visit's keep judges it.
  The keep is on by default, and the spare rule's bar and horizon are in report until a run proves them. The gear
  rules of before the keep are gone from the bank; the sale's still answer for a session with no outfit search (the
  fighters, the gate characters).
- **One visit, planned for where she goes** (the owner, 2026-12-11; session.md section 149, `m6-trip-destination`). A
  town visit plans its sale, its buys and its learning for the ground she hunts after it, and makes them in one walk.
  When the next rung's gate is held only by its lines' scrolls (to learn) and their casts, and her coin with the payout
  of what she carries pays every one of those scrolls, the visit is planned for that rung's ground: the gate's scrolls,
  that ground's stock and its rung's spells are bought together. No second trip follows for the new ground.
- **The buffs are the last step before the hunt** (the owner, 2026-12-11). The bot's stop, where she casts her own
  buffs during its round, is the last thing a town visit does before she sets off; no shopping follows it.
- **The town visit's order, each store once** (the owner, 2026-12-11; session.md section 149, the town visit's order).
  Every path that brings her to town to buy or sell goes through the one town visit, in this order. The fresh start's
  journey (the academy, the first shopping) is the one exception, and other ways into town are not forced through it. A
  trip cut short and resumed is not a new visit: it resumes where it stopped.
  1. Rebind at the lifestone when her bind is wrong.
  2. Quest, kill-task and daily turn-ins at home, which pay experience.
  3. Spend her experience.
  4. Compare outfits using a snapshot taken after spending experience. Keep her active buffs, including the bot's,
     and calculate the stats she could reach with her own spells. The comparison costs no casts. Before changing
     gear, check the chosen pieces against the stats she will have when the old gear comes off. Cast only what
     she needs to equip those pieces or activate their spells.
  5. Sell the scarab peas she carries, for cash, at the first vendor that buys them.
  6. Buy everything for her next outing, for the union of the grounds she can reach before her next visit: spells and
     scrolls, components, the gear floor, mana stones and Mana Potions. No health drink and no tincture of any kind. If
     the purse cannot cover it even after the peas, she buys what it covers and the rest at the vendors of step 8, named
     in the log.
  7. Wait for the armour math (its 30 s bound counts from this wait), take her pieces back from Koji, put the new
     outfit on, and sell at the magic vendor she stands at what it buys of the outfit's sell list. The outfit goes on
     before the sale so that what she takes off for it is sold in the same sale (the owner, 2026-12-14).
  8. Walk to the other vendors and sell the rest. Attuned pieces go back to their NPC on this walk.
  9. Wear what the stops bought, then recharge worn items from her mana stones. Wearing comes before the buffs.
  10. Buy trade notes. Every sale ends with this step, a town stop's sale too: coin over the float never rides out as
      stacks (the owner, 2026-12-14). Use the note seller's counter if it is still open. If opening it gets a busy
      answer, retry once at that counter. Keep the coin for booked purchases. If the visit still ends with ten or more
      loose coin stacks, log the count and the trade-note decision.
  11. Koji's buffs (what the visit kept is banked in that stop), then her own pass, then out. The buffs are the last
      step. The bank touch of "One gear store" comes at step 7, once the armour math has answered and before the sale.

  **Each store once.** The route is planned once and logged: the stops that need no armour answer come first, the stops
  where she may sell gear after them, the note seller last, so a vendor who buys gear and sells notes is one stop after
  the other sales, doing both. If the armour math is not ready at the first stop that needs it, she waits there. A stop
  skipped is logged by name and never walked to twice; a check after names any vendor walked to more than once.
  **Gate scrolls.** She buys every scroll a reachable gate needs and does not know, readable now or not. A scroll she
  cannot read yet she carries; the sale never sells it and Koji's bank never takes it; after every skill raise she reads
  any carried scroll now readable, and logs each read and each one still unreadable with the skill and the threshold.
  The old gate-scroll trip remains only behind `TODO(gate-scroll-missed)`: it logs what was missing and why the visit did
  not buy it, then runs.
  **A purse that cannot pay the buys** (the owner, 2026-12-11). Her loot is two kinds. The first is what the armour math
  never weighs: trade goods and gems, weapons and any item that is not armour, clothing or jewellery (the predicate the
  outfit search's pool uses, `ArmourStore.IsWeighed`). The second is armour, clothing and jewellery, which the outfit
  search weighs. When the purse on arrival cannot pay the planned buys (stock lines and scrolls), the route's first stops
  are the vendors that buy the first kind: she sells it there and buys with that coin. If she is still short, she waits
  for the armour math at the first stop that needs it, sells what it rejects of the second kind, and buys the rest. No
  piece of the second kind is sold before the outfit's answer. The buys are not frozen at arrival: what the purse's budget
  did not pay, stock lines and scrolls alike, is a rest buy (`TODO(town-visit-rest-buys)`) made at its vendor's stop of
  the same walk, after the sale that funds it, in part when that is all the coin pays, never by a second walk to him. A
  store where she sells and buys is one stop, placed after the sale that funds it. Check after: a stock line still under its trip line at the end of the visit is a WARNING naming the
  line, the coin and why it was not bought (`TODO(town-visit-stock-short)`).
  **Guard.** A ratchet test (`TownVisitRatchetTests`) holds that no vendor buy or sale at home happens outside the one
  visit, the fresh start's journey being the one exception. A trip to another town's vendor (the buy trip, a town stock
  stop) and a quest's own buy step are not visits at home; the test names each with its reason. Steps 1 to 3 run before
  the first walk of every visit, the town stop's sale and the death's kit and replace included.
- **The sale never sells what a planned outfit wears** (2026-12-07; [rating.md](rating.md) section 14, "The sale asks
  the score"; on with `--outfit-search`). The outfit score is the one owner of what she wears. A piece an outfit she
  plans wears, for the ground she sets off for, her next two grounds or the Arcane Lore she reaches, is never sold or
  dropped, while the keep only reports too. There is no special rule for Minor cantrips or wards: they count as any
  other line of the score. Everything else the sale decides by its rules as before.
- **A piece that can never light for her is sold** (2026-12-06; [rating.md](rating.md) section 14; `--gear-keep`). A
  piece whose magic needs a skill she does not hold or plan, another heritage, or another limit Arcane Lore does not
  lift, is loot. Only a planned job naming its line, or the outfit she wears, keeps it. It is the first piece let go
  when room is needed. With the option on, this replaces the 2026-11-18 rule that kept such pieces
  ([pack-rules.md](pack-rules.md), "A keeper she cannot light, and what she wears").
- **Gear goes to the villa only when the bank is off her way or holds only better pieces** (2026-12-06;
  [rating.md](rating.md) section 14; `--gear-keep`). The buff bot's bank and the villa's chests are one store with one
  rank. A kept piece goes to the bank first. It goes to the villa only when the bank is not on this trip's way, or when
  the bot has no room and every piece he holds ranks above it. The same rank decides what is let go from either place.
- **Out of the robe as soon as a found set is a measurable improvement** (2026-12-07; [rating.md](rating.md) section
  12, "The health key"; `--outfit-armour`, on in the sprint; the owner counts run m6r7b as its proof, 2026-12-08, M6 C-2; it needs
  `--outfit-search`). Reaching
  level 60 still in the starting robe, with nothing lit worn, works against her: she goes into better armour as early as
  is practical. Where her hour is bound by the spawns, every outfit earns the same, so the hour alone never chose a
  set over the robe. When two outfits both survive and earn within the swap margin of each other, the one that loses
  less health a fight at the ground's pack wins, provided it cuts that loss by at least 5% (`OutfitHealthTie.Cut`).
  The survival floor stays first, and a real difference in the hour still decides before the health does.
- **Better gear as early as is practical** (2026-12-07; [session.md](session.md) section 65, "The re-check in the
  field"; `--outfit-field`, off by default until Dora's proof). She gets into better gear as soon as is practical and
  keeps it up to date, not only at town visits. A piece she loots that her outfit search could weigh, one she can
  wear and light now, has her check her outfit at the hunt's next quiet moment, between fights with nothing on her,
  and put on what the check picks.
- **Cantrips first** (2026-11-15). The aim is a Minor or better cantrip for her core attributes and skills in every
  armour and jewellery slot. A piece's other built-in spells, and even its armour numbers, come second. A built-in
  spell that is not a cantrip is never counted as a gain or a loss: her own lines sit over it. With `--outfit-score`
  on, superseded by "One score for an outfit".
- **Only useful great cantrips are kept** (2026-11-26; replaces the 2026-11-25 rule that any cantrip outranked plain
  loot). A piece is kept for its cantrips only when one of them is Major or better and raises a basic attribute, a
  skill she holds trained or specialised, or a skill her plan trains. Loyalty and Salvaging never count, though she
  holds both trained. A Minor cantrip alone earns no automatic keep, but the piece may still be an upgrade.
  A kept piece is kept even while her Arcane Lore cannot light it; a piece whose activation needs a skill she lacks is
  kept too, but she wears the best piece that works for her. A defence skill is the exception (next line). With
  `--gear-keep` on, superseded by "She keeps what a planned outfit or job uses" and "A piece that can never light for
  her is sold". With `--outfit-search` on, its "a Minor cantrip keeps nothing" is superseded for a piece a planned
  outfit wears by "The sale never sells what a planned outfit wears".
- **A kept cantrip piece outranks plain loot** (2026-11-25; session.md section 145.4). No floor (the value per
  burden, the payout, her `[Loot]` line's) leaves such a piece, and no room drop drops one for plain loot. When room
  runs out, the plain loot goes first, then the kept cantrip piece of the lowest grade by her cantrip judgement.
- **She picks up only what she keeps** (2026-11-25). Superseded by "Her loot floors" (2026-12-17): the loot table's
  floor in play, and the corpse rates it carried between sessions, came out; her `[Loot]` line, worked out from the
  table offline, is the one floor.
- **Her loot floors** (2026-12-17; [loot-table.md](loot-table.md), "Her loot floors"). The least payout an item
  must fetch and the least payout a burden unit are her own figures, one line a ground in her settings file's `[Loot]`,
  worked out offline from the ground's loot table: the sale loot that fills her main pack to 80% in an hour, and, once
  she no longer uses the buff bot, in four hours. They are the one floor: a ground's line always applies, with no
  switch, and no ground profile or loot table sets another (the owner, 2026-12-17). Every first file carries the same
  lines, Qwinnie's, Winnie's and Dora's. On a quest, if neither the ground nor `default` has a line, a climber
  uses the line for the main hunting ground at her current level. The Redoubt uses a lower minimum for its short cash hunt
  ([loot-table.md](loot-table.md)). On the Outskirts, the Retreat, the Burrow and the Sho den, where
  too few corpses were measured, the line is the floor that ground's profile held, as payout. A fight with no settings
  file keeps the loot rule's own default floor. **Coin is left**: Qwinnie's `smallest_coin_pile` is `off`, so no coin
  pile is picked up. A coin pick-up took 2.9 s in sprint run m6r18. Her piles before level 25 came to 4,394 pyreals in
  all, and the largest pile of the run was 4,953, under the least payout of every item her floors take (the run's loot
  log). Coin was about 453,000 of the 18.8 M she earned by level 72, almost all of it at the Armory, where money no
  longer binds her.
- **Keep up to four mana stones** (2026-12-18, session.md section 56). Pathwarden's Great Mana Stone gives
  1,000 mana once. Take it after equipment if a kit slot and a pack slot remain. Rank reusable stones by capture
  efficiency, from Major (3) down to Minor (0.1). A tie keeps the held stone. Quest and ground loot use the same
  limit. To make room for an upgrade, spend the weakest eligible stone on the player. If it survives, reappraise
  it and drop it only when empty. Wait for the slot to open before taking the upgrade. A refused action ends the
  exchange. Never sacrifice a protected item. A required quest item still follows the quest's own rule.
  Fill the reserve with the largest economical charge available from expendable magic loot. Use the ordinary
  sale and gear protections in town and in the field.
- **Mana Charges are not carried** (2026-12-14; `--mana-charges-at-once`, off until a run proves it). A charge she
  holds, bought or looted, is used as soon as her worn items can take all of its mana, at home and in the field. When
  she buys charges she takes the fewest that cover the need, not the cheapest a point.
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
- **Pins that end by themselves** (2026-11-26; [instructions.md](instructions.md) section 16, "2026-11-26, pin
  lifetimes"). A pin may end once she reaches a level, or after a number of hours of real time from when it is set;
  forever stays the default. Each claim on a pin keeps its own end, and the pin ends once none stands. She checks at her
  safe points and says so in the log and on the HUD.
- **Unpin all** (2026-11-24). An unpin may name a scope in place of a piece: `worn` ends the pins of the pieces she
  wears, `carried` those of every other piece, and `all` both.
- **Retrieve and discard** (2026-11-24; [instructions.md](instructions.md) sections 3 and 4; session.md section 117,
  "Retrieve and discard"). The owner's role alone, or a person, may order named pieces out of the villa's chests. A
  retrieved piece is held, pinned, until it is released (an unpin). A discarded piece is held on the discard list and
  dropped on the ground at home on her next town trip, where it decays; a pin or a keep holds it back until the owner
  ends that. The buff bot's pieces are discarded by the bot himself (his own drop order), never by her. A quest
  material is never discarded.
- **A carried piece is dropped at once** (2026-11-26; session.md section 117, "A discard of what she carries"). A piece
  she carries, in a pack or worn, that the owner discards is dropped where she stands at her next safe point, never
  mid-fight; a worn one is taken off first. A pinned piece is not discarded until the owner unpins it.
- **A worn, lit piece is never judged by her lore now**: a dip in lore does not make it dark.
- **Arcane Lore** rises by experience. She spends on it when gear she holds needs more lore to light.
- **Foci first, and no full-formula components** (2026-12-10; session.md, "The foci (AU, AX)"). She buys the focus for
  each school she casts (Artifice for Item Enchantment, Enchantment for Creature, Verdancy for Life, Strife for War),
  before anything else that school's spells need: before the gate's scrolls and before any component. It does not wait
  for a gate's conditions. She never buys the traditional full formula's components (the coloured tapers, herbs, powders,
  potions and talismans). When the purse cannot pay a focus she needs, that school's spells wait; its scrolls may still
  be bought and read, since learning needs no components. The gate-first trip counts the focus's price with the gate's
  scrolls: it goes only when the purse, after the sale, pays both; otherwise the gate stays held and she does the next
  ladder errand for cash. Single components are sold only once all four foci are held.
- **The first dungeon pays for the next gate** (the owner, 2026-12-10; session.md section 80, "A hunt in the quest's
  dungeon"; her settings file's `[QuestCash]`: `quest-key = gate` or a number of pyreals; a quest with no line has no cash hold). A quest's hunt holds her in its dungeon until
  the hand-in brings her to the band's level and her coin plus expected sales cover the focus, uncovered scrolls
  and missing supplies for the next ground (`gate`), or reach the named sum. A fresh climber uses `worcer-heirlooms = gate`.
  Price travel scrolls only when the same learn plan used in town calls for them. Estimate ordinary gear
  awaiting its first outfit review at the buyer's rate. Keep all known protections and check the actual
  outfit and sale again at the counter.
  A failed buff stop puts her own scrolls back in the budget. The next hunting ground inherits that
  decision until she successfully visits the bot. The first-hunt potion check also carries across a
  ground change. With potions remaining, she tops up at her next supply stop.
  Once the experience is covered, only a smaller cash shortfall restarts the idle timer. At the limit, with no main
  pack slot, or at 150% burden, she finishes the quest. The town visit still checks what she actually bought.
- **Consumables are sized to about 75 minutes** of measured use, and to her carrying capacity, so that town trips
  fall about once an hour and loot has room (2026-11-19). A hunt's stock is the exception ("A hunt's stock", above).
  For Prismatic Tapers on a generated ground this sizing is replaced by "Tapers" (next line).
- **Tapers** (2026-11-27, amended 2026-12-17; session.md section 201; `TaperRuling`). One line says when she goes home
  for Prismatic Tapers, on every ground and at every level: her settings file's `taper_trip_under`, 25. A ground never
  says when she goes home for them, only how many she buys. Coming home with hundreds left is wrong. Her bolts are not
  capped.
  - **At the line she leaves at once** (2026-12-17). Under it she is out of tapers: nothing holds the trip (no minimum
    hunt, no buff bot's hour, no hold after trips that changed nothing, no wait for a lull). In a fight she leaves by
    Lifestone Recall, with no rebuff and no rest first, because both burn tapers. The same holds for any stock line
    under its stop line.
  - **Out of tapers, `/lifestone`** (2026-12-17). Running out should not happen. If too few are left to cast Lifestone
    Recall, she leaves by `/lifestone`, which needs no components and halves her mana; a refused command is sent again.
    This covers a trip, a retreat and the way home, and widens the last resort (M6 D120).
  - **How many she buys.** With all four foci, Qwinnie stocks 750 tapers while she works with the buff bot
    (owner, 2026-12-21). Other climbers default to 650. She stocks 2,000 once she buffs herself
    (her settings file's `taper_keep_with_bot` and `taper_keep_self_buffed`). Otherwise the ground's own count. The
    figures are from her log of 2026-12-16 and 17 (`cache/m6/sprint/run-fresh-m6r18`): with the bot an outing of about 49
    minutes used at most 547, and self-buffed on the Armory the heaviest hour used 463.
  - **The cut-over** is when she can cast on herself, at level VII, three quarters of the lines the bot casts on her.
    The lines she cannot cast at VII she casts at VI.
  - **A hunt until her tapers run low** (2026-11-28): she leaves town with the full keep and the hunt ends when she
    holds under the line.
    As the tapers burn, the burden they free fills with loot worth selling.
- **Components: Prismatic Tapers and scarabs only** (2026-11-30). She never buys coloured tapers, herbs, powders,
  potions or talismans, the components only a spell cast without its school's focus burns. A school whose focus she
  does not hold yet goes uncast until she buys the focus ("Foci first"); the buff bot covers its buffs meanwhile.
  Scarabs (and chorizite) stay: this server requires components, and every spell cast with a focus still needs its
  scarab in her pack (ACE `SpellFormula.GetFociFormula`). (Supersedes "A school without its focus is supplied for the
  stretch", 2026-11-25.)
- **Mage HUD supplies.** Show Prismatic Tapers, the highest scarab in the selected combat bolt's formula, and pyreals including trade notes.
  Between fights use the ladder's bolt. Omit the scarab until a bolt is known. Trip decisions and the full stock report still use every supply.
- **Scarab counts are her settings file's** (2026-12-17; session.md sections 69 and 194; `ScarabStock`, `ScarabFigures`).
  No ground names a scarab count. Scarabs weigh little and burn slowly, so she carries `scarab_keep` (50) of every scarab
  her book burns and `platinum_scarab_keep` (100) of the Platinum Scarab, which pays the buff bot's fee and is the
  component of her level VII spells.
  - **She tops up wherever she shops.** Every seller she visits, at home or on the way out, is bought from until she
    holds the count, so they never run short. Being under a count calls no trip and no stop away from home.
  - **The stock she needs and the excess.** `scarab_town_stop_under` (20) of each scarab is the stock she needs; it is
    bought from the purse. Whatever is over it is bought only from spare money, at home and in another town alike: her
    coin and trade notes above the coin floor and every reserve, the villa's among them, less what the stock she needs
    costs. A buy never spends the villa's money. The wares before it (the
    Prismatic Tapers) come first, and when the money runs short she buys what it pays and goes on.
  - **When she goes for them.** She makes no trip home for a scarab until she holds fewer than `scarab_trip_under`
    (1: only when she is out). A stop in another town, through a portal and back (Uziz's archmage for the Gold, Pyreal
    and Platinum Scarabs), is made for a scarab under the stock she needs (20), and only while she can cast with it.
    Once she makes it, every line of that seller under its count is topped up there. A scarab only under its count is
    bought at a seller she is visiting anyway, never by a detour (`--autopilot-light-town-stock`, on by default). The
    log names each line skipped, with its count, its stop line and its count to buy up to.
  - **Early, a share of a count.** Until her skill casts a spell that burns a Gold, Pyreal or Platinum Scarab at
    `plan_cast_chance`, a visit buys only `scarab_early_visit_percent` (20%) of a count, and no stop is made in another
    town for a scarab she cannot cast with yet. The buff bot's fee ware is the exception from the fee's level: the fee
    needs it whatever her book casts.
  - A line that keeps more keeps more, and the pack budget never cuts them. A scarab her book does not burn is not
    stocked. The Diamond Scarab is not one of these (Diamond Scarabs are earned, below).
  - The coin she changes into trade notes at the note seller her shopping walk already visits, keeping as coin what the
    rest of the trip will spend, and she walks back to that seller at the trip's end only when the notes would still
    free a pack slot.
- **Mana Scarabs go on her shopping list** (2026-11-24; session.md section 194). Every level VIII spell burns one.
  She lists them only while her book holds a spell that burns them, at her `scarab_keep` (Scarab counts are her settings
  file's, above). (Amended 2026-11-24: it was two casts of each line that burns them.) Her home sells none, so the list names the cheapest seller away from home that a trip reaches. No
  such trip exists yet: the one seller without a gate is Gilly in Candeth Keep, which none of her routes reach. Until
  one does, each visit home says so as a warning, and her level VIII lines cast level VII.
- **Mana Potions** (the owner, 2026-12-14; M6 D154; `ManaPotionRule`). Mana Potions are a speed tool for the first levels.
  Her settings file holds the only potion numbers there are, and no other potion number or switch exists in the code, the
  ground profiles or the HUD:
  - `potions_max_level` (default 14): the highest level at which she carries and drinks them. Over it she buys none, keeps
    none and drinks none; those she holds are sold at the next sale, and the loot rule leaves any she finds. No kit or audit
    counts them.
  - `potions_to_carry` (default 20): the one stock line at or under that level. It is filled at every visit she makes
    anyway, and running low never starts a trip and never stops a fight. The default is the fresh climb's pack budget
    (20 needed: its line 10 and 75 minutes of her use, 3 used in 23.4 minutes, `one-window.log` of the fresh run, 2026-12-12).
  - At or under the max level, while she holds one, every rest the ground's own rest rule would take for mana is a drink
    instead. The ground's own rest numbers stay the ground's; the potion adds none.
  - The old keys `mana_potions` and `mana_potions_under_level` are retired: a file that holds them loads, ignores them and
    logs one warning naming each.
  - A fighter built with a Mana Potion kit (the gate's Brawler and Archer) still drinks them at any level.
- **Potions** are supplies only until the stamina dance covers her mana, and are dropped then (2026-11-19). While
  they are dropped she loots no drinks, and a drink she does not drink is never looted to sell (2026-11-22;
  session.md section 191).
- **She buys no Potion of Healing, no Health Tincture and no Mana Tincture** (the owner, 2026-12-11). No ground stocks
  any of them and no trip buys them. The Mana Potion has its own section ("Mana Potions", below).
  A drink she
  holds that no line names is kept by the sale while the pack budget has room, and cut to her measured use, the rest sold, when it has not (`ResupplyRun.DrinkInUse`, `PackBudgetRead.Lines`). No stop goes to
  another town for a drink: the town stock lines left are the scarabs at Uziz. A ladder errand's trip buys for the rung
  she hunts after the errand (the owner, 2026-12-11), not the errand's ground.
- **Blackmoor's Favor** stays active: used at home, never dropped or sold.
- **Weight is fine** (2026-11-22). Burden over 100% is not a fault, and the load line is never lowered. Loot left
  behind for want of a free slot is the real cost.
- **On a comfortable ground the trip home is not due at the hour** (the owner, 2026-12-13; replaces the hour's clocked
  trip of 2026-11-16). The loot's load line rises over the cycle's minutes (`--autopilot-hour-load-minutes`, 60) from her
  burden at the cycle's start to the top (`--autopilot-hour-load-top`, 150%), then holds at the top. The trip comes when the
  pack is full at that line: her burden has reached it, or the loot turned items away for the load once it held. Every
  other cause stays (supplies, buff lapse, quest or kill task, villa, death), and the buff bot's trip may still end the
  ramp sooner. She never recalls to make room for one wanted item: the swap drops the least valuable sell loot first, and
  the trip is the sale once the swap has nothing left to gain. Why: she buffs herself and renews her lines in the field,
  and the hour trips came home at 79% and 110% load for about seven minutes each. `--autopilot-hour-trip on` restores the
  clocked trip.
- **Check sales at each town visit** (2026-12-20, owner request to batch small errands). A regular logistics trip
  still sells as usual. A separate home sale can wait when all buyers are at least 40 m away, at most five items
  would free at most 2% of capacity, and the stock, purse and pack checks pass. The purse must cover the ground's
  reserve and at least 150,000 pyreals. A pending errand keeps its sale. A villa deposit of one or two finds can
  wait with at least three review slots free and no other reason to visit the chests. Both checks require ten
  percentage points of burden headroom, at least five free main slots and two over the ground's minimum.
  A missed keeper or incomplete inventory rules out waiting. These thresholds are tuning choices.
  Report mode still lists the full sale and off still leaves sales to logistics.
- **Errands do not wait for a sale** (the owner, 2026-12-15; session.md section 195). A ladder errand, a kill task's talk,
  a start quest and a trophy's turn-in start when they are called, whatever her load and free slots are. At home she checks sales
  and banking before departure, with the small errand exceptions above. This replaces two older rulings: a ladder errand called at the fight's trip
  waited for the sale when her load was over the trip line (2026-11-10), and she sold before she went on a quest from home
  (2026-11-17). The hunt's stock trip is another rule ("A hunt's stock").
  An errand that starts from home and is called on a hunting ground goes home by her one way home, not by its own first
  leg: at the fight's trip, that trip; anywhere else on the ground, the way home of the known state. The town stop's sale
  and the bot's stop run at that visit, and the errand starts from home at her way out, so she never passes through town
  and heads out with loot to sell. An errand called at home before the stay's stop has run waits for it the same way: the
  cycle's check of a new cycle, an order's quest or errand and a cut errand resumed are kept as the same call, and start at
  her way out. A stay's stop is waited for once: a call after it, or at the end of a trip that made the visit, starts at
  once. An order whose errand waits says so ("it waits for the town stop"), as a state of the order, not a failure. (A call
  made in another town starts from there: its way on is the travel file's. The villa's stone fetch starts as it did.)
- **Side packs.** She buys them and uses them.
- **The last Sack becomes a Pack** (2026-11-25; session.md section 53, "The sack's swap"). With all four foci held her
  spells burn Prismatic Tapers and scarabs only, so she needs far fewer components. From then on, at a town stop she
  replaces the last Sack among her side packs with a Pack, the same backpack as her other packs. When no home shop
  sells one, she cannot pay for it, or her pack has no room to empty the Sack, the swap is set aside for one buff
  cycle and the trip goes on.
- **The side column** (2026-11-25; session.md section 53, "The side column"). Her four foci sit at the top.
  The first pack below them holds her kit, including kept mana stones, combat casters and the full and partial
  salvage bags she collects. An implement needs a combat selection or a usable winning rend for a paired element.
  A workshop blank, mana reserve, old rotation entry or future upgrade alone does not qualify. The next pack holds
  components, kept gems and trade notes. Loose pyreals stay in main. The lowest pack holds rares and review pieces.
  She restores the order after a purchase, death or reconnect. A full destination leaves the item where it is.
- **Packs, then a villa** (2026-11-15; session.md sections 117 and 118). The finds she keeps go into a villa's storage
  chests once her packs are full. She buys the villa with her own money. A general keep-aside mark alone
  never sends an item there. A fresh Qwinnie’s purge clears the previous owner’s verified villa chests
  (see `server/mod/README.md`). Resuming a climb preserves storage.
- **No villa trip for a trade note** (2026-12-14; `VillaSchedule.NeverStored`). Trade notes are her purse and ride with
  her: the chests never take one, whatever keeps it aside, so no storage trip is made for it.
- **The chests never fill** (the gear store's ceiling, 2026-12-14; `VillaSchedule.Fits`, `VillaSchedule.ComesBack`).
  - A caster is never stored. One her gear rules keep is kept to be at hand, and with it in a chest the rule keeps the
    next one she finds; any other caster is sale loot.
  - A find goes into the chests only while they stay at 80% of their item slots or under; a piece the gear keep holds
    goes in while a slot is free. Full chests take nothing, so no trip is made to them.
  - A trade note or a caster seen in a chest comes back out at a town trip, as many as her main pack takes while it
    keeps 5 slots free: the notes to her purse, the casters to her gear rules, which keep them at hand or sell them.
    The last complete inventory can rule out a full trip or schedule retrieval. She checks both chests
    this session before depositing and reserves the last slots for held gear other than spares.
- **The villa waits for level 50** (2026-11-24; `VillaSchedule.FromLevel`). Under level 50, with no house owned, no villa
  step runs: no Crude Lockpick, no writ stones, no purchase. A house she already owns keeps its rent and storage at
  any level.
- **Quest materials stay with her** (2026-11-23; session.md section 117). Quest materials never go into storage, and
  any found there come back: an item a quest she may still run uses stays in her packs, and before such a quest's
  errand she fetches what the villa's chests hold of it, so what she counts is all she has. (Amended 2026-11-25: nor
  does the sale offer one or drop it at home, while a quest she may still run uses it; [pack-rules.md](pack-rules.md),
  `quest-item`.)
- **Leave when a trophy can pay for the next band.** During automatic leveling, a held, enabled and due
  trophy with a route can start a turn-in at the next safe lull. For the Male Tusker Tusk, compare total XP
  plus the 200,000 award including equipped quest XP bonuses with the level 20 requirement. Keep hunting if
  short. Use the confirmed level, active spells and enabled grounds for the next hunt. A trophy's quest
  window alone cannot send her back to a ground outside its automatic range.
- **Check held trophies before leaving town.** An urgent recall goes straight to resupply. Once stocked,
  she checks for enabled, due trophies before hunting again, even with a kill task in progress.
- **Every tusk goes in on one visit** (2026-11-26; session.md section 83, "The trophy errand"). When she turns in a
  tusk, she turns in every other held, due tusk at once before the way goes on. A ladder errand or a villa fetch
  never uses up a trip's turn-in of a tusk: the tusks have their own.
- **The villa is the owner's to buy** (2026-11-23; instructions.md section 16, slice S8). A model's order never buys
  the villa: it may run the schedule's other steps at the schedule's own pace, and at the purchase it is refused by
  name. Her own schedule and a person's `/villa` still buy it.
- **Villa 1423 at Mire Hill** (2026-11-22). The survey of every villa through the trip planner
  (`cache/m6/villa/survey/survey.md`) found them all one building at one price. Of those whose storage walk plans,
  1423 stands nearest a dungeon she ranks well: 346.1 m from the Incunabula Vault's entrance.
- **Armour: the robe until a full set of cantrip armour** (2026-11-25; session.md section 65, "The cantrip set"). She
  wears her robe until she owns a full set of cantrip armour, one piece on every part of the body, that beats it by the
  wear pick's own score, or until three lit great lines let other armour fill the rest (below). No plain armour is bought to replace the robe, and no single piece takes it off. Until the set is
  complete, the cantrip armour she saves for it goes into storage: first with the buff bot's bank, and into the villa's
  chests when the bank is not reached on a trip or will not take a piece. When she weighs a set she counts everything she
  owns: her packs, the bank and the villa's chests. Once a full set beats the robe she fetches its pieces, puts the whole
  set on, checks that it is worn, and the robe leaves her (back to its giver). (Amended 2026-11-25: it was "a mage wears
  leather armour, not the robe and not plate", 2026-11-12; plate stays out.) With `--outfit-search` on, superseded by
  "Whole outfits, the robe one candidate".
- **Cantrip armour means a kept Major** (2026-11-28; session.md section 65). A piece is cantrip armour, saved for a set,
  only for a cantrip of Major or better that the keep rules keep: one for an attribute, or for a skill she has trained,
  specialized or will train. No piece is kept for a Minor cantrip. A piece that needs Melee, Missile or Magic Defense to
  wield or to light its magic is never kept. (Amended 2026-11-29: a set out of the robe is no longer built from Majors
  alone; see "Out of the robe at three lit great lines".) With `--gear-keep` on, superseded by "She keeps what a
  planned outfit or job uses"; with `--outfit-search` on, for a piece a planned outfit wears, by "The sale never sells
  what a planned outfit wears".
- **No duplicate cantrips** (2026-11-29; session.md section 65). A cantrip line counts once. Two pieces that light the
  same line, such as Major Life Magic Aptitude twice, are worth one at the highest tier lit, as the server stacks
  them. Her picks prefer pieces that light different lines.
- **One copy of each leather-set piece** (2026-11-30). While she still wears the robe the leather set replaces, her
  sale keeps one carried copy of each piece of the set, and none for a part she already wears a piece of. Every other
  copy is loot. She never carries armour carelessly. With `--gear-keep` on, superseded by "She keeps what a planned
  outfit or job uses".
- **Armour: out of the robe at three great lines** (2026-11-29; session.md section 65). Once a set's cantrip armour
  would light more than two useful great cantrip lines, each counted once, any other armour she owns may fill the
  parts those pieces do not cover: from her packs, the bank or the villa, of any cantrip tier or none. The set must
  still cover every outer part and beat the robe by the wear pick's own score. While she wears the robe and owns such
  armour, the sale keeps the best plain or Minor piece of each shape over the parts it leaves open, burden counted;
  otherwise plain and Minor pieces stay plain loot. (Superseded for the count by "Out of the robe at three lit great
  lines", 2026-11-30; the sale's keep of fillers stands.) With `--outfit-search` on, superseded by "Whole outfits, the
  robe one candidate", and its keep of fillers with `--gear-keep` on by "She keeps what a planned outfit or job uses".
- **Armour: out of the robe at three lit great lines** (2026-11-30; session.md section 65). She leaves the robe as soon
  as she can light at least three useful great cantrip lines (Major or better), each counted once, on pieces over the
  robe's parts. A piece counts when she lights it now (her Arcane Lore meets its ItemDifficulty and every other wield
  or activation requirement is met) or when the Arcane Lore she can reach by experience lights it. When the three need
  lore she does not have yet, she buys that lore whenever her experience budget reaches it, whatever the same
  experience would bring her magic skills, and she puts the set on at the next trip after. Of the sets that qualify, the
  one that wants the least Arcane Lore comes first. Only a piece no lore she can reach would light is a placeholder:
  it may fill a part as a plain piece would, and its cantrips count for nothing. The other parts may be filled by any
  armour she owns. A piece she can light is always preferred over one she cannot. The robe still goes only for a set
  that covers every outer part and beats it by the wear pick's own score, its pieces judged at the lore it wants.
  (Amended 2026-11-30: a piece her reachable lore lights had counted for nothing, and no lore was ever bought for the
  three.) With `--outfit-search` on, superseded by "Whole outfits, the robe one candidate".
- **The bank outlives the buffs** (2026-11-30). Once she buffs herself she no longer stops at the buff bot for
  his buffs, but his bank still serves her: a trip whose armour set waits on a piece he holds stops at him for the
  bank alone, with no word told and no credit paid, asks the piece back and puts the set on.
- **Fillers go to the bank, and only the kept ones** (2026-11-30; session.md section 175). She need not carry the
  fillers the sale keeps: they go to the buff bot's bank with her cantrip armour, and she may use all of his slots. She
  does not keep things carelessly: she banks a filler only while the sale keeps it, one for each open shape. A filler
  that is no longer kept (a better one of its shape, a great piece now over its part, or she is out of the robe) is
  asked back and goes to the sale as plain loot. A full bank refuses a piece by name, and that piece stays with her.
  Superseded by "One gear store" (2026-12-14): no filler is banked.
- **A set she will light is a set** (2026-11-25; session.md section 65, "The cantrip set"). A full set may go on while
  some of its pieces are still dark, so long as every dark piece needs only Arcane Lore she can reach by experience
  (her skill's rank cap, read from the experience table). A piece no reachable lore lights does not count. Such a set is
  weighed as it is: a dark piece's cantrips count for nothing until it lights. Once it is on, each dark piece lights
  when her lore reaches it, and a better piece, found or stored, still takes a piece's place by the same judgements.
  (Amended 2026-11-30 by "Out of the robe at three lit great lines": under the robe it no longer decides, for a dark
  piece there is only a filler; and no set is weighed as if its dark pieces were lit.)
- **Lore for the set** (2026-11-25; session.md section 65). Her experience spend raises Arcane Lore toward the highest
  ItemDifficulty among the dark pieces of the set she plans to wear, weighed by what lighting them adds to the set
  under the spend's usual rules, as it already does for single pieces and jewellery. (Amended 2026-11-30: it was
  weighed by the set's whole gain over what she wears, counted as if lit.)
- **Jewellery is worn as soon as it lights** (2026-11-25). Rings, bracelets, necklaces and trinkets are no part of the
  robe-until-a-set rule: once she can light a piece's spells, the single-piece judge wears it whatever she wears on her
  body. One she cannot light yet waits for her lore, never for a set. With `--outfit-search` on, superseded by "Whole
  outfits, the robe one candidate": she wears a piece of jewellery when her planned outfit names it.
- **Nothing heavy rides unused** (2026-11-25). She does not leave town carrying heavy things she is not using: pieces
  saved for later go to the bank or the villa at the town stop, not on her back.
- **Prismatic Tapers with the bot and after it** (2026-11-27): see "The cut-over from the buff bot", below.

## The cut-over from the buff bot

The owner's rulings of 2026-11-27 (session.md section 201, "The cut-over"). They are behind the option
`--autopilot-self-buff-cutover`, on by default since 2026-11-28: the taper counts hold on every ground, the hand
dungeons too. `off` is the play before it; `report` logs the judge and changes nothing; `on` plays these rulings.

- **The bot's buffs are the hard line until she can cast them herself.** While she works with the bot, she comes home
  at the next lull once the first buff in her bot profile has less than two minutes left. Scrolls and other
  errands waiting for that trip share its timing. If she keeps taking hits, she tries Lifestone Recall when the
  first buff has less than one minute left. The general `trip_wait_seconds` limit does not apply to this return.
- **The cut-over.** Once she can cast on herself 75% of the bot's buff lines at level VII, at the buff bar, on her own
  skills (her own buffs counted, the bot's not), that is close enough. From then on she stays out until she is low on
  Prismatic Tapers, and buffs herself: a line she cannot cast at VII she casts at the highest level she can. If she
  loses the ability (a drained skill, a lost spell), she works with the bot again.
- **The pick moment.** Her buff cycle is the moment for this decision: she is freshly buffed and standing still.
- **Prismatic Tapers.** How many she buys and when she goes home are "Tapers", above. No pack budget cuts her counts,
  and her bolts are never capped below what she can cast.
- **Not yet:** as tapers burn, the freed burden fills with loot to sell, and she leaves town loaded after banking and
  selling. Not built; there is no 99% load.

## Picking a dungeon

The character's `[Grounds]` section is the allowlist for automatic hunting. Every departure
uses the [live rating](rating.md#11-in-play). File order gives no scoring advantage.

- `auto` permits consideration at any level. An inclusive range permits it at those levels.
  A missing entry or `command` requires an order. `never` prohibits the ground.
- The first choice maximizes net XP per hour among accessible, survivable destinations.
  Only an active hunt gets the 20% margin against switching. Losing eligibility removes it.
- The character changes destination in town. Approach holds, route requirements and the
  character's configured gates still apply. A directed hunt, quest or trial takes priority.
- With `early_supply_visit = on`, the automatic level-up job can bring the ordinary supply
  trip forward at a lull. The winning ground must have opened at this level, pass the
  survival check and clear the 20% margin. She tries once per level and chooses again
  in town. Orders, report mode and ignored gates cannot start this trip.
- With `trophy_descent = on`, before that trip she may pursue a due, selected trophy on
  a separate floor when she can recall. The time allowance is the fixed award at the
  winning hunt's rate less one average trip. XP actually earned on the approach adds
  time at that rate, capped at one more award. The usual supply and safety checks still run.
  Explicit hunt-until quests use the carrier route independently. The Abode route uses
  the east approach to the bridge and keeps the exit portal cell off limits.
- With `visit_scrolls = on`, a fully funded town trip can include an `on_visit_tier`
  upgrade from a seller already in the plan at that tier. Frost Bane V and Drain Health
  Other V qualify. The usual read and spell selection rules apply. The advance uses
  cash only and protects planned purchases, supplies, the bot fee and a funded villa
  or rent. Before the villa is funded, the advance can spend operating coin while
  leaving trade notes intact. It never sends her to town by itself.
- The fight and the tour use the same plan generated from spawns and the live character.
  Creatures outside that plan can still attack and trigger self-defence.
- A failed assessment stops automatic departure. The log identifies held and unrated grounds.

## Generated grounds

The owner's rulings of 2026-12-14.

- **Every dungeon is the goal,** the ones opened by talking, an item or a spell too (row F-1213).
- **Qwinnie's next fresh run loads them** (`tools\climb.ps1 -GroundsDir ready`), so an order may send her to any that
  stands. Her ladder still hunts its own rungs.
- **The way there is judged by its creatures, and a route never fails because she might die** (the owner, 2026-12-16).
  The generator rates the outdoor creatures near each walk of the way in, and the walks through other dungeons, and goes
  round a group she loses to while a way round exists (on unless `-NoWayInCreatures`; session.md section 217.1). With no
  way round it takes the chain with the fewest such walks and shows her chance of dying as a figure on the route. A
  route fails only when she cannot get through it: no portal chain, an entry off the land, a blocked walk, no target slot
  to stand on. Death is part of the game; the owner sees the odds and says go. This is the rule "An order may risk her"
  carried to the generator, which refused on risk until then.

## Her settings file

The owner's rulings of 2026-12-01 (M6 D148). The file is [session.md](session.md) section 220. In play its grounds'
words and level ranges decide where she hunts, its settings act as below, its items' DROP words drop what she
carries, and its quests' words decide which quests she runs by herself or by an order.

- **One file per character, in words, and in the numbers of her rules** (M6 D151 R7). Where she hunts and what she
  carries are set in her own `Autopilot-<character>.ini`, by words, and a rule that might change keeps its figure
  there too, the owner's value as the default: the highest level at which she carries Mana Potions (`potions_max_level`, 14)
  and how many she carries (`potions_to_carry`, 20). Game facts still come from the corpus. A line the client cannot read is named in
  its log with its number and kept out; its setting keeps its default.
- **A rule of play is turned on by a line of her file, not by the launcher** (M6 D151 R7). A switch given on the
  command line still wins for its run. Qwinnie's first file turns on the rules her sprint runs, and holds the Tusker
  Holding by its `command` word, so only an order sends her there ([session.md](session.md) section 220). A rule that
  has a key is at its option's own default in a file that lacks the key, so such a file plays as before. So are
  `every_spell`, `gate_scrolls_first`, `hour_load`, `light_town_stock`, `self_buff_cutover`, `town_sale` and `villa`
  (on by default) and `hour_trip` (off).
- **Two early quests are off in the sprint's file** (the owner, 2026-12-16): `lubziklan-stolen-goods` and
  `nen-ai-pet-drudge`. In run m6r17 they took 23 minutes at level 10 for 107,354 experience; Tusker Retreat paid run m6r16
  274,152 in 19 minutes (the two runs' `one-window.log`).
- **The figures of her play are keys too, at their options' own values** (M6 D151 R7). The buff timing
  (`rebuff_margin_seconds`, `buff_hard_margin_seconds`, `buff_lookahead_margin_seconds`, `buff_mana_wait_seconds`,
  `buff_transfer_tries`), the fight's self-defence, openers and looting (`defend_forget_seconds`,
  `defend_hold_seconds`, `loot_walk_seconds`, `loot_aggro_metres`), the health share the fight's drain ends at
  (`drain_until_percent`), the vitals keeper's heal (`heal_below_percent`, `heal_until_percent`,
  `heal_kit_chance_percent`) and the watchdog's recoveries (`watchdog_recoveries`) each have a key. A file without the
  key plays as the option does with none given, and a switch given still wins for its run
  ([session.md](session.md) section 220 has each key's range).
- **One figure for the tries she gives a thing before she goes on** (the owner, 2026-12-15; `tries_before_moving_on` in
  her settings file, 3, 1 to 10). Ten places each typed a 3: the misses in a row at one creature before the fight walks
  to the next waypoint, and the missile hunt's environment misses before it walks on; the same refusal of one spell in a
  row before the fight drops it; the picks in a row of a creature with no clear line before it is left out of the pick;
  the life casts in a row that did not land before the attacker is left to the walk; the legs to the pull's stand; the
  window of stops a walk's progress is judged over (the long window is twice it); a ladder errand's failed walk steps
  before it is set aside; the stops at the buff bot before her own pass takes over; and the casts of a target's opening
  spell, the first and the rest after a resist or a fizzle. They read the one figure and keep their own way of counting
  and their own end. `opener_tries` is retired into it, and with it `--fight-opener-tries` and the `0` that turned
  openers off. A file that still names `opener_tries` is told once, and the line is left as written. The count of the
  fight's shot ledger (a target dropped after two wasted casts), the town stock's stops and the tries a mana stone gets
  in the field are other decisions and stay their own.
- **More of her rules of play are keys, at their options' own words.** The fight's tour (`fight_hold_spot` report,
  `fight_walk_worth` on), its answers to an attacker no bolt can reach (`fight_life_through` on), its mana loop
  (`fight_survival_mana` off) and its old pick (`fight_ignore_line` off); the death handler's buff cycle and corpse
  trip (`death_rebuff` and `death_recover_corpse`, both on); the gear judges (`outfit_score`, `outfit_search` on,
  `outfit_field` off, `gear_spares` report); the planner's Facility Hub Portal Gem (`hub_gem` on); and the walks'
  wake discs and portal run (`travel_aggro` pull, `walk_portal_run` on). A judge that needs another reads off
  without it, whatever the file says: `outfit_search` needs `outfit_score`, `outfit_field` needs `outfit_search = on`,
  and `gear_spares` needs `gear_keep`, `outfit_search` and `outfit_score`. A switch given still wins for its run.
- **The walks' and the player's rules are keys too.** What a portal hop does with a portal off her level
  (`hop_use_reach` on), what a reroute does with a group she does not take at once (`walk_losing_group` cost; it acts
  only with `travel_aggro = pull`), whether a walk works a door's lever or takes the jumps and drops of a building
  (`lever_doors` on, `building_legs` off), which awareness range the walks keep off a creature (`walk_awareness` own),
  and the player's rules on her casts and drinks (`player_rules` on). The session reads them, so the game lays the
  file's value on the live session at its start. A switch given still wins for its run.
- **Three words for a ground, or a level range.** `never`: nothing sends her there. `command`: only a hunt order, from
  the keyboard or the MCP. `auto`: the ladder or the rating may pick it if its gate allows. **A ground not in the file
  is `command`**, and it is written into the file at the next save.
- **Ground ranges replace the ladder's bands** (the owner, 2026-12-02). A ground's value may be a level range
  `<from>-<to>`: `auto` between those levels and `command` outside them. Where several grounds' ranges cover a level,
  the first in the file's order is her ground there and the rest are its alternates in order. A level no range covers
  keeps the built-in ladder's choice (levels 1 to 4 are the quests). The file has no `[Ladder]` section any more: a file
  that still has one is read once, its bands turned into ground ranges, and written back without it, with a note in the
  log.
- **Rungs leave the file.** For now the code builds its rungs from the ranges, each keyed as the built-in rung of those
  levels, so everything that reads rungs works as before. The move-on level is the range's end.
- **Gates belong to the grounds they protect** (the owner, 2026-12-02). Each rung's gate (skills trained, buff lines)
  is on its grounds, and a rung's gate is its own ground's. `gates = ignore` still turns them off. Nothing in the file
  holds a gate.
- **The rating's own switch takes only `auto` grounds.** It follows the default `command`: a ground she was not given
  to roam is reached only by an order.
- **Items are KEEP or DROP by exact name; an item not in the file is kept.** A DROP item is dropped where she
  stands at her next safe point (no enemy in reach, never mid-cast or mid-trip), checked before and after, with one
  retry, then named and left. A DROP word is refused, by name, on anything she wears or wields, a focus, a scarab, a
  Prismatic Taper, a supply line of the ground she hunts, a piece the owner pinned, or an item whose kind the owner
  kept.
- **Every spell component but scarabs, scarab peas and Prismatic Tapers is dropped.** While she holds a focus of each school she
  casts she never needs one: ACE casts the foci formula then (`SpellFormula.cs` `GetCurrentFormula`, line 385). The
  grounds' stock lines that bought them (the account formula's lines, at every level) are removed. A component is
  kept only while she lacks the focus of a school she casts, and then only those that school's spells burn. Chorizite is kept (the owner, 2026-12-01):
  ACE's foci formula keeps it for a spell whose formula holds it. The first file does not mark the six scarab
  peas DROP (the owner, 2026-12-03): the Splitting Tool splits each into 20 of its scarab (ACE's recipes 1720 to
  1725). Her file decides: a pea it marks DROP is dropped.
- **`gates = ignore` turns off the entry gates only:** the rungs' gates (skills and buffs), a portal's level limits
  as she reads them before setting off, and the rating's survive verdict. A `never` ground stays refused. The retreats
  in a fight always stay, with the losing race, the emergency heal and the way out (the owner, 2026-12-01).
- **`restock`: `trip`, `grant` or `stop`,** for a supply under its trip line. `trip` goes to town. `stop` ends the
  run by name. `grant` tops the supply up where she stands through the server mod, checked before and after, with
  one retry, then a stop by name. `grant` is only for a character whose rules allow cheats, such as Dora; for any
  other it is refused by name and she goes to town. Under `grant` a run never opens with a town trip for her
  supplies: what is short at the start is topped up where she stands, and her build stocks her under her burden line
  with the components her own buffs need, so nothing sends her to town before the test begins (the owner,
  2026-12-02; docs/session.md sections 219 and 220).
- **`leave_after_retreats` is retired** (2026-12-15). A file that still names it starts with one note that the key is
  retired and the line left as written; no count of retreats is kept (see "A ground that fails her is set aside once
  for a buff cycle").
- **Qwinnie's ladder runs to 126** (M6 D149): her first file is the committed ladder's ground ranges to 126, with no
  level stop and looting on, written by her climb launcher when she has none.
- **A ground new to the catalog is written as `command`** at the start's save; nothing is saved in a fight.
- **Menhir Research** (the owner, 2026-12-24). At levels 50 through 150 inclusive, Qwinnie automatically visits ten
  distinct mana fields and returns the stone to Cara. The 20-hour timer starts at turn-in. Qwinnie uses both charges of
  the newly awarded key at Monty's chest, checking pack space before each opening and collecting the loot. She leaves
  other keys alone. After both openings she takes the Gems of Knowledge from that reward to Holtburg's Agent of the
  Arcanum for XP. She keeps these gems out of sales even without a manual keep order. A standalone chest order
  leaves the gems in her pack. See [the quest files](session.md#82-the-quest-files-sessionquestsquests-questcatalogsqltests).

- **Quests by word or by level** (the owner, 2026-12-02). Each quest, kill task or trophy turn-in has one line in `[Quests]`, by its key:
  `off`: nothing runs it, not her own pick, not a menu row, not an order. `command`: only an order from the keyboard or the MCP. `auto`:
  she runs it by herself whenever its own rules (its level band, its gate, its timer) allow. A level (`atlan-wand = 65`): `auto` from that
  level up; a range `<from>-<to>`: `auto` between them; `command` outside them. A new file keeps today's play: the ladder errands and the
  trophy turn-ins `auto`, the kill tasks and the on-demand quests `command`. The first levels' quests (the Training Academy, the
  Pathwarden chest) are the ladder's, not the file's. A trial is a ground, so its ground's word decides it. Qwinnie's file has
  `tusker-guard-kill-task = auto` and `atlan-wand = 65`. A kill task round she has started is finished whatever its word now.
  `once` (the owner, 2026-12-17): she runs it by herself until it has been completed once, then it is `command`. Every repeatable quest
  has its own line, the three dailies and the villa's four stone fetches among them (`auto` when a file lacks the line), so each can
  be turned off, on or to once by itself. A quest that is `off` or `once` and done is never started by herself, whatever calls it:
  the ladder, a way home, a quest's step, the villa schedule or Dora.
- **Monroe's Stipend** uses `monroe-stipend = auto` under `[Quests]`. At the next eligible errand on the level-up job,
  she takes the Town Network to Arwic, talks to Monroe and checks that her Stipend count increased. She keeps the
  Stipends and returns by `/lifestone`. The character's quest timers save the six-day wait and the limit of four
  payments per 27 days (ACE World v0.9.296 quest rows 4798-4800). If Monroe reports a cooldown after a manual claim,
  she uses his countdown when available and otherwise checks again the next day. Set the line to `off` to disable it.
- **Repeats by level window** (the owner, 2026-12-17; [session.md](session.md) section 220, "Quests in play"). Her rate
  does not decide whether a repeat runs; her file's levels do. Each repeatable quest has its own `[Quests]` line (`off`,
  `command`, `auto`, `once`, a level, or `<from>-<to>`), and the three dailies and the villa's four stone fetches have
  one too. Qwinnie's levels were worked out once, from her own run and the simulator (every figure is a line of run
  m6r18's `one-window.log` or a `tools\fight-sim.ps1 matchup`, her sheet at level 75, 2026-12-18). A repeat is worth
  running at a level when its round pays more experience than she earns in the same time hunting. Her experience an
  hour on her own ground, from the `xp_per_h` of the `[ladder]` lines: level 21 0.83M, 25 1.38M, 30 2.95M, 40 3.92M,
  46 5.93M, 53 8.39M, 57 9.57M, 59 12.74M, 63 17.34M, 66 20.52M, 72 18.54M, 74 17.25M.
  - **Where a window ends.** A repeat with a fixed reward is worth a time, not a level: it pays at every level or at
    none, because a kill pays the same at every level (ACE `Player.EarnXP` and `Creature.OnDeath_GrantXP` read no
    level; [dungeon-fit.md](dungeon-fit.md)) and her rate is her ground's. A window ends only where her ground's
    rate overtakes the repeat. The ladder's last rung, the Tusker Armory (`war-mage.json`, levels 50 to 126), is her
    ground to the top of the run, and her rate on it is flat: 17.25M to 20.52M an hour at levels 63 to 74 (the lines
    above) and 18.36M at levels 80 to 82 (run m6r7o, `cache/m6/rates.md`). Her rate above level 82 is not measured
    yet; the first hours above 82 of a run that reaches them measure it.
  - **Tusks.** A turn-in is a station on a trip she makes anyway, and its pay is fixed, so it stops paying when her rate
    passes the pay a second of the station (the station's start to its done line in the log, run m6r18). Male: 229,993 in
    213.8 s, 3.87M an hour, levels 5 to 39 (level 39 earns 3.54M an hour, level 40 3.92M). Female: 106,080 in 84.1 s,
    4.54M, levels 1 to 41 (41 earns 4.12M, 44 4.87M). Crimsonback: 369,310 in 84.1 s, 15.81M, levels 12 to 60 (60 earns
    12.13M, 63 17.34M). Guard: 2,600,000 in 56.0 s and Armored: 3,640,000 in 54.8 s, 167M and 239M an hour, `auto` to the
    top of the run. The windows end at the last level whose measured cycle is under the tusk's rate; levels between two
    logged cycles are not measured. The other five (Goldenback, Liberator, Redeemer, Slave, Rampager) were not turned
    in during the run, so no station time is measured for them: `auto`, no window, until a round is.
  - **The Tusker Guard kill task: levels 40 to 57.** Round one (armed 2026-12-17T00:49:59Z, turned in 04:13:05Z, 3.39 h)
    earned 36.48M (39.08M of her total experience less the Guard tusk's 2.6M, the reward line 20.8M in it): 10.78M an
    hour, 2.2 to 2.8 times her rate at levels 40 to 46. It equals her rate at about level 58, so the window ends at 57
    (level 57 earns 9.57M an hour, level 59 12.74M). This is the one window that ends below the run's top: her rate
    climbs to the Armory's after it.
  - **Massein can start at 35 through 126.** At levels 35 through 44, after the home buff pass,
    the daily check reads the early hunt requirements from `massein-mosswart-kill-task.json`.
    She needs 170 current health, full appraised armour coverage and the configured chance to cast
    Lightning Bolt and Heal Self at V or better. Armor Self, Bludgeon Protection Self, Impenetrability
    and all seven banes must be at least V with 22 minutes left, including on the weakest piece.
    If a check fails she says why and checks again at home. The usual timer and settings still apply.
    From 45 the extra checks end. This changes eligibility and leaves the choice of errand to the ladder.
    With automatic dailies on, normal shopping checks every enabled early hunt even with `every_spell = off`.
    One level before each hunt opens (normally 34 for Massein), she plans the required bolt, Heal Self
    and all ten protections at the rank the hunt requires. She uses the usual cast and component checks.
    A reliable higher rank or a protection supplied by the buff bot counts. When the hunt needs V
    and Holtburg only sells IV, she goes straight to a seller of V on her next shopping trip.
    Earlier, `visit_scrolls = on` lets her add the required rank to a funded visit at the same seller and tier.
    The daily alone never calls her home. Disabled quests and quests on cooldown add no purchases.
    In the 2026-12-21 level-35 test, Dora selected Massein at 22:40:54 UTC, earned the last credit at
    23:01:35 and reached level 43 at 23:06:25. The 22 minutes cover that observed time to the last
    credit with just over a minute to spare. FightSim `packs --healed --healed-fights 2000` against
    six Mosswart Townsfolk (35389, seed 412) had no losses with 170 health on the refreshed level-35
    save from 08:23:13 UTC. The earlier 08:17:57 save with incomplete protections lost 690 trials.
    These are simulated pack fights and one live run.
    Massein pays 15M base experience. With about 1.2M from 40 kills, the trip beats 20.52M per hour
    if it takes under 47 minutes. Dora's older level-80 trip took 24.1 minutes from home to reward.
  - **Zahir's window remains 45 through 126.** The simulator used the upgraded level-45
    sheet for the journey to the Tabernacle and the upper elemental packs.
    Zahir pays 30M base experience. With about 2M from 25 kills the corresponding limit is 94 minutes.
    These estimates exclude bonuses. The task's `hunt_depth` keeps her within 18 metres below the
    Malignant Tabernacle entrance. She repeats the first 11 tour stops, with 12 credited spawns
    per full clear. The regular hunting route still includes the deeper floors.
    With dailies on or in report mode, `tools/climb.ps1` prepares the generated ground of an enabled
    kill task and passes the ready directory to the client. An explicit directory still has to contain the ground.
    Keeping Malignant Tabernacle out of automatic ordinary hunts does not prevent Zahir's task. A `never` entry
    excludes the ground from automatic preparation.
  - **Daily bolt shopping follows the hunt.** Outside an early hunt's special requirements, the
    creatures on the route determine the preferred bolt. Starting one level before the daily opens,
    a normal shopping trip checks that bolt the same way the departure check does. Both include
    Koji's buffs while he covers her. A higher rank she can cast at the planned chance counts,
    including VII and VIII learned from loot. For example, a reliable Force Bolt VI lets her
    leave for Zahir without buying Force Bolt V.
  - **Completed hunts can be turned in immediately.** A missing attack spell can delay taking
    a new hunt. Once the counter is complete or she holds the required items, it cannot delay
    collecting the reward. Orders and resumed quests check only the hunts still ahead.
    Travel safety, quest timers and the giver's confirmation still apply.
  - **Oorjit's daily is by command in Qwinnie's template.** She takes the Resonant Portal, speaks to Oorjit,
    kills 100 roaming wisps and returns on foot. The reward is 20% of the XP between levels at turn-in, capped at
    20M (ACE World v0.9.296, emote 57708). Level 50 opens the portal. See [Outdoor hunting](outdoor-hunting.md)
    for the route and orders.
  - **Rothe's daily: 40 to 126** (the owner, 2026-12-18). Its pay is 1.33 times the next level's
    experience, at most 5,000,000 (ACE `GrantLevelProportionalXp`; the server's 4% makes 5.2M), so it is capped from
    level 46 up. A round is worth the reward and the 25 Gladiators' 31,200 each: 5.98M from level 46, 2.0M at level 30.
    The Gladiator is the only kind on its ground, level 80 with 223 health, and hits for 10 at most. No gate stops a
    low level: the four town-network portals on the way carry no MinLevel or MaxLevel, and none of Rothe's emotes tests
    a level. The floor is the owner's 40. The lowest level proved is 32, where the climber trains Mana Conversion (untrained at 31, `fight-sim grow`): the
    simulator's `matchup 227 --her Qwinnie --build <qwinnie build> --build-level N` has her kill one in 3.8 s and six at
    once in 27.5 s at 32, dying and running out of mana in 0.0% of 2,000 fights. At 30 it is 4.4 s and 32.6 s with six
    running out of mana in 0.3%, at 25 four at once run her out of mana in 4.4% and at 20 even one does in 26%. The
    simulator keeps the saved sheet's spell book and gear at every level, so the low levels are read as a little kind.
    Dora's one round at level 80 (run rothe-daily-2) measured the arm (0.9 minutes), the hunt (12.2 minutes for 25
    kills, the cast part 2.4 s each) and the way home (2.5 minutes); the turn-in is taken as Massein's 56 seconds. The
    round is 16.5 minutes, and against her measured rate it pays 1.1M more than hunting at level 77, 3.5M at 55 and
    4.3M to 4.4M at 45 to 50: it beats her rate wherever her rate is under 21.7M an hour, and none measured reaches it. The Gladiators are level 80, so no rung's `target_margin` bands a
    kill task's hunt (a rung's margin is for its own ground; the quest names the kind): under the abode rung's 35 they
    would be skipped below level 45.
  - Each window controls when she may *start* a round. She finishes a round already in progress.
  This replaces the two rate rules that asked a later round to pay more an hour than her ground (the kill task's of
  2026-11-19 and the dailies' of 2026-12-09), measured over the run's whole history: both are gone.
- **The daily kill tasks** include Zahir's elementals, Corporal Massein's Mosswart Townsfolk,
  Lieutenant Rothe's Tumerok Gladiators, Oorjit's Crystalline Wisps and [Aidene's Iron Spined Chitticks](outdoor-hunting.md#aidenes-chittick-hunt).
  Qwinnie's sprint takes Aidene by order only. When enabled, Aidene opens at 53 with a live gear, buff and mixed group check before level 90. She takes enabled dailies again when their
  20-hour timers allow, when her level is in the
  band the simulator proved and her file's levels for the daily hold her level ("Repeats by level window"). A kind the simulator reads Deadly is
  never hunted. Her settings file's `daily_quests` decides them, and `--daily-quests` overrides it for a run
  ([session.md](session.md) section 115, "The daily kill tasks"). The owner turned them on for Qwinnie's climb without
  Dora's proof first (2026-12-09), so her file has `on`; the default stays off.
- **Diamond Scarabs are earned, never given up on** (the owner, 2026-12-10). Every ring spell burns them, and no shop
  sells them, so no shopping count covers them. Her settings file's `diamond_scarab_keep` (0 for now, the owner,
  2026-12-18) is how many she aims to hold. While she holds fewer, she hunts a Diamond Golem's heart and trades it
  to the Black Hill Trophy Smith for 3; a heart she holds is traded at her next home pass whatever she holds. At 0 she
  hunts none. A character built for a test is granted that many too. The scarab counts above never apply to them: no
  top-up, no stop in another town. A ring spell is left out of her pick while she holds fewer than it burns. It is a
  ladder errand from level 80, `diamond-heart-trade = auto` in her settings file ([session.md](session.md) section 222).
- **The owner changes the file in play, one line at a time** (the MCP's `set_setting`, the owner's role only). The
  line is written at once; she reads the file again at her next safe point, never in a fight.
- **The run's switches are hers too** (the owner, 2026-12-02). `stop_at_level` (`none` or a level) and
  `stop_after_minutes` (`none` or minutes) end the run; `loot` (`on` or `off`) is whether she loots; `buff_bot` (`on` or
  `off`) is whether she stops at the buff bot at home; `pick` decides who picks her ground among those the file allows:
  `file` (her main ground, then its alternates), `report` (the same, with the rating's would-switch logged) or `rating`
  (the rating may switch her among the grounds `auto` at her level). A new file keeps today's play: no stop, no loot,
  the buff bot, `file`. They are read when the game starts.
- **`now` runs a quest first** (the owner, 2026-12-02): a quest whose word is `now` is run once at the run's start, then
  it is `command`.
- **`gates = ignore` is the report mode too** (the owner, 2026-12-02): the rungs' gates, the grounds' approach checks and
  the vitae burn are read and logged and hold nothing.
- **Her window, her UI scale and her graphics are in `[Display]`** (the owner, 2026-12-02), one value per system:
  `pc_window` and `mac_window` (`WxH` or `fullscreen`), `pc_ui_scale` and `mac_ui_scale` (a whole number: 1 is what the
  800x600 rule gives at 1920x1080, 2 a Retina screen's own scale), and `graphics` (`high` or `default`) for both. A new
  file: 1920x1080 on a PC, the whole screen on a Mac, scales 1 and 2, `high`. The launchers set the window and the
  scale as the game starts; the game sets the graphics through its own preferences. A launcher's own switch wins for
  that run and is logged.
- **Another file by name** (the owner, 2026-12-02): `--settings=<name>` (the launchers' `-Settings`) reads
  `Autopilot-<name>.ini` in place of her own.
- **The file replaces these options:** `--rating-pick-never` and `--autopilot-hold-grounds` hand over to the ground's
  word, `--autopilot-ladder-quests` and `--autopilot-start-quest` to the quest's, `--autopilot-level`,
  `--autopilot-minutes`, `--fight-loot`, `--autopilot-buff-bot` and `--rating-in-play` to the switches, and
  `--autopilot-rung-holds` to `gates`. `--rating-pick-never` and `--autopilot-rung-holds` are gone; the others are kept
  one release as overrides that win for the run when given and are logged (an order still reads a quest's `off`).

## Moving

- **Move with purpose** (M5 D47). Every walk has a named reason, logged when it starts. With none, she holds where
  the next respawn is due. What she sees updates what she believes: a spawn spot in view with no creature is empty.
- **The Facility Hub gem saves the two hops** (2026-12-13, the owner; `--hub-gem`, on by default; session.md section 75).
  Where a way out would reach the Facility Hub by portals and she holds the Facility Hub Portal Gem with its 30 s
  cooldown clear, the planner uses the gem when its measured cost is lower than the portals'. A failed use falls back
  to the portals' route once. `--hub-gem off` is the old route.
- **A walk must be worth it** (2026-11-22; `--fight-walk-worth`, on by default; session.md section 195). A tour walk
  goes only when its kill comes sooner than the next respawn she can reach without walking.
- **One level early before the walk out** (2026-11-25; session.md section 195.1, `m6-errand-next-level`). Before she
  walks out from home, a ladder errand whose band opens at her next level is taken now when the quest's own level range
  already admits her, so she does not walk out, level, and walk home again for it. Away from home the band holds.
- **The next rung first** (2026-12-10; session.md section 195.4, `m6-gate-first`, `--autopilot-gate-first`, off until her
  proof). Two rules, for every rung and every gate. (1) At home, between stations, when the next rung's gate is held only
  by spells she can learn and the purse pays them after she sells what she carries (the sell rule first), she buys and
  reads the gate's scrolls there and then, before any ladder errand, and the gate is read again; a gate that also wants
  its spells cast is met by her buff pass before the rung change. (2) A ladder errand runs only while she cannot enter
  the next rung: her level is under its band, or its gate is still held after rule 1. With the next rung open the errand
  is skipped, with its reason logged, and she changes rung; a skipped errand whose window is still open runs later if she
  is held again.

  The band's lower level holds no one (the owner, 2026-12-10): the rung after her band's is taken as soon as its gate
  passes and her War Magic passes the ahead-of-band strength check (D135), and while its gate is shut the gate's scrolls
  are bought by rule 1 below the band's first level. Only the world's facts still bar a rung (its entry portal's level).
- **Out of a dungeon by `/lifestone`** (the owner, 2026-12-10; session.md section 80, `--quest-exit-recall`, off until
  her proof). When a quest's items are all collected in a dungeon and its next place is outside, she uses retail's
  `@lifestone` (GameAction 0x0063; ACE `Player.HandleActionTeleToLifestone`) instead of walking to the dungeon's exit
  portal, when that is faster: the straight line to the portal and the walk from its arrival to the place, against
  ACE's recall delay (the LifestoneRecall motion's length) and the walk from her bound lifestone to the place. Both
  times and the choice are logged. A refused or missed recall is followed by the walk out. A quest file with
  `needs_exit` true always walks out.
- **Walking that looks bad is a defect**, even when it arrives. A swinging or oscillating camera stops the run.
  Steering is proved offline on the headless walker before any live run.
- **Being surrounded is fine for a mage** (M5 D94). She fights where she stands and then resumes the walk.
- **One fight-back cap for the walk and the stop** (the owner, 2026-12-08, M6 R7; `fight_back_cap` in her settings file,
  `none` until her proof; session.md section 220). How many times attackers may stop a walk, or a stop in town such as
  the recharge before a portal, each time fought back, before it gives up. A number is one cap for every walk and every
  stop alike; `none` keeps each its own (8 on a walk whose distance to its goal is not read, 3 at a stop).
- **Travel legs** (M6 D137; amended 2026-11-22; session.md section 196). She runs past what she can outpace. She
  fights an attacker that keeps pace and keeps hitting, or one in her way. Creatures that will catch her anyway, and
  whose race she wins, are fought as they come. She leaves only when the race reads lost.
- **Recovery during a crossing.** She keeps a wounded pull target in spell range while its chase motion
  catches up. When she can safely run past ranged fire, she postpones an optional refill until a lull
  if she has at least 90% health, 80% mana and 50% stamina. Required mana for the crossing still comes first.
- **Wake reach on the way** (2026-11-22; M6 D145; `--travel-aggro`, pull by default; session.md section 200). On a
  travel leg or a quest walk she works out, from the world database, where each sleeping creature on the route would
  wake on her, and keeps out of every one she can. A group the route cannot keep out of is judged by the survival
  race with all of it on her. One she wins, she pulls on purpose with her bolt from a spot she picks. One she does not,
  she walks round, or takes in pieces from its edge. Only when none of these works does the travel legs' rule above
  stand. Waiting never clears the way: a sleeping creature never moves. Each group is walked round once a leg, whatever
  groups came before it.
- **A group she cannot take is a wall** (a proposal, `--walk-losing-group=wall`, off until her proof; session.md section
  200.6, "The wall"; not yet ruled by the owner). A group too many for her at once is never run past: the walk goes
  round it as round a wall, and with no way round she turns back by the leg's retreat.
- **One verdict for a group, chasing or asleep** (a proposal, `--walk-group=on`, off until her proof; session.md section
  196.1, "A creature of a group"; not yet ruled by the owner). A creature chasing her brings its kin with it. When the
  group it belongs to is more than she takes at once, she never stands to fight that one alone as it comes: the group
  is answered as the wake reach answers it ahead of her. She walks round it, once a group; with no way round she turns
  back where a group she cannot take is a wall, and otherwise runs on.
- **Into a portal under 50 m** (the owner, 2026-12-07; `--walk-portal-run`, on by default since Dora's proof;
  session.md section 196.6). On a walk that ends at a portal she uses next, when the way left on the walk's route is
  under 50 m, she runs on into the portal instead of stopping to fight what chases or attacks her: none follows her
  through it. The safety lines, the vitals guard's race and the retreat still stand.
- **Koji's portals** (the owner, 2026-12-10; `koji_portals` in her settings file, `--koji-portals` for one run, off
  until her proof; session.md section 75, "Koji's portals"). The buff bot holds two portals, one to his left and one to
  his right. A ground whose file names one of them (`way_in: koji-left` or `koji-right`) is reached from Holtburg by
  that portal: she walks to him, asks for it by its side, waits for his gateway, walks in and checks she arrived where
  the ground's way goes on. A refusal, or no answer, gateway or teleport in time, gets one more ask; then she walks the
  ground's own way. The rule is the way out's alone, so the ladder's hunt, an order, a quest's step and a trip ask alike.
  Dora may use his portals, and her run with the option on is the proof (the owner, 2026-12-10).
- **Pressure plates** (the owner, 2026-11-14). She keeps off every plate, and jumps one that blocks the way.
- **A priced plate crossing** (a proposal, `--plate-crossing=priced` or `plate_crossing = priced` in her file, off by default; session.md section 217.4,
  "Plate crossings"; not yet ruled by the owner). Where no way keeps off a plate and no jump goes over it, she may walk
  over it on purpose when its worst touch is small: every spell it casts landing at its most, a critical included, after
  her resistances. Small means under the trivial cutoff of her maximum health (5%, M6 D146 ruling 1), or healed by her
  own health back while she runs before the trap can fire again. She takes the crossing only when no other way exists,
  and says the plate, the harm and the verdict before she reaches it. Until her proof flips the default, every plate
  stays a wall.
- **Leave by recall past a plate** (the owner, 2026-12-05; `--leave-by-recall=on` or `leave_by_recall = on` in her file, off until her proof; session.md
  section 217.4, "Leaving by recall"). A dungeon whose only plate trouble is the walk back to its entrance may be
  hunted: she leaves it by Lifestone Recall and never walks over the plate.
- **No loot on travel legs** (2026-11-22; log tag `m6-travel-no-loot`).
- **Heal to full before walking on** (2026-11-24; session.md section 123, rule d). After a fight on a travel leg, in the
  lull, she heals to full with Heal Self before she walks on, beside topping off her mana and stamina.
- **Run speed is weighed by walking time** (2026-11-23; session.md section 67). Run, and Quickness through Run, are
  worth the walking minutes an hour a rank saves her. Those minutes are measured from her own record and ACE's run-rate
  formula. The spend buys a rank while those minutes, hunted at her measured experience an hour, bring more than the
  same experience would bring her kills through the magic skills. Quickness keeps the 10% attribute cap.
- **The corpse trip** starts with full vitals. Like every walk it runs past trivial creatures and never past one that is
  not (the owner, 2026-12-08, M6 R3; D146 ruling 1), and she kills what is within reach of the corpse before looting.

## Runs and reviews

- **Long runs loot** (`--fight-loot=on`; M5 D155). The option's default, and the gate's journeys, stay off.
- **Long runs log everything** (CLAUDE.md, "Quality").
- **The villa and the Atlan wand are part of the run** (2026-11-23; session.md section 213). A run that names them
  (`--autopilot-finish`) gets them even when that is not efficient. Its level stop waits until the wand is done and
  the house is hers. For a swordsman the Atlan Sword stands in the wand's place. Neither is ever dropped for having
  failed or for being slow. Under the stop level's hold she works them: a step that can start takes her home at the
  next lull, and while they wait she hunts. A kill task whose kills are complete is worked the same way. A held trophy
  alone holds nothing: the stop's way home hands it in. Only a goal the stop level puts out of reach is left undone,
  and the run says so at its start. A stop request and a time limit stop the run as always. With no goal named the
  level stops it at once.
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
  ground she gave up because the race was lost, and for any ground that fails her (the rule above). After a death she does not go back while the death's weakness is
  still on her. A ground the launch holds stays held.
- **Reviewing a run** (2026-11-22). Wastes are ranked by minutes lost: town trips, standing still, wasted casts (a
  dead target, a fizzle), waiting, spinning. Burden is not one of them.
- **Reporting her state.** A report that she is safe, or in a lull, is checked against the damage lines for that
  moment first. The log's own verdict is not passed on unchecked.
- **Reading a fight log.** The game prints "1 point" in the singular, and prints no damage line for a killing blow.
- **The owner's retail memories are general.** A recollection of how retail was is never pinned to one dungeon, trap
  or creature unless the owner named it. Where ACE's data has a gap, it stays as ACE has it until there is evidence.
