using System.Globalization;
using Lifestone.Client.Options;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The autopilot's options (M5 item 4 a1, D57; registered in <c>OptionCatalog.Autopilot.cs</c>): the stop rules (<c>--autopilot-minutes</c> on the session clock, <c>--autopilot-level</c> on the character level the state holds), the forced trip
/// (<c>--autopilot-trip-after-kills</c>, D52's live half) and the gate's scripted death (<c>--autopilot-test-death</c>, M4 D37). A stop request (<see cref="AutopilotScenario.RequestStop"/>) is not an option: the key and the hosts send it.
/// No rule set means the run goes on until a stop request. Immutable; <see cref="FromArguments"/> is the parser the hosts call. The bounds are Lifestone's own.
/// </summary>
public sealed record AutopilotOptions
{
    /// <summary>
    /// The ladder's character (M6 D7, 2026-11-01): <c>Winnie</c> on the account <c>test</c>, re-created at each gate by the M4 D44/D45 pattern. A character name, not an account name. The host's start rule plays it in the
    /// <see cref="AutopilotJob.LevelUp"/> job only (<see cref="AutopilotHostLogic.RequiredCharacter"/>).
    /// </summary>
    public const string LadderCharacter = "Winnie";

    /// <summary>The job's command-line names (<c>--autopilot-job</c>), in <see cref="AutopilotJob"/> order.</summary>
    public static IReadOnlyList<string> JobNames { get; } = ["den", "level-up"];

    /// <summary>The most minutes <c>--autopilot-minutes</c> accepts: a week.</summary>
    public const double MaxMinutes = 7 * 24 * 60;

    /// <summary>The highest level <c>--autopilot-level</c> accepts (ACE's level cap, 275).</summary>
    public const int MaxLevel = 275;

    /// <summary>The most kills <c>--autopilot-trip-after-kills</c> accepts.</summary>
    public const int MaxTripAfterKills = 100_000;

    /// <summary>The most reconnect tries <c>--autopilot-reconnect-waits</c> accepts.</summary>
    public const int MaxReconnectTries = 10;

    /// <summary>The longest single reconnect wait <c>--autopilot-reconnect-waits</c> accepts, in seconds.</summary>
    public const double MaxReconnectWaitSeconds = 600;

    /// <summary>The most recoveries <c>--autopilot-watchdog-recoveries</c> accepts.</summary>
    public const int MaxWatchdogRecoveries = 20;

    /// <summary>The watchdog scale's range (<c>--autopilot-watchdog-scale</c>).</summary>
    public const double MinWatchdogScale = 0.01;

    /// <summary>The watchdog scale's range (<c>--autopilot-watchdog-scale</c>).</summary>
    public const double MaxWatchdogScale = 100;

    /// <summary>
    /// The seconds waited before each reconnect try (M5 item 4 a2; Lifestone's own, no retail rule): 5, 15, 30, 60, 120. ACE drops a client silent for 60 s (<c>NetworkSession.cs:336-338</c> @95ef426d), so the first tries may meet the old session
    /// still held and the sum (230 s) outlasts it by a wide margin. The last failure stops the run (<c>stop=reconnect-failed</c>).
    /// </summary>
    public static IReadOnlyList<double> DefaultReconnectWaits { get; } = [5, 15, 30, 60, 120];

    /// <summary>The session-clock minutes after which the autopilot stops (<c>stop=minutes</c>) at its next safe point; 0 (the default) is no such rule.</summary>
    public double Minutes
    {
        get => SettingsLive?.Tuning?.For(AutopilotSettingsFile.StopAfterMinutesKey) is { } changed
            ? changed.StopAfterMinutes is { } limit ? Math.Max(1.0 / 60, limit - MinutesAlreadyUsed) : 0
            : field;
        init;
    }

    internal double MinutesAlreadyUsed { get; init; }

    /// <summary>The character level at which the autopilot stops (<c>stop=level</c>), read from the state's PropertyInt 25; 0 (the default) is no such rule.</summary>
    public int Level { get => SettingsLive?.Tuning?.For(AutopilotSettingsFile.StopAtLevelKey) is { } changed ? changed.StopAtLevel ?? 0 : field; init; }

    /// <summary>The kills, counted from the cycle's start, after which the autopilot forces one logistics trip (<c>trigger=forced</c>, D52); once a run (the gate wants one trip forced early). 0 (the default) is none.</summary>
    public int TripAfterKills { get; init; }

    /// <summary>True: the gate's scripted death, once, at the first fight after its first kill (the journey's death station: M4 D37's undress and lie down among the creatures).</summary>
    public bool TestDeath { get; init; }

    /// <summary>M6 item 14 (D125): true (the default): at home the autopilot stops at the buff bot before its own buff pass (<c>--autopilot-buff-bot</c>); the player turns it off.</summary>
    public bool BuffBot { get; init; } = true;

    /// <summary>
    /// <c>--koji-portals</c>: on or off for this run, overriding her settings file's <c>koji_portals</c> (<see cref="AutopilotSettings.KojiPortals"/>); null when not given, so the file decides
    /// (docs/autopilot-rules.md, "Koji's portals").
    /// </summary>
    public bool? KojiPortals { get; init; }

    /// <summary><c>--hub-gem</c>: the Facility Hub Portal Gem leg of the planner (<see cref="Scenarios.Journey.HubGemRule"/>); true by default (the owner, 2026-12-13).</summary>
    public bool HubGem { get; init; } = true;

    /// <summary>
    /// M6 villa (the owner's ruling, 2026-11-15: packs first, and then ideally a villa): true (the default): the level up job's villa schedule runs at each town trip's boundary (<c>--autopilot-villa</c>; <see cref="Housing.VillaSchedule"/>): the writ run
    /// paced to the account's opening, the Crude Lockpick, the purchase, the rent and the storage trip. The cycle line's <c>villa=</c> says it and the run's progress.
    /// </summary>
    public bool Villa { get; init; } = true;

    /// <summary>True (the default): a gate's payable scrolls go first and the rung is read again at home after the pass (<see cref="GateScrollRule"/>, <c>--autopilot-gate-scrolls-first</c>).</summary>
    public bool GateScrollsFirst { get; init; } = true;

    /// <summary>False (the default): a quest walks out of a dungeon by its exit portal. True: by <c>/lifestone</c> when that is faster (<see cref="Scenarios.Journey.QuestExitRecallRule"/>, <c>--quest-exit-recall</c>).</summary>
    public bool QuestExitRecall { get; init; }

    /// <summary>False (the default): a held Mana Charge waits for a due item. True: <see cref="Mage.WornManaMemory.ChargesAtOnce"/> (<c>--mana-charges-at-once</c>).</summary>
    public bool ManaChargesAtOnce { get => SettingsLive?.Tuning?.For(AutopilotSettingsFile.ManaChargesAtOnceKey)?.ManaChargesAtOnce ?? field; init; }

    /// <summary>The option that names <see cref="ManaChargesAtOnce"/>.</summary>
    public const string ManaChargesAtOnceOption = "--mana-charges-at-once";

    /// <summary>False (the default): the gate first (<see cref="GateFirstRule"/>, <c>--autopilot-gate-first</c>): at home the next rung's payable gate scrolls are bought before any ladder errand, and a ladder errand runs only while the next rung is shut.</summary>
    public bool GateFirst { get; init; }

    /// <summary>
    /// The end goals the level stop waits for (<c>--autopilot-finish</c>, <see cref="FinishRule"/>, docs/session.md section 213): while a named goal is open, <see cref="Level"/>
    /// does not stop the run. <see cref="FinishGoals.None"/> (the default): the level stops the run as it is reached. A stop request and <see cref="Minutes"/> are never held.
    /// </summary>
    public FinishGoals Finish { get; init; }

    /// <summary>The option that names <see cref="Finish"/>.</summary>
    public const string FinishOption = "--autopilot-finish";

    /// <summary>
    /// Whether only her level holds a rung (the owner, 2026-11-20: the only thing that should stop her is her level): true when her settings file says <c>gates = ignore</c> (<see cref="WithSettings"/>; M6 D148, in place
    /// of the removed <c>gates = ignore</c>). The rungs' gates, a ground's approach checks and the vitae burn are then read and logged only (<see cref="RungAsk.HoldsReportOnly"/>): the ladder's band and the
    /// portals' level limits decide, and the travel leg never gives a crossing up or recalls her on its projection. Her buffs are still cast before every trip, the fights' own retreats are unchanged, and the grounds named by
    /// <see cref="HoldGroundsOption"/> stay held. False with no file read.
    /// </summary>
    public bool RungHoldsReportOnly { get => SettingsLive?.Rules.GatesIgnored ?? field; init; }

    /// <summary>
    /// The grounds <see cref="HoldGroundsOption"/> names, or null when it is not given. Kept one release beside the settings file it hands over to (M6 D148): given, it overrides the file's words for the ladder this run
    /// (<see cref="AutopilotGroundRules"/>).
    /// </summary>
    public IReadOnlyList<string>? HoldGrounds { get; init; }

    /// <summary>
    /// The character's settings file's rules, read once at the autopilot's start by a host with a store (docs/session.md section 220), or null: none read, the committed ladder and the command line decide as before. Every rung ask
    /// carries it (<see cref="RungAsk.Grounds"/>). With <see cref="SettingsLive"/>, its rules in force, which change only at her safe point.
    /// </summary>
    public AutopilotGroundRules? GroundRules { get => SettingsLive?.Rules ?? _groundRules; init => _groundRules = value; }

    private readonly AutopilotGroundRules? _groundRules;

    /// <summary>
    /// How the character the run plays plays, made from its own settings file when the run started (<see cref="Mage.CharacterPolicy.Of"/>; the file's rules carry it, <see cref="AutopilotGroundRules.Policy"/>), or the one a host without a store was given
    /// (the headless host's <c>--settings-file</c>). The scenario lays it on the session's state (<see cref="Contracts.GameState.Policy"/>). Null: none was read, and the state keeps what its host laid; the level up job refuses to start with none that says <c>plays_as = climber</c>
    /// (<see cref="AutopilotHostLogic.PolicyRefusal"/>).
    /// </summary>
    public Mage.CharacterPolicy? CharacterPolicy { get => GroundRules?.Policy ?? _characterPolicy; init => _characterPolicy = value; }

    private readonly Mage.CharacterPolicy? _characterPolicy;

    /// <summary>What kind of climber the run plays, for a reader that has no session state yet; a reader with one asks <see cref="Contracts.GameState.Policy"/>.</summary>
    public Mage.CharacterRole Role => (CharacterPolicy ?? Mage.CharacterPolicy.Other).Role;

    /// <summary>The committed ladder of <see cref="Role"/>, before the settings file's bands (<see cref="AutopilotGroundRules.Ladder"/>).</summary>
    public Grounds.Ladder RoleLadder => Grounds.LadderLoader.For(Role);

    /// <summary>The settings file while she plays. Local reloads and desk edits take effect at a safe point. Null means fixed rules.</summary>
    public AutopilotSettingsLive? SettingsLive { get; init; }

    /// <summary>
    /// M6 villa (the owner, 2026-11-16: a house needs no account age): false (the default): the account may buy a villa at once (<see cref="Housing.VillaFacts.ClimberAccountOpensVillas"/>), as the server mod sets ACE's
    /// house_15day_account false at every start. True (<c>--autopilot-villa-account-age=ace</c>, to match a server started with <c>LIFESTONE_ACE_HOUSE_ACCOUNT_AGE=ace</c>): retail's 15 days, the climber's account opening
    /// <see cref="Housing.VillaFacts.ClimberAccountOpensVillasRetail"/>.
    /// </summary>
    public bool VillaAccountAge { get; init; }

    /// <summary>True (<c>--villa-walk-only=on</c>; default off): <c>/villa walk</c> runs the purchase's walk to the guardian and never the purchase, a test line for the walk alone (docs/commands.md).</summary>
    public bool VillaWalkOnly { get; init; }

    /// <summary>The first instant the villa schedule and the purchase let the account buy (<see cref="VillaAccountAge"/>).</summary>
    public DateTimeOffset VillaOpensAt => VillaAccountAge ? Housing.VillaFacts.ClimberAccountOpensVillasRetail : Housing.VillaFacts.ClimberAccountOpensVillas;

    /// <summary>
    /// M6 14 (the owner, 2026-11-16: with the money she has, she buys every spell, eventually when affordable): true (the default): the level up job's town trips buy and read every spell a catalog scrivener sells that she can cast, beyond the
    /// spell plan and the job's needs, the damage lines first, then her buffs and protections, then the rest, from the purse above a reserve derived from her supplies, the buff bot's fee, the villa and the trip's planned needs
    /// (<c>--autopilot-every-spell</c>; <see cref="Mage.EverySpellPlan"/>). The cycle line's <c>every_spell=</c> says it and the last trip's numbers.
    /// </summary>
    public bool EverySpell { get; init; } = true;

    /// <summary>Bring the supply visit forward when a newly opened hunt clears the switching margin.</summary>
    public bool EarlySupplyVisit { get => SettingsLive?.Tuning?.For(AutopilotSettingsFile.EarlySupplyVisitKey)?.EarlySupplyVisit ?? field; init; } = true;

    /// <summary>Allow a timed one-way descent for a due trophy before an early supply visit.</summary>
    public bool TrophyDescent { get; init; } = true;

    /// <summary>Learn planned upgrades at a counter already on the trip when cash and pack space allow.</summary>
    public bool VisitScrolls { get => SettingsLive?.Tuning?.For(AutopilotSettingsFile.VisitScrollsKey)?.VisitScrolls ?? field; init; } = true;

    /// <summary>
    /// True (the default): a town stop away from home is made only for a line under its trip line, and the coin goes into notes at the counter she already visits (<c>--autopilot-light-town-stock</c>;
    /// docs/autopilot-rules.md, "A town stop away from home is made for a line that is low"). False: every line under its keep calls the stop, and the notes are bought on a walk of their own at the trip's end.
    /// </summary>
    public bool LightTownStock { get => SettingsLive?.Tuning?.For(AutopilotSettingsFile.LightTownStockKey)?.LightTownStock ?? field; init; } = true;

    /// <summary>Store unworn reserve armour even without a useful Major and share released jewellery with Wren.</summary>
    public bool TravelLight { get => SettingsLive?.Tuning?.For(AutopilotSettingsFile.TravelLightKey)?.TravelLight ?? field; init; } = true;

    /// <summary>Switch for the reserve equipment rule.</summary>
    public const string TravelLightOption = "--autopilot-travel-light";

    /// <summary>
    /// M6 14 hour load (the owner, 2026-11-16): the hour's rising load line and the hour's trip on a comfortable ground (<c>--autopilot-hour-load</c>, <c>--autopilot-hour-load-minutes</c>, <c>--autopilot-hour-load-top</c>; default on, 60 minutes,
    /// 150%; <see cref="Mage.CycleLoad"/>).
    /// </summary>
    public Mage.CycleLoadSettings HourLoad { get; init; } = new();

    /// <summary>
    /// False (the default; the owner, 2026-12-13): the trip home comes when the pack is full at the cycle's top line (<see cref="Mage.LogisticsCause.CycleFull"/>), not at the hour. True (<c>--autopilot-hour-trip on</c>) restores the
    /// clocked trip at <see cref="Mage.CycleLoadSettings.Minutes"/>.
    /// </summary>
    public bool HourTrip { get => SettingsLive?.Tuning?.For(AutopilotSettingsFile.HourTripKey)?.HourTrip ?? field; init; }

    /// <summary>
    /// The profile the character asks the buff bot for: <see cref="BuffBotWord"/> (the command line's), else her settings file's or her role's (<see cref="Mage.CharacterPolicy.BuffBotRound"/>), else <see cref="BuffBotWire.Default"/> with no file read. Every rule of the stop reads this profile: the stop is due and done by its lines, the trip home is called by the least seconds any of them has left, and the bot's cover is its lines.
    /// The word told is the profile's key.
    /// </summary>
    public BuffBotProfile BuffBotProfile { get => BuffBotWord ?? CharacterPolicy?.BuffBotRound ?? BuffBotWire.Default; init => BuffBotWord = value; }

    /// <summary>The profile <c>--autopilot-buff-bot-word</c> names (any word the bot knows), or null when it is not given.</summary>
    public BuffBotProfile? BuffBotWord { get; init; }

    /// <summary>The file a visit to the buff bot waits for, relative to the repository (<see cref="BuffBotTurn"/>), or null: no visit waits.</summary>
    public string? BuffBotTurnFile { get; init; }

    /// <summary>
    /// The owner's rulings of 2026-11-27 (<c>--autopilot-self-buff-cutover</c>; docs/session.md section 201, "The cut-over"): on by default, the owner's ruling of 2026-11-28 that her taper line is the ruling's on every ground. Off is
    /// today's play exactly; report logs the cut-over judge at each buff cycle and changes nothing; on acts on it and rules the Prismatic Taper line.
    /// </summary>
    public SelfBuffCutover SelfBuffCutover { get; init; } = SelfBuffCutover.On;

    /// <summary>
    /// The sale at every town visit (<c>--autopilot-town-sale</c>; docs/autopilot-rules.md, "She sells at every town visit"; docs/session.md section 149, "The town stop's sale"): on by default, flipped by Dora's report and acting proof (options-report, options-report-own, options-on). Off: only a logistics trip sells. Report: at each stop at home where she
    /// would sell, one <see cref="Scenarios.Journey.TownSale.ShadowPrefix"/> line, and nothing is sold. On: she sells there, by the trip's own sale.
    /// </summary>
    public Scenarios.Journey.TownSaleMode TownSale { get => SettingsLive?.Tuning?.For(AutopilotSettingsFile.TownSaleKey)?.TownSale ?? field; init; } = Scenarios.Journey.TownSaleMode.On;

    /// <summary>
    /// The daily kill tasks (<see cref="DailyQuestsOption"/>; docs/session.md section 115, "The daily kill tasks"): off by default. Report: at each home pass, one line a daily, nothing done. On: a daily the rule takes is armed
    /// by the kill task's errand; one whose hunt has a ground is carried in <see cref="KillTasks"/>.
    /// </summary>
    public DailyQuestMode DailyQuests { get; init; } = DailyQuestMode.Off;

    /// <summary>The outfit score (<c>--outfit-score</c>; docs/rating.md, "An outfit's score"): on by default, flipped by Dora's report and acting proof (outfit-report-3, outfit-act-1). Report writes its verdict beside the wear judges' own and acts on theirs; on acts on it.</summary>
    public Quartermaster.GearJudgeMode OutfitScore { get => SettingsLive?.Tuning?.For(AutopilotSettingsFile.OutfitScoreKey)?.OutfitScore ?? field; init; } = Quartermaster.GearJudgeMode.On;

    /// <summary>
    /// The whole-outfit search (<c>--outfit-search</c>; docs/rating.md, "The outfit search"): on by default, flipped by the same proof; it needs <see cref="OutfitScore"/>, and without it logs <see cref="Quartermaster.OutfitScoreDesk.SearchNeedsScoreTodo"/> and
    /// reads off. Report writes the search's plan beside the set rule's and acts on the set rule's; on acts on the search's.
    /// </summary>
    public Quartermaster.GearJudgeMode OutfitSearch { get => SettingsLive?.Tuning?.For(AutopilotSettingsFile.OutfitSearchKey)?.OutfitSearch ?? field; init; } = Quartermaster.GearJudgeMode.On;

    /// <summary>
    /// The gear keep (<c>--gear-keep</c>; docs/rating.md, "The gear keep"): on by default; it needs <see cref="OutfitSearch"/>, and without it logs <see cref="Quartermaster.OutfitScoreDesk.KeepNeedsSearchTodo"/> and reads off.
    /// On, the keep alone decides what gear is banked, stored and sold. Report writes its lines with "would", and no gear is banked or stored.
    /// </summary>
    public Quartermaster.GearJudgeMode GearKeep { get => SettingsLive?.Tuning?.For(AutopilotSettingsFile.GearKeepKey)?.GearKeep ?? field; init; } = Quartermaster.GearJudgeMode.On;

    /// <summary>
    /// The gear keep's spare rule (<c>--gear-spares</c>; docs/rating.md, "The gear keep", "Spares"): report by default until a run proves it acting. Off keeps no stand-in; report holds the pieces the bar or the horizon
    /// would let go and says so; on lets them go.
    /// </summary>
    public Quartermaster.GearJudgeMode GearSpares { get => SettingsLive?.Tuning?.For(AutopilotSettingsFile.GearSparesKey)?.GearSpares ?? field; init; } = Quartermaster.GearJudgeMode.Report;

    /// <summary>
    /// The all-around outfit for an outdoor ground (<c>--outfit-outdoor</c>; docs/rating.md, "Outdoors: the all-around outfit"): off by default until Dora's report and acting runs prove it. An outdoor ground has no map to rate, so
    /// the outfit score ranks her outfit there by the dungeon grounds of her ladder ahead of her. Report writes its verdicts with "would"; on acts. It needs <see cref="OutfitScore"/>.
    /// </summary>
    public Quartermaster.GearJudgeMode OutfitOutdoor { get => SettingsLive?.Tuning?.For(AutopilotSettingsFile.OutfitOutdoorKey)?.OutfitOutdoor ?? field; init; } = Quartermaster.GearJudgeMode.Off;

    /// <summary>
    /// The outfit order's health key (<c>--outfit-armour</c>; docs/rating.md, "An outfit's score"): off by default, as a new rule of play. It needs <see cref="OutfitSearch"/>, and without it logs
    /// <see cref="Quartermaster.OutfitScoreDesk.ArmourNeedsSearchTodo"/> and reads off. Report logs the outfit the key would choose beside the search's own pick, which is acted on; on, the search orders by it.
    /// </summary>
    public Quartermaster.GearJudgeMode OutfitArmour { get => SettingsLive?.Tuning?.For(AutopilotSettingsFile.OutfitArmourKey)?.OutfitArmour ?? field; init; } = Quartermaster.GearJudgeMode.Off;

    /// <summary>
    /// The outfit's re-check in the field (<c>--outfit-field</c>; docs/session.md section 65, "The re-check in the field"): off by default, a new rule of play; it needs <see cref="OutfitSearch"/> on, and without it logs
    /// <see cref="Quartermaster.OutfitScoreDesk.FieldNeedsSearchTodo"/> and reads off. Report logs the looted piece that would mark the outfit due and the quiet moment that would run the wear pick; on runs it.
    /// </summary>
    public Quartermaster.GearJudgeMode OutfitField { get => SettingsLive?.Tuning?.For(AutopilotSettingsFile.OutfitFieldKey)?.OutfitField ?? field; init; } = Quartermaster.GearJudgeMode.Off;

    public const string OutfitScoreOption = "--outfit-score", OutfitSearchOption = "--outfit-search", GearKeepOption = "--gear-keep", GearSparesOption = "--gear-spares", OutfitOutdoorOption = "--outfit-outdoor", OutfitArmourOption = "--outfit-armour", OutfitFieldOption = "--outfit-field";

    /// <summary>
    /// M6 item 14 S3 (the owner's sprint, 2026-11-11): true (the default): the ladder runs its quest errands and its trophies as before (<c>--autopilot-ladder-quests</c>). False: the level up job runs no quest errand from home, turns in no trophy, wants no
    /// trophy of the fight and enters no rung for a trophy job; each quest skipped is logged once by name. The ladder's first rungs that are quests (the Training Academy and the Pathwarden chest, her first gear) stay in both settings.
    /// </summary>
    public bool LadderQuests { get; init; } = true;

    /// <summary>
    /// M6 14 guard task (the owner, 2026-11-13): the quests the level up job runs when <see cref="LadderQuests"/> is on (<c>--autopilot-ladder-quests</c> with a list of the quest catalog's keys), or null: <see cref="LadderQuestSelection.On"/>, the ladder
    /// as before. Read through <see cref="Quests"/>.
    /// </summary>
    public LadderQuestSelection? QuestSelection { get; init; }

    /// <summary>
    /// M6 14 (the owner's ruling, 2026-11-16: start the quest on request (a way to trigger the autopilot to start the quest at once)): the quest whose errand the level up job runs from home at the run's start (<c>--autopilot-start-quest</c>, a key of the quest catalog), or null:
    /// none. Its level gate and its timers are read at the start, by name; then the ladder goes on as usual (<c>AutopilotScenario.StartQuest.cs</c>).
    /// </summary>
    public string? StartQuest { get; init; }

    /// <summary>The option that names <see cref="StartQuest"/>.</summary>
    public const string StartQuestOption = "--autopilot-start-quest";

    /// <summary>The quests the level up job runs: <see cref="LadderQuestSelection.Off"/> when <see cref="LadderQuests"/> is off, else <see cref="QuestSelection"/> or <see cref="LadderQuestSelection.On"/>.</summary>
    public LadderQuestSelection Quests => !LadderQuests ? LadderQuestSelection.Off : QuestSelection ?? LadderQuestSelection.On;

    /// <summary>The option that names the quest selection, kept one release as an override of the settings file's <c>[Quests]</c>.</summary>
    public const string LadderQuestsOption = "--autopilot-ladder-quests";

    /// <summary>True when <see cref="LadderQuestsOption"/> was given (or a caller set the selection): it decides her own quest picks for the run, over the settings file.</summary>
    public bool QuestsGiven { get; init; }

    /// <summary>True when the settings file's <c>[Quests]</c> decides her own quest picks: a file is read and no quest selection was given (<see cref="QuestsGiven"/>, <see cref="LadderQuests"/> off, a selection).</summary>
    public bool QuestsByFile => GroundRules is not null && !QuestsGiven && LadderQuests && QuestSelection is null;

    /// <summary>The one answer to "may she run this quest by herself at <paramref name="level"/>?": the settings file's, or the selection's when it overrides the file or no file is read.</summary>
    /// <param name="level">Her level.</param>
    /// <param name="completions">How many times a quest was completed (her quest timers), for the file's <c>once</c>; null: none was.</param>
    public AutopilotQuestPicks QuestPicks(int level, Func<string, int>? completions = null) => QuestsByFile ? AutopilotQuestPicks.OfFile(GroundRules!, level, completions) : AutopilotQuestPicks.OfSelection(Quests, Role);

    /// <summary>
    /// These options with the settings file while she plays (<see cref="SettingsLive"/>). When the file decides her quest picks (<see cref="QuestsByFile"/>) and the run is the level up job's own loop, every kill task of the
    /// catalog is carried (<see cref="KillTasks"/>, one object each for the process), and the file's word decides at each arm whether she starts a round.
    /// </summary>
    /// <param name="live">The settings file, or null when none was read.</param>
    public AutopilotOptions WithSettings(AutopilotSettingsLive? live)
    {
        var o = this with { SettingsLive = live, RungHoldsReportOnly = (live?.Rules ?? _groundRules)?.GatesIgnored ?? false };
        o = o with { KillTasks = [.. o.KillTasks.Where(t => QuestCatalog.WhyNotFor(t.Key, o.Role) is null)] }; // named on the command line, before the file said who plays
        return o.QuestsByFile && o.Job == AutopilotJob.LevelUp && o.Task.Kind == AutopilotTaskKind.Job && o.KillTasks.All(t => Autopilot.DailyQuests.Is(t.Key))
            ? o with { KillTasks = [.. QuestCatalog.For(o.Role).Where(AutopilotSettingsFile.IsKillTask).Select(q => new LadderKillTask(q)), .. o.KillTasks] }
            : o;
    }

    /// <summary><paramref name="tasks"/> with a kill task for each daily whose kill step has a ground and is not carried yet.</summary>
    private static IReadOnlyList<LadderKillTask> WithDailies(IReadOnlyList<LadderKillTask> tasks) =>
        [.. tasks, .. Autopilot.DailyQuests.All.Where(q => q.Steps.Any(s => s.Kind == QuestStepKind.Kill && s.Ground is not null) && tasks.All(t => t.Key != q.Key)).Select(q => new LadderKillTask(q) { DailyOn = true })];

    /// <summary>
    /// M6 14 guard task: the kill tasks the selection names (<see cref="LadderKillTask"/>: each selected quest with a kill step), one object each for the process (the options are parsed once and every run's options are copies, so every run
    /// shares what the server said of the counter). Empty by default: the ladder has never run a kill task unprompted.
    /// </summary>
    public IReadOnlyList<LadderKillTask> KillTasks { get; init; } = [];

    /// <summary>M6 item 14: the den run's order is a rehearsal (<see cref="DenRunRehearseOption"/>): the road as far as the Desert March Portal's approach at Danby's Outpost, then home; off by default.</summary>
    public bool DenRunRehearse { get; init; }

    /// <summary>
    /// M6 item 14 (the owner, 2026-11-13): the trial of a later rung's ground (<see cref="TrialGroundOption"/> with <see cref="TrialMinutesOption"/>), or null (the default: off). The one object of the process: the options are
    /// parsed once and every run's options are copies, so the runs share it (<see cref="LadderTrial"/>).
    /// </summary>
    public LadderTrial? Trial { get; init; }

    /// <summary>
    /// M6 14 (the move-on loop of 2026-11-14): the rungs a way out held by their approach in this process (<see cref="Autopilot.ApproachHolds"/>). One object, as <see cref="Trial"/>: the options are parsed once and every run's
    /// options are copies, so the host's restarts and the runs share it; a new options object (a test) starts empty.
    /// </summary>
    public ApproachHolds ApproachHolds { get; init; } = new();

    /// <summary>
    /// The ordered hunt of the process (<see cref="OrderLeases"/>). One object, as <see cref="ApproachHolds"/>: every run's options are copies, so the lease outlives the rung moves and the host's restarts it causes.
    /// </summary>
    public OrderLeases Leases { get; init; } = new();

    /// <summary>Shared across scenario changes within this character's run, like the first pick and leases.</summary>
    public Rating.GroundExperience GroundExperience { get; init; } = new();

    /// <summary>The wait of the first departure from town for the rating's start pick (<see cref="Rating.FirstPickGate"/>). One object, as <see cref="Leases"/>; unarmed it holds nothing.</summary>
    public Rating.FirstPickGate FirstPick { get; init; } = new();

    /// <summary>The pins and keeps of the process (<see cref="OrderPolicy"/>). One object, as <see cref="Leases"/>: every run's options are copies, so the policy outlives the runs and the host's restarts.</summary>
    public OrderPolicy Policy { get; init; } = new();

    /// <summary>
    /// M6 14 gate armour: the armour lines a way out sent her on a town trip for in this process (<see cref="Autopilot.GateArmourTrips"/>), so a restart on the rung under it does not take the same trip again. One object, as
    /// <see cref="ApproachHolds"/>.
    /// </summary>
    public GateArmourTrips GateArmourTrips { get; init; } = new();

    /// <summary>The factor on every watchdog bound (<see cref="AutopilotWatchdogs.BaseSeconds"/>; <c>--autopilot-watchdog-scale</c>, default 1).</summary>
    public double WatchdogScale { get; init; } = 1;

    /// <summary>The recoveries a cycle's watchdog trips may make before the next one stops the run (<c>--autopilot-watchdog-recoveries</c>, default <see cref="AutopilotWatchdogs.DefaultMaxRecoveries"/>).</summary>
    public int WatchdogRecoveries { get; init; } = AutopilotWatchdogs.DefaultMaxRecoveries;

    /// <summary>The seconds waited before each reconnect try, one entry a try (<c>--autopilot-reconnect-waits</c>, default <see cref="DefaultReconnectWaits"/>).</summary>
    public IReadOnlyList<double> ReconnectWaits { get; init; } = DefaultReconnectWaits;

    /// <summary>
    /// The run's tag (M5 4 F1, 4-R1): the checkpoint stores it, and a file written under another tag is another run's, set aside and named on the <c>checkpoint:</c> line. Empty (the default): none. Not a command-line option and no host sets it
    /// today: the gate's lane (<c>tools/smoke.ps1</c>'s autopilot step) has no per-round value at hand, and a round starts on a re-created character whose checkpoint is its own (M6 7 I2; TODO(m6-run-tag-host) if a lane ever needs one).
    /// </summary>
    public string RunTag { get; init; } = string.Empty;

    /// <summary>
    /// The parsed buff options the host passes (M5 4 F1, 4-R4's scenario half): the autopilot's upkeep reads the rebuff margin (<see cref="BuffOptions.RebuffMarginSeconds"/>) and the buff cycle's other settings from it, as the rebuff driver does,
    /// so the driver's margin and the upkeep's agree. Null (the default): the driver's defaults (<c>new BuffOptions()</c>).
    /// </summary>
    public BuffOptions? Buff { get; init; }

    /// <summary>
    /// M6 16 E5e2: the command line's <c>--buff-cast-chance</c> as the buff options read it (<see cref="BuffOptions.FromArguments"/>), or null when the command line did not give the option. Given, the fight casts at it
    /// whatever the job (the den-fight station keeps the command line's chance over the job's, <c>JourneyStations.DenFightBuff</c>), so the gear keeps read it too (<c>AutopilotScenario.FightCastChance</c>).
    /// </summary>
    public double? FightCastChanceGiven { get; init; }

    /// <summary>
    /// M6 item 0 a4: the job (<c>--autopilot-job</c>, default <see cref="AutopilotJob.Den"/>: M5's den job, unchanged). <see cref="AutopilotJob.LevelUp"/> is the <c>level up</c> job's first form: the ground is the ladder's rung for the
    /// character's level, re-read at each cycle's start (<see cref="AutopilotScenario.DecideRung"/>), and every cycle and the done line add a <c>[ladder]</c> line (report-only, D27).
    /// </summary>
    public AutopilotJob Job { get; init; } = AutopilotJob.Den;

    /// <summary>M6 6 MA: the task inside the install job (<c>--autopilot-task job|quest:&lt;key&gt;|errand</c>, default <see cref="AutopilotTask.Job"/>: the job's own loop).</summary>
    public AutopilotTask Task { get; init; } = AutopilotTask.Job;

    /// <summary><c>--autopilot-climber=NAME</c>: the character the level up job plays, and whose settings file it reads (default <see cref="LadderCharacter"/>). Any name: the file's <c>plays_as</c> decides whether she plays the ladder.</summary>
    public string Climber { get; init; } = LadderCharacter;

    /// <summary>The parse errors (empty when every option parsed).</summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>
    /// M5 7 F15 (7-F2): <c>--fight-drain-under</c> as the fight reads it (default <see cref="Scenarios.FightOptions.DefaultDrainUnderPercent"/>; 0 is the drain rule off). The autopilot reads it only to keep its own health stop under the
    /// fight's drain line (<see cref="HealthFloorPercent"/>); the fight itself parses and validates the option.
    /// </summary>
    public int DrainUnderPercent { get; init; } = Scenarios.FightOptions.DefaultDrainUnderPercent;

    /// <summary>M5 7 F23: <c>--fight-emergency-floor</c> as the fight reads it: the vitals guard's emergency line in the states outside the fight is the fight's own (the fight parses and validates the option).</summary>
    public int EmergencyFloorPercent { get; init; } = Scenarios.FightOptions.DefaultEmergencyFloorPercent;

    /// <summary>M5 7 F23: <c>--fight-emergency-safe</c> as the fight reads it (the guard's safe line).</summary>
    public int EmergencySafePercent { get; init; } = Scenarios.FightOptions.DefaultEmergencySafePercent;

    /// <summary>M5 7 F23: <c>--fight-emergency-margin</c> as the fight reads it.</summary>
    public int EmergencyMarginPercent { get; init; } = Scenarios.FightOptions.DefaultEmergencyMarginPercent;

    /// <summary>
    /// M6 2 f (2-R1): <c>--fight-loot</c> as the fight reads it (<see cref="Scenarios.FightOptions.Loot"/>; the parser sets it from the fight's options). The gear floor is bought only on a loot trip (the resupply's <c>Gear</c> is the fight's loot), so with it off
    /// the audit names a short floor (<c>floor short, loot off: no trip</c>) and forces no trip that cannot buy. The default of a hand-built options object is true (the audit assumes the floor is buyable unless told loot is off); <see cref="FromArguments"/> always sets it.
    /// </summary>
    public bool LootOn { get => SettingsLive?.Tuning?.For(AutopilotSettingsFile.LootKey)?.Loot ?? field; init; } = true;

    /// <summary>M5 7 F23: <c>--fight-heal-damage-weight</c> as the fight reads it (the guard's heal pick is the fight's).</summary>
    public double HealDamageWeight { get; init; } = Vitals.HealPick.DefaultDamageWeight;

    /// <summary>M5 7 F23: <c>--death-trip-aggro-m</c> as the death handler reads it: the aggro reach of the hostile watch (a living target within it holds the buff upkeep and the in-fight refresh; F19's registered distance).</summary>
    public double AggroReachMetres { get; init; } = Scenarios.DeathOptions.DefaultTripAggroMetres;

    /// <summary>
    /// M5 7 F15 (7-F2): the health share, in percent, under which the upkeep stops the fight for the keeper's heal. With the drain rule off (<see cref="DrainUnderPercent"/> 0) it is
    /// <see cref="AutopilotScenario.HealthFloorPercent"/> (50). With it on, D88's drain starts at <see cref="DrainUnderPercent"/> and runs until the safe line, so a stop at the same line would cut every drain short: the stop is
    /// then derived from the option, 60% of <c>--fight-drain-under</c> (30 at its default 50) and at most <see cref="AutopilotScenario.HealthFloorWithDrainPercent"/> (30), Lifestone's own numbers; the drains get the band between.
    /// </summary>
    public double HealthFloorPercent => DrainUnderPercent <= 0
        ? AutopilotScenario.HealthFloorPercent
        : Math.Min(AutopilotScenario.HealthFloorWithDrainPercent, DrainUnderPercent * 0.6);

    /// <summary>True when any stop rule is set (a run without one goes on until a stop request).</summary>
    public bool HasStopRule => Minutes > 0 || Level > 0;

    /// <summary>Parses the <c>--autopilot-*</c> options; other arguments are ignored.</summary>
    /// <param name="args">The user arguments.</param>
    public static AutopilotOptions FromArguments(IEnumerable<CommandLineArgument> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var all = args as IReadOnlyList<CommandLineArgument> ?? [.. args];
        var fight = Scenarios.FightOptions.FromArguments(all); // M5 7 F23: the guard's line is the fight's; the fight reports a bad value
        var reach = Scenarios.DeathOptions.FromArguments(all).TripAggroMetres;
        var o = new AutopilotOptions
        {
            EmergencyFloorPercent = fight.EmergencyFloorPercent,
            EmergencySafePercent = fight.EmergencySafePercent,
            EmergencyMarginPercent = fight.EmergencyMarginPercent,
            LootOn = fight.Loot,
            HealDamageWeight = fight.HealDamageWeight,
            AggroReachMetres = reach,
            FightCastChanceGiven = all.Any(a => a.Name == "--buff-cast-chance") ? BuffOptions.FromArguments(all).CastChance : null, // M6 16 E5e2: the buff options' own read of it (a bad value is theirs to report)
        };
        var errors = new List<string>();
        var denRun = false;
        var rehearse = false;
        string? trialGround = null;
        List<string>? holdGrounds = null;
        double? trialMinutesGiven = null;
        foreach (var argument in all)
        {
            var known = errors.Count;
            switch (argument.Name)
            {
                case "--autopilot-minutes":
                    var minutes = OptionValues.Double(argument, errors, o.Minutes);
                    if (errors.Count == known && minutes is >= 0 and <= MaxMinutes)
                    {
                        o = o with { Minutes = minutes };
                    }
                    else if (errors.Count == known)
                    {
                        errors.Add(string.Create(CultureInfo.InvariantCulture, $"{argument.Name}: '{argument.Value}' is not 0 (off) to {MaxMinutes:0} minutes"));
                    }

                    break;
                case "--autopilot-level":
                    var level = OptionValues.Int(argument, errors, o.Level);
                    if (errors.Count == known && level is >= 0 and <= MaxLevel)
                    {
                        o = o with { Level = level };
                    }
                    else if (errors.Count == known)
                    {
                        errors.Add(string.Create(CultureInfo.InvariantCulture, $"{argument.Name}: '{argument.Value}' is not 0 (off) to {MaxLevel}"));
                    }

                    break;
                case "--autopilot-trip-after-kills":
                    var kills = OptionValues.Int(argument, errors, o.TripAfterKills);
                    if (errors.Count == known && kills is >= 0 and <= MaxTripAfterKills)
                    {
                        o = o with { TripAfterKills = kills };
                    }
                    else if (errors.Count == known)
                    {
                        errors.Add(string.Create(CultureInfo.InvariantCulture, $"{argument.Name}: '{argument.Value}' is not 0 (off) to {MaxTripAfterKills}"));
                    }

                    break;
                case "--autopilot-watchdog-scale":
                    var scale = OptionValues.Double(argument, errors, o.WatchdogScale);
                    if (errors.Count == known && scale is >= MinWatchdogScale and <= MaxWatchdogScale)
                    {
                        o = o with { WatchdogScale = scale };
                    }
                    else if (errors.Count == known)
                    {
                        errors.Add(string.Create(CultureInfo.InvariantCulture, $"{argument.Name}: '{argument.Value}' is not {MinWatchdogScale} to {MaxWatchdogScale}"));
                    }

                    break;
                case WatchdogRecoveriesOption:
                    var recoveries = OptionValues.Int(argument, errors, o.WatchdogRecoveries);
                    if (errors.Count == known && recoveries is >= 0 and <= MaxWatchdogRecoveries)
                    {
                        o = o with { WatchdogRecoveries = recoveries };
                    }
                    else if (errors.Count == known)
                    {
                        errors.Add(string.Create(CultureInfo.InvariantCulture, $"{argument.Name}: '{argument.Value}' is not 0 to {MaxWatchdogRecoveries}"));
                    }

                    break;
                case "--autopilot-reconnect-waits":
                    if (ParseWaits(argument.Value) is { } waits)
                    {
                        o = o with { ReconnectWaits = waits };
                    }
                    else
                    {
                        errors.Add(string.Create(CultureInfo.InvariantCulture, $"{argument.Name}: '{argument.Value}' is not 1 to {MaxReconnectTries} comma-separated waits of 0 to {MaxReconnectWaitSeconds:0} seconds"));
                    }

                    break;
                case "--fight-drain-under":
                    var drainUnder = OptionValues.Int(argument, new List<string>(), o.DrainUnderPercent); // the fight reports a bad value; here a bad one keeps the default
                    if (drainUnder is >= 0 and <= 100)
                    {
                        o = o with { DrainUnderPercent = drainUnder };
                    }

                    break;
                case "--autopilot-job":
                    var job = Array.IndexOf([.. JobNames], (argument.Value ?? string.Empty).Trim());
                    if (job >= 0)
                    {
                        o = o with { Job = (AutopilotJob)job };
                    }
                    else
                    {
                        errors.Add($"{argument.Name}: '{argument.Value}' is not one of {string.Join(", ", JobNames)}");
                    }

                    break;
                case "--autopilot-climber":
                    if (!string.IsNullOrWhiteSpace(argument.Value))
                    {
                        o = o with { Climber = argument.Value.Trim() };
                    }
                    else
                    {
                        errors.Add($"{argument.Name}: '{argument.Value}' is not a character's name");
                    }

                    break;
                case "--autopilot-task":
                    if (AutopilotTask.TryParse(argument.Value ?? string.Empty, out var taskValue, out var taskError))
                    {
                        if (taskValue.Kind == AutopilotTaskKind.Quest && !QuestCatalog.All.Any(q => q.Key == taskValue.QuestKey))
                        {
                            errors.Add($"{argument.Name}: no quest has the key '{taskValue.QuestKey}'");
                        }
                        else
                        {
                            o = o with { Task = taskValue };
                        }
                    }
                    else
                    {
                        errors.Add($"{argument.Name}: {taskError}");
                    }

                    break;
                case HourLoadOption:
                    o = o with { HourLoad = o.HourLoad with { On = OptionValues.Switch(argument, errors, o.HourLoad.On) } };
                    break;
                case HourTripOption:
                    o = o with { HourTrip = OptionValues.Switch(argument, errors, o.HourTrip) };
                    break;
                case "--autopilot-hour-load-minutes":
                    var hourMinutes = OptionValues.Double(argument, errors, o.HourLoad.Minutes);
                    if (errors.Count == known && hourMinutes is > 0 and <= Mage.CycleLoadSettings.MaxMinutes)
                    {
                        o = o with { HourLoad = o.HourLoad with { Minutes = hourMinutes } };
                    }
                    else if (errors.Count == known)
                    {
                        errors.Add(string.Create(CultureInfo.InvariantCulture, $"{argument.Name}: '{argument.Value}' is not more than 0 and at most {Mage.CycleLoadSettings.MaxMinutes:0} minutes"));
                    }

                    break;
                case "--autopilot-hour-load-top":
                    var top = OptionValues.Int(argument, errors, o.HourLoad.TopPercent);
                    if (errors.Count == known && top is >= Mage.CycleLoadSettings.MinTopPercent and <= Mage.CycleLoadSettings.MaxTopPercent)
                    {
                        o = o with { HourLoad = o.HourLoad with { TopPercent = top } };
                    }
                    else if (errors.Count == known)
                    {
                        errors.Add(string.Create(CultureInfo.InvariantCulture, $"{argument.Name}: '{argument.Value}' is not {Mage.CycleLoadSettings.MinTopPercent} to {Mage.CycleLoadSettings.MaxTopPercent} (percent of the capacity)"));
                    }

                    break;
                case "--autopilot-buff-bot":
                    o = o with { BuffBot = OptionValues.Switch(argument, errors, o.BuffBot) };
                    break;
                case HubGemOption:
                    o = o with { HubGem = OptionValues.Switch(argument, errors, true) };
                    break;
                case KojiPortalsOption:
                    o = o with { KojiPortals = OptionValues.Switch(argument, errors, false) };
                    break;
                case "--autopilot-gate-scrolls-first": // GateScrollRule.Option
                    o = o with { GateScrollsFirst = OptionValues.Switch(argument, errors, o.GateScrollsFirst) };
                    break;
                case ManaChargesAtOnceOption:
                    o = o with { ManaChargesAtOnce = OptionValues.Switch(argument, errors, false) };
                    break;
                case "--quest-exit-recall": // QuestExitRecallRule.Option
                    o = o with { QuestExitRecall = OptionValues.Switch(argument, errors, false) };
                    break;
                case "--autopilot-gate-first": // GateFirstRule.Option
                    o = o with { GateFirst = OptionValues.Switch(argument, errors, false) };
                    break;
                case VillaOption:
                    o = o with { Villa = OptionValues.Switch(argument, errors, o.Villa) };
                    break;
                case "--villa-walk-only":
                    o = o with { VillaWalkOnly = OptionValues.Switch(argument, errors, o.VillaWalkOnly) };
                    break;
                case FinishOption:
                    if (FinishRule.Parse(argument.Value, out var finishError) is { } finish)
                    {
                        o = o with { Finish = finish };
                    }
                    else
                    {
                        errors.Add($"{argument.Name}: {finishError}");
                    }

                    break;
                case "--autopilot-villa-account-age":
                    switch (argument.Value)
                    {
                        case "off" or "none":
                            o = o with { VillaAccountAge = false };
                            break;
                        case "ace":
                            o = o with { VillaAccountAge = true };
                            break;
                        default:
                            errors.Add($"{argument.Name}: '{argument.Value}' is not off or ace");
                            break;
                    }

                    break;
                case EarlySupplyVisitOption:
                    o = o with { EarlySupplyVisit = OptionValues.Switch(argument, errors, o.EarlySupplyVisit) };
                    break;
                case TrophyDescentOption:
                    o = o with { TrophyDescent = OptionValues.Switch(argument, errors, o.TrophyDescent) };
                    break;
                case VisitScrollsOption:
                    o = o with { VisitScrolls = OptionValues.Switch(argument, errors, o.VisitScrolls) };
                    break;
                case EverySpellOption:
                    o = o with { EverySpell = OptionValues.Switch(argument, errors, o.EverySpell) };
                    break;
                case TravelLightOption:
                    o = o with { TravelLight = OptionValues.Switch(argument, errors, o.TravelLight) };
                    break;
                case LightTownStockOption:
                    o = o with { LightTownStock = OptionValues.Switch(argument, errors, o.LightTownStock) };
                    break;
                case SelfBuffCutoverOption:
                    switch (argument.Value)
                    {
                        case "off":
                            o = o with { SelfBuffCutover = SelfBuffCutover.Off };
                            break;
                        case "report":
                            o = o with { SelfBuffCutover = SelfBuffCutover.Report };
                            break;
                        case "on" or "":
                            o = o with { SelfBuffCutover = SelfBuffCutover.On };
                            break;
                        default:
                            errors.Add($"{argument.Name}: '{argument.Value}' is not off, report or on");
                            break;
                    }

                    break;
                case DailyQuestsOption:
                    if (Autopilot.DailyQuests.ModeOf(argument.Value) is { } daily)
                    {
                        o = o with { DailyQuests = daily };
                    }
                    else
                    {
                        errors.Add($"{argument.Name}: '{argument.Value}' is not off, report or on");
                    }

                    break;
                case TownSaleOption:
                    if (Scenarios.Journey.TownSale.ModeOf(argument.Value) is { } townSale)
                    {
                        o = o with { TownSale = townSale };
                    }
                    else
                    {
                        errors.Add($"{argument.Name}: '{argument.Value}' is not off, report or on");
                    }

                    break;
                case OutfitScoreOption:
                    o = o with { OutfitScore = GearJudgeModeOf(argument, errors, o.OutfitScore) };
                    break;
                case OutfitSearchOption:
                    o = o with { OutfitSearch = GearJudgeModeOf(argument, errors, o.OutfitSearch) };
                    break;
                case GearKeepOption:
                    o = o with { GearKeep = GearJudgeModeOf(argument, errors, o.GearKeep) };
                    break;
                case GearSparesOption:
                    o = o with { GearSpares = GearJudgeModeOf(argument, errors, o.GearSpares) };
                    break;
                case OutfitOutdoorOption:
                    o = o with { OutfitOutdoor = GearJudgeModeOf(argument, errors, o.OutfitOutdoor) };
                    break;
                case OutfitArmourOption:
                    o = o with { OutfitArmour = GearJudgeModeOf(argument, errors, o.OutfitArmour) };
                    break;
                case OutfitFieldOption:
                    o = o with { OutfitField = GearJudgeModeOf(argument, errors, o.OutfitField) };
                    break;
                case BuffBotTurnFileOption:
                    if (string.IsNullOrWhiteSpace(argument.Value))
                    {
                        errors.Add($"{argument.Name}: needs a path (relative to the repository)");
                    }
                    else
                    {
                        o = o with { BuffBotTurnFile = argument.Value.Trim() };
                    }

                    break;
                case "--autopilot-buff-bot-word":
                    if (BuffBotWire.ProfileOf(argument.Value) is { } botProfile)
                    {
                        o = o with { BuffBotWord = botProfile };
                    }
                    else
                    {
                        errors.Add($"{argument.Name}: '{argument.Value}' is not a word the buff bot knows ({string.Join(", ", BuffBotWire.Profiles.SelectMany(p => p.Words))})");
                    }

                    break;
                case StartQuestOption:
                    // M6 14: one key of the quest catalog; the level gate is read at the run's start
                    if (argument.Value is { Length: > 0 } startKey && QuestCatalog.All.Any(q => q.Key == startKey))
                    {
                        o = o with { StartQuest = startKey };
                    }
                    else
                    {
                        errors.Add($"{argument.Name}: '{argument.Value}' is no quest of the catalog ({string.Join(", ", QuestCatalog.All.Select(q => q.Key))})");
                    }

                    break;
                case LadderQuestsOption:
                    if (LadderQuestSelection.Parse(argument.Value ?? string.Empty, QuestCatalog.All, out var selectionError) is { } selection)
                    {
                        // M6 14 guard task: on, off, or a selection of the quest catalog's keys; a kill task among them is one object for the process
                        o = o with
                        {
                            QuestsGiven = true,
                            LadderQuests = !selection.IsOff,
                            QuestSelection = selection.IsOn || selection.IsOff ? null : selection,
                            KillTasks = selection.Keys is { } keys ? [.. QuestCatalog.All.Where(q => keys.Contains(q.Key, StringComparer.Ordinal) && AutopilotSettingsFile.IsKillTask(q)).Select(q => new LadderKillTask(q))] : [],
                        };
                    }
                    else
                    {
                        errors.Add($"{argument.Name}: {selectionError}");
                    }

                    break;
                case DenRunOption:
                    denRun = OptionValues.Switch(argument, errors, denRun);
                    break;
                case DenRunRehearseOption:
                    rehearse = OptionValues.Switch(argument, errors, rehearse);
                    break;
                case "--autopilot-test-death":
                    o = o with { TestDeath = OptionValues.Switch(argument, errors, o.TestDeath) };
                    break;
                case TrialGroundOption:
                    if (Scenarios.FightOptions.GroundError(argument.Value, Grounds.GroundSwitches.Of(all)) is { } groundError)
                    {
                        errors.Add($"{argument.Name}: {groundError}");
                    }
                    else
                    {
                        trialGround = argument.Value!.Trim();
                    }

                    break;
                case HoldGroundsOption:
                    // M6 14 (live 2026-11-14 19:43, ladder16: the climber died in the Tusker Armory on her first visit, and the ladder at 65 sends her back to it): grounds held for the session by name at launch
                    holdGrounds ??= [];
                    foreach (var key in (argument.Value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        if (Scenarios.FightOptions.GroundError(key, Grounds.GroundSwitches.Of(all)) is { } holdError)
                        {
                            errors.Add($"{argument.Name}: {holdError}");
                        }
                        else
                        {
                            holdGrounds.Add(key);
                        }
                    }

                    if (holdGrounds.Count == 0 && errors.Count == known)
                    {
                        errors.Add($"{argument.Name}: names no ground (a comma-separated list of ground keys, as tusker-armory)");
                    }

                    break;
                case TrialMinutesOption:
                    var trialMinutes = OptionValues.Double(argument, errors, LadderTrial.DefaultMinutes);
                    if (errors.Count == known && trialMinutes is > 0 and <= LadderTrial.MaxMinutes)
                    {
                        trialMinutesGiven = trialMinutes;
                    }
                    else if (errors.Count == known)
                    {
                        errors.Add(string.Create(CultureInfo.InvariantCulture, $"{argument.Name}: '{argument.Value}' is not more than 0 and at most {LadderTrial.MaxMinutes:0} minutes"));
                    }

                    break;
            }
        }

        if (trialGround is not null || trialMinutesGiven is not null)
        {
            // M6 item 14 (the trial switch): the level up job's own loop only; the minutes are read only with a ground
            if (trialGround is null)
            {
                errors.Add($"{TrialMinutesOption}: is read only with {TrialGroundOption}");
            }
            else if (o.Job != AutopilotJob.LevelUp)
            {
                errors.Add($"{TrialGroundOption}: the trial is the level up job's (--autopilot-job {JobName(AutopilotJob.LevelUp)}); the job is {JobName(o.Job)}");
            }
            else if (o.Task.Kind != AutopilotTaskKind.Job || denRun || rehearse)
            {
                errors.Add($"{TrialGroundOption}: the trial is the level up job's own loop (--autopilot-task job); the task is {(denRun || rehearse ? AutopilotTask.DenRun.Name : o.Task.Name)}");
            }
            else
            {
                o = o with { Trial = new LadderTrial(trialGround, trialMinutesGiven ?? LadderTrial.DefaultMinutes) };
            }
        }

        if (rehearse)
        {
            // M6 item 14: a rehearsal is the den run's order with its road cut short: it names the order by itself.
            denRun = true;
            o = o with { DenRunRehearse = true };
        }

        if (denRun)
        {
            // M6 item 14: the order is the den-run task; another task named beside it is a contradiction, never a silent choice.
            if (o.Task.Kind is AutopilotTaskKind.Quest or AutopilotTaskKind.Errand)
            {
                errors.Add($"{DenRunOption}: the den run is a task of its own and --autopilot-task names another ({o.Task.Name}); give one of them");
            }
            else
            {
                o = o with { Task = AutopilotTask.DenRun };
            }
        }

        if (o.Task.Kind == AutopilotTaskKind.DenRun && o.Job != AutopilotJob.LevelUp)
        {
            errors.Add($"{DenRunOption}: the den run is the level up job's order (--autopilot-job {JobName(AutopilotJob.LevelUp)}); the job is {JobName(o.Job)}");
        }

        if (o.DailyQuests == DailyQuestMode.On && o.Job == AutopilotJob.LevelUp && o.Task.Kind == AutopilotTaskKind.Job)
        {
            o = o with { KillTasks = WithDailies(o.KillTasks) }; // a daily whose hunt has no ground yet stays out: the home pass names it
        }

        if (o.KillTasks.Count > 0 && (o.Job != AutopilotJob.LevelUp || o.Task.Kind != AutopilotTaskKind.Job))
        {
            // M6 14 guard task: a kill task is the level up job's own loop's (its hunt takes the place of her rung's ground)
            errors.Add($"--autopilot-ladder-quests: the kill task {string.Join(", ", o.KillTasks.Select(t => t.Key))} is the level up job's own loop's (--autopilot-job {JobName(AutopilotJob.LevelUp)}, --autopilot-task job); the job is {JobName(o.Job)}, the task {o.Task.Name}");
        }

        if (o.StartQuest is { } start && (o.Job != AutopilotJob.LevelUp || o.Task.Kind != AutopilotTaskKind.Job))
        {
            // M6 14: the start quest is the level up job's own loop's (the ladder goes on after it)
            errors.Add($"{StartQuestOption}: the start quest {start} is the level up job's own loop's (--autopilot-job {JobName(AutopilotJob.LevelUp)}, --autopilot-task job); the job is {JobName(o.Job)}, the task {o.Task.Name}");
        }

        foreach (var key in holdGrounds ?? [])
        {
            o.ApproachHolds.NoteLaunch(key, $"held for the session by {HoldGroundsOption} (named at launch)"); // every way out reads it as a crossing given up, by name; no price and no report mode releases it
        }

        return o with { Errors = errors, HoldGrounds = holdGrounds?.AsReadOnly() };
    }

    /// <summary>M6 item 14 (the owner, 2026-11-12): the den run's order, off by default (<c>--autopilot-den-run</c>): the task <see cref="AutopilotTask.DenRun"/> inside the level up job.</summary>
    public const string DenRunOption = "--autopilot-den-run";

    /// <summary>M6 item 14: the den run's rehearsal, off by default (<c>--autopilot-den-run-rehearse</c>): the order with its road cut short of the Desert March Portal (<see cref="DenRunRehearse"/>).</summary>
    public const string DenRunRehearseOption = "--autopilot-den-run-rehearse";

    /// <summary>M6 item 14 (the owner, 2026-11-13): the trial's ground, off by default (<c>--autopilot-trial-ground</c>): a later rung's ground the level up job hunts for a while in place of its own rung (<see cref="Trial"/>).</summary>
    public const string TrialGroundOption = "--autopilot-trial-ground";

    /// <summary>
    /// M6 14 (live 2026-11-14 19:43: a death on the Tusker Armory's first visit, and the ladder at level 65 sends her back): grounds held for the session, named at launch (<c>--autopilot-hold-grounds=key[,key]</c>, default none). Each
    /// is noted in <see cref="ApproachHolds"/> as a crossing given up, so every way out holds it by name and the ladder hunts the rung before it or the rung's other ground. It is an order, not a judgement: it binds under
    /// <c>gates = ignore</c> too (<see cref="ApproachHolds.NoteLaunch"/>). Kept one release beside the settings file (M6 D148): given, it overrides the file's words for the ladder this run.
    /// </summary>
    public const string HoldGroundsOption = "--autopilot-hold-grounds";

    /// <summary>The option that picks which of the character's settings files is read (<see cref="AutopilotSettingsFile.NameFor"/>); the host reads it before these options are parsed.</summary>
    public const string SettingsOption = "--settings";

    /// <summary>The words that make <see cref="RungHoldsReportOnly"/> true, for the log: the settings file's.</summary>
    public const string RungHoldsWords = "gates = ignore";

    /// <summary>An <c>off|report|on</c> value of the gear judges' options; a bad value is an error and leaves <paramref name="held"/>.</summary>
    private static Quartermaster.GearJudgeMode GearJudgeModeOf(CommandLineArgument argument, List<string> errors, Quartermaster.GearJudgeMode held)
    {
        switch (argument.Value)
        {
            case "off":
                return Quartermaster.GearJudgeMode.Off;
            case "report":
                return Quartermaster.GearJudgeMode.Report;
            case "on":
                return Quartermaster.GearJudgeMode.On;
            default:
                errors.Add($"{argument.Name}: '{argument.Value}' is not off, report or on");
                return held;
        }
    }

    /// <summary>
    /// The lines the gear judges' options log at a run's start: what each of <c>--outfit-score</c>, <c>--outfit-search</c>, <c>--gear-keep</c>, <c>--outfit-outdoor</c>, <c>--outfit-armour</c> and <c>--outfit-field</c> does, or the named
    /// TODO of one asked for without the judge it needs.
    /// </summary>
    public IReadOnlyList<string> GearJudgeLines()
    {
        var lines = new List<string>();
        if (OutfitScore != Quartermaster.GearJudgeMode.Off)
        {
            lines.Add($"gear: the outfit score is {OutfitScore.ToString().ToLowerInvariant()} ({OutfitScoreOption}): the wear judges check survival and rank whole outfits mainly by active cantrips{(OutfitScore == Quartermaster.GearJudgeMode.Report ? ", written beside their own verdict, which is acted on" : ", and act on it")}");
        }

        if (OutfitSearch != Quartermaster.GearJudgeMode.Off)
        {
            lines.Add(OutfitScore == Quartermaster.GearJudgeMode.Off
                ? Quartermaster.OutfitScoreDesk.SearchNeedsScoreTodo
                : $"gear: the outfit search is {OutfitSearch.ToString().ToLowerInvariant()} ({OutfitSearchOption}): the town visit plans whole outfits, jewellery in, for her ground, the next two and the lore she reaches{(OutfitSearch == Quartermaster.GearJudgeMode.Report ? ", written beside the set rule's plan, which is acted on" : ", and acts on them")}");
        }

        if (GearKeep != Quartermaster.GearJudgeMode.Off)
        {
            lines.Add(OutfitSearch == Quartermaster.GearJudgeMode.Off || OutfitScore == Quartermaster.GearJudgeMode.Off
                ? Quartermaster.OutfitScoreDesk.KeepNeedsSearchTodo
                : $"gear: the gear keep is {GearKeep.ToString().ToLowerInvariant()} ({GearKeepOption}): what she banks, stores and sells is the keep of her outfits for her ground, the next two, the lore she reaches and her jobs{(GearKeep == Quartermaster.GearJudgeMode.Report ? ", written with 'would' while no gear is banked, stored or sold by it" : ", and it acts")}");
        }

        if (GearSpares != Quartermaster.GearJudgeMode.Off && GearKeep != Quartermaster.GearJudgeMode.Off && OutfitSearch != Quartermaster.GearJudgeMode.Off && OutfitScore != Quartermaster.GearJudgeMode.Off)
        {
            lines.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"gear: the spare rule is {GearSpares.ToString().ToLowerInvariant()} ({GearSparesOption}): the keep holds the best stand-in for each piece of a planned outfit that recovers {Quartermaster.GearKeep.SpareBar * 100:0}% of it or more, and lets go a piece whose magic waits past the Arcane Lore she reaches in {Quartermaster.GearKeep.HorizonLevels} levels{(GearSpares == Quartermaster.GearJudgeMode.Report ? "; a piece only the bar or the horizon lets go stays as the lowest spare, written with 'would'" : ", and it acts")}"));
        }

        if (OutfitOutdoor != Quartermaster.GearJudgeMode.Off)
        {
            lines.Add(OutfitScore == Quartermaster.GearJudgeMode.Off
                ? Quartermaster.OutfitScoreDesk.OutdoorNeedsScoreTodo
                : $"gear: the all-around outfit is {OutfitOutdoor.ToString().ToLowerInvariant()} ({OutfitOutdoorOption}): on an outdoor ground the outfit score ranks her outfit by the dungeon grounds of her ladder ahead{(OutfitOutdoor == Quartermaster.GearJudgeMode.Report ? ", written with 'would' while the judges of before act" : ", and acts on it")}");
        }

        if (OutfitArmour != Quartermaster.GearJudgeMode.Off)
        {
            lines.Add(OutfitSearch == Quartermaster.GearJudgeMode.Off || OutfitScore == Quartermaster.GearJudgeMode.Off
                ? Quartermaster.OutfitScoreDesk.ArmourNeedsSearchTodo
                : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"gear: the outfit armour key is {OutfitArmour.ToString().ToLowerInvariant()} ({OutfitArmourOption}): among outfits she survives in, less health lost per fight earns extra credit{(OutfitArmour == Quartermaster.GearJudgeMode.Report ? ", written as 'outfit armour (report): would choose' beside the search's pick, which is acted on" : ", and the search acts on it")}"));
        }

        if (OutfitField != Quartermaster.GearJudgeMode.Off)
        {
            lines.Add(OutfitSearch != Quartermaster.GearJudgeMode.On || OutfitScore == Quartermaster.GearJudgeMode.Off
                ? Quartermaster.OutfitScoreDesk.FieldNeedsSearchTodo
                : $"gear: the re-check in the field is {OutfitField.ToString().ToLowerInvariant()} ({OutfitFieldOption}): a piece she loots that the outfit search could weigh runs the wear pick at the hunt's next quiet moment{(OutfitField == Quartermaster.GearJudgeMode.Report ? ", written with 'would' while nothing is worn" : ", and she wears what it picks")}");
        }

        return lines;
    }

    /// <summary>The option that names <see cref="SelfBuffCutover"/>.</summary>
    public const string SelfBuffCutoverOption = "--autopilot-self-buff-cutover";

    /// <summary>The option that names <see cref="DailyQuests"/>.</summary>
    public const string DailyQuestsOption = "--daily-quests";

    /// <summary>The option that names <see cref="HubGem"/>.</summary>
    public const string HubGemOption = "--hub-gem";

    /// <summary>The option that names <see cref="BuffBotTurnFile"/>.</summary>
    public const string BuffBotTurnFileOption = "--autopilot-buff-bot-turn-file";

    /// <summary>The option that names <see cref="KojiPortals"/>.</summary>
    public const string KojiPortalsOption = "--koji-portals";

    /// <summary>The option that names <see cref="TownSale"/>.</summary>
    public const string TownSaleOption = "--autopilot-town-sale";

    /// <summary>The option that names <see cref="EverySpell"/>.</summary>
    public const string EverySpellOption = "--autopilot-every-spell";

    /// <summary>Bring the supply visit forward when a newly opened hunt clears the switching margin.</summary>
    public const string EarlySupplyVisitOption = "--autopilot-early-supply-visit";

    /// <summary>Allow a timed one-way descent for a due trophy before an early supply visit.</summary>
    public const string TrophyDescentOption = "--autopilot-trophy-descent";

    /// <summary>Learn planned upgrades at a counter already on the trip when cash and pack space allow.</summary>
    public const string VisitScrollsOption = "--autopilot-visit-scrolls";

    /// <summary>The option that names <see cref="LightTownStock"/>.</summary>
    public const string LightTownStockOption = "--autopilot-light-town-stock";

    /// <summary>The option that names <see cref="Villa"/>.</summary>
    public const string VillaOption = "--autopilot-villa";

    /// <summary>The option that names whether <see cref="HourLoad"/> is on.</summary>
    public const string HourLoadOption = "--autopilot-hour-load";

    /// <summary>The option that names <see cref="HourTrip"/>.</summary>
    public const string HourTripOption = "--autopilot-hour-trip";

    /// <summary>The option that names <see cref="WatchdogRecoveries"/>.</summary>
    public const string WatchdogRecoveriesOption = "--autopilot-watchdog-recoveries";

    /// <summary>M6 item 14: the trial's minutes of fight time from her first kill there (<c>--autopilot-trial-minutes</c>, default <see cref="LadderTrial.DefaultMinutes"/>).</summary>
    public const string TrialMinutesOption = "--autopilot-trial-minutes";

    private static double[]? ParseWaits(string? text)
    {
        var parts = (text ?? string.Empty).Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length is < 1 or > MaxReconnectTries)
        {
            return null;
        }

        var waits = new double[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var w) || !double.IsFinite(w) || w < 0 || w > MaxReconnectWaitSeconds)
            {
                return null;
            }

            waits[i] = w;
        }

        return waits;
    }

    /// <summary>The options as the run logs them, in invariant culture.</summary>
    public override string ToString() => string.Create(
        CultureInfo.InvariantCulture,
        $"minutes={(Minutes > 0 ? Minutes.ToString("0.#", CultureInfo.InvariantCulture) : "off")} level={(Level > 0 ? Level.ToString(CultureInfo.InvariantCulture) : "off")} trip_after_kills={(TripAfterKills > 0 ? TripAfterKills.ToString(CultureInfo.InvariantCulture) : "off")} test_death={(TestDeath ? "on" : "off")}{(Job == AutopilotJob.Den ? string.Empty : " job=" + JobName(Job))}{(BuffBot ? string.Empty : " buff_bot=off")}{(KojiPortals is { } koji ? " koji_portals=" + (koji ? "on" : "off") : string.Empty)}{(Villa ? string.Empty : " villa=off")}{(GateScrollsFirst ? string.Empty : " gate_scrolls_first=off")}{(QuestExitRecall ? " quest_exit_recall=on" : string.Empty)}{(Finish == FinishGoals.None ? string.Empty : " finish=" + FinishRule.Text(Finish))}{(VillaAccountAge ? " villa_account_age=ace" : string.Empty)}{(EverySpell ? string.Empty : " every_spell=off")}{(EarlySupplyVisit ? string.Empty : " early_supply_visit=off")}{(TrophyDescent ? string.Empty : " trophy_descent=off")}{(VisitScrolls ? string.Empty : " visit_scrolls=off")}{(ReferenceEquals(BuffBotProfile, BuffBotWire.Default) ? string.Empty : " buff_bot_word=" + BuffBotProfile.Key)}{(BuffBotTurnFile is null ? string.Empty : " buff_bot_turn_file=" + BuffBotTurnFile)}{(!LadderQuests ? " ladder_quests=off" : QuestSelection is { } chosen ? " ladder_quests=" + chosen.Text : string.Empty)}{(Trial is { } trial ? " " + trial : string.Empty)}{(HourLoad == new Mage.CycleLoadSettings() ? string.Empty : " hour_load=" + (HourLoad.On ? string.Create(CultureInfo.InvariantCulture, $"{HourLoad.Minutes:0.#}m/{HourLoad.TopPercent}%") : "off"))}");

    /// <summary>The command-line name of <paramref name="job"/> (<see cref="JobNames"/>).</summary>
    /// <param name="job">A job.</param>
    public static string JobName(AutopilotJob job) => JobNames[(int)job];

    /// <summary>The watchdogs' and the reconnect's settings as the run logs them (after <see cref="ToString"/>), in invariant culture.</summary>
    public string Resilience => string.Create(
        CultureInfo.InvariantCulture,
        $"watchdog_scale={WatchdogScale:0.##} watchdog_recoveries={WatchdogRecoveries} reconnect_waits={string.Join(',', ReconnectWaits.Select(w => w.ToString("0.#", CultureInfo.InvariantCulture)))}");
}

/// <summary>The autopilot's jobs (<c>--autopilot-job</c>; M6 item 0 a4).</summary>
public enum AutopilotJob
{
    /// <summary>M5's den job: the ground is the journey's (<c>--fight-ground</c>), the character BSD Mage.</summary>
    Den,

    /// <summary>The <c>level up</c> job (M6 DoD 2-5, its first form): the ground is the ladder's rung for the character's level, the character the ladder's (<see cref="AutopilotOptions.LadderCharacter"/>).</summary>
    LevelUp,
}
