using System.Globalization;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.Tests;
using Lifestone.Data.World.Cells;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// M6 sprint (<c>m6-walk-worth</c>, docs/session.md section 195.3): the walk worth on the grounds Qwinnie hunts at level 70 (the Tusker Armory, her rung from 50; the Barracks; the Quarters), on the bench (<see cref="WalkBench"/>), before
/// (<see cref="WalkWorthMode.Off"/>) and after (<see cref="WalkWorthMode.On"/>). The default of <c>--fight-walk-worth</c> is on by the owner's ruling of 2026-11-22, who accepted the bench's one loss; the test prints every mean and
/// fails, with the numbers, on any loss past that one.
/// </summary>
/// <remarks>
/// The inputs, each with its source (all times UTC; the logs read-only):
/// <list type="bullet">
/// <item>the fight's length: an hour played on each;</item>
/// <item>her seconds a kill, two readings: the simulator's all in (<c>pwsh -File tools\fight-sim.ps1 matchup &lt;wcid&gt; --her Qwinnie</c>, 2026-11-22, Qwinnie at level 70 as last saved: the Armored Tusker 11540 13.4 s, the Tusker Guard 1629
/// 12.4 s, the Tusker Slave 1628 12.4 s), and the live verdicts' split ((fight_s - walk_s) / kills over the ground's <c>[fight] verdict</c> lines: the Armory, run 12, (18,692 - 1,475) / 892 = 19.3 s; the Barracks, run 11,
/// (11,372 - 1,091) / 553 = 18.6 s; the Quarters, run 9, (30,689 - 2,910) / 1,273 = 21.8 s);</item>
/// <item>her run speed on the room graph, the tour's own measure in the ground's log (<c>walk back is N s at X m/s</c>): the Armory 3.4 m/s (run 12, 22 of its 41 lines, the last at 01:42:02); the Barracks 3.1 m/s (run 11, 10 of its
/// 29, the last at 18:24:34; 10 more read the unmeasured 10.4). The Quarters' logs (runs 7 to 12) hold no such line and one arrived fight leg: run 9, 21:56:35.170, 10.7 m in 4.1 s, 2.6 m/s, under the tour's 20 m sample floor;</item>
/// <item>her cast range: the verdicts' <c>range_m</c> (the Armory 66 in run 12's 17; the Barracks 65 in run 11's 10; the Quarters 64 in 46 of run 9's 82);</item>
/// <item>how near a tusker notices her: <c>pwsh -File tools\fight-sim.ps1 creature &lt;wcid&gt;</c>, "sees a player at" 25 m (11540, 1629) and 24 m (1628);</item>
/// <item>her level 70, for the profiles' level keep-out.</item>
/// </list>
/// </remarks>
[Trait("Tier", "Exhaustive")]
public sealed class TuskerWalkBenchDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    internal static readonly BenchGround Armory = new("tusker-armory", 3600, 3.4, [13.4, (18692.0 - 1475) / 892], 66, 25, 70);
    internal static readonly BenchGround Barracks = new("tusker-barracks", 3600, 3.1, [12.4, (11372.0 - 1091) / 553], 65, 25, 70);
    internal static readonly BenchGround Quarters = new("tusker-quarters", 3600, 2.6, [12.4, (30689.0 - 2910) / 1273], 64, 24, 70);

    /// <summary>
    /// The loss the owner accepted (the ruling of 2026-11-22, on section 195.3's table): the Tusker Armory's 179 to 177 kills an hour under the near model at the live 19.3 s a kill, -0.7% shown to one decimal. A loss that would show
    /// as -0.8% or more, on any ground, model or kill time, is past it.
    /// </summary>
    private const double AcceptedLoss = 0.0075;

    [RequiresDatsFact]
    public void The_weighed_tour_is_on_and_no_tusker_ground_loses_more_kills_than_the_owner_accepted()
    {
        Assert.Equal(WalkWorthMode.On, FightOptions.FromArguments([]).WalkWorth); // the owner's ruling of 2026-11-22
        var past = new List<string>();
        foreach (var g in new[] { Armory, Barracks, Quarters })
        {
            var graph = GroundRooms.GraphOf(LandblockCellSet.Load(new CellStructureLibrary(fixture.Dats), GroundRooms.CoordOf(g.Ground)), g.Ground);
            foreach (var mean in WalkBench.Means(WalkBench.Rows(graph, g, output.WriteLine)))
            {
                var change = (mean.OnKills / mean.OffKills) - 1;
                var line = string.Create(CultureInfo.InvariantCulture, $"{g.Key} {mean.Model} kill_s={mean.Kill:0.0}: walk {mean.OffWalk:P1} -> {mean.OnWalk:P1}, {mean.OffKills:0.0} -> {mean.OnKills:0.0} kills/h ({change:+0.0%;-0.0%;0.0%})");
                output.WriteLine(line);
                if (change < -AcceptedLoss)
                {
                    past.Add(line);
                }
            }
        }

        Assert.True(past.Count == 0, string.Create(CultureInfo.InvariantCulture, $"the weighed tour loses more kills than the owner accepted (at most {AcceptedLoss:P2}, the Armory's 179 -> 177 under the near model at 19.3 s): {string.Join("; ", past)}"));
    }
}
