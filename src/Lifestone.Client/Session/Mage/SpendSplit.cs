using System.Globalization;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Mage;

/// <summary>One share of a <see cref="SpendSplit"/>.</summary>
/// <param name="PerThousand">Its part of what the floors leave, in thousandths.</param>
/// <param name="Stats">The stats it buys, the cheapest next rank first.</param>
public sealed record SpendGroup(int PerThousand, IReadOnlyList<StatTarget> Stats);

/// <summary>What a cast of a character's own lines costs in mana, for the ranks bought for them (<see cref="OwnBuffRanks"/>).</summary>
/// <param name="Spell">The SpellTable's row of a spell, or null when it has none.</param>
/// <param name="Pieces">The worn pieces an armour line is charged for (<see cref="ArmourBuffLedger.FullSetCharged"/>).</param>
public sealed record CastPrices(Func<uint, SpellInfo?> Spell, int Pieces);

/// <summary>The ranks a role's own buffs need, bought before its shares (<see cref="BuffReach.OwnLines"/>).</summary>
/// <param name="Lines">The line that speaks for its school, one a school: every line of a school has the same power at the same level.</param>
/// <param name="FirstPercent">The most, in percent of the experience earned, that a school's ranks may have cost for level II.</param>
/// <param name="NextPercent">The same for each level after it.</param>
public sealed record OwnBuffRanks(IReadOnlyList<string> Lines, int FirstPercent, int NextPercent)
{
    /// <summary>
    /// The ranks asked of a character now, one push a skill. A level is asked only while its ranks stay inside their part of the experience earned and the mana the character has with its buffs up pays for a cast: the buff cycle never casts a
    /// level priced over the maximum.
    /// </summary>
    /// <param name="table">The XpTable.</param>
    /// <param name="q">The player's qualities.</param>
    /// <param name="buffs">The role's lines (<see cref="CharacterRole.Buffs"/>).</param>
    /// <param name="bar">The chance a level is used at (<see cref="Ladder.PlanBuffChance"/>).</param>
    /// <param name="knows">Whether the book holds a line's level.</param>
    /// <param name="bot">The buff bot's profile that covers its lines, or null.</param>
    /// <param name="prices">What the casts cost, or null when that is not known: the mana is then not asked, and each push says so.</param>
    /// <param name="waits">Told of each level whose ranks the experience pays and whose cast the mana does not.</param>
    public IReadOnlyList<SkillPush> Asked(XpTableData table, PlayerQualities q, IBuffProfile buffs, double bar, Func<string, int, bool> knows, BuffBotProfile? bot, CastPrices? prices, Action<string>? waits = null)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(buffs);
        ArgumentNullException.ThrowIfNull(knows);
        var stands = BuffReach.StandingLines(q, bar, knows, bot);
        var mana = BuffReach.TryStandingMaximum(q, MageTemplate.MaxMana, MageTemplate.Self, stands(BuffReach.Bootstrap[1]), out var max) ? max : 0;
        var pushes = BuffReach.OwnLines(q, bar, Lines.Select(name => buffs.LineNamed(name) ?? throw new InvalidOperationException($"the profile '{buffs.CharacterName}' has no line '{name}'")), stands, bot, Pays);
        return prices is not null ? pushes : [.. pushes.Select(p => p with { Why = p.Why + ", its mana not read" })];

        bool Pays(ProfileLine line, int ranks, int level)
        {
            var list = TargetOf(q, new SkillPush(GearCasts.SkillOf(line.School), ranks, string.Empty)).XpList(table);
            if (ranks >= list.Count || list[ranks] * 100UL > (ulong)Math.Max(0, q.TotalExperience) * (ulong)(level <= 2 ? FirstPercent : NextPercent))
            {
                return false;
            }

            bool Waits(string why)
            {
                waits?.Invoke($"{line.Name} {ScrivenerLearnPlan.Numeral(level)} waits: {why}");
                return false;
            }

            if (prices is null)
            {
                return true;
            }

            if (prices.Spell(line.Spells[level - 1].Id) is not { } spell)
            {
                return Waits("the SpellTable has no price for it");
            }

            var price = GearCasts.ManaCeiling(spell, prices.Pieces);
            return price <= mana || Waits(string.Create(CultureInfo.InvariantCulture, $"a cast costs up to {price} mana and the maximum with the buffs up is {mana}"));
        }
    }

    /// <summary>A push as the target the planner buys before the shares.</summary>
    /// <param name="q">The player's qualities, for the skill's class.</param>
    /// <param name="push">The push.</param>
    public static StatTarget TargetOf(PlayerQualities q, SkillPush push)
    {
        ArgumentNullException.ThrowIfNull(q);
        ArgumentNullException.ThrowIfNull(push);
        return new(MageStatKind.Skill, push.Skill, MageTemplate.SkillName(push.Skill), q.TryGetSkill(push.Skill, out var skill) && skill.AdvancementClass >= SkillRules.SpecializedClass, push.Ranks);
    }
}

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

    /// <summary>The skills the experience raises by the shares.</summary>
    public required IReadOnlyList<uint> Skills { get; init; }

    /// <summary>Of <see cref="Skills"/>, those whose ranks the other uses of the experience are weighed against, and whose cantrips are looked for: all of them, but a mage's magic skills alone.</summary>
    public IReadOnlyList<uint> Weighed { get => field ?? Skills; init; }

    /// <summary>Whether the experience may go to a stat at all, whatever a plan lists. A rule that buys a stat before the shares names its own exceptions (<see cref="XpSpendRule"/>).</summary>
    public required Func<MageStatKind, uint, bool> MayRaise { get; init; }

    /// <summary>The skills the credits train after creation: each is out of the plan while it is untrained.</summary>
    public required IReadOnlyList<uint> TrainedLater { get; init; }

    /// <summary>The skills that split the two enchantments' part of the first share evenly with them, by the experience each has had, once they are trained (<see cref="MageShares.Climber"/>). Empty: none.</summary>
    public IReadOnlyList<StatTarget> Evened { get; init; } = [];

    /// <summary>Every skill that is out of the plan while it is untrained.</summary>
    public IEnumerable<uint> OutWhileUntrained => TrainedLater.Concat(Evened.Select(t => t.Id));

    /// <summary>The own buffs whose ranks are bought before the shares. Null: the next buff level is bought inside the share that holds its skill (<see cref="BuffReach.Push"/>).</summary>
    public OwnBuffRanks? OwnBuffs { get; init; }

    /// <summary>The ranks ACE's creation gives a skill it trains, for nothing (<c>Player.TrainSkill</c>, Player_Skills.cs:182-186 @95ef426d); a skill trained later starts at 0.</summary>
    public const int CreationRanks = 5;

    /// <summary>
    /// True: the plan splits what stands on the character and what is in hand, which pass the experience earned by the price of the creation's free ranks (<see cref="CreationRanks"/>: 526 a skill). False: the plan splits the experience
    /// earned, and as much as those ranks are worth is never spent.
    /// </summary>
    public bool CountsFreeRanks { get; init; }

    /// <summary>What of it is not settled, as a named TODO the spend warns of once a session, or null.</summary>
    public string? Open { get; init; }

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
        pool.RemoveAll(p => shares.WeightOf(p.Kind, p.Id) == 0); // a stat this mage gains nothing from is left out of the plan, so it is never raised
        if (shares.RunCap is not null && pool.FindIndex(p => p.Kind == MageStatKind.Skill && p.Id == MageTemplate.Run) is var run and > 0)
        {
            var target = pool[run];
            pool.RemoveAt(run);
            pool.Insert(0, target); // the capped stat first in the pool, so what its cap leaves rolls on to the stats after it, not into the remainder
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
            Weighed = MageTemplate.ClimberMagicSkills,
            MayRaise = MageTemplate.OnClimberList,
            TrainedLater = MageTemplate.TrainedLater,
            Evened = ReferenceEquals(shares, MageShares.Climber) ? [Skill(MageTemplate.MeleeDefense, specialized: build == MageBuild.Gate126), Skill(MageTemplate.MagicDefense, specialized: false)] : [],
            Shares = shares,
        };
    }

    /// <summary>The split a character of <paramref name="role"/> spends by: the role's where it is written out, else a mage's by her level's shares (<see cref="MageTemplate.SharesFor"/>).</summary>
    /// <param name="role">The character's role.</param>
    /// <param name="level">Its level.</param>
    /// <param name="capped">True for a ladder's character, whose ladder has a <see cref="StatCap"/>.</param>
    /// <param name="build">The mage planned.</param>
    public static SpendSplit At(CharacterRole role, int level, bool capped, MageBuild build)
    {
        ArgumentNullException.ThrowIfNull(role);
        return role.Split.Shares is null ? role.Split : Of(MageTemplate.SharesFor(level, capped), build);
    }

    /// <summary>The split with each skill the character holds specialized priced by the specialized list: a warden's gem specializes one that the split has as trained.</summary>
    /// <param name="specialized">Whether the character holds a skill specialized.</param>
    public SpendSplit PricedFor(Func<uint, bool> specialized)
    {
        ArgumentNullException.ThrowIfNull(specialized);
        bool Changed(StatTarget t) => t is { Kind: MageStatKind.Skill, Specialized: false } && specialized(t.Id);
        StatTarget Priced(StatTarget t) => Changed(t) ? t with { Specialized = true } : t;
        return Groups.SelectMany(g => g.Stats).Concat(Pool.Select(p => p.Stat)).Any(Changed)
            ? this with { Groups = [.. Groups.Select(g => g with { Stats = [.. g.Stats.Select(Priced)] })], Pool = [.. Pool.Select(p => (Priced(p.Stat), p.Weight))] }
            : this;
    }

    /// <summary>The war mage's on the ladder: <see cref="MageShares.Climber"/> for the traditional build.</summary>
    public static SpendSplit Climber { get; } = Of(MageShares.Climber, MageBuild.Traditional);

    /// <summary>
    /// The swordsman's, one stat a share (docs/hazzard.md, "How he spends experience"). Max Stamina's part, and that no more goes to Strength, are the simulator's figures. <c>TODO(fighter-spend-figures)</c>: the other parts come
    /// from an offline model of his fights, and the two limits of his own buffs from the price of their ranks. The simulator's figures are to replace them.
    /// </summary>
    public static SpendSplit Swordsman { get; } = WrittenOut(
        [
            new(240, [Skill(FighterTemplate.HeavyWeapons, specialized: true)]),
            new(150, [Skill(FighterTemplate.MeleeDefense, specialized: true)]),
            new(160, [Attribute(FighterTemplate.Strength, "Strength")]),
            new(100, [Attribute(FighterTemplate.Coordination, "Coordination")]),
            new(80, [Attribute(FighterTemplate.Quickness, "Quickness")]),
            new(70, [Vital(FighterTemplate.MaxHealth, "Max Health")]),
            new(70, [Attribute(FighterTemplate.Endurance, "Endurance")]),
            new(30, [Vital(FighterTemplate.MaxStamina, "Max Stamina")]),
            new(30, [Skill(FighterTemplate.ItemEnchantment, specialized: false)]),
            new(30, [Skill(FighterTemplate.LifeMagic, specialized: false)]),
            new(20, [Skill(FighterTemplate.Healing, specialized: false)]),
            new(15, [Skill(FighterTemplate.CreatureEnchantment, specialized: false)]),
            new(5, [Skill(FighterTemplate.Shield, specialized: false)]),
        ],
        rest: [FighterTemplate.HeavyWeapons, FighterTemplate.MeleeDefense],
        trainedLater: [FighterTemplate.LifeMagic, FighterTemplate.CreatureEnchantment],
        ownBuffs: new(["Impenetrability", "Heavy Weapon Mastery Self", "Armor Self"], FirstPercent: 30, NextPercent: 10)) with
    {
        Open = "TODO(fighter-spend-figures): the swordsman's shares but Max Stamina's come from an offline model of his fights, and the two limits on what his own buffs' ranks may cost from the price of those ranks: the simulator's sword figures are to replace them",
    };

    /// <summary>A split whose shares name every stat the experience may go to.</summary>
    private static SpendSplit WrittenOut(IReadOnlyList<SpendGroup> groups, IReadOnlyList<uint> rest, IReadOnlyList<uint> trainedLater, OwnBuffRanks ownBuffs)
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
            OwnBuffs = ownBuffs,
            CountsFreeRanks = true,
        };
    }

    private static StatTarget Skill(uint id, bool specialized) => new(MageStatKind.Skill, id, MageTemplate.SkillName(id), specialized, 0);

    private static StatTarget Attribute(uint id, string name) => new(MageStatKind.Attribute, id, name, false, 0);

    private static StatTarget Vital(uint id, string name) => new(MageStatKind.Vital, id, name, false, 0);
}
