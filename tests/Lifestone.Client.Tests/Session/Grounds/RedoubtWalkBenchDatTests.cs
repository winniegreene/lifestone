using System.Globalization;
using Lifestone.Client.Session.Grounds;
using Lifestone.Data.Tests;
using Lifestone.Data.World.Cells;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// M6 sprint (<c>m6-walk-worth</c>, docs/session.md section 195; the fault review's "the Redoubt is mostly walking": run 5, 2026-11-19 14:29:56 to 15:09:45 UTC, the fight's verdict <c>walk_s=1545 fight_s=2381 kills=109</c>): the
/// Holtburg Redoubt's tour on the bench (<see cref="WalkBench"/>). It measures the walking share of the tour of master (section 153's respawn schedule; section 156's hold spot, which the Redoubt's profile does not name) against
/// the tour that weighs each walk against the hold (<see cref="WalkWorthMode.On"/>).
/// </summary>
/// <remarks>
/// The inputs (<see cref="Redoubt"/>), each with its source:
/// <list type="bullet">
/// <item>the fight's length, 2,381 s: run 5's verdict <c>fight_s</c>;</item>
/// <item>her run speed on the room graph, 4.1 m/s: the tour's own measure in run 5's Redoubt fight (its <c>walk back is N s at X m/s</c> lines, 14:29 to 15:10 UTC: 4.1 in 11 of the 31, the last at 15:06:21);</item>
/// <item>her seconds a kill: the simulator's (<c>pwsh -File tools\fight-sim.ps1 matchup 7 --her Winnie</c>, 2026-11-22, Winnie at level 8 as last saved: Flame Bolt III, "4.4 s a kill all in"), and the live verdict's split, which holds
/// the loot and the misses too ((fight_s 2381 - walk_s 1545 - rest_s 60) / 109 kills = 7.1 s);</item>
/// <item>her cast range, 51 m: the verdict's <c>range_m=51</c>; a drudge that sees her within its VisualAwarenessRange (10 m, 12 m for the Prowler: the profile's <c>fight.source</c>, the world rows) comes to her.</item>
/// </list>
/// </remarks>
[Trait("Tier", "Exhaustive")]
public sealed class RedoubtWalkBenchDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    /// <summary>The Redoubt's inputs (see the remarks); her level 8, Winnie's.</summary>
    internal static readonly BenchGround Redoubt = new("holtburg-redoubt", 2381, 4.1, [4.4, (2381.0 - 1545 - 60) / 109], 51, 12, 8);

    [RequiresDatsFact]
    public void The_redoubts_tour_walks_less_and_kills_no_fewer_when_each_walk_is_weighed_against_the_hold()
    {
        var graph = Graph();
        foreach (var kill in Redoubt.KillSeconds)
        {
            foreach (var near in new[] { false, true })
            {
                foreach (var phase in WalkBench.Phases)
                {
                    var wide = WalkBench.Run(graph, Redoubt, WalkWorthMode.On, near, phase, kill, holdOnView: true); // the hold weighed on her whole view: set aside (see GroundTour.RoomReach)
                    output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"model={(near ? "near" : "view")} kill_s={kill:0.0} phase={phase:0}: the hold on her whole view: {wide}"));
                }
            }
        }

        foreach (var mean in WalkBench.Means(WalkBench.Rows(graph, Redoubt, output.WriteLine)))
        {
            output.WriteLine(mean.ToString());
            Assert.True(mean.OnKills >= mean.OffKills, $"{mean}: the weighed tour kills fewer"); // she hunts more
            Assert.True(mean.OnIdle < mean.OffIdle, $"{mean}: the weighed tour spends no less time walking or holding");
            if (mean.Model == "near")
            {
                // the model run 5 reads as (its tour walked 64.9% live, seen 856 s and return 629 s of its 1,545 s): she walks less too
                Assert.True(mean.OnWalk < mean.OffWalk, $"{mean}: the weighed tour walks no less");
            }
        }
    }

    /// <summary>Section 156 on the Redoubt: its profile names no hold spot, so the hold spot's on is the tour of before, walk for walk.</summary>
    [RequiresDatsFact]
    public void The_hold_spot_changes_nothing_on_the_redoubt_which_names_none()
    {
        Assert.Empty(Redoubt.Ground.HoldSpots);
        var graph = Graph();
        var off = WalkBench.Run(graph, Redoubt, WalkWorthMode.Off, near: false, phase: 0, Redoubt.KillSeconds[0]);
        var spot = WalkBench.Run(graph, Redoubt, WalkWorthMode.Off, near: false, phase: 0, Redoubt.KillSeconds[0], HoldSpotMode.On);
        output.WriteLine($"{off} | hold spot on: {spot}");
        Assert.Equal((off.WalkSeconds, off.Kills, off.Walks), (spot.WalkSeconds, spot.Kills, spot.Walks));
    }

    private Lifestone.Client.Movement.Wayfinding.RoomGraph Graph() =>
        GroundRooms.GraphOf(LandblockCellSet.Load(new CellStructureLibrary(fixture.Dats), GroundRooms.CoordOf(Redoubt.Ground)), Redoubt.Ground);
}
