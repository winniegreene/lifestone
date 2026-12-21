using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Data.Animation;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;
using Lifestone.Tests.Shared;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>Holtburg's two shop stairs in both directions, with the game movement controller and the retail building collision.</summary>
public sealed class HoltburgShopWalkDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    [RequiresDatsTheory]
    [InlineData(195)]
    [InlineData(230)]
    [InlineData(255)]
    [InlineData(285)]
    [InlineData(315)]
    [InlineData(350)]
    public void Shop_stairs_are_walked_both_ways(int skill)
    {
        Walk("Cindrue", 0xA9B40117, new(156.503f, 134.551f, 66.005f), new(0, 0, -.3632f, .9317f), 0xA9B4011B, new(154.15f, 133.41f, 69.01f));
        Walk("Cindrue-door", 0xA9B40036, new(146.97f, 129.806f, 66.005f), new(0, 0, -.0215f, .9998f), 0xA9B4011B, new(151.9f, 130.6f, 69.01f));
        Walk("Cindrue-leave", 0xA9B4011B, new(154.41f, 133.806f, 69.005f), new(0, 0, -.8722f, -.4892f), 0xA9B40036, new(146.97f, 129.806f, 66.005f));
        Walk("Scrivener-leave", 0xA9B30107, new(179.514f, 78.732f, 119.005f), new(0, 0, -.3223f, -.9466f), 0xA9B3003C, new(188f, 82.545f, 116f));
        Walk("Cindrue-exit", 0xA9B4011B, new(154.15f, 133.41f, 69.005f), Quaternion.Identity, 0xA9B40117, new(150f, 133f, 66f));
        Walk("Scrivener", 0xA9B30100, new(183.65f, 82.343f, 116.005f), new(0, 0, .8796f, -.4758f), 0xA9B30107, new(178.60f, 79.03f, 119.01f));
        Walk("Scrivener-exit", 0xA9B30107, new(179.514f, 78.732f, 119.005f), new(0, 0, -.3223f, -.9466f), 0xA9B30100, new(183.65f, 82.343f, 116.005f));

        void Walk(string name, uint cell, Vector3 at, Quaternion heading, uint to, Vector3 goal)
        {
            var start = new CellFrame(cell, new AcFrame(at, Quaternion.Normalize(heading)));
            using var rig = new FacilityHubWalkDatTests.Rig(fixture.Dats, start, skill, runByDefault: true);
            var options = new NavRunnerOptions { Name = name, PredictiveSteering = true, PredictiveOutdoors = true, FrameSeconds = 1.0 / 60.0 };
            // The live ghost declined these stair routes. Exercise the fallback directly
            // with open doors and no server corrections or moving NPCs.
            var end = rig.Run(rig.PointGoal(to, goal), name, options: options, measured: (r, _) =>
            {
                var summary = $"{skill} {name} {r.SteeringFields()}";
                output.WriteLine(summary);
                Assert.True(r.ProgressBacks == 0, summary);
                if (name == "Scrivener-exit")
                {
                    Assert.True(r.TurnFlips == 0 && r.RunStops <= 3, summary);
                }

                if (name is "Cindrue-door" or "Cindrue-leave")
                {
                    Assert.True(r.ContactSeconds < 0.4 && r.RunStopSeconds < 1.5 && r.TurnFlips <= 1, summary);
                }
            });
            output.WriteLine($"{skill} {end.Line}");
            Assert.True(end.Arrived && end.Rungs == 0, end.Line);
        }
    }
}
