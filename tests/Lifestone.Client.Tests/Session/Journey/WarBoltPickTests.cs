using DatReaderWriter.Enums;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.Magic;
using Lifestone.Data.World;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The one bolt pick of the walk's fight-backs and the quest steps' kills (<see cref="WarBoltPick.Choose"/>): the highest power whose chance on the War Magic skill reaches the chance, else the lowest; ties to the lower id; only the War
/// Magic projectiles the book knows and the table holds; none is null. The chance is the fight's (<see cref="WarBoltPick.FightChance"/>), so the walk casts the level the ground fight casts.
/// </summary>
public sealed class WarBoltPickTests
{
    /// <summary>The chance the rule's rows are judged at: an input of these tests, not a game number (every caller passes <see cref="WarBoltPick.FightChance"/>).</summary>
    private const double Floor = 0.5;

    private static SpellInfo Bolt(uint id, uint power, MagicSchool school = MagicSchool.WarMagic, SpellType meta = SpellType.Projectile) =>
        WorldActionRig.Spell(id, meta) with { Name = "Bolt " + id, School = school, Power = power };

    private static Dictionary<uint, SpellInfo> Table(params SpellInfo[] spells) => spells.ToDictionary(s => s.Id);

    private static readonly Dictionary<uint, SpellInfo> Line = Table(Bolt(101, 1), Bolt(102, 50), Bolt(103, 100), Bolt(104, 150));

    [Fact]
    public void The_highest_power_whose_chance_reaches_the_floor_is_picked()
    {
        Assert.True(GearCasts.Chance(120, 100) >= 0.5); // the rule's inputs: level 3 passes on 120, level 4 does not
        Assert.True(GearCasts.Chance(120, 150) < 0.5);
        var pick = WarBoltPick.Choose(Line, [101, 102, 103, 104], 120, Floor, out var why);
        Assert.Equal(103u, pick?.Id);
        Assert.StartsWith("power 100, chance ", why, StringComparison.Ordinal);
        Assert.EndsWith(" on War Magic 120", why, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_known_war_projectiles_in_the_table_count()
    {
        var table = Table(Bolt(101, 1), Bolt(103, 100), Bolt(201, 300, MagicSchool.LifeMagic), Bolt(202, 300, meta: SpellType.Enchantment));
        var pick = WarBoltPick.Choose(table, [101, 201, 202, 999], 400, Floor, out _); // 103 is not known, 999 is in no table
        Assert.Equal(101u, pick?.Id);
    }

    [Fact]
    public void Equal_powers_go_to_the_lower_id_both_for_the_best_and_for_the_lowest()
    {
        var table = Table(Bolt(310, 100), Bolt(300, 100), Bolt(320, 100));
        Assert.Equal(300u, WarBoltPick.Choose(table, [320, 310, 300], 200, 0.5, out _)?.Id); // all reach the floor
        Assert.Equal(300u, WarBoltPick.Choose(table, [320, 310, 300], 10, 0.5, out var why)?.Id); // none does: the lowest
        Assert.StartsWith("the lowest power: no bolt reaches 0.50", why, StringComparison.Ordinal);
    }

    [Fact]
    public void A_book_with_no_war_projectile_picks_nothing()
    {
        var table = Table(Bolt(201, 50, MagicSchool.LifeMagic));
        Assert.Null(WarBoltPick.Choose(table, [201], 300, 0.5, out var why));
        Assert.Equal("none", why);
        Assert.Null(WarBoltPick.Choose(Line, [], 300, 0.5, out _));
    }

    [Fact]
    public void A_zero_skill_reaches_no_chance_and_takes_the_lowest_power()
    {
        Assert.Equal(0.0, GearCasts.Chance(0, 1)); // ACE: a skill of 0 never passes the pre-check
        var pick = WarBoltPick.Choose(Line, [104, 103, 102, 101], 0, Floor, out var why);
        Assert.Equal(101u, pick?.Id);
        Assert.Equal("the lowest power: no bolt reaches 0.50 on War Magic 0", why);
    }

    [Fact]
    public void An_unread_skill_takes_the_lowest_power_and_says_so()
    {
        var pick = WarBoltPick.Choose(Line, [104, 102], null, Floor, out var why);
        Assert.Equal(102u, pick?.Id);
        Assert.Equal("the lowest power: the War Magic skill is not read", why);
    }

    /// <summary>
    /// One bolt level for every fight. Run r6 (<c>cache/m6/sprint/run-fresh-m6r6/one-window.log</c>): at 2026-12-07T19:05:17.535Z the ground fight's ladder line read "live=6 skill=304 chance=0.9777 plan_chance=0.95", and from 19:06:27Z to
    /// 19:08:04Z the walk's fight-back, at its own floor of 0.5, cast Ilservian's Flame: 26 tries, 14 fizzles. Each row: her War Magic, the chance the job states (null: none, the den's), and the level of the Flame Bolt line both fights
    /// cast. The walk's pick (<see cref="Skirmish.BoltFor"/>) is the ground fight's (<see cref="FightScenario.ChooseLevel(uint, Spellbook?, double, out string, int)"/> at the chance it casts at).
    /// </summary>
    [Fact]
    public void The_walks_fight_back_casts_the_level_the_ground_fight_casts()
    {
        var line = ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells;
        var (vi, vii) = (line[5], line[6]); // Flame Bolt VI and Ilservian's Flame (Flame Bolt VII)
        var table = Table(Bolt(vi.Id, vi.Power) with { Name = vi.Name }, Bolt(vii.Id, vii.Power) with { Name = vii.Name });
        var ladder = LadderLoader.WarMage.PlanCastChance;
        Assert.InRange(GearCasts.Chance(304, vii.Power), Floor, ladder); // the r6 case: Ilservian's Flame passes 0.5 on 304 and not the fight's chance
        foreach (var (war, stated, level) in new (uint War, double? Stated, int Level)[] { (304, ladder, 5), (304, null, 5), (400, ladder, 6) })
        {
            var rig = new WorldActionRig();
            var state = rig.H.State;
            var q = state.Self.Qualities;
            q.IsKnown = true;
            q.Attributes[MageTemplate.Focus] = new AttributeDesc(MageTemplate.Focus, 0, 100, 0);
            q.Attributes[MageTemplate.Self] = new AttributeDesc(MageTemplate.Self, 0, 100, 0);
            q.Skills[MageTemplate.WarMagic] = new SkillDesc(MageTemplate.WarMagic, (ushort)(war - 60), 1, 3u, 0, 10u, 0, 0); // specialised: 400 at 340 ranks, as ArmoryLadderTests' climber
            Assert.True(GearCasts.TryCurrentSkill(q, MageTemplate.WarMagic, out var skill, out _));
            Assert.Equal(war, skill);
            state.Self.Spellbook.IsKnown = true;
            state.Self.Spellbook.Learn(vi.Id);
            state.Self.Spellbook.Learn(vii.Id);
            if (stated is { } chance)
            {
                Wardrobe.For(state).StateKeepCastChance(chance, "the test's level up job");
            }

            var fight = FightScenario.ChooseLevel(war, state.Self.Spellbook, stated ?? BuffOptions.DefaultCastChance, out _);
            Assert.Equal(level, fight);
            var context = new JourneyContext { Character = MageTemplate.ClimberName, Account = "test", Log = NullLogSink.Instance, Travel = new PlaceTravel(), Spells = table };
            var walk = new Skirmish(new PickHost(new FightManaTests.View(rig), context)).BoltFor(0, out var why, out _);
            Assert.True(line[fight].Id == walk?.Id, $"War Magic {war}, stated {stated}: the walk picked {walk?.Name} ({why}), the fight {line[fight].Name}");
        }
    }

    /// <summary>A skirmish's host that lends only the session and the context: what the bolt pick reads.</summary>
    private sealed class PickHost(IGameSessionView session, JourneyContext context) : ISkirmishHost
    {
        public IGameSessionView Session => session;

        public JourneyContext Context => context;

        public AttackWatch? Watch => null;

        public LegKindRead Kinds => throw new NotSupportedException();

        public bool OnTheRun => false;

        public bool RetreatIsDue => false;

        public void Log(string text)
        {
        }

        public IEnumerable<ActionHandle?> Until(Func<bool> done, double max) => throw new NotSupportedException();

        public IEnumerable<ActionHandle?> Cast(uint spell, uint target, TravelLeg.CastResult result) => throw new NotSupportedException();

        public uint RefusalSince(int mark) => throw new NotSupportedException();

        public IEnumerable<ActionHandle?> MagicNow() => throw new NotSupportedException();

        public IEnumerable<ActionHandle?> PeaceNow() => throw new NotSupportedException();

        public void Fail(string name, string detail) => throw new NotSupportedException();

        public CellFrame? WhereSheStands() => throw new NotSupportedException();

        public bool NextAttacker(out uint guid, out string name, out double metres) => throw new NotSupportedException();

        public void Leave(uint guid, string name, bool forRange, string why, double reach) => throw new NotSupportedException();

        public string NewTarget(uint guid, string name) => throw new NotSupportedException();

        public string LastAttackWord() => throw new NotSupportedException();

        public string EndWhy(bool onTheRun) => throw new NotSupportedException();

        public string? RunPastAgain() => throw new NotSupportedException();

        public void RetreatDue(string why, string detail) => throw new NotSupportedException();

        public string? HealthUnderLine(out string health) => throw new NotSupportedException();

        public void Counted(SkirmishTally what, double netted = 0) => throw new NotSupportedException();

        public string? GivesUp() => throw new NotSupportedException();
    }

    // ------------------------------------------------------------------------------------------------ M6 6 R1F: the castable pick (the pack's components, ACE's refusals)

    /// <summary>A bolt of power <paramref name="power"/> whose base formula is the one scarab <paramref name="scarab"/> (component id 1 Lead to 5 Gold).</summary>
    private static SpellInfo Scarabbed(uint id, uint power, uint scarab) => Bolt(id, power) with { Formula = [scarab, 0, 0, 0, 0, 0, 0, 0] };

    /// <summary>A pack (by weenie class) that pays for each of <paramref name="paid"/> on the foci formula, and the War Magic focus.</summary>
    private static Dictionary<uint, int> PackFor(params SpellInfo[] paid)
    {
        var held = new Dictionary<uint, int> { [LevelFloor.FocusOf(MagicSchool.WarMagic)] = 1 };
        foreach (var info in paid)
        {
            foreach (var (component, n) in GearKit.FociFormulaCounts(info.Formula))
            {
                Assert.True(Lifestone.Data.Magic.ComponentWeenies.TryGetByComponent(component, out var weenie));
                held[weenie.Wcid] = Math.Max(held.GetValueOrDefault(weenie.Wcid), n);
            }
        }

        return held;
    }

    private static readonly Dictionary<uint, SpellInfo> Scarabs = Table(Scarabbed(81, 50, 1), Scarabbed(82, 100, 3), Scarabbed(83, 150, 4));

    /// <summary>M6 6 R1F (live round 1: Flame Bolt IV refused 0x0400 four times): the pack's check before drops a bolt it is short of, the rule picks among the rest, and the line names what was skipped.</summary>
    [Fact]
    public void A_bolt_the_pack_is_short_of_is_skipped_and_named_and_the_rule_picks_among_the_rest_R1F()
    {
        var pack = PackFor(Scarabs[81], Scarabs[82]); // Lead and Copper Scarabs, no Silver
        var pick = WarBoltPick.ChooseCastable(Scarabs, [81, 82, 83], 400, Floor, pack, null, new HashSet<uint>(), out var why, out var lack);
        Assert.Equal(82u, pick?.Id); // 83 would be the pick on 400: its Silver Scarab is not held
        Assert.Equal(BoltLack.None, lack);
        Assert.Contains("skipped: Bolt 83 needs Silver Scarab 688, which the pack does not hold", why, StringComparison.Ordinal);
        Assert.DoesNotContain("not judged", why, StringComparison.Ordinal);
    }

    /// <summary>M6 6 R1F: a bolt ACE refused for a component on this leg is dropped (the next pick follows); every bolt refused or short is <see cref="BoltLack.NoComponents"/>, a book without a bolt stays <see cref="BoltLack.NoWarSpell"/>.</summary>
    [Fact]
    public void A_refused_bolt_is_dropped_and_none_left_is_no_components_not_no_war_spell_R1F()
    {
        var refused = new HashSet<uint> { 83 };
        Assert.Equal(82u, WarBoltPick.ChooseCastable(Scarabs, [81, 82, 83], 400, 0.5, null, null, refused, out var why, out _)?.Id);
        Assert.Contains("skipped: Bolt 83 was refused for a missing component on this leg", why, StringComparison.Ordinal);

        refused.UnionWith([81, 82]);
        Assert.Null(WarBoltPick.ChooseCastable(Scarabs, [81, 82, 83], 400, 0.5, null, null, refused, out why, out var lack));
        Assert.Equal(BoltLack.NoComponents, lack);
        Assert.StartsWith("no-components: Bolt 81 was refused", why, StringComparison.Ordinal);

        Assert.Null(WarBoltPick.ChooseCastable(Scarabs, [81, 82], 400, 0.5, PackFor(), null, new HashSet<uint>(), out why, out lack)); // the pack holds the focus and no scarab
        Assert.Equal(BoltLack.NoComponents, lack);
        Assert.Contains("Bolt 81 needs Lead Scarab 691, which the pack does not hold", why, StringComparison.Ordinal);

        Assert.Null(WarBoltPick.ChooseCastable(Table(Bolt(201, 50, MagicSchool.LifeMagic)), [201], 400, 0.5, null, null, refused, out why, out lack));
        Assert.Equal((BoltLack.NoWarSpell, "none"), (lack, why));
    }

    /// <summary>M6 6 R1F: a pack that cannot be judged (null: not read, not settled, or no focus and no account name) is not guessed at: the pick is <see cref="WarBoltPick.Choose"/>'s and the line says the components were not judged.</summary>
    [Fact]
    public void An_unjudged_pack_keeps_the_plain_pick_and_says_so_R1F()
    {
        var pick = WarBoltPick.ChooseCastable(Scarabs, [81, 82, 83], 400, 0.5, null, null, new HashSet<uint>(), out var why, out var lack);
        Assert.Equal(WarBoltPick.Choose(Scarabs, [81, 82, 83], 400, 0.5, out var plain)?.Id, pick?.Id);
        Assert.Equal(BoltLack.None, lack);
        Assert.StartsWith(plain, why, StringComparison.Ordinal);
        Assert.EndsWith("the pack's components not judged before the cast (the pack is not read or settled, or it holds no War Magic focus and no account name is given)", why, StringComparison.Ordinal);
    }

    /// <summary>
    /// The one level rule (<see cref="WarBoltPick.TopLevel"/>) in each caller's mode: a cap, <see cref="WarBoltPick.NoCap"/>, the usable filter, the bar, a <c>fits</c> test after the bar, and what no level reaching the bar answers
    /// (-1; <see cref="WarBoltPick.Choose"/> casts the lowest power). Then <see cref="LifeStrike.Choose"/>'s picks and why text, which are the rows' answers from before it asked the rule.
    /// </summary>
    [Fact]
    public void The_level_rule_answers_each_callers_mode()
    {
        uint[] ids = [1, 2, 3, 4, 5];
        var table = ids.ToDictionary(i => i, i => Bolt(i, i * 50));
        SpellInfo? All(uint id) => table[id];
        Assert.True(WarBoltPick.Reaches(120, 100, Floor) && !WarBoltPick.Reaches(120, 150, Floor));
        Assert.True(WarBoltPick.Reaches(400, 250, Floor));

        (string Row, int Cap, Func<uint, SpellInfo?> Usable, uint Skill, Func<SpellInfo, bool>? Fits, int Expected)[] rows =
        [
            ("the top level that reaches the bar", WarBoltPick.NoCap, All, 120, null, 1),
            ("a cap under the top", 1, All, 120, null, 0),
            ("a cap over the line is the line", 99, All, 400, null, 4),
            ("NoCap reaches the last level", WarBoltPick.NoCap, All, 400, null, 4),
            ("a cap of 3 at a skill that reaches all", 3, All, 400, null, 2),
            ("nothing usable", WarBoltPick.NoCap, _ => null, 400, null, -1),
            ("the usable filter drops the top passing level", WarBoltPick.NoCap, id => id == 2 ? null : table[id], 120, null, 0),
            ("every level under the bar", WarBoltPick.NoCap, All, 10, null, -1),
            ("fits fails after the bar", WarBoltPick.NoCap, All, 120, info => info.Power != 100, 0),
            ("fits never asked below the bar", WarBoltPick.NoCap, All, 10, _ => throw new InvalidOperationException("fits asked of a level under the bar"), -1),
        ];
        foreach (var (row, cap, usable, skill, fits, expected) in rows)
        {
            Assert.True(expected == WarBoltPick.TopLevel(ids, cap, usable, skill, Floor, fits), row);
        }

        var under = new List<uint>();
        Assert.Equal(1, WarBoltPick.TopLevel(ids, WarBoltPick.NoCap, All, 120, Floor, under: (info, _) => under.Add(info.Id)));
        Assert.Equal([5u, 4u, 3u], under); // the usable levels above the pick that miss the bar, top first

        // TopLevel answers -1 above; Choose casts the lowest power when none reaches the bar
        Assert.Equal(1u, WarBoltPick.Choose(table, ids, 10, Floor, out _)?.Id);

        var harm = new Dictionary<uint, SpellInfo>
        {
            [1175] = HarmOther(1175, "Harm Other V", 225, 20f),
            [1176] = HarmOther(1176, "Harm Other VI", 275, 20f),
            [2070] = HarmOther(2070, "Harm Other VII", 325, 10f),
        };
        var zefir = KindNumbers.Of(2610);
        string Pick(uint skill, double bar, double metres, params uint[] refused) =>
            LifeStrike.Choose(harm, _ => true, refused.ToHashSet(), skill, 300, bar, zefir, metres, 50, out var why) is { } pick ? $"{pick.Spell.Id}: {why}" : "none: " + why;

        const uint mid = 275; // her Life Magic: VII (power 325) casts at 0.03, VI (power 275) reaches the bar
        Assert.True(GearCasts.Chance(mid, 325) < Floor && GearCasts.Chance(mid, 275) >= Floor);

        // Each answer below was produced by LifeStrike.Choose before it asked the level rule: the highest known level, a refusal, the bar, then the range.
        Assert.Equal("2070: Harm Other VII (2070): lands 0.990 (Life Magic 390 against Magic Defense 46), takes 42 to 79 x resistance 1, 49.5 expected of its 50 health; no projectile, so no wall stops it", Pick(390, 0.5, 8.7));
        Assert.Equal("1176: Harm Other VI (1176): lands 1.000 (Life Magic 390 against Magic Defense 46), takes 33 to 63 x resistance 1, 48 expected of its 50 health; no projectile, so no wall stops it; skipped: Harm Other VII was refused on this leg", Pick(390, 0.5, 8.7, 2070));
        Assert.Equal("none: no Harm Other level can be cast at it: Harm Other VII was refused on this leg; Harm Other VI was refused on this leg; Harm Other V was refused on this leg", Pick(390, 0.5, 8.7, 2070, 1176, 1175));
        Assert.Equal("1176: Harm Other VI (1176): lands 0.499 (Life Magic 275 against Magic Defense 46), takes 33 to 63 x resistance 1, 24 expected of its 50 health; no projectile, so no wall stops it; skipped: Harm Other VII casts at 0.03 on Life Magic 275", Pick(mid, 0.5, 8.7));
        Assert.Equal("1176: Harm Other VI (1176): lands 1.000 (Life Magic 390 against Magic Defense 46), takes 33 to 63 x resistance 1, 48 expected of its 50 health; no projectile, so no wall stops it; skipped: Harm Other VII reaches 10 m, the target stands 15 m off", Pick(390, 0.5, 15));
        Assert.Equal("none: no Harm Other level can be cast at it: Harm Other VII casts at 0.00 on Life Magic 10; Harm Other VI casts at 0.00 on Life Magic 10; Harm Other V casts at 0.00 on Life Magic 10", Pick(10, 0.5, 8.7));
    }

    private static SpellInfo HarmOther(uint id, string name, uint power, float range) =>
        WorldActionRig.Spell(id, SpellType.Boost) with { Name = name, School = MagicSchool.LifeMagic, Power = power, BaseMana = 30, BaseRangeConstant = range, BaseRangeMod = 0f };
}
