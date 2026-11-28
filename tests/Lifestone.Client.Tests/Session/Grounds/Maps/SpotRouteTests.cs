using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Grounds.Maps;
using Xunit;

namespace Lifestone.Client.Tests.Session.Grounds.Maps;

/// <summary>
/// The route check's walk (docs/dungeon-fit.md, "Routes") on a made-up dungeon of five rooms in a row: the arrival, a locked door (ResistLockpick 162, facing the arrival), a lever room off the arrival, a door only its lever or its
/// plate opens, and a jump. Each named verdict: blocked at a lock her Lockpick does not open, a stop at the lever or the plate, the jump left to the pilot, a locked door opened from behind; and the world's events: a stopped
/// generator's spawns are not judged, while a goal before the switch meets them.
/// </summary>
public sealed class SpotRouteTests
{
    private const uint Arrival = 0x7F000101, Locked = 0x7F000102, LeverRoom = 0x7F000103, Gated = 0x7F000104, Ledge = 0x7F000105;
    private const uint Guardian = 22905, GuardianGen = 0x77F00020;

    private static readonly MapObject Lever = new("lever", 0x77F00010, 2609, "Lever", LeverRoom, new Vector3(0, 8, 0), []);
    private static readonly MapObject Plate = new("plate", 0x77F00011, 2131, "Pressure Plate", LeverRoom, new Vector3(0, 8, 0), []);
    private static readonly MapObject PlateBehind = new("plate", 0x77F00012, 2131, "Pressure Plate", Gated, new Vector3(14, 0, 0), []);
    private static readonly MapObject PlateBeforeDoor = new("plate", 0x77F00013, 2131, "Pressure Plate", Locked, new Vector3(9, 0, 0), []);
    private static readonly MapObject TrapPlate = new("plate", 0x77F00014, 2131, "Pressure Plate", Locked, new Vector3(8, 1, 0), []);
    private static readonly MapObject Trap = new("trap", 0x77F00015, 7562, "Magic trap", Locked, new Vector3(8, 3, 0), [0x77F00014]);

    private static MapWay Way(string kind, uint from, uint to, Vector3 approach, Vector3 push, float? need = null, IReadOnlyList<int>? wakes = null) =>
        new(kind, from, to, approach, push, [], Vector3.Distance(approach, push), 2f, need, null, wakes);

    // The way into the locked room wakes the guardian's slot; with walls, the leg from it to the gated door (ways 0 then 4) meets a plate's wall with no way round.
    private static DungeonMap Map(IReadOnlyList<MapObject> objects, bool guardian = false, bool walled = false) => new(
        new DungeonMapHeader("test-7f00", "Test", DungeonMapJson.Version, 0x7F00, Arrival, Vector3.Zero, 0.3f, null, null),
        [], [], [], [],
        [
            Way("doorway", Arrival, Locked, new Vector3(4, 0, 0), new Vector3(6, 0, 0), wakes: guardian ? [0] : null),
            Way("doorway", Locked, Arrival, new Vector3(6, 0, 0), new Vector3(4, 0, 0)),
            Way("doorway", Arrival, LeverRoom, new Vector3(0, 4, 0), new Vector3(0, 6, 0)),
            Way("doorway", LeverRoom, Arrival, new Vector3(0, 6, 0), new Vector3(0, 4, 0)),
            Way("doorway", Locked, Gated, new Vector3(10, 0, 0), new Vector3(12, 0, 0)),
            Way("jump", Gated, Ledge, new Vector3(16, 0, 0), new Vector3(26, 0, 0), need: 8f),
        ],
        [], [], [], [],
        guardian ? [new MapGenerator(GuardianGen, 28281, Locked, new Vector3(8, 0, 0), 1, 60)] : [],
        guardian ? [new MapSlot(0, GuardianGen, Guardian, "Lich Oppressor", 160, Locked, new Vector3(8, 0, 0), Scattered: true)] : [],
        [], [], objects, Legs: walled ? [new MapLeg(0, 4, null)] : null);

    // The locked door faces the arrival: a player coming from the arrival is in front of it, one coming back is behind it.
    private static RouteDoor LockedDoor() => new(0x77F00001, 1299, "Door", Locked, new Vector3(5, 0, 0), new Vector3(-1, 0, 0), Locked: true, 162, "masterkey", Usable: true, 300, []);

    private static RouteDoor GatedDoor(params MapObject[] links) => new(0x77F00002, 4145, "Door", Gated, new Vector3(11, 0, 0), new Vector3(1, 0, 0), Locked: false, null, null, Usable: false, 60, links);

    // The guardian kills her one time in two alone: a pack she does not survive.
    private static SpotHer Her() => new("Someone", 60, "a test", 0.01, new Dictionary<uint, SpotKill> { [Guardian] = new(Guardian, "Lich Oppressor", 1000, 30, 40, null, [0.5, 0.9, 1, 1, 1, 1]) }) { JumpFlightMetres = 12f, RunMetresPerSecond = 5 };

    private static RouteVerdict Route(int? lockpick, uint goal, RouteDoor gated, (uint, Vector3)? start = null, params MapObject[] objects) =>
        SpotRanking.Route(Map(objects), Her(), [LockedDoor(), gated], new RouteLockpick(lockpick, 0, 20, 0.01), [new RouteGoal("goal", goal, null)], start).Single();

    [Theory]
    [InlineData(162, 117)]
    [InlineData(402, 357)]
    public void A_lock_needs_the_lowest_Lockpick_whose_twenty_tries_fail_at_most_one_time_in_a_hundred(int resist, int needs)
    {
        var pick = new RouteLockpick(needs, 0, 20, 0.01);
        Assert.Equal(needs, pick.Needs(resist));
        Assert.True(pick.Opens(resist));
        Assert.False((pick with { Skill = needs - 1 }).Opens(resist));
        Assert.Equal(0.5, RouteLockpick.Chance(resist, resist), 9); // ACE SkillCheck.GetSkillChance at skill = difficulty
    }

    [Fact]
    public void Each_door_gives_its_named_verdict()
    {
        // Untrained: the locked door stops her, and the report names the Lockpick that opens it.
        var untrained = Route(null, Gated, GatedDoor(Lever), objects: Lever);
        Assert.Equal(SpotRanking.Blocked, untrained.Verdict);
        Assert.Contains(untrained.Notes, n => n.Contains("needs Lockpick 117", StringComparison.Ordinal) && n.Contains("untrained", StringComparison.Ordinal));

        // One point short of the bar, still blocked; at it, through, with the lever's stop (its room is reached first, and the walk back fits the door's 60 s reset at her 5 m/s).
        Assert.Equal(SpotRanking.Blocked, Route(116, Gated, GatedDoor(Lever), objects: Lever).Verdict);
        var picked = Route(117, Gated, GatedDoor(Lever), objects: Lever);
        Assert.Equal(SpotRanking.PassesWithStops, picked.Verdict);
        Assert.Contains(picked.Notes, n => n.Contains("opens by its lever", StringComparison.Ordinal));
        Assert.Contains(picked.Notes, n => n.Contains("within its 60 s reset", StringComparison.Ordinal));
        Assert.Equal([Arrival, Locked, Gated], picked.Rooms);

        // Past the jump with no dats: the map walks it, her body's walk of it is not known yet.
        var jumped = Route(117, Ledge, GatedDoor(Lever), objects: Lever);
        Assert.Equal(SpotRanking.NotKnownYet, jumped.Verdict);
        Assert.Contains(jumped.Notes, n => n.Contains("TODO(route-jumps)", StringComparison.Ordinal));

        // A lever door with no lever she reaches keeps her out by name.
        Assert.Contains(Route(117, Gated, GatedDoor(Lever)).Notes, n => n.Contains("opens only by a lever", StringComparison.Ordinal));
    }

    [Fact]
    public void A_locked_door_opens_to_her_from_behind()
    {
        var back = Route(null, Arrival, GatedDoor(Lever), start: (Locked, new Vector3(7, 0, 0)), objects: Lever);
        Assert.Equal(SpotRanking.Passes, back.Verdict);
        Assert.Contains(back.Notes, n => n.Contains("from behind", StringComparison.Ordinal));
    }

    [Fact]
    public void A_plate_door_opens_after_she_steps_on_its_plate()
    {
        // The plate in the room off the arrival: a stop there, then the door, within its 60 s reset.
        var stepped = Route(117, Gated, GatedDoor(Plate), objects: Plate);
        Assert.Equal(SpotRanking.PassesWithStops, stepped.Verdict);
        Assert.Contains(stepped.Notes, n => n.Contains("opens by its pressure plate", StringComparison.Ordinal));
        Assert.Contains(stepped.Notes, n => n.Contains("the walk from the plate to the door", StringComparison.Ordinal) && n.Contains("within its 60 s reset", StringComparison.Ordinal));

        // The plate past the door is not reached before it.
        var behind = Route(117, Gated, GatedDoor(PlateBehind), objects: PlateBehind);
        Assert.Equal(SpotRanking.Blocked, behind.Verdict);
        Assert.Contains(behind.Notes, n => n.Contains("opens only by a pressure plate", StringComparison.Ordinal));
    }

    [Fact]
    public void A_door_plate_is_walked_over_and_a_trap_plate_stays_a_wall()
    {
        RouteVerdict Walled(params MapObject[] objects) =>
            SpotRanking.Route(Map(objects, walled: true), Her(), [LockedDoor(), GatedDoor(PlateBeforeDoor)], new RouteLockpick(117, 0, 20, 0.01), [new RouteGoal("goal", Gated, null)]).Single();

        // The only plate in the room before the door opens it: the leg across its wall is hers to walk.
        Assert.Equal(SpotRanking.PassesWithStops, Walled(PlateBeforeDoor).Verdict);

        // A trap plate in the same room keeps the room's walls: the walk does not cross it, and the trap is named.
        var trapped = Walled(PlateBeforeDoor, TrapPlate, Trap);
        Assert.Equal(SpotRanking.Blocked, trapped.Verdict);
        Assert.Contains(trapped.Notes, n => n.Contains("TODO(route-trap-plates)", StringComparison.Ordinal) && n.Contains("Magic trap", StringComparison.Ordinal));
    }

    [Fact]
    public void A_goal_is_judged_with_the_spawns_of_its_step()
    {
        // The guardian stands in the locked room before the switch, and is gone after it (its event stopped, its generator's end destruction Destroy).
        var map = Map([Lever], guardian: true);
        var gone = new HashSet<uint> { GuardianGen };
        var judged = SpotRanking.Route(map, Her(), [LockedDoor(), GatedDoor(Lever)], new RouteLockpick(117, 0, 20, 0.01),
            [new RouteGoal("before", Gated, null), new RouteGoal("after", Gated, null, Absent: gone), new RouteGoal("before again", Gated, null)]);
        Assert.Equal(SpotRanking.Blocked, judged[0].Verdict);
        Assert.Contains(judged[0].Notes, n => n.Contains("Lich Oppressor", StringComparison.Ordinal));
        Assert.Equal(SpotRanking.PassesWithStops, judged[1].Verdict);
        Assert.Contains(judged[1].Notes, n => n.StartsWith("not standing at this step", StringComparison.Ordinal) && n.Contains("1 Lich Oppressor", StringComparison.Ordinal));
        Assert.Equal(SpotRanking.Blocked, judged[2].Verdict);
    }

    [Fact]
    public void A_stopped_event_removes_its_spawns_only_by_its_generators_end_destruction()
    {
        var events = new RouteEvents(new Dictionary<string, int> { ["UberGen"] = 3, ["SluiceGen"] = 4, ["Off"] = RouteEvents.StateDisabled });
        (uint, string?, int?)[] gens = [(1, "UberGen", RouteEvents.DestructDestroy), (2, "SluiceGen", 1), (3, null, null), (4, "NotInTheTable", RouteEvents.DestructDestroy), (5, "SluiceGen", RouteEvents.DestructKill)];

        // At world start: an event off never made its spawns; one on did; no event or one the table lacks always runs.
        Assert.Equal([1u], events.Absent(gens).Order());
        Assert.True(events.Start("UberGen"));
        Assert.Empty(events.Absent(gens));

        // Stopped: Destroy and Kill remove the spawns, Nothing leaves them standing.
        Assert.True(events.Stop("UberGen") && events.Stop("SluiceGen"));
        Assert.Equal([1u, 5u], events.Absent(gens).Order());

        // ACE refuses a switch of a disabled event or one the table lacks.
        Assert.False(events.Start("Off"));
        Assert.False(events.Start("NotInTheTable"));
    }

    private static LegProof Proof(MapWay way, bool walked, double damage = 0, float fall = 0f) =>
        new(MapWayLegs.LegOf(way)!, walked, walked ? "she stands in the far room" : "leg-no-landing: no release lands on the far floor", [], way.To, way.Push, 0, walked ? 10f : 0f, fall, 0f, damage, walked ? 1f : 0f, true);

    private static RouteVerdict WithBody(uint goal, Func<MapWay, LegProof?> legs, DungeonMap? map = null, (uint, Vector3)? start = null) =>
        SpotRanking.Route(map ?? Map([Lever]), Her() with { MaxHealth = 264 }, [LockedDoor(), GatedDoor(Lever)], new RouteLockpick(117, 0, 20, 0.01), [new RouteGoal("goal", goal, null)], start, legs: legs).Single();

    /// <summary>
    /// With her body's proof of each way that is no walk (the route check's <c>MapWayLegs</c>): a jump her body walks passes with its numbers named; one it refuses is no way of hers, and the goal past it is blocked with the
    /// refusal; a fall whose damage leaves her under half her health is refused (ACE's falling damage against her 264).
    /// </summary>
    [Fact]
    public void A_leg_is_hers_only_when_her_body_walks_it()
    {
        var walked = WithBody(Ledge, w => w.Kind == "jump" ? Proof(w, walked: true) : null);
        Assert.Equal(SpotRanking.PassesWithStops, walked.Verdict);
        Assert.Contains(walked.Notes, n => n.Contains("walked by her body", StringComparison.Ordinal) && n.Contains("jump bar 1.00", StringComparison.Ordinal));

        var refused = WithBody(Ledge, w => w.Kind == "jump" ? Proof(w, walked: false) : null);
        Assert.Equal(SpotRanking.Blocked, refused.Verdict);
        Assert.Contains(refused.Notes, n => n.Contains("her body refuses it: leg-no-landing", StringComparison.Ordinal));

        var hurt = WithBody(Ledge, w => w.Kind == "jump" ? Proof(w, walked: true, damage: 140, fall: 25f) : null);
        Assert.Equal(SpotRanking.Blocked, hurt.Verdict);
        Assert.Contains(hurt.Notes, n => n.Contains("the fall leaves her under 50", StringComparison.Ordinal) && n.Contains("falling damage 140 of her 264", StringComparison.Ordinal));
    }

    /// <summary>A drop is one way: walked down by her body, the room above is not reached back from below by it.</summary>
    [Fact]
    public void A_one_way_drop_is_not_climbed_back()
    {
        var map = Map([Lever]);
        map = map with { Ways = [.. map.Ways.Where(w => w.Kind != "jump"), new MapWay("drop", Gated, Ledge, new Vector3(16, 0, 0), new Vector3(18, 0, -6), [], 6.3f, null, DropMetres: 6f)] };
        LegProof? Body(MapWay w) => w.Kind == "drop" ? Proof(w, walked: true, fall: 6.3f) : null;
        var down = WithBody(Ledge, Body, map);
        Assert.NotEqual(SpotRanking.Blocked, down.Verdict);
        Assert.Contains(down.Notes, n => n.Contains("a drop of 6 m", StringComparison.Ordinal) && n.Contains("walked by her body", StringComparison.Ordinal));

        var back = WithBody(Gated, Body, map, start: (Ledge, new Vector3(18, 0, -6)));
        Assert.Equal(SpotRanking.Blocked, back.Verdict);
        Assert.Contains(back.Notes, n => n.Contains("the map has no way from", StringComparison.Ordinal));
    }
}
