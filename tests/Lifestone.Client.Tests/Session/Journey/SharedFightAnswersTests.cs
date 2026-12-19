using DatReaderWriter.Enums;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Journey;

public sealed class SharedFightAnswersTests
{
    private const double Bar = 0.5; // an input of the rows, not a game number

    private static SpellInfo Harm(uint id, string name, uint power, uint scarab) =>
        WorldActionRig.Spell(id, SpellType.Boost) with { Name = name, School = MagicSchool.LifeMagic, Power = power, BaseMana = 30, BaseRangeConstant = 20f, BaseRangeMod = 0f, Formula = [scarab, 0, 0, 0, 0, 0, 0, 0] };

    private static readonly Dictionary<uint, SpellInfo> HarmTable = new[]
    {
        Harm(1175, "Harm Other V", 225, 1),
        Harm(1176, "Harm Other VI", 275, 3),
        Harm(2070, "Harm Other VII", 325, 4),
    }.ToDictionary(s => s.Id);

    /// <summary>A pack (by weenie class) that pays for each of <paramref name="paid"/> on the foci formula, and the Life Magic focus.</summary>
    private static Dictionary<uint, int> Pack(params uint[] paid)
    {
        var held = new Dictionary<uint, int> { [LevelFloor.FocusOf(MagicSchool.LifeMagic)] = 1 };
        foreach (var id in paid)
        {
            foreach (var (component, n) in GearKit.FociFormulaCounts(HarmTable[id].Formula))
            {
                Assert.True(ComponentWeenies.TryGetByComponent(component, out var weenie));
                held[weenie.Wcid] = Math.Max(held.GetValueOrDefault(weenie.Wcid), n);
            }
        }

        return held;
    }

    private const uint Skill = 400;

    private static PlayerQualities Her()
    {
        var q = new PlayerQualities { IsKnown = true };
        q.Attributes[MageTemplate.Focus] = new AttributeDesc(MageTemplate.Focus, 0, 100, 0);
        q.Attributes[MageTemplate.Self] = new AttributeDesc(MageTemplate.Self, 0, 100, 0);
        q.Skills[MageTemplate.LifeMagic] = new SkillDesc(MageTemplate.LifeMagic, (ushort)(Skill - 60), 1, 3u, 0, 10u, 0, 0);
        return q;
    }

    [Fact]
    public void The_Harm_Other_level_is_one_rule_for_the_strike_and_the_drain()
    {
        var q = Her();
        Assert.True(GearCasts.TryCurrentSkill(q, MageTemplate.LifeMagic, out var life, out _));
        Assert.True(GearCasts.Chance(life, 325) >= Bar, "VII reaches the bar, so only the components keep it back");
        var held = Pack(1175, 1176);
        var floor = WarBoltPick.ComponentFloor(held, null);
        var pick = LifeStrike.Choose(HarmTable, _ => true, new HashSet<uint>(), life, 300, Bar, KindNumbers.Of(2610), 8, 50, out _, floor);
        Assert.Equal("Harm Other VI", pick?.Spell.Name);

        var book = new Spellbook { IsKnown = true };
        foreach (var id in HarmTable.Keys)
        {
            book.Learn(id);
        }

        var rule = new FightDrain(HarmTable, NullLogSink.Instance, 50, 75);
        rule.FillHarm(q, book, held, Bar);
        Assert.Equal(pick?.Spell.Id, rule.Harm?.Id);
    }

    [Theory]
    [InlineData(10, 3, false)]
    [InlineData(10, 4, true)]
    [InlineData(9, 4, false)]
    [InlineData(11, 1, true)]
    public void Only_a_fresh_attack_releases_an_attacker_even_in_the_same_frame(double when, int count, bool fresh) =>
        Assert.Equal(fresh, LeftRelease.AttackedAgain(10, 3, when, count));

    private sealed record Left(string Name, bool ForRange);

    [Theory]
    [InlineData(true, false, "1")]
    [InlineData(false, true, "2")]
    [InlineData(false, false, "1,2")]
    [InlineData(true, true, "1,2")]
    public void A_left_creature_is_released_only_when_she_can_tell_it_attacked(bool oneFaces, bool twoFaces, string released)
    {
        var left = new Dictionary<uint, Left> { [1] = new("Male Tusker", true), [2] = new("Male Tusker", true), [3] = new("Drudge", true) };
        var told = new List<uint>();
        var facing = new HashSet<uint>();
        if (oneFaces) { facing.Add(1); }
        if (twoFaces) { facing.Add(2); }

        LeftRelease.Release(left, [], record => (record.ForRange, record.Name == "Male Tusker", 10.0), _ => 4.0, (guid, _) => told.Add(guid),
            new SharedRelease<Left>(record => record.Name, facing.Contains));
        Assert.Equal(released, string.Join(",", told.Order()));
        Assert.Equal(3 - told.Count, left.Count);
    }

    /// <summary>A creature whose place is not read cannot be told to be in reach, so a kind-mate she can tell is released alone.</summary>
    [Fact]
    public void A_creature_whose_place_is_not_read_is_not_one_she_can_tell()
    {
        var left = new Dictionary<uint, Left> { [1] = new("Male Tusker", true), [2] = new("Male Tusker", true) };
        var told = new List<uint>();
        LeftRelease.Release(left, [], record => (record.ForRange, true, 10.0), guid => guid == 1 ? double.NaN : 4.0, (guid, _) => told.Add(guid),
            new SharedRelease<Left>(record => record.Name, _ => true));
        Assert.Equal([2u], told); // 1 is unread and 2 faces her in reach: only 2 can be told
        Assert.Equal([1u], left.Keys);
    }
}
