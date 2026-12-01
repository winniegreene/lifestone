using System.Globalization;
using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Data.Animation;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;
using Lifestone.Tests.Shared;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// The hop holtburg-to-network's front walk from Holtburg's lifestone, as the climb ran it (cache/m6/sprint/run-fresh-m6r2/step3-levelup.log): leg journey-cell-1 from 0xA9B40019 (81.3, 11.8) arrived with no rung; leg
/// journey-cell-11 from (81.3, 14) stood at 0xA9B40012 (53.3, 32.5) after "the window lost the focus: every held key and button is let go" with forward believed held, until a rung moved her
/// (docs/wayfinding.md, "Keys let go behind the runner"). The runner's options are the journey host's with the ghost pilot; the body runs by default at her Run 315; no NPC or creature is placed.
/// </summary>
[Trait("Tier", "Exhaustive")]
public sealed class HoltburgFrontWalkDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const uint StartCell = 0xA9B40019;

    /// <summary>Her Run skill on the walks (the log's "her Run 315: rate 2.682").</summary>
    private const int RunSkill = 315;

    /// <summary>Where she stood when the focus went (03:24:11.044, <c>at="0xA9B40012 [53.847 32.02 84.436]"</c>): the walk loses it the first step she is in that cell west of x 53.85.</summary>
    private const uint FocusCell = 0xA9B40012;

    private const float FocusX = 53.85f;

    /// <summary>Each run's start, its <c>walk check before: ... the player stands at cell 0xA9B40019 (x, y)</c> line (03:20:33.565 with the recall's exact point, 03:24:05.557); the height is the terrain's under it.</summary>
    public static IEnumerable<object[]> Starts() => [["03:20", 81.3304f, 11.7974f], ["03:24", 81.3f, 14f]];

    [RequiresDatsTheory]
    [MemberData(nameof(Starts))]
    public void The_front_walk_from_the_lifestone_arrives_with_no_rung(string run, float x, float y)
    {
        var (end, pressedAgain, _) = Walk(run, x, y, loseFocus: false);
        Assert.True(end.Arrived, end.Line);
        Assert.Equal(0, end.Rungs);
        Assert.Equal(0, pressedAgain);
    }

    [RequiresDatsTheory]
    [MemberData(nameof(Starts))]
    public void A_focus_lost_mid_walk_has_her_keys_pressed_again_and_no_rung(string run, float x, float y)
    {
        var (end, pressedAgain, lost) = Walk(run, x, y, loseFocus: true);
        Assert.True(lost, "the walk reached the point where the focus was lost");
        Assert.True(end.Arrived, end.Line);
        Assert.Equal(1, pressedAgain);
        Assert.Equal(0, end.Rungs);
    }

    private (FacilityHubWalkDatTests.RunEnd End, int PressedAgain, bool Lost) Walk(string run, float x, float y, bool loseFocus)
    {
        var start = new CellFrame(StartCell, new AcFrame(new Vector3(x, y, HeadlessBody.TerrainZ(fixture.Dats, StartCell, x, y)), Quaternion.Identity));
        using var rig = new FacilityHubWalkDatTests.Rig(fixture.Dats, start, RunSkill, runByDefault: true);
        var routes = TravelRoutes.Default;
        var portal = RungPortal.Of(routes.Edge("holtburg-to-network"), routes);
        var keep = portal.KeepOffForFront();
        var cells = LandblockCellSet.Load(new CellStructureLibrary(fixture.Dats), LandblockCoord.FromId(portal.Cell));
        var (cell, at, _, _) = TravelLeg.HopFront(portal, portal.Cell, rig.Position, keep, (c, a) => LandDefs.IsOutdoorCell(c) || TravelLeg.FrontRoomIn(cells, c, a) is { Moved: 0f });
        var options = new NavRunnerOptions { Name = run, PredictiveSteering = true, PredictiveOutdoors = true, Pilot = rig.Pilot, FrameSeconds = 1.0 / 60.0 };
        var lost = false;
        var pressedAgain = 0;
        var end = rig.Run(
            rig.PointGoal(cell, at),
            run,
            keep,
            options: options,
            measured: (runner, _) => pressedAgain = runner.KeysPressedAgain,
            stepped: (_, position, _) =>
            {
                if (loseFocus && !lost && position.CellId == FocusCell && position.Origin.X <= FocusX)
                {
                    lost = true;
                    rig.Controller.LoseKeyboardFocus();
                }
            });
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"front 0x{cell:X8} ({at.X:0.00}, {at.Y:0.00}, {at.Z:0.00}); focus lost: {lost}; keys pressed again: {pressedAgain}; own portal nearest {end.OwnNearest:0.00} m"));
        output.WriteLine(end.Line);
        return (end, pressedAgain, lost);
    }
}
