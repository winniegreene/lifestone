using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Bus;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The stats record's wiring (docs/autopilot-steer-contract.md, "The stats record"): the desk feeds it from the session's bus each frame, a reopened desk is handed the same record with what was heard while closed, the game's
/// close writes it, and with no desk there is no record. The record's own rules are <see cref="StatsRecordTests"/>.
/// </summary>
public sealed partial class SteerDeskTests
{
    [Fact]
    public void The_desk_feeds_its_stats_record_from_the_bus_and_a_reopened_desk_counts_on_in_the_same_record()
    {
        var store = new StatsMemoryStore();
        var record = new StatsRecord(store, new RecordingLogSink());
        var rig = new DeskRig(output, stats: record);
        rig.World.Trip.Vendor.R.PrivateInt(Lifestone.Client.Session.Contracts.PlayerQualities.LevelProperty, TallyLevel);
        var bus = (EventBus)rig.View.Events;
        rig.Turn();
        Assert.Same(record, rig.Desk.Stats);
        Assert.Equal(DeskRig.Self, record.Guid);
        Assert.Equal("50000A12", rig.Status.GetProperty("stats_record").GetProperty("folder").GetString());

        bus.Publish(new PlayerKilledSomething("You bring Drudge Skulker to a fiery end!"));
        bus.Publish(new SpellCastSent(27, 0x80000123, ActionSource.Automation));
        bus.Publish(new SpellFizzled(27));
        bus.Publish(new ChatReceived(new ChatLine(1, ChatKind.System, 7, null, 0, "Critical hit! You scorch Drudge Skulker for 88 points with Flame Bolt I.")));
        rig.Desk.Close("drill", rig.View);
        bus.Publish(new PlayerKilledSomething("You bring Drudge Slinker to a fiery end!")); // no desk open: the record still hears the bus
        rig.Advance(5);
        var handover = rig.Reopen();
        Assert.Same(record, handover.Stats);
        Assert.Same(record, rig.Desk.Stats);
        rig.Turn();

        rig.Desk.Close("the game is closing", rig.View, fault: false);
        var summary = store.Summary();
        var kills = summary.GetProperty("kills");
        Assert.Equal(2L, kills.GetProperty("total").GetInt64());
        Assert.Equal(["Drudge Skulker", "Drudge Slinker"], kills.GetProperty("by_creature").EnumerateObject().Select(p => p.Name));
        var cast = Assert.Single(summary.GetProperty("casts").EnumerateObject());
        Assert.Equal((27u, 1L, 1L), (cast.Value.GetProperty("id").GetUInt32(), cast.Value.GetProperty("sent").GetInt64(), cast.Value.GetProperty("fizzled").GetInt64()));
        var hit = summary.GetProperty("hits").GetProperty("top")[0];
        Assert.Equal((88L, "Flame Bolt I", "Drudge Skulker", true), (hit.GetProperty("amount").GetInt64(), hit.GetProperty("spell").GetString(), hit.GetProperty("target").GetString(), hit.GetProperty("crit").GetBoolean()));

        bus.Publish(new PlayerKilledSomething("You bring Drudge Slave to a fiery end!")); // the game's close stopped the hearing
        Assert.Equal(2L, record.Kills);
    }

    [Fact]
    public void Without_a_desk_there_is_no_record()
    {
        var rig = new DeskRig(output);
        rig.Turn();
        Assert.Null(rig.Desk.Stats);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, rig.Status.GetProperty("stats_record").ValueKind);
        rig.Desk.Close("the game is closing", rig.View, fault: false);
        Assert.Null(rig.Desk.Handover().Stats);

        var store = new StatsMemoryStore();
        var unheld = new StatsRecord(store, new RecordingLogSink()); // made, but handed to no desk: nothing feeds it
        ((EventBus)rig.View.Events).Publish(new PlayerKilledSomething("You killed Drudge Skulker!"));
        Assert.Equal(0L, unheld.Kills);
        Assert.Empty(store.Summaries);
    }
}
