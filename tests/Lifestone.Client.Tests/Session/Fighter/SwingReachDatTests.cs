using System.Numerics;
using Lifestone.Client.Avatars;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Data.Animation;
using Lifestone.Data.Models;
using Lifestone.Data.Physics;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.Textures;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;
using Lifestone.Net.Types;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>The reach over a real dungeon, and the server's figures that come from the dats.</summary>
public sealed class SwingReachDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const uint Target = SwingScriptRig.Target;

    /// <summary>
    /// ACE's <c>MotionTable.GetTurnSpeed</c> reads the turn speed from the default stance's TurnRight cycle, and <c>Creature.GetRotateDelay</c> waits pi / speed for half a circle. A player waits that divided by his <c>RunFactor</c>, 1.5
    /// (<c>Player.GetRotateDelay</c>, Player_Location.cs:795-804 @95ef426d).
    /// </summary>
    [RequiresDatsFact]
    public void Half_a_turn_takes_a_human_no_longer_than_the_wait_for_a_second_end()
    {
        var human = AvatarSources.FromDats(fixture.Dats, new TextureLoader(fixture.Dats), new GfxObjMeshCache(fixture.Dats)).GetMotionTable(0x09000001)!;
        var speed = Math.Abs(human.Cycles[MotionTableData.Key(human.DefaultStyle, MotionCommands.TurnRight)].Omega.Z);
        const double RunFactor = 1.5;
        var half = Math.PI / speed / RunFactor;
        output.WriteLine($"the human turn speed is {speed} radians a second: a player's half circle takes {half:0.000} s");
        Assert.InRange(half, SwingHold.HalfTurnSeconds - 0.1, SwingHold.HalfTurnSeconds);
    }

    /// <summary>In the Holtburg Redoubt a target stands on a block beside the entry, 0.92 m up and 3.1 m off. ACE's body can not step up there, so the server would run him against the block, though a flight at half his height passes over its edge.</summary>
    [RequiresDatsFact]
    public void A_block_in_the_redoubt_is_in_the_way()
    {
        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(fixture.Dats).Build(new LandblockCoord(0x01, 0x63)));
        var rig = new SwingScriptRig();
        var shots = new PhysicsShotCheck(() => world, fixture.Dats);
        rig.A.Api.UseShots(shots);
        rig.Me.At = new CellFrame(0x016301AC, new AcFrame(new Vector3(140, -42, 0), Quaternion.Identity));
        var on = shots.FloorUnder(rig, new CellFrame(0x016301AC, new AcFrame(new Vector3(144, -44, 0.92f), Quaternion.Identity)))!.Value;
        rig.Put(Target, new AcPosition(on.CellId, on.Origin, Quaternion.Identity));
        var reading = SwingReach.Read(rig, Target);
        Assert.InRange(reading.Metres, SwingReach.MeleeMetres, SwingReach.StickyMetres);
        Assert.Equal(SwingGap.NoLine, reading.Gap);
        Assert.Contains("floor between", reading.Why, StringComparison.Ordinal);

        rig.Put(Target, new AcPosition(0x016301AC, new Vector3(140, -38, 0), Quaternion.Identity));
        Assert.True(SwingReach.Read(rig, Target).InReach);
    }

    /// <summary>In the Holtburg Redoubt a bridge runs over a hall. A drudge down there is seen 7 m off and is 88 m away on foot.</summary>
    [RequiresDatsFact]
    public void What_is_seen_from_a_bridge_on_the_floor_below_is_far_round_on_foot()
    {
        const uint Bridge = 0x0163019B, Next = 0x016301A3, Below = 0x01630185, HallsNext = 0x01630183;
        var ground = GroundCatalog.Get("holtburg-redoubt");
        var graph = GroundRooms.GraphOf(LandblockCellSet.Load(new CellStructureLibrary(fixture.Dats), GroundRooms.CoordOf(ground)), ground);
        var metres = GroundTour.RoomMetres(graph);
        var round = GroundTour.FarRound(graph);
        foreach (var (from, to) in new[] { (Bridge, Next), (Bridge, Below), (Below, HallsNext) })
        {
            output.WriteLine($"0x{from:X8} at {graph.RoomFrame(from)?.Origin} (its cell {graph.Cells.GetCell(from)?.Frame.Origin}) to 0x{to:X8} at {graph.RoomFrame(to)?.Origin}: {metres(from, to):0.0} m on foot, far round {round(from, to)}");
        }

        Assert.True(round(Bridge, Below) && round(Below, Bridge));
        Assert.False(round(Bridge, Next) || round(Below, HallsNext) || round(Bridge, Bridge));
        Assert.False(round(Bridge, 0x01050100), "no way is known to a room of another place");
    }

    /// <summary>On a hillside he swings down at a target as he swings up at one, and he is sent to a place on his own side of it. The line follows the ground: a flight level with the target's feet runs into the hill.</summary>
    [RequiresDatsFact]
    public void On_a_hillside_the_line_is_as_clear_downhill_as_uphill()
    {
        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(fixture.Dats).Build(new LandblockCoord(0xA9, 0xB4)));
        var shots = new PhysicsShotCheck(() => world, fixture.Dats);
        var rig = new SwingScriptRig();
        rig.A.Api.UseShots(shots);
        var corner = new CellFrame(0xA9B40001, new AcFrame(Vector3.Zero, Quaternion.Identity));

        var (pairs, down, up, stands, ownSide) = (0, 0, 0, 0, 0);
        for (var i = 0; i < 27 * 27; i++)
        {
            if (Ground(corner, new Vector2(18 + (i % 27 * 6), 18 + (i / 27 * 6))) is not { } low)
            {
                continue;
            }

            for (var h = 0; h < 8; h++)
            {
                var (sin, cos) = MathF.SinCos(h * MathF.Tau / 8);
                if (Ground(low, new Vector2(sin * 4f, cos * 4f)) is not { } high || high.Origin.Z - low.Origin.Z < 0.35f * 4f)
                {
                    continue;
                }

                pairs++;
                up += Read(low, high).InReach ? 1 : 0;
                down += Read(high, low).InReach ? 1 : 0;

                // From 8 m farther up the same way.
                if (Ground(low, new Vector2(sin * 12f, cos * 12f)) is { } far && Read(far, low).Gap == SwingGap.TooFar && SwingReach.StandFor(rig, Target) is { } stand)
                {
                    stands++;
                    ownSide += Vector2.Dot(Level(low.GetOffset(stand)), new Vector2(sin, cos)) > 0 ? 1 : 0;
                    Assert.True(Read(stand, low).InReach, $"from {stand.Origin} to {low.Origin}");
                }
            }
        }

        output.WriteLine($"{pairs} pair(s) on a slope of 0.35 or more: in reach uphill {up}, downhill {down}; {stands} place(s) to stand, {ownSide} on his side");
        Assert.True(up > 100);
        Assert.InRange(down, 0.95 * up, 1.05 * up);
        Assert.InRange(ownSide, 0.95 * stands, stands);

        CellFrame? Ground(CellFrame from, Vector2 offset) => shots.GroundAt(in from, offset) is { } at ? shots.FloorUnder(rig, in at) : null;

        SwingReading Read(CellFrame here, CellFrame there)
        {
            rig.Me.At = here;
            rig.Put(Target, new AcPosition(there.CellId, there.Origin, Quaternion.Identity));
            return SwingReach.Read(rig, Target);
        }

        static Vector2 Level(Vector3 offset) => new(offset.X, offset.Y);
    }

    /// <summary>Wherever a target stands near one of the den's places, the place named is one the server swings from, and rock hides some of the targets from him.</summary>
    [RequiresDatsFact]
    public void The_place_to_walk_to_is_one_the_server_swings_from()
    {
        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(fixture.Dats).Build(new LandblockCoord(1, 5)));
        var shots = new PhysicsShotCheck(() => world, fixture.Dats);
        var rig = new SwingScriptRig();
        rig.A.Api.UseShots(shots);

        // The den's floor from its arrival place on, in steps of 3 m.
        var places = new List<CellFrame> { new(0x01050375, new AcFrame(new Vector3(100.43f, -208.92f, 0.03f), Quaternion.Identity)) };
        for (var i = 0; i < places.Count && places.Count < 120; i++)
        {
            for (var h = 0; h < 8; h++)
            {
                if (Floor(places[i], h * MathF.Tau / 8, 3f) is { } next && places.TrueForAll(p => p.GetOffset(next).Length() > 2.5f))
                {
                    places.Add(next);
                }
            }
        }

        var (hidden, far, stands, none) = (0, 0, 0, 0);
        foreach (var here in places)
        {
            for (var h = 0; h < 12; h++)
            {
                foreach (var metres in new[] { 2f, 3.5f, 6f })
                {
                    rig.Me.At = here;
                    if (Floor(here, h * MathF.Tau / 12, metres) is not { } there)
                    {
                        continue;
                    }

                    rig.Put(Target, new AcPosition(there.CellId, there.Origin, Quaternion.Identity));
                    var gap = SwingReach.Read(rig, Target).Gap;
                    hidden += gap == SwingGap.NoLine ? 1 : 0;
                    far += gap == SwingGap.TooFar ? 1 : 0;
                    if (SwingReach.StandFor(rig, Target) is not { } stand)
                    {
                        none++;
                        continue;
                    }

                    stands++;
                    rig.Me.At = stand;
                    var reading = SwingReach.Read(rig, Target);
                    Assert.True(reading.InReach, $"from {stand.Origin} to {there.Origin}: {reading.Why}");
                }
            }
        }

        output.WriteLine($"{places.Count} place(s): {stands} place(s) to stand, {none} target(s) with none, {hidden} behind rock, {far} too far");
        Assert.True(hidden > 0 && far > 0 && stands > none);

        CellFrame? Floor(CellFrame at, float heading, float metres)
        {
            var (sin, cos) = MathF.SinCos(heading);
            return shots.FloorUnder(rig, at with { Frame = at.Frame with { Origin = at.Origin + new Vector3(sin * metres, cos * metres, 0f) } });
        }
    }
}
