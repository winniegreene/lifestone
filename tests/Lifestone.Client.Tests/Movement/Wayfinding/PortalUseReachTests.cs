using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session;
using Xunit;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>The height rule of a portal's reach (<see cref="PortalUseReach"/>) and its option, <c>--hop-use-reach</c>. Scripted: no body, no creature, no server.</summary>
public sealed class PortalUseReachTests
{
    /// <summary>
    /// A body within a storey of the portal's origin is on its level; one further over or under is not, and the refusal names the portal and the side. The first row is the live case: Dora's feet at z 229.047 beside the
    /// Crystal Mine Extreme portal 0x775D7007 at z 308.83 (lifestone.log, 2026-12-01T21:27:50.701Z and 21:27:49.507Z). The Tainted Grotto row is its portal 2 m over the tile's 24.0 (landblock_instance 0x7BE69004 at z 26.005).
    /// </summary>
    [Theory]
    [InlineData(229.047f, 308.83f, "79.8 m over")]
    [InlineData(0f, 3.01f, "3.0 m over")]
    [InlineData(10f, 6.9f, "3.1 m under")]
    [InlineData(0f, 3f, null)]
    [InlineData(3f, 0f, null)]
    [InlineData(24f, 26.005f, null)]
    [InlineData(-0.163f, -0.163f, null)]
    public void A_portal_more_than_a_storey_over_or_under_her_is_off_her_level(float bodyZ, float portalZ, string? says)
    {
        var refusal = PortalUseReach.Refusal("Crystal Mine Extreme", bodyZ, portalZ);
        Assert.Equal(says is not null, PortalUseReach.OffHerLevel(bodyZ, portalZ));
        if (says is null)
        {
            Assert.Null(refusal);
            return;
        }

        Assert.StartsWith("Crystal Mine Extreme stands " + says + " her", refusal, StringComparison.Ordinal);
        Assert.Contains("Position.CylinderDistance", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void The_option_is_on_by_default_and_reads_its_three_words()
    {
        Assert.Equal(HopUseReachMode.On, SessionOptions.Parse([]).HopUseReach);
        Assert.Equal(HopUseReachMode.On, new WalkAwareness().HopUseReach);
        Assert.Equal(HopUseReachMode.Report, SessionOptions.Parse(["--hop-use-reach=report"]).HopUseReach);
        Assert.Equal(HopUseReachMode.On, SessionOptions.Parse(["--hop-use-reach=on"]).HopUseReach);
        Assert.Equal(HopUseReachMode.Off, SessionOptions.Parse(["--hop-use-reach=off"]).HopUseReach);
        var bad = SessionOptions.Parse(["--hop-use-reach=maybe"]);
        Assert.Single(bad.Errors);
        Assert.Equal(HopUseReachMode.On, bad.HopUseReach);
    }
}
