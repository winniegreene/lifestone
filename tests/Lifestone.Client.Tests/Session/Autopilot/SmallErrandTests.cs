using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios.Journey;
using Xunit;

namespace Lifestone.Client.Tests.Session.Autopilot;

public sealed class SmallErrandTests
{
    [Theory]
    [InlineData(1, 25, 58, true)]
    [InlineData(5, 250, 138, true)]
    [InlineData(6, 250, 138, false)]
    [InlineData(1, 600, 138, false)]
    [InlineData(1, 25, 15, false)]
    public void Wait_only_for_small_distant_sales_with_the_reserve_funded(int items, long burden, double distance, bool batch)
    {
        var vendor = new GroundVendor("buyer", 1, 1, 1, default, 1, null, 1, []);
        var plan = new TownSalePlan("home", "Holtburg", [new TownSaleBuyer(vendor, items, burden, distance)], 20880, 26100, null);
        Assert.Equal(batch, SmallErrand.Sale(plan, 350000, 250000));
        Assert.False(SmallErrand.Sale(plan, 200000, 250000));
        Assert.False(SmallErrand.Sale(plan, 0, 0));
    }

    [Fact]
    public void Keep_room_for_the_hunt()
    {
        Assert.True(SmallErrand.Room(9, 4, 20880, 26100, 100, 0));
        Assert.False(SmallErrand.Room(9, 4, 24000, 26100, 100, 0));
        Assert.False(SmallErrand.Room(5, 4, 20880, 26100, 100, 0));
        Assert.False(SmallErrand.Room(9, 4, 20880, 26100, 100, 1));
        Assert.False(SmallErrand.Room(9, 4, 0, 0, 100, 0));
    }
}
