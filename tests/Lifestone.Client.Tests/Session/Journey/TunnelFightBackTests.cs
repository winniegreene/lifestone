using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Client.World;
using Lifestone.Data.World;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The walk's fight-back in a tunnel (docs/session.md sections 215 and 191): live sprint 18, the Crater Pathway 0x01A7, 22:13:32 to 22:17:44 UTC. Indoors no bolt is sent without a line, the server's own no-projectile end included; the
/// creatures still standing when a fight-back ends are bodies on the next plan; and the run past judges every creature of a kind on the same facts. Scripted over the stand-in ACE (<see cref="QuestRig"/>); nothing is drawn by luck.
/// </summary>
public sealed class TunnelFightBackTests
{
    private const uint Npc = 0x7F68200D;
    private const uint Wisp = 0x8000306A;
    private const string WispName = "Dark Wisp";

    /// <summary>An indoor cell of the Crater Pathway, where she stood through fight-back 8.</summary>
    private const uint Tunnel = 0x01A701A5;

    private static QuestPlace Room => new(QuestRig.HomeCell, new Vector3(89, 12, 94), "her room");

    private static QuestThing Brighteyes => new(22642, "Brighteyes, the Tailor");

    /// <summary>A quest walk that meets a Dark Wisp 12 m off in the tunnel; <paramref name="answer"/> is the shot check's every answer, and no bolt ever kills (the server ends each with no projectile, UseDone 0).</summary>
    private static QuestRig Rig(ShotAnswer answer)
    {
        var rig = new QuestRig();
        rig.Npc(Npc, Brighteyes.Name, 22642, QuestRig.HomeCell, new Vector3(90, 12, 94));
        rig.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
        rig.R.Api.UseShots(new Shots(new ShotVerdict(answer, answer switch
        {
            ShotAnswer.Blocked => "the tunnel's wall",
            ShotAnswer.NotChecked => "touching",
            _ => "open air",
        }) { Touching = answer == ShotAnswer.NotChecked }));
        rig.Travel.RunningSteps = r =>
        {
            if (r.Destination.Name != "her room" || rig.Travel.Requests.Count(q => q.Destination.Name == "her room") > 1)
            {
                return 0;
            }

            rig.Put(Tunnel, new Vector3(27.3f, -77.8f, 125.6f));
            rig.Attacker(Wisp, WispName, 12f, 1988);
            return int.MaxValue;
        };

        return rig;
    }

    private static QuestRun GoRun(QuestRig rig) =>
        new(rig.Context(), QuestRig.Quest("test-go", new QuestDone(null, "never said", null), null, QuestRig.Step(0, QuestStepKind.Go, "to Brighteyes", place: Room, target: Brighteyes), QuestRig.Step(1, QuestStepKind.Talk, "her intro", target: Brighteyes)), JourneyPlans.FromHome, null, "0-0");

    private static int Bolts(QuestRig rig) => rig.Events.Count(e => e.StartsWith("cast:", StringComparison.Ordinal) && e.EndsWith($"@{Wisp:X8}", StringComparison.Ordinal));

    private static string Trace(QuestRig rig) => string.Join(" | ", rig.Lines("fight-back").Take(30));

    /// <summary>
    /// Indoors, with the shot check blocked, no bolt is sent: the spot search for a step reads the outdoor ground only, she walks toward it for a line and finds none, so the bolt is given up before it is paid for (the road's line rule, every host, indoors as outdoors). With the
    /// check clear but the server ending the bolt with no projectile (its launch test met the world), one bolt is sent, never a second from the same place: live, six were sent at the Dark Wisp 0x8000306A, each waited 2 s for a line.
    /// </summary>
    [Theory]
    [InlineData(ShotAnswer.Blocked, 0)]
    [InlineData(ShotAnswer.Clear, 1)]
    [InlineData(ShotAnswer.NotChecked, 1)]
    public void Indoors_no_bolt_is_sent_without_a_line(ShotAnswer answer, int bolts)
    {
        var rig = Rig(answer);

        rig.Run(GoRun(rig));

        Assert.True(Bolts(rig) == bolts, Trace(rig));
        Assert.Equal(2, rig.Lines($"fight-back: no clear line to '{WispName}' 0x{Wisp:X8}").Count); // the walk toward it for a line, then the bolt given up
        Assert.Single(rig.Lines("TODO(m6-line-step-indoor)"));
        Assert.Single(rig.Lines("she walks toward it, round the wall, until her bolt has a line"));
        Assert.Single(rig.Lines("the bolt is given up before it is paid for, and Life Magic takes this cast"));
        Assert.Equal(bolts, rig.Lines($"fight-back: the server let no bolt fly at '{WispName}' 0x{Wisp:X8} from here").Count);
        Assert.Empty(rig.Lines("no damage or resist line"));
    }

    /// <summary>
    /// The wisp the fight-back left standing is a body on the next plan: the walks' board keeps clear of it, the body feed counts it (a hostile creature is no body otherwise), and in the tunnel's room the plan's wall meets a step
    /// through it. Live: the walk planned after fight-back 8 ran into the wisp 1.7 m off (22:17:10.540).
    /// </summary>
    [Fact]
    public void After_a_fight_back_the_next_plan_keeps_clear_of_the_creature_still_standing()
    {
        var objects = new QuestRig().R.H.State.Objects;
        Assert.False(objects.WalkAwareness.IsKeptClear(Wisp)); // a fresh board keeps clear of none

        var rig = Rig(ShotAnswer.Clear);
        rig.Run(GoRun(rig));

        var state = rig.R.H.State;
        Assert.True(state.Objects.WalkAwareness.IsKeptClear(Wisp), Trace(rig));
        Assert.Single(rig.Lines($"the next plan keeps clear of the 1 creature(s) still standing within {NpcBodies.RouteMetres:0} m, each a body on it: '{WispName}' 0x{Wisp:X8} at"));
        Assert.True(state.Objects.TryGet(Wisp, out var wisp));
        var at = Assert.NotNull(wisp.Position);
        Assert.True(NpcBodyFeed.IsBody(wisp, WorldActionRig.Player, state.Objects.WalkAwareness));
        Assert.False(NpcBodyFeed.IsBody(wisp, WorldActionRig.Player)); // without the board, a hostile creature is no body

        var feed = new NpcBodyFeed(state.Objects, WorldActionRig.Player);
        var bodies = new NpcBodies();
        var centre = NavMap.FromCellFrame(at).Global;
        bodies.Refresh(feed, centre, 50, 0, centre + new Vector2(100, 0), null);
        var body = Assert.Single(bodies.SeenIndoor, b => b.Guid == Wisp);
        var wall = new RoomBody(body.Guid, body.Name, body.Centre, body.Z, NpcBodies.DiscRadius(body.Radius) - NpcBodies.MeetSlackMetres);
        Assert.True(RoomBody.Meets(in wall, centre - new Vector2(5, 0), body.Z, centre + new Vector2(5, 0), body.Z)); // a step straight through it
        Assert.False(RoomBody.Meets(in wall, centre + new Vector2(-5, 4), body.Z, centre + new Vector2(5, 4), body.Z)); // a step 4 m to its side
    }

    /// <summary>The run past's one judgement over the cases the tunnel held: each a single call and reason, the same for every creature with the same facts, and no NaN in any line (live: "about NaN" for a ranged one of 0 damage).</summary>
    [Theory]
    [InlineData("harmless ranged", true, 12.0, 6.0, 0.0, 8.0, 0, RunPastCall.RunOn, "passing")]
    [InlineData("harmless ranged, pace not known", true, 12.0, double.NaN, 0.0, 8.0, 0, RunPastCall.RunOn, "passing")]
    [InlineData("harmful ranged, pace not known", true, 12.0, double.NaN, 0.45, 8.0, 0, RunPastCall.Fight, "ranged-line")]
    [InlineData("harmful ranged, keeps pace", true, 12.0, 9.4, 0.45, 8.0, 0, RunPastCall.Fight, "ranged-line")]
    [InlineData("harmful ranged, left behind soon", true, 12.0, 6.0, 0.45, 8.0, 0, RunPastCall.RunOn, "passing")]
    [InlineData("ranged kind on her in melee", true, 1.7, 9.4, 0.45, 8.0, 0, RunPastCall.Fight, "caught")]
    [InlineData("melee, keeps pace, in reach", false, 3.1, 13.3, 0.0, 0.0, 0, RunPastCall.Fight, "caught")]
    [InlineData("melee, slower", false, 2.2, 6.0, 0.0, 0.0, 0, RunPastCall.RunOn, "outrun")]
    [InlineData("melee, pace not known", false, 1.8, double.NaN, 0.0, 0.0, 0, RunPastCall.RunOn, "measuring")]
    [InlineData("melee, pace not known, hits again", false, 1.8, double.NaN, 0.0, 0.0, 1, RunPastCall.Fight, "keeps-pace")]
    public void Every_creature_is_judged_by_the_one_rule(string what, bool ranged, double metres, double pace, double perSecond, double seconds, int hits, RunPastCall call, string reason)
    {
        var her = new RunPastHer(9.3, "her Run 186: rate 2.325 x 4 m/s", false, false, 226, "15% (the attackers present)");
        var a = new RunPastAttacker(0x80003055, "Kilif Zefir", metres, double.IsNaN(pace) ? null : new Pace(pace, "its MoveTo"), double.IsNaN(pace) ? "no run rate is known for it" : string.Empty, ranged, ranged ? 38 : 0, hits, perSecond, seconds);

        var v = RunPast.Judge(her, a);

        Assert.True((call, reason) == (v.Call, v.Reason), $"{what}: {v.Reason}: {v.Why}");
        Assert.DoesNotContain("NaN", v.Why, StringComparison.Ordinal);
        var other = RunPast.Judge(her, a with { Guid = 0x80003066 }); // another of the kind with the same facts: the same answer
        Assert.Equal((v.Call, v.Reason, v.Why.Replace("0x80003055", "0x80003066", StringComparison.Ordinal)), (other.Call, other.Reason, other.Why));
    }

    /// <summary>
    /// The reader gives every creature of a kind the same facts: an attack heard from the name is the nearest's, so one standing 6.7 m off is not made a thrower by it (live, 22:13:42.974: of four Jibrit Zefirs the one at 1.6 m was
    /// judged by the melee rules and the three at 6.7 to 9.5 m "passing"); the name's damage a second is one figure; and a MoveTo's run rate of one gives the other its pace (live: the Zofrit Zefir 0x8000305F "caught" at 13.3 m/s
    /// while 0x80003059 beside it had "a pace not known").
    /// </summary>
    [Fact]
    public void The_reader_reads_a_kind_once_for_all_of_it()
    {
        const uint Near = 0x80003053;
        const uint Far = 0x80003065;
        const string Name = "Jibrit Zefir";
        var rig = new QuestRig();
        Creature(rig, Near, Name, 1.6f);
        Creature(rig, Far, Name, 6.7f);
        using var watch = new AttackWatch(rig.Session, _ => { });
        watch.Start();
        rig.R.H.R.Bus.Publish(new CombatEvent(CombatEventKind.DefenseEvaded, Name, 0, 0, 0, false, 0, false, 0, $"You evaded {Name}!"));
        rig.R.Tick(0.5);
        Assert.True(rig.R.H.State.Objects.TryGet(Near, out var near));
        near.Motion = new ServerMotionState { MovementType = MovementType.MoveToObject, MoveTo = new MoveToData(WorldActionRig.Player, 0, Vector3.Zero, default, 1.917f) };

        var reader = new RunPastReader();
        var paces = new CreaturePaces(_ => 3.5); // the motion's run speed at rate 1 (its table 0x09000069's, as the live line read it)
        var g = rig.R.H.State.Self.Position!.Value.ToGlobal();
        var her = new Vector2((float)g.X, (float)g.Y);
        var a = reader.Read(rig.Session, watch, new PresentAttacker(Near, 2608, Name, 1.6), her, null, 9.3, paces);
        var b = reader.Read(rig.Session, watch, new PresentAttacker(Far, 2608, Name, 6.7), her, null, 9.3, paces);

        Assert.False(a.Ranged);
        Assert.False(b.Ranged); // the nearest of the name made the attack, from melee
        Assert.Equal(a.DamagePerSecond, b.DamagePerSecond);
        Assert.NotNull(b.Pace);
        Assert.Equal(a.Pace!.Value.MetresPerSecond, b.Pace!.Value.MetresPerSecond, 3);
        Assert.Contains("a MoveTo of another of its kind gave", b.Pace.Value.Why, StringComparison.Ordinal);
    }

    private static void Creature(QuestRig rig, uint guid, string name, float metres)
    {
        var here = rig.R.H.State.Self.Position!.Value;
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), new AcPosition(here.CellId, here.Origin + new Vector3(metres, 0, 0), Quaternion.Identity), name: name);
        var created = basis with
        {
            Physics = basis.Physics with { MotionTableId = 0x09000069 },
            Weenie = basis.Weenie with { Name = name, WeenieClassId = 2608, ItemType = HostileReach.CreatureItemType, ObjectDescriptionFlags = HostileReach.AttackableFlag },
        };
        rig.R.H.R.Reducer.OnCreateObject(rig.R.H.R.Context, created, isUpdate: false);
    }

    /// <summary>The check's one answer to every shot; every spot is on the ground and blocked (indoors the search never asks).</summary>
    private sealed class Shots(ShotVerdict answer) : IShotCheck
    {
        public ShotVerdict Check(IGameSessionView session, uint spellId, uint target) => answer;

        public IReachWorld? ReachWorld(IGameSessionView session) => new Reach();

        public CellFrame? GroundAt(in CellFrame near, Vector2 offset) => new CellFrame(near.CellId, near.Frame with { Origin = near.Frame.Origin + new Vector3(offset, 0) });
    }

    private sealed class Reach : IReachWorld
    {
        public ShotBody Player => default;

        public bool Clear(in CellFrame caster, in CellFrame target, uint wcid) => false;

        public bool Chases(in CellFrame from, in CellFrame to, uint wcid) => true;
    }
}
