using System.Globalization;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The table of the <c>[Settings]</c> and <c>[Display]</c> keys, one row a key (docs/session.md section 220). The key lists, a value's check, its canonical text, applying and writing it all come from a key's row.
/// A new key is its property on <see cref="AutopilotSettings"/>, which holds its default, its row, and its note named in <see cref="Template"/>.
/// </summary>
public static partial class AutopilotSettingsFile
{
    /// <summary>The <c>plays_as</c> key: <c>other</c> or <c>climber</c>. The one word the character's policy follows (<see cref="Mage.CharacterPolicy.Of"/>).</summary>
    public const string PlaysAsKey = "plays_as";

    /// <summary>The <c>cheat_free</c> key: <c>on</c> or <c>off</c>, read for a climber.</summary>
    public const string CheatFreeKey = "cheat_free";

    /// <summary>The <c>banks_with_buff_bot</c> key: <c>on</c> or <c>off</c>, read for a climber.</summary>
    public const string BanksWithBuffBotKey = "banks_with_buff_bot";

    /// <summary>The <c>endurance_for_coordination</c> key: <c>on</c> or <c>off</c>, read when she is created.</summary>
    public const string EnduranceForCoordinationKey = "endurance_for_coordination";

    /// <summary>The <c>look</c> key: <c>none</c> or a look of <see cref="Scenarios.ClimberLooks.All"/>, read when she is created.</summary>
    public const string LookKey = "look";

    /// <summary>The <c>gates</c> key.</summary>
    public const string GatesKey = "gates";

    /// <summary>The <c>restock</c> key.</summary>
    public const string RestockKey = "restock";

    /// <summary>The <c>stop_at_level</c> key: <c>none</c> or a level; replaces <c>--autopilot-level</c>, which overrides it for one release.</summary>
    public const string StopAtLevelKey = "stop_at_level";

    /// <summary>The <c>stop_after_minutes</c> key: <c>none</c> or minutes; replaces <c>--autopilot-minutes</c>, which overrides it for one release.</summary>
    public const string StopAfterMinutesKey = "stop_after_minutes";

    /// <summary>The <c>loot</c> key: <c>on</c> or <c>off</c>; replaces <c>--fight-loot</c>, which overrides it for one release.</summary>
    public const string LootKey = "loot";

    /// <summary>The <c>buff_bot</c> key: <c>on</c> or <c>off</c>; replaces <c>--autopilot-buff-bot</c>, which overrides it for one release.</summary>
    public const string BuffBotKey = "buff_bot";

    /// <summary>The <c>buff_bot_word</c> key: <see cref="OwnWord"/> or a word the buff bot knows (<see cref="BuffBot.BuffBotWire.ProfileOf"/>); <c>--autopilot-buff-bot-word</c> overrides it.</summary>
    public const string BuffBotWordKey = "buff_bot_word";

    /// <summary>The <c>pull_rest_stamina_percent</c> key: <see cref="OwnWord"/> or a percent; under it a role with rest lines of its own (<see cref="Mage.CharacterRole.PullRest"/>) rests before the next pull.</summary>
    public const string PullRestStaminaKey = "pull_rest_stamina_percent";

    /// <summary>The <c>pull_rest_health_percent</c> key: as <see cref="PullRestStaminaKey"/>, for the health.</summary>
    public const string PullRestHealthKey = "pull_rest_health_percent";

    /// <summary>The <c>pull_rest_until_percent</c> key: <see cref="OwnWord"/> or the percent such a rest stops at.</summary>
    public const string PullRestUntilKey = "pull_rest_until_percent";

    /// <summary>The <c>healing_kits_to_carry</c> key: <see cref="OwnWord"/> or a count, for a role that carries kits and drinks (<see cref="Mage.CharacterRole.Remedies"/>).</summary>
    public const string HealingKitsKey = "healing_kits_to_carry";

    /// <summary>The <c>stamina_drinks_to_carry</c> key: as <see cref="HealingKitsKey"/>.</summary>
    public const string StaminaDrinksKey = "stamina_drinks_to_carry";

    /// <summary>The <c>health_drinks_to_carry</c> key: as <see cref="HealingKitsKey"/>.</summary>
    public const string HealthDrinksKey = "health_drinks_to_carry";

    /// <summary>The most a file may name of one of them.</summary>
    public const int MaxRemedies = 100;

    /// <summary>The <c>own_buffs</c> key: <c>on</c> or <c>off</c>, whether the character casts buffs of its own (<see cref="Mage.CharacterPolicy.NoOwnBuffs"/>).</summary>
    public const string OwnBuffsKey = "own_buffs";

    /// <summary>The <c>fight_group_rule</c> key: <c>on</c> or <c>off</c>, whether a role that swings asks the group rule before it goes to a creature (<see cref="Fighter.SwingFigures.AsksGroupRule"/>).</summary>
    public const string FightGroupRuleKey = "fight_group_rule";

    /// <summary>The <c>fight_rated_pulls</c> key: <c>on</c> or <c>off</c>, whether a role that swings is rated by, and held to, the pulls it survives (<see cref="Fighter.SwingFigures.KeepsToRatedPulls"/>).</summary>
    public const string FightRatedPullsKey = "fight_rated_pulls";

    /// <summary>The <c>stamina_from_health</c> key: <c>on</c> or <c>off</c>, whether a role that casts nothing in the field turns health into stamina and heals itself (<see cref="Fighter.SwingFigures.StaminaFromHealth"/>).</summary>
    public const string StaminaFromHealthKey = "stamina_from_health";

    /// <summary>The <c>found_weapons</c> key: <c>on</c> or <c>off</c>, whether a role that swings takes a better weapon off a corpse for its hands (<see cref="Fighter.SwingFigures.TakesFoundWeapons"/>).</summary>
    public const string FoundWeaponsKey = "found_weapons";

    /// <summary>The <c>specialize_trips</c> key: a count, 0 to <see cref="AutopilotSettings.MaxTriesBeforeMovingOn"/> (<see cref="AutopilotSettings.SpecializeTrips"/>).</summary>
    public const string SpecializeTripsKey = "specialize_trips";

    /// <summary>The <c>rolls_to_worth</c> key: <c>on</c> or <c>off</c>, whether a role that weighs a roll raises its skill to the roll's worth (<see cref="Mage.CharacterPolicy.RaisesRollsToWorth"/>).</summary>
    public const string RollsToWorthKey = "rolls_to_worth";

    /// <summary>The word for the role's own round, and its own figure.</summary>
    public const string OwnWord = "own";

    /// <summary>The <c>cheaper_swing_percent</c> key: 0 to 100 (<see cref="AutopilotSettings.CheaperSwingPercent"/>).</summary>
    public const string CheaperSwingKey = "cheaper_swing_percent";

    /// <summary>The <c>swing_search_metres</c> key: <see cref="MinSwingSearchMetres"/> to <see cref="MaxSwingSearchMetres"/> (<see cref="AutopilotSettings.SwingSearchMetres"/>).</summary>
    public const string SwingSearchKey = "swing_search_metres";

    /// <summary>The least <c>swing_search_metres</c>: a creature this near is swung at without a walk (<see cref="Fighter.SwingReach.StickyMetres"/>).</summary>
    public const int MinSwingSearchMetres = (int)Fighter.SwingReach.StickyMetres;

    /// <summary>The most <c>swing_search_metres</c>: a landblock's side.</summary>
    public const int MaxSwingSearchMetres = 192;

    /// <summary>The <c>pick</c> key: <c>file</c>, <c>report</c> or <c>rating</c>; replaces <c>--rating-in-play</c>, which overrides it for one release.</summary>
    public const string PickKey = "pick";

    /// <summary>The <c>recall_dance</c> key: <c>off</c>, <c>report</c> or <c>on</c>.</summary>
    public const string RecallDanceKey = "recall_dance";

    /// <summary>The <c>press_waits_for_best</c> key: <c>on</c> or <c>off</c>.</summary>
    public const string PressWaitsForBestKey = "press_waits_for_best";

    /// <summary>The <c>start_only_lines</c> key: <c>none</c> or buff line names joined by commas.</summary>
    public const string StartOnlyLinesKey = "start_only_lines";

    /// <summary>The first level for the Loyalty budget.</summary>
    public const string LoyaltyFromLevelKey = "loyalty_from_level";

    /// <summary>When Melee Defense joins the credit plan.</summary>
    public const string MeleeDefenseFromLevelKey = "melee_defense_from_level";

    /// <summary>When to queue Lockpick training.</summary>
    public const string LockpickFromLevelKey = "lockpick_from_level";

    /// <summary>The <c>taper_keep_with_bot</c> key.</summary>
    public const string TaperKeepWithBotKey = "taper_keep_with_bot";

    /// <summary>The <c>taper_keep_self_buffed</c> key.</summary>
    public const string TaperKeepSelfBuffedKey = "taper_keep_self_buffed";

    /// <summary>The <c>potions_max_level</c> key.</summary>
    public const string PotionsMaxLevelKey = "potions_max_level";

    /// <summary>The <c>potions_to_carry</c> key.</summary>
    public const string PotionsToCarryKey = "potions_to_carry";

    /// <summary>The <c>taper_trip_under</c> key.</summary>
    public const string TaperTripUnderKey = "taper_trip_under";

    /// <summary>The <c>scarab_keep</c> key.</summary>
    public const string ScarabKeepKey = "scarab_keep";

    /// <summary>The <c>platinum_scarab_keep</c> key.</summary>
    public const string PlatinumScarabKeepKey = "platinum_scarab_keep";

    /// <summary>The <c>scarab_town_stop_under</c> key.</summary>
    public const string ScarabTownStopUnderKey = "scarab_town_stop_under";

    /// <summary>The <c>scarab_trip_under</c> key.</summary>
    public const string ScarabTripUnderKey = "scarab_trip_under";

    /// <summary>The <c>scarab_early_visit_percent</c> key.</summary>
    public const string ScarabEarlyVisitPercentKey = "scarab_early_visit_percent";

    /// <summary>The <c>diamond_scarab_keep</c> key.</summary>
    public const string DiamondScarabKeepKey = "diamond_scarab_keep";

    /// <summary>The <c>leave_without_mana</c> key: <c>off</c>, <c>report</c> or <c>on</c>.</summary>
    public const string LeaveWithoutManaKey = "leave_without_mana";


    /// <summary>The <c>villa_from_level</c> key: a level, 1 to <see cref="MaxStopLevel"/>.</summary>
    public const string VillaFromLevelKey = "villa_from_level";

    /// <summary>The <c>villa_stone_hours</c> key: a whole number of hours, 1 to <see cref="MaxVillaStoneHours"/>.</summary>
    public const string VillaStoneHoursKey = "villa_stone_hours";

    /// <summary>The most <c>villa_stone_hours</c> takes: a bound against a mistyped figure, not a game fact.</summary>
    public const int MaxVillaStoneHours = 168;

    /// <summary>The <c>villa_house</c> key: <see cref="AnyWord"/>, or the number of a villa of <see cref="Housing.VillaFacts.Houses"/>.</summary>
    public const string VillaHouseKey = "villa_house";

    /// <summary>The <c>villa_house</c> word for no villa in particular.</summary>
    public const string AnyWord = "any";

    /// <summary>The <c>pack_slots_kept_free</c> key: a whole number, 0 to <see cref="MaxPackSlotsKeptFree"/>.</summary>
    public const string PackSlotsKeptFreeKey = "pack_slots_kept_free";

    /// <summary>The most <c>pack_slots_kept_free</c> takes.</summary>
    public const int MaxPackSlotsKeptFree = 10;

    /// <summary>The <c>survival_hold_seconds</c> key: a whole number, 1 to <see cref="MaxSurvivalHoldSeconds"/>.</summary>
    public const string SurvivalHoldSecondsKey = "survival_hold_seconds";

    /// <summary>The most <c>survival_hold_seconds</c> takes.</summary>
    public const int MaxSurvivalHoldSeconds = 60;

    /// <summary>The <c>survival_aside_seconds</c> key: a whole number, 5 to <see cref="MaxSurvivalAsideSeconds"/>.</summary>
    public const string SurvivalAsideSecondsKey = "survival_aside_seconds";

    /// <summary>The most <c>survival_aside_seconds</c> takes.</summary>
    public const int MaxSurvivalAsideSeconds = 600;

    /// <summary>The most a buff timing key takes, in seconds: a bound against a mistyped count, not a game fact.</summary>
    public const int MaxBuffSeconds = 3600;

    /// <summary>The most <c>buff_transfer_tries</c> takes: a bound against a mistyped count, not a game fact.</summary>
    public const int MaxBuffTransferTries = 50;

    /// <summary>The <c>indoor_target_band</c> key: <c>off</c>, <c>report</c> or <c>on</c>.</summary>
    public const string IndoorTargetBandKey = "indoor_target_band";

    /// <summary>The <c>plan_cast_chance</c> key: a whole number of percent, 1 to 100.</summary>
    public const string PlanCastChanceKey = "plan_cast_chance";

    /// <summary>The <c>wall_hits</c> key: a count, 1 to <see cref="AutopilotSettings.MaxWallHits"/>.</summary>
    public const string WallHitsKey = "wall_hits";

    /// <summary>The <c>finish</c> key: <c>none</c>, <c>all</c> or a list of wand (a swordsman's: sword), villa, turn-ins (<see cref="FinishRule.Parse"/>).</summary>
    public const string FinishKey = "finish";

    /// <summary>The <c>fight_back_cap</c> key: <c>none</c> or a count, 1 to <see cref="AutopilotSettings.MaxFightBackCap"/>.</summary>
    public const string FightBackCapKey = "fight_back_cap";

    /// <summary>The <c>trip_wait_seconds</c> key: <c>none</c> or seconds, <see cref="AutopilotSettings.MinTripWaitSeconds"/> to <see cref="AutopilotSettings.MaxTripWaitSeconds"/>.</summary>
    public const string TripWaitSecondsKey = "trip_wait_seconds";

    /// <summary>The <c>timer_to_level</c> key: <c>none</c> or a level, <see cref="MinTimerLevel"/> to <see cref="MaxStopLevel"/>.</summary>
    public const string TimerToLevelKey = "timer_to_level";

    /// <summary>The lowest <c>timer_to_level</c>: a character is created at level 1.</summary>
    public const int MinTimerLevel = 2;

    /// <summary>The <c>koji_portals</c> key: <c>on</c> or <c>off</c>; <c>--koji-portals</c> overrides it for one run.</summary>
    public const string KojiPortalsKey = "koji_portals";

    /// <summary>The <c>walk_group</c> key: <c>off</c>, <c>report</c> or <c>on</c>; <c>--walk-group</c> overrides it for one run.</summary>
    public const string WalkGroupKey = "walk_group";

    /// <summary>The <c>daily_quests</c> key: <c>off</c>, <c>report</c> or <c>on</c>; <c>--daily-quests</c> overrides it for one run.</summary>
    public const string DailyQuestsKey = "daily_quests";

    /// <summary>The <c>gear_keep</c> key: <c>off</c>, <c>report</c> or <c>on</c>; <c>--gear-keep</c> overrides it for one run.</summary>
    public const string GearKeepKey = "gear_keep";

    /// <summary>The <c>outfit_armour</c> key: <c>off</c>, <c>report</c> or <c>on</c>; <c>--outfit-armour</c> overrides it for one run.</summary>
    public const string OutfitArmourKey = "outfit_armour";

    /// <summary>The <c>outfit_outdoor</c> key: <c>off</c>, <c>report</c> or <c>on</c>; <c>--outfit-outdoor</c> overrides it for one run.</summary>
    public const string OutfitOutdoorKey = "outfit_outdoor";

    /// <summary>The <c>gate_first</c> key: <c>on</c> or <c>off</c>; <c>--autopilot-gate-first</c> overrides it for one run.</summary>
    public const string GateFirstKey = "gate_first";

    /// <summary>The <c>quest_exit_recall</c> key: <c>on</c> or <c>off</c>; <c>--quest-exit-recall</c> overrides it for one run.</summary>
    public const string QuestExitRecallKey = "quest_exit_recall";

    /// <summary>The <c>mana_charges_at_once</c> key: <c>on</c> or <c>off</c>; <c>--mana-charges-at-once</c> overrides it for one run.</summary>
    public const string ManaChargesAtOnceKey = "mana_charges_at_once";

    /// <summary>The <c>salvage</c> key: <c>off</c>, <c>report</c> or <c>on</c>.</summary>
    public const string SalvageKey = "salvage";

    /// <summary>The <c>salvage_from_level</c> key.</summary>
    public const string SalvageFromLevelKey = "salvage_from_level";

    /// <summary>The <c>every_spell</c> key: <c>on</c> or <c>off</c>; <c>--autopilot-every-spell</c> overrides it for one run.</summary>
    public const string EverySpellKey = "every_spell";

    /// <summary>Bring the supply visit forward when a newly opened hunt clears the switching margin.</summary>
    public const string EarlySupplyVisitKey = "early_supply_visit";

    /// <summary>Allow a timed one-way descent for a due trophy before an early supply visit.</summary>
    public const string TrophyDescentKey = "trophy_descent";

    /// <summary>Learn planned upgrades at a counter already on the trip when cash and pack space allow.</summary>
    public const string VisitScrollsKey = "visit_scrolls";

    /// <summary>The <c>gate_scrolls_first</c> key: <c>on</c> or <c>off</c>; <c>--autopilot-gate-scrolls-first</c> overrides it for one run.</summary>
    public const string GateScrollsFirstKey = "gate_scrolls_first";

    /// <summary>The <c>hour_load</c> key: <c>on</c> or <c>off</c>; <c>--autopilot-hour-load</c> overrides it for one run.</summary>
    public const string HourLoadKey = "hour_load";

    /// <summary>The <c>hour_trip</c> key: <c>on</c> or <c>off</c>; <c>--autopilot-hour-trip</c> overrides it for one run.</summary>
    public const string HourTripKey = "hour_trip";

    /// <summary>The <c>light_town_stock</c> key: <c>on</c> or <c>off</c>; <c>--autopilot-light-town-stock</c> overrides it for one run.</summary>
    public const string LightTownStockKey = "light_town_stock";

    /// <summary>The <c>self_buff_cutover</c> key: <c>off</c>, <c>report</c> or <c>on</c>; <c>--autopilot-self-buff-cutover</c> overrides it for one run.</summary>
    public const string SelfBuffCutoverKey = "self_buff_cutover";

    /// <summary>The <c>town_sale</c> key: <c>off</c>, <c>report</c> or <c>on</c>; <c>--autopilot-town-sale</c> overrides it for one run.</summary>
    public const string TownSaleKey = "town_sale";

    /// <summary>The <c>villa</c> key: <c>on</c> or <c>off</c>; <c>--autopilot-villa</c> overrides it for one run.</summary>
    public const string VillaKey = "villa";

    /// <summary>The <c>rebuff_margin_seconds</c> key: a whole number of seconds, 0 to <see cref="MaxBuffSeconds"/>; <c>--buff-rebuff-margin-s</c> overrides it for one run.</summary>
    public const string RebuffMarginSecondsKey = "rebuff_margin_seconds";

    /// <summary>The <c>buff_hard_margin_seconds</c> key: a whole number of seconds, 0 to <see cref="MaxBuffSeconds"/>; <c>--buff-hard-margin-s</c> overrides it for one run.</summary>
    public const string BuffHardMarginSecondsKey = "buff_hard_margin_seconds";

    /// <summary>The <c>buff_lookahead_margin_seconds</c> key: a whole number of seconds, 0 to <see cref="MaxBuffSeconds"/>; <c>--buff-lookahead-margin-s</c> overrides it for one run.</summary>
    public const string BuffLookaheadMarginSecondsKey = "buff_lookahead_margin_seconds";

    /// <summary>The <c>buff_mana_wait_seconds</c> key: a whole number of seconds, 1 to <see cref="MaxBuffSeconds"/>; <c>--buff-mana-wait-s</c> overrides it for one run.</summary>
    public const string BuffManaWaitSecondsKey = "buff_mana_wait_seconds";

    /// <summary>The <c>buff_transfer_tries</c> key: a count, 1 to <see cref="MaxBuffTransferTries"/>; <c>--buff-transfer-tries</c> overrides it for one run.</summary>
    public const string BuffTransferTriesKey = "buff_transfer_tries";

    /// <summary>The <c>defend_forget_seconds</c> key: a whole number of seconds, 0 to <see cref="Scenarios.FightOptions.MaxDefendForgetSeconds"/>; <c>--fight-defend-forget-s</c> overrides it for one run.</summary>
    public const string DefendForgetSecondsKey = "defend_forget_seconds";

    /// <summary>The <c>defend_hold_seconds</c> key: a whole number of seconds, 0 to <see cref="Scenarios.FightOptions.MaxDefendForgetSeconds"/>; <c>--fight-defend-hold-s</c> overrides it for one run.</summary>
    public const string DefendHoldSecondsKey = "defend_hold_seconds";

    /// <summary>The <c>loot_walk_seconds</c> key: a whole number of seconds, 1 to <see cref="Scenarios.FightOptions.MaxLootBound"/>; <c>--fight-loot-walk-s</c> overrides it for one run.</summary>
    public const string LootWalkSecondsKey = "loot_walk_seconds";

    /// <summary>The <c>loot_aggro_metres</c> key: a whole number of metres, 0 to <see cref="Scenarios.FightOptions.MaxLootBound"/>; <c>--fight-loot-aggro-m</c> overrides it for one run.</summary>
    public const string LootAggroMetresKey = "loot_aggro_metres";

    /// <summary>The <c>drain_until_percent</c> key: a whole number of percent, 0 to 100; <c>--fight-drain-until</c> overrides it for one run.</summary>
    public const string DrainUntilPercentKey = "drain_until_percent";

    /// <summary>The <c>heal_below_percent</c> key: a whole number of percent, 1 to 100; <c>--heal-below</c> overrides it for one run.</summary>
    public const string HealBelowPercentKey = "heal_below_percent";

    /// <summary>The <c>heal_until_percent</c> key: a whole number of percent, 1 to 100, raised to <c>heal_below_percent</c> when under it; <c>--heal-until</c> overrides it for one run.</summary>
    public const string HealUntilPercentKey = "heal_until_percent";

    /// <summary>The <c>heal_kit_chance_percent</c> key: a whole number of percent, 0 to 100, handed to <c>--heal-chance</c> as a share of 1, which overrides it for one run.</summary>
    public const string HealKitChancePercentKey = "heal_kit_chance_percent";

    /// <summary>The <c>watchdog_recoveries</c> key: a count, 0 to <see cref="AutopilotOptions.MaxWatchdogRecoveries"/>; <c>--autopilot-watchdog-recoveries</c> overrides it for one run.</summary>
    public const string WatchdogRecoveriesKey = "watchdog_recoveries";

    /// <summary>The <c>fight_hold_spot</c> key: <c>off</c>, <c>report</c> or <c>on</c>; <c>--fight-hold-spot</c> overrides it for one run.</summary>
    public const string FightHoldSpotKey = "fight_hold_spot";

    /// <summary>The <c>fight_walk_worth</c> key: <c>off</c>, <c>report</c> or <c>on</c>; <c>--fight-walk-worth</c> overrides it for one run.</summary>
    public const string FightWalkWorthKey = "fight_walk_worth";

    /// <summary>The <c>fight_life_through</c> key: <c>on</c> or <c>off</c>; <c>--fight-life-through</c> overrides it for one run.</summary>
    public const string FightLifeThroughKey = "fight_life_through";

    /// <summary>The <c>fight_survival_mana</c> key: <c>on</c> or <c>off</c>; <c>--fight-survival-mana</c> overrides it for one run.</summary>
    public const string FightSurvivalManaKey = "fight_survival_mana";

    /// <summary>The <c>fight_ignore_line</c> key: <c>on</c> or <c>off</c>; <c>--fight-ignore-line</c> overrides it for one run.</summary>
    public const string FightIgnoreLineKey = "fight_ignore_line";

    /// <summary>The <c>death_rebuff</c> key: <c>on</c> or <c>off</c>; <c>--death-rebuff</c> overrides it for one run.</summary>
    public const string DeathRebuffKey = "death_rebuff";

    /// <summary>The <c>death_recover_corpse</c> key: <c>on</c> or <c>off</c>; <c>--death-recover-corpse</c> overrides it for one run.</summary>
    public const string DeathRecoverCorpseKey = "death_recover_corpse";

    /// <summary>The <c>gear_spares</c> key: <c>off</c>, <c>report</c> or <c>on</c>; <c>--gear-spares</c> overrides it for one run.</summary>
    public const string GearSparesKey = "gear_spares";

    /// <summary>The <c>outfit_score</c> key: <c>off</c>, <c>report</c> or <c>on</c>; <c>--outfit-score</c> overrides it for one run.</summary>
    public const string OutfitScoreKey = "outfit_score";

    /// <summary>The <c>outfit_search</c> key: <c>off</c>, <c>report</c> or <c>on</c>; <c>--outfit-search</c> overrides it for one run.</summary>
    public const string OutfitSearchKey = "outfit_search";

    /// <summary>The <c>outfit_field</c> key: <c>off</c>, <c>report</c> or <c>on</c>; <c>--outfit-field</c> overrides it for one run.</summary>
    public const string OutfitFieldKey = "outfit_field";

    /// <summary>The <c>hub_gem</c> key: <c>on</c> or <c>off</c>; <c>--hub-gem</c> overrides it for one run.</summary>
    public const string HubGemKey = "hub_gem";

    /// <summary>The <c>travel_aggro</c> key: <c>off</c>, <c>report</c> or <c>pull</c>; <c>--travel-aggro</c> overrides it for one run.</summary>
    public const string TravelAggroKey = "travel_aggro";

    /// <summary>The <c>walk_portal_run</c> key: <c>off</c>, <c>report</c> or <c>on</c>; <c>--walk-portal-run</c> overrides it for one run.</summary>
    public const string WalkPortalRunKey = "walk_portal_run";

    /// <summary>The <c>hop_use_reach</c> key: <c>off</c>, <c>report</c> or <c>on</c>; <c>--hop-use-reach</c> overrides it for one run.</summary>
    public const string HopUseReachKey = "hop_use_reach";

    /// <summary>The <c>walk_losing_group</c> key: <c>cost</c> or <c>wall</c>; <c>--walk-losing-group</c> overrides it for one run.</summary>
    public const string WalkLosingGroupKey = "walk_losing_group";

    /// <summary>The <c>lever_doors</c> key: <c>on</c> or <c>off</c>; <c>--lever-doors</c> overrides it for one run.</summary>
    public const string LeverDoorsKey = "lever_doors";

    /// <summary>The <c>building_legs</c> key: <c>on</c> or <c>off</c>; <c>--building-legs</c> overrides it for one run.</summary>
    public const string BuildingLegsKey = "building_legs";

    /// <summary>The <c>walk_awareness</c> key: <c>pinned</c> or <c>own</c>; <c>--walk-awareness</c> overrides it for one run.</summary>
    public const string WalkAwarenessKey = "walk_awareness";

    /// <summary>The <c>player_rules</c> key: <c>on</c> or <c>off</c>; <c>--autopilot-player-rules</c> overrides it for one run.</summary>
    public const string PlayerRulesKey = "player_rules";

    /// <summary>The <c>leave_by_recall</c> key: <c>on</c> or <c>off</c>; <c>--leave-by-recall</c> overrides it for one run.</summary>
    public const string LeaveByRecallKey = "leave_by_recall";

    /// <summary>The <c>exit_portal_cells</c> key: <c>closed</c> or <c>clearance</c>; <c>--exit-portal-cells</c> overrides it for one run.</summary>
    public const string ExitPortalCellsKey = "exit_portal_cells";

    /// <summary>The <c>plate_crossing</c> key: <c>off</c> or <c>priced</c>; <c>--plate-crossing</c> overrides it for one run.</summary>
    public const string PlateCrossingKey = "plate_crossing";

    /// <summary>The <c>vitals_infight_potion</c> key: <c>on</c> or <c>off</c>; <c>--vitals-infight-potion</c> overrides it for one run.</summary>
    public const string VitalsInFightPotionKey = "vitals_infight_potion";

    /// <summary>The <c>tries_before_moving_on</c> key: a count, 1 to <see cref="AutopilotSettings.MaxTriesBeforeMovingOn"/>.</summary>
    public const string TriesBeforeMovingOnKey = "tries_before_moving_on";

    /// <summary>The <c>pc_window</c> key.</summary>
    public const string PcWindowKey = "pc_window";

    /// <summary>The <c>mac_window</c> key.</summary>
    public const string MacWindowKey = "mac_window";

    /// <summary>The <c>pc_ui_scale</c> key.</summary>
    public const string PcUiScaleKey = "pc_ui_scale";

    /// <summary>The <c>mac_ui_scale</c> key.</summary>
    public const string MacUiScaleKey = "mac_ui_scale";

    /// <summary>The <c>graphics</c> key.</summary>
    public const string GraphicsKey = "graphics";

    /// <summary>The most Prismatic Tapers a taper key takes: a bound against a mistyped count, not a game fact.</summary>
    public const int MaxTaperCount = 100000;

    /// <summary>The UI scale's top, <c>--ui-scale</c>'s (<c>OptionCatalog.RetailUi.cs</c>).</summary>
    public const int MaxUiScale = 16;

    /// <summary>The highest <c>stop_at_level</c>, ACE's level cap (<see cref="AutopilotOptions.MaxLevel"/>).</summary>
    public const int MaxStopLevel = AutopilotOptions.MaxLevel;

    /// <summary>The highest <c>stop_after_minutes</c>, <c>--autopilot-minutes</c>' (<see cref="AutopilotOptions.MaxMinutes"/>).</summary>
    public const int MaxStopMinutes = (int)AutopilotOptions.MaxMinutes;

    // The keys' notes in Template. Keys that share a line share its note.
    private const string PlaysAsHelp = "; plays_as: other | climber | fighter. climber = she is built and played by the war mage's ladder, the level up job's character: its experience spend, spells, buffs, foci, supplies and mana are hers; fighter = the same for a swordsman with a shield, by the fighter's ladder; the level up job plays only a file that says climber or fighter; other = any other character.\r\n";
    private const string CheatFreeHelp = "; cheat_free: on | off. For a climber. on = the server mod never grants her an item, experience or a place, a failed way home is a loud stop, and she restocks by the town trip; off = for the test character whose build scenario grants her what she needs.\r\n";
    private const string BanksWithBuffBotHelp = "; banks_with_buff_bot: on | off. For a climber. on = she gives the buff bot pieces to hold and asks them back; off = she never does (his reset drops only the climbers' pieces).\r\n";
    private const string EnduranceForCoordinationHelp = "; endurance_for_coordination: on | off. Read when she is created. on = Endurance 100 and Coordination 10, the traditional mage's two swapped; off = the traditional mage's.\r\n";
    private const string LookHelp = "; look: none | auburn-pigtails. Read when she is created: her gender and face on the appearance page. none = the creation intent's gender and the face character creation rolls.\r\n";
    private const string GatesHelp = "; gates: check | ignore. Only the entry gates (level bands, buffs, quests, the rating's survive verdict); the retreats in a fight always stay.\r\n";
    private const string RestockHelp = "; restock: trip | grant | stop. grant only for a character whose rules allow cheats.\r\n";
    private const string StopHelp = "; stop_at_level: none | a level: the run stops when she reaches it. stop_after_minutes: none | minutes: the run's own time limit.\r\n";
    private const string LootAndBuffBotHelp = "; loot: on | off: whether she loots her kills. buff_bot: on | off: whether she stops at the buff bot at home.\r\n";
    private const string BuffBotWordHelp = "; buff_bot_word: own | tusker | all | wasp | sword: the round she asks the buff bot for, by any word he knows. own, or no such line = her role's round (all with plays_as = climber, sword with plays_as = fighter). Read when the game starts.\r\n";
    private const string SwingHelp = "; cheaper_swing_percent, swing_search_metres: how a character that fights with a weapon fights (plays_as = fighter). It takes a swing that costs less stamina while the best one does less than cheaper_swing_percent more damage a second (0 to 100, 12 with no such line), and it walks to a creature up to swing_search_metres off (4 to 192, 60 with no such line). Read when the game starts.\r\n";
    private const string PullRestHelp = "; pull_rest_stamina_percent, pull_rest_health_percent, pull_rest_until_percent: own | 1 to 100. A character that fights with a weapon rests before the next fight with its stamina under the first or its health under the second, and stops at the third, which is raised to the higher of the two when under it. own, or no such line = 30, 50 and 75 with plays_as = fighter; with plays_as = climber they do nothing, as her rests follow her ground and her mana. Read when the game starts.\r\n";
    private const string RemedyHelp = "; healing_kits_to_carry, stamina_drinks_to_carry, health_drinks_to_carry: own | 0 to 100. How many a character that fights with a weapon buys and carries (plays_as = fighter); with plays_as = climber they do nothing. own, or no such line = as many as it uses between two trips, the kits and the drinks its home town's healer sells that heal it best; 0 = none. Only the kits call a trip, or the health drinks with no kits to carry. Read when the game starts.\r\n";
    private const string OwnBuffsHelp = "; own_buffs: on | off. on, or no such line = the character casts its own buffs: the lines the buff bot's round does not hold, and every line without him (a swordsman puts sword and shield away for it and takes them back); off = it casts none, and the bot's round is all it has. Read when the game starts.\r\n";

    private const string FightRatedPullsHelp = "; fight_rated_pulls: on | off. For a character that fights with a weapon. on, or no such line = a ground's worth to it is what it can kill of the creatures that it outlasts together with every one their call wakes, and there it goes to no larger group than the largest it outlasts; off = every creature counts, whatever comes with it, and no group is too large but by fight_group_rule. What attacks it is fought back either way. Read when the game starts.\r\n";
    private const string FightGroupRuleHelp = "; fight_group_rule: on | off. For a character that fights with a weapon. on, or no such line = it goes to a creature only when it would outlast that one and those its call wakes, with the health and the stamina it has then; what is too much for it now it leaves alone and rests for; off = it goes whatever its health. What attacks it is fought back either way. Read when the game starts.\r\n";

    private const string StaminaFromHealthHelp = "; stamina_from_health: on | off. For a character that fights with a weapon and knows Health to Stamina Self. on, or no such line = when its stamina is low and nothing is near, it takes the wand, turns health into stamina, takes sword and shield again and heals itself, where that is quicker than a rest, and keeps half a healing kit for its fights; in a fight it does so only where it would not live through the fight without; off = it rests and drinks. Read when the game starts.\r\n";
    private const string FoundWeaponsHelp = "; found_weapons: on | off. For a character that fights with a weapon. on, or no such line = it takes a better sword of its skill or a better shield off a corpse, whatever it sells for, and puts it in hand between two fights: the sword that fells the creatures of its ground faster, the shield that stops more of a blow there. While it holds no sword it takes the first one it may wield. It also keeps one better sword that it can wield within ten levels; off = a weapon or a shield on a corpse is loot like any other. Read when the game starts.\r\n";
    private const string SpecializeTripsHelp = "; specialize_trips: 0 to 10. When the character has the skill credits to specialize a skill of its plan, it goes to that skill's warden for the gem; this is how many of those trips may fail before the climb goes on without it and the credits go to what the plan buys next. 0 = it never goes. No such line = 2.\r\n";
    private const string RollsToWorthHelp = "; rolls_to_worth: on | off. For a character that fights with a weapon. on, or no such line = before a quest's roll that can lose what it hunted for (the Atlan sword's last step), it raises the skill until one more point costs more experience than the lost rolls it saves; off = it raises the skill to the chance the quest starts at, and to plan_cast_chance at the roll. Read when the game starts.\r\n";
    private const string PickHelp = "; Automatic hunting always rates the allowed grounds. The legacy pick setting is ignored for level-up hunts.\r\n";
    private const string PotionsHelp = "; potions_max_level: the highest level at which she carries Mana Potions (1 to 275); over it she buys, keeps and drinks none and sells those held. potions_to_carry: how many she carries up to that level; running low calls no trip, she tops up at the visits she makes anyway.\r\n";
    private const string RecallDanceHelp = "; recall_dance: off | report | on. When she must leave by Lifestone Recall with her mana under its cost and no mana drink held: on = she leaves and presses Lifestone Recall again, 3 to 4 times a second, until a cast starts; report = the press is only logged.\r\n";
    private const string PressWaitsForBestHelp = "; press_waits_for_best: on | off. on = a press waits until the cheapest level's whole give fits; off = the cheapest level whose whole give fits now goes.\r\n";
    private const string StartOnlyLinesHelp = "; start_only_lines: none | buff line names joined by commas (Coordination Self, ...): lines cast only at a buff pass's start and not kept up in a fight.\r\n";
    private const string LoyaltyHelp = "; loyalty_from_level = none or the first level to spend up to 2% of lifetime XP on Loyalty.\r\n";
    private const string MeleeDefenseHelp = "; melee_defense_from_level = none or the first level to train Melee Defense. Bank XP from the level set for downgrade-alchemy until then.\r\n";
    private const string LockpickHelp = "; lockpick_from_level = none or the first level to train Lockpick. Wait for enough credits. This spends no XP and starts no quest.\r\n";
    private const string TaperHelp = "; taper_keep_with_bot, taper_keep_self_buffed: the Prismatic Tapers she keeps while she works with the buff bot and once she buffs herself; taper_trip_under: she goes to town for tapers when she holds fewer.\r\n";
    private const string ScarabHelp = "; scarab_keep, platinum_scarab_keep: the scarabs she tops up to at any seller, over scarab_town_stop_under only from spare money; scarab_town_stop_under: the stock she needs, and she stops in another town on her way out when she holds fewer; scarab_trip_under: she goes home from the field when she holds fewer (1 = only when out); scarab_early_visit_percent: until she can cast with a Gold, Pyreal or Platinum Scarab, a visit buys at most this share of a count; diamond_scarab_keep: how many Diamond Scarabs she aims to hold (no shop sells them, so 0 for none).\r\n";
    private const string LeaveWithoutManaHelp = "; leave_without_mana: off | report | on. When she is attacked and no heal can be paid, whether she leaves on low health whatever her mana (the recall costs more mana than the old mana line allowed). off = she leaves only with her mana under the ladder's leave line too; report = that acts, and a line names both answers where they differ.\r\n";
    private const string VillaFromLevelHelp = "; villa_from_level: a level. While no house is owned, the villa's steps (the Crude Lockpick, the writ stones, the purchase) start at this level; a house she owns keeps its rent and storage at any level.\r\n";
    private const string VillaStoneHoursHelp = "; villa_stone_hours: 1 to 168. The hours she lets pass after a cave's stone before she fetches that cave's next one. Each cave's own timer is one hour, so 1 is the quickest the game allows. Which caves she runs is each stone's line under [Quests].\r\n";
    private const string VillaHouseHelp = "; villa_house: any | 1422 | 1423 | 1425 | 1426. The villa to buy: 1422 and 1423 stand side by side at Mire Hill, 1425 and 1426 south-west of Holtburg. A number = that villa and no other: while somebody else owns it none is bought, and it is looked at again later. any = the first free one of 1423, 1426 and 1425. No such line = any with plays_as = climber, 1422 with plays_as = fighter.\r\n";
    private const string PackSlotsKeptFreeHelp = "; pack_slots_kept_free: 0 to 10. The main-pack slots loot to sell never takes, so a scroll she can learn, a great-cantrip piece, a quest's wanted item or coin is not left for want of a slot.\r\n";
    private const string SurvivalHoldSecondsHelp = "; survival_hold_seconds: 1 to 60. How long the health floor holds a quest's fight, waiting for her last action to finish, before it gives the hold up and lets the fight go on.\r\n";
    private const string SurvivalAsideSecondsHelp = "; survival_aside_seconds: 5 to 600. How long after a wait that did nothing (her needs already met, or nothing to restore them) the survival layer starts no new wait.\r\n";
    private const string IndoorTargetBandHelp = "; indoor_target_band: off | report | on. Whether a dungeon's fights skip a creature above her level plus the rung's margin, as the outdoor grounds already do (an attacker is fought back whatever its level). off = a dungeon's fight takes every creature of the ground; report = that acts, and a line names the creatures the margin would skip.\r\n";
    private const string PlanCastChanceHelp = "; plan_cast_chance: 1 to 100, in percent. The chance a spell level must be cast at for her to pick it, for every pick of hers; 95 is the ladder's.\r\n";
    private const string WallHitsHelp = "; wall_hits: 1 to 10. How many of her bolts may hit the world on their way to one creature outdoors (she steps for a better line after each) before she leaves it for the next.\r\n";
    private const string FinishHelp = "; finish: none | all | a list of wand (with plays_as = fighter: sword), villa, turn-ins. The end goals the level stop waits for: while one is open the run does not stop at stop_at_level (the Atlan wand or the Atlan sword, the villa's purchase, a held trophy's turn-in).\r\n";
    private const string FightBackCapHelp = "; fight_back_cap: none | 1 to 20. How many times attackers may stop a walk or a stop in town, each time fought back, before it gives up; none = 8 on a walk and 3 at a stop.\r\n";
    private const string TripWaitSecondsHelp = "; trip_wait_seconds: none | 10 to 600. How long a town trip waits for a lull before she tries Lifestone Recall. A return for bot buffs uses the last minute of the first expiring buff instead. none = a hunt's trip waits for the lull as long as it takes, and a fight-back's trip leaves after 45 s.\r\n";
    private const string KojiPortalsHelp = "; koji_portals: on | off. Where her hunting ground's way in starts at one of the buff bot's portals, whether she asks him to open it instead of walking there; no portal after one more ask, and she walks.\r\n";
    private const string TimerToLevelHelp = "; timer_to_level: none | a level, 2 to 275. A clock at the top left counts the time since she was created and stops when she reaches this level; past it the clock keeps that time, with her level beside it.\r\n";
    private const string WalkGroupHelp = "; walk_group: off | report | on. A creature chasing her on a walk, not yet attacking, whose group is more than she can take: on = she does not stop to fight it, she goes another way or runs past; off = she stops for it; report = as off, and the log says where on would differ.\r\n";
    private const string DailyQuestsHelp = "; daily_quests: off | report | on. At home she checks Zahir, Massein, Rothe, Oorjit and Aidene. Each task follows its level window, ground availability and timer. Report only logs the decision.\r\n";
    private const string GearKeepHelp = "; gear_keep: off | report | on. on = one rule decides the armour, clothing and jewellery she banks, stores and sells: the pieces of her best outfits and their spares are held. off = no gear is banked or stored by it; report = as off, and the log lists what on would do.\r\n";
    private const string OutfitArmourHelp = "; outfit_armour: off | report | on. On gives extra credit for less health lost per fight. Report logs the choice without changing what she wears.\r\n";
    private const string OutfitOutdoorHelp = "; outfit_outdoor: off | report | on. On an outdoor hunting ground: on = she picks an outfit that holds up in the dungeons ahead of her too; report = the log only says what she would pick.\r\n";
    private const string GateFirstHelp = "; gate_first: on | off. on = at home she first buys the scrolls that let her into the next hunting ground, when her coin pays for them, and runs a quest errand only while she cannot enter that ground yet.\r\n";
    private const string QuestExitRecallHelp = "; quest_exit_recall: on | off. on = with a quest's items all collected in a dungeon, she goes to her lifestone with /lifestone instead of walking out, when that is faster (it halves her mana).\r\n";
    private const string ManaChargesAtOnceHelp = "; mana_charges_at_once: on | off. on = she uses a held Mana Charge as soon as her worn items can take all of it, so none rides in her pack, and buys the fewest charges that cover the need; off = a held charge waits for an item that is due, and she buys the cheapest a point.\r\n";
    private const string SalvageHelp = "; salvage: off | report | on. Whether she salvages the materials of [Salvage] below; report = what she would salvage is only logged. salvage_from_level: the level from which she salvages (1 to 275); under it she picks nothing up for salvage and salvages nothing. Her Ust is never sold or dropped.\r\n";
    private const string EverySpellHelp = "; every_spell: on | off. on = while she levels up, on the town trips she already makes she buys and reads every spell a scrivener sells that she can cast, the damage spells first, with the coin above a reserve for her supplies, the buff bot's fee and the villa; off = only the spells her plan needs.\r\n";
    private const string EarlySupplyVisitHelp = "; early_supply_visit = on | off. Bring the supply visit forward when a newly opened hunt clears the switching margin.\r\n";
    private const string TrophyDescentHelp = "; trophy_descent = on | off. Allow a timed one-way descent for a due trophy before an early supply visit.\r\n";
    private const string VisitScrollsHelp = "; visit_scrolls = on | off. Learn planned upgrades at a counter already on the trip when cash and pack space allow.\r\n";
    private const string GateScrollsFirstHelp = "; gate_scrolls_first: on | off. on = a scroll that the next hunting ground's gate wants, when her coin pays for it, sends her to town at once, and the way out from home buys it before she leaves; off = such a trip waits as any scroll does.\r\n";
    private const string HourLoadHelp = "; hour_load: on | off. on = on a comfortable ground the load her pack may reach rises from her burden at the cycle's start to a top line over the hour, and the trip home comes when the pack is full at that top; off = the load line stays the ground's.\r\n";
    private const string HourTripHelp = "; hour_trip: on | off. on = the trip home is due by the clock, when the hour's minutes are fought on a comfortable ground; off = it comes when the pack is full at the cycle's top line.\r\n";
    /// <summary>The reserve equipment rule.</summary>
    public const string TravelLightKey = "travel_light";
    private const string TravelLightHelp = "; travel_light: on | off. Store reserve armour without a Major and offer released tinkering jewellery to Wren.\r\n";
    private const string LightTownStockHelp = "; light_town_stock: on | off. on = a stop in another town on her way out is made only for a supply under its trip line, and the trip's coin goes into trade notes at a counter she already visits; off = every scarab under its keep calls the stop, and the notes are bought on a walk of their own.\r\n";
    private const string SelfBuffCutoverHelp = "; self_buff_cutover: off | report | on. on = once she casts enough of the buff bot's lines herself at level VII, she stops going home for his buffs and keeps them up herself, and her Prismatic Taper line is the owner's; report = as off, and the log says how many of his lines she casts herself; off = his buffs call her home until she casts every one of his lines.\r\n";
    private const string TownSaleHelp = "; town_sale: off | report | on. on = sell at existing home stops. Small sales to distant vendors can wait for shopping when pack space, supplies and cash allow; report = the log names what she would sell and nothing is sold; off = only a trip for supplies sells.\r\n";
    private const string VillaHelp = "; villa: on | off. on = at her town trips she works toward a villa: the writs, the lockpick, the purchase, the rent and the storage trip; off = none of it.\r\n";
    private const string RebuffMarginSecondsHelp = "; rebuff_margin_seconds: 0 to 3600. A buff line with fewer seconds left than this is due for a re-buff pass, and a pass skips a line with more left.\r\n";
    private const string BuffHardMarginSecondsHelp = "; buff_hard_margin_seconds: 0 to 3600. The hard floor: a buff line with fewer seconds left than this, or already lapsed, is recast by the fight between its casts, with a hostile in reach or not.\r\n";
    private const string BuffLookaheadMarginSecondsHelp = "; buff_lookahead_margin_seconds: 0 to 3600. At a lull after a fight a buff line with fewer seconds left than this is recast, the protections first; before a trip the lines that lapse within the trip's mean length plus this are recast too.\r\n";
    private const string BuffManaWaitSecondsHelp = "; buff_mana_wait_seconds: 1 to 3600. The longest a buff pass waits for her mana to regenerate, when neither Stamina to Mana nor Revitalize can be cast, before the pass fails.\r\n";
    private const string BuffTransferTriesHelp = "; buff_transfer_tries: 1 to 50. How many Stamina to Mana or Revitalize casts in a row may fizzle in a buff pass before the pass fails.\r\n";
    private const string DefendForgetSecondsHelp = "; defend_forget_seconds: 0 to 600. A creature that attacked her stays the fight's target until it is dead, is gone, or has not attacked for this many seconds; 0 turns that self-defence off.\r\n";
    private const string DefendHoldSecondsHelp = "; defend_hold_seconds: 0 to 600. How long the fight holds for an attacker it cannot cast at from where it stands (a cell it may not enter, or no clear line) before it drops that attacker for its own targets; 0 = no bound.\r\n";
    private const string LootWalkSecondsHelp = "; loot_walk_seconds: 1 to 200. How long a hunt waits for a corpse to open while the server walks her to it; past it the corpse is left and the fight goes on.\r\n";
    private const string LootAggroMetresHelp = "; loot_aggro_metres: 0 to 200. A living target creature of the ground within this many metres of a corpse makes her put the corpse off until the fight is clear; 0 turns that check off.\r\n";
    private const string DrainUntilPercentHelp = "; drain_until_percent: 0 to 100. The health share, in percent, at or over which the fight stops draining its target for health and casts bolts again; never under the line the drain starts at.\r\n";
    private const string HealBelowPercentHelp = "; heal_below_percent: 1 to 100. The share of her maximum health, in percent, under which her vitals keeper starts a heal.\r\n";
    private const string HealUntilPercentHelp = "; heal_until_percent: 1 to 100. The share of her maximum health, in percent, a started heal goes on to; a value under heal_below_percent is raised to it.\r\n";
    private const string HealKitChancePercentHelp = "; heal_kit_chance_percent: 0 to 100. The least chance, in percent, at which her vitals keeper uses a Handy Healing Kit on her; under it a potion is used, the kit as a last resort, or she waits.\r\n";
    private const string WatchdogRecoveriesHelp = "; watchdog_recoveries: 0 to 20. How many times a cycle the watchdog may recover her (the recall home, then the known state) when a state runs over its time bound; the next trip in the cycle stops the run.\r\n";
    private const string FightHoldSpotHelp = "; fight_hold_spot: off | report | on. On a ground whose map names a spot where the respawns come to her (the Tusker grounds): on = the fight's tour walks to that spot once and holds there, with no walk to a creature it sees or a spawn that is due; report = it walks as before and the log says each walk the hold would not make; off = the spot is not read.\r\n";
    private const string FightWalkWorthHelp = "; fight_walk_worth: off | report | on. on = the fight's tour makes a walk to a creature or a due spawn only when its kill comes sooner than the next respawn she takes where she stands, else she holds there; report = it walks as before and the log names each walk the rule would replace; off = it walks as before.\r\n";
    private const string FightLifeThroughHelp = "; fight_life_through: on | off. on = an attacker no bolt can reach is fought from where she stands with Drain Health Other or Harm Other, in place of a walk toward it; off = she walks, side-steps or leaves it, as before.\r\n";
    private const string FightSurvivalManaHelp = "; fight_survival_mana: on | off. on = the survival layer decides the fight's mana press, its stamina drain and the drain's target, and the fight carries that out; off = the fight's own loop decides.\r\n";
    private const string FightIgnoreLineHelp = "; fight_ignore_line: on | off. on = the fight casts at the nearest creature whether or not a bolt can reach it (the old pick); off = it picks the nearest creature with a clear line and walks on when none has one.\r\n";
    private const string DeathRebuffHelp = "; death_rebuff: on | off. on = after a death and the respawn the death handler runs the full buff cycle at home before the fight; off = it leaves her unbuffed for the next step.\r\n";
    private const string DeathRecoverCorpseHelp = "; death_recover_corpse: on | off. on = after a death and the respawn she goes back to her own corpse and takes what it holds; off = she makes no trip for it.\r\n";
    private const string GearSparesHelp = "; gear_spares: off | report | on. The gear keep's spare rule. on = the keep holds the best stand-in for each piece of a planned outfit when it recovers enough of it, and lets go a piece whose magic waits too far past her Arcane Lore; report = a piece only that bar or that horizon lets go stays held as the lowest spare, and the log says so; off = no stand-in is kept. A character with no store (plays_as = fighter) carries only pieces that wait for their other half, two for each place at most, with report as with on. It needs gear_keep, outfit_search and outfit_score, and reads off without them.\r\n";
    private const string OutfitScoreHelp = "; outfit_score: off | report | on. Among outfits she survives in, active cantrips matter most. Armour, resistances, workmanship, built-in buffs and hunting rate also count. On uses this score, report logs it and off uses the original rules.\r\n";
    private const string OutfitSearchHelp = "; outfit_search: off | report | on. The town visit plans whole outfits over everything she owns, jewellery in, for her ground and the next two. on = she wears what the plan names; report = the plan is logged beside the set rule's, which is acted on; off = the set rule alone. It needs outfit_score, and reads off without it.\r\n";
    private const string OutfitFieldHelp = "; outfit_field: off | report | on. A piece she loots that the outfit search could weigh marks her outfit due, and the wear pick runs at the hunt's next quiet moment. on = it runs and she wears what it picks; report = the log says what she would do and nothing is worn; off = the piece waits for the next town visit. It needs outfit_search on and outfit_score, and reads off without them.\r\n";
    private const string HubGemHelp = "; hub_gem: on | off. on = where a trip's portals reach the Facility Hub and she holds the Portal Gem with its cooldown clear, the planner uses the gem when it costs less than the portals; off = the portals' route.\r\n";
    private const string TravelAggroHelp = "; travel_aggro: off | report | pull. What a travel leg does with each creature's wake disc on its route. pull = a group she can take is pulled on purpose from a spot outside every disc, and a group she cannot is walked round where a way exists; report = the log says what the plan reads and nothing is decided by it; off = no plan is read, as before.\r\n";
    private const string WalkPortalRunHelp = "; walk_portal_run: off | report | on. A travel walk whose portal is near: on = she runs on into the portal instead of stopping to fight what chases or attacks her; report = the log says where she would run on and every stop stands; off = every stop to fight stands.\r\n";
    private const string HopUseReachHelp = "; hop_use_reach: off | report | on. A portal hop whose portal stands more than a storey over or under her after her walk up to it (a Use from there ends with no teleport): on = the hop ends by name before the Use; report = the log says so and the Use is sent; off = the Use is sent whatever the height.\r\n";
    private const string WalkLosingGroupHelp = "; walk_losing_group: cost | wall. What a walk's reroute does with a group she does not take at once: cost = its wake discs cost the walker more, never a wall, and where no other way goes the run past stands; wall = its discs are a wall to the planner, and with no way round the travel leg leaves by its retreat. It acts only with travel_aggro = pull.\r\n";
    private const string LeverDoorsHelp = "; lever_doors: on | off. on = a walk whose route crosses a shut door a player cannot Use goes to the door's lever, works it and walks through; off = such a door stops the walk by name.\r\n";
    private const string BuildingLegsHelp = "; building_legs: on | off. on = a walk to a building's room that no walk reaches is given the jumps and drops her body makes into and through that building; off = such a walk takes none.\r\n";
    private const string WalkAwarenessHelp = "; walk_awareness: pinned | own. The range the walks keep off a hostile creature: own = each kind's own awareness range from the world's data; pinned = the range pinned for its kind, else the server's default.\r\n";
    private const string PlayerRulesHelp = "; player_rules: on | off. on = every spell the automation casts is on one of her spell bars and every potion it drinks is on her shortcut bar, put there first as a player does it, and a cast or drink that is on none is refused; off = it casts and drinks without the bars.\r\n";
    private const string LeaveByRecallHelp = "; leave_by_recall: on | off. on = a ground she leaves only by Lifestone Recall (a pressure plate's wall alone stops the walk back to its arrival) may be hunted, and she leaves it by the recall and never over the plate; off = such a ground is refused by name.\r\n";
    private const string ExitPortalCellsHelp = "; exit_portal_cells: closed | clearance. A ground drawn with its exit portals' cells walkable, the walk keeping off each portal by its clearance: clearance = it may be hunted; closed = the exit portals' cells are closed and such a ground is refused by name.\r\n";
    private const string PlateCrossingHelp = "; plate_crossing: off | priced. What a walk does with a pressure plate it can neither go round nor jump. priced = each plate is priced on her, one whose worst touch is small is walked over when no other way exists, and a ground whose proof crossed priced plates may be hunted; off = every plate is a wall and such a ground is refused by name.\r\n";
    private const string VitalsInFightPotionHelp = "; vitals_infight_potion: on | off. on = her vitals keeper drinks a Potion of Healing in a fight when her health is under the line --vitals-infight-potion-below sets and the target is out of reach; off = it drinks none in a fight.\r\n";
    private const string TriesBeforeMovingOnHelp = "; tries_before_moving_on: 1 to 10. How many tries she gives a thing before she goes on: misses in a row at one creature, a spell the server keeps refusing, a creature she has no clear line to, a walk that keeps failing, the casts of a target's opening spell, the stops at the buff bot. Each place counts in its own way; only the number is shared.\r\n";
    private const string WindowHelp = "; Read when the game starts. pc_ = Windows and Linux, mac_ = macOS. window: WxH | fullscreen (the whole screen at its own resolution).\r\n";
    private const string UiScaleAndGraphicsHelp = "; ui_scale: the UI's whole-number scale, 1 to 16 (1 = retail's pixel-for-pixel UI). graphics: high | default (high = top texture detail, anisotropic filtering, VeryHigh draw distance).\r\n";

    /// <summary>The text a new file starts from: the sections and what their words mean.</summary>
    public const string Template =
        "; Lifestone autopilot settings for one character: where she hunts and what she carries, in words.\r\n" +
        "; A line the client cannot read is named in its log and left as it is; its setting keeps its default.\r\n" +
        "\r\n" +
        "[Settings]\r\n" +
        PlaysAsHelp +
        CheatFreeHelp +
        BanksWithBuffBotHelp +
        EnduranceForCoordinationHelp +
        LookHelp +
        GatesHelp +
        RestockHelp +
        StopHelp +
        LootAndBuffBotHelp +
        BuffBotWordHelp +
        SwingHelp +
        PullRestHelp +
        RemedyHelp +
        OwnBuffsHelp +
        FightGroupRuleHelp +
        FightRatedPullsHelp +
        StaminaFromHealthHelp +
        FoundWeaponsHelp +
        SpecializeTripsHelp +
        RollsToWorthHelp +
        PickHelp +
        PotionsHelp +
        RecallDanceHelp +
        PressWaitsForBestHelp +
        StartOnlyLinesHelp +
        LoyaltyHelp +
        MeleeDefenseHelp +
        LockpickHelp +
        TaperHelp +
        ScarabHelp +
        LeaveWithoutManaHelp +
        PackSlotsKeptFreeHelp +
        SurvivalHoldSecondsHelp +
        SurvivalAsideSecondsHelp +
        IndoorTargetBandHelp +
        PlanCastChanceHelp +
        WallHitsHelp +
        FinishHelp +
        FightBackCapHelp +
        TripWaitSecondsHelp +
        TimerToLevelHelp +
        KojiPortalsHelp +
        WalkGroupHelp +
        DailyQuestsHelp +
        VillaFromLevelHelp +
        VillaStoneHoursHelp +
        VillaHouseHelp +
        GearKeepHelp +
        OutfitArmourHelp +
        OutfitOutdoorHelp +
        GateFirstHelp +
        QuestExitRecallHelp +
        ManaChargesAtOnceHelp +
        SalvageHelp +
        EverySpellHelp +
        EarlySupplyVisitHelp +
        TrophyDescentHelp +
        VisitScrollsHelp +
        GateScrollsFirstHelp +
        HourLoadHelp +
        HourTripHelp +
        TravelLightHelp +
        LightTownStockHelp +
        SelfBuffCutoverHelp +
        TownSaleHelp +
        VillaHelp +
        RebuffMarginSecondsHelp +
        BuffHardMarginSecondsHelp +
        BuffLookaheadMarginSecondsHelp +
        BuffManaWaitSecondsHelp +
        BuffTransferTriesHelp +
        DefendForgetSecondsHelp +
        DefendHoldSecondsHelp +
        LootWalkSecondsHelp +
        LootAggroMetresHelp +
        DrainUntilPercentHelp +
        HealBelowPercentHelp +
        HealUntilPercentHelp +
        HealKitChancePercentHelp +
        WatchdogRecoveriesHelp +
        FightHoldSpotHelp +
        FightWalkWorthHelp +
        FightLifeThroughHelp +
        FightSurvivalManaHelp +
        FightIgnoreLineHelp +
        DeathRebuffHelp +
        DeathRecoverCorpseHelp +
        GearSparesHelp +
        OutfitScoreHelp +
        OutfitSearchHelp +
        OutfitFieldHelp +
        HubGemHelp +
        TravelAggroHelp +
        WalkPortalRunHelp +
        HopUseReachHelp +
        WalkLosingGroupHelp +
        LeverDoorsHelp +
        BuildingLegsHelp +
        WalkAwarenessHelp +
        PlayerRulesHelp +
        LeaveByRecallHelp +
        ExitPortalCellsHelp +
        PlateCrossingHelp +
        VitalsInFightPotionHelp +
        TriesBeforeMovingOnHelp +
        "; plays_as, cheat_free, banks_with_buff_bot, endurance_for_coordination, look, buff_bot, pick, finish, timer_to_level, walk_group, daily_quests, gate_first, quest_exit_recall, every_spell, trophy_descent, gate_scrolls_first, self_buff_cutover, villa, watchdog_recoveries, fight_hold_spot, fight_walk_worth, fight_life_through, fight_ignore_line, death_rebuff, death_recover_corpse, hub_gem, travel_aggro, walk_portal_run, hop_use_reach, walk_losing_group, lever_doors, building_legs, walk_awareness, player_rules, leave_by_recall, exit_portal_cells and plate_crossing are read when the game starts.\r\n" + // the rows with AtStart
        "\r\n" +
        "[Grounds]\r\n" +
        "; never | command | auto | from-to. command = only by a hunt order from the keyboard or the MCP; auto = eligible for automatic selection if its gate allows.\r\n" +
        "; from-to = auto at those levels and command outside them. The rating compares all eligible grounds at the current level.\r\n" +
        "; Quest objectives keep their own destinations. A ground not listed is command, and is written here at the next save.\r\n" +
        "\r\n" +
        "[Items]\r\n" +
        "; KEEP | DROP by exact item name; an item not listed is kept.\r\n" +
        "\r\n" +
        "[Salvage]\r\n" +
        SalvageComment + "\r\n" +
        "peridot = 1, 5\r\n" +
        "steel = 8, 10\r\n" +
        "\r\n" +
        "[Loot]\r\n" +
        LootComment + "\r\n" +
        "\r\n" +
        "[Quests]\r\n" +
        "; off | command | auto | level | from-to, by the quest's key; a kill task or a trophy turn-in is a quest here. off = never run, not even by an order; command = only by an order from the keyboard or the MCP;\r\n" +
        "; auto = she runs it by herself when its own rules (its level band, its gate, its timer) allow; level = auto from that level up; from-to = auto at those levels. Below or past them it is command.\r\n" +
        "; now = run it first, once, at the run's start, then command. once = she runs it by herself until it has been completed once, then command.\r\n" +
        "; A daily kill task and each of the villa's four stone fetches has a line here too; daily_quests stays the master switch of the dailies.\r\n" +
        "; The first levels' quests (the Training Academy, the Pathwarden chest) are the ladder's and are not listed. A quest not listed keeps the game's own word, and is written here at the next save.\r\n" +
        "\r\n" +
        "[QuestCash]\r\n" +
        "; quest-key = gate | pyreals. A quest with a hunt before its hand-in (Worcer's Missing Heirlooms) also stays to hunt for coin: gate = until her coin and the payout of the loot she carries pay the focus and the scrolls of the next rung's gate;\r\n" +
        "; a whole number of pyreals (1 or more) also works: until her coin and that payout reach that many. A quest with no line here has no cash hold. The quest is one of the quest catalog's keys.\r\n" +
        "\r\n" +
        "[Display]\r\n" +
        WindowHelp +
        UiScaleAndGraphicsHelp;

    // The rows are in the file's order of keys.
    internal static IReadOnlyList<SettingRow> SettingRows { get; } =
    [
        new(PlaysAsKey, OneOf(s => s.PlaysAs, (s, v) => s.PlaysAs = v), PlaysAsHelp) { AtStart = true },
        new(CheatFreeKey, OnOff(s => s.CheatFree, (s, v) => s.CheatFree = v), CheatFreeHelp) { AtStart = true },
        new(BanksWithBuffBotKey, OnOff(s => s.BanksWithBuffBot, (s, v) => s.BanksWithBuffBot = v), BanksWithBuffBotHelp) { AtStart = true },
        new(EnduranceForCoordinationKey, OnOff(s => s.EnduranceForCoordination, (s, v) => s.EnduranceForCoordination = v), EnduranceForCoordinationHelp) { AtStart = true },
        new(LookKey, LookWord(s => s.Look, (s, v) => s.Look = v), LookHelp) { AtStart = true },
        new(GatesKey, OneOf(s => s.Gates, (s, v) => s.Gates = v), GatesHelp),
        new(RestockKey, OneOf(s => s.Restock, (s, v) => s.Restock = v), RestockHelp),
        new(StopAtLevelKey, CountOrNone(1, MaxStopLevel, "a level", s => s.StopAtLevel, (s, v) => s.StopAtLevel = v), StopHelp)
        {
            Run = new(1, AutopilotDisplay.LevelOption, s => (s.StopAtLevel ?? 0).ToString(CultureInfo.InvariantCulture)),
        },
        new(StopAfterMinutesKey, CountOrNone(1, MaxStopMinutes, "minutes", s => s.StopAfterMinutes, (s, v) => s.StopAfterMinutes = v), StopHelp)
        {
            Run = new(2, AutopilotDisplay.MinutesOption, s => (s.StopAfterMinutes ?? 0).ToString(CultureInfo.InvariantCulture)),
        },
        new(LootKey, OnOff(s => s.Loot, (s, v) => s.Loot = v), LootAndBuffBotHelp) { Run = new(3, AutopilotDisplay.LootOption) },
        new(BuffBotKey, OnOff(s => s.BuffBot, (s, v) => s.BuffBot = v), LootAndBuffBotHelp) { AtStart = true, Run = new(4, AutopilotDisplay.BuffBotOption) },
        new(PickKey, OneOf(s => s.Pick, (s, v) => s.Pick = v), PickHelp)
        {
            AtStart = true,
            Run = new(6, AutopilotDisplay.PickOption, s => s.Pick switch { AutopilotPick.Report => "report", AutopilotPick.Rating => "on", _ => "off" }),
        },
        new(PotionsMaxLevelKey, Count(1, MaxStopLevel, "a level", s => s.PotionsMaxLevel, (s, v) => s.PotionsMaxLevel = v), PotionsHelp),
        new(PotionsToCarryKey, Count(1, int.MaxValue, "a count", s => s.PotionsToCarry, (s, v) => s.PotionsToCarry = v), PotionsHelp),
        new(RecallDanceKey, OneOf(s => s.RecallDance, (s, v) => s.RecallDance = v), RecallDanceHelp),
        new(PressWaitsForBestKey, OnOff(s => s.PressWaitsForBest, (s, v) => s.PressWaitsForBest = v), PressWaitsForBestHelp),
        new(StartOnlyLinesKey, LineNames(s => s.StartOnlyLines), StartOnlyLinesHelp),
        new(LoyaltyFromLevelKey, CountOrNone(1, MaxStopLevel, "a level", s => s.LoyaltyFromLevel, (s, v) => s.LoyaltyFromLevel = v), LoyaltyHelp),
        new(MeleeDefenseFromLevelKey, CountOrNone(1, MaxStopLevel, "a level", s => s.MeleeDefenseFromLevel, (s, v) => s.MeleeDefenseFromLevel = v), MeleeDefenseHelp),
        new(LockpickFromLevelKey, CountOrNone(1, MaxStopLevel, "a level", s => s.LockpickFromLevel, (s, v) => s.LockpickFromLevel = v), LockpickHelp),
        new(TaperKeepWithBotKey, Tapers(s => s.TaperKeepWithBot, (s, v) => s.TaperKeepWithBot = v), TaperHelp),
        new(TaperKeepSelfBuffedKey, Tapers(s => s.TaperKeepSelfBuffed, (s, v) => s.TaperKeepSelfBuffed = v), TaperHelp),
        new(TaperTripUnderKey, Tapers(s => s.TaperTripUnder, (s, v) => s.TaperTripUnder = v), TaperHelp),
        new(ScarabKeepKey, Scarabs(s => s.ScarabKeep, (s, v) => s.ScarabKeep = v), ScarabHelp),
        new(PlatinumScarabKeepKey, Scarabs(s => s.PlatinumScarabKeep, (s, v) => s.PlatinumScarabKeep = v), ScarabHelp),
        new(ScarabTownStopUnderKey, Scarabs(s => s.ScarabTownStopUnder, (s, v) => s.ScarabTownStopUnder = v), ScarabHelp),
        new(ScarabTripUnderKey, Scarabs(s => s.ScarabTripUnder, (s, v) => s.ScarabTripUnder = v), ScarabHelp),
        new(ScarabEarlyVisitPercentKey, Count(1, 100, "a share in percent", s => s.ScarabEarlyVisitPercent, (s, v) => s.ScarabEarlyVisitPercent = v), ScarabHelp),
        new(DiamondScarabKeepKey, Count(0, MaxTaperCount, "a count of Diamond Scarabs, 0 for none", s => s.DiamondScarabKeep, (s, v) => s.DiamondScarabKeep = v), ScarabHelp),
        new(LeaveWithoutManaKey, OneOf(s => s.LeaveWithoutMana, (s, v) => s.LeaveWithoutMana = v), LeaveWithoutManaHelp),
        new(PackSlotsKeptFreeKey, Count(0, MaxPackSlotsKeptFree, "a count of slots", s => s.PackSlotsKeptFree, (s, v) => s.PackSlotsKeptFree = v), PackSlotsKeptFreeHelp),
        new(SurvivalHoldSecondsKey, Count(1, MaxSurvivalHoldSeconds, "a count of seconds", s => s.SurvivalHoldSeconds, (s, v) => s.SurvivalHoldSeconds = v), SurvivalHoldSecondsHelp),
        new(SurvivalAsideSecondsKey, Count(5, MaxSurvivalAsideSeconds, "a count of seconds", s => s.SurvivalAsideSeconds, (s, v) => s.SurvivalAsideSeconds = v), SurvivalAsideSecondsHelp),
        new(IndoorTargetBandKey, OneOf(s => s.IndoorTargetBand, (s, v) => s.IndoorTargetBand = v), IndoorTargetBandHelp),
        new(PlanCastChanceKey, Count(1, 100, "a percent", s => s.PlanCastChancePercent, (s, v) => s.PlanCastChancePercent = v), PlanCastChanceHelp),
        new(WallHitsKey, Count(1, AutopilotSettings.MaxWallHits, "a count of bolts", s => s.WallHits, (s, v) => s.WallHits = v), WallHitsHelp),
        new(FinishKey, EndGoals(s => s.Finish, (s, v) => s.Finish = v), FinishHelp) { AtStart = true, Run = new(5, AutopilotOptions.FinishOption) },
        new(FightBackCapKey, CountOrNone(1, AutopilotSettings.MaxFightBackCap, "a count of fight-backs", s => s.FightBackCap, (s, v) => s.FightBackCap = v), FightBackCapHelp),
        new(TripWaitSecondsKey, CountOrNone(AutopilotSettings.MinTripWaitSeconds, AutopilotSettings.MaxTripWaitSeconds, "a count of seconds", s => s.TripWaitSeconds, (s, v) => s.TripWaitSeconds = v), TripWaitSecondsHelp),
        new(KojiPortalsKey, OnOff(s => s.KojiPortals, (s, v) => s.KojiPortals = v), KojiPortalsHelp),
        new(TimerToLevelKey, CountOrNone(MinTimerLevel, MaxStopLevel, "a level", s => s.TimerToLevel, (s, v) => s.TimerToLevel = v), TimerToLevelHelp) { AtStart = true },
        new(WalkGroupKey, OneOf(s => s.WalkGroup, (s, v) => s.WalkGroup = v), WalkGroupHelp) { AtStart = true, Run = new(7, SessionOptions.WalkGroupOption) },
        new(DailyQuestsKey, OneOf(s => s.DailyQuests, (s, v) => s.DailyQuests = v), DailyQuestsHelp) { AtStart = true, Run = new(8, AutopilotOptions.DailyQuestsOption) },
        new(VillaFromLevelKey, Count(1, MaxStopLevel, "a level", s => s.VillaFromLevel, (s, v) => s.VillaFromLevel = v), VillaFromLevelHelp),
        new(VillaStoneHoursKey, Count(1, MaxVillaStoneHours, "hours", s => s.VillaStoneHours, (s, v) => s.VillaStoneHours = v), VillaStoneHoursHelp),
        new(GearKeepKey, OneOf(s => s.GearKeep, (s, v) => s.GearKeep = v), GearKeepHelp) { Run = new(9, AutopilotOptions.GearKeepOption) },
        new(OutfitArmourKey, OneOf(s => s.OutfitArmour, (s, v) => s.OutfitArmour = v), OutfitArmourHelp) { Run = new(10, AutopilotOptions.OutfitArmourOption) },
        new(OutfitOutdoorKey, OneOf(s => s.OutfitOutdoor, (s, v) => s.OutfitOutdoor = v), OutfitOutdoorHelp) { Run = new(11, AutopilotOptions.OutfitOutdoorOption) },
        new(GateFirstKey, OnOff(s => s.GateFirst, (s, v) => s.GateFirst = v), GateFirstHelp) { AtStart = true, Run = new(12, GateFirstRule.Option) },
        new(QuestExitRecallKey, OnOff(s => s.QuestExitRecall, (s, v) => s.QuestExitRecall = v), QuestExitRecallHelp) { AtStart = true, Run = new(13, Scenarios.Journey.QuestExitRecallRule.Option) },
        new(ManaChargesAtOnceKey, OnOff(s => s.ManaChargesAtOnce, (s, v) => s.ManaChargesAtOnce = v), ManaChargesAtOnceHelp) { Run = new(14, AutopilotOptions.ManaChargesAtOnceOption) },
        new(SalvageKey, OneOf(s => s.Salvage, (s, v) => s.Salvage = v), SalvageHelp),
        new(SalvageFromLevelKey, Count(1, MaxStopLevel, "a level", s => s.SalvageFromLevel, (s, v) => s.SalvageFromLevel = v), SalvageHelp),
        new(EverySpellKey, OnOff(s => s.EverySpell, (s, v) => s.EverySpell = v), EverySpellHelp) { AtStart = true, Run = new(15, AutopilotOptions.EverySpellOption) },
        new(EarlySupplyVisitKey, OnOff(s => s.EarlySupplyVisit, (s, v) => s.EarlySupplyVisit = v), EarlySupplyVisitHelp) { Run = new(62, AutopilotOptions.EarlySupplyVisitOption) },
        new(TrophyDescentKey, OnOff(s => s.TrophyDescent, (s, v) => s.TrophyDescent = v), TrophyDescentHelp) { AtStart = true, Run = new(63, AutopilotOptions.TrophyDescentOption) },
        new(VisitScrollsKey, OnOff(s => s.VisitScrolls, (s, v) => s.VisitScrolls = v), VisitScrollsHelp) { Run = new(64, AutopilotOptions.VisitScrollsOption) },
        new(GateScrollsFirstKey, OnOff(s => s.GateScrollsFirst, (s, v) => s.GateScrollsFirst = v), GateScrollsFirstHelp) { AtStart = true, Run = new(16, GateScrollRule.Option) },
        new(HourLoadKey, OnOff(s => s.HourLoad, (s, v) => s.HourLoad = v), HourLoadHelp) { Run = new(17, AutopilotOptions.HourLoadOption) },
        new(HourTripKey, OnOff(s => s.HourTrip, (s, v) => s.HourTrip = v), HourTripHelp) { Run = new(18, AutopilotOptions.HourTripOption) },
        new(TravelLightKey, OnOff(s => s.TravelLight, (s, v) => s.TravelLight = v), TravelLightHelp) { Run = new(65, AutopilotOptions.TravelLightOption) },
        new(LightTownStockKey, OnOff(s => s.LightTownStock, (s, v) => s.LightTownStock = v), LightTownStockHelp) { Run = new(19, AutopilotOptions.LightTownStockOption) },
        new(SelfBuffCutoverKey, OneOf(s => s.SelfBuffCutover, (s, v) => s.SelfBuffCutover = v), SelfBuffCutoverHelp) { AtStart = true, Run = new(20, AutopilotOptions.SelfBuffCutoverOption) },
        new(TownSaleKey, OneOf(s => s.TownSale, (s, v) => s.TownSale = v), TownSaleHelp) { Run = new(21, AutopilotOptions.TownSaleOption) },
        new(VillaKey, OnOff(s => s.Villa, (s, v) => s.Villa = v), VillaHelp) { AtStart = true, Run = new(22, AutopilotOptions.VillaOption) },
        new(RebuffMarginSecondsKey, Count(0, MaxBuffSeconds, "a count of seconds", s => s.RebuffMarginSeconds, (s, v) => s.RebuffMarginSeconds = v), RebuffMarginSecondsHelp) { Run = new(23, Mage.BuffOptions.RebuffMarginOption) },
        new(BuffHardMarginSecondsKey, Count(0, MaxBuffSeconds, "a count of seconds", s => s.BuffHardMarginSeconds, (s, v) => s.BuffHardMarginSeconds = v), BuffHardMarginSecondsHelp) { Run = new(24, Mage.BuffOptions.HardMarginOption) },
        new(BuffLookaheadMarginSecondsKey, Count(0, MaxBuffSeconds, "a count of seconds", s => s.BuffLookaheadMarginSeconds, (s, v) => s.BuffLookaheadMarginSeconds = v), BuffLookaheadMarginSecondsHelp) { Run = new(25, Mage.BuffOptions.LookaheadMarginOption) },
        new(BuffManaWaitSecondsKey, Count(1, MaxBuffSeconds, "a count of seconds", s => s.BuffManaWaitSeconds, (s, v) => s.BuffManaWaitSeconds = v), BuffManaWaitSecondsHelp) { Run = new(26, Mage.BuffOptions.ManaWaitOption) },
        new(BuffTransferTriesKey, Count(1, MaxBuffTransferTries, "a count of casts", s => s.BuffTransferTries, (s, v) => s.BuffTransferTries = v), BuffTransferTriesHelp) { Run = new(27, Mage.BuffOptions.TransferTriesOption) },
        new(DefendForgetSecondsKey, Count(0, (int)Scenarios.FightOptions.MaxDefendForgetSeconds, "a count of seconds", s => s.DefendForgetSeconds, (s, v) => s.DefendForgetSeconds = v), DefendForgetSecondsHelp) { Run = new(28, Scenarios.FightOptions.DefendForgetOption) },
        new(DefendHoldSecondsKey, Count(0, (int)Scenarios.FightOptions.MaxDefendForgetSeconds, "a count of seconds", s => s.DefendHoldSeconds, (s, v) => s.DefendHoldSeconds = v), DefendHoldSecondsHelp) { Run = new(29, Scenarios.FightOptions.DefendHoldOption) },
        new(LootWalkSecondsKey, Count(1, (int)Scenarios.FightOptions.MaxLootBound, "a count of seconds", s => s.LootWalkSeconds, (s, v) => s.LootWalkSeconds = v), LootWalkSecondsHelp) { Run = new(31, Scenarios.FightOptions.LootWalkOption) },
        new(LootAggroMetresKey, Count(0, (int)Scenarios.FightOptions.MaxLootBound, "a count of metres", s => s.LootAggroMetres, (s, v) => s.LootAggroMetres = v), LootAggroMetresHelp) { Run = new(32, Scenarios.FightOptions.LootAggroOption) },
        new(DrainUntilPercentKey, Count(0, 100, "a percent", s => s.DrainUntilPercent, (s, v) => s.DrainUntilPercent = v), DrainUntilPercentHelp) { Run = new(33, Scenarios.FightOptions.DrainUntilOption) },
        new(HealBelowPercentKey, Count(1, 100, "a percent", s => s.HealBelowPercent, (s, v) => s.HealBelowPercent = v), HealBelowPercentHelp) { Run = new(34, Fighter.RecoveryOptions.BelowOption) },
        new(HealUntilPercentKey, Count(1, 100, "a percent", s => s.HealUntilPercent, (s, v) => s.HealUntilPercent = v), HealUntilPercentHelp)
        {
            Run = new(35, Fighter.RecoveryOptions.UntilOption, s => Math.Max(s.HealUntilPercent, s.HealBelowPercent).ToString(CultureInfo.InvariantCulture)), // the option refuses an until under its below
        },
        new(HealKitChancePercentKey, Count(0, 100, "a percent", s => s.HealKitChancePercent, (s, v) => s.HealKitChancePercent = v), HealKitChancePercentHelp)
        {
            Run = new(36, Fighter.RecoveryOptions.ChanceOption, s => (s.HealKitChancePercent / 100.0).ToString("0.##", CultureInfo.InvariantCulture)), // the option takes a share of 1
        },
        new(WatchdogRecoveriesKey, Count(0, AutopilotOptions.MaxWatchdogRecoveries, "a count", s => s.WatchdogRecoveries, (s, v) => s.WatchdogRecoveries = v), WatchdogRecoveriesHelp) { AtStart = true, Run = new(37, AutopilotOptions.WatchdogRecoveriesOption) },
        new(FightHoldSpotKey, OneOf(s => s.FightHoldSpot, (s, v) => s.FightHoldSpot = v), FightHoldSpotHelp) { AtStart = true, Run = new(38, Scenarios.FightOptions.HoldSpotOption) },
        new(FightWalkWorthKey, OneOf(s => s.FightWalkWorth, (s, v) => s.FightWalkWorth = v), FightWalkWorthHelp) { AtStart = true, Run = new(39, Scenarios.FightOptions.WalkWorthOption) },
        new(FightLifeThroughKey, OnOff(s => s.FightLifeThrough, (s, v) => s.FightLifeThrough = v), FightLifeThroughHelp) { AtStart = true, Run = new(40, Scenarios.FightOptions.LifeThroughOption) },
        new(FightSurvivalManaKey, OnOff(s => s.FightSurvivalMana, (s, v) => s.FightSurvivalMana = v), FightSurvivalManaHelp) { Run = new(41, Scenarios.FightOptions.SurvivalManaOption) },
        new(FightIgnoreLineKey, OnOff(s => s.FightIgnoreLine, (s, v) => s.FightIgnoreLine = v), FightIgnoreLineHelp) { AtStart = true, Run = new(42, Scenarios.FightOptions.IgnoreLineOption) },
        new(DeathRebuffKey, OnOff(s => s.DeathRebuff, (s, v) => s.DeathRebuff = v), DeathRebuffHelp) { AtStart = true, Run = new(43, Scenarios.DeathOptions.RebuffOption) },
        new(DeathRecoverCorpseKey, OnOff(s => s.DeathRecoverCorpse, (s, v) => s.DeathRecoverCorpse = v), DeathRecoverCorpseHelp) { AtStart = true, Run = new(44, Scenarios.DeathOptions.RecoverCorpseOption) },
        new(GearSparesKey, OneOf(s => s.GearSpares, (s, v) => s.GearSpares = v), GearSparesHelp) { Run = new(45, AutopilotOptions.GearSparesOption) },
        new(OutfitScoreKey, OneOf(s => s.OutfitScore, (s, v) => s.OutfitScore = v), OutfitScoreHelp) { Run = new(46, AutopilotOptions.OutfitScoreOption) },
        new(OutfitSearchKey, OneOf(s => s.OutfitSearch, (s, v) => s.OutfitSearch = v), OutfitSearchHelp) { Run = new(47, AutopilotOptions.OutfitSearchOption) },
        new(OutfitFieldKey, OneOf(s => s.OutfitField, (s, v) => s.OutfitField = v), OutfitFieldHelp) { Run = new(48, AutopilotOptions.OutfitFieldOption) },
        new(HubGemKey, OnOff(s => s.HubGem, (s, v) => s.HubGem = v), HubGemHelp) { AtStart = true, Run = new(49, AutopilotOptions.HubGemOption) },
        new(TravelAggroKey, OneOf(s => s.TravelAggro, (s, v) => s.TravelAggro = v), TravelAggroHelp) { AtStart = true, Run = new(50, SessionOptions.TravelAggroOption) },
        new(WalkPortalRunKey, OneOf(s => s.WalkPortalRun, (s, v) => s.WalkPortalRun = v), WalkPortalRunHelp) { AtStart = true, Run = new(51, SessionOptions.WalkPortalRunOption) },
        new(HopUseReachKey, OneOf(s => s.HopUseReach, (s, v) => s.HopUseReach = v), HopUseReachHelp) { AtStart = true, Run = new(52, SessionOptions.HopUseReachOption) },
        new(WalkLosingGroupKey, OneOf(s => s.WalkLosingGroup, (s, v) => s.WalkLosingGroup = v), WalkLosingGroupHelp) { AtStart = true, Run = new(53, SessionOptions.WalkLosingGroupOption) },
        new(LeverDoorsKey, OnOff(s => s.LeverDoors, (s, v) => s.LeverDoors = v), LeverDoorsHelp) { AtStart = true, Run = new(54, SessionOptions.LeverDoorsOption) },
        new(BuildingLegsKey, OnOff(s => s.BuildingLegs, (s, v) => s.BuildingLegs = v), BuildingLegsHelp) { AtStart = true, Run = new(55, SessionOptions.BuildingLegsOption) },
        new(WalkAwarenessKey, OneOf(s => s.WalkAwareness, (s, v) => s.WalkAwareness = v), WalkAwarenessHelp) { AtStart = true, Run = new(56, SessionOptions.WalkAwarenessOption) },
        new(PlayerRulesKey, OnOff(s => s.PlayerRules, (s, v) => s.PlayerRules = v), PlayerRulesHelp) { AtStart = true, Run = new(57, SessionOptions.PlayerRulesOption) },
        new(LeaveByRecallKey, OnOff(s => s.LeaveByRecall, (s, v) => s.LeaveByRecall = v), LeaveByRecallHelp) { AtStart = true, Run = new(58, Grounds.LeaveByRecall.Option) },
        new(ExitPortalCellsKey, OneOf(s => s.ExitPortalCells, (s, v) => s.ExitPortalCells = v), ExitPortalCellsHelp) { AtStart = true, Run = new(59, Grounds.ExitPortalCells.Option) },
        new(PlateCrossingKey, OneOf(s => s.PlateCrossing, (s, v) => s.PlateCrossing = v), PlateCrossingHelp) { AtStart = true, Run = new(60, Grounds.PlateCrossingPrice.Option) },
        new(VitalsInFightPotionKey, OnOff(s => s.VitalsInFightPotion, (s, v) => s.VitalsInFightPotion = v), VitalsInFightPotionHelp) { Run = new(61, VitalsOptions.InFightPotionOption) },
        new(TriesBeforeMovingOnKey, Count(1, AutopilotSettings.MaxTriesBeforeMovingOn, "a count of tries", s => s.TriesBeforeMovingOn, (s, v) => s.TriesBeforeMovingOn = v), TriesBeforeMovingOnHelp),
    ];

    internal static IReadOnlyList<SettingRow> DisplayRows { get; } =
    [
        new(PcWindowKey, WindowSize(s => s.PcWindow, (s, v) => s.PcWindow = v), WindowHelp) { AtStart = true },
        new(MacWindowKey, WindowSize(s => s.MacWindow, (s, v) => s.MacWindow = v), WindowHelp) { AtStart = true },
        new(PcUiScaleKey, Count(1, MaxUiScale, "the UI's scale", s => s.PcUiScale, (s, v) => s.PcUiScale = v), UiScaleAndGraphicsHelp) { AtStart = true },
        new(MacUiScaleKey, Count(1, MaxUiScale, "the UI's scale", s => s.MacUiScale, (s, v) => s.MacUiScale = v), UiScaleAndGraphicsHelp) { AtStart = true },
        new(GraphicsKey, OneOf(s => s.Graphics, (s, v) => s.Graphics = v), UiScaleAndGraphicsHelp) { AtStart = true },
    ];

    // The [Settings] keys a new file has only their note of: a line is written where the value is not the settings' own default or not the role's, or where the file has one already.
    internal static IReadOnlyList<SettingRow> OptionalRows { get; } =
    [
        new(VillaHouseKey, HouseWord(s => s.VillaHouse, (s, v) => s.VillaHouse = v), VillaHouseHelp),
        new(BuffBotWordKey, BotWord(s => s.BuffBotWord, (s, v) => s.BuffBotWord = v), BuffBotWordHelp) { AtStart = true },
        new(CheaperSwingKey, Count(0, 100, "a percent", s => s.CheaperSwingPercent, (s, v) => s.CheaperSwingPercent = v), SwingHelp) { AtStart = true },
        new(SwingSearchKey, Count(MinSwingSearchMetres, MaxSwingSearchMetres, "metres", s => s.SwingSearchMetres, (s, v) => s.SwingSearchMetres = v), SwingHelp) { AtStart = true },
        new(PullRestStaminaKey, PercentOrOwn(s => s.PullRestStaminaPercent, (s, v) => s.PullRestStaminaPercent = v), PullRestHelp) { AtStart = true },
        new(PullRestHealthKey, PercentOrOwn(s => s.PullRestHealthPercent, (s, v) => s.PullRestHealthPercent = v), PullRestHelp) { AtStart = true },
        new(PullRestUntilKey, PercentOrOwn(s => s.PullRestUntilPercent, (s, v) => s.PullRestUntilPercent = v), PullRestHelp) { AtStart = true },
        new(HealingKitsKey, CountOrOwn(s => s.HealingKitsToCarry, (s, v) => s.HealingKitsToCarry = v), RemedyHelp) { AtStart = true },
        new(StaminaDrinksKey, CountOrOwn(s => s.StaminaDrinksToCarry, (s, v) => s.StaminaDrinksToCarry = v), RemedyHelp) { AtStart = true },
        new(HealthDrinksKey, CountOrOwn(s => s.HealthDrinksToCarry, (s, v) => s.HealthDrinksToCarry = v), RemedyHelp) { AtStart = true },
        new(OwnBuffsKey, OnOff(s => s.OwnBuffs, (s, v) => s.OwnBuffs = v), OwnBuffsHelp) { AtStart = true },
        new(FightGroupRuleKey, OnOff(s => s.FightGroupRule, (s, v) => s.FightGroupRule = v), FightGroupRuleHelp) { AtStart = true },
        new(FightRatedPullsKey, OnOff(s => s.FightRatedPulls, (s, v) => s.FightRatedPulls = v), FightRatedPullsHelp) { AtStart = true },
        new(StaminaFromHealthKey, OnOff(s => s.StaminaFromHealth, (s, v) => s.StaminaFromHealth = v), StaminaFromHealthHelp) { AtStart = true },
        new(FoundWeaponsKey, OnOff(s => s.FoundWeapons, (s, v) => s.FoundWeapons = v), FoundWeaponsHelp) { AtStart = true },
        new(SpecializeTripsKey, Count(0, AutopilotSettings.MaxTriesBeforeMovingOn, "a count of trips", s => s.SpecializeTrips, (s, v) => s.SpecializeTrips = v), SpecializeTripsHelp),
        new(RollsToWorthKey, OnOff(s => s.RollsToWorth, (s, v) => s.RollsToWorth = v), RollsToWorthHelp) { AtStart = true },
    ];

    private static readonly AutopilotSettings Defaults = new();

    /// <summary>The <c>[Settings]</c> keys, in the order a new file has them, then those it has only the note of.</summary>
    public static IReadOnlyList<string> SettingKeys { get; } = [.. SettingRows.Concat(OptionalRows).Select(r => r.Key)];

    /// <summary>The <c>[Display]</c> keys, in the order a new file has them.</summary>
    public static IReadOnlyList<string> DisplayKeys { get; } = [.. DisplayRows.Select(r => r.Key)];

    private static readonly Dictionary<string, SettingRow> RowByKey = SettingRows.Concat(OptionalRows).Concat(DisplayRows).ToDictionary(r => r.Key, StringComparer.Ordinal);

    private static SettingValue OnOff(Func<AutopilotSettings, bool> get, Action<AutopilotSettings, bool> set) => new(
        static (key, value) => value.ToLowerInvariant() is "on" or "off" ? (value.ToLowerInvariant(), default, string.Empty) : (null, AutopilotSettingsProblemKind.NotAWord, $"{key} is one of on | off"),
        s => get(s) ? "on" : "off",
        (s, text) => set(s, text == "on"));

    private static SettingValue OneOf<T>(Func<AutopilotSettings, T> get, Action<AutopilotSettings, T> set)
        where T : struct, Enum => new(
        static (key, value) => WordOrNull<T>(value) is { } word ? (word, default, string.Empty) : (null, AutopilotSettingsProblemKind.NotAWord, $"{key} is one of {Words(typeof(T))}"),
        s => Word(get(s)),
        (s, text) => set(s, ParseWord<T>(text)!.Value));

    // none, or the word of one of the creation looks (ClimberLooks.All).
    private static SettingValue LookWord(Func<AutopilotSettings, Scenarios.ClimberLooks.ClimberLook?> get, Action<AutopilotSettings, Scenarios.ClimberLooks.ClimberLook?> set) => new(
        static (key, value) =>
        {
            Scenarios.ClimberLooks.Named(value, out var known);
            return known ? (value.ToLowerInvariant(), default, string.Empty) : (null, AutopilotSettingsProblemKind.NotAWord, $"{key} is one of {Scenarios.ClimberLooks.NoneWord} | {string.Join(" | ", Scenarios.ClimberLooks.All.Select(l => l.Word))}");
        },
        s => Scenarios.ClimberLooks.WordOf(get(s)),
        (s, text) => set(s, Scenarios.ClimberLooks.Named(text, out _)));

    // any, or the number of a villa the housing facts hold.
    private static SettingValue HouseWord(Func<AutopilotSettings, uint?> get, Action<AutopilotSettings, uint?> set) => new(
        static (key, value) => string.Equals(value, AnyWord, StringComparison.OrdinalIgnoreCase) ? (AnyWord, default, string.Empty)
            : Housing.VillaFacts.Houses.Any(h => HouseText(h.HouseId) == value) ? (value, default, string.Empty)
            : (null, AutopilotSettingsProblemKind.NotAWord, $"{key} is one of {AnyWord} | {string.Join(" | ", Housing.VillaFacts.Houses.Select(h => h.HouseId).Order().Select(HouseText))}"),
        s => get(s) is { } id ? HouseText(id) : AnyWord,
        (s, text) => set(s, text == AnyWord ? null : uint.Parse(text, CultureInfo.InvariantCulture)));

    private static string HouseText(uint id) => id.ToString(CultureInfo.InvariantCulture);

    // own, or any word the buff bot knows; canonical is the round's key.
    private static SettingValue BotWord(Func<AutopilotSettings, BuffBot.BuffBotProfile?> get, Action<AutopilotSettings, BuffBot.BuffBotProfile?> set) => new(
        static (key, value) => string.Equals(value, OwnWord, StringComparison.OrdinalIgnoreCase) ? (OwnWord, default, string.Empty)
            : BuffBot.BuffBotWire.ProfileOf(value) is { } round ? (round.Key, default, string.Empty)
            : (null, AutopilotSettingsProblemKind.NotAWord, $"{key} is one of {OwnWord} | {string.Join(" | ", BuffBot.BuffBotWire.Profiles.SelectMany(p => p.Words))}"),
        s => get(s)?.Key ?? OwnWord,
        (s, text) => set(s, text == OwnWord ? null : BuffBot.BuffBotWire.ProfileOf(text)));

    private static SettingValue PercentOrOwn(Func<AutopilotSettings, int?> get, Action<AutopilotSettings, int?> set) => OwnOr(1, 100, "a percent", get, set);

    private static SettingValue CountOrOwn(Func<AutopilotSettings, int?> get, Action<AutopilotSettings, int?> set) => OwnOr(0, MaxRemedies, "a count", get, set);

    // own, or a whole number, low to high.
    private static SettingValue OwnOr(int low, int high, string what, Func<AutopilotSettings, int?> get, Action<AutopilotSettings, int?> set) => new(
        (key, value) => string.Equals(value, OwnWord, StringComparison.OrdinalIgnoreCase) ? (OwnWord, default, string.Empty) : ReadCount(key, value, low, high, false, OwnWord + " or " + what),
        s => get(s) is { } n ? n.ToString(CultureInfo.InvariantCulture) : OwnWord,
        (s, text) => set(s, text == OwnWord ? null : int.Parse(text, CultureInfo.InvariantCulture)));

    // A whole number, low to high; `what` names it in the problem's words.
    private static SettingValue Count(int low, int high, string what, Func<AutopilotSettings, int> get, Action<AutopilotSettings, int> set) => new(
        (key, value) => ReadCount(key, value, low, high, false, what),
        s => get(s).ToString(CultureInfo.InvariantCulture),
        (s, text) => set(s, int.Parse(text, CultureInfo.InvariantCulture)));

    private static SettingValue Tapers(Func<AutopilotSettings, int> get, Action<AutopilotSettings, int> set) => Count(1, MaxTaperCount, "a count of Prismatic Tapers", get, set);

    private static SettingValue Scarabs(Func<AutopilotSettings, int> get, Action<AutopilotSettings, int> set) => Count(1, MaxTaperCount, "a count of scarabs", get, set);

    private static SettingValue CountOrNone(int low, int high, string what, Func<AutopilotSettings, int?> get, Action<AutopilotSettings, int?> set) => new(
        (key, value) => ReadCount(key, value, low, high, true, what),
        s => get(s) is { } n ? n.ToString(CultureInfo.InvariantCulture) : NoneWord,
        (s, text) => set(s, text == NoneWord ? null : int.Parse(text, CultureInfo.InvariantCulture)));

    // none, or names without a comma, joined by commas; canonical is the names trimmed and joined by ", ".
    private static SettingValue LineNames(Func<AutopilotSettings, List<string>> list) => new(
        static (key, value) =>
        {
            if (string.Equals(value, NoneWord, StringComparison.OrdinalIgnoreCase))
            {
                return (NoneWord, default, string.Empty);
            }

            var names = value.Split(',').Select(n => n.Trim()).ToList();
            return names.Any(n => n.Length == 0) || names.Distinct(StringComparer.Ordinal).Count() != names.Count
                ? (null, AutopilotSettingsProblemKind.NotAWord, $"{key} is {NoneWord} or buff line names joined by commas, none empty and none twice")
                : (string.Join(", ", names), default, string.Empty);
        },
        s => list(s).Count == 0 ? NoneWord : string.Join(", ", list(s)),
        (s, text) =>
        {
            list(s).Clear();
            if (text != NoneWord)
            {
                list(s).AddRange(text.Split(", "));
            }
        });

    private static SettingValue EndGoals(Func<AutopilotSettings, FinishGoals> get, Action<AutopilotSettings, FinishGoals> set) => new(
        static (key, value) => FinishRule.Parse(value.ToLowerInvariant(), out var error) is { } goals
            ? (FinishRule.Text(goals), default, string.Empty)
            : (null, AutopilotSettingsProblemKind.NotAWord, $"{key}: {error}"),
        s => FinishRule.Text(get(s)),
        (s, text) => set(s, FinishRule.Parse(text, out _)!.Value));

    private static SettingValue WindowSize(Func<AutopilotSettings, AutopilotWindow> get, Action<AutopilotSettings, AutopilotWindow> set) => new(
        static (key, value) => ParseWindow(value) is { } window
            ? (window.ToString(), default, string.Empty)
            : (null, AutopilotSettingsProblemKind.NotAWord, string.Create(CultureInfo.InvariantCulture, $"{key} is {FullScreenWord} or WxH, {AutopilotWindow.MinWidth}x{AutopilotWindow.MinHeight} to {AutopilotWindow.MaxSide}x{AutopilotWindow.MaxSide}")),
        s => get(s).ToString(),
        (s, text) => set(s, ParseWindow(text)!));

    private static (string? Canonical, AutopilotSettingsProblemKind Kind, string Why) ReadCount(string key, string value, int low, int high, bool none, string what)
    {
        if (none && string.Equals(value, NoneWord, StringComparison.OrdinalIgnoreCase))
        {
            return (NoneWord, default, string.Empty);
        }

        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= low && n <= high
            ? (n.ToString(CultureInfo.InvariantCulture), default, string.Empty)
            : (null, AutopilotSettingsProblemKind.NotACount, string.Create(CultureInfo.InvariantCulture, $"{key} is {(none ? NoneWord + " or " : string.Empty)}{what}, a whole number {low} to {high}"));
    }

    // A row: the key, the kind of its value with its bounds or words, and its note in Template.
    internal sealed record SettingRow(string Key, SettingValue Value, string Help)
    {
        // True when the value is read at the game's start only, so a change in play acts at her next start.
        public bool AtStart { get; init; }

        // The run's option the start hands the value to (AutopilotDisplay.Switches), or null.
        public RunSwitch? Run { get; init; }
    }

    // Read: a file's value for the key, to its canonical text or a problem. Text: the settings' value as the file has it. Set: takes a canonical text.
    internal sealed record SettingValue(
        Func<string, string, (string? Canonical, AutopilotSettingsProblemKind Kind, string Why)> Read,
        Func<AutopilotSettings, string> Text,
        Action<AutopilotSettings, string> Set);

    // Place: its turn among the options added to the run. OptionText: the option's value where it is not the file's text.
    internal sealed record RunSwitch(int Place, string Option, Func<AutopilotSettings, string>? OptionText = null);
}
