using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.LifestonePanels;

namespace Lifestone.Client.Tests.RetailUi.LifestonePanels;

/// <summary>
/// The clock from her creation to a level (docs/hero-video.md section 10): it counts from the creation time in her description, stops at the level message that takes her to the level, keeps that time on screen
/// and in the store, shows the same time after a reload, and says so loudly when her creation time or the time to the level is not known. Draws nothing.
/// </summary>
public sealed class LevelClockTests
{
    private const string Her = "Qwinnie";
    private const long Born = 1_700_000_000;

    [Fact]
    public void It_counts_from_her_creation_and_stops_at_the_level_message_that_takes_her_there()
    {
        var store = new MemoryScreenLayoutStore();
        var clock = new LevelClock(80, store, Lifestone.Client.Session.Autopilot.AutopilotPlain.Clock);
        clock.Saw(79);

        var counting = clock.Read(Her, Born, 79, Born + 100);
        Assert.Equal(new LevelClockReading(true, "Time to Lvl 80: 00:01:40", 100, false, LevelClockNote.Counting), counting);
        Assert.Equal(LevelClockNote.None, clock.Read(Her, Born, 79, Born + 101).Note); // each note once

        clock.LevelMessage(80, Born + 179_739);
        var stopped = clock.Read(Her, Born, 80, Born + 179_740);
        Assert.Equal(new LevelClockReading(true, "Time to Lvl 80: 49:55:39", 179_739, true, LevelClockNote.Stopped), stopped);

        clock.LevelMessage(81, Born + 200_000);
        clock.LevelMessage(82, Born + 300_000);
        var later = clock.Read(Her, Born, 82, Born + 400_000);
        Assert.Equal(new LevelClockReading(true, "Time to Lvl 80: 49:55:39 (now Lvl 82)", 179_739, true, LevelClockNote.None), later); // stays stopped, her level beside it
        Assert.Contains("seconds = 179739", store.Read(LevelClock.RecordFileName(Her)), StringComparison.Ordinal);
    }

    [Fact]
    public void A_level_message_that_skips_past_the_level_stops_it_at_that_message()
    {
        var clock = new LevelClock(80, null, Lifestone.Client.Session.Autopilot.AutopilotPlain.Clock);
        clock.Saw(78);
        clock.LevelMessage(81, Born + 5_000);

        Assert.Equal("Time to Lvl 80: 01:23:20 (now Lvl 81)", clock.Read(Her, Born, 81, Born + 9_000).Text);
    }

    [Fact]
    public void A_reload_under_the_level_shows_the_same_time_from_her_creation()
    {
        var first = new LevelClock(80, new MemoryScreenLayoutStore(), Lifestone.Client.Session.Autopilot.AutopilotPlain.Clock);
        var before = first.Read(Her, Born, 40, Born + 86_400);

        var reloaded = new LevelClock(80, new MemoryScreenLayoutStore(), Lifestone.Client.Session.Autopilot.AutopilotPlain.Clock).Read(Her, Born, 40, Born + 86_400);

        Assert.Equal(before.Text, reloaded.Text);
        Assert.Equal("Time to Lvl 80: 24:00:00", reloaded.Text);
    }

    [Fact]
    public void A_reload_past_the_level_shows_the_kept_time_and_a_new_character_does_not_take_it()
    {
        var store = new MemoryScreenLayoutStore();
        var run = new LevelClock(80, store, Lifestone.Client.Session.Autopilot.AutopilotPlain.Clock);
        run.Saw(79);
        run.LevelMessage(80, Born + 179_739);
        Assert.Equal(LevelClockNote.Stopped, run.Read(Her, Born, 80, Born + 179_739).Note);

        var reload = new LevelClock(80, store, Lifestone.Client.Session.Autopilot.AutopilotPlain.Clock);
        reload.Saw(83);
        var again = reload.Read(Her, Born, 83, Born + 500_000);
        Assert.Equal(new LevelClockReading(true, "Time to Lvl 80: 49:55:39 (now Lvl 83)", 179_739, true, LevelClockNote.Recalled), again);

        var other = new LevelClock(10, store, Lifestone.Client.Session.Autopilot.AutopilotPlain.Clock).Read(Her, Born, 83, Born + 500_000); // another level's clock: the kept time is not its
        Assert.Equal(LevelClockNote.StopTimeNotKnown, other.Note);

        var recreated = new LevelClock(80, store, Lifestone.Client.Session.Autopilot.AutopilotPlain.Clock).Read(Her, Born + 1_000_000, 83, Born + 2_000_000); // a new Qwinnie has another creation time
        Assert.Equal(new LevelClockReading(true, "Time to Lvl 80: not known (now Lvl 83)", null, true, LevelClockNote.StopTimeNotKnown), recreated);
    }

    [Fact]
    public void Past_the_level_with_no_message_and_nothing_kept_the_time_is_not_known_never_a_guess()
    {
        var clock = new LevelClock(80, new MemoryScreenLayoutStore(), Lifestone.Client.Session.Autopilot.AutopilotPlain.Clock);
        clock.LevelMessage(82, Born + 300_000); // a message before any level was known proves no crossing

        var reading = clock.Read(Her, Born, 82, Born + 400_000);
        Assert.Equal(new LevelClockReading(true, "Time to Lvl 80: not known (now Lvl 82)", null, true, LevelClockNote.StopTimeNotKnown), reading);
        Assert.Equal(LevelClockNote.None, clock.Read(Her, Born, 82, Born + 400_001).Note);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0L)]
    public void No_creation_time_shows_no_clock_and_says_so_once(long? created)
    {
        var clock = new LevelClock(80, null, Lifestone.Client.Session.Autopilot.AutopilotPlain.Clock);

        Assert.Equal(new LevelClockReading(false, string.Empty, null, false, LevelClockNote.None), clock.Read(Her, created, 0, Born)); // before her description: nothing to say yet
        Assert.Equal(new LevelClockReading(false, string.Empty, null, false, LevelClockNote.NoCreationTime), clock.Read(Her, created, 12, Born));
        Assert.Equal(LevelClockNote.None, clock.Read(Her, created, 12, Born + 1).Note);
    }

    [Fact]
    public void The_kept_time_is_beside_her_settings_file_under_her_name()
    {
        Assert.Equal("LevelClock-Qwinnie.txt", LevelClock.RecordFileName(Her));
        Assert.Equal("LevelClock-a_b.txt", LevelClock.RecordFileName("a/b")); // a name a file cannot hold, as her settings file's
    }
}
