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

/// <summary>
/// The <c>shared_fight_answers</c> setting's three rules, each across its three modes (docs/autopilot-rules.md): the Harm Other level (the strike and the drain read one rule), the left-alone attacker's release and the answer to a blocked shot.
/// Scripted: no drawn luck, no wait.
/// </summary>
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

    /// <summary>
    /// F-0140: her book holds Harm Other V to VII, the pack pays for V and VI and not VII's scarab, and VII reaches the chance bar. Off: the strike casts VII (it has no components floor) and the drain VI (it has); report: both as today, and one line
    /// each names the shared answer; on: both VI, the top level she can cast and holds the components for.
    /// </summary>
    [Theory]
    [InlineData(SharedFightAnswersMode.Off, "Harm Other VII", "Harm Other VI", 0)]
    [InlineData(SharedFightAnswersMode.Report, "Harm Other VII", "Harm Other VI", 1)]
    [InlineData(SharedFightAnswersMode.On, "Harm Other VI", "Harm Other VI", 0)]
    public void The_Harm_Other_level_is_one_rule_for_the_strike_and_the_drain(SharedFightAnswersMode mode, string strike, string drain, int strikeLines)
    {
        var q = Her();
        Assert.True(GearCasts.TryCurrentSkill(q, MageTemplate.LifeMagic, out var life, out _));
        Assert.True(GearCasts.Chance(life, 325) >= Bar, "VII reaches the bar, so only the components keep it back");
        var held = Pack(1175, 1176);
        var floor = mode == SharedFightAnswersMode.Off ? null : WarBoltPick.ComponentFloor(held, null);

        var lines = new List<string>();
        var said = new HashSet<string>();
        for (var again = 0; again < 2; again++) // asked twice: a difference is said once
        {
            var pick = WarBoltPick.HarmOtherByMode(mode, floor, f =>
            {
                var p = LifeStrike.Choose(HarmTable, _ => true, new HashSet<uint>(), life, 300, Bar, KindNumbers.Of(2610), 8, 50, out var why, f);
                return (p, why);
            }, lines.Add, said, out _);
            Assert.Equal(strike, pick?.Spell.Name);
        }

        Assert.Equal(strikeLines, lines.Count);
        Assert.All(lines, line => Assert.Contains("Harm Other VII", line, StringComparison.Ordinal));

        var book = new Spellbook { IsKnown = true };
        foreach (var id in HarmTable.Keys)
        {
            book.Learn(id);
        }

        var drainLines = new List<string>();
        var rule = new FightDrain(HarmTable, NullLogSink.Instance, 50, 75);
        rule.FillHarm(q, book, held, Bar, null, mode, drainLines.Add);
        rule.FillHarm(q, book, held, Bar, null, mode, drainLines.Add);
        Assert.Equal(mode == SharedFightAnswersMode.On ? drain : "Harm Other VI", rule.Harm?.Name); // the drain's own rule already holds the floor: report and off leave it as it was
        Assert.Empty(drainLines); // the two agree: nothing to say
    }

    /// <summary>F-0166: the answers to a blocked shot. Off and report keep each fight's own; on gives every fight the step to a clear spot. The quest's hunt read has no answer of its own: it hands its creature to the fight-back.</summary>
    [Theory]
    [InlineData(SharedFightAnswersMode.Off, "StepThenLife", "WallStayThenDrop", "WalkOnceThenDrop", "WalkOnceThenDrop")]
    [InlineData(SharedFightAnswersMode.Report, "StepThenLife", "WallStayThenDrop", "WalkOnceThenDrop", "WalkOnceThenDrop")]
    [InlineData(SharedFightAnswersMode.On, "StepToClearSpot", "StepToClearSpot", "StepToClearSpot", "StepToClearSpot")]
    public void A_blocked_shot_is_answered_by_the_mode(SharedFightAnswersMode mode, string fightBack, string ground, string kill, string seek)
    {
        var blocked = new ShotVerdict(ShotAnswer.Blocked, "wall");
        var answers = new[] { fightBack, ground, kill, seek };
        var fights = new[] { Skirmish.ShotFight.FightBack, Skirmish.ShotFight.GroundFight, Skirmish.ShotFight.QuestKill, Skirmish.ShotFight.QuestSeek };
        for (var i = 0; i < fights.Length; i++)
        {
            Assert.Equal(Enum.Parse<Skirmish.ShotMove>(answers[i]), Skirmish.AnswerShot(blocked, fights[i], mode));
            Assert.Equal(Skirmish.ShotMove.Cast, Skirmish.AnswerShot(new ShotVerdict(ShotAnswer.Clear, "open"), fights[i], mode));
        }
    }

    private sealed record Left(string Name, bool ForRange);

    /// <summary>
    /// F-0164: a notice from "Male Tusker" with two of them left for range, 1 in reach, 2 in reach too. Which she can tell attacked (in reach and facing her) decides: one of them, both, or neither.
    /// Off releases both of that name; report does too and says so once; on releases the one she can tell, and both when she can tell none or both.
    /// </summary>
    [Theory]
    [InlineData(SharedFightAnswersMode.Off, true, false, "1,2", 0)]
    [InlineData(SharedFightAnswersMode.Report, true, false, "1,2", 1)]
    [InlineData(SharedFightAnswersMode.On, true, false, "1", 0)]
    [InlineData(SharedFightAnswersMode.On, false, true, "2", 0)]
    [InlineData(SharedFightAnswersMode.On, false, false, "1,2", 0)] // she cannot tell which: every one of the kind
    [InlineData(SharedFightAnswersMode.On, true, true, "1,2", 0)]
    [InlineData(SharedFightAnswersMode.Report, false, false, "1,2", 0)]
    public void A_left_creature_is_released_only_when_she_can_tell_it_attacked(SharedFightAnswersMode mode, bool oneFaces, bool twoFaces, string released, int lines)
    {
        var left = new Dictionary<uint, Left> { [1] = new("Male Tusker", true), [2] = new("Male Tusker", true), [3] = new("Drudge", true) };
        var told = new List<uint>();
        var said = new List<string>();
        var facing = new HashSet<uint>();
        if (oneFaces) { facing.Add(1); }
        if (twoFaces) { facing.Add(2); }

        LeftRelease.Release(left, [], record => (record.ForRange, record.Name == "Male Tusker", 10.0), _ => 4.0, (guid, _) => told.Add(guid),
            mode == SharedFightAnswersMode.Off ? null : new SharedRelease<Left>(mode, record => record.Name, facing.Contains, said.Add));
        Assert.Equal(released, string.Join(",", told.Order()));
        Assert.Equal(lines, said.Count);
        Assert.Equal(3 - told.Count, left.Count);
    }

    /// <summary>A creature whose place is not read cannot be told to be in reach, so a kind-mate she can tell is released alone.</summary>
    [Fact]
    public void A_creature_whose_place_is_not_read_is_not_one_she_can_tell()
    {
        var left = new Dictionary<uint, Left> { [1] = new("Male Tusker", true), [2] = new("Male Tusker", true) };
        var told = new List<uint>();
        LeftRelease.Release(left, [], record => (record.ForRange, true, 10.0), guid => guid == 1 ? double.NaN : 4.0, (guid, _) => told.Add(guid),
            new SharedRelease<Left>(SharedFightAnswersMode.On, record => record.Name, _ => true, null));
        Assert.Equal([2u], told); // 1 is unread and 2 faces her in reach: only 2 can be told
        Assert.Equal([1u], left.Keys);
    }

    /// <summary>F-0164: "attacked again" is the time of the last attack under on, in the walk and the quest step alike; the walk's count stands under off and report, and report says where the two differ.</summary>
    [Theory]
    [InlineData(SharedFightAnswersMode.Off, true, false, true)]
    [InlineData(SharedFightAnswersMode.Report, true, false, true)]
    [InlineData(SharedFightAnswersMode.On, true, false, false)]
    [InlineData(SharedFightAnswersMode.On, false, true, true)]
    [InlineData(SharedFightAnswersMode.Off, true, true, true)]
    public void Attacked_again_is_the_time_of_the_last_attack(SharedFightAnswersMode mode, bool byCount, bool byTime, bool expected)
    {
        Assert.Equal(expected, LeftRelease.AttackedAgain(mode, byCount, byTime, today: true, out var differ));
        Assert.Equal(byCount != byTime, differ);
        Assert.Equal(byTime, LeftRelease.AttackedAgain(mode, byCount, byTime, today: false, out _)); // the quest step already reads the time
    }
}
