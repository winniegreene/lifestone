using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.Session.Journey;

public sealed partial class TownNetworkWalkDatTests
{
    [Fact]
    public void The_route_checks_the_teleport_and_continues_from_the_giver()
    {
        var ground = GroundCatalog.Get("crystalline-crag");
        var portal = Routes.Edge("resonant-portal");
        var home = new RungRouteInput(ground, RungDirection.Out, RungWhere.Home, "holtburg", 80, true, false, false, PortalTie.Unknown, false);
        Assert.NotNull(RungRoute.Decide(home with { Level = 49 }, Routes).Stop);
        var steps = RungRoute.Decide(home, Routes);
        Assert.Null(steps.Stop);
        Assert.Equal(["holtburg-to-network", "network-to-fort-tethana", "resonant-portal", "via-1", "arrival"], steps.Legs.Select(l => l.Label));
        Assert.Equal(4954u, steps.Legs[2].Portal!.UseSpell);
        Assert.False(TravelLeg.AtDrop(portal.Origin, portal.DestOrigin));
        Assert.False(TravelLeg.AtDrop(portal.DestOrigin with { Z = portal.Origin.Z }, portal.DestOrigin));
        Assert.True(TravelLeg.AtDrop(portal.DestOrigin, portal.DestOrigin));
        var giver = QuestCatalog.Get("oorjit-crystalline-wisp-kill-task").Steps[0].Place!;
        var here = home with
        {
            Place = portal.To,
            Where = RungWhere.Elsewhere,
            Position = new CellFrame(giver.Cell, new AcFrame(giver.Point!.Value, Quaternion.Identity)),
        };
        Assert.Equal(["via-1", "arrival"], RungRoute.Decide(here, Routes).Legs.Select(l => l.Label));
        var below = here with { Position = new CellFrame(portal.Cell, new AcFrame(portal.Origin, Quaternion.Identity)) };
        Assert.Contains(RungRoute.Decide(below, Routes).Legs, l => l.Portal?.UseSpell is not null);
    }

    [RequiresDatsFact]
    public void Crag_approach_and_hunt()
    {
        var ground = GroundCatalog.Get("crystalline-crag");
        var task = new LadderKillTask(QuestCatalog.Get("oorjit-crystalline-wisp-kill-task"));
        var giver = task.Quest.Steps[0].Place!;
        var portal = Routes.RoutesFor(ground.Key).Single().Steps[^1].Edge;
        var from = new CellFrame(portal.DestCell, new AcFrame(portal.DestOrigin, Quaternion.Identity));

        void WalkTo(uint cell, Vector3 point)
        {
            using var rig = Rig(from);
            var walk = Walk(rig, from, rig.PointGoal(cell, point));
            output.WriteLine($"Walk from {from.CellId:X8} to {cell:X8} took {walk.Metres:0.0} m");
            Assert.True(walk.Ok, walk.Why);
            from = walk.End;
        }

        WalkTo(giver.Cell, giver.Point!.Value);
        foreach (var bend in Routes.RoutesFor(ground.Key).Single().Via!.Points)
        {
            WalkTo(bend.Cell, bend.Origin);
        }

        foreach (var stop in ground.Outdoor!.Cells.Append(ground.Outdoor.Cells[0]))
        {
            var height = HuntGround.SeekHeight(Dats, stop.Cell, stop.Spot.X, stop.Spot.Y);
            Assert.NotNull(height);
            WalkTo(stop.Cell, stop.Spot with { Z = height.Value });
            Assert.True(task.CanWalkToGiver(from.CellId, Routes));
        }

        WalkTo(giver.Cell, giver.Point.Value);
    }
}
