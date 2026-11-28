using System.Numerics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Data.Animation;
using Lifestone.Data.Motion;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World.Cells;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Grounds.Maps;

/// <summary>
/// Aerfalle Keep's mana-blight and dispel plates 0x701F50CB and 0x701F50CC (weenie 2131, Setup 0x02000450; rows of ace_world.landblock_instance: cell 0x01F50225 at (50.0195, -141.366, 0.005) and (50.0352, -139.026, 0.005)) at
/// her flight: Run 322 and Jump 352, Qwinnie's level-80 sheet with her buffs (the reach body, <see cref="DatSpotWorld.ReachBodyRunSkill"/>). The hallway cell they lie in has 3.0 m of headroom over its floor, its neighbours 6 m
/// (docs/dungeon-maps.md, "Pressure plates"). Skipped without the dats.
/// </summary>
public sealed class KeepPlateJumpDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const uint Hall = 0x01F50225;

    private static readonly MapObject[] Plates =
    [
        new("plate", 0x701F50CB, 2131, "Pressure Plate", Hall, new Vector3(50.0195f, -141.366f, 0.005f), [], 0x02000450, 1f),
        new("plate", 0x701F50CC, 2131, "Pressure Plate", Hall, new Vector3(50.0352f, -139.026f, 0.005f), [], 0x02000450, 1f),
    ];

    /// <summary>
    /// The plates' rule finds no standing jump over the pair at her flight (the highest arc under the hall's ceiling flies too short once a late frame's bar is allowed for), and her own body, planned on its ghost and played,
    /// lands short of the walls at every bar the pilot tries, northward and southward: the route steps on the plates.
    /// </summary>
    [RequiresDatsFact]
    public void Her_flight_does_not_clear_the_Keeps_dispel_plates()
    {
        var geometry = new PhysicsGeometryLibrary(fixture.Dats);
        var structures = new CellStructureLibrary(fixture.Dats);
        var collision = new LandblockCollisionBuilder(fixture.Dats, geometry, structures);
        var host = new DatSpotWorld(fixture.Dats, geometry, new DatAnimationSource(fixture.Dats), structures, coord => collision.Build(coord), DatSpotWorld.PlayerBody(fixture.Dats, geometry)!.Value, DatSpotWorld.WidestBolt(fixture.Dats, geometry)!.Value);
        var body = new OfflinePlayerWeenie(DatSpotWorld.ReachBodyRunSkill, DatSpotWorld.ReachBodyJumpSkill);
        Assert.True(body.TryGetRunRate(out var rate));
        var graph = host.GraphOf(0x01F5);
        graph.PlateList = host.PlatesOf(Plates);
        graph.PlateSpeedMetresPerSecond = MotionInterpreter.RunAnimSpeed * rate;
        graph.JumpReachMetres = JumpReach.FlightMetres(body);

        var hall = graph.Cells.GetCell(Hall)!;
        var headroom = Enumerable.Range(0, 120).Select(k => k * 0.1f).Last(h => graph.Cells.Contains(hall, hall.Frame.Origin + new Vector3(0f, 0f, h)));
        output.WriteLine($"flight {graph.JumpReachMetres:0.00} m at {graph.PlateSpeedMetresPerSecond:0.00} m/s; the hall's headroom {headroom:0.0} m");
        Assert.InRange(headroom, 2.9f, 3.05f);
        Assert.DoesNotContain(graph.AllPlateJumps(), j => j.From.Cell is 0x01F50224 or Hall or 0x01F50226 || j.To.Cell is 0x01F50224 or Hall or 0x01F50226);

        var walls = graph.Plates!;
        var (south, north) = (Plates.Min(p => p.Point.Y) - walls.ReachOf(walls.Plates[0]), Plates.Max(p => p.Point.Y) + walls.ReachOf(walls.Plates[0]));
        const float Back = 1f;
        var need = north - south + (2f * PlateJumps.MarginMetres) + Back;
        foreach (var (name, from, start, to, landing) in new[]
        {
            ("north", 0x01F50226u, south - PlateJumps.MarginMetres - Back, 0x01F50224u, north + PlateJumps.MarginMetres + 1f),
            ("south", 0x01F50224u, north + PlateJumps.MarginMetres + Back, 0x01F50226u, south - PlateJumps.MarginMetres - 1f),
        })
        {
            var leg = new PilotLeg(PilotLegKind.StandingJump, "over the dispel plates " + name, from, new Vector3(50.03f, start, 0f), to, new Vector3(50.03f, landing, 0f)) { NeedMetres = need };
            var proof = MapWayLegs.ProveFresh(fixture.Dats, geometry, new DatAnimationSource(fixture.Dats), collision.Build(new LandblockCoord(0x01, 0xF5)), body, leg);
            output.WriteLine(proof.Line);
            Assert.False(proof.Walked);
            Assert.StartsWith("leg-no-landing", proof.Why, StringComparison.Ordinal); // she stood at the take-off, and no bar landed past the walls
        }
    }
}
