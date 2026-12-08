using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// <see cref="StartupAudit.ReadKit"/> takes each stock line's call from the counters (<see cref="LogisticsCounters.OutlookOf"/>): a line the purse holds back, or one only skippable buffs burn, calls no trip there either.
/// Qwinnie's run of 2026-12-07 (<c>cache/m6/sprint/run-fresh-m6r6/one-window.log</c>): at 10:36:29.440 the audit read "short: Prismatic Taper 45&lt;60, Potion of Healing 0&lt;6, Mana Potion 2&lt;10; fix=a trip to Holtburg first"
/// with a purse of 43 pyreals ("the purse 43 does not pay", 10:36:00.580); the counters said "None: all well" at .501, and the chat said "made a supply trip to Holtburg" at .528 with no trip made.
/// </summary>
public sealed class AuditKitCountersTests(ITestOutputHelper output)
{
    [Fact]
    public void A_line_the_counters_hold_back_is_neither_short_nor_low_in_the_audit_and_calls_no_trip()
    {
        var w = new ApWorld(Den, output, held: static l => Math.Max(l.StopUnder, l.TripUnder - 1), atHome: true); // every line at or over its stop line and under its trip line: "low"
        w.Trip.Vendor.Coins(43);
        w.Trip.Vendor.R.Tick();
        var state = w.Trip.Vendor.State;
        foreach (var entry in state.Self.Inventory.Pack.ToList())
        {
            if (state.Objects.TryGet(entry.Guid, out var o) && (o.ItemType & 0x40000) != 0)
            {
                w.Trip.Vendor.Remove(entry.Guid); // no trade notes: the purse is the 43 pyreals
            }
        }

        w.Trip.Vendor.R.Tick();
        w.Level(12);
        var counters = new LogisticsCounters(w.Ground, []);

        var kit = StartupAudit.ReadKit(w.Trip.View.State, w.Ground, counters);

        var held = Enumerable.Range(0, counters.LineCount).Where(i => counters.OutlookOf(i).Call is StockCall.HeldBack or StockCall.WaitsForTrip).Select(i => counters.LineAt(i).Name).ToList();
        Assert.NotEmpty(held); // the purse pays none of the short lines
        Assert.False(kit.Verdict.IsTrip, kit.Verdict.Reason);
        Assert.DoesNotContain(kit.Short.Concat(kit.Low), l => held.Any(name => l.StartsWith(name + " ", StringComparison.Ordinal)));
        Assert.Contains(kit.HeldBack, l => held.Any(name => l.StartsWith(name + " ", StringComparison.Ordinal))); // named, not dropped
        var forCoin = Enumerable.Range(0, counters.LineCount).Any(i => counters.OutlookOf(i).Call == StockCall.HeldBack);
        Assert.True(forCoin); // the purse of 43 holds back at least one line, not only skippable buffs
        Assert.Equal(forCoin, kit.HeldForCoin); // the way out asks the counters again after a sale at home (GateScrollRule.AtWayOut)
    }

    [Fact]
    public void The_note_written_before_the_trip_is_replaced_by_what_the_trip_did()
    {
        var audit = new StartupAudit("start", 0);
        audit.Note("made a supply trip to Holtburg");
        audit.Renote("made a supply trip to Holtburg", "found no supply trip needed in Holtburg after all"); // 10:36:29.502 "no trip was due", then the chat line at .528
        audit.Renote("a note never written", "nothing");
        Assert.Equal(["found no supply trip needed in Holtburg after all"], audit.Notes);
    }
}
