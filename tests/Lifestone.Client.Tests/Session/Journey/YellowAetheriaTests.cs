using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Animation;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Session.Journey;

public sealed class YellowAetheriaTests(DatSetFixture dats) : IClassFixture<DatSetFixture>
{
    private const uint Aligned = 0x80000201, Reveal = 0x80000202, Sigil = 0x80000203;
    private readonly HashSet<string> _stamps = [];
    private int _seen;

    private static QuestRig NewRig(int level = 150) => new(level)
    {
        RecallTo = (QuestRig.HomeCell, new(84, 7.7f, 94))
    };

    private QuestRun Run(QuestRig rig)
    {
        var run = new QuestRun(rig.Context(), QuestCatalog.Get(MageMilestones.Yellow), JourneyPlans.FromHome, null);
        rig.Run(run, pump: () =>
        {
            var requests = rig.R.H.Net.ToolRequests();
            for (; _seen < requests.Count; _seen++)
            {
                if (!ToolsWire.TryParseRequest(requests[_seen]!["@lifestone ".Length..], out var request, out _) ||
                    request is not QuestRequest quest) continue;
                Assert.Equal(QuestAction.Has, quest.Action);
                var held = _stamps.Contains(quest.Name);
                var data = new QuestData("has", quest.Name, held, held ? 1 : 0, held, held ? 1 : 0);
                rig.R.H.ServerMessage(ToolsWire.Reply(ToolReply.Success(quest.Id, ToolVerbs.Quest, data), data.Describe()));
            }
        });
        return run;
    }

    [Theory]
    [InlineData(149, 1, true, "yellow:level")]
    [InlineData(150, 0, false, "yellow:blue-required")]
    [InlineData(150, 0, true, "yellow:blue-required")]
    [InlineData(150, 1, false, "yellow:blue-required")]
    [InlineData(150, 3, true, "yellow:slot-mismatch")]
    public void Requires_the_level_and_both_blue_proofs_before_moving(int level, int bits, bool blueStamp, string failure)
    {
        var rig = NewRig(level);
        rig.R.PrivateInt(322, bits);
        if (blueStamp) _stamps.Add(QuestRun.BlueCenter.Stamp);
        Assert.Equal(failure, Run(rig).FailName);
        Assert.Empty(rig.Events);
        Assert.Empty(rig.Travel.Requests);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Only_missing_fields_are_used_and_all_items_survive_the_unlock(bool startInMiddle)
    {
        var rig = NewRig();
        rig.R.PrivateInt(322, 1);
        _stamps.Add(QuestRun.BlueCenter.Stamp);
        foreach (var field in QuestRun.YellowFields.Take(3)) _stamps.Add(field.Stamp);
        rig.PackItem(Aligned, MageMilestones.Aligned, "Aligned Mana Stone");
        rig.PackItem(Reveal, MageMilestones.Reveal, "Aetheria Mana Stone");
        rig.PackItem(Sigil, GrowingEquipment.YellowWcid, "Coalesced Aetheria");
        var portal = QuestRun.MiddlePortal;
        rig.Npc(QuestRun.MiddlePortalWcid, portal.Name, QuestRun.MiddlePortalWcid, portal.Cell, portal.Point!.Value);
        rig.OnUse[QuestRun.MiddlePortalWcid] = () => rig.Teleport(QuestRun.MiddleEntrance, new(50, 0, 11.5124f));
        if (startInMiddle) rig.Put(QuestRun.MiddleEntrance, new(50, 0, 11.5124f));
        else rig.Put(QuestRun.BlueEntrance, new(50, 0, 23.5124f));

        var used = new List<uint>();
        rig.OnUse[Aligned] = () =>
        {
            var cell = rig.R.H.State.Self.Position!.Value.CellId;
            used.Add(cell);
            if (cell == QuestRun.YellowFields[^1].Cell) _stamps.Add(QuestRun.YellowFields[^1].Stamp);
            else
            {
                Assert.Equal(QuestRun.YellowCenter.Cell, cell);
                rig.After(4, () => _stamps.Add(QuestRun.YellowCenter.Stamp));
                rig.After(6, () => rig.R.PrivateInt(322, 3));
            }
        };
        var run = Run(rig);
        Assert.True(run.QuestDone, run.VerdictFields() + " " + string.Join(" ", rig.R.H.Log.Lines.TakeLast(8)));
        Assert.Equal([QuestRun.YellowFields[^1].Cell, QuestRun.YellowCenter.Cell], used);
        Assert.Equal(startInMiddle ? 0 : 1, rig.Events.Count(e => e == $"use:{QuestRun.MiddlePortalWcid:X8}"));
        Assert.DoesNotContain(rig.Events, e => e.StartsWith("recipe:", StringComparison.Ordinal) || e.StartsWith("give:", StringComparison.Ordinal));
        Assert.All(new[] { Aligned, Reveal, Sigil }, item => Assert.True(rig.R.H.State.Self.Inventory.Find(item).Held));
        Assert.Equal(QuestRig.HomeCell, rig.R.H.State.Self.Position!.Value.CellId);
    }

    [Fact]
    public void Already_unlocked_yellow_does_not_replay_fields()
    {
        var rig = NewRig();
        rig.R.PrivateInt(322, 3);
        _stamps.Add(QuestRun.BlueCenter.Stamp);
        _stamps.Add(QuestRun.YellowCenter.Stamp);
        Assert.True(Run(rig).QuestDone);
        Assert.Empty(rig.Travel.Requests);
        Assert.Empty(rig.Events);
    }

    [RequiresDatsFact]
    public void The_upper_arrival_reaches_the_middle_portal()
    {
        var portal = QuestRun.MiddlePortal;
        var planner = new JourneyLegPlanner(dats.Dats);
        var source = planner.SourceFor(QuestRun.BlueEntrance, portal.Cell, new NavMap());
        var goal = NavGoal.ToPoint(new NavPoint(portal.Cell & 0xFFFF0000u, portal.Point!.Value), portal.Cell);
        var arrival = new CellFrame(QuestRun.BlueEntrance, new AcFrame(new(50, 0, 23.5124f), Quaternion.Identity));
        var result = source.Plan(arrival, goal, new NavScars());
        Assert.True(result.Status == NavPathStatus.Found, result.Reason);
    }

    [RequiresDatsFact]
    public void The_middle_arrival_crosses_the_bridge_and_connects_to_every_field()
    {
        var hall = QuestRun.MiddleHall;
        using (var rig = new FacilityHubWalkDatTests.Rig(dats.Dats, QuestRun.MiddleBridge[0]))
        {
            var crossing = rig.Run(rig.PointGoal(hall.Cell, hall.Point!.Value), hall.Name, way: new AuthoredWaySource(QuestRun.MiddleBridge));
            Assert.True(crossing.Arrived, crossing.Line);
        }
        var cell = hall.Cell;
        var origin = hall.Point!.Value;
        var planner = new JourneyLegPlanner(dats.Dats);
        foreach (var field in QuestRun.YellowFields.Append(QuestRun.YellowCenter))
        {
            var goal = NavGoal.ToPoint(new NavPoint(field.Cell & 0xFFFF0000u, field.Place.Point!.Value), field.Cell);
            var source = planner.SourceFor(cell, field.Cell, new NavMap());
            Assert.NotNull(planner.GiveDungeonLegs(source, cell, field.Cell, () => (200, 200), NullLogSink.Instance, "yellow-test"));
            var result = source.Plan(new CellFrame(cell, new AcFrame(origin, Quaternion.Identity)), goal, new NavScars());
            Assert.True(result.Status == NavPathStatus.Found, $"Walk to {field.Place.Name}: {result.Status} {result.Reason}");
            cell = field.Cell;
            origin = field.Place.Point.Value;
        }
    }
}
