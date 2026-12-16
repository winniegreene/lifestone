using Lifestone.Client.Session.Autopilot;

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
        return new OwnerFigures(settings.PressWaitsForBest, [.. settings.StartOnlyLines], new TaperFigures(settings.TaperKeepWithBot, settings.TaperKeepSelfBuffed, settings.TaperTripUnder), settings.PlanCastChance, settings.WallHits, settings.FightBackCap, new Dictionary<string, QuestCashWant>(settings.QuestCash), settings.TriesBeforeMovingOn) { Potions = new PotionFigures(settings.PotionsMaxLevel, settings.PotionsToCarry) };
    }
}
