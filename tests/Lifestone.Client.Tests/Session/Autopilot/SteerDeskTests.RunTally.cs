using System.Text.Json;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Bus;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The desk's <c>run_tally</c> block and <c>xp.to_target</c> in status.json (docs/autopilot-steer-contract.md, "status.json"): written with the contract's names and her sheet's start values, a kill notice counted at the next
/// picture while its fight is still open (before the cycle adds the fight's kills), and one tally a process, carried to the desk reopened after a fault with the kills heard while no desk was open.
/// </summary>
public sealed partial class SteerDeskTests
{
    private const int TallyLevel = 30;

    private static JsonElement RunTally(DeskRig rig) => rig.Status.GetProperty("run_tally");

    /// <summary>A desk over a character whose level the server has said (the rig's sheet has none).</summary>
    private DeskRig LevelledRig()
    {
        var rig = new DeskRig(output);
        rig.World.Trip.Vendor.R.PrivateInt(PlayerQualities.LevelProperty, TallyLevel);
        return rig;
    }

    [Fact]
    public void The_status_holds_the_run_tally_and_the_experience_to_the_target_level()
    {
        var rig = LevelledRig();
        rig.Turn();
        var status = rig.Status;
        Assert.True(status.GetProperty("xp").TryGetProperty("to_target", out _));
        Assert.True(status.GetProperty("xp").TryGetProperty("level_share", out _));
        Assert.True(status.TryGetProperty("capacity", out _));
        Assert.Equal(JsonValueKind.String, status.GetProperty("run").ValueKind); // the run folder's name keeps its key
        var run = RunTally(rig);
        Assert.Equal(
            ["started_utc", "seconds", "autopilot_seconds", "cycles", "kills", "deaths", "retreats", "trips", "spent_xp", "xp_start", "xp_gained", "level_start", "pyreals_start", "last_kill_utc", "last_kill"],
            run.EnumerateObject().Select(p => p.Name));
        var q = rig.View.State.Self.Qualities;
        Assert.Equal((q.TotalExperience, 0L, TallyLevel, (long)q.CoinValue), (run.GetProperty("xp_start").GetInt64(), run.GetProperty("xp_gained").GetInt64(), run.GetProperty("level_start").GetInt32(), run.GetProperty("pyreals_start").GetInt64()));
        Assert.Equal(JsonValueKind.Null, run.GetProperty("autopilot_seconds").ValueKind); // the dial has made no scenario yet
    }

    [Fact]
    public void A_kill_notice_in_the_open_fight_is_counted_at_the_next_picture()
    {
        var rig = LevelledRig();
        var bus = (EventBus)rig.View.Events;
        rig.Turn(); // the desk opens before the fight: its baseline
        rig.Logic.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Logic.Scenario is { State: AutopilotState.Fight }));
        bus.Publish(new PlayerKilledSomething("You killed the Drudge Skulker!")); // the server's notice for each killing blow (the den's scripted fight counts its own kills without one)
        bus.Publish(new PlayerKilledSomething("You killed the Drudge Slinker!"));
        var scenario = rig.Logic.Scenario!;
        Assert.Equal(0, scenario.Totals.Kills + scenario.CycleTally.Kills); // no cycle has added a fight's kills yet
        rig.Advance(OrderDesk.StatusSeconds);
        rig.Turn();
        var run = RunTally(rig);
        output.WriteLine(run.GetRawText());
        Assert.Equal((2, "You killed the Drudge Slinker!"), (run.GetProperty("kills").GetInt32(), run.GetProperty("last_kill").GetString()));
        Assert.Equal(JsonValueKind.Number, run.GetProperty("autopilot_seconds").ValueKind);
    }

    [Fact]
    public void A_desk_reopened_after_a_fault_counts_on_in_the_same_tally_with_the_kills_heard_while_closed()
    {
        var rig = LevelledRig();
        var bus = (EventBus)rig.View.Events;
        rig.Turn();
        var started = RunTally(rig).GetProperty("started_utc").GetString();
        bus.Publish(new PlayerKilledSomething("You killed the first one!"));
        rig.Advance(OrderDesk.StatusSeconds);
        rig.Turn();
        Assert.Equal(1, RunTally(rig).GetProperty("kills").GetInt32());

        rig.Desk.Close("drill", rig.View);
        bus.Publish(new PlayerKilledSomething("You killed the second one!")); // no desk open
        rig.Advance(5);
        var handover = rig.Reopen();
        Assert.NotNull(handover.Run);
        rig.Turn();
        var run = RunTally(rig);
        Assert.Equal((started, 2, "You killed the second one!"), (run.GetProperty("started_utc").GetString(), run.GetProperty("kills").GetInt32(), run.GetProperty("last_kill").GetString()));
        Assert.True(run.GetProperty("seconds").GetDouble() >= 5);
    }
}
