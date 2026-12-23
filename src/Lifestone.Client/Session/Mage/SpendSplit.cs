using Lifestone.Client.Session.Fighter;

namespace Lifestone.Client.Session.Mage;

/// <summary>One share of a <see cref="SpendSplit"/>.</summary>
/// <param name="PerThousand">Its part of what the floors leave, in thousandths.</param>
/// <param name="Stats">The stats it buys, the cheapest next rank first.</param>
public sealed record SpendGroup(int PerThousand, IReadOnlyList<StatTarget> Stats);

/// <summary>
/// Where a role's experience goes, as data (<see cref="CharacterRole.Split"/>): the shares <see cref="MageSpendingPlanner"/> makes and the stats <see cref="XpSpendRule"/> may raise. The floors, the caps and the walk are the
/// same for every role. A mage's is read from her shares (<see cref="Of"/>); the swordsman's is written out (docs/hazzard.md, "How he spends experience").
/// </summary>
public sealed record SpendSplit
{
    /// <summary>The shares, in plan order.</summary>
    public required IReadOnlyList<SpendGroup> Groups { get; init; }

    /// <summary>The stats that split what the groups leave, by weight, in plan order. Empty: the groups are the whole.</summary>
    public IReadOnlyList<(StatTarget Stat, int Weight)> Pool { get; init; } = [];

    /// <summary>When set, the Run skill is raised only while its next rank pays for itself (<see cref="RunPayback.CapRanks"/>).</summary>
    public RunPayback? RunCap { get; init; }

    /// <summary>The stats that take what a share cannot spend under a <see cref="StatCap"/>, the cheapest next rank first.</summary>
    public required IReadOnlyList<(MageStatKind Kind, uint Id)> Rest { get; init; }

    /// <summary><see cref="Rest"/> in the log's words.</summary>
    public required string RestWords { get; init; }

    /// <summary>The skills the experience raises by the shares: what a rank of them is worth is what the other uses of the experience are weighed against.</summary>
    public required IReadOnlyList<uint> Skills { get; init; }

    /// <summary>Whether the experience may go to a stat at all, whatever a plan lists. A rule that buys a stat before the shares names its own exceptions (<see cref="XpSpendRule"/>).</summary>
    public required Func<MageStatKind, uint, bool> MayRaise { get; init; }

    /// <summary>The skills the credits train after creation: each is out of the plan while it is untrained.</summary>
    public required IReadOnlyList<uint> TrainedLater { get; init; }

    /// <summary>The mage's shares this was read from, or null when it is written out.</summary>
    public MageShares? Shares { get; init; }

    /// <summary>The mage's shares as a split, for one of her builds.</summary>
    /// <param name="shares">The shares.</param>
    /// <param name="build">The mage planned (<see cref="MageSpendingPlanner.Compute"/>).</param>
    public static SpendSplit Of(MageShares shares, MageBuild build)
    {
        ArgumentNullException.ThrowIfNull(shares);
        StatTarget[] magic =
        [
            Skill(MageTemplate.WarMagic, specialized: true),
            Skill(MageTemplate.LifeMagic, specialized: build == MageBuild.Traditional),
            Skill(MageTemplate.CreatureEnchantment, specialized: false),
            Skill(MageTemplate.ItemEnchantment, specialized: false),
        ];
        var pool = new List<StatTarget>
        {
            Attribute(MageTemplate.Strength, "Strength"),
            Attribute(MageTemplate.Endurance, "Endurance"),
            Attribute(MageTemplate.Coordination, "Coordination"),
            Attribute(MageTemplate.Quickness, "Quickness"),
            Vital(MageTemplate.MaxHealth, "Max Health"),
            Vital(MageTemplate.MaxStamina, "Max Stamina"),
        };
        if (build == MageBuild.Gate126)
        {
            pool.Add(Skill(MageTemplate.MeleeDefense, specialized: true)); // the traditional mage has none: the pool shares over the stats that remain
        }

        pool.AddRange(MageTemplate.CreationTrained.Select(id => Skill(id, specialized: false)));
        pool.AddRange(MageTemplate.TrainedLater.Where(id => !MageTemplate.IsMagicPlanSkill(id)).Select(id => Skill(id, specialized: false)));
        pool.RemoveAll(p => shares.WeightOf(p.Kind, p.Id) == 0); // D126 (b): a stat this mage gains nothing from is left out of the plan, so it is never raised
        if (shares.RunCap is not null && pool.FindIndex(p => p.Kind == MageStatKind.Skill && p.Id == MageTemplate.Run) is var run and > 0)
        {
            var target = pool[run];
            pool.RemoveAt(run);
            pool.Insert(0, target); // D126 (b): the capped stat first in the pool, so what its cap leaves rolls on to the stats after it, not into the remainder
        }

        return new SpendSplit
        {
            Groups =
            [
                new(shares.MagicPercents[0] * 10, magic),
                new(shares.MagicPercents[1] * 10, [Attribute(MageTemplate.Focus, "Focus"), Attribute(MageTemplate.Self, "Self")]),
                new(shares.MagicPercents[2] * 10, [Skill(MageTemplate.ManaConversion, specialized: false)]),
                new(shares.MagicPercents[3] * 10, [Vital(MageTemplate.MaxMana, "Max Mana")]),
            ],
            Pool = [.. pool.Select(p => (p, shares.WeightOf(p.Kind, p.Id)))],
            RunCap = shares.RunCap,
            Rest = [.. magic.Select(m => (m.Kind, m.Id)), (MageStatKind.Vital, MageTemplate.MaxMana)],
            RestWords = "her magic",
            Skills = MageTemplate.ClimberSpendSkills,
            MayRaise = MageTemplate.OnClimberList,
            TrainedLater = MageTemplate.TrainedLater,
            Shares = shares,
        };
    }

    /// <summary>The war mage's on the ladder: <see cref="MageShares.Climber"/> for the traditional build.</summary>
    public static SpendSplit Climber { get; } = Of(MageShares.Climber, MageBuild.Traditional);

    /// <summary>
    /// The swordsman's, one stat a share. <c>TODO(fighter-spend-figures)</c>: the parts come from an offline model of his fights, and the simulator's sword figures are to replace them.
    /// </summary>
    public static SpendSplit Swordsman { get; } = WrittenOut(
        [
            new(240, [Skill(FighterTemplate.HeavyWeapons, specialized: true)]),
            new(170, [Skill(FighterTemplate.MeleeDefense, specialized: true)]),
            new(160, [Attribute(FighterTemplate.Strength, "Strength")]),
            new(100, [Attribute(FighterTemplate.Coordination, "Coordination")]),
            new(80, [Attribute(FighterTemplate.Quickness, "Quickness")]),
            new(80, [Vital(FighterTemplate.MaxHealth, "Max Health")]),
            new(70, [Attribute(FighterTemplate.Endurance, "Endurance")]),
            new(30, [Skill(FighterTemplate.ItemEnchantment, specialized: false)]),
            new(30, [Skill(FighterTemplate.LifeMagic, specialized: false)]),
            new(20, [Skill(FighterTemplate.Healing, specialized: false)]),
            new(15, [Skill(FighterTemplate.CreatureEnchantment, specialized: false)]),
            new(5, [Skill(FighterTemplate.Shield, specialized: false)]),
        ],
        rest: [FighterTemplate.HeavyWeapons, FighterTemplate.MeleeDefense],
        trainedLater: [FighterTemplate.LifeMagic, FighterTemplate.CreatureEnchantment]);

    /// <summary>A split whose shares name every stat the experience may go to.</summary>
    private static SpendSplit WrittenOut(IReadOnlyList<SpendGroup> groups, IReadOnlyList<uint> rest, IReadOnlyList<uint> trainedLater)
    {
        var stats = groups.SelectMany(g => g.Stats).ToArray();
        return new SpendSplit
        {
            Groups = groups,
            Rest = [.. rest.Select(id => (MageStatKind.Skill, id))],
            RestWords = string.Join(" and ", rest.Select(MageTemplate.SkillName)),
            Skills = [.. stats.Where(s => s.Kind == MageStatKind.Skill).Select(s => s.Id)],
            MayRaise = (kind, id) => stats.Any(s => s.Kind == kind && s.Id == id),
            TrainedLater = trainedLater,
        };
    }

    private static StatTarget Skill(uint id, bool specialized) => new(MageStatKind.Skill, id, MageTemplate.SkillName(id), specialized, 0);

    private static StatTarget Attribute(uint id, string name) => new(MageStatKind.Attribute, id, name, false, 0);

    private static StatTarget Vital(uint id, string name) => new(MageStatKind.Vital, id, name, false, 0);
}
