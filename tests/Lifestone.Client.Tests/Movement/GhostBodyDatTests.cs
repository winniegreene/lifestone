using System.Numerics;
using DatReaderWriter.DBObjs;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Physics;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;
using Lifestone.Data.Physics.Objects;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;
using Lifestone.Data.World.Scenery;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Movement;

/// <summary>
/// The ghost of her body (docs/physics.md section 17), proved on the dats: ghosts copied from the live walker at any moment
/// of a walk, in a mirror world, take the same key presses at the same times and stay equal to it bit for bit, frame by
/// frame, through walls, a standing person, jumps, landings and cell changes. Every field is compared (<see cref="StateCompare"/>).
/// </summary>
public sealed class GhostBodyDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    /// <summary>The Training Academy's first starting location (CharGen 0x0E000002, StartingAreas[0].Locations[0]).</summary>
    private const uint AcademySpawnCell = 0x860201AD;

    /// <summary>A standing townsperson's physics state, as the server sends it (ReportCollisions, Gravity and the rest; no Ethereal).</summary>
    private const uint PersonPhysicsState = 0x200418;

    private const int Ghosts = 6;

    private DatSet Dats => fixture.Dats;

    [RequiresDatsFact]
    public void Ghosts_copied_mid_walk_stay_equal_to_the_walker_bit_for_bit_among_Holtburgs_buildings()
    {
        var world = new PhysicsWorld();
        var builder = new LandblockCollisionBuilder(Dats);
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                world.Attach(builder.Build(LandblockCoord.Holtburg.Offset(dx, dy)!.Value));
            }
        }

        var walker = OfflineWalker.Create(Dats, world, NullLogSink.Instance, new OfflinePlayerWeenie());
        world.UseTime(0.0);
        var building = world.GetLandblock(LandblockCoord.Holtburg)!.Buildings.First(b => b.Part.Shape.Physics is not null);
        var terrain = new TerrainSampler(Dats.GetLandblockTerrain(LandblockCoord.Holtburg)!, Dats.TerrainRegion.LandHeightTable);
        var centre = building.Position.Frame.Origin;
        var placedAt = false;
        for (var ring = 6f; ring <= 14f && !placedAt; ring += 2f)
        {
            for (var turn = 0; turn < 8 && !placedAt; turn++)
            {
                var (sin, cos) = MathF.SinCos(turn * MathF.PI / 4f);
                var (x, y) = (centre.X + (ring * sin), centre.Y + (ring * cos));
                if (x is > 1f and < 191f && y is > 1f and < 191f)
                {
                    placedAt = walker.Place(new CellFrame(CellIds.LandCellAt(LandblockCoord.Holtburg, x, y)!.Value, new AcFrame(new Vector3(x, y, terrain.GetHeight(x, y) + 0.5f), Quaternion.Identity)));
                }
            }
        }

        Assert.True(placedAt, $"no placement round the building at {centre}");

        // People stand round her, as the server's objects do: she runs into them whichever way the keys take her.
        var host = new ServerObjectPhysicsHost(world, Dats);
        var placed = walker.Position.Frame.Origin;
        uint guid = 0x7A9B4000;
        var around = new List<(float, float)>();
        for (var i = 0; i < 5; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.Tau / 5f);
            around.Add((3f * sin, 3f * cos)); // five at 3 m: gaps she runs through
        }

        for (var i = 0; i < 9; i++)
        {
            var (sin, cos) = MathF.SinCos((i + 0.5f) * MathF.Tau / 9f);
            around.Add((7.5f * sin, 7.5f * cos));
        }

        foreach (var (dx, dy) in around)
        {
            var at = new Vector3(placed.X + dx, placed.Y + dy, 0f);
            if (at.X is > 1f and < 191f && at.Y is > 1f and < 191f && CellIds.LandCellAt(LandblockCoord.Holtburg, at.X, at.Y) is { } cell)
            {
                at.Z = terrain.GetHeight(at.X, at.Y) + 0.2f;
                host.Create(new ServerObjectDescription(guid++, OfflineWalker.HumanSetupId, 1f, PersonPhysicsState, IsCreature: true, IsSelf: false, DescriptionFlags: 0), new CellFrame(cell, new AcFrame(at, Quaternion.Identity)));
            }
        }

        var tally = Run(walker, seed: 20261123, frames: 60 * 150, jumps: true);
        output.WriteLine(tally.ToString());
        Assert.True(tally.WallFrames > 100, "the walk met walls");
        Assert.True(tally.ObjectFrames > 20, "the walk met a person");
        Assert.True(tally.AirFrames > 100, "the walk jumped");
        Assert.True(tally.CellChanges > 20, "the walk changed cells");
    }

    [RequiresDatsFact]
    public void Ghosts_copied_mid_walk_stay_equal_to_the_walker_bit_for_bit_in_the_Academys_rooms()
    {
        Assert.True(Dats.TryGetPortal<CharGen>(0x0E000002, out var charGen));
        var spawn = charGen!.StartingAreas[0].Locations[0];
        Assert.Equal(AcademySpawnCell, spawn.CellId);
        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(Dats).Build(LandblockCoord.FromId(AcademySpawnCell)));
        var walker = OfflineWalker.Create(Dats, world, NullLogSink.Instance, new OfflinePlayerWeenie());
        world.UseTime(0.0);
        var at = new CellFrame(spawn.CellId, new AcFrame(spawn.Frame.Origin, spawn.Frame.Orientation)).Normalized();
        Assert.Equal(SetPositionError.OK, walker.Physics.SetPositionSimple(at, sliding: true));

        var tally = Run(walker, seed: 197, frames: 60 * 150, jumps: false);
        output.WriteLine(tally.ToString());
        Assert.True(tally.WallFrames > 100, "the walk met walls");
        Assert.True(tally.CellChanges > 10, "the walk changed rooms");
    }

    /// <summary>The instrument itself: a ghost that missed one key press differs from the walker, and the comparison names where. With the ghost's cost: a copy and a physics step.</summary>
    [RequiresDatsFact]
    public void A_ghost_that_missed_one_key_differs_and_the_comparison_says_where()
    {
        Assert.True(Dats.TryGetPortal<CharGen>(0x0E000002, out var charGen));
        var spawn = charGen!.StartingAreas[0].Locations[0];
        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(Dats).Build(LandblockCoord.FromId(AcademySpawnCell)));
        var walker = OfflineWalker.Create(Dats, world, NullLogSink.Instance, new OfflinePlayerWeenie());
        world.UseTime(0.0);
        Assert.Equal(SetPositionError.OK, walker.Physics.SetPositionSimple(new CellFrame(spawn.CellId, new AcFrame(spawn.Frame.Origin, spawn.Frame.Orientation)).Normalized(), sliding: true));
        var live = walker.Controller;
        var mirror = new GhostWorld(world.Compat);
        var ghost = new GhostBody(mirror.World, live, walker.Weenie);
        var now = 0.0;
        live.SetHoldRun(true);
        live.HandleCommand(MotionCommands.WalkForward, start: true);
        for (var i = 0; i < 30; i++)
        {
            now += 1.0 / 60.0;
            live.Tick(now);
        }

        mirror.Sync(world, walker.Physics);
        ghost.CopyFrom(live);
        Assert.Null(StateCompare.FirstDifference(walker.Physics, ghost.Physics, "body"));
        Assert.Null(StateCompare.FirstDifference(live, ghost.Controller, "controller"));

        live.HandleCommand(MotionCommands.TurnRight, start: true); // the ghost is not told
        var differences = new List<string>();
        for (var i = 0; i < 4; i++)
        {
            now += 1.0 / 60.0;
            live.Tick(now);
            ghost.Tick(now);
            differences.Add(StateCompare.FirstDifference(walker.Physics, ghost.Physics, "body") ?? "none");
        }

        output.WriteLine(string.Join("; ", differences));
        Assert.DoesNotContain("none", differences);
        Assert.NotNull(StateCompare.FirstDifference(live, ghost.Controller, "controller"));

        // The cost, for the planner's budgets: a copy, and a frame of a running ghost (a physics step every other frame).
        var twin = new GhostBody(mirror.World, live, walker.Weenie);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        const int Copies = 20000;
        for (var i = 0; i < Copies; i++)
        {
            twin.CopyFrom(ghost);
        }

        var copyMicros = watch.Elapsed.TotalMilliseconds * 1000.0 / Copies;
        ghost.CopyFrom(live);
        var steps = 0;
        var t = now;
        watch.Restart();
        for (var round = 0; round < 200; round++)
        {
            twin.CopyFrom(ghost);
            var at = t;
            for (var i = 0; i < 60; i++)
            {
                at += 1.0 / 60.0;
                steps += twin.Tick(at) ? 1 : 0;
            }
        }

        var stepMicros = watch.Elapsed.TotalMilliseconds * 1000.0 / steps;
        output.WriteLine($"a copy takes {copyMicros:F2} microseconds; a physics step of a ghost turning on the run takes {stepMicros:F2} microseconds ({steps} steps)");
    }

    private sealed record Tally(int Frames, int Steps, int Copies, int WallFrames, int ObjectFrames, int AirFrames, int CellChanges, int KeyEvents, double Metres);

    /// <summary>
    /// The walk: seeded key presses on the live walker's controller, the same on every ghost, all ticked at the same times;
    /// a ghost is copied again from the live walker (or from another ghost) every few frames, wherever she is then; after
    /// every frame each ghost equals the walker in every field.
    /// </summary>
    private static Tally Run(OfflineWalker walker, int seed, int frames, bool jumps)
    {
        var live = walker.Controller;
        var mirror = new GhostWorld(walker.World.Compat);
        mirror.Sync(walker.World, walker.Physics);
        var ghosts = new GhostBody[Ghosts];
        var copied = new bool[Ghosts];
        for (var i = 0; i < Ghosts; i++)
        {
            ghosts[i] = new GhostBody(mirror.World, live, walker.Weenie);
        }

        var random = new Random(seed);
        uint[] keys = [MotionCommands.WalkForward, MotionCommands.WalkBackwards, MotionCommands.TurnRight, MotionCommands.TurnLeft, MotionCommands.SideStepRight, MotionCommands.SideStepLeft];
        var held = new bool[keys.Length];
        var run = false;
        var jumping = false;
        var now = 0.0;
        var (steps, copies, wall, objects, air, cells, events) = (0, 0, 0, 0, 0, 0, 0);
        var metres = 0.0;
        var lastCell = walker.Position.CellId;
        var lastOrigin = walker.Position.Frame.Origin;
        var history = new Queue<string>();
        for (var frame = 0; frame < frames; frame++)
        {
            // A copy every 23 frames into the next ghost: mid-run, mid-turn, in the air, against a wall. Every third one is taken from the ghost before it.
            if (frame % 23 == 0)
            {
                var index = copies % Ghosts;
                var from = (index + Ghosts - 1) % Ghosts;
                if (copies % 3 == 2 && copied[from])
                {
                    ghosts[index].CopyFrom(ghosts[from]);
                }
                else
                {
                    mirror.Sync(walker.World, walker.Physics);
                    ghosts[index].CopyFrom(live);
                }

                copied[index] = true;
                copies++;
                AssertEqual(walker, ghosts[index], index, frame, "just copied", history);
            }

            // The keys: forward mostly held, turns and sidesteps in bursts, the run key now and then, a charged jump now and then.
            var roll = random.Next(1000);
            if (roll < 60)
            {
                var k = roll < 25 ? 0 : random.Next(keys.Length);
                held[k] = !held[k] || (k == 0 && random.Next(3) != 0);
                Each(c => c.HandleCommand(keys[k], held[k]), $"f{frame} key 0x{keys[k]:X8} {(held[k] ? "down" : "up")}");
            }
            else if (roll < 70)
            {
                run = !run;
                Each(c => c.SetHoldRun(run), $"f{frame} run {run}");
            }
            else if (jumps && roll < 76)
            {
                jumping = !jumping;
                var at = now;
                Each(c => { if (jumping) { c.CommenceJump(at); } else { c.DoJump(at); } }, $"f{frame} jump {(jumping ? "down" : "up")}");
            }

            now += 1.0 / 60.0;
            if (walker.Controller.Tick(now))
            {
                steps++;
            }

            for (var i = 0; i < Ghosts; i++)
            {
                if (copied[i])
                {
                    ghosts[i].Tick(now);
                }
            }

            for (var i = 0; i < Ghosts; i++)
            {
                if (copied[i])
                {
                    AssertEqual(walker, ghosts[i], i, frame, "after the frame", history);
                }
            }

            var obstacle = walker.Physics.LastTransitionObstacle.Kind;
            wall += obstacle == TransitionObstacleKind.Environment ? 1 : 0;
            objects += obstacle == TransitionObstacleKind.Object ? 1 : 0;
            air += walker.OnGround ? 0 : 1;
            var position = walker.Position;
            cells += position.CellId != lastCell ? 1 : 0;
            metres += position.CellId >> 16 == lastCell >> 16 ? Vector3.Distance(position.Frame.Origin, lastOrigin) : 0.0;
            lastCell = position.CellId;
            lastOrigin = position.Frame.Origin;
        }

        return new Tally(frames, steps, copies, wall, objects, air, cells, events, metres);

        void Each(Action<PlayerMovementController> press, string what)
        {
            events++;
            history.Enqueue(what);
            if (history.Count > 12)
            {
                history.Dequeue();
            }

            press(live);
            for (var i = 0; i < Ghosts; i++)
            {
                if (copied[i])
                {
                    var ghost = ghosts[i];
                    mirror.World.ClockState = ClockOf(ghost);
                    press(ghost.Controller);
                }
            }
        }
    }

    /// <summary>The ghost's own clock, as it sets it before each of its own calls (a key pressed straight on its controller needs it set by hand).</summary>
    private static PhysicsClockState ClockOf(GhostBody ghost) => ghost.Clock;

    private static void AssertEqual(OfflineWalker walker, GhostBody ghost, int index, int frame, string when, IEnumerable<string> history)
    {
        var difference = StateCompare.FirstDifference(walker.Physics, ghost.Physics, "body")
            ?? StateCompare.ShadowsDifference(walker.Physics, ghost.Physics)
            ?? StateCompare.FirstDifference(walker.Controller, ghost.Controller, "controller")
            ?? (walker.World.ClockState == ghost.Clock ? null : $"clock: {walker.World.ClockState} != {ghost.Clock}");
        Assert.True(difference is null, $"ghost {index} differs {when} at frame {frame}: {difference}; she is at {walker.Position}; the last keys: {string.Join("; ", history)}");
    }
}
