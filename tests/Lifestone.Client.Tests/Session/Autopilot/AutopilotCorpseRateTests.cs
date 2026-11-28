using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// Each ground's corpse rate survives a relaunch in the checkpoint (<see cref="AutopilotCheckpoint.CorpseRates"/>), so a session's first load cycle prices its opening with it (<see cref="CycleLoad.CarriedRate"/>); and the autopilot
/// publishes the quest materials of the quests she may still run for the sale (<see cref="QuestUseHolds"/>). Over the scripted ACE of <see cref="AutopilotRig"/> on the den.
/// </summary>
public sealed class AutopilotCorpseRateTests(ITestOutputHelper output)
{
    private const string Character = "BSD Mage";

    private static MemoryCheckpointStore FileWith(uint guid, params CheckpointCorpseRate[] rates) => new()
    {
        Json = new AutopilotCheckpoint { Character = Character, CharacterGuid = guid, Ground = Den, State = "stopped", Completed = true, Stop = "request:stop-file", CorpseRates = [.. rates] }.ToJson(),
    };

    private ApWorld World()
    {
        var w = new ApWorld(Den, output) { Prime = c => { c.Facts.LifestoneTied = true; c.Facts.SetPortalTie(Den, PortalTie.Tied); } };
        w.OwnKit();
        return w;
    }

    private static void RunToTheFightAndStop(ApWorld w, AutopilotScenario autopilot)
    {
        w.Run(autopilot, a => a.State == AutopilotState.Fight);
        autopilot.RequestStop("test");
        w.Run(autopilot);
    }

    [Fact]
    public void The_checkpoint_gives_the_corpse_rates_back_to_the_same_guid_only_and_skips_a_bad_one()
    {
        var store = FileWith(0x50000001, new CheckpointCorpseRate { Ground = "tusker-abode", PerHour = 181 }, new CheckpointCorpseRate { Ground = "tusker-cave", PerHour = 0 }, new CheckpointCorpseRate { Ground = string.Empty, PerHour = 90 });

        var read = AutopilotCheckpoint.ReadCorpseRates(store, Character, 0x50000001, out var why);
        Assert.Equal(181.0 / 3600, Assert.Single(read!).Value, 12);
        Assert.Equal("tusker-abode", read!.Single().Key);
        Assert.StartsWith("the checkpoint of character 0x50000001 (written in the stopped state, stop=request:stop-file)", why, StringComparison.Ordinal);

        Assert.Null(AutopilotCheckpoint.ReadCorpseRates(store, Character, 0x50000002, out why)); // a character re-created under the same name
        Assert.Contains("another character's", why, StringComparison.Ordinal);
        Assert.Null(AutopilotCheckpoint.ReadCorpseRates(new MemoryCheckpointStore { Json = new AutopilotCheckpoint { Character = Character, CharacterGuid = 0x50000001 }.ToJson() }, Character, 0x50000001, out why));
        Assert.StartsWith("the checkpoint holds no corpse rate", why, StringComparison.Ordinal);
    }

    [Fact]
    public void A_sessions_first_cycle_opens_with_the_rate_an_earlier_session_read_and_the_checkpoint_carries_it_on()
    {
        var w = World();
        var guid = w.Trip.Vendor.State.Self.Guid;
        var store = FileWith(guid, new CheckpointCorpseRate { Ground = "tusker-abode", PerHour = 181 });
        var autopilot = w.Autopilot(new AutopilotOptions(), store);
        RunToTheFightAndStop(w, autopilot);

        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot loot: the corpse rates carried from the checkpoint of character 0x{guid:X8}", StringComparison.Ordinal) && l.EndsWith("tusker-abode 181 an hour", StringComparison.Ordinal));
        var load = CycleLoad.For(w.Trip.Vendor.State);
        Assert.Equal(181.0 / 3600, load.CarriedRate("tusker-abode", out var source)!.Value, 12);
        Assert.Equal("her last cycle's on this ground, in an earlier session", source);
        Assert.Contains("the lowest of her grounds (tusker-abode, in an earlier session)", load.CarriedRate(Den, out var other) is not null ? other : string.Empty, StringComparison.Ordinal);

        // no cycle of this session read the abode: the checkpoint written at the stop carries the earlier rate on
        var saved = AutopilotCheckpoint.ReadCorpseRates(store, Character, guid, out _);
        Assert.Equal(181.0 / 3600, saved!["tusker-abode"], 12);
    }

    [Fact]
    public void A_session_with_no_rate_carried_says_so_and_writes_none()
    {
        var w = World();
        var store = new MemoryCheckpointStore();
        var autopilot = w.Autopilot(new AutopilotOptions(), store);
        RunToTheFightAndStop(w, autopilot);

        Assert.Contains(w.Lines, l => l.StartsWith("autopilot loot: no corpse rate is carried: no checkpoint file is there", StringComparison.Ordinal));
        Assert.Null(AutopilotCheckpoint.ReadCorpseRates(store, Character, w.Trip.Vendor.State.Self.Guid, out var why));
        Assert.StartsWith("the checkpoint holds no corpse rate", why, StringComparison.Ordinal);
    }

    [Fact]
    public void The_autopilot_publishes_the_quest_materials_of_the_quests_she_may_still_run_for_the_sale()
    {
        var w = World();
        var autopilot = w.Autopilot(new AutopilotOptions(), new MemoryCheckpointStore());
        Assert.Null(QuestUseHolds.For(w.Trip.Vendor.State).Published);
        RunToTheFightAndStop(w, autopilot);

        var published = QuestUseHolds.For(w.Trip.Vendor.State).Published;
        Assert.NotNull(published);
        Assert.Equal("lubziklan-stolen-goods", published!.QuestOf(30543)); // the Cove Apple Baking Pan: a pick-up and a give of the one-time errand, not done on her yet
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot quests: the sale keeps ", StringComparison.Ordinal) && l.Contains("30543:lubziklan-stolen-goods", StringComparison.Ordinal));
    }
}
