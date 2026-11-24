using Lifestone.Client.RetailUi.Panels;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The link status page's numbers and timing without the UI (<see cref="LinkStatusPageRules"/>, <see cref="LinkPageClock"/>; <c>gmLinkStatusUI::Update</c> 11.6096 0x004AB220,
/// <c>ListenToGlobalMessage</c> 0x004AB490, <c>RecvNotice_Ping</c> 0x004AB4D0; docs/retail-ui.md section 23.23).
/// </summary>
public sealed class LinkStatusPageRulesTests
{
    [Fact]
    public void The_loss_is_the_percentage_by_default_and_twice_the_ratio_in_retail()
    {
        Assert.Equal(2.0, LinkStatusPageRules.ShownLoss(2.0, retail: false));
        Assert.Equal(0.04, LinkStatusPageRules.ShownLoss(2.0, retail: true), 12);
        Assert.Equal(0.02, LinkStatusPageRules.ShownLoss(1.0, retail: true), 12);
    }

    [Theory]
    [InlineData(0.0, null)]
    [InlineData(-1.0, null)]
    [InlineData(0.0164, 16.4)]
    public void The_ping_is_milliseconds_only_above_0(double roundTrip, double? milliseconds)
    {
        var shown = LinkStatusPageRules.PingMilliseconds(roundTrip);
        Assert.Equal(milliseconds.HasValue, shown.HasValue);
        if (milliseconds is { } ms)
        {
            Assert.Equal(ms, shown!.Value, 9);
        }
    }

    [Fact]
    public void Showing_asks_for_a_ping_and_each_due_update_comes_every_5_seconds()
    {
        var clock = new LinkPageClock();
        Assert.Equal((-1.0, -1.0, -1.0, false), (clock.NextUpdate, clock.LastPingRequest, clock.RoundTrip, clock.PleaseRequestPing));

        clock.OnShown();
        Assert.True(clock.ShouldPing(10.0));
        clock.Pinged(10.0);
        Assert.False(clock.ShouldPing(10.0));

        Assert.True(clock.Tick(10.0)); // the first frame after the show (next-update was -1)
        Assert.Equal(15.0, clock.NextUpdate);
        Assert.False(clock.Tick(14.9));
        Assert.True(clock.Tick(15.0));
        Assert.Equal(20.0, clock.NextUpdate);
    }

    [Fact]
    public void An_answer_times_the_round_trip_and_the_next_due_update_pings_again()
    {
        var clock = new LinkPageClock();
        clock.OnShown();
        clock.Pinged(10.0);
        Assert.True(clock.Tick(10.0));

        Assert.False(clock.OnPing(10.016, shown: true)); // not due yet
        Assert.Equal(0.016, clock.RoundTrip, 9);
        Assert.True(clock.PleaseRequestPing);
        Assert.True(clock.Tick(15.0));
        Assert.True(clock.ShouldPing(15.0));
    }

    [Fact]
    public void Hidden_the_answer_is_timed_but_asks_for_nothing()
    {
        var clock = new LinkPageClock();
        clock.OnShown();
        clock.Pinged(10.0);
        clock.OnHidden();

        Assert.False(clock.OnPing(10.5, shown: false));
        Assert.Equal(0.5, clock.RoundTrip, 9);
        Assert.False(clock.PleaseRequestPing);
    }

    [Fact]
    public void Without_an_answer_a_ping_is_asked_again_after_120_seconds()
    {
        var clock = new LinkPageClock();
        clock.OnShown();
        clock.Pinged(10.0);

        Assert.False(clock.ShouldPing(129.9));
        Assert.True(clock.ShouldPing(130.0));
    }
}
