using System.Numerics;
using Lifestone.Client.Avatars;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Fighter;
using Lifestone.Data.Animation;
using Lifestone.Data.Models;
using Lifestone.Data.Physics;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.Textures;
using Lifestone.Data.World;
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
