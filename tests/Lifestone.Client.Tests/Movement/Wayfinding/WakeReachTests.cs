using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Grounds.Maps;
using Xunit;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// The wake planner (docs/session.md section 200.4) (<see cref="WakeReach"/>). Every creature's numbers are the world database's, by a read-only SELECT of ace_world through
/// <c>server\runtime\mariadb-ace.cnf</c> on 2026-11-22 (weenie_properties_float 31 VisualAwarenessRange, 32 AuralAwarenessRange; weenie_properties_int 2 CreatureType, 67 Tolerance, 72 FriendType), and the bestiary's behaviour table
/// holds the same for all 7,848 creature weenies: Armored Tusker 11540 sight 25, type 8, friend type 19; Tusker Guard 1629 sight 25, type 8, friend 19; Silver Tusker 8544 sight 25, Tolerance 2 (Appraise), type 8; Virindi Servant 23
/// sight 16, type 19; Kilif Zefir 2610 sight 26, type 29; Auroch Bull 20 sight 22, Tolerance 64 (Retaliate), type 11; Straw Drudge 2442 sight 0.3, Tolerance 1 (NoAttack). None states an AuralAwarenessRange, so each hears at its
/// sight (ACE's <c>AuralAwarenessRangeSq</c>, Monster_Awareness.cs:395-410 @95ef426d). The bodies are the creature feed's fallback of <see cref="NavCreatures.UnknownCreatureRadiusMetres"/> (a test's geometry: the live feed reads each
/// Setup), hers <see cref="NavCreatures.PlayerRadiusMetres"/>; the reach of 68.2 m is her bolt's, live (Skirmish.Reach.cs: ladder51, 2026-11-17, level 79).
/// </summary>
public sealed class WakeReachTests
{
    private const float Body = NavCreatures.UnknownCreatureRadiusMetres;
    private const float Her = NavCreatures.PlayerRadiusMetres;
    private const float LiveReach = 68.2f;

    private static WakeCreature ArmoredTusker(uint guid, float x, float y, bool onHer = false, float z = float.NaN) => new(guid, 11540, "Armored Tusker", new Vector2(x, y), Body, 25f, 25f, 8, 19, 0, onHer, z);

    private static WakeCreature TuskerGuard(uint guid, float x, float y) => new(guid, 1629, "Tusker Guard", new Vector2(x, y), Body, 25f, 25f, 8, 19, 0);

    private static WakeCreature SilverTusker(uint guid, float x, float y) => new(guid, 8544, "Silver Tusker", new Vector2(x, y), Body, 25f, 25f, 8, 19, 2);

    private static WakeCreature VirindiServant(uint guid, float x, float y) => new(guid, 23, "Virindi Servant", new Vector2(x, y), Body, 16f, 16f, 19, null, 0);

    private static WakeCreature KilifZefir(uint guid, float x, float y) => new(guid, 2610, "Kilif Zefir", new Vector2(x, y), Body, 26f, 26f, 29, null, 0);

    private static WakeCreature AurochBull(uint guid, float x, float y) => new(guid, 20, "Auroch Bull", new Vector2(x, y), Body, 22f, 22f, 11, 12, 64);

    private static WakeCreature StrawDrudge(uint guid, float x, float y) => new(guid, 2442, "Straw Drudge", new Vector2(x, y), Body, 0.3f, 0.3f, 3, null, 1);

    /// <summary>A straight road east from her, 200 m (outdoors: no heights).</summary>
    private static List<WakePoint> Road(float length = 200f) => [new(Vector2.Zero), new(new Vector2(length, 0f))];

    [Fact]
    public void The_disc_is_her_sight_plus_both_bodies_and_the_masks_are_ACEs()
    {
        Assert.Equal(25f + Body + Her, ArmoredTusker(1, 0, 0).Disc(Her), 4);
        Assert.Equal(NavCreatures.AggroRadius(25f, Body), ArmoredTusker(1, 0, 0).Disc(Her), 4); // the walker's own disc, the same numbers
        Assert.Equal(1 | 2 | 8 | 64 | 128, WakeReach.WakeBlockingTolerance); // PlayerCombatPet_MoveExclude, Creature_Combat.cs:1101
        Assert.Equal(1 | 8, WakeReach.AlertBlockingTolerance); // AlertExclude, Creature_Combat.cs:1116
        Assert.Equal(SpotFacts.WakeBlockingTolerance, WakeReach.WakeBlockingTolerance);
        Assert.Equal(SpotFacts.AlertBlockingTolerance, WakeReach.AlertBlockingTolerance);
    }

    /// <summary>
    /// A leg that starts inside a disc (live: run-fresh-m6r7p step3-levelup.log 05:10:46.985, the villa hop from Sawato 0.1 m inside a Mosswart Cynic's 25.3 m disc: "the route enters its disc of 25.3 m 0.0 m ahead", and the hop
    /// failed at its start). A route that leaves with no step nearer the creature is on its way out, not a meeting; a step nearer while inside is met where it begins; a route that leaves and comes back is met where it comes back in.
    /// Fails before: every route starting inside the disc was met at 0.0 m.
    /// </summary>
    [Theory]
    [InlineData("away", -1f, null)]
    [InlineData("along its edge", 0f, null)]
    [InlineData("towards it", 1f, 0f)]
    [InlineData("out and back", -2f, 19.9f)]
    public void A_route_that_starts_inside_a_disc_and_leaves_it_is_not_a_meeting(string how, float side, float? metAt)
    {
        var disc = ArmoredTusker(1, 0, 0).Disc(Her);
        var inside = disc - 0.1f;
        var (creature, route) = side switch
        {
            0f => (ArmoredTusker(1, 0, inside), Road()),
            -2f => (ArmoredTusker(1, -inside, 0), new List<WakePoint> { new(Vector2.Zero), new(new Vector2(10f, 0f)), new(new Vector2(-60f, 0f)) }),
            _ => (ArmoredTusker(1, side * inside, 0), Road()),
        };

        var plan = WakeReach.Plan(route, [creature]);

        if (metAt is not { } arc)
        {
            Assert.True(plan.Groups.Count == 0, how);
            Assert.True(Assert.Single(plan.Bypassed).ClearanceMetres < 0f, how); // she stands inside it as she leaves
            return;
        }

        Assert.Equal(arc, Assert.Single(plan.Groups).EntryArcMetres, 3);
    }

    [Fact]
    public void A_creature_the_road_passes_outside_its_disc_is_bypassed_with_its_clearance()
    {
        var plan = WakeReach.Plan(Road(), [ArmoredTusker(1, 100, 40)]);

        Assert.Empty(plan.Groups);
        var b = Assert.Single(plan.Bypassed);
        Assert.Equal(40f, b.ClosestMetres, 3);
        Assert.Equal(100f, b.ClosestArcMetres, 3);
        Assert.Equal(40f - (25f + Body + Her), b.ClearanceMetres, 3);
    }

    [Fact]
    public void The_first_disc_the_road_enters_is_a_waker_and_it_calls_its_kind_and_its_friend_kind_within_their_hearing()
    {
        var armored = ArmoredTusker(1, 100, 10);
        var guard = TuskerGuard(2, 110, 25); // its kind (8): 18.0 m centre to centre, 16.0 m cylinder to cylinder, within its 25 m
        var virindi = VirindiServant(3, 90, 22); // the armored tusker's friend type (19): 15.6 m, 13.6 m between the bodies, within its 16 m
        var farVirindi = VirindiServant(4, 130, 40); // 42.4 m off: beyond its 16 m, sleeps (and its own disc, 17.5 m round y 40, is clear of the road)
        var zefir = KilifZefir(5, 150, 20); // no kin: its own disc (27.5 m) is the road's second group
        var plan = WakeReach.Plan(Road(), [zefir, farVirindi, virindi, guard, armored]);

        Assert.Equal(2, plan.Groups.Count);
        var first = plan.Groups[0];
        Assert.Equal(1u, first.Waker.Guid);
        var disc = 25f + Body + Her;
        Assert.Equal(100f - MathF.Sqrt((disc * disc) - 100f), first.EntryArcMetres, 3); // the exact entry: ACE wakes at <=
        Assert.Equal([2u, 3u], first.Friends.Select(f => f.Creature.Guid));
        Assert.Equal(Vector2.Distance(armored.Centre, guard.Centre) - (2 * Body), first.Friends[0].CallMetres, 3);
        Assert.Equal(3, first.Count);
        Assert.Equal("00000001,00000002,00000003", first.Key);

        var second = plan.Groups[1];
        Assert.Equal(5u, second.Waker.Guid);
        Assert.Empty(second.Friends);
        Assert.True(second.EntryArcMetres > first.EntryArcMetres);

        var far = Assert.Single(plan.Bypassed);
        Assert.Equal(4u, far.Creature.Guid);
    }

    [Fact]
    public void A_tolerance_that_keeps_a_creature_idle_on_approach_gives_no_disc_but_a_call_still_wakes_one_that_answers()
    {
        // the Silver Tusker 8544's Appraise (2) and the Auroch Bull's Retaliate (64) keep them idle as she passes (PlayerCombatPet_MoveExclude); neither bit is in AlertExclude, so a kin's call wakes them
        var silverAlone = WakeReach.Plan(Road(), [SilverTusker(1, 100, 5)]);
        Assert.Empty(silverAlone.Groups);
        Assert.Equal(1u, Assert.Single(silverAlone.NeverWake).Creature.Guid);
        Assert.True(SilverTusker(1, 0, 0).Answers);

        var called = WakeReach.Plan(Road(), [SilverTusker(1, 110, 5), ArmoredTusker(2, 100, 10)]);
        var group = Assert.Single(called.Groups);
        Assert.Equal(2u, group.Waker.Guid);
        Assert.Equal(1u, Assert.Single(group.Friends).Creature.Guid); // its kind's call wakes it
        Assert.Empty(called.NeverWake);

        // the Straw Drudge's NoAttack (1) keeps it idle and deaf; the Auroch Bull is no kin of a tusker: both sleep
        var deaf = WakeReach.Plan(Road(), [StrawDrudge(1, 100, 0.5f), AurochBull(3, 105, 3), ArmoredTusker(2, 100, 10)]);
        Assert.Empty(Assert.Single(deaf.Groups).Friends);
        Assert.Equal([1u, 3u], deaf.NeverWake.Select(i => i.Creature.Guid).Order());
        Assert.False(StrawDrudge(1, 0, 0).Answers);
    }

    [Fact]
    public void A_friend_already_woken_by_an_earlier_group_is_no_waker_and_no_friend_again()
    {
        var plan = WakeReach.Plan(Road(), [ArmoredTusker(1, 60, 10), ArmoredTusker(2, 80, 10), ArmoredTusker(3, 120, 10)]);

        // 1 wakes first and calls 2 (20 m apart, 18 m between the bodies) but not 3 (60 m); 3 is the road's second waker, and 2, awake already, is in neither
        Assert.Equal(2, plan.Groups.Count);
        Assert.Equal(1u, plan.Groups[0].Waker.Guid);
        Assert.Equal([2u], plan.Groups[0].Friends.Select(f => f.Creature.Guid));
        Assert.Equal(3u, plan.Groups[1].Waker.Guid);
        Assert.Empty(plan.Groups[1].Friends);
    }

    [Fact]
    public void A_creature_already_on_her_is_left_to_the_run_past_and_calls_nobody()
    {
        var plan = WakeReach.Plan(Road(), [ArmoredTusker(1, 30, 5, onHer: true), ArmoredTusker(2, 45, 5)]);

        Assert.Equal(1, plan.OnHer);
        var group = Assert.Single(plan.Groups);
        Assert.Equal(2u, group.Waker.Guid);
        Assert.Empty(group.Friends); // the one on her is awake: no call wakes it again
    }

    [Fact]
    public void The_spot_is_the_farthest_point_before_the_disc_from_which_her_bolt_reaches_the_waker()
    {
        var armored = ArmoredTusker(1, 100, 10);
        var plan = WakeReach.Plan(Road(), [armored], new WakeReachOptions { ReachMetres = LiveReach });

        var spot = Assert.Single(plan.Groups).Spot!.Value;
        Assert.True(spot.InReach);
        Assert.True(spot.Clear);
        Assert.True(spot.WakerMetres <= LiveReach);
        var farthest = 100f - MathF.Sqrt((LiveReach * LiveReach) - 100f); // 32.5 m along: the road's point at her reach
        Assert.InRange(spot.ArcMetres, farthest, farthest + NavCreatures.SampleMetres); // the search's step
        Assert.Contains("within her reach 68.2 m, the farthest such point", spot.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void With_the_line_read_the_spot_is_the_farthest_point_in_reach_from_which_her_bolt_flies_clear()
    {
        // run 20, 13:47:12 UTC: a spot 66.0 m from a Tusker Guard was chosen by reach alone and the shot check at it found her bolt stopped 9.7 m out. Here a ridge stops every line from the road short of x = 50 m,
        // where reach alone would stop her at 32.5 m
        var armored = ArmoredTusker(1, 100, 10);
        var plan = WakeReach.Plan(Road(), [armored], new WakeReachOptions { ReachMetres = LiveReach, LineClear = (p, _) => p.At.X >= 50f });

        var spot = Assert.Single(plan.Groups).Spot!.Value;
        Assert.True(spot.InReach);
        Assert.False(spot.LineBlocked);
        Assert.InRange(spot.ArcMetres, 50f, 50f + 2f); // the farthest swept point with a line: the sweeps keep 2 m apart
        Assert.True(spot.WakerMetres <= LiveReach);
        Assert.Contains("with a clear line for her bolt (", spot.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void With_no_line_from_any_point_in_reach_there_is_no_spot_to_pull_from()
    {
        var plan = WakeReach.Plan(Road(), [ArmoredTusker(1, 100, 10)], new WakeReachOptions { ReachMetres = LiveReach, LineClear = (_, _) => false });

        var spot = Assert.Single(plan.Groups).Spot!.Value;
        Assert.True(spot.LineBlocked);
        Assert.False(spot.InReach);
        Assert.StartsWith("none: ", spot.Why, StringComparison.Ordinal);
        Assert.Contains("within her reach 68.2 m, and her bolt has no clear line to it from any (", spot.Why, StringComparison.Ordinal);
        Assert.EndsWith("no spot to pull from", spot.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void The_spot_may_stand_in_the_disc_of_a_group_met_before_but_never_behind_its_entry()
    {
        // a Kilif Zefir at (40, 0) holds the road from 12.5 m (its disc 27.5 m): the road's first group; the tusker at (100, 10) the second, its window from the Zefir's entry to 2 m short of its own disc
        var zefir = KilifZefir(2, 40, 0);
        var plan = WakeReach.Plan(Road(), [ArmoredTusker(1, 100, 10), zefir], new WakeReachOptions { ReachMetres = LiveReach });

        Assert.Equal(2, plan.Groups.Count);
        var first = plan.Groups[0];
        Assert.Equal(2u, first.Waker.Guid);
        Assert.Equal(40f - zefir.Disc(Her), first.EntryArcMetres, 3);
        var spot = plan.Groups[1].Spot!.Value;
        var farthest = 100f - MathF.Sqrt((LiveReach * LiveReach) - 100f);
        Assert.InRange(spot.ArcMetres, farthest, farthest + NavCreatures.SampleMetres); // 33.0 m: inside the Zefir's disc, which is awake by then (its group comes first)
        Assert.True(Vector2.Distance(spot.At, zefir.Centre) < zefir.Disc(Her));
        Assert.True(spot.Clear);

        // with a reach of 100 m the farthest point in reach would be behind the Zefir's entry: the window stops there
        var wide = WakeReach.Plan(Road(), [ArmoredTusker(1, 100, 10), zefir], new WakeReachOptions { ReachMetres = 100f });
        Assert.Equal(wide.Groups[0].EntryArcMetres, wide.Groups[1].Spot!.Value.ArcMetres, 3);
    }

    [Fact]
    public void A_creature_that_never_wakes_on_approach_does_not_hold_the_spot_back()
    {
        // the Silver Tusker 8544 at (40, 3) (Appraise: idle as she passes) covers the road from 13.7 m to 66.3 m; 60.4 m from the tusker centre to centre (58.4 m between the bodies), beyond its 25 m hearing: no friend. The spot is the same as with no Silver Tusker
        var silver = SilverTusker(2, 40, 3);
        var plan = WakeReach.Plan(Road(), [ArmoredTusker(1, 100, 10), silver], new WakeReachOptions { ReachMetres = LiveReach });

        var group = Assert.Single(plan.Groups);
        Assert.Empty(group.Friends);
        var spot = group.Spot!.Value;
        Assert.True(spot.Clear);
        Assert.True(Vector2.Distance(spot.At, silver.Centre) < silver.Disc(Her)); // inside its disc: it does not wake there
        var alone = WakeReach.Plan(Road(), [ArmoredTusker(1, 100, 10)], new WakeReachOptions { ReachMetres = LiveReach });
        Assert.Equal(alone.Groups[0].Spot!.Value.ArcMetres, spot.ArcMetres, 3);
        Assert.Equal(2u, Assert.Single(plan.NeverWake).Creature.Guid);
    }

    [Fact]
    public void Indoors_the_spot_counts_only_the_discs_of_its_storey()
    {
        // a corridor east at height 0; a tusker a storey up at (40, 3) would hold the corridor from 13.7 m to 66.3 m; on its own storey it is not met, and the spot behind the tusker at (100, 10) is unchanged
        List<WakePoint> corridor = [new(Vector2.Zero, 0f), new(new Vector2(200f, 0f), 0f)];
        var plan = WakeReach.Plan(corridor, [ArmoredTusker(1, 100, 10, z: 0f), ArmoredTusker(2, 40, 3, z: NavCreatures.StoreyHeightMetres)], new WakeReachOptions { ReachMetres = LiveReach });

        var group = Assert.Single(plan.Groups);
        Assert.Equal(1u, group.Waker.Guid);
        Assert.True(group.Spot!.Value.Clear);
        Assert.InRange(group.Spot.Value.ArcMetres, 100f - MathF.Sqrt((LiveReach * LiveReach) - 100f), 100f - MathF.Sqrt((LiveReach * LiveReach) - 100f) + NavCreatures.SampleMetres);
    }

    [Fact]
    public void With_her_reach_unread_or_short_the_spot_is_the_clear_point_nearest_the_disc()
    {
        var plan = WakeReach.Plan(Road(), [ArmoredTusker(1, 100, 10)]);
        var spot = Assert.Single(plan.Groups).Spot!.Value;
        Assert.False(spot.InReach);
        Assert.True(spot.Clear);
        Assert.Equal(plan.Groups[0].EntryArcMetres - NavRunner.SkipOffRouteMetres, spot.ArcMetres, 3);
        Assert.Contains("her reach is not read", spot.Why, StringComparison.Ordinal);

        var shortReach = WakeReach.Plan(Road(), [ArmoredTusker(1, 100, 10)], new WakeReachOptions { ReachMetres = 20f });
        var near = Assert.Single(shortReach.Groups).Spot!.Value;
        Assert.False(near.InReach);
        Assert.Contains("beyond her reach 20.0 m from every clear point", near.Why, StringComparison.Ordinal);
    }

    /// <summary>
    /// Her stand keeps the walls' margin off every disc still asleep (<see cref="WalkAwareness.WallMarginMetres"/>): the walk to the spot and the walk on from it run up to <see cref="NavRunner.CrossTrackMetres"/> off the route. A Kilif
    /// Zefir 28.2 m off the road at x = 33 (its disc 27.5 m) sleeps as she passes; the farthest point in reach before the tusker's disc, 32.5 m along, stands 0.7 m outside its disc. On master that is the spot.
    /// </summary>
    [Fact]
    public void The_spot_keeps_the_walls_margin_off_a_disc_still_asleep()
    {
        var zefir = KilifZefir(2, 33, -(27.5f + 0.7f));
        var plan = WakeReach.Plan(Road(), [ArmoredTusker(1, 100, 10), zefir], new WakeReachOptions { ReachMetres = LiveReach });

        var spot = Assert.Single(plan.Groups).Spot!.Value;
        Assert.True(spot.Clear);
        Assert.True(Vector2.Distance(spot.At, zefir.Centre) > zefir.Disc(Her) + NavCreatures.SampleMetres + NavRunner.CrossTrackMetres, $"the spot stands {Vector2.Distance(spot.At, zefir.Centre) - zefir.Disc(Her):F2} m outside the Zefir's disc");
        Assert.True(spot.WakerMetres <= LiveReach);
    }

    [Fact]
    public void Standing_inside_a_disc_already_the_fight_opens_where_she_stands()
    {
        var plan = WakeReach.Plan(Road(), [ArmoredTusker(1, 10, 5)], new WakeReachOptions { ReachMetres = LiveReach });
        var group = Assert.Single(plan.Groups);
        Assert.Equal(0f, group.EntryArcMetres);
        var spot = group.Spot!.Value;
        Assert.Equal(0f, spot.ArcMetres);
        Assert.False(spot.Clear);
        Assert.Contains("she stands inside its disc already", spot.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void Indoors_a_creature_a_storey_away_is_not_met_and_hears_no_call()
    {
        // the one above at (60, 5) would be the corridor's first disc (from 34.0 m) and, 20 m from the one below, 18 m between the bodies, within its 25 m hearing; a storey up it is neither
        List<WakePoint> corridor = [new(Vector2.Zero, 0f), new(new Vector2(100f, 0f), 0f)];
        var above = ArmoredTusker(1, 60, 5, z: NavCreatures.StoreyHeightMetres);
        var same = ArmoredTusker(2, 80, 5, z: 0.5f);

        var plan = WakeReach.Plan(corridor, [above, same]);

        var group = Assert.Single(plan.Groups);
        Assert.Equal(2u, group.Waker.Guid);
        Assert.Empty(group.Friends);
        var b = Assert.Single(plan.Bypassed);
        Assert.Equal(1u, b.Creature.Guid);
        Assert.True(float.IsPositiveInfinity(b.ClosestMetres)); // no segment of its storey: no pass to count
    }

    [Fact]
    public void A_bent_route_is_measured_along_its_segments()
    {
        List<WakePoint> bend = [new(Vector2.Zero), new(new Vector2(100f, 0f)), new(new Vector2(100f, 100f))];
        var plan = WakeReach.Plan(bend, [ArmoredTusker(1, 120, 60)]);

        var group = Assert.Single(plan.Groups);
        var disc = 25f + Body + Her;
        Assert.Equal(100f + 60f - MathF.Sqrt((disc * disc) - 400f), group.EntryArcMetres, 3); // the second segment, 20 m off it
        Assert.Equal(200f, plan.RouteMetres, 3);
    }

    [Fact]
    public void No_route_no_plan()
    {
        var plan = WakeReach.Plan([], [ArmoredTusker(1, 0, 0)]);
        Assert.Same(WakeReachPlan.Empty, plan);
    }

    /// <summary>
    /// The openers (docs/session.md section 200.4): the tusker at (100, 10) calls one at (100, 30) and one at (120, 10), 20 m off each (18 m between the bodies, within their 25 m hearing); those two are 28.3 m apart (26.3 m between the
    /// bodies), beyond each other's hearing. So opening on either edge one wakes two, not three: a piece.
    /// </summary>
    [Fact]
    public void Each_member_is_an_opener_with_the_creatures_its_own_call_wakes()
    {
        var plan = WakeReach.Plan(Road(), [ArmoredTusker(1, 100, 10), ArmoredTusker(2, 100, 30), ArmoredTusker(3, 120, 10)], new WakeReachOptions { ReachMetres = LiveReach });

        var group = Assert.Single(plan.Groups);
        Assert.Equal(3, group.Count);
        Assert.Equal([1u, 2u, 3u], group.Openers.Select(o => o.Target.Guid));
        Assert.Equal([2u, 3u], group.Openers[0].Calls.Select(c => c.Creature.Guid)); // the waker's: the group's friends
        Assert.Equal(group.Spot, group.Openers[0].Spot);
        Assert.Equal([1u], group.Openers[1].Calls.Select(c => c.Creature.Guid));
        Assert.Equal([1u], group.Openers[2].Calls.Select(c => c.Creature.Guid));
        Assert.All(group.Openers, o => Assert.True(o.Opens));

        var piece = group.Openers[1].AsGroup(group);
        Assert.Equal(2u, piece.Waker.Guid);
        Assert.Equal(2, piece.Count);
        Assert.Equal("00000002,00000001", piece.Key);
        var spot = piece.Spot!.Value;
        Assert.True(spot.Clear);
        Assert.True(spot.InReach);
        Assert.True(spot.ArcMetres <= group.EntryArcMetres - NavRunner.SkipOffRouteMetres); // short of the whole group's first disc: the waker sleeps
        Assert.Equal(Vector2.Distance(spot.At, new Vector2(100, 30)), spot.WakerMetres, 3); // measured to the one she opens on
    }

    [Fact]
    public void Her_bolt_wakes_any_creature_but_one_whose_Tolerance_holds_NoAttack_or_Monster()
    {
        Assert.Equal(1 | 128, WakeReach.BoltBlockingTolerance); // PlayerCombatPet_RetaliateExclude, Creature_Combat.cs:1111, read by OnAttackMonster
        Assert.True(new WakeOpener(SilverTusker(1, 0, 0), 1f, [], null).Opens); // Appraise: idle as she passes, but a bolt wakes it
        Assert.True(new WakeOpener(AurochBull(2, 0, 0), 1f, [], null).Opens); // Retaliate: the same
        Assert.False(new WakeOpener(StrawDrudge(3, 0, 0), 1f, [], null).Opens); // NoAttack: never
    }

    [Fact]
    public void A_creature_of_an_earlier_group_is_no_call_of_a_later_opener()
    {
        // the first tusker's group (1 and 2) comes first on the road; the second group's waker (3, at 140) calls 4 at (150, 20); 2 at (125, 10) is 15 m from 3 but awake by then
        var plan = WakeReach.Plan(Road(), [ArmoredTusker(1, 105, 10), ArmoredTusker(2, 125, 10), ArmoredTusker(3, 140, 10), ArmoredTusker(4, 150, 20)]);

        Assert.Equal(2, plan.Groups.Count);
        Assert.Equal([2u], plan.Groups[0].Friends.Select(f => f.Creature.Guid));
        var second = plan.Groups[1];
        Assert.Equal(3u, second.Waker.Guid);
        Assert.Equal([4u], second.Friends.Select(f => f.Creature.Guid));
        Assert.Equal([3u], second.Openers[1].Calls.Select(c => c.Creature.Guid)); // 4's call: 3 only; 2 is of the group before
    }
}
