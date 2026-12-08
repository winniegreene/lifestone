using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The scripted world's level setter (<see cref="ApWorld.Level"/>) stamps each update with that world's own sequence. The reducer drops a PrivateUpdate whose byte stamp reads older than the last one
/// (<c>GameStateReducer.AcceptQualityStamp</c>, a half-range wrap), so a stamp shared by every world let the level sets of tests running beside one push its next stamp half the range on, and its new level was dropped.
/// </summary>
public sealed class ApWorldLevelTests(ITestOutputHelper output)
{
    private const string Ground = "holtburg-outskirts";

    [Fact]
    public void A_worlds_new_level_lands_whatever_levels_other_worlds_set_between()
    {
        var her = new ApWorld(Ground, output, atHome: false);
        var other = new ApWorld(Ground, output, atHome: false);
        her.Level(39);
        for (var i = 0; i < 128; i++)
        {
            other.Level(10); // half the byte stamp's range of level sets elsewhere, as test classes running in parallel make
        }

        her.Level(50);
        Assert.Equal(50, her.Trip.View.State.Self.Qualities.Level);
    }
}
