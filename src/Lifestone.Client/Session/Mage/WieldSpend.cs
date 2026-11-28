using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Data.CharacterCreation;

namespace Lifestone.Client.Session.Mage;

/// <summary>What the level-up spend reads of a ladder errand's wield rule (<see cref="QuestLadder.Wield"/>, <see cref="WieldSpend.Goal"/>).</summary>
/// <param name="Quest">The quest's key, for the log.</param>
/// <param name="Wcid">The item that asks the skill.</param>
/// <param name="Skill">The skill (ACE's id; War Magic, the one this rule projects).</param>
/// <param name="Base">The base skill the item asks.</param>
/// <param name="ByLevel">The level the base is reached by: the errand's <c>from_level</c>.</param>
/// <param name="FromLevel">The path's first level: the first level of the ladder rung whose band holds <paramref name="ByLevel"/>.</param>
/// <param name="StartBase">The plan's base skill at <paramref name="FromLevel"/> with no wield target (<see cref="SpellPlan.SharesWarBase"/>).</param>
public sealed record WieldSpendFacts(string Quest, uint Wcid, uint Skill, uint Base, int ByLevel, int FromLevel, uint StartBase);

/// <summary>The three stats base War Magic is made of (ACE's <c>CreatureSkill.Base</c>, Entity/CreatureSkill.cs:136-151 @95ef426d: the formula over the base attributes, InitLevel, ranks and augmentations).</summary>
/// <param name="FocusStart">Focus's creation value.</param>
/// <param name="FocusRanks">Focus's ranks.</param>
/// <param name="SelfStart">Self's creation value.</param>
/// <param name="SelfRanks">Self's ranks.</param>
/// <param name="WarFixed">War Magic's InitLevel and base bonuses.</param>
/// <param name="WarRanks">War Magic's ranks.</param>
/// <param name="WarSpecialized">Whether War Magic is specialised (its ranks' price list).</param>
public sealed record WieldSheet(uint FocusStart, int FocusRanks, uint SelfStart, int SelfRanks, uint WarFixed, int WarRanks, bool WarSpecialized)
{
    /// <summary>Base Focus.</summary>
    public uint Focus => FocusStart + (uint)FocusRanks;

    /// <summary>Base Self.</summary>
    public uint Self => SelfStart + (uint)SelfRanks;

    /// <summary>Base War Magic: <c>round((Focus + Self) / 4)</c>, half away from zero, plus the fixed part and the ranks.</summary>
    public uint Base => (uint)Math.Round((Focus + Self) / (double)MageTemplate.MagicSkillDivisor, MidpointRounding.AwayFromZero) + WarFixed + (uint)WarRanks;
}

/// <summary>One call's wield decision (<see cref="WieldSpend.Decide"/>).</summary>
/// <param name="Targets">The Focus, Self and War Magic ranks bought before the shares, or null when the shares carry the path or she is under its first level.</param>
/// <param name="Plan">The plan with the target in.</param>
/// <param name="Want">The base the path asks at her level, 0 under its first level.</param>
/// <param name="Reached">The base the plan reaches.</param>
/// <param name="Line">The decision, in words.</param>
public sealed record WieldSpendDecision(IReadOnlyList<StatTarget>? Targets, SpendingPlan Plan, uint Want, uint Reached, string Line);

/// <summary>
/// The owner's ruling of 2026-11-25 (docs/autopilot-rules.md, "The Atlan wand from 55"): the level-up spend reaches the base War Magic a ladder errand's made item asks by the errand's first level. From the first level of the rung
/// that holds that level, base War Magic follows a path, a straight line by level from the plan's own base there to the item's base at the errand's level, held at the base after it. Where the shares fall short of the path, the
/// cheapest Focus, Self and War Magic that reach it are bought after the floors, the lore and the roll and before every share (the planner's <c>beforeShares</c>). Pure. docs/session.md section 131.
/// </summary>
public static class WieldSpend
{
    /// <summary>The most plans <see cref="Decide"/> computes with the targets in: each one adds War Magic ranks for what the base still fell short by.</summary>
    public const int MaxPlans = 4;

    /// <summary>
    /// The wield goal of the catalog's ladder errands on <paramref name="ladder"/>: the first errand whose <c>ladder.wield</c> names War Magic and that <paramref name="runs"/> allows, or null. Throws for a wield rule on another skill
    /// (<c>TODO(m6-wield-skill)</c>: the path is the War Magic projection's).
    /// </summary>
    /// <param name="table">The XpTable.</param>
    /// <param name="ladder">The ladder.</param>
    /// <param name="runs">Whether her run takes the errand (the options, not done yet); null: every errand.</param>
    public static WieldSpendFacts? Goal(XpTableData table, Ladder ladder, Func<Quest, bool>? runs = null)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(ladder);
        foreach (var quest in QuestCatalog.All)
        {
            if (quest.Ladder is not { Wield: { } wield } band || (runs is not null && !runs(quest)))
            {
                continue;
            }

            if (wield.Skill != MageTemplate.WarMagic)
            {
                throw new InvalidOperationException($"TODO(m6-wield-skill): {quest.Key}'s ladder.wield names skill {wield.Skill}; the level-up spend projects War Magic only");
            }

            var from = ladder.Rungs.FirstOrDefault(r => r.Band.From <= band.FromLevel && band.FromLevel <= r.Band.To)?.Band.From ?? band.FromLevel;
            return new WieldSpendFacts(quest.Key, wield.Wcid, wield.Skill, wield.Base, band.FromLevel, from, SpellPlan.SharesWarBase(table, from));
        }

        return null;
    }

    /// <summary>The base the path asks at <paramref name="level"/>: 0 under its first level, the item's base from the errand's level, else the line between, rounded up.</summary>
    /// <param name="facts">The goal.</param>
    /// <param name="level">Her level.</param>
    public static uint PathAt(WieldSpendFacts facts, int level)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (level < facts.FromLevel)
        {
            return 0;
        }

        if (level >= facts.ByLevel || facts.StartBase >= facts.Base)
        {
            return facts.Base;
        }

        var gap = (long)(facts.Base - facts.StartBase) * (level - facts.FromLevel);
        var span = facts.ByLevel - facts.FromLevel;
        return facts.StartBase + (uint)((gap + span - 1) / span);
    }

    /// <summary>The raise line's note for a rank of the target.</summary>
    /// <param name="facts">The goal.</param>
    public static string Note(WieldSpendFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return string.Create(CultureInfo.InvariantCulture, $"{facts.Quest}'s wield to base {facts.Base} by level {facts.ByLevel}");
    }

    /// <summary>
    /// The decision at <paramref name="level"/>: no target while the plan reaches the path. Else, from the plan's Focus, Self and War Magic, the cheapest base point is bought at each step (one War Magic rank, or two ranks each of
    /// Focus and Self, those under the cap), until the base reaches the path; the three are the targets, so the shares that pay for them cannot lower Focus and Self under the plan's. Each plan after the first adds what the base
    /// still fell short by in War Magic ranks.
    /// </summary>
    /// <param name="facts">The goal.</param>
    /// <param name="level">Her level.</param>
    /// <param name="table">The XpTable.</param>
    /// <param name="cap">Her stat cap, or null.</param>
    /// <param name="earned">The experience she has earned (the cap's base).</param>
    /// <param name="compute">The plan with the given targets before the shares (after the floors, the lore and the roll).</param>
    /// <param name="sheetOf">The Focus, Self and War Magic a plan gives her.</param>
    public static WieldSpendDecision Decide(WieldSpendFacts facts, int level, XpTableData table, StatCap? cap, ulong earned, Func<IReadOnlyList<StatTarget>, SpendingPlan> compute, Func<SpendingPlan, WieldSheet> sheetOf)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(compute);
        ArgumentNullException.ThrowIfNull(sheetOf);
        var c = CultureInfo.InvariantCulture;
        var head = string.Create(c, $"{facts.Quest}'s wield (0x{facts.Wcid:X}: base {MageTemplate.SkillName(facts.Skill)} {facts.Base} by level {facts.ByLevel}; the path from base {facts.StartBase} at level {facts.FromLevel})");
        var plan = compute([]);
        var shares = sheetOf(plan);
        var want = PathAt(facts, level);
        if (want == 0)
        {
            return new WieldSpendDecision(null, plan, 0, shares.Base, head + string.Create(c, $": level {level} is under the path's first level {facts.FromLevel}: nothing is bought for it"));
        }

        if (shares.Base >= want)
        {
            return new WieldSpendDecision(null, plan, want, shares.Base, head + string.Create(c, $": level {level} wants base {want}; the shares give {shares.Base}: nothing is bought for it"));
        }

        var buy = Cheapest(shares, want, table, cap, earned);
        IReadOnlyList<StatTarget> Targets(WieldSheet s) =>
        [
            new(MageStatKind.Attribute, MageTemplate.Focus, "Focus", false, s.FocusRanks),
            new(MageStatKind.Attribute, MageTemplate.Self, "Self", false, s.SelfRanks),
            new(MageStatKind.Skill, MageTemplate.WarMagic, MageTemplate.SkillName(MageTemplate.WarMagic), s.WarSpecialized, s.WarRanks),
        ];
        var reached = shares;
        for (var i = 0; i < MaxPlans; i++)
        {
            plan = compute(Targets(buy));
            reached = sheetOf(plan);
            if (reached.Base >= want || reached.WarRanks < buy.WarRanks)
            {
                break; // reached, or the total pays no more: the planner bought the targets as far as they go
            }

            buy = buy with { WarRanks = buy.WarRanks + (int)(want - reached.Base) };
        }

        var verdict = string.Create(c, $"buy first: Focus {shares.Focus} -> {buy.Focus}, Self {shares.Self} -> {buy.Self}, War Magic ranks {shares.WarRanks} -> {buy.WarRanks}") + (reached.Base >= want
            ? string.Create(c, $" (base {reached.Base}), before the shares")
            : string.Create(c, $": base {reached.Base}, {want - reached.Base} short of the path: the total pays no more"));
        return new WieldSpendDecision(Targets(buy), plan, want, reached.Base, head + string.Create(c, $": level {level} wants base {want}; the shares give {shares.Base}: {verdict}"));
    }

    /// <summary>The cheapest sheet over <paramref name="from"/> whose base reaches <paramref name="want"/>: one step at a time, a War Magic rank or two ranks each of Focus and Self (each under the cap), whichever costs less.</summary>
    private static WieldSheet Cheapest(WieldSheet from, uint want, XpTableData table, StatCap? cap, ulong earned)
    {
        var attributes = table.AttributeXpList;
        var war = from.WarSpecialized ? table.SpecializedSkillXpList : table.TrainedSkillXpList;
        var limit = cap?.Limit(MageStatKind.Attribute, MageTemplate.Focus, earned) ?? ulong.MaxValue;
        var s = from;
        while (s.Base < want)
        {
            ulong? warCost = s.WarRanks + 1 < war.Count ? war[s.WarRanks + 1] - (ulong)war[s.WarRanks] : null;
            ulong? pairCost = s.FocusRanks + 2 < attributes.Count && s.SelfRanks + 2 < attributes.Count && attributes[s.FocusRanks + 2] <= limit && attributes[s.SelfRanks + 2] <= limit
                ? attributes[s.FocusRanks + 2] - (ulong)attributes[s.FocusRanks] + attributes[s.SelfRanks + 2] - attributes[s.SelfRanks]
                : null;
            if (warCost is null && pairCost is null)
            {
                break; // at every rank cap: the plan says how short
            }

            s = pairCost is { } pair && (warCost is not { } one || pair < one) ? s with { FocusRanks = s.FocusRanks + 2, SelfRanks = s.SelfRanks + 2 } : s with { WarRanks = s.WarRanks + 1 };
        }

        return s;
    }

    /// <summary>The Focus, Self and War Magic <paramref name="plan"/> gives her: each at the plan's ranks, or her own when higher, over her own start, InitLevel and ACE's base bonuses.</summary>
    /// <param name="q">Her qualities.</param>
    /// <param name="plan">The plan.</param>
    public static WieldSheet LiveSheet(PlayerQualities q, SpendingPlan plan)
    {
        ArgumentNullException.ThrowIfNull(q);
        ArgumentNullException.ThrowIfNull(plan);
        (uint Start, int Ranks) Attribute(uint id) => q.TryGetAttribute(id, out var a) ? (a.Start, Math.Max((int)a.Ranks, Planned(plan, MageStatKind.Attribute, id))) : (MageTemplate.CreationValue(id), Planned(plan, MageStatKind.Attribute, id));
        var (focusStart, focus) = Attribute(MageTemplate.Focus);
        var (selfStart, self) = Attribute(MageTemplate.Self);
        var war = q.TryGetSkill(MageTemplate.WarMagic, out var held) ? held : default;
        return new WieldSheet(focusStart, focus, selfStart, self, war.Init + SkillRules.AugBonusBase(q, MageTemplate.WarMagic, war.AdvancementClass), Math.Max(war.Ranks, Planned(plan, MageStatKind.Skill, MageTemplate.WarMagic)), war.AdvancementClass >= SkillRules.SpecializedClass);
    }

    /// <summary>The ranks <paramref name="plan"/> gives a stat: the most of its targets (a stat bought before the shares is listed again in its share), 0 when it lists none.</summary>
    /// <param name="plan">The plan.</param>
    /// <param name="kind">The stat's kind.</param>
    /// <param name="id">The stat's id.</param>
    public static int Planned(SpendingPlan plan, MageStatKind kind, uint id)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return plan.Targets.Where(t => t.Kind == kind && t.Id == id).Select(t => t.Ranks).DefaultIfEmpty(0).Max();
    }
}
