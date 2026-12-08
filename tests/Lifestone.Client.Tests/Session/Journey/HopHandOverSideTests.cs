using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Data.Animation;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;
using Lifestone.Tests.Shared;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// From where a portal hop hands its walk over to the game's walk (<see cref="TravelLeg.UseTargetOf"/>, <see cref="TravelLeg.HandOverSide"/>): only from the side of the hop's front point, so ACE's straight walk to the portal comes in from the front. The geometry is
/// the hop to the Tusker Abode at r7 08:25:24.385, which handed over 27.2 m from the portal and 29.1 m from its front and stalled 3.3 m from the portal (docs/session.md section 151.6).
/// </summary>
public sealed class HopHandOverSideTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    /// <summary>The Facility Hub's landblock.</summary>
    private const uint Hub = 0x8A020000;

    /// <summary>The Tusker Abode's portal in the hub (travel-routes.json, hub-abode).</summary>
    private static readonly Vector2 Portal = new(88.309f, -48.329f);

    /// <summary>The hop's front point at r7 08:25:07.663 (`hop hub-abode: front point 0x8A020123 (86.6, -50.8) front=approach`).</summary>
    private static readonly Vector2 Front = new(86.6f, -50.8f);

    /// <summary>Where she stood when the walk handed over at r7 08:25:24.385 (`at="0x8A02011C [80.218 -22.37 -11.995]"`).</summary>
    private static readonly Vector2 R7HandOver = new(80.218f, -22.37f);

    /// <summary>One place she may stand, and whether the hop hands over from there.</summary>
    /// <param name="x">Her x, landblock-local.</param>
    /// <param name="y">Her y, landblock-local.</param>
    /// <param name="handsOver">Whether the hand-over goes from there.</param>
    /// <param name="why">What the row shows.</param>
    [Theory]
    [InlineData(80.218f, -22.37f, false, "r7: behind the portal, 27.2 m from it and 29.1 m from the front")]
    [InlineData(88.309f, -44.0f, false, "just behind the portal, on the line from the front through it")]
    [InlineData(86.6f, -50.8f, true, "on the front point")]
    [InlineData(84.9f, -53.3f, true, "beyond the front, on the line from the portal through it")]
    [InlineData(58.6f, -89.9f, true, "at the hub's drop, the hop's start, on the front's side")]
    [InlineData(115.0f, -48.0f, false, "level with the portal off to the east: 26.7 m from it, 28.5 m from the front")]
    [InlineData(60.0f, -48.0f, true, "level with the portal off to the west: 28.3 m from it, 26.7 m from the front")]
    public void The_hop_hands_over_only_from_its_fronts_side(float x, float y, bool handsOver, string why)
    {
        var here = new Vector2(x, y);
        var refusal = TravelLeg.HandOverSide(Portal, Front, here);

        Assert.True(handsOver == refusal is null, $"{why}: {refusal ?? "hands over"}");
        if (refusal is not null)
        {
            Assert.StartsWith("not-front-side: ", refusal);
        }
    }

    [Fact]
    public void The_r7_refusal_names_both_distances()
    {
        Assert.Equal("not-front-side: 29.1 m from the front point, 27.2 m from the portal", TravelLeg.HandOverSide(Portal, Front, R7HandOver));
    }

    [Fact]
    public void A_front_at_the_portal_refuses_nothing()
    {
        foreach (var here in new[] { R7HandOver, Front, new Vector2(0f, 0f), new Vector2(150f, -150f) })
        {
            Assert.Null(TravelLeg.HandOverSide(Portal, Portal, here));
        }
    }

    [Fact]
    public void The_use_target_asks_the_fronts_side_only_when_the_hop_walked_to_a_front()
    {
        var none = TravelLeg.UseTargetOf(0x78A0207Au, Hub | 0x0123u, new Vector3(Portal, -12.05f), null);
        Assert.Null(none.NotFrom);
        Assert.Equal(0x78A0207Au, none.Guid);
        Assert.Equal((float)DenTravelStation.PortalRangeMetres, none.UseRadius);

        var target = TravelLeg.UseTargetOf(0x78A0207Au, Hub | 0x0123u, new Vector3(Portal, -12.05f), (Hub | 0x0123u, new Vector3(Front, -12.1f)));
        Assert.Equal(none with { NotFrom = target.NotFrom }, target);
        Assert.Equal("not-front-side: 29.1 m from the front point, 27.2 m from the portal", target.NotFrom!(new NavPoint(Hub, new Vector3(R7HandOver, -11.995f))));
        Assert.Null(target.NotFrom!(new NavPoint(Hub, new Vector3(Front, -12.1f))));
    }

    /// <summary>
    /// The r7 hop on the dats: from the hub's drop to the Abode's front, with the portal as the walk's Use target as <c>PortalHopLeg</c> builds it. The leg's own planner comes round to the portal from behind, as it did live; the walk
    /// names the refusal once, walks on, and hands over only once she stands on the front's side. With no side (the target before this rule), the same walk handed over 27.1 m from the portal at (80.0, -22.6), the r7 place.
    /// </summary>
    [RequiresDatsFact]
    public void On_the_r7_hop_the_walk_hands_over_only_from_the_fronts_side()
    {
        var routes = TravelRoutes.Default;
        var portal = RungPortal.Of(routes.Edge("hub-abode"), routes);
        using var rig = new FacilityHubWalkDatTests.Rig(fixture.Dats, new CellFrame(0x8A020212u, new AcFrame(routes.Edge("network-to-facility-hub").DestOrigin, Quaternion.Identity)));
        var keep = portal.KeepOffForFront();
        var cells = LandblockCellSet.Load(new CellStructureLibrary(fixture.Dats), LandblockCoord.FromId(portal.Cell));
        var (cell, at, basis, why) = TravelLeg.HopFront(portal, portal.Cell, rig.Position, keep, (c, a) => LandDefs.IsOutdoorCell(c) || TravelLeg.FrontRoomIn(cells, c, a) is { Moved: 0f });
        if (!LandDefs.IsOutdoorCell(cell) && TravelLeg.FrontRoomIn(cells, cell, at) is { } room)
        {
            (cell, at) = (room.Cell, room.At);
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"front 0x{cell:X8} ({at.X:0.0}, {at.Y:0.0}) front={basis}{why}"));
        var lines = new List<string>();
        var use = TravelLeg.UseTargetOf(portal.Guid, portal.Cell, portal.Origin, (cell, at));
        var portalAt = new NavPoint(portal.Cell & 0xFFFF0000u, portal.Origin).Global;
        NavPoint? handedAt = null;
        var behindSteps = 0;
        var end = rig.Run(rig.PointGoal(cell, at), "hub-abode front", keep, use: use, log: new Lines(lines), stepped: (runner, body, _) =>
        {
            var here = NavMap.FromCellFrame(body);
            behindSteps += use.NotFrom!(here) is null ? 0 : 1;
            handedAt ??= runner.HandedToUse ? here : null;
        });
        output.WriteLine(end.Line);
        lines.ForEach(output.WriteLine);

        Assert.True(end.Arrived, end.Line);
        Assert.True(behindSteps > 0, "the walk never stood behind the portal: the row proves nothing");
        var refusals = lines.Where(l => l.StartsWith("not handing over to the game's walk from here", StringComparison.Ordinal)).ToList();
        Assert.Single(refusals);
        Assert.Contains("why=not-front-side: ", refusals[0], StringComparison.Ordinal);
        Assert.NotNull(handedAt);
        Assert.Null(use.NotFrom!(handedAt.Value));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"handed over {Vector2.Distance(handedAt.Value.Global, portalAt):0.0} m from the portal at ({handedAt.Value.Local.X:0.0}, {handedAt.Value.Local.Y:0.0}); {behindSteps} frames behind it"));
    }

    private sealed class Lines(List<string> lines) : ILogSink
    {
        public bool IsEnabled(LogSeverity severity) => true;

        public void Write(LogSeverity severity, string category, string message, ReadOnlySpan<LogField> fields) =>
            lines.Add(message + " " + string.Join(' ', fields.ToArray().Select(f => $"{f.Key}={f.Value}")));
    }
}
