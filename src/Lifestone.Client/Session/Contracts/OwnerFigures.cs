using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;

namespace Lifestone.Client.Session.Contracts;

/// <summary>The Mana Potion settings (<c>potions_max_level</c>, <c>potions_to_carry</c>), the only potion numbers there are.</summary>
/// <param name="MaxLevel">The highest level at which she carries Mana Potions.</param>
/// <param name="ToCarry">How many she carries up to it.</param>
public readonly record struct PotionFigures(int MaxLevel, int ToCarry)
{
    /// <summary>The file's defaults, for a run with no settings file.</summary>
    public static PotionFigures Defaults { get; } = new(AutopilotSettings.DefaultPotionsMaxLevel, AutopilotSettings.DefaultPotionsToCarry);
}

/// <summary>The Prismatic Taper keeps and trip line from her settings file (<c>taper_keep_with_bot</c>, <c>taper_keep_self_buffed</c>, <c>taper_trip_under</c>).</summary>
/// <param name="KeepWithBot">The keep while she works with the buff bot.</param>
/// <param name="KeepSelfBuffed">The keep once she buffs herself.</param>
/// <param name="TripUnder">The count under which she goes to town for tapers.</param>
public readonly record struct TaperFigures(int KeepWithBot, int KeepSelfBuffed, int TripUnder)
{
    /// <summary>The file's defaults, for a run with no settings file.</summary>
    public static TaperFigures Defaults { get; } = new(AutopilotSettings.DefaultTaperKeepWithBot, AutopilotSettings.DefaultTaperKeepSelfBuffed, AutopilotSettings.DefaultTaperTripUnder);
}

/// <summary>The scarab counts from her settings file (<c>scarab_keep</c>, <c>platinum_scarab_keep</c>, <c>scarab_town_stop_under</c>, <c>scarab_trip_under</c>, <c>scarab_early_visit_percent</c>, <c>diamond_scarab_keep</c>).</summary>
/// <param name="Keep">What she tops a scarab up to.</param>
/// <param name="PlatinumKeep">What she tops Platinum Scarabs up to.</param>
/// <param name="TownStopUnder">The stock she needs: under it she stops in another town on her way out.</param>
/// <param name="TripUnder">Under it she goes home from the field.</param>
/// <param name="EarlyVisitPercent">The share of a count one visit buys until she casts with Gold or above.</param>
/// <param name="DiamondKeep">How many Diamond Scarabs she aims to hold: no shop sells them, so it is no shopping count.</param>
public readonly record struct ScarabFigures(int Keep, int PlatinumKeep, int TownStopUnder, int TripUnder, int EarlyVisitPercent, int DiamondKeep = AutopilotSettings.DefaultDiamondScarabKeep)
{
    /// <summary>The file's defaults, for a run with no settings file.</summary>
    public static ScarabFigures Defaults { get; } = new(AutopilotSettings.DefaultScarabKeep, AutopilotSettings.DefaultPlatinumScarabKeep, AutopilotSettings.DefaultScarabTownStopUnder, AutopilotSettings.DefaultScarabTripUnder, AutopilotSettings.DefaultScarabEarlyVisitPercent, AutopilotSettings.DefaultDiamondScarabKeep);

    /// <summary>What she holds or tops the scarab <paramref name="wcid"/> up to: the buff bot's fee ware is the Platinum Scarab, and the Diamond Scarab has its own count.</summary>
    /// <param name="wcid">The scarab's weenie class id.</param>
    public int KeepOf(uint wcid) => wcid == BuffBotWire.FeeWcid ? PlatinumKeep : wcid == DiamondWcid ? DiamondKeep : Keep;

    /// <summary>The Diamond Scarab's weenie class id (the ring spells' component): no shop sells it, so it is earned and has its own count.</summary>
    public const uint DiamondWcid = 7299;

    /// <summary>The most of the scarab <paramref name="wcid"/> one visit buys before she casts with Gold or above, at least one.</summary>
    /// <param name="wcid">The scarab's weenie class id.</param>
    public int EarlyVisitCap(uint wcid) => (int)Math.Max(1, ((long)KeepOf(wcid) * EarlyVisitPercent + 99) / 100);
}

/// <summary>
/// The owner's figures of her settings file that engine code far from the host reads from the state (docs/autopilot-rules.md, "The settings file"): the press rule of the vitals
/// policy, the buff lines cast only at a pass's start, the taper line, the plan's cast chance, the wall hits on one target, the fight-back cap and the tries before she moves on.
/// </summary>
/// <param name="PressWaitsForBest"><c>press_waits_for_best</c>.</param>
/// <param name="StartOnlyLines"><c>start_only_lines</c>: line names; empty is none.</param>
/// <param name="Taper">The taper keeps and trip line.</param>
/// <param name="PlanCastChance"><c>plan_cast_chance</c>, as a chance.</param>
/// <param name="WallHits"><c>wall_hits</c>.</param>
/// <param name="FightBackCap"><c>fight_back_cap</c>; null is <c>none</c>.</param>
/// <param name="QuestCash">The <c>[QuestCash]</c> lines by quest key; null is none.</param>
/// <param name="TriesBeforeMovingOn"><c>tries_before_moving_on</c>: the one figure of every place that gives a thing a few tries and goes on.</param>
public sealed record OwnerFigures(bool PressWaitsForBest, IReadOnlyList<string> StartOnlyLines, TaperFigures Taper, double PlanCastChance = AutopilotSettings.DefaultPlanCastChance, int WallHits = AutopilotSettings.DefaultWallHits, int? FightBackCap = null, IReadOnlyDictionary<string, QuestCashWant>? QuestCash = null, int TriesBeforeMovingOn = AutopilotSettings.DefaultTriesBeforeMovingOn)
{
    /// <summary>The Mana Potion settings.</summary>
    public PotionFigures Potions { get; init; } = PotionFigures.Defaults;

    /// <summary>The first level with a separate Loyalty budget, if selected in the character's file.</summary>
    public int? LoyaltyFromLevel { get; init; }

    /// <summary>The explicit level window for the Alchemy errand and the first level to train Melee Defense.</summary>
    public AutopilotQuestLevels? ForgetAlchemy { get; init; }
    public int? MeleeDefenseFromLevel { get; init; }
    public int? LockpickFromLevel { get; init; }

    public bool BankForMeleeDefense(int level) =>
        MeleeDefenseFromLevel is { } from && level < from && ForgetAlchemy?.Holds(level) == true;

    /// <summary>The scarab counts.</summary>
    public ScarabFigures Scarabs { get; init; } = ScarabFigures.Defaults;

    /// <summary><c>specialize_trips</c>: how many trips to a skill's warden may fail in a run before the credit plan goes on without that skill specialized.</summary>
    public int SpecializeTrips { get; init; } = AutopilotSettings.DefaultSpecializeTrips;

    /// <summary>The file's defaults, for a run with no settings file.</summary>
    public static OwnerFigures Defaults { get; } = new(AutopilotSettings.DefaultPressWaitsForBest, [], TaperFigures.Defaults);

    /// <summary>What the quest's hold waits for in coin (<c>[QuestCash]</c>), or null: no line, no cash hold.</summary>
    /// <param name="quest">The quest's key.</param>
    public QuestCashWant? CashOf(string quest) => QuestCash is not null && QuestCash.TryGetValue(quest, out var want) ? want : null;

    /// <summary>True when <paramref name="line"/> is cast only at a pass's start, not kept up during a fight.</summary>
    /// <param name="line">The line's name.</param>
    public bool StartOnly(string line) => StartOnlyLines.Contains(line, StringComparer.Ordinal);

    /// <summary>The figures of a file's values.</summary>
    /// <param name="settings">The file's values.</param>
    public static OwnerFigures Of(AutopilotSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new OwnerFigures(settings.PressWaitsForBest, [.. settings.StartOnlyLines], new TaperFigures(settings.TaperKeepWithBot, settings.TaperKeepSelfBuffed, settings.TaperTripUnder), settings.PlanCastChance, settings.WallHits, settings.FightBackCap, new Dictionary<string, QuestCashWant>(settings.QuestCash), settings.TriesBeforeMovingOn) {
            Potions = new PotionFigures(settings.PotionsMaxLevel, settings.PotionsToCarry),
            LoyaltyFromLevel = settings.LoyaltyFromLevel,
            ForgetAlchemy = settings.QuestLevelsOf(AutopilotSettingsFile.AlchemyDowngrade),
            MeleeDefenseFromLevel = settings.MeleeDefenseFromLevel,
            LockpickFromLevel = settings.LockpickFromLevel,
            SpecializeTrips = settings.SpecializeTrips,
            Scarabs = new ScarabFigures(settings.ScarabKeep, settings.PlatinumScarabKeep, settings.ScarabTownStopUnder, settings.ScarabTripUnder, settings.ScarabEarlyVisitPercent, settings.DiamondScarabKeep),
        };
    }
}
