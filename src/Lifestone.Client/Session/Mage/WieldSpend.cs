using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Data.CharacterCreation;

namespace Lifestone.Client.Session.Mage;

/// <summary>What the level-up spend reads of a ladder errand's wield rule (<see cref="QuestLadder.Wield"/>, <see cref="WieldSpend.Goal"/>).</summary>
/// <param name="Quest">The quest's key, for the log.</param>
/// <param name="Wcid">The item that asks the skill.</param>
/// <param name="Skill">The skill (ACE's id).</param>
/// <param name="Base">The base skill the item asks.</param>
/// <param name="ByLevel">The level the base is reached by: the errand's <c>from_level</c>, or the level the item asks where that comes later.</param>
/// <param name="FromLevel">The path's first level: the first level of the ladder rung whose band holds <paramref name="ByLevel"/>.</param>
/// <param name="StartBase">The plan's base skill at <paramref name="FromLevel"/> with no wield target (<see cref="WieldSpend.SharesBase"/>).</param>
public sealed record WieldSpendFacts(string Quest, uint Wcid, uint Skill, uint Base, int ByLevel, int FromLevel, uint StartBase)
{
    /// <summary>The skill's formula. The default is a magic school's.</summary>
    public SkillTableFormula Formula { get; init; } = WieldSpend.MagicFormula;

    /// <summary>The goal of the errand after this one, bought after it, or null.</summary>
    public WieldSpendFacts? Next { get; init; }
}

/// <summary>An attribute a skill's formula reads.</summary>
/// <param name="Id">The attribute's id.</param>
/// <param name="Start">Its creation value.</param>
/// <param name="Ranks">Its ranks.</param>
public readonly record struct WieldAttribute(uint Id, uint Start, int Ranks)
{
    /// <summary>The base value.</summary>
    public uint Base => Start + (uint)Ranks;
}

/// <summary>What a skill's base is made of (ACE's <c>CreatureSkill.Base</c>, Entity/CreatureSkill.cs:136-151 @95ef426d: the formula over the base attributes, InitLevel, ranks and augmentations).</summary>
/// <param name="Formula">The skill's formula (the SkillTable's).</param>
/// <param name="First">Its first attribute.</param>
/// <param name="Second">Its second attribute.</param>
/// <param name="Skill">The skill.</param>
/// <param name="Class">The skill's advancement class.</param>
/// <param name="Fixed">The skill's InitLevel and base bonuses.</param>
/// <param name="Ranks">The skill's ranks.</param>
public sealed record WieldSheet(SkillTableFormula Formula, WieldAttribute First, WieldAttribute Second, uint Skill, uint Class, uint Fixed, int Ranks)
{
    /// <summary>The base skill.</summary>
    public uint Base => (Formula.TryCalculate(First.Base, Second.Base, out var part) ? part : 0) + Fixed + (uint)Ranks;

    /// <summary>The attributes a rank of which counts.</summary>
    public IEnumerable<WieldAttribute> Attributes
    {
        get
        {
            if (Formula is { Divisor: > 0, Attribute1Multiplier: > 0 })
            {
                yield return First;
            }

            if (Formula is { Divisor: > 0, Attribute2Multiplier: > 0 })
            {
                yield return Second;
            }
        }
    }

    /// <summary>The price list of the skill's ranks.</summary>
    /// <param name="table">The XpTable.</param>
    public IReadOnlyList<uint> SkillXpList(XpTableData table) => Class >= SkillRules.SpecializedClass ? table.SpecializedSkillXpList : table.TrainedSkillXpList;

    /// <summary>This sheet with <paramref name="ranks"/> more in each of its attributes.</summary>
    /// <param name="ranks">The ranks.</param>
    public WieldSheet Raised(int ranks) => this with
    {
        First = Formula.Attribute1Multiplier > 0 ? First with { Ranks = First.Ranks + ranks } : First,
        Second = Formula.Attribute2Multiplier > 0 ? Second with { Ranks = Second.Ranks + ranks } : Second,
    };
}

/// <summary>One call's wield decision (<see cref="WieldSpend.Decide"/>).</summary>
/// <param name="Targets">The ranks of the skill and its attributes bought before the shares, or null when the shares carry the path, she is under its first level, or the skill is not trained.</param>
/// <param name="Plan">The plan with the target in.</param>
/// <param name="Want">The base the path asks at her level, 0 under its first level.</param>
/// <param name="Reached">The base the plan reaches.</param>
/// <param name="Line">The decision, in words.</param>
public sealed record WieldSpendDecision(IReadOnlyList<StatTarget>? Targets, SpendingPlan Plan, uint Want, uint Reached, string Line);

/// <summary>
/// The level-up spend reaches the base skill a ladder errand's made item asks by the level the errand asks it (docs/autopilot-rules.md, "The Atlan wand from 55"). From the first level of the rung that holds that level, the base
/// follows a path, a straight line by level from the plan's own base there to the item's base at the errand's level, held at the base after it. Where the shares fall short of the path, the cheapest ranks of the skill and of its
/// attributes that reach it are bought after the floors, the lore and the roll and before every share (the planner's <c>beforeShares</c>). One rule for every role and skill. Pure. docs/session.md section 131.
/// </summary>
public static class WieldSpend
{
    /// <summary>The most plans <see cref="Decide"/> computes with the targets in: each one adds skill ranks for what the base still fell short by.</summary>
    public const int MaxPlans = 4;

    /// <summary>The magic schools' formula, <c>(Focus + Self) / 4</c>.</summary>
    public static readonly SkillTableFormula MagicFormula = new(0, 1, 1, MageTemplate.MagicSkillDivisor, MageTemplate.Focus, MageTemplate.Self);

    /// <summary>A skill's formula: a school's and a skill of the hands' are known without the SkillTable, any other is the table's. Null when it is not known.</summary>
    /// <param name="skill">The skill.</param>
    /// <param name="skills">The SkillTable, or null.</param>
    public static SkillTableFormula? FormulaOf(uint skill, SkillTableData? skills) =>
        skill is MageTemplate.WarMagic or MageTemplate.LifeMagic or MageTemplate.CreatureEnchantment or MageTemplate.ItemEnchantment ? MagicFormula
        : RoleHands.FormulaOf(skill) is { } hands ? hands.Formula
        : skills is not null && skills.TryGetSkill(skill, out var entry) ? entry.Formula
        : null;

    /// <summary>
    /// The wield goals of a character's ladder errands on <paramref name="ladder"/>: each errand whose <c>ladder.wield</c> asks a skill and that <paramref name="runs"/> allows, the one due at the lowest level first and the others
    /// behind it (<see cref="WieldSpendFacts.Next"/>), or null. A rule that asks a level alone is no goal: the errand waits for the level.
    /// </summary>
    /// <param name="table">The XpTable.</param>
    /// <param name="ladder">The ladder.</param>
    /// <param name="runs">Whether her run takes the errand (the options, not done yet); null: every errand.</param>
    /// <param name="role">The character's role. Null (the default): the war mage's.</param>
    /// <param name="skills">The SkillTable, for a formula <see cref="FormulaOf"/> does not know without it.</param>
    /// <param name="quests">The quests read. Null (the default): those the role is given (<see cref="QuestCatalog.For"/>).</param>
    /// <param name="unread">Told of each errand passed over because its skill's formula is not known.</param>
    public static WieldSpendFacts? Goal(XpTableData table, Ladder ladder, Func<Quest, bool>? runs = null, CharacterRole? role = null, SkillTableData? skills = null, IEnumerable<Quest>? quests = null, Action<string>? unread = null)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(ladder);
        role ??= CharacterRole.WarMage;
        var goals = new List<WieldSpendFacts>();
        foreach (var quest in quests ?? QuestCatalog.For(role))
        {
            if (quest.Ladder is not { Wield: { Skill: > 0 } wield } band || (runs is not null && !runs(quest)))
            {
                continue;
            }

            if (FormulaOf(wield.Skill, skills) is not { } formula)
            {
                unread?.Invoke($"TODO(wield-skill-formula): the SkillTable is not read, so what {SkillName(wield.Skill)} is made of is not known: nothing is bought for {quest.Key}'s wield");
                continue;
            }

            var by = Math.Max(band.FromLevel, wield.Level ?? 0);
            var from = ladder.Rungs.FirstOrDefault(r => r.Band.From <= by && by <= r.Band.To)?.Band.From ?? by;
            goals.Add(new WieldSpendFacts(quest.Key, wield.Wcid, wield.Skill, wield.Base, by, from, SharesBase(table, ladder, role, wield.Skill, formula, from)) { Formula = formula });
        }

        return goals.OrderBy(g => g.ByLevel).Reverse().Aggregate((WieldSpendFacts?)null, static (next, goal) => goal with { Next = next });
    }

    /// <summary>The plan of a character of <paramref name="role"/> at <paramref name="level"/> with every point of its experience spent: the health floor (<see cref="ClimberHealthRule.ProjectedBuy"/>), <paramref name="first"/>, then the shares.</summary>
    /// <param name="table">The XpTable.</param>
    /// <param name="ladder">The role's ladder.</param>
    /// <param name="role">The role.</param>
    /// <param name="level">The character level.</param>
    /// <param name="first">What is bought before the shares.</param>
    internal static SpendingPlan PlanAt(XpTableData table, Ladder ladder, CharacterRole role, int level, IReadOnlyList<StatTarget> first) =>
        MageSpendingPlanner.Compute(table, table.XpForLevel(level), [], healthFloor: ClimberHealthRule.ProjectedBuy(table, ladder, level), cap: ladder.StatCap, beforeShares: first.Count > 0 ? first : null, split: SpendSplit.At(role, level, ladder.StatCap is not null, MageBuild.Traditional));

    /// <summary>The plan's base of a skill at <paramref name="level"/> with no wield target (<see cref="PlanAt"/>). The wield path starts from it.</summary>
    /// <param name="table">The XpTable.</param>
    /// <param name="ladder">The role's ladder.</param>
    /// <param name="role">The role.</param>
    /// <param name="skill">The skill.</param>
    /// <param name="formula">Its formula.</param>
    /// <param name="level">The character level.</param>
    public static uint SharesBase(XpTableData table, Ladder ladder, CharacterRole role, uint skill, SkillTableFormula formula, int level) => SheetOf(PlanAt(table, ladder, role, level, []), role, skill, formula).Base;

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
    /// The decision at <paramref name="level"/>: no target while the plan reaches the path or the skill is not trained. Else, from what the plan gives the skill and its attributes, the cheapest base points are bought step by step
    /// (<see cref="Cheapest"/>) until the base reaches the path. All of them are the targets, so the shares that pay for them cannot lower the attributes under the plan's. Each plan after the first adds what the base still fell
    /// short by in ranks of the skill.
    /// </summary>
    /// <param name="facts">The goal.</param>
    /// <param name="level">Her level.</param>
    /// <param name="table">The XpTable.</param>
    /// <param name="cap">Her stat cap, or null.</param>
    /// <param name="earned">The experience she has earned (the cap's base).</param>
    /// <param name="compute">The plan with the given targets before the shares (after the floors, the lore and the roll).</param>
    /// <param name="sheetOf">What a plan gives the goal's skill and its attributes.</param>
    public static WieldSpendDecision Decide(WieldSpendFacts facts, int level, XpTableData table, StatCap? cap, ulong earned, Func<IReadOnlyList<StatTarget>, SpendingPlan> compute, Func<SpendingPlan, WieldSheet> sheetOf)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(compute);
        ArgumentNullException.ThrowIfNull(sheetOf);
        var c = CultureInfo.InvariantCulture;
        var name = SkillName(facts.Skill);
        var head = string.Create(c, $"{facts.Quest}'s wield (0x{facts.Wcid:X}: base {name} {facts.Base} by level {facts.ByLevel}; the path from base {facts.StartBase} at level {facts.FromLevel})");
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

        if (shares.Class < SkillRules.TrainedClass)
        {
            return new WieldSpendDecision(null, plan, want, shares.Base, head + string.Create(c, $": level {level} wants base {want}, and {name} is not trained: nothing is bought for it"));
        }

        var buy = Cheapest(shares, want, table, cap, earned);
        static IReadOnlyList<StatTarget> Targets(WieldSheet s) =>
        [
            .. s.Attributes.Select(a => new StatTarget(MageStatKind.Attribute, a.Id, NameOf(a), false, a.Ranks)),
            new(MageStatKind.Skill, s.Skill, SkillName(s.Skill), s.Class >= SkillRules.SpecializedClass, s.Ranks),
        ];
        var reached = shares;
        for (var i = 0; i < MaxPlans; i++)
        {
            plan = compute(Targets(buy));
            reached = sheetOf(plan);
            if (reached.Base >= want || reached.Ranks < buy.Ranks)
            {
                break; // reached, or the total pays no more: the planner bought the targets as far as they go
            }

            buy = buy with { Ranks = buy.Ranks + (int)(want - reached.Base) };
        }

        var raises = shares.Attributes.Zip(buy.Attributes, (a, b) => string.Create(c, $"{NameOf(a)} {a.Base} -> {b.Base}")).Append(string.Create(c, $"{name} ranks {shares.Ranks} -> {buy.Ranks}"));
        var verdict = "buy first: " + string.Join(", ", raises) + (reached.Base >= want
            ? string.Create(c, $" (base {reached.Base}), before the shares")
            : string.Create(c, $": base {reached.Base}, {want - reached.Base} short of the path: the total pays no more"));
        return new WieldSpendDecision(Targets(buy), plan, want, reached.Base, head + string.Create(c, $": level {level} wants base {want}; the shares give {shares.Base}: {verdict}"));
    }

    private static string NameOf(WieldAttribute attribute) => AttributeFloor.Attributes.First(a => a.Id == attribute.Id).Name;

    private static string SkillName(uint skill) => RetailUi.Panels.GameExaminePanel.SkillName((int)skill); // every skill has one there: a file may name a skill no character trains

    /// <summary>
    /// The cheapest sheet over <paramref name="from"/> whose base reaches <paramref name="want"/>, one step at a time. A step is the fewest ranks, the same for each attribute of the formula, that give whole points: two each of Focus
    /// and Self for one point of a school, three each of Strength and Coordination for two points of Heavy Weapons. It is taken where it costs less than the skill's own ranks for the points still wanted, and no attribute passes the cap.
    /// </summary>
    private static WieldSheet Cheapest(WieldSheet from, uint want, XpTableData table, StatCap? cap, ulong earned)
    {
        var attributes = table.AttributeXpList;
        var skill = from.SkillXpList(table);
        var weight = from.Attributes.Any() ? from.Formula.Attribute1Multiplier + from.Formula.Attribute2Multiplier : 0;
        var each = weight == 0 ? 0 : from.Formula.Divisor / (int)System.Numerics.BigInteger.GreatestCommonDivisor(from.Formula.Divisor, weight);
        var points = weight == 0 ? 1 : each * weight / from.Formula.Divisor;
        var s = from;
        while (s.Base < want)
        {
            var need = (int)Math.Min((uint)points, want - s.Base);
            ulong? skillCost = s.Ranks + need < skill.Count ? skill[s.Ranks + need] - (ulong)skill[s.Ranks] : null;
            ulong? stepCost = weight == 0 ? null : 0;
            foreach (var a in s.Attributes)
            {
                stepCost = stepCost is { } sum && a.Ranks + each < attributes.Count && attributes[a.Ranks + each] <= (cap?.Limit(MageStatKind.Attribute, a.Id, earned) ?? ulong.MaxValue)
                    ? sum + attributes[a.Ranks + each] - attributes[a.Ranks]
                    : null;
            }

            if (skillCost is null && stepCost is null)
            {
                break; // at every rank cap: the plan says how short
            }

            s = stepCost is { } step && (skillCost is not { } own || step < own) ? s.Raised(each) : s with { Ranks = s.Ranks + need };
        }

        return s;
    }

    /// <summary>What <paramref name="plan"/> gives a skill and its attributes: each at the plan's ranks, or the character's own when higher, over its own start, InitLevel and ACE's base bonuses.</summary>
    /// <param name="q">The character's qualities.</param>
    /// <param name="plan">The plan.</param>
    /// <param name="skill">The skill.</param>
    /// <param name="formula">Its formula. Null (the default): a magic school's.</param>
    /// <param name="role">The character's role, for the creation value of an attribute that is not read. Null (the default): the war mage's.</param>
    public static WieldSheet LiveSheet(PlayerQualities q, SpendingPlan plan, uint skill = MageTemplate.WarMagic, SkillTableFormula? formula = null, CharacterRole? role = null)
    {
        ArgumentNullException.ThrowIfNull(q);
        ArgumentNullException.ThrowIfNull(plan);
        WieldAttribute Attribute(uint id) => id == 0 ? default // a formula with one attribute
            : q.TryGetAttribute(id, out var a) ? new(id, a.Start, Math.Max((int)a.Ranks, Planned(plan, MageStatKind.Attribute, id)))
            : new(id, (role ?? CharacterRole.WarMage).CreationAttributes[id], Planned(plan, MageStatKind.Attribute, id));
        var made = formula ?? MagicFormula;
        var held = q.TryGetSkill(skill, out var read) ? read : default;
        return new WieldSheet(made, Attribute(made.Attribute1), Attribute(made.Attribute2), skill, held.AdvancementClass, held.Init + SkillRules.AugBonusBase(q, skill, held.AdvancementClass), Math.Max(held.Ranks, Planned(plan, MageStatKind.Skill, skill)));
    }

    /// <summary>What <paramref name="plan"/> gives a skill and its attributes on a character as its role creates it: a skill specialised at creation starts at <see cref="SpellPlan.SpecializedInitLevel"/>, any other counts as trained.</summary>
    /// <param name="plan">The plan.</param>
    /// <param name="role">The role.</param>
    /// <param name="skill">The skill.</param>
    /// <param name="formula">Its formula.</param>
    public static WieldSheet SheetOf(SpendingPlan plan, CharacterRole role, uint skill, SkillTableFormula formula)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(role);
        WieldAttribute Attribute(uint id) => id == 0 ? default : new(id, role.CreationAttributes[id], Planned(plan, MageStatKind.Attribute, id));
        var specialized = role.SpecializedAtCreation.Contains(skill);
        return new WieldSheet(formula, Attribute(formula.Attribute1), Attribute(formula.Attribute2), skill, specialized ? SkillRules.SpecializedClass : SkillRules.TrainedClass, specialized ? SpellPlan.SpecializedInitLevel : 0, Planned(plan, MageStatKind.Skill, skill));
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
