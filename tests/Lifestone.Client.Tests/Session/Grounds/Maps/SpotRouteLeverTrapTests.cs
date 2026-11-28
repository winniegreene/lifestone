using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Grounds.Maps;
using Xunit;

namespace Lifestone.Client.Tests.Session.Grounds.Maps;

/// <summary>
/// The route check's lever order and trap plates (docs/dungeon-fit.md, "Routes") on made-up dungeons: a lever reached by another way than its door, a chain of lever doors and their resets, and a trap plate she steps on, jumps
/// over or cannot take. The trap numbers are the Keep's own (ace_world: weenies 7561, 7443; spells 1877, 1841) against a made-up sheet.
/// </summary>
public sealed class SpotRouteLeverTrapTests
{
    private const uint A = 0x7E000101, B = 0x7E000102, C = 0x7E000103, F = 0x7E000104, T = 0x7E000105, G = 0x7E000106;

    private static MapWay Way(string kind, uint from, uint to, Vector3 approach, Vector3 push, float? need = null) =>
        new(kind, from, to, approach, push, [], Vector3.Distance(approach, push), 2f, need);

    private static MapWay[] Both(uint a, uint b, Vector3 at, Vector3 beyond) => [Way("doorway", a, b, at, beyond), Way("doorway", b, a, beyond, at)];

    private static DungeonMap Map(IReadOnlyList<MapWay> ways, IReadOnlyList<MapObject> objects, IReadOnlyList<MapLeg>? legs = null) => new(
        new DungeonMapHeader("test-7e00", "Test", DungeonMapJson.Version, 0x7E00, A, Vector3.Zero, 0.3f, null, null),
        [], [], [], [], ways, [], [], [], [], [], [], [], [], objects, Legs: legs);

    private static SpotHer Her() => new("Someone", 80, "a test", 0.01, new Dictionary<uint, SpotKill>()) { JumpFlightMetres = 12f, RunMetresPerSecond = 5, MaxHealth = 264 };

    private static RouteDoor LeverDoor(uint guid, uint cell, Vector3 at, double reset, params MapObject[] levers) => new(guid, 4145, "Door", cell, at, Vector3.Zero, Locked: false, null, null, Usable: false, reset, levers);

    private static MapObject Lever(uint guid, uint cell, Vector3 at) => new("lever", guid, 285, "Lever", cell, at, []);

    // A: the arrival. B lies past door D1 (east); C (north) holds D1's lever and is reached without it; F lies past door D2 (west of A), whose lever stands in B: a chain, and the way back from D2's lever passes D1 again.
    private static readonly MapObject L1 = Lever(0x77E00011, C, new Vector3(0, 20, 0)), L2 = Lever(0x77E00012, B, new Vector3(20, 0, 0));

    private static RouteVerdict Chain(uint goal, double d1Reset, double d2Reset)
    {
        MapWay[] ways = [.. Both(A, B, new Vector3(4, 0, 0), new Vector3(6, 0, 0)), .. Both(A, C, new Vector3(0, 4, 0), new Vector3(0, 6, 0)), .. Both(A, F, new Vector3(-4, 0, 0), new Vector3(-6, 0, 0))];
        RouteDoor[] doors = [LeverDoor(0x77E00001, B, new Vector3(5, 0, 0), d1Reset, L1), LeverDoor(0x77E00002, F, new Vector3(-5, 0, 0), d2Reset, L2)];
        return SpotRanking.Route(Map(ways, [L1, L2]), Her(), doors, new RouteLockpick(null, 0, 20, 0.01), [new RouteGoal("goal", goal, null)]).Single();
    }

    [Fact]
    public void A_lever_reached_by_another_way_opens_its_door_within_the_reset()
    {
        // L1 stands in C, off the arrival: a stop there, then the walk to D1 fits its reset (20 m at 5 m/s is 4 s).
        var b = Chain(B, 60, 60);
        Assert.Equal(SpotRanking.PassesWithStops, b.Verdict);
        Assert.Contains(b.Notes, n => n.Contains("opens by its lever", StringComparison.Ordinal) && n.Contains("0x77E00011", StringComparison.Ordinal));
        Assert.Contains(b.Notes, n => n.Contains("the trip to the lever", StringComparison.Ordinal));
        Assert.Contains(b.Notes, n => n.Contains("within its 60 s reset", StringComparison.Ordinal));

        // A reset shorter than the walk: the door has shut before she reaches it, which the route does not pass.
        var late = Chain(B, 2, 60);
        Assert.Equal(SpotRanking.NotKnownYet, late.Verdict);
        Assert.Contains(late.Notes, n => n.Contains("more than the door's 2 s reset", StringComparison.Ordinal));
    }

    [Fact]
    public void A_chain_of_lever_doors_is_walked_in_order_and_each_reset_is_held()
    {
        // L1 opens D1, behind which L2 stands; L2 opens D2. The way back from L2 to D2 passes D1 again: 52 m from L1 to L2 and on to D1's way, 10 s at 5 m/s.
        var f = Chain(F, 60, 60);
        Assert.Equal(SpotRanking.PassesWithStops, f.Verdict);
        Assert.Contains(f.Notes, n => n.Contains("opens by its lever", StringComparison.Ordinal) && n.Contains("0x77E00012", StringComparison.Ordinal));
        Assert.Contains(f.Notes, n => n.Contains("a chain:", StringComparison.Ordinal) && n.Contains("0x77E00001", StringComparison.Ordinal) && n.Contains("within its 60 s reset", StringComparison.Ordinal));

        // D1 shuts 5 s after its pull: by the time she comes back through it, it is closed.
        var shut = Chain(F, 5, 60);
        Assert.Equal(SpotRanking.NotKnownYet, shut.Verdict);
        Assert.Contains(shut.Notes, n => n.Contains("a chain:", StringComparison.Ordinal) && n.Contains("so it has shut", StringComparison.Ordinal));

        // With no lever for D1, the chain stops at D1 and names where its lever would stand.
        var noLever = SpotRanking.Route(Map([.. Both(A, B, new Vector3(4, 0, 0), new Vector3(6, 0, 0))], [L2]), Her(), [LeverDoor(0x77E00001, B, new Vector3(5, 0, 0), 60, L2)], new RouteLockpick(null, 0, 20, 0.01), [new RouteGoal("goal", B, null)]).Single();
        Assert.Equal(SpotRanking.Blocked, noLever.Verdict);
        Assert.Contains(noLever.Notes, n => n.Contains("it stands behind this door", StringComparison.Ordinal));
    }

    // A to T to G in a row; the leg across T from A's way to G's way meets the plate's wall with no way round (the map's leg 0 to 2). The plate fires the trap linked under it.
    private static readonly MapObject Plate = new("plate", 0x77E00021, 2131, "Pressure Plate", T, new Vector3(8, 0, 0), []);

    private static readonly TrapHer Sheet = new(MagicDefense: 235, BaseMagicDefense: 177, MaxHealth: 264, BaseHealth: 244, MaxMana: 412, SelfBuffs: 40, OtherBuffs: 17, ManaPerSecond: 37);

    private static TrapFire Dispel() => new(0x77E00022, 7561, "Magic trap", new TrapSpell(1877, "Nullify All Magic Other", Beneficial: false, Resistable: false, 0, 0, null, 0, DispelNumber: 99, DispelAlign: 0, DispelMaxPower: 999), 999, null);

    private static TrapFire Flames(int spellcraft, int maxDamage = 70) => new(0x77E00023, 7443, "Flame Barrier Trap", new TrapSpell(1841, "Slithering Flames", false, true, 10, maxDamage, null, 0, null, 0, 0), spellcraft, null);

    private static RouteVerdict Trapped(TrapFire fire, bool jump = false, Func<MapWay, LegProof?>? legs = null)
    {
        MapWay[] ways = [Way("doorway", A, T, new Vector3(4, 0, 0), new Vector3(6, 0, 0)), Way("doorway", T, A, new Vector3(6, 0, 0), new Vector3(4, 0, 0)), Way("doorway", T, G, new Vector3(10, 0, 0), new Vector3(12, 0, 0))];
        if (jump)
        {
            ways = [.. ways, Way("plate-jump", T, G, new Vector3(6.5f, 0, 0), new Vector3(10.5f, 0, 0), need: 4f)];
        }

        var traps = new Dictionary<uint, RouteTrap> { [Plate.Guid] = new(Plate, [fire]) };
        return SpotRanking.Route(Map(ways, [Plate], [new MapLeg(0, 2, null)]), Her(), [], new RouteLockpick(null, 0, 20, 0.01), [new RouteGoal("goal", G, null)], legs: legs, traps: traps, me: Sheet).Single();
    }

    [Fact]
    public void A_trap_plate_with_no_way_round_is_crossed_with_its_cost_named()
    {
        var crossed = Trapped(Dispel());
        Assert.Equal(SpotRanking.PassesWithStops, crossed.Verdict);
        Assert.Contains(crossed.Notes, n => n.Contains("she steps on a trap plate", StringComparison.Ordinal) && n.Contains("Nullify All Magic Other", StringComparison.Ordinal) && n.Contains("she loses her 40 self-buffs", StringComparison.Ordinal));
        Assert.Contains(crossed.Notes, n => n.Contains("a stop after it: rebuff: her 40 self-buffs again", StringComparison.Ordinal));
        Assert.Equal([A, T, G], crossed.Rooms);
    }

    [Fact]
    public void A_way_over_the_trap_by_a_jump_is_taken_before_the_trap()
    {
        LegProof Walked(MapWay w) => new(MapWayLegs.LegOf(w)!, true, "she stands in the far room", [], w.To, w.Push, 0, 10f, 0f, 0f, 0, 1f, true);
        var jumped = Trapped(Dispel(), jump: true, legs: w => MapWayLegs.IsLeg(w) ? Walked(w) : null);
        Assert.Equal(SpotRanking.Passes, jumped.Verdict); // her body walks the jump: no stop, and no trap
        Assert.Contains(jumped.Notes, n => n.Contains("plate-jump", StringComparison.Ordinal) && n.Contains("walked by her body", StringComparison.Ordinal));
        Assert.DoesNotContain(jumped.Notes, n => n.Contains("she steps on a trap plate", StringComparison.Ordinal));
    }

    [Fact]
    public void A_trap_she_cannot_take_stays_a_wall()
    {
        // The Keep's flame barrier: ItemSpellcraft 100 against her Magic Defense 235 lands 1.7 % a projectile; three of ten at 105 take her 264, 0.06 % of the time: hers to take.
        Assert.Equal(SpotRanking.PassesWithStops, Trapped(Flames(100)).Verdict);

        // The same wall of flames cast at ItemSpellcraft 400: most projectiles land, and it kills her past the bar.
        var wall = Trapped(Flames(400));
        Assert.Equal(SpotRanking.Blocked, wall.Verdict);
        Assert.Contains(wall.Notes, n => n.Contains("which she cannot take", StringComparison.Ordinal) && n.Contains("Slithering Flames", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(100, 235, 0.0171)]
    [InlineData(100, 177, 0.0903)]
    [InlineData(9999, 177, 1.0)]
    public void A_trap_spell_lands_by_ACEs_magic_defense_check(int spellcraft, int magicDefense, double lands) =>
        Assert.Equal(lands, RouteTraps.Lands(spellcraft, magicDefense, resistable: true), 4);

    [Fact]
    public void The_death_bound_counts_enough_projectiles_landing()
    {
        Assert.Equal(1.0, RouteTraps.AtLeast(0, 10, 0.5), 9);
        Assert.Equal(1 - Math.Pow(0.9, 10), RouteTraps.AtLeast(1, 10, 0.1), 9);
        Assert.Equal(0.0, RouteTraps.AtLeast(2, 1, 0.9), 9);
        Assert.InRange(RouteTraps.AtLeast(3, 10, 0.0171), 0.0005, 0.0007);
    }

    [Fact]
    public void A_lever_in_no_room_beyond_her_reach_is_named()
    {
        // 6 m above the floor: right under it her top is 4.16 m below, so ACE's cylinder distance is over its UseRadius 2.5.
        Assert.True(SpotRanking.UnderDistance(-66f, new Vector3(72, -48, -60), 0.68f, 1.84f, 0.71f) > 2.5f);
        Assert.True(SpotRanking.UnderDistance(-66f, new Vector3(72, -48, -65), 0.68f, 1.84f, 0.71f) <= 0f);
    }
}
