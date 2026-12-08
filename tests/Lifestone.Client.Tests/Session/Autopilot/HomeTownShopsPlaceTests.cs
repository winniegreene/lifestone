using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Data.Animation;
using Lifestone.Data.World;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// <see cref="AutopilotScenario.Classify"/>: the landblocks where the home town's own vendors and scriveners stand are home. Holtburg's scriveners stand in 0xA9B3, which no travel place holds
/// (<c>TODO(m7-place-a9b3)</c>), so Qwinnie's run of 2026-12-07 (<c>cache/m6/sprint/run-fresh-m6r6/one-window.log</c>) read <c>known-state place=elsewhere</c> there three times and walked home each time:
/// 10:36:00.605 (cell 0xA9B3003C, right after a trip to the Scrivener of Item Magic), 11:57:03.962 (0xA9B30020) and 12:04:46.198 (0xA9B30107).
/// </summary>
public sealed class HomeTownShopsPlaceTests
{
    private static GameState At(uint cell)
    {
        var state = new GameState();
        state.Self.Position = new CellFrame(cell, new AcFrame(new Vector3(100, 100, 100), Quaternion.Identity));
        return state;
    }

    [Theory]
    [InlineData("holtburg-redoubt", 0xA9B3003Cu, AutopilotPlace.Home)] // the Scrivener of Item Magic's own outdoor cell (10:36:00.605)
    [InlineData("holtburg-redoubt", 0xA9B30020u, AutopilotPlace.Home)] // 11:57:03.962
    [InlineData("holtburg-redoubt", 0xA9B30107u, AutopilotPlace.Home)] // the scriveners' hall (12:04:46.198)
    [InlineData("holtburg-redoubt", 0xA9B40019u, AutopilotPlace.Home)] // the lifestone, as ever
    [InlineData("holtburg-redoubt", 0x016301ACu, AutopilotPlace.Ground)] // the Redoubt
    [InlineData("holtburg-outskirts", 0xA9B3003Cu, AutopilotPlace.Ground)] // a ground whose landblocks hold the shops reads the ground first, as before
    [InlineData("holtburg-redoubt", 0x27800021u, AutopilotPlace.Elsewhere)] // Fort Tethana's lifestone landblock: no shop of Holtburg's stands there
    public void The_landblocks_of_the_home_towns_own_shops_are_home(string groundKey, uint cell, AutopilotPlace place)
    {
        var ground = GroundCatalog.Get(groundKey);
        Assert.Contains(ground.Scriveners, v => v.Cell >> 16 == 0xA9B3); // the landblock is the home town's data, not the test's
        Assert.Equal(place, AutopilotScenario.Classify(At(cell), ground));
    }
}
