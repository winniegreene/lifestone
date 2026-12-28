using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// What a quest's hold waits for in coin (<c>[QuestCash]</c>): <c>gate</c> (<see cref="Pyreals"/> null), the focus the plan names first and the next rung's gate scrolls she lacks, or a whole number of pyreals (1 or more) her coin
/// with the carried loot's payout must reach.
/// </summary>
/// <param name="Pyreals">The pyreals, or null for <c>gate</c>.</param>
public readonly record struct QuestCashWant(long? Pyreals)
{
    /// <summary>The word of the <c>gate</c> value.</summary>
    public const string GateWord = "gate";

    /// <summary>True for <c>gate</c>.</summary>
    public bool IsGate => Pyreals is null;

    /// <summary>The file's text: <c>gate</c> or the number.</summary>
    public override string ToString() => Pyreals is { } n ? n.ToString(CultureInfo.InvariantCulture) : GateWord;
}

/// <summary>Whether the entry gates hold her (<c>gates</c>). The fights' own retreats stay either way.</summary>
public enum AutopilotGates
{
    /// <summary>The entry gates are read and hold her (today's behaviour).</summary>
    Check,

    /// <summary>The entry gates (level bands, buffs, quests, the rating's survive verdict) do not hold her.</summary>
    Ignore,
}

/// <summary>How the character plays (<c>plays_as</c>): the one word the character's policy follows (<see cref="Mage.CharacterPolicy"/>).</summary>
public enum AutopilotPlaysAs
{
    /// <summary>Any other character: BSD Mage, a fighter, a test character. The default of a file with no such line.</summary>
    Other,

    /// <summary>A war mage, built and played by the war mage's ladder (the level up job's character).</summary>
    Climber,

    /// <summary>A swordsman with a shield, built and played by the fighter's ladder (the level up job's character too).</summary>
    Fighter,
}

/// <summary>What she does when a supply runs low (<c>restock</c>).</summary>
public enum AutopilotRestock
{
    /// <summary>A buy trip (today's behaviour).</summary>
    Trip,

    /// <summary>The server mod grants the supply; only for a character whose rules allow cheats.</summary>
    Grant,

    /// <summary>She stops.</summary>
    Stop,
}

/// <summary>Who may send her to a ground (<c>[Grounds]</c>).</summary>
public enum AutopilotGroundUse
{
    /// <summary>Nothing sends her there.</summary>
    Never,

    /// <summary>Only a hunt order from the keyboard or the MCP; the default of a ground not in the file.</summary>
    Command,

    /// <summary>The ladder or the rating may pick it when its gate allows; a ground given a level range is this between its levels (<see cref="AutopilotSettings.Ranges"/>).</summary>
    Auto,
}

/// <summary>Whether she keeps an item (<c>[Items]</c>); an item not in the file is kept.</summary>
public enum AutopilotItemKeep
{
    /// <summary>Kept.</summary>
    Keep,

    /// <summary>Dropped.</summary>
    Drop,
}

/// <summary>Who may start a quest, a kill task or a trophy turn-in (<c>[Quests]</c>).</summary>
public enum AutopilotQuestUse
{
    /// <summary>Nothing runs it: no pick of her own, no menu row, no order.</summary>
    Off,

    /// <summary>Only an order from the keyboard or the MCP; the first file's word for a kill task.</summary>
    Command,

    /// <summary>She may run it by herself whenever its own rules (its level band, its gate, its timer) allow; a quest given levels is this at those levels (<see cref="AutopilotSettings.QuestLevels"/>).</summary>
    Auto,

    /// <summary>She may run it by herself, as <see cref="Auto"/>, until it has been completed once. From then on it is <see cref="Command"/>: only an order runs it again.</summary>
    Once,
}

/// <summary>A quest's levels in <c>[Quests]</c>, both ends inclusive: <c>65</c> is from 65 up (<see cref="To"/> null), <c>60-80</c> between the two. The quest is <c>auto</c> there and <c>command</c> elsewhere.</summary>
public sealed record AutopilotQuestLevels(int From, int? To)
{
    /// <summary>True when <paramref name="level"/> is in the levels.</summary>
    public bool Holds(int level) => level >= From && (To is not { } to || level <= to);

    /// <inheritdoc/>
    public override string ToString() => To is { } to ? string.Create(CultureInfo.InvariantCulture, $"{From}-{to}") : From.ToString(CultureInfo.InvariantCulture);
}

/// <summary>A ground's level range in <c>[Grounds]</c>, both ends inclusive: the ground is <c>auto</c> between them and <c>command</c> outside.</summary>
public sealed record AutopilotLevelRange(int From, int To)
{
    /// <summary>True when <paramref name="level"/> is in the range.</summary>
    public bool Holds(int level) => level >= From && level <= To;

    /// <inheritdoc/>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{From}-{To}");
}

/// <summary>
/// A level band and its grounds, the first one then the alternates in order, both ends inclusive: the levels where the same grounds' ranges hold (<see cref="AutopilotSettings.Ladder"/>), or a line of an old <c>[Ladder]</c>
/// section, read only to be turned into ranges (<see cref="AutopilotSettingsFile.ConvertLadder"/>).
/// </summary>
public sealed record AutopilotLadderBand(int From, int To, IReadOnlyList<string> Grounds)
{
    /// <summary>True when <paramref name="level"/> is in the band.</summary>
    public bool Holds(int level) => level >= From && level <= To;

    /// <summary>True when the two bands share a level.</summary>
    public bool Overlaps(AutopilotLadderBand other) => other is not null && From <= other.To && other.From <= To;
}

/// <summary>The game's graphics at its start (<c>[Display] graphics</c>).</summary>
public enum AutopilotGraphics
{
    /// <summary>The <c>[Render]</c> preferences are left as <c>UserPreferences.ini</c> has them.</summary>
    Default,

    /// <summary>The top texture detail, anisotropic filtering and the VeryHigh draw distance (<see cref="AutopilotDisplay.HighGraphics"/>).</summary>
    High,
}

/// <summary>Who picks her ground among those the file allows (<c>pick</c>).</summary>
public enum AutopilotPick
{
    /// <summary>The file's order: her main ground, then its alternates; the rating's own switch is off (<c>--rating-in-play=off</c>).</summary>
    File,

    /// <summary>The file's order, and the rating's would-switch lines are logged (<c>--rating-in-play=report</c>).</summary>
    Report,

    /// <summary>The rating may switch her among the grounds the file has <c>auto</c> at her level (<c>--rating-in-play=on</c>).</summary>
    Rating,
}

/// <summary>The game window of one system (<c>pc_window</c>, <c>mac_window</c>): a size in pixels, or the whole screen at its own resolution (<see cref="FullScreen"/>).</summary>
public sealed record AutopilotWindow(int Width, int Height)
{
    /// <summary>The smallest window: retail's 800x600.</summary>
    public const int MinWidth = 800;

    /// <summary>The smallest window's height.</summary>
    public const int MinHeight = 600;

    /// <summary>The largest side the file takes, Godot's texture limit.</summary>
    public const int MaxSide = 16384;

    /// <summary>The whole screen at its own resolution.</summary>
    public static AutopilotWindow Full { get; } = new(0, 0);

    /// <summary>True for <see cref="Full"/>.</summary>
    public bool FullScreen => Width == 0 && Height == 0;

    /// <summary>The file's text: <c>fullscreen</c> or <c>WxH</c>.</summary>
    public override string ToString() => FullScreen ? AutopilotSettingsFile.FullScreenWord : string.Create(CultureInfo.InvariantCulture, $"{Width}x{Height}");
}

/// <summary>The values of a character's settings file (<see cref="AutopilotSettingsFile"/>, docs/session.md section 220). The defaults are today's behaviour; <c>[Display]</c>'s are the first file's.</summary>
public sealed class AutopilotSettings
{
    /// <summary>The <c>stop_at_level</c> setting: the level the run stops at; null is none.</summary>
    public int? StopAtLevel { get; set; }

    /// <summary>The <c>stop_after_minutes</c> setting: the run's own time limit on the session clock; null is none.</summary>
    public int? StopAfterMinutes { get; set; }

    /// <summary>The <c>loot</c> setting: whether she loots her kills; off is <c>--fight-loot</c>'s default.</summary>
    public bool Loot { get; set; }

    /// <summary>The <c>buff_bot</c> setting: whether she stops at the buff bot at home; on is <c>--autopilot-buff-bot</c>'s default.</summary>
    public bool BuffBot { get; set; } = true;

    /// <summary>The <c>buff_bot_word</c> setting: the round she asks the buff bot for; null (<c>own</c>, the default) is her role's (<see cref="Mage.CharacterRole.BuffBotRound"/>).</summary>
    public BuffBot.BuffBotProfile? BuffBotWord { get; set; }

    /// <summary>The default of <see cref="CheaperSwingPercent"/>: <see cref="Fighter.SwingChoice.Margin"/> as a percent.</summary>
    public const int DefaultCheaperSwingPercent = (int)(((Fighter.SwingChoice.Margin - 1) * 100) + 0.5);

    /// <summary>The <c>cheaper_swing_percent</c> setting: a character that swings takes a swing of less stamina while the best one does less than this many percent more a second.</summary>
    public int CheaperSwingPercent { get; set; } = DefaultCheaperSwingPercent;

    /// <summary>The default of <see cref="SwingSearchMetres"/>: the melee hunt's own (<see cref="Scenarios.HuntScenario.MeleeRange"/>).</summary>
    public const int DefaultSwingSearchMetres = (int)Scenarios.HuntScenario.MeleeRange;

    /// <summary>The <c>swing_search_metres</c> setting: how far off a creature may stand for a character that swings to walk to it.</summary>
    public int SwingSearchMetres { get; set; } = DefaultSwingSearchMetres;

    /// <summary>The <c>pull_rest_stamina_percent</c> setting; null (<c>own</c>, the default) is the role's (<see cref="Mage.CharacterRole.PullRest"/>).</summary>
    public int? PullRestStaminaPercent { get; set; }

    /// <summary>The <c>pull_rest_health_percent</c> setting; null as above.</summary>
    public int? PullRestHealthPercent { get; set; }

    /// <summary>The <c>pull_rest_until_percent</c> setting; null as above.</summary>
    public int? PullRestUntilPercent { get; set; }

    /// <summary>The <c>healing_kits_to_carry</c> setting; null (<c>own</c>, the default) is as many as he uses (<see cref="Mage.RemedyLines"/>), 0 none.</summary>
    public int? HealingKitsToCarry { get; set; }

    /// <summary>The <c>stamina_drinks_to_carry</c> setting; as above.</summary>
    public int? StaminaDrinksToCarry { get; set; }

    /// <summary>The <c>health_drinks_to_carry</c> setting; as above.</summary>
    public int? HealthDrinksToCarry { get; set; }

    /// <summary>The <c>own_buffs</c> setting: whether the character casts buffs of its own.</summary>
    public bool OwnBuffs { get; set; } = true;

    /// <summary>The <c>fight_group_rule</c> setting: whether a role that swings asks the group rule before it goes to a creature.</summary>
    public bool FightGroupRule { get; set; } = true;

    /// <summary>The <c>fight_rated_pulls</c> setting: whether a role that swings is rated by, and held to, the pulls it survives.</summary>
    public bool FightRatedPulls { get; set; } = true;

    /// <summary>The <c>stamina_from_health</c> setting: whether a role that casts nothing in the field turns health into stamina between its fights.</summary>
    public bool StaminaFromHealth { get; set; } = true;

    /// <summary>The <c>found_weapons</c> setting: whether a role that swings takes a better weapon off a corpse for its hands.</summary>
    public bool FoundWeapons { get; set; } = true;

    /// <summary>The <c>rolls_to_worth</c> setting: whether a role that weighs a roll raises its skill to the roll's worth.</summary>
    public bool RollsToWorth { get; set; } = true;

    /// <summary>Legacy <c>pick</c> setting. Autonomous hunts always use the rating.</summary>
    public AutopilotPick Pick { get; set; } = AutopilotPick.Rating;

    /// <summary>The default of <see cref="PressWaitsForBest"/>: the vitals policy's press waits for the cheapest level's whole give to fit (docs/autopilot-rules.md, "Her fight and her mana").</summary>
    public const bool DefaultPressWaitsForBest = true;

    /// <summary>The default of <see cref="TaperKeepWithBot"/>: the owner's ruling of 2026-12-17 (docs/autopilot-rules.md, "Tapers").</summary>
    public const int DefaultTaperKeepWithBot = 650;

    /// <summary>The default of <see cref="TaperKeepSelfBuffed"/>: the same ruling.</summary>
    public const int DefaultTaperKeepSelfBuffed = 2000;

    /// <summary>The default of <see cref="TaperTripUnder"/>: the same ruling.</summary>
    public const int DefaultTaperTripUnder = 25;

    /// <summary>The default of <see cref="ScarabKeep"/>: the owner's ruling of 2026-12-17 (docs/autopilot-rules.md, "Scarabs").</summary>
    public const int DefaultScarabKeep = 50;

    /// <summary>The default of <see cref="PlatinumScarabKeep"/>: the same ruling.</summary>
    public const int DefaultPlatinumScarabKeep = 100;

    /// <summary>The default of <see cref="ScarabTownStopUnder"/>: the same ruling; the most of one scarab an outing of her run used was 16 (cache/m6/sprint/run-fresh-m6r18).</summary>
    public const int DefaultScarabTownStopUnder = 20;

    /// <summary>The default of <see cref="ScarabTripUnder"/>: the same ruling: she goes home from the field for a scarab only when she holds none.</summary>
    public const int DefaultScarabTripUnder = 1;

    /// <summary>The default of <see cref="ScarabEarlyVisitPercent"/>: the owner's ruling of 2026-12-17: little money early, so a fifth of each count a visit.</summary>
    public const int DefaultScarabEarlyVisitPercent = 20;

    /// <summary>The default of <see cref="DiamondScarabKeep"/>: the owner's ruling of 2026-12-18: no shop sells the Diamond Scarab and it is earned, so for now she aims to hold none.</summary>
    public const int DefaultDiamondScarabKeep = 0;

    /// <summary>The <c>press_waits_for_best</c> setting: true waits for the cheapest level's whole give to fit; false sends the cheapest level whose whole give fits now (<see cref="Lifestone.Client.Session.Contracts.OwnerFigures"/>).</summary>
    public bool PressWaitsForBest { get; set; } = DefaultPressWaitsForBest;

    /// <summary>The <c>start_only_lines</c> setting: the buff lines cast only at a pass's start, by name; every other line is kept up in a fight. Empty is none.</summary>
    public List<string> StartOnlyLines { get; } = [];

    /// <summary>The level at which the climber budgets 2% of lifetime XP for Loyalty. Null keeps the ordinary skill floor.</summary>
    public int? LoyaltyFromLevel { get; set; }

    /// <summary>When to train Melee Defense and release any XP banked since the scheduled Alchemy downgrade.</summary>
    public int? MeleeDefenseFromLevel { get; set; }

    /// <summary>Optional training only. The quest still checks and buys its own required ranks when ordered.</summary>
    public int? LockpickFromLevel { get; set; }

    /// <summary>The <c>taper_keep_with_bot</c> setting: the Prismatic Taper keep while she works with the buff bot.</summary>
    public int TaperKeepWithBot { get; set; } = DefaultTaperKeepWithBot;

    /// <summary>The <c>taper_keep_self_buffed</c> setting: the Prismatic Taper keep once she buffs herself.</summary>
    public int TaperKeepSelfBuffed { get; set; } = DefaultTaperKeepSelfBuffed;

    /// <summary>The default of <see cref="PotionsMaxLevel"/>: the owner, 2026-12-14: levels 1 to 14.</summary>
    public const int DefaultPotionsMaxLevel = 14;

    /// <summary>The default of <see cref="PotionsToCarry"/>: the fresh climb's pack budget, "need 20: its line 10 and 75 min of her use (3 used in 23.4 min)" (<c>cache/m6/sprint/run-fresh-m6r16/one-window.log</c>, 2026-12-12T14:27:44Z).</summary>
    public const int DefaultPotionsToCarry = 20;

    /// <summary>The <c>potions_max_level</c> setting: the highest level at which she carries Mana Potions; over it she buys, keeps and drinks none and sells those held.</summary>
    public int PotionsMaxLevel { get; set; } = DefaultPotionsMaxLevel;

    /// <summary>The <c>potions_to_carry</c> setting: the Mana Potions she carries while her level is at or under <see cref="PotionsMaxLevel"/>.</summary>
    public int PotionsToCarry { get; set; } = DefaultPotionsToCarry;

    /// <summary>The <c>taper_trip_under</c> setting: the Prismatic Taper count under which she goes to town for tapers.</summary>
    public int TaperTripUnder { get; set; } = DefaultTaperTripUnder;

    /// <summary>The <c>scarab_keep</c> setting: the count she tops each scarab up to at a seller, from spare money; Platinum Scarabs are <see cref="PlatinumScarabKeep"/>'s.</summary>
    public int ScarabKeep { get; set; } = DefaultScarabKeep;

    /// <summary>The <c>platinum_scarab_keep</c> setting: the count she tops Platinum Scarabs up to, from spare money (the buff bot's fee and her level VII spells).</summary>
    public int PlatinumScarabKeep { get; set; } = DefaultPlatinumScarabKeep;

    /// <summary>The <c>scarab_town_stop_under</c> setting: the stock of a scarab she needs: she stops at another town on her way out when she holds fewer.</summary>
    public int ScarabTownStopUnder { get; set; } = DefaultScarabTownStopUnder;

    /// <summary>The <c>scarab_trip_under</c> setting: she goes home from the field when she holds fewer of a scarab.</summary>
    public int ScarabTripUnder { get; set; } = DefaultScarabTripUnder;

    /// <summary>The <c>scarab_early_visit_percent</c> setting: until she can cast a spell that burns a Gold, Pyreal or Platinum Scarab, a visit buys at most this share of a scarab's count.</summary>
    public int ScarabEarlyVisitPercent { get; set; } = DefaultScarabEarlyVisitPercent;

    /// <summary>The <c>diamond_scarab_keep</c> setting: how many Diamond Scarabs she aims to hold. No shop sells them, so this is no shopping count: the Diamond Heart trade hunts while she holds fewer, a built character is granted this many, and 0 is none.</summary>
    public int DiamondScarabKeep { get; set; } = DefaultDiamondScarabKeep;

    /// <summary>The <c>recall_dance</c> setting: whether, with her mana under the recall's cost and no mana drink held, she presses Lifestone Recall again until a cast starts (<see cref="RecallDanceMode"/>); on by the owner's ruling of 2026-12-09.</summary>
    public RecallDanceMode RecallDance { get; set; } = RecallDanceMode.On;

    /// <summary>The <c>leave_without_mana</c> setting: whether the leave with no payable heal drops its mana condition (<see cref="LeaveWithoutManaMode"/>); off until a run proves it.</summary>
    public LeaveWithoutManaMode LeaveWithoutMana { get; set; } = LeaveWithoutManaMode.Off;


    /// <summary>The <c>koji_portals</c> setting: whether her way out asks the buff bot for a portal where her ground's way in starts at one of his (<see cref="Scenarios.Journey.KojiPortalRule"/>); off until a run proves it.</summary>
    public bool KojiPortals { get; set; }

    /// <summary>The default of <see cref="PackSlotsKeptFree"/>: the owner's figure (2026-12-09).</summary>
    public const int DefaultPackSlotsKeptFree = 3;

    /// <summary>The <c>pack_slots_kept_free</c> setting: the main-pack slots plain sell loot leaves empty for finds that matter (coin, scrolls she can learn, great cantrips, a quest's wants, wear upgrades, the kit's stones); 0 to 10.</summary>
    public int PackSlotsKeptFree { get; set; } = DefaultPackSlotsKeptFree;

    /// <summary>The default of <see cref="SurvivalHoldSeconds"/>, in seconds.</summary>
    public const int DefaultSurvivalHoldSeconds = 6;

    /// <summary>The <c>survival_hold_seconds</c> setting: how long the health floor's hold over a station's fight waits for the action lanes to free before it is given up; 1 to 60.</summary>
    public int SurvivalHoldSeconds { get; set; } = DefaultSurvivalHoldSeconds;

    /// <summary>The default of <see cref="SurvivalAsideSeconds"/>, in seconds.</summary>
    public const int DefaultSurvivalAsideSeconds = 30;

    /// <summary>The <c>survival_aside_seconds</c> setting: how long the survival layer starts no new wait after one ended with nothing done; 5 to 600.</summary>
    public int SurvivalAsideSeconds { get; set; } = DefaultSurvivalAsideSeconds;

    /// <summary>The <c>indoor_target_band</c> setting: whether a dungeon's pick is banded by the rung's target margin as an outdoor ground's is (<see cref="IndoorTargetBandMode"/>); off until a run proves it.</summary>
    public IndoorTargetBandMode IndoorTargetBand { get; set; } = IndoorTargetBandMode.Off;

    /// <summary>The default of <see cref="PlanCastChancePercent"/>: the ladder's bar of combat, the owner's figure.</summary>
    public const int DefaultPlanCastChancePercent = 95;

    /// <summary>The default of <see cref="PlanCastChance"/>, as a chance.</summary>
    public const double DefaultPlanCastChance = DefaultPlanCastChancePercent / 100.0;

    /// <summary>The <c>plan_cast_chance</c> setting: the chance, in percent, a spell level must be cast at for every pick of hers (the ladder's plan, the rung's bolt line, the gear keeps); 1 to 100.</summary>
    public int PlanCastChancePercent { get; set; } = DefaultPlanCastChancePercent;

    /// <summary><see cref="PlanCastChancePercent"/> as a chance.</summary>
    public double PlanCastChance => PlanCastChancePercent / 100.0;

    /// <summary>The default of <see cref="WallHits"/>: Lifestone's own bound, two tries from nearer, one from the side, then the next target.</summary>
    public const int DefaultWallHits = 3;

    /// <summary>The most <see cref="WallHits"/> the file takes.</summary>
    public const int MaxWallHits = 10;

    /// <summary>The <c>wall_hits</c> setting: the bolts into the world on one outdoor target before the fight leaves it for the next; 1 to <see cref="MaxWallHits"/>.</summary>
    public int WallHits { get; set; } = DefaultWallHits;

    /// <summary>The <c>finish</c> setting: the end goals the level stop waits for (<see cref="FinishRule"/>); <see cref="FinishGoals.None"/> by default.</summary>
    public FinishGoals Finish { get; set; } = FinishGoals.None;

    /// <summary>The most <see cref="FightBackCap"/> the file takes: a bound against a mistyped count, not a game fact.</summary>
    public const int MaxFightBackCap = 20;

    /// <summary>
    /// The <c>fight_back_cap</c> setting (M6 D151 R7): one cap on the fight-backs of every walk and every station, 1 to <see cref="MaxFightBackCap"/>; null (<c>none</c>, the default) keeps each place's own cap,
    /// the walks' <c>Skirmish.MaxWalkFightBacks</c> and the stations' <c>Skirmish.MaxStationFightBacks</c>.
    /// </summary>
    public int? FightBackCap { get; set; }

    /// <summary>The fewest <see cref="TripWaitSeconds"/> the file takes: the lull itself is that many seconds with no hit (<see cref="HostileWatch.AttackQuietSeconds"/>), so a shorter limit could never be reached by a lull.</summary>
    public const int MinTripWaitSeconds = (int)HostileWatch.AttackQuietSeconds;

    /// <summary>The most <see cref="TripWaitSeconds"/> the file takes: a bound against a mistyped count, not a game fact.</summary>
    public const int MaxTripWaitSeconds = 600;

    /// <summary>
    /// The <c>trip_wait_seconds</c> setting: how long a trip she owes waits for a lull before she leaves by Lifestone Recall, <see cref="MinTripWaitSeconds"/> to <see cref="MaxTripWaitSeconds"/>; null (<c>none</c>, the default)
    /// keeps each place's own wait, the hunt's with no limit and a fight-back's <c>AutopilotScenario.KeeperTripLullSeconds</c>.
    /// </summary>
    public int? TripWaitSeconds { get; set; }

    /// <summary>The <c>timer_to_level</c> setting: the level the on-screen clock since her creation stops at (<c>RetailUi.LifestonePanels.LevelClock</c>); null (<c>none</c>, the default) shows no clock.</summary>
    public int? TimerToLevel { get; set; }

    /// <summary>The <c>walk_group</c> setting, <c>--walk-group</c>'s value at the start; off is the option's default.</summary>
    public Movement.Wayfinding.WalkGroupMode WalkGroup { get; set; } = Movement.Wayfinding.WalkGroupMode.Off;

    /// <summary>The <c>daily_quests</c> setting, <c>--daily-quests</c>'s value at the start; off is the option's default.</summary>
    public DailyQuestMode DailyQuests { get; set; } = DailyQuestMode.Off;

    /// <summary>The default of <see cref="VillaFromLevel"/>: the villa is not turned on under level 50 (the owner, 2026-11-24), so a fresh climber's first town trips buy no Crude Lockpick and fetch no writ stone.</summary>
    public const int DefaultVillaFromLevel = Housing.VillaSchedule.FromLevel;

    /// <summary>The <c>villa_from_level</c> setting: the level the villa's steps start at while no house is owned; a house already owned keeps its rent and storage at any level.</summary>
    public int VillaFromLevel { get; set; } = DefaultVillaFromLevel;

    /// <summary>The default of <see cref="VillaStoneHours"/>: the hour of the four caves' own pick-up timers (the server's quest rows, 3,600 s each), which no setting shortens.</summary>
    public const int DefaultVillaStoneHours = Housing.VillaSchedule.StoneHours;

    /// <summary>The <c>villa_stone_hours</c> setting: the hours she lets pass after a cave's stone before she fetches that cave's next one. A cave's own pick-up timer is the floor, so 1 is as it was.</summary>
    public int VillaStoneHours { get; set; } = DefaultVillaStoneHours;

    /// <summary>
    /// The <c>villa_house</c> setting: the one villa the purchase wants, by its house id; null (<c>any</c>, the default) takes the first free one of <see cref="Housing.VillaFacts.Block1401"/>'s order. A swordsman's file with no
    /// good line has his one villa, not null (<see cref="AutopilotSettingsFile.FirstSwordsman"/>).
    /// </summary>
    public uint? VillaHouse { get; set; }

    /// <summary>The <c>gear_keep</c> setting, <c>--gear-keep</c>'s value at the start; on is the option's default.</summary>
    public Quartermaster.GearJudgeMode GearKeep { get; set; } = Quartermaster.GearJudgeMode.On;

    /// <summary>The <c>outfit_armour</c> setting, <c>--outfit-armour</c>'s value at the start; off is the option's default.</summary>
    public Quartermaster.GearJudgeMode OutfitArmour { get; set; } = Quartermaster.GearJudgeMode.Off;

    /// <summary>The <c>outfit_outdoor</c> setting, <c>--outfit-outdoor</c>'s value at the start; off is the option's default.</summary>
    public Quartermaster.GearJudgeMode OutfitOutdoor { get; set; } = Quartermaster.GearJudgeMode.Off;

    /// <summary>The <c>gate_first</c> setting, <c>--autopilot-gate-first</c>'s value at the start; off is the option's default.</summary>
    public bool GateFirst { get; set; }

    /// <summary>The <c>quest_exit_recall</c> setting, <c>--quest-exit-recall</c>'s value at the start; off is the option's default.</summary>
    public bool QuestExitRecall { get; set; }

    /// <summary>The <c>mana_charges_at_once</c> setting, <c>--mana-charges-at-once</c>'s value at the start; off is the option's default.</summary>
    public bool ManaChargesAtOnce { get; set; }

    /// <summary>The <c>every_spell</c> setting, <c>--autopilot-every-spell</c>'s value at the start; on is the option's default.</summary>
    public bool EverySpell { get; set; } = true;

    /// <summary>Bring the supply visit forward when a newly opened hunt clears the switching margin.</summary>
    public bool EarlySupplyVisit { get; set; } = true;

    /// <summary>Allow a timed one-way descent for a due trophy before an early supply visit.</summary>
    public bool TrophyDescent { get; set; } = true;

    /// <summary>Learn planned upgrades at a counter already on the trip when cash and pack space allow.</summary>
    public bool VisitScrolls { get; set; } = true;

    /// <summary>The <c>gate_scrolls_first</c> setting, <c>--autopilot-gate-scrolls-first</c>'s value at the start; on is the option's default.</summary>
    public bool GateScrollsFirst { get; set; } = true;

    /// <summary>The <c>hour_load</c> setting, <c>--autopilot-hour-load</c>'s value at the start; on is the option's default. The hour's minutes and top line stay the options' own.</summary>
    public bool HourLoad { get; set; } = true;

    /// <summary>The <c>hour_trip</c> setting, <c>--autopilot-hour-trip</c>'s value at the start; off is the option's default.</summary>
    public bool HourTrip { get; set; }

    /// <summary>The <c>light_town_stock</c> setting, <c>--autopilot-light-town-stock</c>'s value at the start; on is the option's default.</summary>
    public bool LightTownStock { get; set; } = true;

    /// <summary>The reserve equipment rule at launch.</summary>
    public bool TravelLight { get; set; } = true;

    /// <summary>The <c>self_buff_cutover</c> setting, <c>--autopilot-self-buff-cutover</c>'s value at the start; on is the option's default.</summary>
    public Mage.SelfBuffCutover SelfBuffCutover { get; set; } = Mage.SelfBuffCutover.On;

    /// <summary>The <c>town_sale</c> setting, <c>--autopilot-town-sale</c>'s value at the start; on is the option's default.</summary>
    public Scenarios.Journey.TownSaleMode TownSale { get; set; } = Scenarios.Journey.TownSaleMode.On;

    /// <summary>The <c>villa</c> setting, <c>--autopilot-villa</c>'s value at the start; on is the option's default.</summary>
    public bool Villa { get; set; } = true;

    /// <summary>The <c>rebuff_margin_seconds</c> setting, <c>--buff-rebuff-margin-s</c>'s value at the start; the option's default is <see cref="Mage.BuffOptions.DefaultRebuffMarginSeconds"/>.</summary>
    public int RebuffMarginSeconds { get; set; } = (int)new Mage.BuffOptions().RebuffMarginSeconds; // read from the options' own default: the RebuffMargins ratchet allows no other line that names the constant

    /// <summary>The <c>buff_hard_margin_seconds</c> setting, <c>--buff-hard-margin-s</c>'s value at the start; the option's default is <see cref="Mage.BuffOptions.DefaultHardMarginSeconds"/>.</summary>
    public int BuffHardMarginSeconds { get; set; } = (int)Mage.BuffOptions.DefaultHardMarginSeconds;

    /// <summary>The <c>buff_lookahead_margin_seconds</c> setting, <c>--buff-lookahead-margin-s</c>'s value at the start; the option's default is <see cref="Mage.BuffOptions.DefaultLookaheadMarginSeconds"/>.</summary>
    public int BuffLookaheadMarginSeconds { get; set; } = (int)Mage.BuffOptions.DefaultLookaheadMarginSeconds;

    /// <summary>The <c>buff_mana_wait_seconds</c> setting, <c>--buff-mana-wait-s</c>'s value at the start; the option's default is <see cref="Mage.BuffOptions.DefaultManaWaitSeconds"/>.</summary>
    public int BuffManaWaitSeconds { get; set; } = (int)Mage.BuffOptions.DefaultManaWaitSeconds;

    /// <summary>The <c>buff_transfer_tries</c> setting, <c>--buff-transfer-tries</c>'s value at the start; the option's default is <see cref="Mage.BuffOptions.DefaultTransferTries"/>.</summary>
    public int BuffTransferTries { get; set; } = Mage.BuffOptions.DefaultTransferTries;

    /// <summary>The <c>defend_forget_seconds</c> setting, <c>--fight-defend-forget-s</c>'s value at the start; the option's default is <see cref="Scenarios.FightOptions.DefaultDefendForgetSeconds"/>.</summary>
    public int DefendForgetSeconds { get; set; } = (int)Scenarios.FightOptions.DefaultDefendForgetSeconds;

    /// <summary>The <c>defend_hold_seconds</c> setting, <c>--fight-defend-hold-s</c>'s value at the start; the option's default is <see cref="Scenarios.FightOptions.DefaultDefendHoldSeconds"/>.</summary>
    public int DefendHoldSeconds { get; set; } = (int)Scenarios.FightOptions.DefaultDefendHoldSeconds;

    /// <summary>The <c>loot_walk_seconds</c> setting, <c>--fight-loot-walk-s</c>'s value at the start; the option's default is <see cref="Scenarios.FightOptions.DefaultLootWalkSeconds"/>.</summary>
    public int LootWalkSeconds { get; set; } = (int)Scenarios.FightOptions.DefaultLootWalkSeconds;

    /// <summary>The <c>loot_aggro_metres</c> setting, <c>--fight-loot-aggro-m</c>'s value at the start; the option's default is <see cref="Scenarios.FightOptions.DefaultLootAggroMetres"/>.</summary>
    public int LootAggroMetres { get; set; } = (int)Scenarios.FightOptions.DefaultLootAggroMetres;

    /// <summary>The <c>drain_until_percent</c> setting, <c>--fight-drain-until</c>'s value at the start; the option's default is <see cref="Scenarios.FightOptions.DefaultDrainUntilPercent"/>.</summary>
    public int DrainUntilPercent { get; set; } = Scenarios.FightOptions.DefaultDrainUntilPercent;

    /// <summary>The <c>heal_below_percent</c> setting, <c>--heal-below</c>'s value at the start; the option's default is <see cref="Fighter.RecoveryOptions.DefaultBelowPercent"/>.</summary>
    public int HealBelowPercent { get; set; } = Fighter.RecoveryOptions.DefaultBelowPercent;

    /// <summary>The <c>heal_until_percent</c> setting, <c>--heal-until</c>'s value at the start, raised to <see cref="HealBelowPercent"/> when under it; the option's default is <see cref="Fighter.RecoveryOptions.DefaultUntilPercent"/>.</summary>
    public int HealUntilPercent { get; set; } = Fighter.RecoveryOptions.DefaultUntilPercent;

    /// <summary>The <c>heal_kit_chance_percent</c> setting, <c>--heal-chance</c>'s value at the start in percent; the option's default is <see cref="Fighter.RecoveryOptions.DefaultChance"/>.</summary>
    public int HealKitChancePercent { get; set; } = (int)(Fighter.RecoveryOptions.DefaultChance * 100 + 0.5);

    /// <summary>The <c>watchdog_recoveries</c> setting, <c>--autopilot-watchdog-recoveries</c>'s value at the start; the option's default is <see cref="AutopilotWatchdogs.DefaultMaxRecoveries"/>.</summary>
    public int WatchdogRecoveries { get; set; } = AutopilotWatchdogs.DefaultMaxRecoveries;

    // Each default of the keys below is read from its option's own parser (a new options record holds it), so no second copy of it stands here.

    /// <summary>The <c>fight_hold_spot</c> setting, <c>--fight-hold-spot</c>'s value at the start.</summary>
    public Grounds.HoldSpotMode FightHoldSpot { get; set; } = new Scenarios.FightOptions().HoldSpot;

    /// <summary>The <c>fight_walk_worth</c> setting, <c>--fight-walk-worth</c>'s value at the start.</summary>
    public Grounds.WalkWorthMode FightWalkWorth { get; set; } = new Scenarios.FightOptions().WalkWorth;

    /// <summary>The <c>fight_life_through</c> setting, <c>--fight-life-through</c>'s value at the start.</summary>
    public bool FightLifeThrough { get; set; } = new Scenarios.FightOptions().LifeThrough;

    /// <summary>The <c>fight_survival_mana</c> setting, <c>--fight-survival-mana</c>'s value at the start.</summary>
    public bool FightSurvivalMana { get; set; } = new Scenarios.FightOptions().SurvivalMana;

    /// <summary>The <c>fight_ignore_line</c> setting, <c>--fight-ignore-line</c>'s value at the start.</summary>
    public bool FightIgnoreLine { get; set; } = new Scenarios.FightOptions().IgnoreLine;

    /// <summary>The <c>death_rebuff</c> setting, <c>--death-rebuff</c>'s value at the start.</summary>
    public bool DeathRebuff { get; set; } = new Scenarios.DeathOptions().Rebuff;

    /// <summary>The <c>death_recover_corpse</c> setting, <c>--death-recover-corpse</c>'s value at the start.</summary>
    public bool DeathRecoverCorpse { get; set; } = new Scenarios.DeathOptions().RecoverCorpse;

    /// <summary>The <c>gear_spares</c> setting, <c>--gear-spares</c>'s value at the start.</summary>
    public Quartermaster.GearJudgeMode GearSpares { get; set; } = new AutopilotOptions().GearSpares;

    /// <summary>The <c>outfit_score</c> setting, <c>--outfit-score</c>'s value at the start.</summary>
    public Quartermaster.GearJudgeMode OutfitScore { get; set; } = new AutopilotOptions().OutfitScore;

    /// <summary>The <c>outfit_search</c> setting, <c>--outfit-search</c>'s value at the start. The option reads off without the outfit score, and the setting leaves that to it.</summary>
    public Quartermaster.GearJudgeMode OutfitSearch { get; set; } = new AutopilotOptions().OutfitSearch;

    /// <summary>The <c>outfit_field</c> setting, <c>--outfit-field</c>'s value at the start. The option reads off without the outfit search on, and the setting leaves that to it.</summary>
    public Quartermaster.GearJudgeMode OutfitField { get; set; } = new AutopilotOptions().OutfitField;

    /// <summary>The <c>hub_gem</c> setting, <c>--hub-gem</c>'s value at the start.</summary>
    public bool HubGem { get; set; } = new AutopilotOptions().HubGem;

    /// <summary>The <c>travel_aggro</c> setting, <c>--travel-aggro</c>'s value at the start; the session reads it, so the host also lays it on the live session (<see cref="AutopilotDisplay.ApplyToSession"/>).</summary>
    public Movement.Wayfinding.TravelAggroMode TravelAggro { get; set; } = new SessionOptions().TravelAggro;

    /// <summary>The <c>walk_portal_run</c> setting, <c>--walk-portal-run</c>'s value at the start; the session reads it, so the host also lays it on the live session (<see cref="AutopilotDisplay.ApplyToSession"/>).</summary>
    public Movement.Wayfinding.WalkPortalRunMode WalkPortalRun { get; set; } = new SessionOptions().WalkPortalRun;

    /// <summary>The <c>hop_use_reach</c> setting, <c>--hop-use-reach</c>'s value at the start; the session reads it, so the host also lays it on the live session (<see cref="AutopilotDisplay.ApplyToSession"/>).</summary>
    public Movement.Wayfinding.HopUseReachMode HopUseReach { get; set; } = new SessionOptions().HopUseReach;

    /// <summary>The <c>walk_losing_group</c> setting, <c>--walk-losing-group</c>'s value at the start; the session reads it, so the host also lays it on the live session. It acts only with <c>travel_aggro = pull</c>.</summary>
    public Movement.Wayfinding.LosingGroupMode WalkLosingGroup { get; set; } = new SessionOptions().LosingGroup;

    /// <summary>The <c>lever_doors</c> setting, <c>--lever-doors</c>'s value at the start; the session reads it, so the host also lays it on the live session.</summary>
    public bool LeverDoors { get; set; } = new SessionOptions().LeverDoors;

    /// <summary>The <c>building_legs</c> setting, <c>--building-legs</c>'s value at the start; the session reads it, so the host also lays it on the live session.</summary>
    public bool BuildingLegs { get; set; } = new SessionOptions().BuildingLegs;

    /// <summary>The <c>walk_awareness</c> setting, <c>--walk-awareness</c>'s value at the start; the session reads it, so the host also lays it on the live session.</summary>
    public Movement.Wayfinding.WalkAwarenessMode WalkAwareness { get; set; } = new SessionOptions().WalkAwareness;

    /// <summary>The <c>player_rules</c> setting, <c>--autopilot-player-rules</c>'s value at the start; the session reads it, so the host also lays it on the live session.</summary>
    public bool PlayerRules { get; set; } = new SessionOptions().PlayerRules;

    /// <summary>The <c>leave_by_recall</c> setting, <c>--leave-by-recall</c>'s value at the start; the ground checks read it, so the host lays it as the run's (<see cref="AutopilotDisplay.ApplyToSession"/>).</summary>
    public bool LeaveByRecall { get; set; } = new SessionOptions().LeaveByRecall;

    /// <summary>The <c>exit_portal_cells</c> setting, <c>--exit-portal-cells</c>'s value at the start; the ground checks read it, so the host lays it as the run's.</summary>
    public Grounds.ExitPortalCellsMode ExitPortalCells { get; set; } = new SessionOptions().ExitPortalCells;

    /// <summary>The <c>plate_crossing</c> setting, <c>--plate-crossing</c>'s value at the start; the session's walks and the ground checks read it, so the host lays it on the live session and as the run's.</summary>
    public Movement.Wayfinding.PlateCrossingMode PlateCrossing { get; set; } = new SessionOptions().PlateCrossing;

    /// <summary>The <c>vitals_infight_potion</c> setting, <c>--vitals-infight-potion</c>'s value at the start: the vitals keeper is made from the run's arguments with the file's switches.</summary>
    public bool VitalsInFightPotion { get; set; } = new Vitals.VitalsOptions().InFightPotion;

    /// <summary>The default of <see cref="TriesBeforeMovingOn"/>: Lifestone's own figure for every place that gives up on a thing after a few tries, the first and two more.</summary>
    public const int DefaultTriesBeforeMovingOn = 3;

    /// <summary>The most <see cref="TriesBeforeMovingOn"/> the file takes: a bound against a mistyped count, not a game fact.</summary>
    public const int MaxTriesBeforeMovingOn = 10;

    /// <summary>
    /// The <c>tries_before_moving_on</c> setting: how many tries (a miss, a refusal, a failed walk, a cast, a stop at the buff bot) she gives a thing before she goes on to the next thing or the next way; 1 to <see cref="MaxTriesBeforeMovingOn"/>.
    /// Each place keeps its own count (in a row, in all, or within a window) and its own end; only the figure is this one.
    /// </summary>
    public int TriesBeforeMovingOn { get; set; } = DefaultTriesBeforeMovingOn;

    /// <summary>The default of <see cref="SpecializeTrips"/>: Lifestone's own figure.</summary>
    public const int DefaultSpecializeTrips = 2;

    /// <summary>
    /// The <c>specialize_trips</c> setting: how many trips to a skill's warden (<see cref="SpecializeSkills"/>) may fail in a run before the credit plan goes on without that skill specialized; 0 to <see cref="MaxTriesBeforeMovingOn"/>,
    /// where 0 makes none.
    /// </summary>
    public int SpecializeTrips { get; set; } = DefaultSpecializeTrips;

    /// <summary>The <c>[QuestCash]</c> lines: a quest's key and what its hold waits for in coin. A quest with no line has no cash hold.</summary>
    public Dictionary<string, QuestCashWant> QuestCash { get; } = new(StringComparer.Ordinal);

    /// <summary>The quests the file gives the word <c>now</c>: run first, once, at the run's start; otherwise <c>command</c> (<see cref="Quests"/> holds them so).</summary>
    public HashSet<string> QuestsNow { get; } = new(StringComparer.Ordinal);

    /// <summary>The <c>pc_window</c> display value: the window on Windows and Linux.</summary>
    public AutopilotWindow PcWindow { get; set; } = new(1920, 1080);

    /// <summary>The <c>mac_window</c> display value: the window on macOS.</summary>
    public AutopilotWindow MacWindow { get; set; } = AutopilotWindow.Full;

    /// <summary>The <c>pc_ui_scale</c> display value, <c>--ui-scale</c> on Windows and Linux: 1 is what the 800x600 rule gives at 1920x1080.</summary>
    public int PcUiScale { get; set; } = 1;

    /// <summary>The <c>mac_ui_scale</c> display value, <c>--ui-scale</c> on macOS: 2 is a Retina screen's own scale (M6 D147).</summary>
    public int MacUiScale { get; set; } = 2;

    /// <summary>The <c>graphics</c> display value, both systems.</summary>
    public AutopilotGraphics Graphics { get; set; } = AutopilotGraphics.High;

    /// <summary>The <c>plays_as</c> setting: <see cref="AutopilotPlaysAs.Climber"/> makes her the level up job's character, built and played by the war mage's ladder; <see cref="AutopilotPlaysAs.Other"/> (the default) is any other character.</summary>
    public AutopilotPlaysAs PlaysAs { get; set; } = AutopilotPlaysAs.Other;

    /// <summary>The <c>cheat_free</c> setting: on (the default) means that, as a climber, the server mod never grants her an item, experience or a place; off is for the character whose build scenario grants her what she needs. Read only for a climber.</summary>
    public bool CheatFree { get; set; } = true;

    /// <summary>The <c>banks_with_buff_bot</c> setting: on (the default) means that, as a climber, she gives the buff bot pieces to hold and asks them back. Read only for a climber.</summary>
    public bool BanksWithBuffBot { get; set; } = true;

    /// <summary>The <c>endurance_for_coordination</c> setting: on means she is created with the traditional mage's Endurance and Coordination swapped (<see cref="Mage.MageTemplate.ClimberCreationValue"/>); off (the default) keeps the template.</summary>
    public bool EnduranceForCoordination { get; set; }

    /// <summary>The <c>look</c> setting: her gender and face at creation (<see cref="Scenarios.ClimberLooks"/>); null (<c>none</c>, the default) is the intent's gender and the face character creation rolls.</summary>
    public Scenarios.ClimberLooks.ClimberLook? Look { get; set; }

    /// <summary>The <c>gates</c> setting.</summary>
    public AutopilotGates Gates { get; set; } = AutopilotGates.Check;

    /// <summary>The <c>restock</c> setting.</summary>
    public AutopilotRestock Restock { get; set; } = AutopilotRestock.Trip;

    /// <summary>The grounds named in the file by key, in file order; a ground given a level range is <see cref="AutopilotGroundUse.Auto"/> here and has its range in <see cref="Ranges"/>.</summary>
    public OrderedDictionary<string, AutopilotGroundUse> Grounds { get; } = new(StringComparer.Ordinal);

    /// <summary>The level ranges of the grounds given one, by key; a range holds only while its ground's word is <see cref="AutopilotGroundUse.Auto"/> (<see cref="RangeOf"/>).</summary>
    public Dictionary<string, AutopilotLevelRange> Ranges { get; } = new(StringComparer.Ordinal);

    /// <summary>The bands of an old <c>[Ladder]</c> section, kept only to be turned into ranges (<see cref="AutopilotSettingsFile.ConvertLadder"/>); empty for a file without one.</summary>
    public List<AutopilotLadderBand> OldLadder { get; } = [];

    /// <summary>
    /// The bands the ranges make, in level order: each run of levels where the same grounds' ranges hold, those grounds in file order, the first her main ground and the rest its alternates. A level no range holds is in no
    /// band.
    /// </summary>
    public IReadOnlyList<AutopilotLadderBand> Ladder
    {
        get
        {
            var ranged = Grounds.Keys.Select(k => (Key: k, Range: RangeOf(k))).Where(r => r.Range is not null).ToList();
            var bands = new List<AutopilotLadderBand>();
            if (ranged.Count == 0)
            {
                return bands;
            }

            // Preview runs on the game thread. Only range boundaries can change the ordered list,
            // even if a mistyped upper level is very large.
            var edges = ranged.SelectMany(r => new long[] { r.Range!.From, (long)r.Range.To + 1 }).Distinct().Order().ToArray();
            for (var i = 0; i + 1 < edges.Length; i++)
            {
                var from = (int)edges[i];
                var here = ranged.Where(r => r.Range!.Holds(from)).Select(r => r.Key).ToList();
                if (here.Count > 0)
                {
                    bands.Add(new AutopilotLadderBand(from, (int)(edges[i + 1] - 1), here.AsReadOnly()));
                }
            }

            return bands;
        }
    }

    /// <summary>The items named in the file by exact name, in file order.</summary>
    public OrderedDictionary<string, AutopilotItemKeep> Items { get; } = new(StringComparer.Ordinal);

    /// <summary>The <c>salvage</c> setting: whether she salvages the materials of <see cref="SalvageWants"/> (<see cref="SalvageGoals"/>); off until a run proves it.</summary>
    public SalvageMode Salvage { get; set; } = SalvageMode.Off;

    /// <summary>The <c>salvage_from_level</c> setting: the level from which <see cref="Salvage"/> applies (<see cref="SalvageGoals.ModeAt"/>). 1 = from the start.</summary>
    public int SalvageFromLevel { get; set; } = 1;

    /// <summary>
    /// The <c>[Salvage]</c> lines by ACE's material id, in file order: a null want is <c>off</c>. A file without the section has the owner's first two materials: peridot (34) at any workmanship, five bags, and steel (64) at workmanship 8, ten bags.
    /// </summary>
    public OrderedDictionary<uint, SalvageWant?> SalvageWants { get; } = new() { [34] = new SalvageWant(1, 5), [64] = new SalvageWant(8, 10) };

    /// <summary>The <c>[Loot]</c> section's <c>smallest_coin_pile</c>: a coin pile under it is left (0: every pile is taken; <see cref="Mage.MageLootThresholds.NoCoin"/>, the word <c>off</c>: every pile is left).</summary>
    public long SmallestCoinPile { get; set; }

    /// <summary>The <c>[Loot]</c> lines by key, in file order: a ground's key, or <see cref="Mage.LootFloors.DefaultKey"/> for a ground with no line.</summary>
    public OrderedDictionary<string, Mage.LootFloorLine> LootLines { get; } = new(StringComparer.Ordinal);

    /// <summary>True while the <c>[Loot]</c> section says nothing a file without it does not: every coin pile, no line.</summary>
    public bool LootAtDefaults => SmallestCoinPile == 0 && LootLines.Count == 0;

    /// <summary>The <c>[Loot]</c> section as the loot rule reads it (<see cref="Mage.LootFloors"/>): a ground's line always applies.</summary>
    public Mage.LootFloors LootFloorsOf() => new(
        SmallestCoinPile,
        LootLines.Where(l => l.Key != Mage.LootFloors.DefaultKey).ToDictionary(l => l.Key, l => l.Value, StringComparer.Ordinal),
        LootLines.TryGetValue(Mage.LootFloors.DefaultKey, out var fallback) ? fallback : null);

    /// <summary>The ground's word; <see cref="AutopilotGroundUse.Command"/> for a ground not in the file. A ground given a range is <see cref="AutopilotGroundUse.Auto"/>; <see cref="GroundUseAt"/> reads its range.</summary>
    public AutopilotGroundUse GroundUse(string key) => Grounds.TryGetValue(key, out var use) ? use : AutopilotGroundUse.Command;

    /// <summary>The ground's word at <paramref name="level"/>: a range is <see cref="AutopilotGroundUse.Auto"/> between its levels and <see cref="AutopilotGroundUse.Command"/> outside them.</summary>
    public AutopilotGroundUse GroundUseAt(string key, int level) => RangeOf(key) is { } range ? range.Holds(level) ? AutopilotGroundUse.Auto : AutopilotGroundUse.Command : GroundUse(key);

    /// <summary>The ground's level range, or null when its word is not a range.</summary>
    public AutopilotLevelRange? RangeOf(string key) => GroundUse(key) == AutopilotGroundUse.Auto && Ranges.TryGetValue(key, out var range) ? range : null;

    /// <summary>Gives the ground the range <paramref name="from"/> to <paramref name="to"/>; a ground already in the file keeps its place.</summary>
    public void SetRange(string key, int from, int to)
    {
        Grounds[key] = AutopilotGroundUse.Auto;
        Ranges[key] = new AutopilotLevelRange(from, to);
    }

    /// <summary>Gives the ground a word and takes its range away.</summary>
    public void SetWord(string key, AutopilotGroundUse use)
    {
        Grounds[key] = use;
        Ranges.Remove(key);
    }

    /// <summary>The item's word by exact name; <see cref="AutopilotItemKeep.Keep"/> for an item not in the file.</summary>
    public AutopilotItemKeep ItemKeep(string name) => Items.TryGetValue(name, out var keep) ? keep : AutopilotItemKeep.Keep;

    /// <summary>The quests named in the file by key, in file order; a quest given levels is <see cref="AutopilotQuestUse.Auto"/> here and has them in <see cref="QuestLevels"/>.</summary>
    public OrderedDictionary<string, AutopilotQuestUse> Quests { get; } = new(StringComparer.Ordinal);

    /// <summary>The levels of the quests given them, by key; they hold only while the quest's word is <see cref="AutopilotQuestUse.Auto"/> (<see cref="QuestLevelsOf"/>).</summary>
    public Dictionary<string, AutopilotQuestLevels> QuestLevels { get; } = new(StringComparer.Ordinal);

    /// <summary>The quest's levels, or null when its word is not a level or a range.</summary>
    public AutopilotQuestLevels? QuestLevelsOf(string key) => Quests.TryGetValue(key, out var use) && use == AutopilotQuestUse.Auto && QuestLevels.TryGetValue(key, out var levels) ? levels : null;

    /// <summary>The quest's word at <paramref name="level"/>: its levels are <see cref="AutopilotQuestUse.Auto"/> there and <see cref="AutopilotQuestUse.Command"/> elsewhere; null for a quest not in the file.</summary>
    public AutopilotQuestUse? QuestUseAt(string key, int level) =>
        QuestLevelsOf(key) is { } levels ? levels.Holds(level) ? AutopilotQuestUse.Auto : AutopilotQuestUse.Command : Quests.TryGetValue(key, out var use) ? use : null;

    /// <summary>Gives the quest a word and takes its levels away; a quest already in the file keeps its place.</summary>
    public void SetQuestWord(string key, AutopilotQuestUse use)
    {
        Quests[key] = use;
        QuestLevels.Remove(key);
        QuestsNow.Remove(key);
    }

    /// <summary>Gives the quest the word <c>now</c>: run first, once, at the run's start, and <c>command</c> after it.</summary>
    public void SetQuestNow(string key)
    {
        SetQuestWord(key, AutopilotQuestUse.Command);
        QuestsNow.Add(key);
    }

    /// <summary>Gives the quest levels: <c>auto</c> there and <c>command</c> elsewhere.</summary>
    public void SetQuestLevels(string key, AutopilotQuestLevels levels)
    {
        ArgumentNullException.ThrowIfNull(levels);
        Quests[key] = AutopilotQuestUse.Auto;
        QuestLevels[key] = levels;
        QuestsNow.Remove(key);
    }

    /// <summary>Adds each quest not in <see cref="Quests"/> with its word, so the next save writes it; returns how many were added.</summary>
    public int AddMissingQuests(IEnumerable<KeyValuePair<string, AutopilotQuestUse>> quests)
    {
        ArgumentNullException.ThrowIfNull(quests);
        var added = 0;
        foreach (var (key, use) in quests)
        {
            if (Quests.TryAdd(key, use))
            {
                added++;
            }
        }

        return added;
    }

    /// <summary>The band that holds <paramref name="level"/>, or null.</summary>
    public AutopilotLadderBand? BandFor(int level) => Ladder.FirstOrDefault(b => b.Holds(level));

    /// <summary>Adds each key not in <see cref="Grounds"/> as <see cref="AutopilotGroundUse.Command"/>, so the next save writes it; returns how many were added.</summary>
    public int AddMissingGrounds(IEnumerable<string> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        var added = 0;
        foreach (var key in keys)
        {
            if (Grounds.TryAdd(key, AutopilotGroundUse.Command))
            {
                added++;
            }
        }

        return added;
    }
}

/// <summary>What is wrong with a line of the settings file.</summary>
public enum AutopilotSettingsProblemKind
{
    /// <summary>Neither a comment, a <c>[Section]</c> nor a <c>key = value</c>.</summary>
    NotALine,

    /// <summary>A key before any section.</summary>
    OutsideSection,

    /// <summary>A section the file does not have, or a key under one.</summary>
    UnknownSection,

    /// <summary>A key of <c>[Settings]</c> the file does not have.</summary>
    UnknownSetting,

    /// <summary>A value that is not one of the words its key allows.</summary>
    NotAWord,

    /// <summary>A count that is not a whole number of 0 or more.</summary>
    NotACount,

    /// <summary>A key, or a ground in a band, that came earlier.</summary>
    Duplicate,

    /// <summary>A ground name with a character a ground's key never has (keys are lower-case words joined by '-').</summary>
    BadGroundName,

    /// <summary>A ground name no hunting ground has.</summary>
    UnknownGround,

    /// <summary>A level range, a quest's level, or an old band, that is not <c>from-to</c> with 1 &lt;= from &lt;= to (a quest's single level: 1 or more).</summary>
    BadBand,

    /// <summary>An old band that shares a level with an earlier one.</summary>
    OverlappingBands,

    /// <summary>An old band with no ground.</summary>
    NoGround,

    /// <summary>A quest name with a character a quest's key never has (keys are lower-case words joined by '-').</summary>
    BadQuestName,

    /// <summary>A quest name the file does not hold: not in the quest catalog, or a quest of the ladder's own first rungs, which stay as they are.</summary>
    UnknownQuest,

    /// <summary>A key or value an edit cannot write: empty, or holding a line break, or a value holding ';' or '#' (<see cref="AutopilotSettingsFile.Edit"/>).</summary>
    BadText,

    /// <summary>A material of <c>[Salvage]</c> no salvage has.</summary>
    UnknownMaterial,
}

/// <summary>A line of the settings file kept out of the values.</summary>
/// <param name="Line">The line number, from 1.</param>
/// <param name="Kind">What is wrong.</param>
/// <param name="Text">What is wrong, in words, with the line's text.</param>
public sealed record AutopilotSettingsProblem(int Line, AutopilotSettingsProblemKind Kind, string Text)
{
    internal bool Retired { get; init; }

    /// <inheritdoc/>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"line {Line}: {Text}");
}

/// <summary>What <see cref="AutopilotSettingsFile.Edit"/> made: the new text, or the refusal's kind; and in words what changed or why not.</summary>
/// <param name="Text">The file's new text; null when refused.</param>
/// <param name="Refusal">The refusal's kind; null when the edit stands.</param>
/// <param name="Detail">What changed, or why it was refused.</param>
public sealed record AutopilotSettingsEdit(string? Text, AutopilotSettingsProblemKind? Refusal, string Detail)
{
    /// <summary>A refusal by name.</summary>
    internal static AutopilotSettingsEdit Refused(AutopilotSettingsProblemKind kind, string detail) => new(null, kind, detail);

    /// <summary>The refusal's name in a report: <c>settings:&lt;kind&gt;</c> in words joined by '-' (<c>settings:not-a-word</c>); null when the edit stands.</summary>
    public string? Name => Refusal is { } kind ? "settings:" + string.Concat(kind.ToString().Select((c, i) => char.IsUpper(c) ? (i > 0 ? "-" : string.Empty) + char.ToLowerInvariant(c) : c.ToString())) : null;
}

/// <summary>A settings file read by <see cref="AutopilotSettingsFile.Parse"/>: the values, and every line kept out of them.</summary>
public sealed record AutopilotSettingsRead(AutopilotSettings Settings, IReadOnlyList<AutopilotSettingsProblem> Problems);

/// <summary>An old <c>[Ladder]</c> section turned into ground ranges (<see cref="AutopilotSettingsFile.ConvertLadder"/>).</summary>
/// <param name="Text">The file's text without the section, the ranges in <c>[Grounds]</c>.</param>
/// <param name="Notes">What was done, and each band or ground that did not convert as written, for the log.</param>
public sealed record AutopilotLadderConversion(string Text, IReadOnlyList<string> Notes);

/// <summary>
/// A character's autopilot settings file, <c>Autopilot-&lt;character&gt;.ini</c>: where she hunts and what she carries, in words (docs/session.md section 220). Read and written as text; the host
/// keeps the file. A line that cannot be read is kept out of the values and named with its line number. Writing keeps every line the owner wrote, changes only the values that differ, and adds new keys at
/// their section's end. The <c>[Settings]</c> and <c>[Display]</c> keys and <c>Template</c> are in <c>AutopilotSettingsFile.Table.cs</c>.
/// </summary>
public static partial class AutopilotSettingsFile
{
    /// <summary>The sections, in the order a new file has them.</summary>
    public static IReadOnlyList<string> Sections { get; } = ["Settings", "Grounds", "Items", SalvageSection, LootSection, "Quests", QuestCashSection, DisplaySection];

    /// <summary>The section of the salvage materials: <c>material = off | lowest workmanship, full bags</c>.</summary>
    public const string SalvageSection = "Salvage";

    /// <summary>The word of a material she does not salvage.</summary>
    public const string SalvageOffWord = "off";

    /// <summary>The highest workmanship a <c>[Salvage]</c> line takes, an item's highest.</summary>
    public const int MaxSalvageWorkmanship = 10;

    /// <summary>The most bags a <c>[Salvage]</c> line takes: a bound against a mistyped count, not a game fact.</summary>
    public const int MaxSalvageBags = 100;

    private const string SalvageComment = "; material = off | lowest workmanship, full bags to gather. A material not listed is off; any salvage material may be named.";

    /// <summary>The section of the owner's loot floors: <c>smallest_coin_pile</c>, and <c>ground-key | default = payout, per burden [| payout, per burden]</c>.</summary>
    public const string LootSection = "Loot";

    /// <summary>The <c>[Loot]</c> key of the smallest coin pile taken, in pyreals.</summary>
    public const string SmallestCoinPileKey = "smallest_coin_pile";

    /// <summary>The largest <c>smallest_coin_pile</c>: a bound against a mistyped count, not a game fact.</summary>
    public const long MaxSmallestCoinPile = 1_000_000;

    private const string LootComment =
        "; smallest_coin_pile = off | pyreals: a coin pile under it is left on the corpse (0 = every pile is taken, off = none is).\r\n" +
        "; ground-key = minimum sale payout, minimum payout per burden [| the same once she buffs herself]. An unlisted ground uses default. Without either line, a climber on a quest uses the hunting ground for her level if listed.\r\n" +
        "; tools\\loot-table.ps1 floors works the lines out from the grounds' loot tables (docs/loot-table.md).\r\n" +
        "; The Redoubt's, the Outskirts', the Retreat's and the Burrow's lines (0, 9) and the Sho den's (4000, 54) are their old ground figures: the value a burden unit (10; 60) times the home buyers' buy price 0.9 (Renald and Cindrue; ACE Vendor.cs 591-598, payout = floor(rate x Value + 0.1)), the least payout as it was.";

    /// <summary>The section of the quests' cash holds: <c>quest-key = gate | pyreals</c>.</summary>
    public const string QuestCashSection = "QuestCash";

    /// <summary>The keys of every quest of the catalog, the ladder's first-level quests too (<see cref="QuestKeys"/> leaves those out).</summary>
    public static IReadOnlySet<string> AllQuestKeys() => QuestCatalog.All.Select(q => q.Key).ToHashSet(StringComparer.Ordinal);

    /// <summary>The section of the window, the UI scale and the graphics, read by the launchers before the game starts and, for the graphics, by the game at its start.</summary>
    public const string DisplaySection = "Display";

    /// <summary>The old section a file may still have: read once, its bands turned into ground ranges, and taken out (<see cref="ConvertLadder"/>).</summary>
    public const string OldLadderSection = "Ladder";

    /// <summary>The keys the file no longer holds, by section, with what a line that still names one is told: it is kept out and the rest of the file stands (the owner, 2026-12-14: the Mana Potion settings are potions_max_level and potions_to_carry).</summary>
    private static readonly Dictionary<(string Section, string Key), string> RetiredKeys = new()
    {
        [("Settings", "mana_potions")] = "the way out keeps no reserve; potions_to_carry is the count she carries",
        [("Settings", "mana_potions_under_level")] = "use potions_max_level, the highest level at which she carries Mana Potions",
        [("Settings", "leave_after_retreats")] = "a ground that fails her is set aside for one buff cycle at its first failure, so no count of retreats is kept",
        [("Settings", "opener_tries")] = "tries_before_moving_on is the one count of tries every place gives a thing before it goes on, the opener's casts too",
        [(LootSection, "floors")] = "a ground's line always applies, and smallest_coin_pile with it",
    };

    /// <summary>The quest word that runs a quest first, once, at the run's start; replaces <c>--autopilot-start-quest</c>, which overrides it for one release.</summary>
    public const string NowWord = "now";

    /// <summary>The word of no stop rule.</summary>
    public const string NoneWord = "none";

    /// <summary>The word of a window that fills the screen.</summary>
    public const string FullScreenWord = "fullscreen";

    /// <summary>The file's name for <paramref name="character"/>; a character a file name cannot hold becomes an underscore (<see cref="ScreenLayoutFile.FileNamePart"/>).</summary>
    public static string FileName(string character) => $"Autopilot-{ScreenLayoutFile.FileNamePart(character)}.ini";

    /// <summary>The option that picks which of the character's files is read: <c>--settings=&lt;name&gt;</c> reads <c>Autopilot-&lt;name&gt;.ini</c>.</summary>
    public const string SettingsOption = AutopilotOptions.SettingsOption;

    /// <summary>The name the file is read by: <see cref="SettingsOption"/>'s value when it is given and not empty, else the character's.</summary>
    public static string NameFor(string character, IEnumerable<Options.CommandLineArgument> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return arguments.LastOrDefault(a => a.Name == SettingsOption) is { Value.Length: > 0 } given ? given.Value.Trim() : character;
    }

    /// <summary>
    /// A character's first file, written from what the code does today so that creating it changes nothing: the grounds of the ladder's ground rungs and their alternates given the levels of the rungs that name them, in an
    /// order that keeps every rung's own ground first and its alternates in order (a pending one, which has no profile, is left out); every other ground of <paramref name="groundKeys"/> <c>command</c>; the settings at their
    /// defaults; <paramref name="dropItems"/> DROP; and each quest of <paramref name="quests"/> with its word.
    /// </summary>
    /// <param name="ladder">The committed ladder.</param>
    /// <param name="groundKeys">The ground catalog's keys.</param>
    /// <param name="dropItems">The items written DROP.</param>
    /// <param name="quests">Each quest's first word (<see cref="QuestDefaults()"/>); null writes none.</param>
    public static AutopilotSettings First(Ladder ladder, IEnumerable<string> groundKeys, IEnumerable<string> dropItems, IEnumerable<KeyValuePair<string, AutopilotQuestUse>>? quests = null)
    {
        ArgumentNullException.ThrowIfNull(ladder);
        ArgumentNullException.ThrowIfNull(groundKeys);
        ArgumentNullException.ThrowIfNull(dropItems);
        var settings = new AutopilotSettings();
        var bands = new List<AutopilotLadderBand>();
        foreach (var rung in ladder.Rungs)
        {
            if (rung.Kind != LadderRungKind.Ground || rung.GroundKey is null || rung.Pending)
            {
                continue;
            }

            var grounds = new List<string> { rung.GroundKey };
            grounds.AddRange(rung.Alternates.Where(a => !a.Pending && !grounds.Contains(a.GroundKey, StringComparer.Ordinal)).Select(a => a.GroundKey));
            bands.Add(new AutopilotLadderBand(rung.Band.From, rung.Band.To, grounds.AsReadOnly()));
        }

        var notes = new List<string>();
        foreach (var (ground, range) in RangesOf(bands, notes))
        {
            settings.SetRange(ground, range.From, range.To);
        }

        if (notes.Count > 0)
        {
            throw new InvalidOperationException($"the ladder {ladder.Key}'s rungs make no ground ranges as written: {string.Join("; ", notes)}");
        }

        settings.AddMissingGrounds(groundKeys);

        foreach (var item in dropItems)
        {
            settings.Items[item] = AutopilotItemKeep.Drop;
        }

        if (quests is not null)
        {
            settings.AddMissingQuests(quests);
        }

        return settings;
    }

    /// <summary>The first file the game writes for a character with none, which plays as <c>other</c>: <see cref="First(Mage.CharacterRole)"/> of the role that word reads as.</summary>
    public static AutopilotSettings First() => First(Mage.CharacterRole.Of(AutopilotPlaysAs.Other));

    /// <summary>The first file from the role's ladder, the ground catalog, <see cref="AutopilotComponentDrops"/> and <see cref="QuestDefaults(Mage.CharacterRole)"/>, with the loot floors of <see cref="FirstLootLines"/>.</summary>
    public static AutopilotSettings First(Mage.CharacterRole role)
    {
        var settings = First(LadderLoader.For(role), GroundCatalog.All.Select(g => g.Key), AutopilotComponentDrops.Names, QuestDefaults(role));
        foreach (var (ground, line) in FirstLootLines)
        {
            settings.LootLines[ground] = Mage.LootFloorLine.Parse(line)!;
        }

        return settings;
    }

    /// <summary>
    /// Today's word of each quest the file holds (<see cref="QuestKeys"/>), in the catalog's order, as the level up job runs it with <c>--autopilot-ladder-quests</c> at its default: <c>auto</c> for a quest a rule of hers picks
    /// (<see cref="PickedByHerself"/>: a ladder errand or a trophy turn-in, all of which the default runs when their own rules allow); <c>command</c> for a kill task, which has never run unprompted, and for an on-demand quest
    /// (a skill downgrade, a stone, the full Academy route), which only an order runs.
    /// </summary>
    public static IReadOnlyList<KeyValuePair<string, AutopilotQuestUse>> QuestDefaults() => QuestDefaults(Mage.CharacterRole.Of(AutopilotPlaysAs.Other));

    /// <summary><see cref="QuestDefaults()"/> for a role: the quests it is given (<see cref="QuestCatalog.For"/>), less the quest rungs of its own ladder.</summary>
    public static IReadOnlyList<KeyValuePair<string, AutopilotQuestUse>> QuestDefaults(Mage.CharacterRole role)
    {
        ArgumentNullException.ThrowIfNull(role);
        return QuestDefaults(QuestCatalog.For(role), LadderLoader.For(role));
    }

    /// <summary><see cref="QuestDefaults()"/> over <paramref name="quests"/>, less the quest rungs of <paramref name="ladder"/>. The dailies (<see cref="DailyQuests"/>) and the villa's four stone fetches are among them: each has its own word, and <c>daily_quests</c> stays the master switch of the dailies.</summary>
    public static IReadOnlyList<KeyValuePair<string, AutopilotQuestUse>> QuestDefaults(IEnumerable<Quest> quests, Ladder ladder)
    {
        ArgumentNullException.ThrowIfNull(quests);
        ArgumentNullException.ThrowIfNull(ladder);
        var rungs = LadderRungQuests(ladder);
        return [.. quests.Where(q => !rungs.Contains(q.Key)).Select(q => KeyValuePair.Create(q.Key, PickedByHerself(q) ? AutopilotQuestUse.Auto : AutopilotQuestUse.Command))];
    }

    /// <summary>
    /// The keys a file may hold: the quest catalog less the ladder's quest rungs (the Training Academy and the Pathwarden chest, her first gear), which stay as they are. Asked before a file has said its role, so it holds
    /// every role's quests, and every role's ladder has the same quest rungs.
    /// </summary>
    public static IReadOnlySet<string> QuestKeys() => QuestDefaults(QuestCatalog.All, LadderLoader.For(Mage.CharacterRole.Of(AutopilotPlaysAs.Other))).Select(q => q.Key).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// True for a quest a rule of hers may pick by default: a ladder errand (a ladder band, <see cref="AutopilotQuestRule.LadderCalls"/>), a trophy turn-in (a hunt-until step on a ground,
    /// <see cref="AutopilotQuestRule.Trophies"/>), a daily (<see cref="DailyQuests"/>, which <c>daily_quests</c> also has to allow) or one of the villa's stone fetches (<see cref="Housing.WritFacts.Caves"/>), never another kill task.
    /// A kill task is picked by herself only when the file says so (<see cref="LadderKillTask"/>).
    /// </summary>
    public static bool PickedByHerself(Quest quest) =>
        quest is not null && !IsKillTask(quest)
        && (quest.Ladder is not null || DailyQuests.Is(quest.Key) || Housing.WritFacts.Caves.Any(c => c.QuestKey == quest.Key) || quest.Steps.Any(s => s.Kind == QuestStepKind.HuntUntil && s.Ground is not null));

    /// <summary>True for a kill task the file decides: a quest with a kill step (<see cref="LadderKillTask"/>), not a daily (<see cref="DailyQuests"/>, which <c>--daily-quests</c> decides).</summary>
    public static bool IsKillTask(Quest quest) => quest is not null && quest.Steps.Any(s => s.Kind == QuestStepKind.Kill) && !DailyQuests.Is(quest.Key);

    private static HashSet<string> LadderRungQuests(Ladder ladder) => ladder.Rungs.Where(r => r.Kind == LadderRungKind.Quest).SelectMany(r => r.QuestKeys).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// The sprint's top level: a fresh climber's file ends its ranges here (<see cref="FirstTo"/>). M6's goal is level 126 (M6 D149, superseding the cap at 80), the committed ladder's top, so her ranges are the first
    /// file's as they are.
    /// </summary>
    public const int SprintTopLevel = 126;

    /// <summary>The sprint's <c>salvage_from_level</c> (the owner, 2026-12-16).</summary>
    public const int SprintSalvageFromLevel = 40;

    /// <summary>The file a fresh climber's launcher writes (<c>tools/templates/Autopilot-Qwinnie.ini</c>): <see cref="Sprint"/> over <see cref="Template"/>.</summary>
    public static string SprintText() => Write(null, Sprint());

    /// <summary>
    /// Qwinnie's sprint file: <see cref="FirstTo"/> at <see cref="SprintTopLevel"/> with no level stop (M6 D149), looting on, and the owner's quest lines: the Atlan wand from <see cref="SprintWandLevel"/>, each repeatable quest at the levels <see cref="SprintWindows"/>;
    /// the on-screen clock to the M6 target of 80; <see cref="SprintQuestsOff"/> off. Every other quest keeps today's word. The rules of play the sprint turns on are on, and <see cref="SprintHeldGround"/> is <c>command</c>.
    /// </summary>
    public static AutopilotSettings Sprint()
    {
        var settings = FirstTo(SprintTopLevel);
        settings.PlaysAs = AutopilotPlaysAs.Climber;
        settings.EnduranceForCoordination = true; // the owner's ruling of 2026-11-18: Endurance 100 and Coordination 10 at creation
        settings.Look = Scenarios.ClimberLooks.AuburnPigtails; // the owner's choice of 2026-11-28
        settings.LoyaltyFromLevel = SprintLoyaltyLevel;
        settings.Loot = true;
        // Qwinnie's replenishable stock for Wren. See docs/wren.md for the roll and pack budgets.
        settings.SalvageWants.Clear();
        settings.SalvageWants[SalvageMaterials.ByName("Peridot")!.Id] = new SalvageWant(4, 25);
        settings.SalvageWants[SalvageMaterials.ByName("Steel")!.Id] = new SalvageWant(8, 16, 6);
        settings.SalvageWants[SalvageMaterials.ByName("Green Garnet")!.Id] = new SalvageWant(8, 6, 2);
        settings.SalvageWants[SalvageMaterials.ByName("Red Garnet")!.Id] = new SalvageWant(4, 20);
        settings.SalvageWants[SalvageMaterials.ByName("White Sapphire")!.Id] = new SalvageWant(4, 9);
        settings.SalvageWants[SalvageMaterials.ByName("Opal")!.Id] = new SalvageWant(8, 2);
        settings.SalvageWants[SalvageMaterials.ByName("Zircon")!.Id] = new SalvageWant(4, 9);
        settings.SalvageWants[SalvageMaterials.ByName("Linen")!.Id] = new SalvageWant(8, 2);
        settings.SalvageWants[SalvageMaterials.ByName("Yellow Topaz")!.Id] = new SalvageWant(4, 9);
        settings.TaperKeepWithBot = 750; // Qwinnie's extra 100 for longer outings (owner, 2026-12-21).
        settings.EverySpell = false;
        // Keep unproved routes available for explicit trials without scheduling them on the climb.
        foreach (var quest in new[] { Quests.WhisperingBlade.Key, "burun-history", "diamond-heart-trade",
            "oorjit-crystalline-wisp-kill-task", "aidene-iron-spined-chittick-kill-task" })
        {
            settings.SetQuestWord(quest, AutopilotQuestUse.Command);
        }
        foreach (var (quest, from, to) in SprintWindows)
        {
            settings.SetQuestLevels(quest, new AutopilotQuestLevels(from, to));
        }

        foreach (var quest in SprintQuestsOff)
        {
            settings.SetQuestWord(quest, AutopilotQuestUse.Off);
        }

        settings.SetQuestLevels(SprintWand, new AutopilotQuestLevels(SprintWandLevel, null));
        settings.SetQuestLevels(AlchemyDowngrade, new AutopilotQuestLevels(79, null));
        settings.MeleeDefenseFromLevel = 80;
        settings.Finish = FinishGoals.Wand | FinishGoals.Villa; // the sprint's end goals (M6 D151): the Atlan wand and the villa
        settings.TimerToLevel = 80;
        settings.QuestCash[SprintCashQuest] = new QuestCashWant(null); // the first dungeon pays for the next gate
        settings.WalkGroup = Movement.Wayfinding.WalkGroupMode.Report;
        settings.DailyQuests = DailyQuestMode.On;
        settings.GearKeep = Quartermaster.GearJudgeMode.On;
        settings.OutfitArmour = Quartermaster.GearJudgeMode.On;
        settings.OutfitOutdoor = Quartermaster.GearJudgeMode.On;
        settings.OutfitField = Quartermaster.GearJudgeMode.On;
        settings.GateFirst = true;
        settings.QuestExitRecall = true;
        settings.ManaChargesAtOnce = true;
        settings.Salvage = SalvageMode.On; // the owner, 2026-12-16
        settings.SalvageFromLevel = SprintSalvageFromLevel;
        settings.TripWaitSeconds = (int)AutopilotScenario.KeeperTripLullSeconds; // the fight-back's own wait, so one figure serves the hunt's owed trip too
        // Keep the opening quest and the Female Tusk window. From the Lodge on,
        // compare every enabled ground the actual route admits. With no custom
        // bands there, the built-in ladder remains the fallback and owns the gates.
        settings.Pick = AutopilotPick.Rating;
        var opening = settings.Ranges["tusker-burrow"];
        foreach (var (key, range) in settings.Ranges.ToArray())
        {
            if (range.From > opening.To)
            {
                settings.SetWord(key, AutopilotGroundUse.Auto);
            }
        }

        settings.SetWord(SprintHeldGround, AutopilotGroundUse.Command);
        settings.SmallestCoinPile = SprintSmallestCoinPile;
        return settings;
    }

    /// <summary>
    /// Qwinnie's coin (the owner, 2026-12-17): none. A coin pick-up took 2.9 s in sprint run m6r18; piles before level 25 came to 4,394 pyreals in all and the largest of the run was 4,953 (the run's
    /// loot log), far under the least payout of the items her floors take a pick-up for.
    /// </summary>
    public const long SprintSmallestCoinPile = Mage.MageLootThresholds.NoCoin;

    /// <summary>
    /// The <c>[Loot]</c> lines of every first file, all from a war mage's runs: <c>tools\loot-table.ps1 floors</c> over the 25,000-corpse tables (seed 0) with run m6r18's measured inputs, the main pack filled to 80% in an
    /// hour, and, for the three grounds of her last levels, in four hours once she buffs herself (docs/loot-table.md, "Her loot floors"). A ground with no rate of its own takes a measured one: the Cavern the Cave's, the Habitat
    /// the Abode's, the Quarters and Temple Fort Tethana the Barracks', the Holding and the Black Spawn Den the Armory's. Too few corpses were measured on the Redoubt, the Outskirts, the Retreat, the Burrow and the Sho den, so
    /// their lines are their old ground figures, converted as <see cref="LootComment"/> says. The Crater Caves line uses a full recorded mote hunt (docs/loot-table.md).
    /// </summary>
    public static readonly IReadOnlyList<(string Ground, string Line)> FirstLootLines =
    [
        ("tusker-lodge", "8750, 10"),
        ("tusker-cave", "6500, 0"),
        ("tusker-cavern", "8750, 0"),
        ("tusker-abode", "12500, 0"),
        ("tusker-habitat", "12000, 10"),
        ("tusker-barracks", "10500, 10"),
        ("tusker-quarters", "10250, 10"),
        ("tusker-temple-fort-tethana", "9750, 10"),
        ("tusker-armory", "12500, 10 | 21000, 20"),
        ("tusker-holding", "12750, 10 | 21000, 15"),
        ("black-spawn-den-aluvian", "9500, 10 | 19000, 5"),
        ("black-spawn-den-sho", "4000, 54"),
        ("holtburg-redoubt", "0, 4"),
        ("holtburg-outskirts", "0, 9"),
        ("tusker-retreat", "0, 9"),
        ("tusker-burrow", "0, 9"),
        ("crater-caves", "10500, 50"),
        ("crystalline-crag", "12500, 10 | 21000, 20"),
        ("crystalline-portal-70", "12500, 10 | 21000, 20"),
    ];

    /// <summary>
    /// The first file of a climber that plays the war mage's ladder, cheat-free, created with the traditional mage's attributes: <see cref="First()"/> with <c>plays_as = climber</c>
    /// (<c>tools/templates/Autopilot-Winnie.ini</c>, the climb launcher's copy for the ladder's own character).
    /// </summary>
    public static AutopilotSettings FirstClimber()
    {
        var settings = First();
        settings.PlaysAs = AutopilotPlaysAs.Climber;
        return settings;
    }

    /// <summary>
    /// The first file of the live test character (<c>tools/templates/Autopilot-Dora.ini</c>, her launcher's copy): <see cref="FirstClimber"/> with the cheat-free guards off, since her build scenario grants her level, spells and supplies
    /// (docs/session.md section 219), no buff bot bank (the owner, 2026-12-10: his reset drops only the climbers' pieces), and the swapped Endurance and Coordination at creation.
    /// </summary>
    public static AutopilotSettings FirstTestClimber()
    {
        var settings = FirstClimber();
        settings.CheatFree = false;
        settings.BanksWithBuffBot = false;
        settings.EnduranceForCoordination = true;
        return settings;
    }

    /// <summary>
    /// The first file of the swordsman (<c>tools/templates/Autopilot-Hazzard.ini</c>, the climb launcher's copy): <see cref="First(Mage.CharacterRole)"/> of his role, looting on, his word for the buff bot and his rest lines written out.
    /// Off: the bot's bank, the villa, a scroll for every spell and the early end of the bot's visits.
    /// </summary>
    public static AutopilotSettings FirstSwordsman()
    {
        var role = Mage.CharacterRole.Fighter;
        var settings = First(role);
        settings.PlaysAs = AutopilotPlaysAs.Fighter;
        SwordsmanValues(settings);
        settings.BuffBotWord = role.BuffBotRound;
        (settings.PullRestStaminaPercent, settings.PullRestHealthPercent, settings.PullRestUntilPercent) = (role.PullRest?.StaminaPercent, role.PullRest?.HealthPercent, role.PullRest?.UntilPercent);
        return settings;
    }

    /// <summary>
    /// The swordsman's values where they are not the settings' own defaults: in his first file, and for a line his file leaves out or that is refused (<see cref="Parse"/>), so that he neither banks with the buff bot nor buys another
    /// villa than his.
    /// </summary>
    private static void SwordsmanValues(AutopilotSettings settings)
    {
        settings.BanksWithBuffBot = false;
        settings.Loot = true;
        settings.EverySpell = false;
        settings.SelfBuffCutover = Mage.SelfBuffCutover.Off;
        settings.VillaHouse = Housing.VillaFacts.House1422.HouseId;
        settings.OutfitArmour = Quartermaster.GearJudgeMode.On; // his hour is often bound by the creatures that come back, and every set earns the same then
    }

    /// <summary>The text of <see cref="FirstClimber"/> over <see cref="Template"/>.</summary>
    public static string FirstClimberText() => Write(null, FirstClimber());

    /// <summary>The text of <see cref="FirstTestClimber"/> over <see cref="Template"/>.</summary>
    public static string FirstTestClimberText() => Write(null, FirstTestClimber());

    /// <summary>The text of <see cref="FirstSwordsman"/> over <see cref="Template"/>.</summary>
    public static string FirstSwordsmanText() => Write(null, FirstSwordsman());

    /// <summary>The ground Qwinnie's file holds: <c>command</c>, so only an order sends her there.</summary>
    public const string SprintHeldGround = "tusker-holding";

    /// <summary>The quest whose hold waits for the next gate's coin in a fresh climber's file (<c>[QuestCash]</c>).</summary>
    public const string SprintCashQuest = "worcer-heirlooms";

    /// <summary>
    /// The first and last levels for each repeatable quest in Qwinnie's file. See docs/autopilot-rules.md, "Repeats by level window".
    /// the Male, Female and Crimsonback tusks to the last level her measured experience an hour is under what their turn-in pays an hour (39, 41, 60);
    /// the Tusker Guard kill task from the Barracks' gate (40) to the last level her own ground pays under the round's rate (57), because her hunting rate climbs to the Armory's after it;
    /// Massein from 35 with an early readiness check and Zahir from 45 to <see cref="SprintTopLevel"/>. Both pay fixed experience.
    /// Rothe's daily from level 40, the floor that section rules, to <see cref="SprintTopLevel"/>.
    /// Qwinnie repeats the ten-field Menhir route through level 150 even after the sprint's hunting ladder ends.
    /// </summary>
    public static readonly IReadOnlyList<(string Quest, int From, int To)> SprintWindows =
    [
        ("tusk-male", 5, 39),
        ("tusk-female", 1, 41),
        ("tusk-crimsonback", 12, 60),
        ("tusker-guard-kill-task", 40, 57),
        ("massein-mosswart-kill-task", 35, SprintTopLevel),
        ("menhir-research", 50, 150),
        ("zahir-elemental-kill-task", 45, SprintTopLevel),
        ("rothe-tumerok-kill-task", 40, SprintTopLevel),
    ];

    /// <summary>The quests a sprint never runs: they pay less experience a minute than the hunt does at their levels (docs/autopilot-rules.md).</summary>
    public static readonly IReadOnlyList<string> SprintQuestsOff = ["lubziklan-stolen-goods", "nen-ai-pet-drudge"];

    /// <summary>The Atlan wand's key (<see cref="FinishRule.WandKey"/>), from <see cref="SprintWandLevel"/> in Qwinnie's file.</summary>
    public const string SprintWand = FinishRule.WandKey;

    /// <summary>The owner's level for the Atlan wand in Qwinnie's file (M6 D148): <c>atlan-wand = 65</c>.</summary>
    public const int SprintWandLevel = 65;

    /// <summary>The Temple of Forgetfulness order for Alchemy.</summary>
    public const string AlchemyDowngrade = "downgrade-alchemy";

    /// <summary>
    /// <see cref="First()"/> with every range ending at <paramref name="topLevel"/> at the latest; a range that starts past it goes, its ground left <c>auto</c>. A level past the top is in no range, so the committed
    /// ladder's rung stands for it (<see cref="AutopilotGroundRules"/>).
    /// </summary>
    public static AutopilotSettings FirstTo(int topLevel)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(topLevel, 1);
        var settings = First();
        foreach (var (key, range) in settings.Ranges.ToList())
        {
            if (range.From > topLevel)
            {
                settings.Ranges.Remove(key);
            }
            else if (range.To > topLevel)
            {
                settings.Ranges[key] = range with { To = topLevel };
            }
        }

        return settings;
    }

    /// <summary>
    /// An old file's <c>[Ladder]</c> section turned into ground ranges, or null when the text has none. Each ground an <c>auto</c> line names in the bands gets the levels of the bands that name it (one run of levels; a ground
    /// named again past a gap keeps its first run), and the ranged grounds are written at <c>[Grounds]</c>' end in an order that keeps each band's own ground first and its alternates in order. A ground the bands name whose
    /// word is <c>never</c> or <c>command</c> (or that is not in <c>[Grounds]</c>) keeps its word, as the band's ladder held it; a ground that has a range already keeps it. The section goes. Each change from what the bands
    /// said is in the notes.
    /// </summary>
    /// <param name="text">The file's text.</param>
    /// <param name="knownGrounds">The catalog's keys, as <see cref="Parse"/> takes them.</param>
    /// <param name="file">The file's name, for the notes.</param>
    public static AutopilotLadderConversion? ConvertLadder(string? text, IReadOnlySet<string>? knownGrounds, string file)
    {
        if (text is null || !Scan(text, null, []).Any(l => l.Header == OldLadderSection))
        {
            return null;
        }

        var settings = Parse(text, knownGrounds).Settings;
        var notes = new List<string>();
        var kept = new List<AutopilotLadderBand>();
        foreach (var band in settings.OldLadder.OrderBy(b => b.From))
        {
            var grounds = new List<string>();
            foreach (var g in band.Grounds)
            {
                if (settings.RangeOf(g) is { } had)
                {
                    notes.Add($"{g} has the range {had} in [Grounds] already: kept, and the band {BandKey(band.From, band.To)} does not change it");
                }
                else if (settings.GroundUse(g) is var use && use != AutopilotGroundUse.Auto)
                {
                    notes.Add($"{g} is {Word(use)} in [Grounds]: kept {Word(use)}, so the band {BandKey(band.From, band.To)} gives it no range (its ladder held it)");
                }
                else
                {
                    grounds.Add(g);
                }
            }

            if (grounds.Count > 0)
            {
                kept.Add(band with { Grounds = grounds.AsReadOnly() });
            }
        }

        var ranges = RangesOf(kept, notes);
        foreach (var (ground, _) in ranges)
        {
            settings.Grounds.Remove(ground); // written again at [Grounds]' end, in the ranges' order
        }

        var without = Write(WithoutSection(text, OldLadderSection), settings);
        foreach (var (ground, range) in ranges)
        {
            settings.SetRange(ground, range.From, range.To);
        }

        static string Line(AutopilotLadderBand b) => $"{BandKey(b.From, b.To)} = {string.Join(", ", b.Grounds)}";
        var made = settings.Ladder;
        if (!made.Select(Line).SequenceEqual(kept.Select(Line), StringComparer.Ordinal))
        {
            notes.Add($"the ranges make the bands {string.Join("; ", made.Select(Line))}, not the old section's as written ({string.Join("; ", kept.Select(Line))})");
        }

        notes.Insert(0, $"[Ladder] in {file} is read once and turned into ground ranges in [Grounds] ({(ranges.Count == 0 ? "none" : string.Join(", ", ranges.Select(r => $"{r.Ground} = {r.Range}")))}); the section is taken out of the file");
        return new AutopilotLadderConversion(Write(without, settings), notes.AsReadOnly());
    }

    /// <summary>
    /// The grounds of <paramref name="bands"/>, each with the levels of the bands that name it (its first run of levels; a later run is noted and left out), in an order that keeps every band's grounds in the band's order,
    /// ties taken in the order the grounds are first named. Where the bands' orders cannot all be kept, the first named comes first, noted.
    /// </summary>
    private static List<(string Ground, AutopilotLevelRange Range)> RangesOf(IEnumerable<AutopilotLadderBand> bands, List<string> notes)
    {
        var firstSeen = new List<string>();
        var spans = new Dictionary<string, AutopilotLevelRange>(StringComparer.Ordinal);
        var after = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var band in bands.OrderBy(b => b.From))
        {
            for (var i = 0; i < band.Grounds.Count; i++)
            {
                var g = band.Grounds[i];
                if (!spans.TryGetValue(g, out var span))
                {
                    firstSeen.Add(g);
                    spans[g] = new AutopilotLevelRange(band.From, band.To);
                    after[g] = new HashSet<string>(StringComparer.Ordinal);
                }
                else if (span.To + 1 == band.From)
                {
                    spans[g] = span with { To = band.To };
                }
                else
                {
                    notes.Add($"{g} is named again at {BandKey(band.From, band.To)} past a gap after {span}: a ground has one range, so it keeps {span}");
                    continue;
                }

                for (var j = 0; j < i; j++)
                {
                    after[g].Add(band.Grounds[j]);
                }
            }
        }

        var order = new List<string>();
        var left = new List<string>(firstSeen);
        while (left.Count > 0)
        {
            var next = left.FirstOrDefault(g => after[g].All(order.Contains));
            if (next is null)
            {
                next = left[0];
                notes.Add($"the bands put {next} and {string.Join(", ", after[next].Where(a => !order.Contains(a)))} in more than one order: {next} is listed first, as first named");
            }

            order.Add(next);
            left.Remove(next);
        }

        return [.. order.Select(g => (g, spans[g]))];
    }

    // The text without the section's header and every line up to the next header.
    private static string WithoutSection(string text, string section)
    {
        var builder = new StringBuilder();
        var inside = false;
        foreach (var line in Scan(text, null, []))
        {
            if (line.Header is not null)
            {
                inside = line.Header == section;
            }

            if (!inside)
            {
                builder.Append(line.Content).Append(line.Ending);
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// The text of the file with one line changed, through <see cref="Write"/>: <paramref name="value"/> for <paramref name="key"/> in <paramref name="section"/>, read by <see cref="Parse"/>'s rules, or with an empty value
    /// the line taken out (a ground or an item; a setting always has a value). A value <see cref="Parse"/> would keep out is refused by name and nothing changes. A changed ground keeps its place, so the order of the
    /// ranges stays.
    /// </summary>
    /// <param name="text">The file's text now (null: none yet).</param>
    /// <param name="section">The section, as <see cref="Sections"/> names it (case-blind).</param>
    /// <param name="key">A setting's key, a ground's key or an item's exact name.</param>
    /// <param name="value">The word, the count or a ground's level range (<c>from-to</c>); empty or null takes the line out.</param>
    /// <param name="knownGrounds">The catalog's keys: a ground it does not hold is refused.</param>
    /// <param name="knownQuests">The quests the file holds (<see cref="QuestKeys"/>): another is refused; null refuses none.</param>
    public static AutopilotSettingsEdit Edit(string? text, string section, string key, string? value, IReadOnlySet<string>? knownGrounds, IReadOnlySet<string>? knownQuests = null)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(key);
        var name = Sections.FirstOrDefault(s => string.Equals(s, section.Trim(), StringComparison.OrdinalIgnoreCase));
        if (name is null)
        {
            return AutopilotSettingsEdit.Refused(AutopilotSettingsProblemKind.UnknownSection, $"no section [{section}] (the sections are {string.Join(", ", Sections.Select(s => $"[{s}]"))})");
        }

        value = value?.Trim() ?? string.Empty;
        if (key.Trim().Length == 0 || key.Any(char.IsControl) || value.Any(char.IsControl) || value.IndexOfAny([';', '#']) >= 0)
        {
            return AutopilotSettingsEdit.Refused(AutopilotSettingsProblemKind.BadText, "a key is not empty, and neither a key nor a value holds a line break; a value holds no ';' or '#', which start a comment");
        }

        var read = Parse(text, knownGrounds, knownQuests);
        var settings = read.Settings;
        if (value.Length == 0)
        {
            if (Remove(settings, name, key.Trim()) is { } notRemoved)
            {
                return notRemoved;
            }
        }
        else
        {
            var one = Parse($"[{name}]\n{key} = {value}\n", knownGrounds, knownQuests);
            if (one.Problems.Count > 0)
            {
                var problem = one.Problems[0];
                return AutopilotSettingsEdit.Refused(problem.Kind, problem.Text);
            }

            if (Apply(settings, name, key, one.Settings) is { } refused)
            {
                return refused;
            }
        }

        string written;
        try
        {
            written = Write(text, settings, knownGrounds);
        }
        catch (ArgumentException e)
        {
            return AutopilotSettingsEdit.Refused(AutopilotSettingsProblemKind.BadText, e.Message);
        }

        return new AutopilotSettingsEdit(written, null, string.Equals(written, text, StringComparison.Ordinal) ? "the file already says so; nothing changed" : $"[{name}] {key.Trim()} {(value.Length == 0 ? "taken out" : "= " + value)}");
    }

    // The one value read from a line of its own laid over the file's values.
    private static AutopilotSettingsEdit? Apply(AutopilotSettings settings, string section, string key, AutopilotSettings one)
    {
        switch (section)
        {
            case "Settings":
            case DisplaySection:
                // The line set one key; the others are at their defaults in it, so only that one is taken.
                var normal = key.Trim().ToLowerInvariant();
                Apply(settings, normal, SettingText(one, normal));
                return null;
            case "Grounds":
                foreach (var (k, v) in one.Grounds)
                {
                    if (one.RangeOf(k) is { } range)
                    {
                        settings.SetRange(k, range.From, range.To);
                    }
                    else
                    {
                        settings.SetWord(k, v);
                    }
                }

                return null;
            case "Quests":
                foreach (var (k, v) in one.Quests)
                {
                    if (one.QuestLevelsOf(k) is { } levels)
                    {
                        settings.SetQuestLevels(k, levels);
                    }
                    else if (one.QuestsNow.Contains(k))
                    {
                        settings.SetQuestNow(k);
                    }
                    else
                    {
                        settings.SetQuestWord(k, v);
                    }
                }

                return null;
            case QuestCashSection:
                foreach (var (k, v) in one.QuestCash)
                {
                    settings.QuestCash[k] = v;
                }

                return null;
            case SalvageSection:
                foreach (var (k, v) in one.SalvageWants)
                {
                    settings.SalvageWants[k] = v;
                }

                return null;
            case LootSection:
                switch (key.Trim().ToLowerInvariant())
                {
                    case SmallestCoinPileKey:
                        settings.SmallestCoinPile = one.SmallestCoinPile;
                        break;
                    default:
                        foreach (var (k, v) in one.LootLines)
                        {
                            settings.LootLines[k] = v;
                        }

                        break;
                }

                return null;
            default:
                foreach (var (k, v) in one.Items)
                {
                    settings.Items[k] = v;
                }

                return null;
        }
    }

    private static AutopilotSettingsEdit? Remove(AutopilotSettings settings, string section, string key)
    {
        switch (section)
        {
            case "Settings":
            case DisplaySection:
                return AutopilotSettingsEdit.Refused(AutopilotSettingsProblemKind.NotAWord, $"a key of [{section}] is not taken out: {key} takes a value (the keys are {string.Join(", ", section == DisplaySection ? DisplayKeys : SettingKeys)})");
            case "Grounds":
                settings.Grounds.Remove(key.ToLowerInvariant());
                settings.Ranges.Remove(key.ToLowerInvariant());
                return null;
            case "Quests":
                settings.Quests.Remove(key.ToLowerInvariant());
                settings.QuestLevels.Remove(key.ToLowerInvariant());
                settings.QuestsNow.Remove(key.ToLowerInvariant());
                return null;
            case QuestCashSection:
                settings.QuestCash.Remove(key.ToLowerInvariant());
                return null;
            case SalvageSection:
                if (SalvageMaterials.ByName(key) is { } material)
                {
                    settings.SalvageWants.Remove(material.Id);
                }

                return null;
            case LootSection when key.ToLowerInvariant() is SmallestCoinPileKey:
                return AutopilotSettingsEdit.Refused(AutopilotSettingsProblemKind.NotAWord, $"a key of [{section}] is not taken out: {key} takes a value");
            case LootSection:
                settings.LootLines.Remove(key.ToLowerInvariant());
                return null;
            default:
                settings.Items.Remove(key);
                return null;
        }
    }

    /// <summary>
    /// Reads <paramref name="text"/> (null or empty: every default; a swordsman's file: <see cref="SwordsmanValues"/> over them). Section names, setting keys, ground names and words are read whatever their case; item names exactly. <c>;</c> and <c>#</c> start a
    /// comment at the start of a line, and after a value or a section. When <paramref name="knownGrounds"/> is given, a ground it does not hold is a problem; when <paramref name="knownQuests"/> is given, a quest it does
    /// not hold is.
    /// </summary>
    public static AutopilotSettingsRead Parse(string? text, IReadOnlySet<string>? knownGrounds = null, IReadOnlySet<string>? knownQuests = null) =>
        ParseProfile(text, knownGrounds, knownQuests, out _);

    internal static AutopilotSettingsRead ParseProfile(string? text, IReadOnlySet<string>? knownGrounds, IReadOnlySet<string>? knownQuests, out bool hasValues)
    {
        var problems = new List<AutopilotSettingsProblem>();
        var settings = new AutopilotSettings();
        var lines = Scan(text ?? string.Empty, knownGrounds, problems, knownQuests);
        hasValues = lines.Any(l => l.Good);
        if (lines.Any(l => l.Header == SalvageSection))
        {
            settings.SalvageWants.Clear(); // the section is in the file: its lines alone are the materials
        }

        if (lines.Any(l => l is { Good: true, Section: "Settings", Key: PlaysAsKey } && l.Canonical == Word(AutopilotPlaysAs.Fighter)))
        {
            SwordsmanValues(settings);
        }

        foreach (var line in lines.Where(l => l.Good))
        {
            switch (line.Section)
            {
                case "Settings":
                case DisplaySection:
                    Apply(settings, line.Key!, line.Canonical!);
                    break;
                case "Grounds":
                    if (line.Band is { } range)
                    {
                        settings.SetRange(line.Key!, range.From, range.To);
                    }
                    else
                    {
                        settings.SetWord(line.Key!, ParseWord<AutopilotGroundUse>(line.Canonical!)!.Value);
                    }

                    break;
                case OldLadderSection:
                    settings.OldLadder.Add(line.Band!);
                    break;
                case "Items":
                    settings.Items[line.Key!] = ParseWord<AutopilotItemKeep>(line.Canonical!)!.Value;
                    break;
                case SalvageSection:
                    var salvageId = SalvageMaterials.ByName(line.Key!)!.Id;
                    settings.SalvageWants[salvageId] = ParseSalvage(line.Canonical!, salvageId).Want;
                    break;
                case QuestCashSection:
                    settings.QuestCash[line.Key!] = new QuestCashWant(line.Canonical == QuestCashWant.GateWord ? null : long.Parse(line.Canonical!, CultureInfo.InvariantCulture));
                    break;
                case LootSection when line.Key == SmallestCoinPileKey:
                    settings.SmallestCoinPile = line.Canonical == SalvageOffWord ? Mage.MageLootThresholds.NoCoin : long.Parse(line.Canonical!, CultureInfo.InvariantCulture);
                    break;
                case LootSection:
                    settings.LootLines[line.Key!] = Mage.LootFloorLine.Parse(line.Canonical)!;
                    break;
                case "Quests":
                    if (line.QuestLevels is { } levels)
                    {
                        settings.SetQuestLevels(line.Key!, levels);
                    }
                    else if (line.Canonical == NowWord)
                    {
                        settings.SetQuestNow(line.Key!);
                    }
                    else
                    {
                        settings.SetQuestWord(line.Key!, ParseWord<AutopilotQuestUse>(line.Canonical!)!.Value);
                    }

                    break;
            }
        }

        return new AutopilotSettingsRead(settings, problems.AsReadOnly());
    }

    /// <summary>
    /// The text of <paramref name="settings"/> written over <paramref name="text"/> (null: <see cref="Template"/>): every line is kept but a good entry whose key the settings no longer hold; a good entry
    /// whose value differs gets the new value and keeps its key, spacing and comment; a key with no good line is added at its section's end (a missing section at the file's end). A line with a problem is
    /// left as it is. Unchanged settings give back the text unchanged.
    /// </summary>
    /// <exception cref="ArgumentException">A value the file cannot hold: a ground name that is not a key, an item name with '=', a line break or a leading '[', ';' or '#', a bad level range, or a negative
    /// count.</exception>
    public static string Write(string? text, AutopilotSettings settings, IReadOnlySet<string>? knownGrounds = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Check(settings);
        // A generated ground can disappear for one launch while its walk is being
        // re-proved. Preserve the same inactive lines that Parse left out of play.
        var lines = Scan(text ?? Template, text is null ? null : knownGrounds, []);
        var newline = lines.Select(l => l.Ending).FirstOrDefault(e => e.Length > 0) ?? "\r\n";
        var bare = Parse($"[Settings]\n{PlaysAsKey} = {Word(settings.PlaysAs)}\n").Settings; // what a file of this role reads for a key it has no line for
        var wanted = Wanted(settings, lootKeys: lines.Any(l => l.Header == LootSection) || !settings.LootAtDefaults,
            optional: OptionalRows.Where(r => r.Value.Text(settings) != r.Value.Text(Defaults) || r.Value.Text(settings) != r.Value.Text(bare) || lines.Any(l => l is { Good: true, Section: "Settings" } && l.Key == r.Key)));
        var written = new HashSet<(string Section, string Key)>();
        var output = new List<ScannedLine>();
        foreach (var line in lines)
        {
            if (!line.Good)
            {
                output.Add(line);
                continue;
            }

            var id = (line.Section!, line.Key!);
            if (!wanted.TryGetValue(id, out var value))
            {
                continue; // the settings no longer hold the key
            }

            written.Add(id);
            output.Add(value == line.Canonical ? line : line with { Content = line.Content[..line.ValueStart] + value + line.Content[(line.ValueStart + line.ValueLength)..], Canonical = value });
        }

        foreach (var section in Sections)
        {
            var missing = wanted.Where(w => w.Key.Section == section && !written.Contains(w.Key)).Select(w => $"{w.Key.Key} = {w.Value}").ToList();
            if (missing.Count == 0)
            {
                continue;
            }

            var at = InsertAt(output, section);
            if (at < 0)
            {
                if (output.Count > 0 && output[^1].Content.Trim().Length > 0)
                {
                    output.Add(Plain(string.Empty, newline));
                }

                output.Add(Plain($"[{section}]", newline));
                if (section == SalvageSection)
                {
                    output.Add(Plain(SalvageComment, newline));
                }
                else if (section == LootSection)
                {
                    output.AddRange(LootComment.Split("\r\n").Select(c => Plain(c, newline)));
                }

                at = output.Count;
            }

            output.InsertRange(at, missing.Select(m => Plain(m, newline)));
        }

        var builder = new StringBuilder();
        for (var i = 0; i < output.Count; i++)
        {
            builder.Append(output[i].Content).Append(output[i].Ending.Length == 0 && i < output.Count - 1 ? newline : output[i].Ending);
        }

        return builder.ToString();
    }

    /// <summary>
    /// The text with every key of <paramref name="catalog"/> that <paramref name="settings"/> does not name added to <c>[Grounds]</c> as <c>command</c>, and every quest of <paramref name="quests"/> it does not name added to
    /// <c>[Quests]</c> with today's word (and both to the values), or null when it names them all and nothing is written. The host calls it once at the start, after the first read: a ground the catalog gained since the file
    /// was written (a generated ground supplied at the start), and a quest a file written before <c>[Quests]</c> lacks, are written at that save.
    /// </summary>
    /// <param name="text">The file's text.</param>
    /// <param name="settings">The file's values; the grounds and quests added are added to them too.</param>
    /// <param name="catalog">The ground catalog's keys.</param>
    /// <param name="quests">Each quest the file holds with its first word (<see cref="QuestDefaults()"/>): one the values do not name is added with it; null adds none.</param>
    public static string? WithCatalog(string? text, AutopilotSettings settings, IEnumerable<string> catalog, IEnumerable<KeyValuePair<string, AutopilotQuestUse>>? quests = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var keys = catalog as IReadOnlySet<string> ?? catalog.ToHashSet(StringComparer.Ordinal);
        var added = settings.AddMissingGrounds(keys) + (quests is null ? 0 : settings.AddMissingQuests(quests));
        return added == 0 ? null : Write(text, settings, keys);
    }

    /// <summary>True for a file with no <c>[Salvage]</c> section, one written before it: the start saves it, so its materials and the <c>salvage</c> key are there to edit.</summary>
    public static bool LacksSalvage(string? text) => text is not null && !Scan(text, null, []).Any(l => l.Header == SalvageSection);

    private const int SprintLoyaltyLevel = 80;

    /// <summary>Bring an existing sprint file forward on resume. Preserve an explicit level or none and all other lines.</summary>
    public static string? AddSprintLoyalty(string file, string text)
    {
        if (!string.Equals(file, FileName(Scenarios.Journey.JourneyPlans.ModelClimber.Character), StringComparison.OrdinalIgnoreCase))
            return null;

        var lines = Scan(text, null, []);
        if (lines.Any(l => l.IsEntry && l.Content.TrimStart().StartsWith(LoyaltyFromLevelKey, StringComparison.OrdinalIgnoreCase)))
            return null;

        var at = InsertAt(lines, "Settings");
        if (at < 0) return null;
        var newline = lines.Select(l => l.Ending).FirstOrDefault(e => e.Length > 0) ?? "\r\n";
        var offset = lines.Take(at).Sum(l => l.Content.Length + l.Ending.Length);
        var prefix = lines[at - 1].Ending.Length == 0 ? newline : "";
        return text.Insert(offset, string.Create(CultureInfo.InvariantCulture, $"{prefix}{LoyaltyFromLevelKey} = {SprintLoyaltyLevel}{newline}"));
    }

    /// <summary>The canonical text of a word: KEEP and DROP upper-case, every other word lower-case.</summary>
    public static string Word<T>(T value)
        where T : struct, Enum => typeof(T) == typeof(AutopilotItemKeep) ? value.ToString().ToUpperInvariant() : value.ToString().ToLowerInvariant();

    /// <summary>True when <paramref name="name"/> can be a ground's key: lower-case words of letters and digits joined by '-'.</summary>
    public static bool IsGroundKey(string name) => name is not null && GroundKeyPattern().IsMatch(name);

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex GroundKeyPattern();

    [GeneratedRegex(@"^([0-9]+)\s*-\s*([0-9]+)$")]
    private static partial Regex BandPattern();

    /// <summary>The most pyreals a <c>[QuestCash]</c> line takes: a bound against a mistyped count, not a game fact.</summary>
    public const long MaxQuestCash = 100_000_000;

    [GeneratedRegex(@"^[0-9]+$")]
    private static partial Regex LevelPattern();

    private static T? ParseWord<T>(string text)
        where T : struct, Enum
    {
        foreach (var value in Enum.GetValues<T>())
        {
            if (string.Equals(Word(value), text, StringComparison.OrdinalIgnoreCase))
            {
                return value;
            }
        }

        return null;
    }

    private static void Apply(AutopilotSettings settings, string key, string canonical) => RowByKey[key].Value.Set(settings, canonical);

    /// <summary>The file text of a <c>[Settings]</c> or <c>[Display]</c> key's value in <paramref name="settings"/>.</summary>
    public static string SettingText(AutopilotSettings settings, string key)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return RowByKey.TryGetValue(key, out var row) ? row.Value.Text(settings) : throw new ArgumentException($"no key {key} in [Settings] or [{DisplaySection}]", nameof(key));
    }

    private static string SalvageText(SalvageWant? want) => want is null ? SalvageOffWord :
        want.LowerBags == 0 ? FormattableString.Invariant($"{want.MinWorkmanship}, {want.FullBags}") :
        FormattableString.Invariant($"{want.MinWorkmanship}, {want.FullBags}, {want.LowerBags}");

    // Steel and Green Garnet can add a separate WM4–7 target after the WM8+ target.
    private static (string? Canonical, SalvageWant? Want) ParseSalvage(string value, uint material)
    {
        if (string.Equals(value, SalvageOffWord, StringComparison.OrdinalIgnoreCase))
        {
            return (SalvageOffWord, null);
        }

        var parts = value.Split(',');
        var lower = 0;
        if (parts.Length is not (2 or 3)
            || !int.TryParse(parts[0].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var workmanship) || workmanship is < 1 or > MaxSalvageWorkmanship
            || !int.TryParse(parts[1].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var bags) || bags is < 1 or > MaxSalvageBags
            || (parts.Length == 3 && (material is not (23 or 64) || workmanship != 8
                || !int.TryParse(parts[2].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out lower) || lower is < 1 or > MaxSalvageBags)))
        {
            return (null, null);
        }

        var want = new SalvageWant(workmanship, bags, lower);
        return (SalvageText(want), want);
    }

    private static string BandKey(int from, int to) => string.Create(CultureInfo.InvariantCulture, $"{from}-{to}");

    // lootKeys: the [Loot] section's two keys are written; a file without the section, whose values are at their defaults, is not given one. optional: the rows of OptionalRows to write.
    private static Dictionary<(string Section, string Key), string> Wanted(AutopilotSettings settings, bool lootKeys, IEnumerable<SettingRow> optional)
    {
        var wanted = new Dictionary<(string, string), string>();
        foreach (var row in SettingRows.Concat(optional))
        {
            wanted[("Settings", row.Key)] = row.Value.Text(settings);
        }

        foreach (var row in DisplayRows)
        {
            wanted[(DisplaySection, row.Key)] = row.Value.Text(settings);
        }

        foreach (var (key, use) in settings.Grounds)
        {
            wanted[("Grounds", key)] = settings.RangeOf(key)?.ToString() ?? Word(use);
        }

        foreach (var (name, keep) in settings.Items)
        {
            wanted[("Items", name)] = Word(keep);
        }

        foreach (var (material, want) in settings.SalvageWants)
        {
            if (SalvageMaterials.ById(material) is { } m)
            {
                wanted[(SalvageSection, m.Name.ToLowerInvariant())] = SalvageText(want);
            }
        }

        foreach (var (key, want) in settings.QuestCash)
        {
            wanted[(QuestCashSection, key)] = want.ToString();
        }

        if (lootKeys)
        {
            wanted[(LootSection, SmallestCoinPileKey)] = settings.SmallestCoinPile == Mage.MageLootThresholds.NoCoin ? SalvageOffWord : settings.SmallestCoinPile.ToString(CultureInfo.InvariantCulture);
        }

        foreach (var (key, line) in settings.LootLines)
        {
            wanted[(LootSection, key)] = line.ToString();
        }

        foreach (var (key, use) in settings.Quests)
        {
            wanted[("Quests", key)] = settings.QuestsNow.Contains(key) ? NowWord : settings.QuestLevelsOf(key)?.ToString() ?? Word(use);
        }

        return wanted;
    }

    private static void Check(AutopilotSettings settings)
    {
        foreach (var row in RowByKey.Values)
        {
            var text = row.Value.Text(settings);
            if (row.Value.Read(row.Key, text).Canonical != text)
            {
                throw new ArgumentException($"{row.Key} = {text} is not a value the file can hold", nameof(settings));
            }
        }

        foreach (var key in settings.Grounds.Keys.Where(k => !IsGroundKey(k)))
        {
            throw new ArgumentException($"'{key}' is not a ground's key (lower-case words joined by '-')", nameof(settings));
        }

        foreach (var key in settings.Grounds.Keys)
        {
            if (settings.RangeOf(key) is { } range && (range.From < 1 || range.To < range.From))
            {
                throw new ArgumentException($"the range {range} of {key} is not 1 <= from <= to", nameof(settings));
            }
        }

        foreach (var key in settings.Quests.Keys)
        {
            if (!IsGroundKey(key))
            {
                throw new ArgumentException($"'{key}' is not a quest's key (lower-case words joined by '-')", nameof(settings));
            }

            if (settings.QuestLevelsOf(key) is { } levels && (levels.From < 1 || levels.To < levels.From))
            {
                throw new ArgumentException($"the levels {levels} of {key} are not a level of 1 or more, nor from-to with 1 <= from <= to", nameof(settings));
            }
        }

        foreach (var (key, want) in settings.QuestCash)
        {
            if (!IsGroundKey(key))
            {
                throw new ArgumentException($"'{key}' is not a quest's key (lower-case words joined by '-')", nameof(settings));
            }

            if (want.Pyreals is < 1)
            {
                throw new ArgumentException($"the cash of {key} is {want.Pyreals}, not gate or 1 pyreal or more", nameof(settings));
            }
        }

        if (settings.SmallestCoinPile is < 0 or > MaxSmallestCoinPile && settings.SmallestCoinPile != Mage.MageLootThresholds.NoCoin)
        {
            throw new ArgumentException($"{SmallestCoinPileKey} = {settings.SmallestCoinPile} is not 0 to {MaxSmallestCoinPile}", nameof(settings));
        }

        foreach (var (key, line) in settings.LootLines)
        {
            if ((key != Mage.LootFloors.DefaultKey && !IsGroundKey(key)) || Mage.LootFloorLine.Parse(line.ToString()) != line)
            {
                throw new ArgumentException($"[{LootSection}] {key} = {line} is not a line the file can hold", nameof(settings));
            }
        }

        foreach (var (material, want) in settings.SalvageWants)
        {
            if (SalvageMaterials.ById(material) is null || ParseSalvage(SalvageText(want), material).Canonical is null)
            {
                throw new ArgumentException($"salvage of material {material} = {SalvageText(want)} is not a value the file can hold", nameof(settings));
            }
        }

        foreach (var name in settings.Items.Keys)
        {
            if (name.Trim() != name || name.Length == 0 || name[0] is '[' or ';' or '#' || name.Contains('=', StringComparison.Ordinal) || name.Any(char.IsControl))
            {
                throw new ArgumentException($"the item name '{name}' cannot be a key of the file", nameof(settings));
            }
        }
    }

    // After the section's last entry, or after its header and the comments right below it; -1 when the file has no such section. The last of several same-named headers is used.
    private static int InsertAt(List<ScannedLine> lines, string section)
    {
        var header = lines.FindLastIndex(l => l.Header == section);
        if (header < 0)
        {
            return -1;
        }

        var end = header + 1;
        while (end < lines.Count && lines[end].Header is null)
        {
            end++;
        }

        var lastEntry = lines.FindLastIndex(end - 1, end - header - 1, l => l.IsEntry);
        if (lastEntry > header)
        {
            return lastEntry + 1;
        }

        var at = header + 1;
        while (at < end && lines[at].IsComment)
        {
            at++;
        }

        return at;
    }

    private static ScannedLine Plain(string content, string ending) => new(content, ending);

    private static List<ScannedLine> Scan(string text, IReadOnlySet<string>? knownGrounds, List<AutopilotSettingsProblem> problems, IReadOnlySet<string>? knownQuests = null)
    {
        var lines = new List<ScannedLine>();
        var i = 0;
        while (i < text.Length)
        {
            var n = text.IndexOf('\n', i);
            if (n < 0)
            {
                lines.Add(new ScannedLine(text[i..], string.Empty));
                break;
            }

            var end = n > i && text[n - 1] == '\r' ? n - 1 : n;
            lines.Add(new ScannedLine(text[i..end], text[end..(n + 1)]));
            i = n + 1;
        }

        string? section = null;
        string? unknownSection = null;
        var seen = new HashSet<(string, string)>();
        var bands = new List<(AutopilotLadderBand Band, int Line)>();
        for (var index = 0; index < lines.Count; index++)
        {
            var number = index + 1;
            var line = lines[index];
            var trimmed = line.Content.Trim();
            void Problem(AutopilotSettingsProblemKind kind, string what, bool retired = false) =>
                problems.Add(new AutopilotSettingsProblem(number, kind, $"{what}: '{trimmed}'") { Retired = retired });
            if (trimmed.Length == 0 || trimmed[0] is ';' or '#')
            {
                lines[index] = line with { IsComment = trimmed.Length > 0 };
                continue;
            }

            if (trimmed[0] == '[')
            {
                var head = CutComment(trimmed).Trim();
                var name = head.Length > 1 && head[^1] == ']' ? head[1..^1].Trim() : null;
                var known = name is null ? null : Sections.Append(OldLadderSection).FirstOrDefault(s => string.Equals(s, name, StringComparison.OrdinalIgnoreCase));
                section = known;
                unknownSection = known is null ? name ?? trimmed : null;
                lines[index] = line with { Header = known ?? string.Empty };
                if (name is null)
                {
                    Problem(AutopilotSettingsProblemKind.NotALine, "a section's line is [Name]");
                }
                else if (known is null)
                {
                    Problem(AutopilotSettingsProblemKind.UnknownSection, $"no section [{name}] (the sections are {string.Join(", ", Sections.Select(s => $"[{s}]"))})");
                }

                continue;
            }

            var eq = line.Content.IndexOf('=', StringComparison.Ordinal);
            var key = eq < 0 ? string.Empty : line.Content[..eq].Trim();
            if (key.Length == 0)
            {
                Problem(AutopilotSettingsProblemKind.NotALine, "not a comment, a [Section] or a key = value line");
                continue;
            }

            lines[index] = line = line with { IsEntry = true };
            var rest = line.Content[(eq + 1)..];
            var valueRegion = CutComment(rest);
            var lead = valueRegion.Length - valueRegion.TrimStart().Length;
            var value = valueRegion.Trim();
            var valueStart = eq + 1 + lead;
            if (section is null)
            {
                if (unknownSection is not null)
                {
                    Problem(AutopilotSettingsProblemKind.UnknownSection, $"a key under the unknown section {unknownSection}");
                }
                else
                {
                    Problem(AutopilotSettingsProblemKind.OutsideSection, "a key before any section");
                }

                continue;
            }

            string? normal = null;
            string? canonical = null;
            AutopilotLadderBand? band = null;
            AutopilotQuestLevels? questLevels = null;
            switch (section)
            {
                case "Settings":
                case DisplaySection:
                {
                    normal = key.ToLowerInvariant();
                    // Ignore retired combat switches in existing files.
                    if (section == "Settings" && normal is "optimize_combat" or "shared_fight_answers")
                    {
                        lines[index] = Plain(string.Empty, string.Empty);
                        continue;
                    }

                    var keys = section == DisplaySection ? DisplayKeys : SettingKeys;
                    if (!keys.Contains(normal))
                    {
                        if (RetiredKeys.TryGetValue((section, normal), out var retired))
                        {
                            Problem(AutopilotSettingsProblemKind.UnknownSetting, $"'{key}' is retired: {retired}", retired: true);
                            continue;
                        }

                        Problem(AutopilotSettingsProblemKind.UnknownSetting, $"no {(section == DisplaySection ? "display key" : "setting")} '{key}' (the keys of [{section}] are {string.Join(", ", keys)})");
                        continue;
                    }

                    var read = RowByKey[normal].Value.Read(normal, value);
                    if (read.Canonical is null)
                    {
                        Problem(read.Kind, read.Why);
                        continue;
                    }

                    canonical = read.Canonical;
                    break;
                }

                case "Grounds":
                {
                    normal = key.ToLowerInvariant();
                    if (!IsGroundKey(normal))
                    {
                        Problem(AutopilotSettingsProblemKind.BadGroundName, $"'{key}' is not a ground's name (lower-case words joined by '-')");
                        continue;
                    }

                    var range = BandPattern().Match(value);
                    if (range.Success)
                    {
                        if (!int.TryParse(range.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var low)
                            || !int.TryParse(range.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var high) || low < 1 || high < low)
                        {
                            Problem(AutopilotSettingsProblemKind.BadBand, $"'{value}' is not a level range (from-to, 1 <= from <= to)");
                            continue;
                        }

                        band = new AutopilotLadderBand(low, high, []);
                        canonical = BandKey(low, high);
                    }
                    else
                    {
                        canonical = WordOrNull<AutopilotGroundUse>(value);
                    }

                    if (canonical is null)
                    {
                        Problem(AutopilotSettingsProblemKind.NotAWord, $"a ground is one of {Words(typeof(AutopilotGroundUse))} or a level range from-to");
                        continue;
                    }

                    if (knownGrounds is not null && !knownGrounds.Contains(normal))
                    {
                        Problem(AutopilotSettingsProblemKind.UnknownGround, $"no hunting ground '{normal}'");
                        continue;
                    }

                    break;
                }

                case OldLadderSection:
                {
                    var match = BandPattern().Match(key);
                    if (!match.Success || !int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var from)
                        || !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var to) || from < 1 || to < from)
                    {
                        Problem(AutopilotSettingsProblemKind.BadBand, $"'{key}' is not a level band (from-to, 1 <= from <= to)");
                        continue;
                    }

                    var grounds = value.Length == 0 ? [] : value.Split(',').Select(g => g.Trim().ToLowerInvariant()).ToList();
                    if (grounds.Count == 0 || grounds.Any(g => g.Length == 0))
                    {
                        Problem(AutopilotSettingsProblemKind.NoGround, "a band names its grounds, comma-separated, none empty");
                        continue;
                    }

                    if (grounds.FirstOrDefault(g => !IsGroundKey(g)) is { } badName)
                    {
                        Problem(AutopilotSettingsProblemKind.BadGroundName, $"'{badName}' is not a ground's name (lower-case words joined by '-')");
                        continue;
                    }

                    if (grounds.GroupBy(g => g, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1) is { } twice)
                    {
                        Problem(AutopilotSettingsProblemKind.Duplicate, $"the band names '{twice.Key}' twice");
                        continue;
                    }

                    if (knownGrounds is not null && grounds.FirstOrDefault(g => !knownGrounds.Contains(g)) is { } unknown)
                    {
                        Problem(AutopilotSettingsProblemKind.UnknownGround, $"no hunting ground '{unknown}'");
                        continue;
                    }

                    band = new AutopilotLadderBand(from, to, grounds.AsReadOnly());
                    if (bands.FirstOrDefault(b => b.Band.Overlaps(band)) is { Band: not null } other)
                    {
                        Problem(AutopilotSettingsProblemKind.OverlappingBands, $"the band {BandKey(from, to)} shares levels with {BandKey(other.Band.From, other.Band.To)} on line {other.Line}");
                        continue;
                    }

                    bands.Add((band, number));
                    normal = BandKey(from, to);
                    canonical = string.Join(", ", grounds);
                    break;
                }

                case "Quests":
                {
                    normal = key.ToLowerInvariant();
                    if (!IsGroundKey(normal))
                    {
                        Problem(AutopilotSettingsProblemKind.BadQuestName, $"'{key}' is not a quest's name (lower-case words joined by '-')");
                        continue;
                    }

                    var range = BandPattern().Match(value);
                    if (range.Success || LevelPattern().IsMatch(value))
                    {
                        var lowRead = int.TryParse(range.Success ? range.Groups[1].Value : value, NumberStyles.None, CultureInfo.InvariantCulture, out var low);
                        int? high = null;
                        if (range.Success && int.TryParse(range.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var top))
                        {
                            high = top;
                        }

                        if (!lowRead || low < 1 || (range.Success && (high is null || high < low)))
                        {
                            Problem(AutopilotSettingsProblemKind.BadBand, $"'{value}' is not a level (1 or more) or a level range (from-to, 1 <= from <= to)");
                            continue;
                        }

                        questLevels = new AutopilotQuestLevels(low, high);
                        canonical = questLevels.ToString();
                    }
                    else if (string.Equals(value, NowWord, StringComparison.OrdinalIgnoreCase))
                    {
                        canonical = NowWord;
                    }
                    else
                    {
                        canonical = WordOrNull<AutopilotQuestUse>(value);
                    }

                    if (canonical is null)
                    {
                        Problem(AutopilotSettingsProblemKind.NotAWord, $"a quest is one of {Words(typeof(AutopilotQuestUse))} | {NowWord}, a level, or a level range from-to");
                        continue;
                    }

                    if (knownQuests is not null && !knownQuests.Contains(normal))
                    {
                        Problem(AutopilotSettingsProblemKind.UnknownQuest, $"no quest '{normal}' in the file (the quest catalog's keys, less the first levels' quests, which are the ladder's)");
                        continue;
                    }

                    break;
                }

                case QuestCashSection:
                {
                    normal = key.ToLowerInvariant();
                    if (!IsGroundKey(normal))
                    {
                        Problem(AutopilotSettingsProblemKind.BadQuestName, $"'{key}' is not a quest's name (lower-case words joined by '-')");
                        continue;
                    }

                    if (string.Equals(value, QuestCashWant.GateWord, StringComparison.OrdinalIgnoreCase))
                    {
                        canonical = QuestCashWant.GateWord;
                    }
                    else if (LevelPattern().IsMatch(value) && long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var pyreals) && pyreals is >= 1 and <= MaxQuestCash)
                    {
                        canonical = pyreals.ToString(CultureInfo.InvariantCulture);
                    }
                    else
                    {
                        Problem(AutopilotSettingsProblemKind.NotAWord, $"a quest's cash is {QuestCashWant.GateWord} or a whole number of pyreals, 1 to {MaxQuestCash:N0}");
                        continue;
                    }

                    if (knownQuests is not null && !AllQuestKeys().Contains(normal))
                    {
                        Problem(AutopilotSettingsProblemKind.UnknownQuest, $"no quest '{normal}' in the quest catalog");
                        continue;
                    }

                    break;
                }

                case LootSection:
                {
                    normal = key.ToLowerInvariant();
                    if (RetiredKeys.TryGetValue((section, normal), out var retiredLoot))
                    {
                        Problem(AutopilotSettingsProblemKind.UnknownSetting, $"'{key}' is retired: {retiredLoot}", retired: true);
                        continue;
                    }

                    if (normal == SmallestCoinPileKey && value.Equals(SalvageOffWord, StringComparison.OrdinalIgnoreCase))
                    {
                        canonical = SalvageOffWord;
                        break;
                    }

                    if (normal == SmallestCoinPileKey)
                    {
                        if (!LevelPattern().IsMatch(value) || !long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var pile) || pile > MaxSmallestCoinPile)
                        {
                            Problem(AutopilotSettingsProblemKind.NotACount, $"{SmallestCoinPileKey} is off or a whole number of pyreals, 0 to {MaxSmallestCoinPile:N0}");
                            continue;
                        }

                        canonical = pile.ToString(CultureInfo.InvariantCulture);
                        break;
                    }

                    if (normal != Mage.LootFloors.DefaultKey && !IsGroundKey(normal))
                    {
                        Problem(AutopilotSettingsProblemKind.BadGroundName, $"'{key}' is not a ground's name (lower-case words joined by '-'), {SmallestCoinPileKey} or {Mage.LootFloors.DefaultKey}");
                        continue;
                    }

                    canonical = Mage.LootFloorLine.Parse(value)?.ToString();
                    if (canonical is null)
                    {
                        Problem(AutopilotSettingsProblemKind.NotAWord, $"a ground's loot line is 'least payout, least payout a burden unit' (whole numbers, 0 to {Mage.LootFloorLine.MaxPayout:N0} and 0 to {Mage.LootFloorLine.MaxPerBurden:N0}), with an optional '| payout, per burden' once she buffs herself, as '12500, 10 | 21000, 20'");
                        continue;
                    }

                    if (knownGrounds is not null && normal != Mage.LootFloors.DefaultKey && !knownGrounds.Contains(normal))
                    {
                        Problem(AutopilotSettingsProblemKind.UnknownGround, $"no hunting ground '{normal}'");
                        continue;
                    }

                    break;
                }

                case SalvageSection:
                {
                    if (SalvageMaterials.ByName(key) is not { } material)
                    {
                        Problem(AutopilotSettingsProblemKind.UnknownMaterial, $"no salvage material '{key}'");
                        continue;
                    }

                    normal = material.Name.ToLowerInvariant();
                    canonical = ParseSalvage(value, material.Id).Canonical;
                    if (canonical is null)
                    {
                        Problem(AutopilotSettingsProblemKind.NotAWord, $"a material is {SalvageOffWord} or a lowest workmanship (1 to {MaxSalvageWorkmanship}) and a number of full bags (1 to {MaxSalvageBags}), as '8, 5'. Steel and Green Garnet may add a WM4–7 bag target after '8, 5'");
                        continue;
                    }

                    break;
                }

                case "Items":
                {
                    normal = key;
                    canonical = WordOrNull<AutopilotItemKeep>(value);
                    if (canonical is null)
                    {
                        Problem(AutopilotSettingsProblemKind.NotAWord, $"an item is one of {Words(typeof(AutopilotItemKeep))}");
                        continue;
                    }

                    break;
                }
            }

            if (!seen.Add((section, normal!)))
            {
                Problem(AutopilotSettingsProblemKind.Duplicate, $"'{normal}' came earlier in [{section}]");
                continue;
            }

            lines[index] = line with { Good = true, Section = section, Key = normal, Canonical = canonical, Band = band, QuestLevels = questLevels, ValueStart = valueStart, ValueLength = value.Length };
        }

        return lines;
    }

    /// <summary>A window's file text, <c>fullscreen</c> or <c>WxH</c> (whatever its case, spaces allowed round the x), or null when it is neither or out of range.</summary>
    public static AutopilotWindow? ParseWindow(string? text)
    {
        text = text?.Trim() ?? string.Empty;
        if (string.Equals(text, FullScreenWord, StringComparison.OrdinalIgnoreCase))
        {
            return AutopilotWindow.Full;
        }

        var match = WindowPattern().Match(text);
        return match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var w) && int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var h)
            && w >= AutopilotWindow.MinWidth && h >= AutopilotWindow.MinHeight && w <= AutopilotWindow.MaxSide && h <= AutopilotWindow.MaxSide
            ? new AutopilotWindow(w, h)
            : null;
    }

    [GeneratedRegex(@"^([0-9]+)\s*[xX]\s*([0-9]+)$")]
    private static partial Regex WindowPattern();

    private static string? WordOrNull<T>(string text)
        where T : struct, Enum => ParseWord<T>(text) is { } value ? Word(value) : null;

    private static string Words(Type type) => string.Join(" | ", Enum.GetValues(type).Cast<Enum>().Select(v => type == typeof(AutopilotItemKeep) ? v.ToString().ToUpperInvariant() : v.ToString().ToLowerInvariant()));

    private static string CutComment(string text)
    {
        var cut = text.IndexOfAny([';', '#']);
        return cut < 0 ? text : text[..cut];
    }

    // One line of the text: its content and its line ending, and what it was read as. Header: the known section's name, "" for an unknown one, null for a line that is not a header.
    private sealed record ScannedLine(string Content, string Ending)
    {
        public string? Header { get; init; }

        public bool IsComment { get; init; }

        public bool IsEntry { get; init; }

        public bool Good { get; init; }

        public string? Section { get; init; }

        public string? Key { get; init; }

        public string? Canonical { get; init; }

        public AutopilotLadderBand? Band { get; init; }

        public AutopilotQuestLevels? QuestLevels { get; init; }

        public int ValueStart { get; init; }

        public int ValueLength { get; init; }
    }
}
