using System.Text.Json;
using System.Text.RegularExpressions;
using Lifestone.Client.Session.BuffBot;

namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// M6 item 16, the one engine (docs/automation-engine.md; m6-plan.md D139): the automation's decisions were built once
/// per process (the fight, the travel legs, the quest steps, the trips, the death handler). Each concern below is to
/// have ONE owner; until its stage lands, this test counts the lines that still decide it outside an owner and holds
/// every file at its ceiling (<c>engine-ratchets.json</c>, beside this file). A new copy fails here; a stage that removes
/// copies lowers the ceilings it earned, and a ceiling above its count fails too. The pattern is <c>RungOwnerRepositoryTests</c>' (one owner of the rung, D93).
/// </summary>
/// <remarks>
/// The count is by line, as that test counts: a line whose first characters are <c>//</c> is skipped, every other line
/// that matches is one. The ceilings are the larger of each file's count on m6/14, m6/15 and m6/long-run when the ratchet
/// was written (2026-11-17), so the three branches pass as they stand. The melee and archer paths (<c>HuntScenario</c>
/// and its helpers) stay as they are (the owner, 2026-11-17): their lines are counted and stay at their ceilings.
/// </remarks>
public sealed class EngineRatchetTests
{
    private const string PinsPath = "tests/Lifestone.Client.Tests/Repository/engine-ratchets.json";
    private const string Session = "src/Lifestone.Client/Session/";

    /// <summary>One concern: what to scan, the lines that count, and where the one owner is to live.</summary>
    /// <param name="Scope">The folder scanned.</param>
    /// <param name="Lines">A line that decides the concern outside its owner.</param>
    /// <param name="Stage">The stage of docs/automation-engine.md that folds it.</param>
    /// <param name="Owner">Who is to decide it.</param>
    /// <param name="Asks">A line that asks the concern's verdict; null where only the deciders are counted. A line that decides is not also an ask.</param>
    private sealed record Ratchet(string Scope, Regex Lines, string Stage, string Owner, Regex? Asks = null);

    /// <summary>The suffix of a concern's ask ceilings in <c>engine-ratchets.json</c>.</summary>
    private const string AsksSuffix = ".asks";

    private static readonly Dictionary<string, Ratchet> Ratchets = new(StringComparer.Ordinal)
    {
        ["ThreatDetectors"] = new("src/", Rx(@"CombatEventKind\.Defense(Hit|Evaded)|new (AttackWatch|HostileWatch)\("), "E2", "the threat board: one read of who attacks her and who is in reach"),
        ["HealDeciders"] = new("src/", Rx(@"HealPick\.Choose(Now)?\(|new FightEmergency\("), "E3", "the survival layer's heal decision"),
        ["ManaDeciders"] = new("src/", Rx(@"ManaOrder\.Decide\(|ManaLoopRule\.|RechargeRule\.|VitalsPolicy\.Plan\("), "E3", "the survival layer's mana decision"),
        ["BuffPasses"] = new("src/", Rx(@"new BuffCycle\("), "E4", "the one owner of a buff pass"),
        ["BoltPickers"] = new("src/", Rx(@"WarBoltPick\.Choose\w*\(|WarSpellPicker\.|FightPicker\."), "E4", "the one bolt pick"),
        ["VendorSends"] = new(Session, Rx(@"Actions\.(Buy|Sell|OpenVendor)\("), "E5", "the quartermaster's vendor counter"),
        ["WieldSends"] = new(Session, Rx(@"Actions\.(Wield|Unwield)\("), "E5", "the quartermaster's wear service"),
        ["EquipJudges"] = new("src/", Rx(@"new SelfEquipJudge\("), "E5", "the quartermaster's one judge factory"),
        ["TripVerdict"] = new("src/", Rx(@"new LogisticsCounters\("), "E5", "the quartermaster's one trip verdict"),
        ["PackViews"] = new(Session, Rx(@"FreeSlots\(|CoinProperty|CoinValue|EncumbranceCapacity\("), "E5", "the quartermaster's views (counts, purse, free slots, capacity)"),
        // M6 16 E5c: the lines that still answer "may this be sold or dropped" outside the verdict: the table asked by itself, the wire's unsellable test as a sale filter, the sale's old filters and the field's and the trigger's own lists
        ["SaleDeciders"] = new(Session, Rx(@"PackRuleBook\.Classify\(|VendorStock\.Unsellable\(|\bNotSellable\(|\bIsKeptAside\(|\bWhyKept\(|_notForSale\b|\bSaleItemsBefore\("), "E5", "the quartermaster's sale verdict (SaleVerdict.Of): the one answer to what may be sold or dropped"),
        // A lull means no hits (docs/autopilot-rules.md): the board's lull read answers it; a line that reads the last hit's time asks it again by hand
        ["LullReads"] = new(Session, Rx(@"\bLastHitAt\b"), "E2", "the threat board's lull (ThreatBoard.Lull, asked through HostileWatch.Lull): no hit heard within the quiet"),
        ["CreatureReaders"] = new("src/", Rx(@"Creature(Table|Resists|Skills|Awareness|Behaviour)\."), "E1", "the bestiary's one reader"),
        ["NameAsMode"] = new("src/", Rx(@"IsClimber\b|ClimberName|PicksByNet\("), "E6", "the context object: policy is data on the character, never her name"),
        // How a character plays is its own settings file's (plays_as and the keys beside it), carried on the state (GameState.Policy): no site looks a role up by the character's name (CharacterPolicy.For is gone)
        ["RoleAskedByName"] = new("src/", Rx(@"CharacterPolicy\.For\("), "E6", "the context object: policy is read from the state, made from the character's own settings file"),
        // One engine plays every kind of climber: a ladder and a buff profile are the character's role's (CharacterRole), so a rule that names the war mage's plays a swordsman as a mage
        ["WarMageNamed"] = new("src/", Rx(@"LadderLoader\.WarMage\b|BuffProfiles\.Climber\b"), "E6", "the character's role: LadderLoader.For(CharacterRole) and CharacterRole.Buffs"),
        ["ContextSideChannels"] = new("src/", Rx(@"Facts\.(RunOnly|FightBackReserve|FightBackTarget|WearJudge|LoreWanted)\b|Arguments\.(ContainsKey|TryGetValue)\("), "E6", "the context object and the combat brief"),
        // The kill models (docs/rating.md, "Her bolt on it"): a line that works out a war bolt's skill bonus (the mark of a mean hit worked out by hand) or the logistic of a skill check
        ["KillModels"] = new("src/", Rx(@"(?i)power\)+ / 1000\.0|1(\.0)? / \(1(\.0)? \+ Math\.Exp\("), "R5", "the rating: one mean hit (KindRating.Hit) and one skill curve (ManaConversionModel.SkillChance, ACE's SkillCheck.GetSkillChance)"),
        // Questions answered in more than one place (docs/automation-engine.md section 8). Each row counts the copies of one rule;
        // where the harm is that several places ask one verdict under their own conditions, it counts those asks too.
        // The way out's kept Mana Potion is read again by the start buy, the pack budget and the fight's drink keep
        ["WayOutPotionKeep"] = new("src/Lifestone.Client/Session/", Rx(@"ManaWayOut\.KeptManaPotions\(|rule\s*!=\s*RecallRule\.Potion"), "A", "LogisticsCounters (IsKeptPotionLine, TripUnderOf)", Rx(@"(?<!\?\.)KeptPotionAside|IsKeptPotionLine\(|TripUnderOf\(|StopUnderOf\(|LogisticsCounters\.KeptPotionsOf\(")),
        // The way out from home keeps its own coin and fight clocks beside the counters' trip verdict
        ["WayOutTripAsk"] = new("src/Lifestone.Client/Session/", Rx(@"_(heldForCoinAt|fightBeganAt)\s*(=\s*_clock\b|>)|GateScrollRule\.AtWayOut\("), "A", "the counters' verdict, asked once by TripBeforeWayOut", Rx(@"=\s*CountersVerdict\(|\bTripBeforeWayOut\(why\)")),
        // The trip loop's hold is set and read against the cycle tally, which EndCycle resets between them
        ["TripLoopKills"] = new("src/Lifestone.Client/Session/", Rx(@"_tripLoop\.(Hold|TripEnded)\(.*_tally\.Kills"), "A", "TripLoop, fed one kill count"),
        // The owner's Prismatic Taper keep, trip and stop figures are typed again in AutoKit and read from there by AutoGround
        ["TaperLines"] = new("src/Lifestone.Client/Session/", Rx(@"\bconst int Taper(TripUnder|KeepWithBot|KeepSelfBuffed)\b|=\s*\(AutoKit\.TaperKeepWithBot\b"), "A", "TaperRuling (SelfBuffCutover.cs)"),
        // Four callers build the learn plan's inputs each their own way
        ["LearnPlanInputs"] = new("src/Lifestone.Client/Session/", Rx(@"ScrivenerLearnPlan\.Needs\("), "A", "LogisticsCounters.LearnDue"),
        // The pack budget and the every-spell plan restate which drink lines are suspended while drinks are ditched
        ["SuspendedLines"] = new("src/Lifestone.Client/Session/", Rx(@"\b(drinksDitched|ditch)\s*&&\s*PackBudgetRule\.DrinkBurdens\.ContainsKey\("), "A", "LogisticsCounters.IsSuspended"),
        // Four walks each type how many times she may turn and fight
        ["FightBackCaps"] = new("src/Lifestone.Client/Session/", Rx(@"const int (MaxFightBacks|MaxWalkFightBacks|MaxRechargeFightBacks|MaxStationFightBacks) = \d"), "D146", "one fight-back rule shared by the walk and the fight"),
        // Four walks each type how long a fight-back may last
        ["FightBackSeconds"] = new("src/Lifestone.Client/Session/", Rx(@"const double (TaskFightBackMaxSeconds|TripFightSeconds) = \d|const double FightBackSeconds = AcademyRun\.KillSeconds"), "D146", "one fight-back rule shared by the walk and the fight"),
        // The walks each type how long and how near an attacker counts as on her
        ["OnHerWindows"] = new("src/Lifestone.Client/Session/", Rx(@"const double (DefendHeardSeconds|HeardSeconds|FightQuietSeconds|ForgetSeconds|DefaultMetres|DefaultTripAggroMetres) = \d"), "D146", "one attacker-on-her reading shared by the walk and the fight"),
        // Three walks each build their own chain of whether an attacker stops the walk
        ["WalkStopChains"] = new("src/Lifestone.Client/Session/", Rx(@"(private|protected|internal|public) [\w?]+ (AttackerStops(Walk|Seek)?|AttackerStopsUnlessPortal|AttackerOnTheWalk|TripHostile|HostileNearPathOwn|LegRunPast)\("), "D146", "one walk-stop chain (RunPast.Judge) asked by every walk", Rx(@"(if \(!?|=>? |\?\? |, |return )(AttackerStops(Walk|Seek)?|AttackerStopsUnlessPortal|AttackerOnTheWalk|TripHostile)\b|[Rr]unPast\.Judge\(")),
        // A creature in her lane is judged by the lane and again by the leg's own npc-in-lane stop
        ["LaneHostile"] = new("src/Lifestone.Client/Session/", Rx(@"""npc-in-lane"), "D146", "Lane's blocker reading, asked by each leg", Rx(@"(= |&& |\|\| |\(|\.)(HostileInLane|LaneBlockerIn)\(")),
        // Count both the walk's SeenTarget(walking: true) and the stopped fight's SeenTarget().
        ["QuestWalkHold"] = new("src/Lifestone.Client/Session/", Rx(@"\|\| here\.ToGlobal\(\)\.DistanceTo\(held\.Place\.Caster"), "D146", "QuestStepLeg.SeenTarget", Rx(@"(\(|= |\| )SeenTarget\([^,)]*\)")),
        // The wall block and the quest fight each counted wasted bolts against WallHitsBeforeBlock; the wall stay's count is now her settings file's wall_hits
        ["WastedBoltCount"] = new("src/Lifestone.Client/Session/", Rx(@"(>=|<)\s*(FightScenario\.)?WallHitsBeforeBlock\b|_noHurt\["), "D146", "ShotLedger's wasted-bolt count"),
        // The health the way out needs (the incoming over its seconds and one largest hit) was summed by hand in the race, the retreat lines and the approach check
        ["WayOutNeed"] = new("src/Lifestone.Client/Session/", Rx(@"\*\s*(LeaveSeconds|wayOut|WayOutSeconds)\)\s*\+"), "D146", "RecallWayOut.Need"),
        // Whether one more cast still leaves her time to get out was tested twice with two margins (the death risk and the escape), which disagreed on live readings
        ["LeaveLineTest"] = new("src/Lifestone.Client/Session/", Rx(@"RecallWayOut\.LeaveLine\(|\bleft\s*<\s*needed\b|\bEscapeDue\("), "D146", "RecallWayOut.LeaveLine"),
        // How long a given-up target stays out of the pick is typed where the wall block is
        ["GiveUpSeconds"] = new("src/Lifestone.Client/Session/", Rx(@"\bconst double WallBlockSeconds\s*=\s*\d"), "D146", "ShotLedger's give-up window"),
        // Whether a given-up target is still out of the pick is stored and read in several ways
        ["GiveUpReads"] = new("src/Lifestone.Client/Session/", Rx(@"\+\s*(WallBlockSeconds|LifeThroughAsideSeconds)\b|\.AddDroppedTo\(|_shots\.IsDropped\(\w+(\.Guid)?, (S\.Clock\.Now|now|clock)(, d)?\)|_shots\.IsDropped\([^;]*DistanceTo"), "D146", "ShotLedger.Holds (ShotDropHolds)", Rx(@"(?<!bool )\b(ShotDropHolds|ShotDropHoldsAt)\(|_wallBlockedUntil\.(ContainsKey|TryGetValue)\(|in _wallBlockedUntil\)|in _linelessUntil\)|clock < state\.AsideUntil|_shots\.IsDropped\([^;]*\bin here\b")),
        // Each fight answers a Blocked shot check its own way
        ["BlockedShotAnswer"] = new("src/Lifestone.Client/Session/Scenarios/", Rx(@"\.Answer\s*[!=]=\s*ShotAnswer\.Blocked"), "D146", "Skirmish.Line.AnswerNoLine", Rx(@"\b(_shots|Shots|_lineShots)\.Before\(")),
        // A cast that ended with no bolt is booked or not by each fight on its own
        ["NoBoltBooking"] = new("src/Lifestone.Client/Session/", Rx(@"Reason:\s*ActionReason\.NoEffect\s*\}|if \(!flew && !lifeCast\)"), "D146", "ShotLedger, booking a cast that ended with no bolt", Rx(@"_shots\.NoteWasted\([^;]*""the cast ended with no bolt: ""|_serverNoLine\.Add\(")),
        // When life magic takes over from blocked bolts is decided apart in the quest fight and the main fight
        ["LifeMagicTakeover"] = new("src/Lifestone.Client/Session/", Rx(@"_lifeOnly\.(Add|Contains)\(|_boltBlocked\.Contains\(|(?<!bool )\bLifeThroughPlans\("), "D146", "one life-magic takeover rule fed by the wasted-bolt count", Rx(@"\.(NoteWasted|CountWasted)\(")),
        // The drain's target is tested for a clear line at several places of the drain
        ["DrainLineTest"] = new("src/Lifestone.Client/Session/", Rx(@"LineIsClear\(session, in here, (_emergencyGuids\[best\]|_target|pick)\)|pick\.Beats\([^)]*\)[^;]*LineIsClear\("), "A", "the drain pick, testing the line once"),
        // The drain gathers its fullest-stamina candidates beside FullestPick
        ["DrainGathers"] = new("src/Lifestone.Client/Session/", Rx(@"= FullestStamina\(session"), "A", "Threat.FullestPick", Rx(@"new (Threat\.)?FullestPick\((Threat\.)?FullestRule\.(StaminaDrain|EmergencyDrain|GuardDrain)\b")),
        // Two fights each release a left-alone creature that attacks again
        ["LeftReleaseOnAttack"] = new("src/Lifestone.Client/Session/", Rx(@"void ReleaseLeftThatAttackAgain\("), "D146", "one release rule for left-alone attackers", Rx(@"LeftRelease\.Release\(")),
        // The seconds one bolt costs are priced in several places
        ["BoltSecondsPrice"] = new("src/Lifestone.Client/Session/", Rx(@"\.BoltSeconds\((bolt)?[Ll]evel\)|EffectSeconds\(WarKind\.Bolt\)\s*\+"), "A", "the cast cycle's bolt seconds"),
        // The cast chance a plan needs is read or typed again in many places
        ["FightChanceCopies"] = new("src/Lifestone.Client/Session/", Rx(@"^(?!public const double |var wanted = ).*?(?:(?<!\{)(?<!N\()(?<!VitalsLine\.HealSelf, )(LadderLoader\.WarMage|\b_?ladder|=> WarMage)\.PlanCastChance\b|(?<!\{)(?<!N\()(?<!\()BuffOptions\.DefaultCastChance\b|CastChance \{ get; init; \} = \d)"), "A", "the ladder's PlanCastChance, read once"),
        // The bolt level she casts is chosen by a chance test in many places
        // Count tests one source line at a time. Both scans in the first alternative cover the
        // entire line, so restarting the lookahead at every character only repeats the same work.
        ["BoltLevelChoice"] = new("src/Lifestone.Client/Session/", Rx(@"^(?=.*(ids\[|ids\.Any|_levelIds|line\.Spells\[i\]\.Id|WarMagic|warSkill|_droppedSpells|named\.Power|GearCasts\.Chance\(s,)).*GearCasts\.Chance\([^)]*\)\s*(>=|<)\s*[\w.]*[Cc]hance\b|\bReaches\(uint skill, uint power, double minChance\) => GearCasts\.Chance\(|return best \?\? lowest;"), "D146", "WarBoltPick, the one bolt-level choice", Rx(@"WarBoltPick\.(TopLevel|Reaches)\((?!VitalsMeans\.HarmOther\b)")),
        // The fight-back's bolt element is chosen by BoltElement beside CastElement
        ["FightBackElement"] = new("src/Lifestone.Client/Session/", Rx(@"BoltElement\.(Lines|Best)\("), "D146", "CastElement", Rx(@"CastElement\.(BestOn|LinesOn)\(|\.OnGround\(")),
        // The Harm Other level is picked by index into VitalsMeans in two places
        ["HarmOtherLevel"] = new("src/Lifestone.Client/Session/", Rx(@"VitalsMeans\.HarmOther(\[|\.Count)"), "D146", "the bolt pick's level rule", Rx(@"WarBoltPick\.TopLevel\(VitalsMeans\.HarmOther\b")),
        // The drain spells' ids are typed in many files
        ["DrainSpellIds"] = new("src/Lifestone.Client/Session/", Rx(@"\b(1242|2328)u?\b"), "A", "DrainPicker"),
        // Whether she holds a cast's components is read in several ways
        ["ComponentsHeld"] = new("src/Lifestone.Client/Session/", Rx(@"^(?:(?!//).)*?(?:\bTownCastWorth\b|\bWarKitCarries\()"), "A", "one components-held reading"),
        // When a drain heals her is decided by the drain beside the heal pick
        ["DrainHealLine"] = new("src/Lifestone.Client/Session/", Rx(@"_drain\.Wanted\("), "A", "HealPick (the drain's heal line)", Rx(@"\(double\)_drain\.UnderPercent / 100|DrainUnderPercent \* 0\.6")),
        // The health she heals on to is read from the lines in three places
        ["HealOnToLines"] = new("src/Lifestone.Client/Session/", Rx(@"(?<![?:] )lines\.(WaitHealth|BackHealth)\b"), "A", "VitalsLine's heal-on-to line", Rx(@"\blines\.(HealOnTo|HealthLine|LinesFor|BackNeeds)\b")),
        // The fight answers the policy's stamina steps its own way
        ["PolicyRevitalize"] = new("src/Lifestone.Client/Session/", Rx(@"case ManaStep\.(Revitalize|RestStamina)\b"), "A", "VitalsPolicy's stamina step", Rx(@"VitalsPolicy\.StaminaStep\(")),
        // Whether the dance casts Revitalize Self now, and at which level: the fight's hook, its order, its stamina step, the rest point, the vitals policy, the buff pass and the rating each picked it
        ["DanceDeciders"] = new("src/", Rx(@"RevitalizeLevelOf\(|RevitalizeWholeRoll\b|(?<!int )\bHighestPayable\("), "A", "VitalsPolicy.DanceRevitalize, the whole-roll rule", Rx(@"(?<!int )\bDanceRevitalize\(")),
        // The mana a recall needs is priced in several places
        ["RecallMana"] = new("src/Lifestone.Client/Session/", Rx(@"\bRecallCastNeed\(|UrgentRecallPayable\(|const double (RecallManaSeconds|SpellManaSeconds|MinManaPercent)\s*="), "A", "ManaWayOut.RecallNeed", Rx(@"ManaWayOut\.(RecallNeed|ForRecall|RecallPayable)\(")),
        // The travel stations type a 20 percent mana floor for a recall
        ["RecallStationMana"] = new("src/Lifestone.Client/Session/", Rx(@"Peace: true, MinManaPercent: 20\b"), "A", "ManaWayOut.RecallNeed", Rx(@"Peace: true, MinManaPercent: ManaWayOut\.MinManaPercent\b")),
        // How long she waits for a drink to land is typed in six places
        ["DrinkWaits"] = new("src/Lifestone.Client/Session/", Rx(@"\b(EmergencyDrinkSeconds|NoManaDrinkSeconds|RunDrinkSeconds|DrinkForRecallSeconds|RecallDrinkSeconds|PotionSeconds)\s*=\s*[0-9]|private const double DrinkSeconds\s*=|\bDrinkWait\.\w+\s*=>\s*[0-9]"), "A", "DrinkWaits.Seconds", Rx(@"\bDrinkWaits\.Seconds\(")),
        // How many drinks a stand may take is typed twice
        ["DrinkBounds"] = new("src/Lifestone.Client/Session/", Rx(@"\b(DrinksBound|NoManaDrinksBound|ManaDrinksBound)\s*="), "A", "DrinkWaits.ManaDrinksBound", Rx(@"\bDrinkWaits\.ManaDrinksBound\b")),
        // The walk's mana stop is read from two names
        ["WalkManaStop"] = new("src/Lifestone.Client/Session/", Rx(@"^(?!Log\().*\b(WalkDanceStartPercent|ManaLinePercent)\b"), "A", "VitalsLine's mana line", Rx(@"^(?!Log\().*\bVitalsPolicy\.WalkManaStopPercent\b")),
        // Her regeneration rates are typed in several places
        ["RegenRates"] = new("src/Lifestone.Client/Session/", Rx(@"\b(HealthAtOne|StaminaAtOne|ManaAtOne|SeedManaPerSecond)\b *="), "A", "VitalsPolicy's regen rates"),
        // The fight rests and waits for mana without asking RestPolicy, under a 300 s cap beside the pull rest's 600 s
        ["FightRest"] = new("src/Lifestone.Client/Session/", Rx(@"case ManaStep\.RestStamina when\b|_manaPhase = ManaPhase\.Waiting\b|\bRestCapSeconds\s*=\s*[0-9]|\bCapSeconds\s*=\s*VitalsOptions\."), "A", "RestPolicy, asked by the fight's mana order, with one rest cap", Rx(@"RestPolicy\.(Ends|CapSeconds)\(")),
        // The death handler keeps its own health lines beside the guard's emergency line and the losing race
        ["DeathHealthLines"] = new("src/Lifestone.Client/Session/", Rx(@"^(?!_log\.).*_options\.(RecoverMinHealthPercent|AbortHealthPercent)\b(?![:}])|\bDefaultAbortHealthPercent\s*=\s*\d|<\s*_options\.AbortHealthPercent\b|=\s*Math\.Max\(_options\.RecoverMinHealthPercent,\s*_options\.AbortHealthPercent\)|_options\.AbortHealthPercent\s*/\s*100"), "A", "the survival layer's health lines, read by the death handler", Rx(@"(?<!bool )\bGuardStandsDown\(|RaceLeaveStateOf\(")),
        // How many fizzles a recall may take is set by two stations beside RecallCastRules
        ["RecallFizzleCap"] = new("src/Lifestone.Client/Session/", Rx(@"FizzleRules\s*=\s*CastRules\.Travel\("), "A", "ManaWayOut.RecallCastRules", Rx(@"ManaWayOut\.RecallCastRules\(")),
        // Whether she can cast a recall now is read beside RecallReadiness
        ["RecallCastable"] = new("src/Lifestone.Client/Session/", Rx(@"UrgentRecallPayable\((self|session)\.|if \(book\.Knows\(recallSpell\)\)|known && payable && shortOf is null|var recall = state\.Self\.Spellbook\.Knows"), "A", "RecallReadiness.Of", Rx(@"RecallReadiness\.Of\(")),
        // The server's recall refusals are matched by their codes in many places
        ["RecallRefusals"] = new("src/Lifestone.Client/Session/", Rx(@"(==|\bis|\bor)\s*(0x0(49E|4A3|400)\b|(DeathHandler\.)?UntiedRefusal\b)|Contains\(""0x0(49E|4A3|400)""|Contains\(NoLifestoneRefusal\b|\.RefusedForComponents\b|=> RecallRefusalKind\.(NoLifestoneTie|NoPortalTie|Components|Other)\b|RecallRefusalKind\.(NoLifestoneTie|NoPortalTie|Components) => text\.Contains\("), "A", "RecallRefusal, the one reading of a recall refusal", Rx(@"\bRecallRefusal\.(Of|InText|IsRecallChat)\(")),
        // Her lifestone tie is marked lost in several places
        ["TieLost"] = new("src/Lifestone.Client/Session/", Rx(@"LifestoneTied\s*=\s*false"), "A", "one lifestone-tie reading", Rx(@"new BindStation\(\)\.Start\(|BeginRun\(AutopilotState\.Travel, BindSpec,")),
        // Whether she stands at home is read from the start place in three places
        ["HomeRead"] = new("src/Lifestone.Client/Session/", Rx(@"(StartPlace|HomeShopLandblock)\b.*\?\s*(RungWhere|AutopilotPlace)\.Home\s*:"), "A", "the place classifier"),
        // Four callers build the route's inputs each their own way
        ["RouteInputs"] = new("src/Lifestone.Client/Session/", Rx(@"new RungRouteInput\("), "A", "one route-input builder"),
        // The way home is chosen by WayHomeRule beside the travel rule
        ["WayHomeChoice"] = new("src/Lifestone.Client/Session/", Rx(@"WayHomeRule\.Choose\("), "A", "AutopilotTravelRule.Home", Rx(@"AutopilotTravelRule\.Home\(")),
        // When the walk hands a portal approach to the server is decided in several places
        ["PortalHandOver"] = new("src/", Rx(@"TryHandOver\(|HandOverNow\(|HandOverTarget\("), "A", "one portal hand-over rule", Rx(@"HopFront\(portal\b")),
        // When the server's walk counts as stalled is typed twice
        ["MoveToStall"] = new("src/", Rx(@"const (double|float) (ServerMoveTo(NoProgressSeconds|ProgressMetres)|HandOverStall(Seconds|Metres))\s*="), "A", "one stall rule for the server's walk"),
        // How far a portal is reached from is typed twice
        ["PortalReach"] = new("src/Lifestone.Client/Session/", Rx(@"ReachMetres\s*=\s*192"), "A", "one portal reach"),
        // Her run speed is typed in several places
        ["RunSpeeds"] = new("src/", Rx(@"const (double|float) (RunningMetresPerSecond|DefaultRunMetresPerSecond|AssumedSpeedMetresPerSecond)\s*="), "A", "the run-speed reading"),
        // The town trip's inputs are built in several places
        ["TownTripInputs"] = new("src/Lifestone.Client/Session/", Rx(@"TownTripInput \w+\(|new TownTripInput\("), "A", "one town-trip input builder"),
        // Whether a home buff pass stands is decided beside RunPassStands
        ["HomePassStands"] = new("src/Lifestone.Client/Session/", Rx(@"BeginRun\(AutopilotState\.Buff, BuffSpec,|HandOverPassRule\.Decide\(|PassStandsAtHome\(_clock"), "A", "RunPassStands", Rx(@"(RunPassStands|HandOverPassStands)\(session\)")),
        // The buff start margin's fallback is typed in seven places
        ["StartMarginFallback"] = new("src/Lifestone.Client/Session/", Rx(@"StartMarginSeconds \?\? ((Mage\.)?BuffOptions\.)?OneBuffCycleSeconds"), "A", "one start-margin reading"),
        // The rebuff margin is read or passed in several places
        ["RebuffMargins"] = new("src/Lifestone.Client/Session/", Rx(@"BuffOptions\.DefaultRebuffMarginSeconds\b|RequestBuffRefresh\(double marginSeconds"), "A", "one rebuff margin"),
        // Three places count tries at the buff bot against her settings file's tries before she moves on
        ["BotStopTries"] = new("src/Lifestone.Client/Session/", Rx(@"for \(var attempt = 1; attempt <= [\w.]*TriesBeforeMovingOn|\+\+_botStopTry < [\w.]*TriesBeforeMovingOn|\+\+_botTry < [\w.]*TriesBeforeMovingOn"), "A", "the buff bot's stop-try count", Rx(@"_botFailedThisVisit\b|BuffBotFailures\b")),
        // The buff chance is typed beside the plan's cast chance
        ["BuffChanceCopy"] = new("src/Lifestone.Client/Session/", Rx(@"\bBuffChance \{ get; init; \} ="), "A", "the ladder's cast chance"),
        // The top spell level is typed twice
        ["BookTopLevel"] = new("src/Lifestone.Client/Session/", Rx(@"const int BookTop\b|private const int TopLevel\b"), "A", "one top spell level"),
        // The buff bot's hour is typed in two forms
        ["BotHour"] = new("src/Lifestone.Client/Session/", Rx(@"3600 / \(3600 - |FreshSeconds = 3300\b|HourSeconds = 3600\b"), "A", "one bot-buff duration"),
        // The vitals a buff pass needs are typed in three places
        ["BuffVitalsGate"] = new("src/Lifestone.Client/Session/", Rx(@"Precondition(Mana|Stamina)Percent\s*=|FighterBuffManaPercent\s*="), "A", "one buff vitals gate"),
        // The errand restates when a buff line is due
        ["ErrandLineDue"] = new("src/Lifestone.Client/Session/", Rx(@"if \(left < margin\)"), "A", "the buff line's due test"),
        // How many lines a pass has left is counted in several places
        ["PassLineCount"] = new("src/Lifestone.Client/Session/", Rx(@"PassLinesDown\(|ledger\.PassLeft\.Contains\(l(ine)?\.Line\.Name\)"), "A", "the pass ledger"),
        // The wear review keeps pieces on its own for the visit
        ["WearReviewKeep"] = new("src/Lifestone.Client/Session/", Rx(@"WearReview:\s*book\.Packs"), "A", "the set judge"),
        // The pack and sale memories are read as process-wide statics
        ["SharedMemories"] = new("src/Lifestone.Client/Session/", Rx(@"\b(PackMemory|SaleMemory)\.Shared\b|new (Sale|Pack)Memory\(\)|\b(SaleMemory|PackMemory) (Memory|Packs) \{ get; \}"), "A", "one memory passed in, not a shared static", Rx(@"\bSaleDesk\.For\([^)]*\)\.(Memory|Packs)\b")),
        // The field keeps a cantrip piece by its own test
        ["FieldCantripKeep"] = new("src/Lifestone.Client/Session/", Rx(@"GreatOf\([^)]*\)\.Exists\(v => v\.Keeps\)"), "A", "the gear keep's cantrip rule"),
        // The retained flag is read in several places
        ["RetainedFlag"] = new("src/Lifestone.Client/Session/", Rx(@"RetainedBool\s*=|KeepItemMana\("), "A", "one retained-flag reading"),
        // The load line a buy stops at is chosen beside LoadLineOf
        ["BuyLoadLine"] = new("src/Lifestone.Client/Session/", Rx(@"loot\.LoadLinePercent\s*:\s*ground\.Supplies\.BurdenTripPercent"), "A", "LoadLineOf", Rx(@"\bLoadLineOf\(")),
        // Which ladder errand is due is decided in several askers
        ["LadderErrandPick"] = new("src/Lifestone.Client/Session/", Rx(@"LadderErrandCalled\(input|AutopilotQuestRule\.LadderCalls\("), "A", "AutopilotQuestRule.LadderCalls", Rx(@"\b(LadderErrandDueAtLevel|LadderErrandAtCycle|LadderErrandAtTripEnd|QuestErrand|ErrandAfterTrip|FinishWorkDue|FinishWorkAtCycle)\(")),
        // Whether the errand slot was tried is set in several places
        ["ErrandSlot"] = new("src/Lifestone.Client/Session/", Rx(@"_questTripTried\s*=[^=]|\(_questTripTried,"), "A", "one errand slot", Rx(@"\b_questTripTried\b\s*(&&|\|\||\))")),
        // Whether an errand was called this cycle is kept and read apart
        ["ErrandCalledAgain"] = new("src/Lifestone.Client/Session/", Rx(@"\bErrandAgain\s+_\w+\s*="), "A", "ErrandAgain, the one callable-again state", Rx(@"\b_again\.\w+\(")),
        // Whether a quest errand is done is read beside QuestEnded
        ["ErrandDone"] = new("src/Lifestone.Client/Session/", Rx(@"Token\(fields, ""done""\)|\bDoneBeforeTheFailure\("), "A", "QuestEnded", Rx(@"\bQuestEnded\(")),
        // When a kill task is turned in is decided beside the errand
        ["KillTaskTurnIn"] = new("src/Lifestone.Client/Session/", Rx(@"\bPhase == KillTaskPhase\.Complete\b"), "A", "LadderKillTask.TurnInDue", Rx(@"\b(KillTaskErrand|LadderKillTaskDone)\(")),
        // Whether a quest is done for now is read from its timer in several places
        ["QuestDoneOnce"] = new("src/Lifestone.Client/Session/", Rx(@"input\.Timers\.Get\(quest\.Key\)|LadderQuestDone\(|OwnTimerDue\("), "A", "one quest-timer reading"),
        // A ground held back is kept beside ApproachHolds, copied into it, or handed back outside the one take
        ["GroundHoldStores"] = new("src/Lifestone.Client/Session/", Rx(@"\bAbandonApproach\w*\(|\bSetAsideAfterRetreat\(|\bNoteAbandoned\(|\bNoteOverReport\(|ApproachHolds\.TakeBack\("), "A", "ApproachHolds"),
        // A stop's wait for the lull is kept by hand beside the one wait: its own clock, or its bound compared outside it
        ["StopLull"] = new("src/Lifestone.Client/Session/", Rx(@"\bWaitsForLull\(|\(double Since, bool Over\)|[<>]=?\s*(AutopilotScenario\.)?StopLullSeconds\b"), "A", "LullWait, the one wait for the lull", Rx(@"\bwatch\.Lull\(_clock\)(\s+is\b|\.Quiet)")),
        // An end of a ground fight that takes her off the ground leaves in a lull (docs/autopilot-rules.md, "A lull means no hits"). One that reads "in reach" by hand, or builds a wait that does, waits for every creature
        // near to go: the lines here are the reads that act where she stands, the stop's, the lease end's and the one wait's own
        ["InReachByHand"] = new("src/Lifestone.Client/Session/Autopilot/", Rx(@"\.InReach\((_clock|now)\b|\(LullRead\.Clear\b"), "A", "LullWait: a departure asks its departure wait, which reads the lull"),
        // An owed trip's lull wait is decided in one method and its seconds typed beside it
        ["OwedTripWait"] = new("src/Lifestone.Client/Session/", Rx(@"<\s*KeeperTripLullSeconds\b|private bool TripWaitsForLull\("), "A", "TripWaitsForLull", Rx(@"(?<!bool )\bTripWaitsForLull\(")),
        // Leaving for want of mana is decided in several places
        ["ManaLeave"] = new("src/Lifestone.Client/Session/", Rx(@"SurvivalReason\.NoMana,|RetreatDue\(""no-mana""|ManaWayOut\.Leave\b|ManaRetreatDue\("), "A", "ManaWayOut.Leave"),
        // The walks leave on low health by their own test
        ["WalkHealthLeave"] = new("src/Lifestone.Client/Session/", Rx(@"\bHealthUnderLine\(out var \w+\)\s+is\s+\{\s*\}"), "A", "the survival layer's health line"),
        // The share of health a fighter retreats at is typed three times
        ["FighterRetreatShare"] = new("src/Lifestone.Client/Session/", Rx(@"\b(RetreatShare|MissileRetreatShare)\s*=\s*0\.\d+f?;"), "A", "one retreat share"),
        // Lines that promise a step no code takes
        ["UnkeptPromises"] = new("src/Lifestone.Client/Session/", Rx(@"the next trip buys the components|as a travel leg fights one in her way|no line is due or about to be due: the station asks no mana before its pass|whose set judge decides the swap"), "A", "the code that keeps the line, or the line goes"),
        ["TargetPicks"] = new("src/Lifestone.Client/Session/", Rx(@"(private|protected|internal|public) [\w?]+ (NearestAttacker|LiveAttacker(Own)?|NearestOnHer|Attacker|OnlyAttacker|EmergencyTarget|FullestDrainTarget|TargetInSight|AttackerNow|NearestLiving)\(|bool ISkirmishHost\.NextAttacker\("), "D146", "one target pick, asked by every fight (the fight, the skirmish, the quest step, the travel leg)"),
        ["RunnerSetups"] = new("src/", Rx(@"new NavRunnerOptions\b|new RouteDriver\("), "D146", "one walk runner set up in one place (T1), and no RouteDriver beside it (T1c)"),
        // Whether a fight starts where she stands or walks to the ground's arrival is chosen by callers beside the ground's own rule
        ["FightStartChoice"] = new("src/Lifestone.Client/Session/", Rx(@"=\s*(AutopilotScenario\.)?FightResumeSpec;|ResumeOnGround\s*=\s*true\b"), "D146", "HuntingGround.StandsOn, asked by the fight's place for every caller"),
        // Facts and figures typed in more than one place, each folded onto one owner without changing a value (docs/automation-engine.md section 8). Each regex counts the lines that type the value under a name of the fact; the owner's own line is the one ceiling left
        ["PyrealWcidCopies"] = new("src/", Rx(@"\b(Pyreal|Coin)\w*\s*=\s*273\b"), "A", "WeenieIds.Pyreal (the wire layer's HousePayment.PyrealWcid is its own copy, held equal by FoldedFactOwnersTests)"),
        ["CreatureItemTypeCopies"] = new("src/Lifestone.Client/", Rx(@"const uint \w*Creature\w*\s*=\s*0x0*10\b|\bItemType\s*&\s*0x0*10\b"), "A", "ItemTypeIds.Creature"),
        ["BusyCodeCopies"] = new(Session, Rx(@"const uint \w+\s*=\s*0x0*1D\b|^0x0*1D\s*=>|\bCode:\s*0x0*1D\b|\bor 0x0*1D\b|\[0x0*1D,"), "A", "WeenieErrorText.YoureTooBusy"),
        ["MagicChatTypeCopies"] = new(Session, Rx(@"const (uint|int) \w*(Chat|Magic)\w*\s*=\s*(0x0*)?7\b"), "A", "ChatTypeIds.Magic"),
        ["RenaldFrontRoomCellCopies"] = new(Session, Rx(@"\bRenaldFrontRoomCell\s*=\s*0x"), "A", "ShopLeg.RenaldFrontRoomCell"),
        ["ItemEfficiencyIdCopies"] = new(Session, Rx(@"\bItemEfficiency\w*\s*=\s*87\b"), "A", "AppraisalIds.ItemEfficiency"),
        ["HealingKitWcidCopies"] = new(Session, Rx(@"\b\w*(Kit|Potion)Wcid\s*=\s*(628|377)\b"), "A", "FighterKit.HealingKitWcid and FighterKit.PotionWcid"),
        ["PrismaticTaperWcidCopies"] = new(Session, Rx(@"\bPrismaticTaperWcid\s*=\s*20631\b"), "A", "GearKit.PrismaticTaperWcid (the server mod's BuffBotWire.TaperWcid is its own copy, held equal by FoldedFactOwnersTests)"),
        ["DrainFirstLevelId"] = new(Session, Rx(@"\b1237u?\b"), "A", "DrainPicker.LevelI"),
        ["ArmourConstantCopies"] = new(Session, Rx(@"=\s*200\.0\s*/\s*3\.0"), "A", "ArmorReport.ArmorMod, ACE's SkillFormula.ArmorMod"),
        ["VitalIdCopies"] = new(Session, Rx(@"const uint (HealthMax(Id)?|StaminaMax|ManaMax|MaxManaVital|HealthVital|StaminaVitalId|MaxHealth|MaxStamina|MaxMana)\s*=\s*[135]\b"), "A", "MageTemplate.MaxHealth, MaxStamina and MaxMana"),
        ["AsideSecondsCopies"] = new(Session, Rx(@"const double (Rest)?AsideSeconds\s*=\s*30\b"), "A", "FightScenario.RestAsideSeconds"),
        ["DanceSecondsPerManaCopies"] = new(Session, Rx(@"(SeedSecondsPerMana|DanceSecondsPerMana)\b[^=]*=\s*0\.09\b"), "A", "FightRates.SeedSecondsPerMana"),
        ["MeanWeightCopies"] = new(Session, Rx(@"const double \w*MeanWeight\s*=\s*0\.3\b"), "A", "FightScenario.FightMeanWeight (the trip's mean reads it)"),
        ["RevitalizeCastCapCopies"] = new(Session, Rx(@"const int \w*(Revitalize\w*|InARow)\s*=\s*6\b"), "A", "VitalsPolicy.MaxRevitalizeCasts (the dance's casts toward one bolt count presses too and are another bound)"),
        ["ComponentStackCopies"] = new(Session, Rx(@"const int \w*MinimumStack\s*=\s*5\b"), "A", "GearKit.MinimumStack"),
        ["XpCallCapCopies"] = new(Session, Rx(@"const int (\w*XpCalls\w*|MaxCalls\w*)\s*=\s*3\b"), "A", "XpSpendRule.MaxCallsPerSpend"),
        ["SidestepDirectionCopies"] = new(Session, Rx(@"const int \w*(Sidestep|LineStep)Directions\s*=\s*8\b"), "A", "FightScenario.SidestepDirections"),
        ["ManaStoneRefillShareCopies"] = new(Session, Rx(@"const double (RefillBelow|RechargeBelow)\s*=\s*0\.5\b"), "A", "ItemManaKeeper.RefillBelow"),
        // The tries a place gives a thing before it goes on are one figure of her settings file (docs/automation-engine.md section 8); a constant named for a try count that is 3 or reads that default is a copy. The stone's field tries and the town stock's stops are other decisions, named there.
        ["TriesFigureCopies"] = new(Session, Rx(@"const int (?!FieldTriesAStone\b|TownStockTries\b)\w*(MissesBeforeWalking|BlockedBeforeWalking|RefusalRepeats|LinelessHoldsBeforeSetAside|LifeThroughMissesBeforeAside|StallStops|Tries)\w*\s*=\s*(3\b|(\w+\.)?DefaultTriesBeforeMovingOn\b)"), "A", "AutopilotSettings.DefaultTriesBeforeMovingOn, read as OwnerFigures.TriesBeforeMovingOn"),
        // The least an item must fetch is her settings file's [Loot] line (docs/loot-table.md, "Her loot floors"; LootFloors.Apply is the one place a line becomes the loot rule's figures, and the loot step's PlanRules the one place a plan takes them). Counted: a floor beside it coming back, namely a ground profile's loot figure, a loot-table floor, a floors switch, or a loot plan on the bare rule.
        ["LootFloors"] = new(Session, Rx(@"""min_value_per_burden""|""min_payout""|\bsetting\.Min(ValuePerBurden|Payout)\b|\.TableFloor\(|\.WithTableFloor\(|\bTableFloor is\b|\bMode:\s*LootFloorsMode\.(On|Report)\b|\brules\.Plan\("), "A", "LootFloors.Apply, her [Loot] line"),
    };

    /// <summary>
    /// The readers of an owner (docs/automation-engine.md section 3, "Readers"): a file that calls a counted line to play the owner's rule offline, in a sum, and decides nothing in play. Its lines are
    /// not counted and it has no ceiling. Each is named here with its reason, and <see cref="Every_reader_plays_an_owners_rule_offline_and_sends_nothing"/> holds it to that.
    /// </summary>
    private static readonly Dictionary<string, Dictionary<string, string>> Readers = new(StringComparer.Ordinal)
    {
        ["HealDeciders"] = new(StringComparer.Ordinal)
        {
            ["src/Lifestone.Client/Session/Rating/HealedFight.cs"] = "the rating's fight with her heals asks the fight's own pick (HealPick.ChooseNow) for each cast of its chain, so the sum heals as the fight does (docs/rating.md, \"The fight with her heals\")",
        },
    };

    /// <summary>Where a reader may live: the rating, whose files are sums over her sheet and hold no session.</summary>
    private const string ReaderScope = Session + "Rating/";

    private static readonly Lazy<Dictionary<string, Dictionary<string, int>>> Pins = new(static () =>
        JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, int>>>(CheckoutFiles.ReadText(PinsPath))
        ?? throw new InvalidOperationException($"{PinsPath} holds no ceilings."));

    private static Regex Rx(string pattern) => new(pattern, RegexOptions.CultureInvariant);

    /// <summary>The concerns, for the theory's rows.</summary>
    public static TheoryData<string> Names() => [.. Ratchets.Keys];

    /// <summary>The concerns whose asks are counted too.</summary>
    public static TheoryData<string> AskedNames() => [.. Ratchets.Where(r => r.Value.Asks is not null).Select(r => r.Key)];

    private static Dictionary<string, int> Count(Ratchet ratchet, IReadOnlyDictionary<string, string>? readers = null, bool asks = false)
    {
        var found = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var path in CheckoutFiles.CSharpUnder(ratchet.Scope))
        {
            if (readers?.ContainsKey(path) == true)
            {
                continue;
            }

            var n = 0;
            foreach (var line in CheckoutFiles.Lines(CheckoutFiles.ReadText(path)))
            {
                var code = line.TrimStart();
                if (code.StartsWith("//", StringComparison.Ordinal))
                {
                    continue;
                }

                var decides = ratchet.Lines.IsMatch(code);
                if (asks ? !decides && ratchet.Asks!.IsMatch(code) : decides)
                {
                    n++;
                }
            }

            if (n > 0)
            {
                found[path] = n;
            }
        }

        return found;
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void No_file_decides_a_concern_more_often_than_its_ceiling(string name)
    {
        var ratchet = Ratchets[name];
        Assert.True(Pins.Value.TryGetValue(name, out var ceilings), $"{PinsPath} has no ceilings for {name}.");

        var over = Count(ratchet, Readers.GetValueOrDefault(name))
            .Where(f => f.Value > ceilings!.GetValueOrDefault(f.Key))
            .OrderBy(f => f.Key, StringComparer.Ordinal)
            .Select(f => $"  {f.Key}: {f.Value} line(s), ceiling {ceilings!.GetValueOrDefault(f.Key)}")
            .ToArray();

        Assert.True(
            over.Length == 0,
            $"{name}: a new copy of a decision that is to have one owner ({ratchet.Owner}; stage {ratchet.Stage} of docs/automation-engine.md).\n"
            + "Call the shared piece instead of deciding it here. Only a merge of work written before the ratchet raises a ceiling, by name in its message.\n"
            + string.Join("\n", over));
    }

    [Theory]
    [MemberData(nameof(AskedNames))]
    public void No_file_asks_a_concern_more_often_than_its_ceiling(string name)
    {
        var ratchet = Ratchets[name];
        Assert.True(Pins.Value.TryGetValue(name + AsksSuffix, out var ceilings), $"{PinsPath} has no ask ceilings for {name}.");

        var over = Count(ratchet, asks: true)
            .Where(f => f.Value > ceilings!.GetValueOrDefault(f.Key))
            .OrderBy(f => f.Key, StringComparer.Ordinal)
            .Select(f => $"  {f.Key}: {f.Value} line(s), ceiling {ceilings!.GetValueOrDefault(f.Key)}")
            .ToArray();

        Assert.True(
            over.Length == 0,
            $"{name}: a new place asks a verdict that is to have one owner ({ratchet.Owner}; docs/automation-engine.md section 8).\n"
            + "Each asker asks under its own conditions, and the states between them are holes no one asks in. Ask through the owner, or name the asker in the same commit that removes one.\n"
            + string.Join("\n", over));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void No_ceiling_stands_above_its_count(string name)
    {
        var ratchet = Ratchets[name];
        Assert.True(Pins.Value.ContainsKey(name), $"{PinsPath} has no ceilings for {name}.");

        var slack = Slack(name, Count(ratchet, Readers.GetValueOrDefault(name)));
        if (ratchet.Asks is not null)
        {
            Assert.True(Pins.Value.ContainsKey(name + AsksSuffix), $"{PinsPath} has no ask ceilings for {name}.");
            slack = [.. slack, .. Slack(name + AsksSuffix, Count(ratchet, asks: true))];
        }

        Assert.True(
            slack.Length == 0,
            $"{name}: a ceiling stands above the lines counted, and the slack lets a new copy in unseen.\n"
            + $"A fold that lowers a count lowers its ceiling in {PinsPath} in the same commit; set each to its count, and remove a row whose count is 0.\n"
            + string.Join("\n", slack));
    }

    /// <summary>The ceilings of one key that stand above the lines counted in their files, a file with no line counting 0.</summary>
    private static string[] Slack(string key, IReadOnlyDictionary<string, int> counted) =>
        [.. Pins.Value[key]
            .Where(c => c.Value > counted.GetValueOrDefault(c.Key))
            .OrderBy(c => c.Key, StringComparer.Ordinal)
            .Select(c => $"  {key} {c.Key}: {counted.GetValueOrDefault(c.Key)} line(s), ceiling {c.Value}")];

    [Fact]
    public void Every_ceiling_belongs_to_a_concern_the_test_scans()
    {
        var keys = Ratchets.Keys.Concat(Ratchets.Where(r => r.Value.Asks is not null).Select(r => r.Key + AsksSuffix));
        Assert.Equal(keys.Order(StringComparer.Ordinal), Pins.Value.Keys.Order(StringComparer.Ordinal));
        Assert.All(Pins.Value, concern => Assert.All(concern.Value, file =>
        {
            Assert.StartsWith(Ratchets[concern.Key.EndsWith(AsksSuffix, StringComparison.Ordinal) ? concern.Key[..^AsksSuffix.Length] : concern.Key].Scope, file.Key, StringComparison.Ordinal);
            Assert.True(file.Value > 0, $"{concern.Key}: {file.Key} has a ceiling of {file.Value}; remove the row instead.");
        }));
    }

    [Fact]
    public void Every_reader_plays_an_owners_rule_offline_and_sends_nothing()
    {
        Assert.All(Readers, concern =>
        {
            var counted = Count(Ratchets[concern.Key]);
            Assert.All(concern.Value, reader =>
            {
                Assert.StartsWith(ReaderScope, reader.Key, StringComparison.Ordinal);
                Assert.False(string.IsNullOrWhiteSpace(reader.Value), $"{concern.Key}: the reader {reader.Key} names no reason.");
                Assert.True(counted.ContainsKey(reader.Key), $"{concern.Key}: {reader.Key} no longer calls a counted line; remove it from the readers.");
                Assert.False(Pins.Value[concern.Key].ContainsKey(reader.Key), $"{concern.Key}: {reader.Key} is a reader and has a ceiling; it is one or the other.");
                // A reader holds no session: it can send nothing and reads no live state.
                var text = CheckoutFiles.ReadText(reader.Key);
                Assert.DoesNotMatch(@"\bActions\.|\bGameSession\b|\bSessionState\b", text);
            });
        });
    }

    [Fact]
    public void The_ceilings_only_go_down()
    {
        // The totals when the ratchet was written (2026-11-17, the larger of m6/14, m6/15 and m6/long-run). A stage that removes
        // copies lowers its files' ceilings and the number here; nothing raises one but a named merge of older work.
        var written = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            // M6 16 E2a: 23 when written; the threat board's own feed is the one new reader of the defence notices, and its one read is counted (ThreatBoard.cs, 1 line): 24. Every
            // detector still reads for itself beside it (the board is in shadow), so nothing is lowered yet; the stage that moves the detectors onto the board lowers their files.
            ["ThreatDetectors"] = 24,
            ["HealDeciders"] = 4,
            ["ManaDeciders"] = 19, // the buff cycle's line step and pass dance ask the order through one helper (BuffCycle.DecideMana, BuffCycle.cs 2 to 1): 19. Before that, M6 16 Q6: the survival layer's own file (SurvivalRule.ManaLoop.cs, 2: the fixed loop and the loop by the sum it decides by) is the one new row; the fight's loop 11 to 9 (a short-of-press read once, a comment's false match): 20 still
            ["BuffPasses"] = 9, // 7 in 6 before the fold (the ladder's and the death handler's reads, the re-buff host, the buff scenario 2, the fight's top-up and refresh); the one construction is BuffPasses' own
            ["BoltPickers"] = 9, // CombatAttack shares the war pick with travel. Choose returns index zero for an unusable baseline.
            ["VendorSends"] = 6, // 22 before the counter's open and its one send of each kind: the shop opens, the purse's note buy, the town trip's sale batches and the tick-driven shop stations send through VendorCounter (3); the melee and archer paths' 3 stay. M6 16 E5b: 25 when written; the town trip's buy and its note change, the quest step's, the buy-trip's and the lockpick's buy moved onto the vendor counter, whose own two sends (the buy, the note's sale) are counted
            ["WieldSends"] = 5, // 13 before the fighters' recharge swap and the build scenarios sent through the wear service (Wardrobe.Send, SendTakeOff, PutOn); the melee and archer paths' 3 stay. M6 16 E5e1: 40 when written; the town trip's gear and leather passes, the worn items' rewear, the quest steps, the Pathwarden station, the recovery table, the worn restorer, the death handler, the fight's wear on loot and the bind leg send through the wear service, whose own two sends are counted (Quartermaster/Wardrobe.Wield.cs); E5e2: 15 to 13, the fight's replace in hand sends through it too (FightScenario.LootGear.cs, 2); the build scenarios and the fighters' files stay
            ["EquipJudges"] = 1, // M6 16 E5e1: 6 when written; the town trip's, the gear keeps', the worn restorer's and the three rearm judges (and the fight's own, which the scan never counted) ask the one factory, whose one construction is counted (Quartermaster/Wardrobe.cs)
            ["TripVerdict"] = 1, // M6 16 E5d: 7 when written; the outer loop, the fight's floors, the logistics station, the town trip, the buy-trip and the panel's two ask the session's trip desk, whose one construction is counted (Quartermaster/TripDesk.cs: the counters that decide and their reading twin are built by that one line)
            ["PackViews"] = 46, // 22 in 11 after the capacity and coin reads moved onto PackView.Capacity and PurseView.Coin. M6 16 Q10b: 90 to 46, the free-slot reads of the stations, the loot rule, the trackers and the layout moved onto PackView (Quartermaster/PackView.cs), whose two calls and the layout's per-job room are not counted by name. M6 16 E5a1: 101 when written; the coin reads of the trip trigger, the learn holds, the town stock, the start-up audit and the villa schedule moved onto the quartermaster's purse read (PurseView), which reads the coin through the stations' one read and has no line of its own here
            // M6 16 E1a: 25 when written; the readers moved onto the bestiary's facade, whose own 9 reads of its sources are counted. M6 16 E1d: the behaviour table is a counted source too
            // (CreatureBehaviour); the facade's count rises by its one read of it and by the land chance the attack times asked the skill table for twice (9 to 11, AttackTiming 6 to 4): 19 still.
            ["CreatureReaders"] = 17, // M6 B32: 19; the attack times' school map, the facts' table reads, the drain resist's row and the defence read's skill id moved onto the facade, which counts them (Bestiary.cs 10 to 17)
            ["NameAsMode"] = 4, // 17 before the role table, 5 before the role moved into the character's file: the table's one row line (CharacterPolicy 1) went with it. Left, all identity: the two climbers' names (MageTemplate 2), the two climber plans' characters (JourneyPlans 2)
            ["RoleAskedByName"] = 0, // 51 call sites read CharacterPolicy.For(name) before the role moved into the character's own settings file (docs/automation-engine.md section 4)
            ["WarMageNamed"] = 47, // 127 before the reads with a character at hand asked its role. Left: the war mage's own rules (her mana, her bolts, her gates' lines), the settings file's first text, and reads with no character at hand
            ["SaleDeciders"] = 5, // M6 16 Q11: 13 to 5, the town trip's old sale list (SaleItemsBefore, IsKeptAside, its pack-rule read) and its guard went (ResupplyStation.cs 6 to 1, .SaleVerdict.cs 2 to 0, .PackRules.cs 1 to 0). Before that, M6 16 Q10d: the load line's reader asks the verdict (ResupplyStation.Gear.cs 1 to 0): 13. Before that, M6 16 E5c: written at 23, on m6/14 with E5a2 and E5c (the verdict's own one read of the table is counted; the melee and archer paths' two lines stay). M6 16 E5c2: the trip trigger's estimate asks the verdict (LogisticsCounters.cs 4 to 0), the start-up audit's sale gate too (StartupAudit.cs 1 to 0), the field's make-room rule too (CantripRoom.cs 3 to 0), the item mana drain's never-list too (ItemManaRefillStep.cs 1 to 0): 14
            ["ContextSideChannels"] = 63, // 64 before the hold stores' fold: the run leg's give-up goes to ApproachHolds
            // 13 before the fold; the fight's two means (BoltElement, WarSpellPicker), the vitals policy's bolt in hand, the creature table's curve and the route's lockpick curve ask the rating: 8. Counted and owned: the hit and
            // its one-hit share (KindRating.cs, 2), the skill curve (ManaConversionModel.cs, 1), ACE's cast curve with its fizzle margin (GearCasts.Chance in GearScenario.cs, 1). Still their own copies of the skill curve: the
            // heal kit's (RecoveryRules.cs), the stand-in world's heal, the recipe's (RecipeChance.cs) and the wear score's on a fractional skill at either factor (WearScore.cs).
            ["LullReads"] = 17, // when written: the board's own 8 and the shadow's 1; the task fight-back's end (3), the walk's dance (4) and the steer picture (1) still read the time by hand. 18 before the board's standing read went by creature (ThreatBoard.cs 8 to 7: the by-name heard read is gone; a creature's own clock is HitAt)
            ["KillModels"] = 8,
            // The questions answered in more than one place, at their counts when written (docs/automation-engine.md section 8).
            ["WayOutPotionKeep"] = 6,
            ["WayOutTripAsk"] = 5,
            ["TripLoopKills"] = 0, // 2 before the fold: the hold is set and read in the run's kills (AutopilotScenario.TripLoopKills), not in the open cycle's tally
            ["TaperLines"] = 4,
            ["LearnPlanInputs"] = 4,
            ["SuspendedLines"] = 3,
            ["FightBackCaps"] = 4,
            ["FightBackSeconds"] = 2,
            ["OnHerWindows"] = 4, // 5 before the hunt's DefendHeardSeconds read HostileReach.HeardSeconds
            ["WalkStopChains"] = 8,
            ["LaneHostile"] = 2,
            ["QuestWalkHold"] = 1,
            ["WastedBoltCount"] = 1,
            ["GiveUpSeconds"] = 0,
            ["WayOutNeed"] = 0, // 5 before the fold: the race's need (LosingRace.cs) and four retreat and approach losses (FightLines.cs), now RecallWayOut.Need
            ["LeaveLineTest"] = 2, // the race's one test (LosingRace.cs) and the pull's question of one hit from a full bar (PullOnPurpose.cs)
            ["GiveUpReads"] = 10,
            ["BlockedShotAnswer"] = 5,
            ["NoBoltBooking"] = 1,
            ["LifeMagicTakeover"] = 6,
            ["DrainLineTest"] = 5,
            ["DrainGathers"] = 2,
            ["LeftReleaseOnAttack"] = 2,
            ["BoltSecondsPrice"] = 4,
            ["FightChanceCopies"] = 19,
            ["BoltLevelChoice"] = 11,
            ["FightBackElement"] = 3,
            ["HarmOtherLevel"] = 2,
            ["DrainSpellIds"] = 10,
            ["ComponentsHeld"] = 5,
            ["DrainHealLine"] = 4,
            ["HealOnToLines"] = 3,
            ["PolicyRevitalize"] = 3,
            ["DanceDeciders"] = 13, // 13 in 6 before the fold (ManaOrder's two rules and its whole-roll switch, the fight's hook, stamina step and rest point, the policy, the buff pass, the rating); the owner's own read is the one left
            ["RecallMana"] = 10,
            ["RecallStationMana"] = 7,
            ["DrinkWaits"] = 6,
            ["DrinkBounds"] = 2,
            ["WalkManaStop"] = 4,
            ["RegenRates"] = 4,
            ["FightRest"] = 6,
            ["DeathHealthLines"] = 5,
            ["RecallFizzleCap"] = 1, // 2 before the fold: every Lifestone Recall cast takes ManaWayOut.RecallCastRules; the one left is the script legs' cap for every other spell
            ["RecallCastable"] = 5,
            ["RecallRefusals"] = 17,
            ["TieLost"] = 1, // 5 before the fold: the five stations that marked the tie lost ask JourneyFacts.NoteRecallRefused, whose one line is counted
            ["HomeRead"] = 3,
            ["RouteInputs"] = 4,
            ["WayHomeChoice"] = 2,
            ["PortalHandOver"] = 7,
            ["MoveToStall"] = 4,
            ["PortalReach"] = 2,
            ["RunSpeeds"] = 4,
            ["TownTripInputs"] = 7,
            ["HomePassStands"] = 8,
            ["StartMarginFallback"] = 7,
            ["RebuffMargins"] = 2, // 6 before the fold: the hand-over's age, the burn plan, the caster swap's aura check and the scroll's passes read the run's margin; left are the two signatures that pass it on (RequestBuffRefresh)
            ["BotStopTries"] = 3,
            ["BuffChanceCopy"] = 1,
            ["BookTopLevel"] = 2,
            ["BotHour"] = 1, // 2 before the fold: the fresh line is the hour less the rebuff margin; the owner's hour is the one left
            ["BuffVitalsGate"] = 3, // in one file now (FighterBuffGate): the station's start share and the scenario's precondition both read it
            ["ErrandLineDue"] = 1,
            ["PassLineCount"] = 6,
            ["WearReviewKeep"] = 1,
            ["SharedMemories"] = 47,
            ["FieldCantripKeep"] = 1,
            ["RetainedFlag"] = 4,
            ["BuyLoadLine"] = 4,
            ["LadderErrandPick"] = 9,
            ["ErrandSlot"] = 3,
            ["ErrandCalledAgain"] = 1,
            ["ErrandDone"] = 3,
            ["KillTaskTurnIn"] = 1, // LadderKillTask.TurnInDue
            ["QuestDoneOnce"] = 9,
            ["GroundHoldStores"] = 1, // 9 before the fold: ApproachHolds is the one store; its one hand-back, drained by the autopilot, is left
            ["StopLull"] = 0, // 3 before the fold: the stop's wait and the lease end's are one LullWait each (AutopilotScenario.LullHolds)
            ["OwedTripWait"] = 1, // 2 before the fold: the 45 s bound is LullWait's; the one method that asks for an owed trip is left
            ["InReachByHand"] = 20, // when written: the safe points where she stays (the drops, the sort, the seat, the upkeep, the sub-fight's floor, the survival layer, the pending stop), the stop's, the lease end's and the in-place waits, and LullWait's two
            ["ManaLeave"] = 1,
            ["WalkHealthLeave"] = 2,
            ["FighterRetreatShare"] = 3,
            ["UnkeptPromises"] = 7,
            ["TargetPicks"] = 14, // when written: the fight's six, the quest step's five, the travel leg's two and the skirmish host's one
            ["RunnerSetups"] = 12, // when written: six NavRunner set-ups and six RouteDriver set-ups
            ["FightStartChoice"] = 2, // when written: the autopilot's swap to the resume spec and the station's resume option
            // Facts and figures folded onto one owner each (docs/automation-engine.md section 8): the owner's own line is the one counted, and the wire layer's copy of the Pyreal.
            ["PyrealWcidCopies"] = 2,
            ["CreatureItemTypeCopies"] = 3, // the owner's line and the two pure rule files of the retail UI that name no session type (ItemUseRules, RadarRules)
            ["BusyCodeCopies"] = 1,
            ["MagicChatTypeCopies"] = 1,
            ["RenaldFrontRoomCellCopies"] = 1,
            ["ItemEfficiencyIdCopies"] = 1,
            ["HealingKitWcidCopies"] = 2,
            ["PrismaticTaperWcidCopies"] = 1,
            ["DrainFirstLevelId"] = 2, // the owner's line and the arena profile's spell row
            ["ArmourConstantCopies"] = 1,
            ["VitalIdCopies"] = 1,
            ["AsideSecondsCopies"] = 1,
            ["DanceSecondsPerManaCopies"] = 1,
            ["MeanWeightCopies"] = 1,
            ["RevitalizeCastCapCopies"] = 1,
            ["ComponentStackCopies"] = 1,
            ["XpCallCapCopies"] = 1,
            ["SidestepDirectionCopies"] = 1,
            ["ManaStoneRefillShareCopies"] = 1,
            ["TriesFigureCopies"] = 1, // 10 in 10 before the fold: the ten constants of "three tries, then on" (the owner's one figure)
            ["LootFloors"] = 0, // 10 in 4 files before the fold: the ground profiles' two figures, the loot table's floor and the floors switch with its report mode all came out; her [Loot] line is the one floor
        };

        // The asks when each asked concern was written. A fold turns a deciding line into an ask of the owner, so the asks
        // may rise by what the deciders fall; nothing adds a line to both.
        var writtenAsks = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["WayOutPotionKeep"] = 21,
            ["WayOutTripAsk"] = 5,
            ["WalkStopChains"] = 10,
            ["LaneHostile"] = 2,
            ["QuestWalkHold"] = 4,
            ["GiveUpReads"] = 13,
            ["BlockedShotAnswer"] = 5,
            ["NoBoltBooking"] = 1,
            ["LifeMagicTakeover"] = 2,
            ["DrainGathers"] = 4,
            ["BoltLevelChoice"] = 0,
            ["SharedMemories"] = 0,
            ["FightBackElement"] = 5,
            ["LeftReleaseOnAttack"] = 0,
            ["HarmOtherLevel"] = 0,
            ["DrainHealLine"] = 4,
            ["HealOnToLines"] = 4,
            ["WalkManaStop"] = 2,
            ["RecallMana"] = 4,
            ["DeathHealthLines"] = 5,
            ["RecallFizzleCap"] = 2,
            ["RecallCastable"] = 12,
            ["RecallRefusals"] = 17,
            ["TieLost"] = 4,
            ["WayHomeChoice"] = 3,
            ["PortalHandOver"] = 2,
            ["HomePassStands"] = 3,
            ["BotStopTries"] = 8,
            ["BuyLoadLine"] = 11,
            ["LadderErrandPick"] = 18,
            ["ErrandSlot"] = 1,
            ["ErrandCalledAgain"] = 13,
            ["ErrandDone"] = 2,
            ["KillTaskTurnIn"] = 7,
            ["StopLull"] = 7,
            ["OwedTripWait"] = 6,
            ["PolicyRevitalize"] = 1,
            ["DanceDeciders"] = 0,
            ["FightRest"] = 3,
            ["RecallStationMana"] = 7,
            ["DrinkWaits"] = 5,
            ["DrinkBounds"] = 1,
        };

        Assert.All(Pins.Value.Where(c => !c.Key.EndsWith(AsksSuffix, StringComparison.Ordinal)), concern => Assert.True(
            concern.Value.Values.Sum() <= written[concern.Key],
            $"{concern.Key}: the ceilings sum to {concern.Value.Values.Sum()}, over the {written[concern.Key]} the ratchet was written at."));
        Assert.Equal(Ratchets.Where(r => r.Value.Asks is not null).Select(r => r.Key).Order(StringComparer.Ordinal), writtenAsks.Keys.Order(StringComparer.Ordinal));
        Assert.All(writtenAsks, asked =>
        {
            var both = Pins.Value[asked.Key].Values.Sum() + Pins.Value[asked.Key + AsksSuffix].Values.Sum();
            Assert.True(
                both <= written[asked.Key] + asked.Value,
                $"{asked.Key}: its deciding and asking ceilings sum to {both}, over the {written[asked.Key] + asked.Value} they were written at.");
        });
    }
}
