using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Scheduling;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Hosting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using static Lifestone.Client.Tests.Movement.Wayfinding.S2TileKit;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// The wayfinder's creature layer (nav-creature-avoid, docs/wayfinding.md "The creature layer"): the cost of a creature's aggro disc, the planner
/// going round a creature it would have crossed (but not round the run's own goal creature, and through a gap a creature stands in rather than
/// failing), the feed's hostile rule, the pinned awareness, and the runner replanning when a creature walks onto the route ahead.
/// </summary>
public sealed class NavCreatureTests
{
    private const uint Drudge = 0x80001234;

    [Fact]
    public void A_disc_costs_one_more_a_metre_at_its_edge_five_at_the_creature_and_nothing_outside()
    {
        Assert.Equal(18f + 1f + 0.48f, NavCreatures.AggroRadius(18f));
        Assert.Equal(0f, NavCreatures.CostPerMetre(20f, 19.48f));
        Assert.Equal(1f, NavCreatures.CostPerMetre(19.479f, 19.48f), 2);
        Assert.Equal(5f, NavCreatures.CostPerMetre(0f, 19.48f), 3);

        var layer = new NavCreatures();
        layer.Set([new NavCreature(1, new Vector2(0, 0), 10f), new NavCreature(2, new Vector2(4, 0), 10f)]);
        Assert.Equal(NavCreatures.CostPerMetre(2f, 10f) * 2, layer.CostAt(new Vector2(2, 0)), 4); // overlapping discs add
        Assert.Equal(0f, layer.ExposureAlong(new Vector2(-30, 30), new Vector2(30, 30)));
        Assert.True(layer.ExposureAlong(new Vector2(-30, 0), new Vector2(30, 0)) > layer.ExposureAlong(new Vector2(-30, 9), new Vector2(30, 9)));
    }

    [Fact]
    public void The_planner_goes_round_a_creature_it_would_have_crossed()
    {
        var map = Map(Flat());
        var planner = new PathPlanner(map);
        var goal = NavGoal.ToPoint(P(170, 96));
        var creature = new NavCreature(Drudge, P(95, 96).Global, NavCreatures.AggroRadius(CreatureAwareness.MetresOf(7))); // a Drudge Skulker: 10 m

        var bare = planner.Plan(P(20, 96), goal).Route!;
        Assert.Equal(2, bare.Vertices.Count);
        Assert.True(MinDistance(bare, creature.Centre) < 1f, "the straight route crosses the creature");

        planner.Creatures = new NavCreatures();
        planner.Creatures.Set([creature]);
        var result = planner.Plan(P(20, 96), goal);

        Assert.Equal(NavStatus.Found, result.Status);
        Assert.Equal(1, planner.CreaturesStamped);
        var round = result.Route!;
        Assert.True(MinDistance(round, creature.Centre) >= creature.Radius - 1.5f, $"the route keeps out of the disc: {MinDistance(round, creature.Centre):F1} m from the creature, the disc {creature.Radius:F1} m");
        Assert.InRange(round.ArcLength, bare.ArcLength, bare.ArcLength * 1.25f);
        Assert.InRange(round.Vertices.Count, 3, 8); // a few straight legs round it, not a vertex a metre
    }

    [Fact]
    public void The_runs_own_goal_creature_is_left_out()
    {
        var map = Map(Flat());
        var planner = new PathPlanner(map) { Creatures = new NavCreatures() };
        planner.Creatures.Set([new NavCreature(Drudge, P(95, 96).Global, 19.48f)]);

        var seek = planner.Plan(P(20, 96), NavGoal.ToObject(Drudge, P(95, 96), 2f, needSight: false));

        Assert.Equal(NavStatus.Found, seek.Status);
        Assert.Equal(0, planner.CreaturesStamped);
        Assert.Equal(2, seek.Route!.Vertices.Count); // straight at it
    }

    [Fact]
    public void A_creature_in_the_only_gap_costs_the_route_but_never_fails_the_plan()
    {
        var tile = Flat().Box(90, 0, 92, 90).Box(90, 102, 92, 191); // a wall across the tile with a gap at y 91 to 101
        var planner = new PathPlanner(Map(tile)) { Creatures = new NavCreatures() };
        planner.Creatures.Set([new NavCreature(Drudge, P(91, 96).Global, 19.48f)]);

        var result = planner.Plan(P(20, 96), NavGoal.ToPoint(P(170, 96)));

        Assert.Equal(NavStatus.Found, result.Status);
        Assert.True(MinDistance(result.Route!, P(91, 96).Global) < 6f, "through the gap, past the creature");
    }

    /// <summary>
    /// The plan's walls for creatures she cannot beat (docs/session.md section 200.6, F-1172): a barrier across the tile with an opening, two creatures in the opening. Read as ones she cannot beat (the walk's reader), each wake
    /// disc is a wall from the feed: with a gap between the two walls the route goes through it, out of both; with the walls meeting there is no plan, where priced discs (the same creatures read as ones she beats, and every
    /// creature before the reader) let the route walk through them. A mover's wall is grown by its speed over <see cref="WalkAwareness.MoverHorizonSeconds"/>.
    /// </summary>
    [Theory]
    [InlineData(72f, 120f, true)]
    [InlineData(86f, 106f, false)]
    public void Between_two_deadly_creatures_the_route_takes_the_gap_and_with_none_no_plan_stands(float south, float north, bool gap)
    {
        var tile = Flat().Box(95, 0, 97, 75).Box(95, 117, 97, 191); // an opening from y 76 to 116; each disc is 11.48 m (the bestiary's 10 m for weenie 7, a 1 m body, hers)
        var table = new WorldObjectTable();
        table.Set(At(1, P(96, south)));
        table.Set(At(2, P(96, north)));
        table.WalkAwareness.Reader = _ => new CreatureRead(true, null);
        var planner = new PathPlanner(Map(tile)) { Creatures = new NavCreatures() };
        var into = new List<NavCreature>();
        new HostileCreatureFeed(table, self: 99).Fill(P(20, 96).Global, 200f, into);
        planner.Creatures.Set(into);
        Assert.All(into, c => Assert.Equal(c.Radius + WalkAwareness.WallMarginMetres, c.Wall));

        var walled = planner.Plan(P(20, 96), NavGoal.ToPoint(P(170, 96)));
        Assert.Equal(gap ? NavStatus.Found : NavStatus.NoPath, walled.Status);
        if (gap)
        {
            Assert.All(into, c => Assert.True(MinDistance(walled.Route!, c.Centre) >= c.Wall - 0.01f, $"the route keeps out of the wall round 0x{c.Guid:X8}: {MinDistance(walled.Route!, c.Centre):F2} m, the wall {c.Wall:F2} m"));
        }

        table.WalkAwareness.Reader = _ => new CreatureRead(false, null); // ones she beats: a cost, never a wall
        new HostileCreatureFeed(table, self: 99).Fill(P(20, 96).Global, 200f, into);
        planner.Creatures.Set(into);
        Assert.All(into, c => Assert.Equal(0f, c.Wall));
        Assert.Equal(NavStatus.Found, planner.Plan(P(20, 96), NavGoal.ToPoint(P(170, 96))).Status);

        table.WalkAwareness.Reader = _ => new CreatureRead(true, 4f);
        Assert.True(table.TryGet(1, out var mover));
        mover.Velocity = new Vector3(4f, 0f, 0f);
        new HostileCreatureFeed(table, self: 99).Fill(P(20, 96).Global, 200f, into);
        Assert.Equal(into.Single(c => c.Guid == 1).Radius + WalkAwareness.WallMarginMetres + (4f * WalkAwareness.MoverHorizonSeconds), into.Single(c => c.Guid == 1).Wall, 3);
        Assert.Equal(into.Single(c => c.Guid == 2).Radius + WalkAwareness.WallMarginMetres, into.Single(c => c.Guid == 2).Wall, 3);
    }

    /// <summary>
    /// A wall's margin covers the runner's cross-track allowance (<see cref="NavRunner.CrossTrackMetres"/>: the body runs that far off its route before it tracks back), so a body anywhere within it of a route round the wall stays
    /// out of the wake disc. Live 2026-12-10 08:38:27 to 08:38:30 UTC (Dora, Olthoi Brood Hive 0x584B): the Augmented Olthoi's disc 25.5 m (its sight 24 m by the world database, its body 1.01 m, hers 0.48 m), the plan's wall 26.0 m,
    /// her body came to 25.5 m (<c>creature_min_m=25.5</c>) and it woke. On master the route keeps 26.0 m and a body 1 m off it stands 25.0 m from the Olthoi, inside its disc.
    /// </summary>
    [Fact]
    public void A_body_within_the_runners_cross_track_of_a_route_round_a_wall_stays_out_of_the_wake_disc()
    {
        var table = new WorldObjectTable();
        table.Set(At(1, P(95, 96)));
        table.WalkAwareness.Reader = _ => new CreatureRead(true, null);
        var into = new List<NavCreature>();
        new HostileCreatureFeed(table, self: 99).Fill(P(20, 96).Global, 200f, into);
        var olthoi = Assert.Single(into);
        var planner = new PathPlanner(Map(Flat())) { Creatures = new NavCreatures() };
        planner.Creatures.Set(into);

        var round = planner.Plan(P(20, 96), NavGoal.ToPoint(P(170, 96)));
        Assert.Equal(NavStatus.Found, round.Status);
        var nearest = MinDistance(round.Route!, olthoi.Centre);
        Assert.True(nearest - NavRunner.CrossTrackMetres > olthoi.Radius, $"a body {NavRunner.CrossTrackMetres} m off the route stands {nearest - NavRunner.CrossTrackMetres:F2} m from the creature, its wake disc {olthoi.Radius:F2} m");
    }

    /// <summary>
    /// A goal ringed by creatures she beats, on a node a building's stamp blocks, with a use range as its stop (the villa guardian 0x79DAF03A's spot, live 2026-12-10 01:41:59 UTC, F-1172): reached at the nearest open node within
    /// the stop. The ring is a cost only. On master the blocked node failed the plan <c>goal-blocked</c>; a goal with no stop beyond the default still does.
    /// </summary>
    [Fact]
    public void A_goal_on_a_blocked_node_ringed_by_creatures_she_beats_is_reached_within_its_stop()
    {
        var planner = new PathPlanner(Map(Flat().Box(148, 94, 152, 98))) { Creatures = new NavCreatures() };
        var goal = P(148.3f, 96.5f);
        planner.Creatures.Set(Enumerable.Range(0, 6).Select(i => new NavCreature((uint)i + 1, goal.Global + (8f * new Vector2(MathF.Cos(i * MathF.PI / 3f), MathF.Sin(i * MathF.PI / 3f))), 19.48f)));

        var reached = planner.Plan(P(20, 96), NavGoal.ToPoint(goal) with { StopTolerance = 1.5f, PassTolerance = 1.5f });
        Assert.Equal(NavStatus.Found, reached.Status);
        Assert.InRange(Vector2.Distance(reached.Route!.End.Global, goal.Global), 0f, 1.5f);
        Assert.Equal((NavStatus.GoalBlocked, "goal-blocked"), (planner.Plan(P(20, 96), NavGoal.ToPoint(goal)).Status, planner.Plan(P(20, 96), NavGoal.ToPoint(goal)).Reason));
    }

    private static WorldObject At(uint guid, NavPoint at)
    {
        var o = Make(guid, 0x10, 0x10, 7, 0f);
        o.Position = NavMap.ToCellFrame(at);
        return o;
    }

    /// <summary>
    /// --walk-losing-group=wall (docs/session.md section 200.6): a creature with a wall is gone round outside the wall's whole disc, not only priced; in the only gap a wall fails the plan where a priced disc would not
    /// (<see cref="A_creature_in_the_only_gap_costs_the_route_but_never_fails_the_plan"/>); and the feed carries the board's wall, widened by its margin.
    /// </summary>
    [Fact]
    public void A_walled_creature_is_gone_round_outside_its_wall_and_in_the_only_gap_no_plan_stands()
    {
        var open = new PathPlanner(Map(Flat())) { Creatures = new NavCreatures() };
        var wall = new NavCreature(Drudge, P(95, 96).Global, 19.48f, Weight: WalkAwareness.AvoidWeight, Wall: 20f);
        open.Creatures.Set([wall]);
        var round = open.Plan(P(20, 96), NavGoal.ToPoint(P(170, 96)));
        Assert.Equal(NavStatus.Found, round.Status);
        Assert.True(MinDistance(round.Route!, wall.Centre) >= wall.Wall - 0.01f, $"the route keeps out of the wall: {MinDistance(round.Route!, wall.Centre):F2} m from the creature, the wall {wall.Wall:F2} m");

        var gap = new PathPlanner(Map(Flat().Box(90, 0, 92, 90).Box(90, 102, 92, 191))) { Creatures = new NavCreatures() };
        gap.Creatures.Set([new NavCreature(Drudge, P(91, 96).Global, 19.48f, Wall: 20f)]);
        Assert.NotEqual(NavStatus.Found, gap.Plan(P(20, 96), NavGoal.ToPoint(P(170, 96))).Status);

        var table = new WorldObjectTable();
        table.Set(Make(1, 0x10, 0x10, 7, 10));
        table.Set(Make(2, 0x10, 0x10, 7, 12));
        table.WalkAwareness.Wall([(1u, 11.48f)]);
        var into = new List<NavCreature>();
        new HostileCreatureFeed(table, self: 99).Fill(P(0, 0, 0x01050000).Global, 100f, into);
        Assert.Equal(11.48f + WalkAwareness.WallMarginMetres, into.Single(c => c.Guid == 1).Wall);
        Assert.Equal(0f, into.Single(c => c.Guid == 2).Wall);
        table.WalkAwareness.ClearHarder();
        Assert.Equal(0, table.WalkAwareness.Walls);
    }

    [Fact]
    public void The_feed_lists_the_hostile_creatures_alive_and_placed_and_not_the_player_npcs_vendors_or_the_dead()
    {
        var table = new WorldObjectTable();
        table.Set(Make(1, 0x10, 0x10, 7, 10)); // a Drudge Skulker: hostile
        table.Set(Make(2, 0x10, 0x10 | 0x8, 0, 12)); // a player
        table.Set(Make(3, 0x10, 0x10 | 0x200, 0, 14)); // a vendor
        table.Set(Make(4, 0x10, 0x0, 0, 16)); // an NPC: not attackable
        table.Set(Make(5, 0x1000, 0x10, 0, 18)); // not a creature
        var dead = Make(6, 0x10, 0x10, 0, 20);
        dead.Health = 0f;
        table.Set(dead);
        var dying = Make(7, 0x10, 0x10, 0, 22);
        dying.Motion = new ServerMotionState { MovementType = MovementType.Interpreted, Forward = WorldObjectTable.DeadMotionLowWord };
        table.Set(dying);
        table.Set(Make(8, 0x10, 0x10, 99999, 24)); // an unpinned creature: ACE's default 18 m
        table.Set(Make(9, 0x10, 0x10, 7, 150)); // too far
        table.Set(Make(10, 0x10, 0x10, 7, 30)); // the player itself (by id)
        var feed = new HostileCreatureFeed(table, self: 10);
        var into = new List<NavCreature>();

        feed.Fill(P(0, 0, 0x01050000).Global, 100f, into);

        Assert.Equal([1u, 8u], into.Select(c => c.Guid).Order());
        Assert.Equal(NavCreatures.AggroRadius(10f), into.Single(c => c.Guid == 1).Radius);
        Assert.Equal(NavCreatures.AggroRadius(CreatureAwareness.DefaultMetres), into.Single(c => c.Guid == 8).Radius);
    }

    [Fact]
    public void The_feed_gives_each_creature_its_height_for_a_room_routes_storey_band()
    {
        var table = new WorldObjectTable();
        var below = Make(1, 0x10, 0x10, 7, 10);
        below.Position = new CellFrame(0x01050303, new AcFrame(new Vector3(10f, 0f, -6f), Quaternion.Identity)); // a storey down
        table.Set(below);
        table.Set(Make(2, 0x10, 0x10, 7, 12)); // z 0
        var feed = new HostileCreatureFeed(table, self: 99);
        var into = new List<NavCreature>();

        feed.Fill(P(0, 0, 0x01050000).Global, 100f, into);

        Assert.Equal(-6f, into.Single(c => c.Guid == 1).Z);
        Assert.Equal(0f, into.Single(c => c.Guid == 2).Z);
        Assert.True(float.IsNaN(new NavCreature(3, Vector2.Zero, 5f).Z), "a creature built without a height counts at every height");
    }

    [Fact]
    public void The_feed_takes_a_creatures_own_radius_from_its_setup_times_its_scale_and_falls_back_to_1_m_logged_once()
    {
        var table = new WorldObjectTable();
        table.Set(Make(1, 0x10, 0x10, 7, 10, setup: 0x02000A01, scale: 1.5f)); // a Setup of radius 2, scaled 1.5
        table.Set(Make(2, 0x10, 0x10, 7, 12, setup: 0x02000A01)); // the same Setup, no scale sent: 1
        table.Set(Make(3, 0x10, 0x10, 7, 14, setup: 0x02000A02)); // a Setup not in the dats
        table.Set(Make(4, 0x10, 0x10, 7, 16)); // no Setup sent
        var recorded = new RecordingLogSink();
        var log = new CountingLogSink(recorded);
        var feed = new HostileCreatureFeed(table, self: 99, log, id => id == 0x02000A01 ? 2f : null);
        var into = new List<NavCreature>();

        feed.Fill(P(0, 0, 0x01050000).Global, 100f, into);
        feed.Fill(P(0, 0, 0x01050000).Global, 100f, into);

        Assert.Equal(NavCreatures.AggroRadius(10f, 3f), into.Single(c => c.Guid == 1).Radius);
        Assert.Equal(NavCreatures.AggroRadius(10f, 2f), into.Single(c => c.Guid == 2).Radius);
        Assert.Equal(NavCreatures.AggroRadius(10f, NavCreatures.UnknownCreatureRadiusMetres), into.Single(c => c.Guid == 3).Radius);
        Assert.Equal(NavCreatures.AggroRadius(10f, NavCreatures.UnknownCreatureRadiusMetres), into.Single(c => c.Guid == 4).Radius);
        Assert.Equal(1, log.Warnings); // the fallback, once

        var bare = new HostileCreatureFeed(table, self: 99, log); // no lookup: every Setup radius is unread and every disc assumes 1 m (logged once)
        bare.Fill(P(0, 0, 0x01050000).Global, 100f, into);
        Assert.All(into, c => Assert.Equal(NavCreatures.AggroRadius(10f), c.Radius));
        Assert.Equal(2, log.Warnings);
        var unread = recorded.Entries.Last(e => e.Severity == LogSeverity.Warning).Message;
        Assert.Contains("unread Setup radius", unread, StringComparison.Ordinal); // M5 item 2 k1: named as what it is, not the closed TODO(nav-creature-radius-host) (every host passes SetupRadii since g5)
        Assert.DoesNotContain("TODO(", unread, StringComparison.Ordinal);
    }

    [Fact]
    public void The_awareness_is_the_world_databases_for_the_hunt_grounds_creatures_and_aces_default_otherwise()
    {
        Assert.Equal(74, CreatureAwareness.Count);
        Assert.Equal(10f, CreatureAwareness.MetresOf(7)); // Drudge Skulker
        Assert.Equal(8f, CreatureAwareness.MetresOf(4110)); // Blood Shreth
        Assert.Equal(25f, CreatureAwareness.MetresOf(235)); // Goldenback Tusker
        Assert.Equal(35f, CreatureAwareness.MetresOf(1989)); // Shadow Wisp
        Assert.False(CreatureAwareness.IsPinned(1));
        Assert.Equal(18f, CreatureAwareness.MetresOf(1)); // VisualAwarenessRange_Default
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_runner_replans_once_when_a_creature_walks_onto_the_route_ahead_and_passes_outside_its_disc(bool background)
    {
        using var worker = background ? new ThinkingThread(new RecordingLogSink()) : null;
        var rig = new CreatureRig(20, 96, worker);
        rig.Runner.Start(NavGoal.ToPoint(NavPoint.At(rig.Block, 170, 96)), rig.Body.Now);
        rig.RunFor(1.0); // a straight start: nothing in the way
        Assert.Equal(0, rig.Runner.CreatureReplans);
        var creature = new NavCreature(Drudge, NavPoint.At(rig.Block, 110, 96).Global, NavCreatures.AggroRadius(10f));
        rig.Creatures.Add(creature);

        var nearest = float.MaxValue;
        while (!rig.Runner.IsDone && rig.Body.Now < 40)
        {
            rig.Frame();
            nearest = Math.Min(nearest, Vector2.Distance(NavMap.FromCellFrame(rig.Body.Position).Global, creature.Centre));
        }

        Assert.Equal(NavRunState.Arrived, rig.Runner.State);
        Assert.Equal(1, rig.Runner.CreatureReplans);
        Assert.Equal(background ? 2 : 0, rig.Runner.ThinkingPlans);
        Assert.True(nearest >= creature.Radius - 2f, $"the body came {nearest:F1} m from the creature, its disc {creature.Radius:F1} m");
        Assert.Contains("creatures_max=1 creature_replans=1 creature_min_m=", rig.Runner.VerdictFields(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_creature_the_plan_knew_and_the_runs_own_goal_creature_are_no_replan()
    {
        var known = new CreatureRig(20, 96);
        known.Creatures.Add(new NavCreature(Drudge, NavPoint.At(known.Block, 95, 96).Global, NavCreatures.AggroRadius(10f)));
        known.Runner.Start(NavGoal.ToPoint(NavPoint.At(known.Block, 170, 96)), known.Body.Now);
        known.RunFor(40);
        Assert.Equal(NavRunState.Arrived, known.Runner.State);
        Assert.Equal(0, known.Runner.CreatureReplans);
        Assert.True(known.Runner.CreatureMinMetres >= NavCreatures.AggroRadius(10f) - 2f);

        var seek = new CreatureRig(20, 96);
        seek.Creatures.Add(new NavCreature(Drudge, NavPoint.At(seek.Block, 95, 96).Global, NavCreatures.AggroRadius(10f)));
        seek.Runner.Start(NavGoal.ToObject(Drudge, NavPoint.At(seek.Block, 95, 96), 2f, needSight: false), seek.Body.Now);
        seek.RunFor(20);
        Assert.Equal(NavRunState.Arrived, seek.Runner.State);
        Assert.Equal(0, seek.Runner.CreaturesMax); // the goal is left out of the layer
        Assert.Null(seek.Runner.CreatureMinMetres);

        // so is the creature a spot is beside, and only that one
        var beside = new CreatureRig(20, 96);
        beside.Creatures.Add(new NavCreature(Drudge, NavPoint.At(beside.Block, 95, 96).Global, NavCreatures.AggroRadius(10f)));
        beside.Creatures.Add(new NavCreature(Drudge + 1, NavPoint.At(beside.Block, 60, 130).Global, NavCreatures.AggroRadius(10f)));
        beside.Runner.Start(NavGoal.ToPoint(NavPoint.At(beside.Block, 93, 96)) with { Beside = Drudge }, beside.Body.Now);
        beside.RunFor(20);
        Assert.Equal(NavRunState.Arrived, beside.Runner.State);
        Assert.Equal(1, beside.Runner.CreaturesMax);
        Assert.Equal(0, beside.Runner.CreatureReplans);
    }

    [Fact]
    public void A_warm_runner_with_a_creature_layer_allocates_nothing_a_step_while_it_runs_straight()
    {
        var rig = new CreatureRig(20, 96);
        rig.Creatures.Add(new NavCreature(Drudge, NavPoint.At(rig.Block, 95, 150).Global, NavCreatures.AggroRadius(10f))); // off the route: refreshed, never replanned for
        rig.Runner.Start(NavGoal.ToPoint(NavPoint.At(rig.Block, 170, 96)), rig.Body.Now);
        rig.RunFor(2.0); // the plan, the turn onto the line, the pools grown
        var keys = rig.Runner.KeyChanges;

        long allocated = 0;
        for (var i = 0; i < 60; i++) // two seconds: four refreshes of the layer
        {
            rig.Body.Advance(S5Rig.Dt);
            long before = GC.GetAllocatedBytesForCurrentThread();
            rig.Runner.Step(rig.Body.Now);
            allocated += GC.GetAllocatedBytesForCurrentThread() - before;
            rig.H.Tick(S5Rig.Dt);
        }

        Assert.Equal(keys, rig.Runner.KeyChanges); // straight: no key changed
        Assert.Equal(0, allocated);
    }

    private static float MinDistance(NavRoute route, Vector2 point) => Samples(route, 0.25f).Min(p => Vector2.Distance(p.Global, point));

    private static WorldObject Make(uint guid, uint itemType, uint flags, uint wcid, float x, uint? setup = null, float? scale = null)
    {
        var weenie = new WeenieDesc
        {
            Header = WeenieHeaderFlags.None,
            Name = "creature",
            WeenieClassId = wcid,
            IconId = 0x06000001,
            ItemType = itemType,
            ObjectDescriptionFlags = flags,
        };
        var physics = new PhysicsDesc { Flags = PhysicsDescFlags.None, State = PhysicsState.None, Timestamps = new PhysicsTimestamps(1, 1, 1, 1, 1, 1, 1, 1, 1), SetupId = setup, Scale = scale };
        return new WorldObject(new CreateObjectMsg(guid, ModelData.Empty, physics, weenie), isSelf: false, createdAt: 0)
        {
            Position = new CellFrame(0x01050303, new AcFrame(new Vector3(x, 0f, 0f), Quaternion.Identity)),
        };
    }

    /// <summary>The scripted body over a flat tile with the real planner and a feed the test fills.</summary>
    private sealed class CreatureRig : INavCreatureFeed
    {
        private readonly ThinkingThread? _worker;

        public CreatureRig(float x, float y, ThinkingThread? worker = null)
        {
            _worker = worker;
            H = new ActionHarness(offline: true);
            Body = new S5KinematicBody(x, y, heading: 90f);
            H.Api.Move.Bind(Body, false);
            Runner = new NavRunner(H.Api.Move, Body, new OutdoorPathSource(new PathPlanner(Map(Flat(Block)))), options: new NavRunnerOptions { Thinking = worker }, creatures: this);
        }

        public uint Block { get; } = MovementTestKit.Block.LandBlockId;

        public ActionHarness H { get; }

        public S5KinematicBody Body { get; }

        public NavRunner Runner { get; }

        public List<NavCreature> Creatures { get; } = [];

        public void Fill(Vector2 from, float maxMetres, List<NavCreature> into)
        {
            into.Clear();
            foreach (var c in Creatures)
            {
                if (Vector2.Distance(c.Centre, from) <= maxMetres)
                {
                    into.Add(c);
                }
            }
        }

        public void Frame()
        {
            Body.Advance(S5Rig.Dt);
            _worker?.Pump();
            Runner.Step(Body.Now);
            _worker?.Start(waitMilliseconds: 10_000);
            H.Tick(S5Rig.Dt);
        }

        public void RunFor(double seconds)
        {
            var end = Body.Now + seconds;
            while (Body.Now < end && !Runner.IsDone)
            {
                Frame();
            }
        }
    }
}
