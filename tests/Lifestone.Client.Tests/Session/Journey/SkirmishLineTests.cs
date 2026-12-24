using System.Numerics;
using Lifestone.Client.Navigation;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Client.World;
using Lifestone.Data.Animation;
using Lifestone.Data.World;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The line before a bolt (<c>Skirmish.Line.cs</c>, docs/session.md section 215): the spot search alone, then the skirmish on a quest walk over the stand-in ACE (<see cref="QuestRig"/>): blocked, she steps once for a line and
/// bolts from there; with no spot, or blocked again after the step, no bolt is paid for.
/// </summary>
public sealed class SkirmishLineTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_shot_through_the_temple_shaft_or_a_timeout_must_wait_for_landing(bool clear)
    {
        var rig = new QuestRig();
        rig.Travel.RunningSteps = _ => 5;
        rig.Travel.CommittedSteps = 2;
        var to = new TeleportDestination("landing", [], new WorldLocation("landing",
            new CellPosition(0x5D480100, new Vector3(0.24f, -54.38f, 0.01f)), true, 0), "Temple of Forgetfulness");
        var result = new LineStepResult();
        var reads = 0;
        using var walk = Skirmish.WalkForLine(rig.Session, rig.Travel, _ => { }, to, "Obsidian Golem",
            clear ? 5 : -1, result, () => { reads++; return clear; }).GetEnumerator();
        Assert.True(walk.MoveNext());
        Assert.True(Assert.Single(rig.Travel.Requests).WalkOnly);
        Assert.True(walk.MoveNext());
        Assert.Equal(0, reads);
        Assert.False(walk.MoveNext());
        Assert.Equal(1, reads);
        if (clear) Assert.Null(result.Failure);
        else Assert.Contains("bound", result.Failure, StringComparison.Ordinal);
    }

    [Fact]
    public void Both_walk_hosts_use_the_cap_only_while_distance_is_unknown()
    {
        var figures = OwnerFigures.Defaults with { FightBackCap = 2 };
        Assert.False(Skirmish.OnWalk(figures, [], null, null, 1).Retreat);
        Assert.True(Skirmish.OnWalk(figures, [], null, null, 2).Retreat);
        Assert.False(Skirmish.OnWalk(figures, [], 100, null, 2).Retreat);
    }

    private const uint Npc = 0x7F68200D;
    private const uint Reaver = 0x80001950;
    private const string ReaverName = "Jungle Reaver";
    private const uint Outdoor = 0xA9B40019;

    private static QuestPlace Room => new(QuestRig.HomeCell, new Vector3(89, 12, 94), "her room");

    private static QuestThing Brighteyes => new(22642, "Brighteyes, the Tailor");

    private static readonly ShotVerdict Blocked = new(ShotAnswer.Blocked, "a hill");

    private static readonly ShotVerdict Clear = new(ShotAnswer.Clear, "open air");

    private static CellFrame At(float x, float y) => new(Outdoor, new AcFrame(new Vector3(x, y, 50), Quaternion.Identity));

    /// <summary>
    /// The search: nearest ring first, in the order of the directions; a point with no ground, one beyond the range of the target and one the line test blocks are passed over; none left names the counts.
    /// Her feet at (100, 100), the target 20 m east.
    /// </summary>
    [Theory]
    [InlineData("all clear", 30, 103, 100)] // the first point of the nearest ring: 3 m east
    [InlineData("east blocked", 30, 100, 103)] // the next direction on the same ring: 3 m at 45 degrees is (102.1, 102.1); at 90, (100, 103); the first one clear is taken
    [InlineData("in range only", 14, 106, 100)] // 14 m from the target: 3 m east stands 17 m off, 6 m east 14 m
    [InlineData("no ground near", 30, 106, 100)] // the 3 m ring has no ground
    [InlineData("none", 30, float.NaN, float.NaN)]
    public void The_spot_search_takes_the_nearest_ring_first(string setUp, double range, float x, float y)
    {
        var here = At(100, 100);
        var target = At(120, 100);
        CellFrame? Ground(CellFrame from, Vector2 step) =>
            setUp == "no ground near" && step.Length() < 4 ? null : At(from.Frame.Origin.X + step.X, from.Frame.Origin.Y + step.Y);
        bool Line(CellFrame spot, CellFrame it) => setUp switch
        {
            "none" => false,
            "east blocked" => spot.Frame.Origin.Y > 102.5f,
            _ => true,
        };

        var spot = Skirmish.LineSpot(here, target, range, Ground, Line, out var why);

        if (float.IsNaN(x))
        {
            Assert.Null(spot);
            Assert.Contains("none of the 24 point(s) within 10 m of her has a clear line", why, StringComparison.Ordinal);
            return;
        }

        Assert.NotNull(spot);
        Assert.Equal(x, spot.Value.Frame.Origin.X, 1);
        Assert.Equal(y, spot.Value.Frame.Origin.Y, 1);
    }

    private static QuestRig Rig()
    {
        var rig = new QuestRig();
        rig.Npc(Npc, Brighteyes.Name, 22642, QuestRig.HomeCell, new Vector3(90, 12, 94));
        rig.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
        rig.CastAt = (_, target) => rig.Kill(target);
        rig.Travel.RunningSteps = r =>
        {
            if (r.Destination.Name != "her room" || rig.Travel.Requests.Count(q => q.Destination.Name == "her room") > 1)
            {
                return 0;
            }

            rig.Attacker(Reaver, ReaverName, 12f);
            return int.MaxValue;
        };

        return rig;
    }

    private static QuestRun GoRun(QuestRig rig) =>
        new(rig.Context(), QuestRig.Quest("test-go", new QuestDone(null, "never said", null), null, QuestRig.Step(0, QuestStepKind.Go, "to Brighteyes", place: Room, target: Brighteyes), QuestRig.Step(1, QuestStepKind.Talk, "her intro", target: Brighteyes)), JourneyPlans.FromHome, null, "0-0");

    private static int BoltsAtTheReaver(QuestRig rig) => rig.Events.Count(e => e.StartsWith("cast:", StringComparison.Ordinal) && e.EndsWith($"@{Reaver:X8}", StringComparison.Ordinal));

    private static int Steps(QuestRig rig) => rig.Travel.Requests.Count(r => r.Destination.Name == "a spot with a line");

    private static string Trace(QuestRig rig) => string.Join(" | ", rig.Lines("fight-back").Take(30));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_wall_between_selection_and_release_costs_no_bolt_even_when_the_caster_stands_still(bool coasting)
    {
        var rig = Rig();
        var shots = new ScriptedShots(true, Clear, Blocked, Clear);
        shots.OnFirst = () =>
        {
            if (!coasting)
            {
                return;
            }

            var at = rig.R.H.State.Self.Position!.Value;
            rig.After(0, () => rig.Put(at.CellId, at.Origin + new Vector3(0.3f, -0.9f, 0)));
        };
        rig.R.Api.UseShots(shots);
        rig.CastAt = (_, target) =>
        {
            Assert.Equal(1, Steps(rig));
            rig.Kill(target);
        };

        var (_, status) = rig.Run(GoRun(rig), dt: 0.05);

        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        Assert.Equal(1, BoltsAtTheReaver(rig));
    }

    [Theory]
    [InlineData(false, false, ShotAnswer.Blocked)]
    [InlineData(true, false, ShotAnswer.Clear)]
    [InlineData(false, true, ShotAnswer.NotChecked)]
    public void A_missing_projectile_setup_uses_world_geometry_except_at_contact(bool clear, bool touching, ShotAnswer expected)
    {
        var rig = Rig();
        rig.Creature(Reaver, ReaverName, 8f);
        var shots = new ScriptedShots(clear, new ShotVerdict(ShotAnswer.NotChecked, "no setup") { Touching = touching });
        var ledger = new ShotLedger(_ => { });
        var result = ledger.Before(shots, rig.Session, 1, Reaver, ReaverName);
        Assert.Equal(expected, result.Answer);
        Assert.Equal(expected == ShotAnswer.Blocked ? 1 : 0, ledger.ShotsBlocked);
    }

    /// <summary>Blocked where she stands, clear from a spot 3 m off: one step there, the line checked again, one bolt, and the walk goes on.</summary>
    [Fact]
    public void Blocked_where_she_stands_she_steps_to_a_spot_with_a_line_and_bolts_from_there()
    {
        var rig = Rig();
        rig.R.Api.UseShots(new ScriptedShots(clearFromASpot: true, Blocked, Clear));

        var (_, status) = rig.Run(GoRun(rig));

        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        Assert.Equal(1, Steps(rig));
        Assert.Single(rig.Lines($"fight-back: no clear line to '{ReaverName}' 0x{Reaver:X8} (a hill): she steps to 0x"));
        Assert.Single(rig.Lines("fight-back: the step for a line to 'Jungle Reaver' 0x80001950 arrived in"));
        Assert.Equal(1, BoltsAtTheReaver(rig));
        Assert.Empty(rig.Lines("the bolt is given up before it is paid for"));
    }

    /// <summary>
    /// Blocked and no spot round her has a line (the line test blocks every one): she walks toward it for a line; the walk ends with none, so no bolt is paid for and the bolt is given up for Life Magic, where before three bolts
    /// were paid into the hill first.
    /// </summary>
    [Fact]
    public void Blocked_with_no_spot_she_walks_toward_it_and_with_no_line_found_pays_for_no_bolt()
    {
        var rig = Rig();
        rig.R.Api.UseShots(new ScriptedShots(clearFromASpot: false, Blocked));

        rig.Run(GoRun(rig));

        Assert.Equal(1, Steps(rig));
        Assert.Equal(0, BoltsAtTheReaver(rig));
        Assert.Single(rig.Lines($"fight-back: no clear line to '{ReaverName}' 0x{Reaver:X8} (a hill) and no spot round her has one (none of the 24 point(s)"));
        Assert.Single(rig.Lines("and the walk toward it found no line in"));
        Assert.Single(rig.Lines("the bolt is given up before it is paid for, and Life Magic takes this cast"));
    }

    /// <summary>
    /// The smoldering stone's cave (r2, 2026-11-26 13:06:53 UTC): no spot within 10 m has a line, so she walks toward it, round the wall, and the walk stops where her bolt has one; she bolts from there and no Life Magic is cast.
    /// </summary>
    [Fact]
    public void Blocked_with_no_spot_she_walks_toward_it_until_the_line_clears_and_bolts()
    {
        var rig = Rig();
        var walk = rig.Travel.RunningSteps;
        rig.Travel.RunningSteps = r => r.Destination.Name == "a spot with a line" ? 5 : walk!(r);
        rig.R.Api.UseShots(new ScriptedShots(clearFromASpot: false, Blocked, Blocked, Clear));

        var (_, status) = rig.Run(GoRun(rig));

        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        Assert.Equal(1, Steps(rig));
        Assert.Single(rig.Lines($"fight-back: the walk toward '{ReaverName}' 0x{Reaver:X8} found a clear line in"));
        Assert.Equal(1, BoltsAtTheReaver(rig));
        Assert.Empty(rig.Lines("the bolt is given up before it is paid for"));
    }

    [Fact]
    public void A_blocked_walk_shot_tries_two_clear_spots_before_giving_up_the_bolt()
    {
        var rig = Rig();
        rig.R.Api.UseShots(new ScriptedShots(clearFromASpot: true, Blocked));
        rig.Run(GoRun(rig));
        Assert.Equal(2, Steps(rig));
        Assert.Equal(0, BoltsAtTheReaver(rig));
        Assert.Single(rig.Lines("and she has already stepped 2 times for a line to it in this fight-back: the bolt is given up before it is paid for"));
    }

    /// <summary>The check's answers in order (the last repeated); every spot is on the ground where it is asked, and its line is <paramref name="clearFromASpot"/>.</summary>
    private sealed class ScriptedShots(bool clearFromASpot, params ShotVerdict[] answers) : IShotCheck
    {
        private int _next;

        public Action? OnFirst { get; set; }

        public ShotVerdict Check(IGameSessionView session, uint spellId, uint target)
        {
            if (_next == 0)
            {
                OnFirst?.Invoke();
            }

            return answers[Math.Min(_next++, answers.Length - 1)];
        }

        public IReachWorld? ReachWorld(IGameSessionView session) => new Reach(clearFromASpot);

        public CellFrame? GroundAt(in CellFrame near, Vector2 offset) => new CellFrame(near.CellId, near.Frame with { Origin = near.Frame.Origin + new Vector3(offset, 0) });
    }

    private sealed class Reach(bool clear) : IReachWorld
    {
        public ShotBody Player => default;

        public bool Clear(in CellFrame caster, in CellFrame target, uint wcid) => clear;

        public bool Chases(in CellFrame from, in CellFrame to, uint wcid) => true;
    }
}
