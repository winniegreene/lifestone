using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Grounds.Maps;

/// <summary>
/// The Aerlinthe Lower Reservoir's way out after the Repair Golem (<c>TODO(maps-floorless-pit)</c>, docs/dungeon-maps.md), searched on the dats with her body (Run 322, Jump 352: Qwinnie at level 80 with her buffs,
/// cache/dungeon-fit/runs/Qwinnie/afd34c43070b). The exit portal 7446 stands in 0x02ED0112 (a read-only SELECT of landblock_instance, 2026-11-28), reached only through 0x02ED011C, whose one way in from above is the window
/// 0x02ED011E in the south wall of the shaft 0x02ED011B, its sill at z -120, 6 m over 0x02ED011C's floor and 6 m over the shaft's floor 0x02ED0114. Skipped without the dats.
/// </summary>
public sealed class LowerReservoirExitDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const int HerRun = 322, HerJump = 352;

    private static readonly LandblockCoord LowerReservoir = new(0x02, 0xED);

    /// <summary>From the shaft's floor (the golem's stair ends in 0x02ED0114) up its east wall onto 0x02ED011F, z -120.</summary>
    internal static readonly PilotLeg UpEast = new(PilotLegKind.RunningJump, "shaft up east", 0x02ED0114, new(45.6f, -10f, -126f), 0x02ED011F, new(57f, -10f, -120f)) { Brink = new(53.5f, -10f, -126f) };

    /// <summary>Across the shaft from 0x02ED011F to 0x02ED0118, both at z -120.</summary>
    internal static readonly PilotLeg AcrossWest = new(PilotLegKind.StandingJump, "shaft west", 0x02ED011F, new(56f, -10f, -120f), 0x02ED0118, new(42f, -10f, -120f));

    /// <summary>From 0x02ED0118 south-east through the window 0x02ED011E: she comes to rest on its sill, in 0x02ED011C's cell at z -120.</summary>
    internal static readonly PilotLeg IntoWindow = new(PilotLegKind.StandingJump, "into the window", 0x02ED0118, new(36.6f, -6.8f, -120f), 0x02ED011C, new(51.18f, -15.63f, -120f));

    /// <summary>
    /// The way out, proved on her body leg by leg (each from a fresh body): up the shaft's east wall from its floor, across it west, through the window, and off the sill 6 m down into 0x02ED011C; from there doorways the room
    /// graph walks lead to the portal's room 0x02ED0112. No leg does falling damage.
    /// </summary>
    [RequiresDatsFact]
    public void The_way_out_is_four_legs_from_the_shaft_s_floor_to_the_portal_room()
    {
        var up = Prove(UpEast);
        var across = Prove(AcrossWest);
        var window = Prove(IntoWindow);
        var sill = window.End;
        var down = Prove(new PilotLeg(PilotLegKind.Drop, "off the sill", 0x02ED011C, sill, 0x02ED011C, new(50f, -20f, -126f)));
        foreach (var proof in new[] { up, across, window, down })
        {
            Assert.True(proof.Walked, proof.Line);
            Assert.Equal(0, proof.Differences);
            Assert.Equal(0.0, proof.FallDamage);
        }

        Assert.Equal(0x02ED011Fu, up.EndCell);
        Assert.Equal(0x02ED0118u, across.EndCell);
        Assert.Equal((0x02ED011Cu, -120f), (window.EndCell, MathF.Round(window.End.Z)));
        Assert.Equal((0x02ED011Cu, -126f), (down.EndCell, MathF.Round(down.End.Z)));
        Assert.True(across.FlightMetres > 10f && window.FlightMetres > 10f, $"flights {across.FlightMetres:0.00} m and {window.FlightMetres:0.00} m");

        var graph = new RoomGraph(LandblockCellSet.Load(new CellStructureLibrary(fixture.Dats), LowerReservoir), RoomGraph.BuildingDoorwayLean);
        Assert.Equal(new uint[] { 0x02ED011C, 0x02ED011D, 0x02ED0112 }, graph.FindPath(0x02ED011C, 0x02ED0112)!);
        Assert.Null(graph.FindPath(0x02ED0114, 0x02ED0112)); // without the legs no walk reaches the portal's room
        Assert.Null(graph.FindPath(0x02ED0105, 0x02ED0112));
    }

    /// <summary>
    /// The search: from every place a body stands in the golem's rooms (0x02ED0105, its stair 0x02ED0113 and the shaft's floor 0x02ED0114, 0x02ED0111), on 24 headings, a standing long jump and a running jump at three
    /// bars each: none comes to rest in the exit rooms or the window; from 0x02ED0118 (z -120) south-east, standing long jumps do. The way out is therefore no single jump from the golem but the legs above.
    /// </summary>
    [RequiresDatsFact]
    [Trait("Tier", "Exhaustive")]
    public void No_single_jump_from_the_golem_s_rooms_reaches_the_exit_and_one_from_the_west_side_does()
    {
        var (world, walker) = Body();
        var clock = 0.0;
        var golemSide = Sweep(walker, world, ref clock, [(0x02ED0114, 45.6f, 54.4f, -14.4f, -5.6f, -126f), (0x02ED0111, 42.2f, 44.6f, -12f, -8f, -126f), (0x02ED0105, 45.6f, 54.4f, -4.4f, 4.4f, -132f), (0x02ED0113, 45.6f, 54.4f, -4.4f, 4.4f, -126f)], out var golemTried);
        var westSide = Sweep(walker, world, ref clock, [(0x02ED0118, 35.5f, 44.5f, -14.5f, -5.5f, -120f)], out var westTried);
        output.WriteLine($"golem's rooms: {golemTried} jumps, {golemSide.Count} in the exit rooms; 0x02ED0118: {westTried} jumps, {westSide.Count} in the exit rooms");
        foreach (var hit in westSide)
        {
            output.WriteLine(hit);
        }

        Assert.True(golemTried > 1000, $"{golemTried} jumps tried");
        Assert.Empty(golemSide);
        Assert.NotEmpty(westSide);
    }

    private LegProof Prove(PilotLeg leg)
    {
        var (_, walker) = Body();
        var clock = 0.0;
        var proof = PilotLegs.Prove(walker, leg, ref clock);
        output.WriteLine(proof.Line);
        return proof;
    }

    private (PhysicsWorld World, OfflineWalker Walker) Body()
    {
        var geometry = new PhysicsGeometryLibrary(fixture.Dats);
        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(fixture.Dats, geometry, new CellStructureLibrary(fixture.Dats)).Build(LowerReservoir));
        var walker = OfflineWalker.Create(fixture.Dats, world, NullLogSink.Instance, new OfflinePlayerWeenie(HerRun, HerJump), geometry);
        world.UseTime(0.0);
        return (world, walker);
    }

    /// <summary>Every jump of the search from the places a body stands in <paramref name="rooms"/> (a 1.1 m grid); the lines of those that rest in 0x02ED011C, 0x02ED011D, 0x02ED0112 or 0x02ED011E.</summary>
    private static List<string> Sweep(OfflineWalker walker, PhysicsWorld world, ref double clock, (uint Cell, float X0, float X1, float Y0, float Y1, float Z)[] rooms, out int tried)
    {
        var hits = new List<string>();
        tried = 0;
        foreach (var (cell, x0, x1, y0, y1, z) in rooms)
        {
            for (var x = x0; x <= x1 + 1e-3f; x += 1.1f)
            {
                for (var y = y0; y <= y1 + 1e-3f; y += 1.1f)
                {
                    if (RoomStanding.StandsAt(walker, world, cell, new Vector3(x, y, z + 0.3f)) is not { } at)
                    {
                        continue;
                    }

                    var from = walker.Position.CellId;
                    for (var h = 0; h < 360; h += 15)
                    {
                        var r = h * MathF.PI / 180f;
                        var d = new Vector2(MathF.Sin(r), MathF.Cos(r)); // clockwise from north
                        foreach (var running in new[] { false, true })
                        {
                            foreach (var bar in new[] { 0.35f, 0.7f, 1f })
                            {
                                tried++;
                                var end = Jump(walker, from, at, d, running, bar, ref clock);
                                if ((end.CellId & 0xFFFF) is 0x11C or 0x11D or 0x112 or 0x11E)
                                {
                                    hits.Add(string.Create(CultureInfo.InvariantCulture, $"from 0x{from:X8} ({at.X:0.0}, {at.Y:0.0}, {at.Z:0.00}) heading {h} {(running ? "running" : "standing long")} jump, bar {bar:0.00}: rests in 0x{end.CellId:X8} ({end.Frame.Origin.X:0.00}, {end.Frame.Origin.Y:0.00}, {end.Frame.Origin.Z:0.00})"));
                                }
                            }
                        }
                    }
                }
            }
        }

        return hits;
    }

    /// <summary>
    /// One jump from rest at <paramref name="at"/> facing <paramref name="d"/>: a running jump (run forward and the jump key together, let go at the bar) or a standing long jump (the jump key at rest, then run forward, let go
    /// at the bar); then keys up until she rests (8 s at most). Where she rests.
    /// </summary>
    private static CellFrame Jump(OfflineWalker walker, uint cell, Vector3 at, Vector2 d, bool running, float bar, ref double clock)
    {
        var body = walker.Controller;
        body.HandleCommand(MotionCommands.WalkForward, false);
        body.AbortJumpCharge();
        body.SetHoldRun(false);
        walker.Physics.SetVelocity(Vector3.Zero);
        walker.Place(new CellFrame(cell, new AcFrame(at, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.Atan2(-d.X, d.Y)))));
        for (var i = 0; i < 30; i++)
        {
            clock = Tick(body, clock);
        }

        if (running)
        {
            body.SetHoldRun(true);
            body.HandleCommand(MotionCommands.WalkForward, true);
            clock = Tick(body, clock);
            body.CommenceJump(clock);
        }
        else
        {
            body.CommenceJump(clock);
            clock = Tick(body, clock);
            body.SetHoldRun(true);
            body.HandleCommand(MotionCommands.WalkForward, true);
        }

        for (var i = 0; i < (int)Math.Ceiling(bar * JumpCharge.FillSeconds * 30.0) && body.OnGround; i++)
        {
            clock = Tick(body, clock);
        }

        body.DoJump(clock);
        clock = Tick(body, clock);
        body.HandleCommand(MotionCommands.WalkForward, false);
        body.SetHoldRun(false);
        var air = false;
        for (var i = 0; i < 240; i++)
        {
            clock = Tick(body, clock);
            air |= !body.OnGround;
            if (air && walker.Physics.HasContact && walker.Physics.OnWalkable && walker.Physics.Velocity.Length() < 0.01f)
            {
                break;
            }
        }

        return walker.Position;
    }

    private static double Tick(PlayerMovementController body, double clock)
    {
        for (var i = 0; i < 4; i++)
        {
            clock += 1.0 / 30.0;
            if (body.Tick(clock))
            {
                break;
            }
        }

        return clock;
    }
}
