using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.Session.Journey;

public sealed partial class TownNetworkWalkDatTests
{
    [Fact]
    public void Crystalline_portal_ties_the_dungeon_and_recalls_only_after_confirmation()
    {
        var ground = GroundCatalog.Get("crystalline-portal-70");
        var portal = Routes.Edge("resonant-portal");
        var home = new RungRouteInput(ground, RungDirection.Out, RungWhere.Home, "holtburg", 91, true, true, true, PortalTie.Unknown, false);
        var fresh = RungRoute.Decide(home, Routes);
        Assert.Null(fresh.Stop);
        Assert.Contains(fresh.Legs, leg => leg.Label == portal.Key);
        var tie = Assert.Single(fresh.Legs, leg => leg.Kind == RungLegKind.Tie);
        Assert.Equal(40156u, tie.Portal!.Wcid);
        Assert.Equal(47u, tie.Spell);
        Assert.Equal(0x00C703A5u, ground.Arrival.Cell);
        Assert.Equal(40157u, ground.Exit!.Wcid);
        Assert.NotNull(RungRoute.Decide(home with { Level = 69 }, Routes).Stop);
        var recalled = Assert.Single(RungRoute.Decide(home with { Tie = PortalTie.Tied }, Routes).Legs);
        Assert.Equal(RungLegKind.PortalRecall, recalled.Kind);
        Assert.Equal(48u, recalled.Spell);
        var giver = QuestCatalog.Get("oorjit-crystalline-wisp-kill-task").Steps[0].Place!;
        var plateau = home with
        {
            Place = portal.To, Where = RungWhere.Elsewhere,
            Position = new CellFrame(giver.Cell, new AcFrame(giver.Point!.Value, Quaternion.Identity)),
        };
        var walk = RungRoute.Decide(plateau, Routes);
        Assert.Null(walk.Stop);
        Assert.DoesNotContain(walk.Legs, leg => leg.Kind is RungLegKind.Hop or RungLegKind.LifestoneRecall);
        Assert.Contains(walk.Legs, leg => leg.Kind == RungLegKind.Tie);
    }

    [RequiresDatsFact]
    public void Crystalline_portal_walk_from_Oorjit_to_the_actual_entry()
    {
        var ground = GroundCatalog.Get("crystalline-portal-70");
        var giver = QuestCatalog.Get("oorjit-crystalline-wisp-kill-task").Steps[0].Place!;
        var from = new CellFrame(giver.Cell, new AcFrame(giver.Point!.Value, Quaternion.Identity));
        var ask = new RungRouteInput(ground, RungDirection.Out, RungWhere.Elsewhere, "crystalline-crag", 91, true, true, true, PortalTie.Unknown, false) { Position = from };
        var plan = RungRoute.Decide(ask, Routes);
        Assert.Null(plan.Stop);
        Assert.Contains(plan.Legs, l => l.Label == "entry-front");
        foreach (var leg in plan.Legs.Where(l => l.Kind == RungLegKind.Run))
        {
            using var rig = Rig(from);
            var spot = leg.At;
            if (spot.Z == 0)
            {
                var z = HuntGround.SeekHeight(Dats, leg.Cell, spot.X, spot.Y);
                Assert.NotNull(z);
                spot.Z = z.Value;
            }
            var walk = Walk(rig, from, rig.PointGoal(leg.Cell, spot));
            Assert.True(walk.Ok, $"{from.CellId:X8} -> {leg.Cell:X8}: {walk.Why}");
            from = walk.End;
        }
        Assert.Equal(ground.Entry!.FrontCell, from.CellId);
    }

    [RequiresDatsFact]
    public void Crystalline_portal_tour_and_exit_stay_on_the_entrance_floor()
    {
        var ground = GroundCatalog.Get(CrystallineCrag.Dungeon);
        var graph = GroundRooms.Load(Dats, ground);
        var legs = new RunnerLegs(ground, new ProfileTour(ground), graph, new RecordingLogSink(LogSeverity.Info));
        var at = new CellFrame(ground.Arrival.Cell, new AcFrame(ground.Arrival.Origin, Quaternion.Identity));
        Assert.Equal(54, ground.Tour.Count);
        foreach (var stop in ground.Tour.Append(ground.Tour[0]))
        {
            Assert.False(ground.IsNoGo(stop));
            var goal = legs.GoalOutOfAvoid(stop, at.Origin);
            Assert.NotNull(goal);
            Assert.NotNull(graph.Plan(at.CellId, at.Origin, stop, goal.Value.Origin));
            at = new CellFrame(stop, new AcFrame(goal.Value.Origin, Quaternion.Identity));
        }
        var door = QuestRun.CragHop(at, ground, Routes)!;
        Assert.Equal(40157u, door.Wcid);
        Assert.Equal(0x316Du, door.DestLandblock);
        var from = new CellFrame(ground.Arrival.Cell, new AcFrame(ground.Arrival.Origin, Quaternion.Identity));
        using var rig = Rig(from);
        var walk = Walk(rig, from, rig.PointGoal(door.Cell, door.Origin));
        Assert.True(walk.Ok, walk.Why);
    }

    [RequiresDatsFact]
    public void Crystalline_portal_exit_requires_the_nearby_lift_once_even_in_the_givers_landblock()
    {
        var ground = GroundCatalog.Get(CrystallineCrag.Dungeon);
        var task = new LadderKillTask(QuestCatalog.Get(CrystallineCrag.Quest));
        Assert.True(task.CanWalkToGiver(ground.Arrival.Cell, Routes));
        Assert.False(task.CanWalkToGiver(0x594801CE, Routes));
        var lower = new CellFrame(ground.Exit!.Destination, new AcFrame(new Vector3(132, 36, 258.005f), Quaternion.Identity));
        var lift = QuestRun.CragHop(lower, ground, Routes)!;
        Assert.Equal(4954u, lift.UseSpell);
        Assert.Empty(lift.WalkIn!);
        Assert.Contains((ushort)0x316D, lift.FromLandblocks);
        using var rig = Rig(lower);
        var walk = Walk(rig, lower, rig.PointGoal(lift.Cell, lift.Origin));
        Assert.True(walk.Ok, walk.Why);
        Assert.InRange(walk.Metres, 6, 12);
        var upper = Routes.Edge(lift.Key);
        Assert.Null(QuestRun.CragHop(new CellFrame(upper.DestCell, new AcFrame(upper.DestOrigin, Quaternion.Identity)), ground, Routes));
    }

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

    [Theory]
    [InlineData(90)]
    [InlineData(126)]
    public void Aidene_approaches_through_the_inlet_and_limits_voluntary_pulls_to_one_camp(int level)
    {
        var ground = GroundCatalog.Get("tusker-island-chitticks");
        var home = new RungRouteInput(ground, RungDirection.Out, RungWhere.Home, "holtburg", level, false, false, true, PortalTie.Unknown, false);
        var plan = RungRoute.Decide(home, Routes);
        Assert.Null(plan.Stop);
        Assert.Equal(["hub-barracks", "via-1", "via-2", "via-3", "arrival"], plan.Legs.TakeLast(5).Select(l => l.Label));
        Assert.Equal(ground.Outdoor!.Cells[0].Cell, plan.Legs[^1].Cell);
        Assert.Equal(3, ground.Outdoor.MaxPullSize);
        // At this bend Dora drew six Reapers, two Assailers and an Armored Tusker.
        Assert.DoesNotContain(ground.Outdoor.Cells, c => c.Cell == 0xEC7D0001);
    }

    [Fact]
    public void The_Chittick_circuit_visits_the_northwest_shore_and_returns_to_the_beach()
    {
        var outdoor = GroundCatalog.Get("tusker-island-chitticks").Outdoor!;
        var stops = outdoor.Cells;
        Assert.Equal(50, stops.Count);
        Assert.Equal(stops.Count, outdoor.CellCap);
        Assert.Equal(0xEC7F002Bu, stops[0].Cell);
        Assert.Equal(0xEC800003u, stops[18].Cell);
        Assert.Equal(0xE97D0027u, stops[32].Cell);
        Assert.Equal(0xEC800004u, stops[44].Cell);
        // The path follows the same narrow strip on both legs.
        Assert.Equal(0xE97E0032u, stops[30].Cell);
        Assert.Equal(stops[30], stops[34]);
        var tour = new OutdoorTour(GroundCatalog.Get("tusker-island-chitticks"));
        uint from = 0;
        foreach (var stop in stops.Append(stops[0]))
        {
            Assert.Equal(stop.Cell, tour.Next(from, 0));
            Assert.Equal(stop, tour.CellOf(stop.Cell));
            from = stop.Cell;
        }
    }

    [RequiresDatsFact]
    public void Aidene_is_reachable_and_the_Chittick_circuit_closes_from_the_Barracks_drop()
    {
        var task = new LadderKillTask(QuestCatalog.Get("aidene-iron-spined-chittick-kill-task"));
        var ground = GroundCatalog.Get(task.Ground);
        var giver = task.Quest.Steps[0].Place!;
        var refuge = Routes.Edge("network-to-refuge");
        var from = new CellFrame(refuge.DestCell, new AcFrame(refuge.DestOrigin, Quaternion.Identity));
        void WalkTo(uint cell, Vector3 point)
        {
            using var rig = Rig(from);
            var walk = Walk(rig, from, rig.PointGoal(cell, point));
            Assert.True(walk.Ok, $"From {from.CellId:X8} to {cell:X8} {walk.Why}");
            from = walk.End;
        }

        WalkTo(giver.Cell, giver.Point!.Value);
        var route = Routes.RoutesFor(ground.Key).Single();
        var drop = route.Steps[^1].Edge;
        Assert.Equal("hub-barracks", drop.Key);
        from = new CellFrame(drop.DestCell, new AcFrame(drop.DestOrigin, Quaternion.Identity));
        foreach (var bend in route.Via!.Points)
        {
            WalkTo(bend.Cell, bend.Origin);
        }

        foreach (var stop in ground.Outdoor!.Cells.Append(ground.Outdoor.Cells[0]))
        {
            var height = HuntGround.SeekHeight(Dats, stop.Cell, stop.Spot.X, stop.Spot.Y);
            Assert.True(height.HasValue, $"No standing point at {stop.Cell:X8}");
            WalkTo(stop.Cell, stop.Spot with { Z = height.Value });
            Assert.False(task.CanWalkToGiver(from.CellId, Routes));
        }
    }

    [RequiresDatsFact]
    public void Food_Storage_Waterfall_from_the_Barracks() =>
        The_hop_walks_from_the_start_to_the_front_point_and_on_to_the_portal("island-to-waterfall", "drop of hub-barracks");

    [RequiresDatsFact]
    public void Food_Storage_Warrior_lair_from_the_Waterfall() =>
        The_hop_walks_from_the_start_to_the_front_point_and_on_to_the_portal("waterfall-to-warriors-lair", "drop of island-to-waterfall");

    [RequiresDatsFact]
    public void Food_Storage_Kleeoh_from_the_Barracks()
    {
        var quest = QuestCatalog.Get("kleeoh-waterfall-access");
        var spot = quest.Start;
        var drop = Routes.Edge("hub-kleeoh");
        Assert.True(QuestRun.InQuestPlace(drop.DestCell >> 16, spot.Cell >> 16, Routes));
        Assert.False(QuestRun.InQuestPlace(drop.Cell >> 16, spot.Cell >> 16, Routes));
        var from = new CellFrame(drop.DestCell, new AcFrame(drop.DestOrigin, Quaternion.Identity));
        foreach (var approach in quest.Steps.TakeWhile(step => step.Target == null))
        {
            var stop = approach.Place!;
            using var outside = Rig(from);
            var leg = Walk(outside, from, outside.PointGoal(stop.Cell, stop.Point!.Value));
            Assert.True(leg.Ok, leg.Why);
            from = leg.End;
        }

        using var rig = Rig(from);
        var walk = Walk(rig, from, rig.ObjectGoal(0x7EB7C001, spot.Cell, spot.Point!.Value, 2.0f));
        Assert.True(walk.Ok, walk.Why);
    }

    [RequiresDatsFact]
    public void Food_Storage_portal_from_the_Warrior_lair()
    {
        var entry = GroundCatalog.Get("tusker-food-storage").Entry!;
        var drop = Routes.Edge("waterfall-to-warriors-lair");
        var from = new CellFrame(drop.DestCell, new AcFrame(drop.DestOrigin, Quaternion.Identity));
        using var rig = Rig(from);
        var walk = Walk(rig, rig.RealRoom(from), rig.PointGoal(entry.FrontCell, entry.Front));
        Assert.True(walk.Ok, walk.Why);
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
            Assert.True(ground.InLandblocks(from.CellId));
        }

        WalkTo(giver.Cell, giver.Point.Value);
    }
}
