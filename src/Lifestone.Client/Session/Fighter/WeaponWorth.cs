using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Rating;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Fighter;

/// <summary>
/// How fast he fells the creatures of the ground he hunts with a weapon, and how much of their blows passes a shield, in his hand, in a pack or still on a corpse: what his hands and his loot choose by (docs/hazzard.md, "What his
/// hands hold"). One a session. Until the ground and the dats are stated the first is not known, and <see cref="WeaponJudge"/> stands in.
/// </summary>
internal sealed class WeaponWorth
{
    private static readonly ConditionalWeakTable<GameState, WeaponWorth> PerSession = new();
    private static readonly ConditionalWeakTable<DatSet, SpellTableData> Spells = [];
    private static readonly ConditionalWeakTable<DatSet, XpTableData> Experience = [];
    private static readonly uint[] EveryType = [0x1, 0x2, 0x4, 0x8, 0x10, 0x20, 0x40]; // slash to lightning, the types a piece protects against

    private readonly GameState _state;
    private DatSet? _dats;
    private IReadOnlyList<uint> _types = EveryType;
    private uint[] _kinds = [];
    private HuntingGround? _ground;
    private SwingMotions? _motions;
    private SkillTableData? _skills;
    private (HuntingGround? Ground, DatSet? Dats, SkillTableData? Skills) _expects;

    private WeaponWorth(GameState state) => _state = state;

    public static WeaponWorth For(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return PerSession.GetValue(state, static s => new WeaponWorth(s));
    }

    /// <summary>The creatures whose items the errands he may start still hunt. Of his weapons the one that fells one of them soonest is kept for it (<see cref="RoleHands.Keeps"/>), whatever it does on the ground he is on.</summary>
    public IReadOnlyList<(uint Wcid, string Name)> Quarry { get; set; } = [];

    /// <summary>The tables the figures are worked out from. With them alone one creature and any named ground can be asked for, whether he has fought yet or not; the ground that counts stays.</summary>
    public void Read(DatSet? dats, SkillTableData? skills) => (_dats, _motions, _skills) = (dats, SwingMotions.For(dats), skills);

    /// <summary>The ground whose targets count from here on, for one who swings. A target the bestiary does not know in full counts for nothing.</summary>
    public void On(HuntingGround ground, DatSet? dats, SkillTableData? skills)
    {
        if (!Swings)
        {
            return;
        }

        Read(dats, skills);
        _types = SelfEquipJudge.DamageTypesOf(ground) ?? EveryType;
        _kinds = KindsOf(ground);
        _ground = ground;
    }

    /// <summary>
    /// The creatures of a place that is no hunting ground, a quest's cave, count until <see cref="Back"/>: the hands are judged on them on the way there and in it. What a shield is worth stays as the last ground has it.
    /// </summary>
    public void OnCreatures(IReadOnlyList<uint> creatures, DatSet? dats, SkillTableData? skills)
    {
        if (Swings)
        {
            Read(dats, skills);
            _kinds = Known(creatures);
        }
    }

    /// <summary>The ground of the run counts again (<see cref="Expect"/>), or, with none, the one stated last.</summary>
    public void Back()
    {
        if ((_expects.Ground ?? _ground) is { } ground)
        {
            On(ground, _dats, _skills);
        }
    }

    /// <summary>
    /// The ground he hunts or sets off for, stated at every step of a run: his hands are judged on it before its first fight too. It counts from when it changes, so the ground of another fight (<see cref="On"/>) stands until then.
    /// </summary>
    public void Expect(HuntingGround ground, DatSet? dats, SkillTableData? skills)
    {
        if (Swings && !(ReferenceEquals(ground, _expects.Ground) && ReferenceEquals(dats, _expects.Dats) && ReferenceEquals(skills, _expects.Skills)))
        {
            _expects = (ground, dats, skills);
            On(ground, dats, skills);
        }
    }

    private bool Swings => _state.Policy.Role.Attack == RoleAttack.Swing;

    /// <summary>True where the dats are at hand, so a weapon with no <see cref="SecondsAKill(GearCandidate)"/> is one the stated ground does not judge.</summary>
    public bool Judges => _motions is not null;

    /// <summary>What would stand on him with <paramref name="weapon"/> in his hand: what it casts there counts, and what the one there now casts does not.</summary>
    public ImmutableArray<EnchantmentDesc> Wielding(GearCandidate weapon)
    {
        var q = _state.Self.Qualities;
        var inHand = SelfEquipJudge.Worn(_state).Where(p => (p.Location & RoleHands.MainHand) != 0 && p.Guid != weapon.Guid).Select(p => p.Guid).ToList();
        var on = ImmutableArray.CreateBuilder<EnchantmentDesc>();
        on.AddRange(q.Enchantments.IsDefault ? [] : q.Enchantments.Where(e => !inHand.Contains(e.Caster)));
        if (weapon.Appraisal is { IsNotFound: false, Spells.IsDefaultOrEmpty: false })
        {
            OutfitSheet.AddOwn(on, InHand(weapon), q, new QualitiesSkills(q), SpellOf, swings: true, []);
        }

        return on.ToImmutable();
    }

    private static WornPiece InHand(GearCandidate weapon) => new(weapon.Guid, weapon.Name, weapon.ItemType, (uint)EquipMask.MeleeWeapon, 0, weapon.Appraisal);

    /// <summary>
    /// The seconds his best swing with <paramref name="weapon"/> takes to fell one of the ground's targets with stamina to spare, on average over their kinds; infinite when it can not fell one of them, null when it is not known.
    /// The enchantments are those of <see cref="Wielding"/>.
    /// </summary>
    public double? SecondsAKill(GearCandidate weapon) => Average(weapon, _kinds);

    /// <summary>As <see cref="SecondsAKill(GearCandidate)"/> on another ground: what the hands go by there.</summary>
    public double? SecondsAKill(GearCandidate weapon, HuntingGround there) => Average(weapon, KindsOf(there));

    /// <summary>The seconds one creature of class <paramref name="wcid"/> takes him, wherever it stands.</summary>
    public double? SecondsAKill(GearCandidate weapon, uint wcid) => BookOf(weapon)?.SecondsAKill(wcid);

    private double? Average(GearCandidate weapon, uint[] kinds) => kinds.Length > 0 && BookOf(weapon) is { } swings ? kinds.Average(swings.SecondsAKill) : null;

    private uint[] KindsOf(HuntingGround ground) => Known(ground.TargetWcids());

    private uint[] Known(IEnumerable<uint> creatures) => [.. creatures.Where(wcid => !SwingTarget.Of(wcid, _skills, []).IsBare)];

    private SwingBook? BookOf(GearCandidate weapon) =>
        _motions is { } motions && InHands(weapon) is { } him && SwingSheetLive.Of(him.Held, _state.Self.Qualities, him.On, him.Worn, _skills).Sheet is { } sheet
            ? SwingBook.For(sheet, _state.Policy.Swings.Margin, motions, _skills)
            : null;

    /// <summary>
    /// Him with <paramref name="weapon"/> in his hand in place of what it holds, his other gear as worn now: the weapon as read, the enchantments on him with the weapon's own, and what he wears. Null for one not appraised.
    /// </summary>
    internal (WeaponRead Held, ImmutableArray<EnchantmentDesc> On, IReadOnlyList<WornPiece> Worn)? InHands(GearCandidate weapon)
    {
        if (weapon.Appraisal is not { IsNotFound: false } shown)
        {
            return null;
        }

        var worn = SelfEquipJudge.Worn(_state).Where(p => (p.Location & RoleHands.MainHand) == 0).Append(InHand(weapon)).ToList();
        var stance = worn.Exists(p => (p.Location & (uint)EquipMask.Shield) != 0) ? CombatStances.SwordShieldCombat : CombatStances.SwordCombat;
        return (SwingSheetLive.Read(weapon.Name, shown, stance, weapon.Burden, _state.Self.Qualities.Enchantments), Wielding(weapon), worn);
    }

    /// <summary>
    /// The share of a blow from in front of him that passes <paramref name="shield"/>, on average over the damage types of the ground's creatures: ACE takes 200/3 over that and the shield's level, no more of it than his skill
    /// allows (<see cref="Vitals.SwingDefence.LevelOf(Appraisal, uint, ValueTuple{double, double}, bool, double)"/>). Null for one that shows no armour level.
    /// </summary>
    public double? Passes(GearCandidate shield)
    {
        if (shield.Appraisal is not { IsNotFound: false, ArmorLevel: not null } shown)
        {
            return null;
        }

        var most = Vitals.SwingDefence.Most(_state.Self.Qualities, _state.Self.Qualities.Enchantments);
        return _types.Average(type => ArmorReport.ArmorMod / (ArmorReport.ArmorMod + Math.Max(0, Vitals.SwingDefence.LevelOf(shown, type, (0, 0), bare: false, most))));
    }

    /// <summary>How many lines <paramref name="item"/> casts on him while it is worn.</summary>
    public int LinesOf(GearCandidate item)
    {
        var q = _state.Self.Qualities;
        if (WearScore.LitOn(q, item.Guid))
        {
            return q.Enchantments.Count(e => e.Caster == item.Guid);
        }

        var on = ImmutableArray.CreateBuilder<EnchantmentDesc>();
        if (item.Appraisal is { IsNotFound: false, Spells.IsDefaultOrEmpty: false })
        {
            OutfitSheet.AddOwn(on, new WornPiece(item.Guid, item.Name, item.ItemType, item.ValidLocations, 0, item.Appraisal), q, new QualitiesSkills(q), SpellOf, swings: true, []);
        }

        return on.Count;
    }

    /// <summary>
    /// The points his raw <paramref name="skill"/> gains in the next <paramref name="levels"/> levels while the skill and the two attributes under it each get the share of his experience they have had so far. Null when his experience
    /// or the XpTable is not known.
    /// </summary>
    public int? PointsAhead(uint skill, int levels)
    {
        var q = _state.Self.Qualities;
        if (Table is not { } table || q.TotalExperience <= 0 || RoleHands.FormulaOf(skill) is not var (formula, _) || !q.TryGetSkill(skill, out var own)
            || !q.TryGetAttribute(formula.Attribute1, out var first) || !q.TryGetAttribute(formula.Attribute2, out var second))
        {
            return null;
        }

        var level = Math.Clamp(q.Level, 1, table.LevelCap);
        var more = table.CharacterLevelXpList[Math.Min(level + levels, table.LevelCap)] - table.CharacterLevelXpList[level];
        var ranks = Gains(own.Experience, own.Ranks, own.AdvancementClass >= SkillRules.SpecializedClass ? table.SpecializedSkillXpList : table.TrainedSkillXpList);
        return formula.TryCalculate(first.Start + first.Ranks, second.Start + second.Ranks, out var now)
            && formula.TryCalculate(first.Start + first.Ranks + Gains(first.Experience, first.Ranks, table.AttributeXpList), second.Start + second.Ranks + Gains(second.Experience, second.Ranks, table.AttributeXpList), out var then)
            ? (int)(ranks + then - now)
            : null;

        uint Gains(uint spent, uint had, IReadOnlyList<uint> list)
        {
            var (goal, rank) = (spent * (1 + (more / (double)q.TotalExperience)), (int)had);
            while (rank + 1 < list.Count && list[rank + 1] <= goal)
            {
                rank++;
            }

            return (uint)rank - had;
        }
    }

    private XpTableData? Table => OutfitScoreDesk.For(_state).Rating?.Tables is { Tables.Experience: { } made } ? made : _dats is { } dats ? Experience.GetValue(dats, XpTableData.Load) : null;

    // the rating's tables when the run made them; else the dats' own, read once
    private SpellInfo? SpellOf(uint id) =>
        OutfitScoreDesk.For(_state).Rating?.Tables is { } made ? made.Tables.Spell(id) : _dats is { } dats ? Spells.GetValue(dats, SpellTableData.Load).Spells.GetValueOrDefault(id) : null;
}
