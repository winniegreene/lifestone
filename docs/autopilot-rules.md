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
- **Supplies in a fight-back** (2026-11-26; session.md section 111, "The keeper rule"). A fight-back still reads her
  supplies. A line under its stop line sends her home at once by Lifestone Recall. A trip she owes (she was leaving for
  one, or a line is under its trip line) waits for a lull at most 45 s, then she recalls home. Either way she leaves only
  while the recall can be paid; otherwise she fights on and goes at the lull.
- **A lull means no hits** (2026-11-15). A lull is no damage notice from any creature inside the window, whatever
  list the creature is on. A creature she left that hits her again is fought. Every "lull" or "no attacker" log line
  names the last hit heard. One read answers it for the trip and the keeper alike (session.md section 111): a trip
  leaves in the lull, and her rest, buffs and stations before it are not stopped by a creature that only stands near.
  A hit stops them; she fights back, and goes on at the next lull.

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
  time, not stock, so fights are compared in all-in seconds a kill. Under the vitals policy (the climber) the policy
  alone decides each fill in a fight, Revitalize Self included: after it chooses the bolt she casts the bolt, and the
  refill goes only when the policy hands the step to the mana order (2026-12-07; session.md section 119).
- **Her mana dance in a fight is Revitalize Self, then Stamina to Mana Self** (the owner's restatement, 2026-12-08).
  She keeps her stamina up with Revitalize Self so her mana never runs dry: when her mana runs short and her stamina is
  too low for a press, she casts Revitalize Self, and the press follows. Under the vitals policy the policy casts the
  Revitalize itself, only when its whole roll fits the stamina she is missing (session.md section 119).
- **Choices are made at cast time** from her live skills and vitals (which drain level, a bolt or a vulnerability
  first), never fixed when the character is built.
- **The vulnerability matches the bolt** (2026-11-26; session.md section 56, "The opener"). Each element has its own
  vulnerability spell, and only the one of the bolt she will cast next is scored: Lightning Vulnerability before a
  lightning bolt, Acid before acid, and so on. A bolt whose element is not read gets none.
- **Low health in a fight.** She drains an attacker when the drain heals more a second than Heal Self, and casts Heal
  Self otherwise. The choice comes from the spell data, her skill and the target's known health.
- **She answers every attacker** (M5 D88), even a creature the ground marks as avoided. Travel legs are the one
  exception (see "Moving").
- **A line before every bolt** (2026-11-23; session.md section 215). Off a mapped ground (travel, a quest's walk and
  kill, the pull on a walk) she checks her line before each War Magic bolt. With none, she steps once to a spot that
  has one; with no such spot near, she walks toward the target, round the wall and through its doorway, until her
  bolt has a line (2026-11-26). Still none, she pays for no bolt and Life Magic takes the target.
- **The aggro-aware walk is for outdoors** (2026-11-23; session.md section 200.6). Indoors she runs to where she is
  going and fights only what attacks her: no pull and no reroute round a group asleep on the way. A hostile that
  blocks her only way and a quest's hunt, both below, are the two exceptions.
- **She fights a hostile that blocks her only way** (2026-11-25; session.md section 80, "A hostile in the lane"). When
  a living hostile creature stands where her walk cannot go round, indoors or out, she fights it even if it has not
  attacked her, then walks the same way again. Each creature is fought once a walk. A peaceful NPC in the way is never
  fought: she waits for it or steps aside.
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
  wins may pull her back a few metres without ending the trip. A quest walk's stops, her own pulls among them, are
  judged the same way and not by their count.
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
- **A lost focus is replaced** (2026-11-25; session.md, "The foci audit"). Her War and Life foci leave the pack
  only when something major has happened (a death's drop, a sale). The moment she finds one missing, at the start or
  in a fight, she goes home by Lifestone Recall (under fire, the urgent recall) and buys it back there; the trip's end
  checks that it is in the pack. If it cannot be replaced (no seller, too little coin after the trip's sale, or the
  trip failed), the replacement is set aside for one buff cycle and she plays on without that school's spells (she
  buys no components for it: "Components: Prismatic Tapers and scarabs only"); after the cycle she tries again.
- **A run never ends for doing badly** (2026-11-25; session.md section 213.4). Only the owner's stop, the time limit,
  the goal level, or the game being unable to go on (out of the world with every reconnect failed, a state the code
  has no way out of) ends it. Every other failure sets its objective aside for one buff cycle: a second retreat from
  one ground in a cycle sets the ground aside and the ladder picks another, whether or not the ground records its
  approach; a town trip that failed twice, or on a stop of its own, is given up for the cycle; buffs the bot and her
  own casts could not land are named and she goes on without them, at home or in a trip; a caster she cannot buy is
  named and she goes on with what she holds; a refused training at a level-up is tried again after the cycle. The
  third death stays the owner's stop. `AutopilotStopCatalogTests` lists every failure stop with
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
  plain top hit; its critical's chance is in its average. A trip out that retreats is tried once more; the second
  retreat in one buff cycle sets that ground aside (session.md section 213.4).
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
  2026-11-24: it was "she never sits or lies down to recharge" at every level.)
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
  the plan's own level is still bought. Each level of a drain or a heal is a tool of its own and is bought for itself.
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
- **A Mastery before a roll** (2026-11-23; session.md section 213). Before a recipe's roll she casts the strongest
  Mastery Self of the roll's skill that she knows, and her chance is weighed with it counted.
- **Alchemy** (M6 D136; confirmed 2026-11-22). Her level-up credits bank. She trains Alchemy from them only when a job
  she takes needs it (the Atlan wand is the first). It is never trained at creation and never granted.
- **Lockpick** (2026-11-27; session.md section 80, "A skill, a lock, a lever and a deadline"). She trains Lockpick only
  at the start of an ordered quest that needs it (the file's `needs_skill`), and raises it with her unspent experience to
  the level the file asks. Her credit order and her level-up spend never train or raise it, not even by the every-skill
  floor. When her credits or experience fall short, the order is refused and nothing is spent.
- **Downgrading a skill** (2026-11-27; session.md section 80, "Downgrading a skill"). She lowers a skill one step
  (specialized to trained, or trained to untrained) only when ordered by name (`downgrade-<skill>`), at the Temple of
  Forgetfulness. The Lockpick order never does it for her: short of credits it only refuses. A downgrade is refused,
  with nothing spent, when the skill is untrained, when the game keeps it trained, when an augmentation holds it
  specialized, when a quest she may still run needs it, when she wields something that needs it, and when the
  warden has no gem for her that week. After a downgrade her climb goes on as before (2026-11-27): her credit order
  may train the skill again when credits allow, and her experience spend may buy back ranks in any skill still
  trained. Nothing re-specializes.
- **Lady Aerfalle on demand** (2026-11-27; session.md section 218). She runs the Lady Aerfalle quest only when ordered
  (an order, the menu, a start quest), never on her own climb. The easy version is the one written; the hard and uber
  versions come later as their own orders. Its Lockpick follows the Lockpick rule above, and a downgrade afterwards is
  a separate order.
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
  later stop of the same trip (the buy-back after the buff bot, a ground her new spells opened) buys and sells nothing,
  so she never walks back to a shop to sell again.
- **A hunt's stock** (2026-11-26; session.md section 131, "The hunt's stock"). Before a ladder errand hunts for an
  item that drops by chance (the Atlan wand's 16 Pyreal Motes is the first), she brings enough Prismatic Tapers to
  nearly guarantee the whole count in one hunt: a chance of 0.99. The trip before the errand buys the tapers to their
  trip line plus what that hunt burns, in place of the 75 minutes of her use. At home and short of it, a trip buys
  first. Her load line and her purse's own rules cap the buy; a capped buy is named in the log with the chance it
  leaves her.

## Gear and supplies

The mechanics are in [pack-rules.md](pack-rules.md).

The first five rules are the gear redesign of 2026-12-06. Each is behind its own option, off by default, and applies
with that option on until Dora's proof flips the default. Each option needs the one before it. A rule marked "with
`--option` on, superseded by" another still stands while that option is off.

- **One score for an outfit** (2026-12-06; [rating.md](rating.md) section 12; `--outfit-score`). Her gear is ranked
  by one number: her experience an hour on the ground she goes to, all in with her heals, on her sheet in that outfit.
  Survival is a floor: an outfit qualifies when at most 1 fight in 100 at the ground's pack is not won
  (`GroundPickRule.DeathBar`). Among the outfits that qualify, the highest rate wins.
- **Whole outfits, the robe one candidate** (2026-12-06; [rating.md](rating.md) section 13; `--outfit-search`). At
  each town visit she plans whole outfits, armour, jewellery and wards together, over everything she owns wherever it
  is: worn, her packs, the buff bot's bank and the villa. The robe is one piece among the rest, with no rule of its
  own. She plans an outfit for the ground she sets off for, one for each of her next two grounds, and one for the
  Arcane Lore she reaches within 10 levels (`OutfitSearch.ReachLevels`). She wears the outfit for her ground now when
  it beats what she wears by more than the swap margin.
- **Outdoors, her best all-around outfit** (2026-12-07; [rating.md](rating.md) section 15; `--outfit-outdoor`, off
  until Dora's proof). An outdoor ground has no map to fit an outfit to, so she wears the outfit that does best across
  the dungeon grounds of her ladder at that ground's place and the two places after it: it must survive each of them, and among those that do, the best rate
  over all of them wins, each ground's change counted alike.
- **An empty slot takes any lit magic piece** (2026-12-07; [rating.md](rating.md) section 13, "Her empty places"; on
  with `--outfit-search`). A ring, bracelet, necklace, trinket or free underwear place she has nothing in takes a
  piece lit now with a spell, a Minor cantrip as much as a Major, as long as her score does not drop: a tie is enough,
  and the strongest lines go first. The swap margin is only for replacing something she already wears.
- **She keeps what a planned outfit or job uses** (2026-12-06; [rating.md](rating.md) section 14; `--gear-keep`). A
  piece is kept when one of her planned outfits wears it, or when it is the one utility piece for a line a planned job
  names (the Atlan wand's Alchemy). Pins, an order's keep and quest materials are kept as before. The rest is sold.
  Until the owner has read one whole list of what it would sell, the keep only reports (its default is report), while
  the one score and the whole-outfit search act (on by default since Dora's proof, 2026-12-07). Superseded by "Her
  gear store is trimmed by score".
  Wards count: one for each damage type her planned grounds' casters throw. A ward is kept when the outfit planned for
  such a ground wears it.
- **Her gear store is trimmed by score** (2026-12-07; [rating.md](rating.md) section 14, "The fill target" and "The
  balance"; `--gear-keep`). At each stop at the buff bot, she lets go the lowest-scored pieces she keeps there until
  his bank is 80% full or less (`GearKeep.BankFillTarget`), as his slots read at the stop. A piece an outfit she plans
  wears, for now, her next grounds or the lore she reaches, is never let go for this. The pieces she keeps are spread
  over the body's slots and the kinds of piece, so the bank never fills with one slot: a second spare of one slot goes
  before a first spare of another. Every piece let go is written to the stop's discard list, which the owner reads
  after the run, not before. The keep's default stays report until a run proves the trim acting.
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
  12, "The health key"; `--outfit-armour`, off by default until Dora's proof; it needs `--outfit-search`). Reaching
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
  holds both trained. A Minor cantrip keeps nothing: such a piece is plain loot, judged by its value like any other.
  A kept piece is kept even while her Arcane Lore cannot light it; a piece whose activation needs a skill she lacks is
  kept too, but she wears the best piece that works for her. A defence skill is the exception (next line). With
  `--gear-keep` on, superseded by "She keeps what a planned outfit or job uses" and "A piece that can never light for
  her is sold". With `--outfit-search` on, its "a Minor cantrip keeps nothing" is superseded for a piece a planned
  outfit wears by "The sale never sells what a planned outfit wears".
- **A kept cantrip piece outranks plain loot** (2026-11-25; session.md section 145.4). No floor (the value per
  burden, the loot table's, the opening's) leaves such a piece, and no room drop drops one for plain loot. When room
  runs out, the plain loot goes first, then the kept cantrip piece of the lowest grade by her cantrip judgement.
- **She picks up only what she keeps** (2026-11-25; [loot-table.md](loot-table.md), "The rule"). The loot table's
  floor is in force from a cycle's first corpse: until the cycle reads its own corpse rate, it uses the rate her last
  cycle on the ground read, kept between sessions, or on a ground she has no rate for, the lowest rate she read on any.
- **No more mana stones than the kit keeps** (2026-11-26; session.md section 56, "the kit's stones"). She picks up a
  mana stone only while she holds fewer than the kit's 4. Past that a stone is left on the corpse whatever its value;
  a quest's want is the one exception.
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
- **Foci first** (2026-11-20). A missing focus of a trained school heads the trip's list. Single components are sold
  only once all four foci are held.
- **Consumables are sized to about 75 minutes** of measured use, and to her carrying capacity, so that town trips
  fall about once an hour and loot has room (2026-11-19). A hunt's stock is the exception ("A hunt's stock", above).
  For Prismatic Tapers on a generated ground this sizing is replaced by "Tapers" (next line).
- **Tapers** (2026-11-27; session.md section 217.1; `AutoKit`). She loads up on Prismatic Tapers and goes to town for
  them only when she is nearly out: under 25. Coming home with hundreds left is wrong. Her bolts are not capped.
  - **With the buff bot** she keeps 750. What ends a hunt is the bot: she goes home when its buffs on her run out,
    and tapers are never the reason to come home earlier.
  - **The cut-over** is when she can cast on herself, at level VII, three quarters of the lines the bot casts on her.
    The lines she cannot cast at VII she casts at VI.
  - **After the cut-over** she buffs herself, keeps 1,500 and stays out until the tapers are nearly gone, under 25.
  - **A hunt until her tapers run low** (2026-11-28): she leaves town with the full keep and the hunt ends when she
    holds under 25.
    As the tapers burn, the burden they free fills with loot worth selling.
  - **Later** the two keeps and the trip line become a setting of the player's (`TODO(taper-line-player-setting)`).
  - **Every ground** (2026-11-28): the run plays this line on every ground, the hand dungeons and the generated ones,
    by the cut-over option, on by default ("The cut-over from the buff bot", below). A generated ground's own file
    still writes the line with the bot (`TODO(auto-ground-kit-cut-over)`); the run's line replaces it.
- **Components: Prismatic Tapers and scarabs only** (2026-11-30). She never buys coloured tapers, herbs, powders,
  potions or talismans, the components only a spell cast without its school's focus burns. A school whose focus she
  does not hold yet goes uncast until she buys the focus ("Foci first"); the buff bot covers its buffs meanwhile.
  Scarabs (and chorizite) stay: this server requires components, and every spell cast with a focus still needs its
  scarab in her pack (ACE `SpellFormula.GetFociFormula`). (Supersedes "A school without its focus is supplied for the
  stretch", 2026-11-25.)
- **Fifty of every scarab** (2026-11-24; session.md section 194; `ScarabStock`). Scarabs weigh little and burn slowly,
  so of every scarab her book burns she carries 50, as the purse allows. Every shop she visits tops them back up to 50,
  at home and at a stop on the way out, whenever she is under it, so they never run short. A line that keeps more keeps
  more. Being under 50 calls no trip of its own and no stop away from home (next rule but one), and the pack budget
  never cuts them. The top-up comes after the wares before it
  (the Prismatic Tapers and the drinks first); when the money runs short she buys what it pays and goes on. The Platinum
  Scarab keeps its own rule (next line), and a scarab her book does not burn is not stocked.
- **She carries a lot of Platinum Scarabs** (2026-11-23; session.md section 69). They pay the buff bot's fee and are the
  component of her level VII spells. She keeps 100, and 250 while that is easily affordable: while her spare money (her
  coin and trade notes above the coin floor and every reserve, the villa's money among them) covers the 150 more twice
  over. At Uziz's 15,500 each that is 4,650,000. She does not buy them all at once: each visit to Uziz's archmage buys
  one lot of at most 25, about six hours of the bot's rounds, so she reaches the keep over many visits. A lot is bought
  whenever she stops at his counter, and when she holds under an hour of the bot's fees the stop at the bot goes there
  first. A buy never spends the villa's money.
- **A town stop away from home is made for a line that is low** (2026-12-06; session.md sections 56 and 194;
  `--autopilot-light-town-stock`, on by default). A stop in another town, through a portal and back (Uziz's archmage for
  the scarabs, Dryreach's healer for the tinctures), is made only for a line under its trip line. Once she makes it,
  every line of that seller under its keep is topped up while she is there. A line that is only under its keep is
  topped up at a seller she is visiting anyway, never by a detour of its own. The log names each line skipped, with
  its count, its trip line and its keep. The same goes for her coin: she changes it into trade notes at the counter of
  the note seller her shopping walk already visits, keeping as coin what the rest of the trip will spend, and walks back
  to that seller at the trip's end only when the notes would still free a pack slot.
- **Mana Scarabs go on her shopping list** (2026-11-24; session.md section 194). Every level VIII spell burns one.
  She lists them only while her book holds a spell that burns them, at the scarab stock's 50 (Fifty of every scarab,
  above). (Amended 2026-11-24: it was two casts of each line that burns them.) Her home sells none, so the list names the cheapest seller away from home that a trip reaches. No
  such trip exists yet: the one seller without a gate is Gilly in Candeth Keep, which none of her routes reach. Until
  one does, each visit home says so as a warning, and her level VIII lines cast level VII.
- **Potions** are supplies only until the stamina dance covers her mana, and are dropped then (2026-11-19). While
  they are dropped she loots no drinks, and a drink she does not drink is never looted to sell (2026-11-22;
  session.md section 191).
- **Blackmoor's Favor** stays active: used at home, never dropped or sold.
- **Weight is fine** (2026-11-22). Burden over 100% is not a fault, and the load line is never lowered. Loot left
  behind for want of a free slot is the real cost.
- **She sells at every town visit** (2026-12-07; session.md section 149, "The town stop's sale"). Whenever she stands
  in her home town anyway (after a recall, an errand's return, a death, a move home, or at the start), she sells what a
  trip's sale would sell before she heads out, at the vendors of that town that buy it, once a stay. Nothing is added
  for it: no recall, hop or trip, no vendor in another town, and no walk to a vendor that buys nothing she would sell.
  The ground's burden line is only the limit of what she picks up while she hunts; it never holds back a sale in town.
  On by default (`--autopilot-town-sale`) since Dora's runs proved it.
- **Side packs.** She buys them and uses them.
- **The last Sack becomes a Pack** (2026-11-25; session.md section 53, "The sack's swap"). With all four foci held her
  spells burn Prismatic Tapers and scarabs only, so she needs far fewer components. From then on, at a town stop she
  replaces the last Sack among her side packs with a Pack, the same backpack as her other packs. When no home shop
  sells one, she cannot pay for it, or her pack has no room to empty the Sack, the swap is set aside for one buff
  cycle and the trip goes on.
- **The side column** (2026-11-25; session.md section 53, "The side column"). Her four foci sit at the top, her packs
  below them, and the lowest pack holds her pieces with major cantrips. She puts the column back in this order
  whenever it has drifted: after a purchase, a death or a reconnect.
- **Packs, then a villa** (2026-11-15; session.md sections 117 and 118). The finds she keeps go into a villa's storage
  chests once her packs are full. She buys the villa with her own money.
- **The villa waits for level 50** (2026-11-24; `VillaSchedule.FromLevel`). Under level 50, with no house owned, no villa
  step runs: no Crude Lockpick, no writ stones, no purchase. A house she already owns keeps its rent and storage at
  any level.
- **Quest materials stay with her** (2026-11-23; session.md section 117). Quest materials never go into storage, and
  any found there come back: an item a quest she may still run uses stays in her packs, and before such a quest's
  errand she fetches what the villa's chests hold of it, so what she counts is all she has. (Amended 2026-11-25: nor
  does the sale offer one or drop it at home, while a quest she may still run uses it; [pack-rules.md](pack-rules.md),
  `quest-item`.)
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
  With `--gear-keep` on, superseded by "She keeps what a planned outfit or job uses".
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
`--autopilot-self-buff-cutover`, on by default since 2026-11-28: the taper rule holds on every ground, the hand
dungeons too. `off` is the play before it; `report` logs the judge and changes nothing; `on` plays these rulings.

- **The bot's buffs are the hard line until she can cast them herself.** While she works with the bot, she comes home
  when its buffs run out, as before.
- **The cut-over.** Once she can cast on herself 75% of the bot's buff lines at level VII, at the buff bar, on her own
  skills (her own buffs counted, the bot's not), that is close enough. From then on she stays out until she is low on
  Prismatic Tapers, and buffs herself: a line she cannot cast at VII she casts at the highest level she can. If she
  loses the ability (a drained skill, a lost spell), she works with the bot again.
- **The pick moment.** Her buff cycle is the moment for this decision: she is freshly buffed and standing still.
- **Prismatic Tapers.** With all four foci held: keep 750 and go to town under 25 while she works with the bot; keep
  1,500 and go to town under 25 once she buffs herself. She never goes to town for tapers while she holds more than 50.
  No pack budget cuts these keeps, and her bolts are never capped below what she can cast. The player will set these
  figures later; for now they are fixed.
- **Not yet:** as tapers burn, the freed burden fills with loot to sell, and she leaves town loaded after banking and
  selling. Not built; there is no 99% load.

## Picking a dungeon

The owner's rulings of 2026-11-27, amended 2026-11-30 (M6 D146). `GroundPickRule` holds them, and `RatedSwitch` acts
on them with `--rating-in-play=on` ([rating.md](rating.md), "In play").

- **The ladder is her known path, and she may leave it by herself** (2026-11-27, amended 2026-11-30 by M6 D146).
  When she sets off from town she may switch, with no order, to any ground the rating rates for her, hand-written
  or made by the solver. (It was: a ground the solver made is reached by a hunt order only.)
- **She picks only when setting off from town, or when told to switch.**
- **She switches only for 20% or more experience an hour** above the ground she would otherwise set off for
  (`GroundPickRule.LeaveGain`), **and only to a ground the rating says she survives**, rated strict
  ("Survival is rated strict").
- **Her current ground is the one she would otherwise set off for** (the owner, 2026-11-30). While she is on a
  ground she switched to, the margin is weighed against her own rung's ground, and against the new rung's ground
  once her level opens one. She stays for as long as the ground is still the rating's pick by the margin, and goes
  back to her own ground at a departure from town when it is not.
- **The standing holds bind her own switch** (the owner, 2026-11-30): a ground whose ladder gate is shut (M6 D93), a
  ground set aside for a buff cycle, and a ground the launch holds are never switched to. Where the gates are read
  and reported only (the settings file's `gates = ignore`), they hold her switch no more than her own rung.
- **An order outranks her own pick.** A `hunt` order takes the place of her switch, and still sends her whatever the
  rating says ("An order may risk her").
- **The pick's sums are made at her buff cycle,** on her live sheet, never on the render thread. The run's start in
  town is such a moment (the owner, 2026-11-30): her first departure waits for that pick, for a bounded time
  ([rating.md](rating.md), "The start pick").

## Her settings file

The owner's rulings of 2026-12-01 (M6 D148). The file is [session.md](session.md) section 220. In play its grounds'
words and level ranges decide where she hunts, its settings act as below, its items' DROP words drop what she
carries, and its quests' words decide which quests she runs by herself or by an order.

- **One file per character, in words.** Where she hunts and what she carries are set in her own
  `Autopilot-<character>.ini`, by words, never by numbers but for a count. A line the client cannot read is named in
  its log with its number and kept out; its setting keeps its default.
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
- **`leave_after_retreats = N`:** after N retreats from one ground in a session she gives it up for that session: an
  order to hunt there ends, and her ladder skips it for the rung's next ground or the rung below. 0 means she never
  gives up (today's behaviour).
- **Qwinnie's ladder runs to 126** (M6 D149): her first file is the committed ladder's ground ranges to 126, with no
  level stop and looting on, written by her climb launcher when she has none.
- **A ground new to the catalog is written as `command`** at the start's save; nothing is saved in a fight.
- **Quests by word or by level** (the owner, 2026-12-02). Each quest, kill task or trophy turn-in has one line in `[Quests]`, by its key:
  `off`: nothing runs it, not her own pick, not a menu row, not an order. `command`: only an order from the keyboard or the MCP. `auto`:
  she runs it by herself whenever its own rules (its level band, its gate, its timer) allow. A level (`atlan-wand = 65`): `auto` from that
  level up; a range `<from>-<to>`: `auto` between them; `command` outside them. A new file keeps today's play: the ladder errands and the
  trophy turn-ins `auto`, the kill tasks and the on-demand quests `command`. The first levels' quests (the Training Academy, the
  Pathwarden chest) are the ladder's, not the file's. A trial is a ground, so its ground's word decides it. Qwinnie's file has
  `tusker-guard-kill-task = auto` and `atlan-wand = 65`. A kill task round she has started is finished whatever its word now.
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
- **A walk must be worth it** (2026-11-22; `--fight-walk-worth`, on by default; session.md section 195). A tour walk
  goes only when its kill comes sooner than the next respawn she can reach without walking.
- **One level early before the walk out** (2026-11-25; session.md section 195.1, `m6-errand-next-level`). Before she
  walks out from home, a ladder errand whose band opens at her next level is taken now when the quest's own level range
  already admits her, so she does not walk out, level, and walk home again for it. Away from home the band holds.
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
- **Pressure plates** (the owner, 2026-11-14). She keeps off every plate, and jumps one that blocks the way.
- **A priced plate crossing** (a proposal, `--plate-crossing=priced`, off by default; session.md section 217.4,
  "Plate crossings"; not yet ruled by the owner). Where no way keeps off a plate and no jump goes over it, she may walk
  over it on purpose when its worst touch is small: every spell it casts landing at its most, a critical included, after
  her resistances. Small means under the trivial cutoff of her maximum health (5%, M6 D146 ruling 1), or healed by her
  own health back while she runs before the trap can fire again. She takes the crossing only when no other way exists,
  and says the plate, the harm and the verdict before she reaches it. Until her proof flips the default, every plate
  stays a wall.
- **Leave by recall past a plate** (the owner, 2026-12-05; `--leave-by-recall=on`, off until her proof; session.md
  section 217.4, "Leaving by recall"). A dungeon whose only plate trouble is the walk back to its entrance may be
  hunted: she leaves it by Lifestone Recall and never walks over the plate.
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
