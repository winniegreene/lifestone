using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The pass a trip runs at home, and the home arrow after it.
/// <list type="bullet">
/// <item><see cref="GateScrollRule.PassBeforeReadAgain"/>: whether her pass runs at the trip's home before the rung is read again. Qwinnie's run of 2026-12-07 (<c>cache/m6/sprint/run-fresh-m6r6/one-window.log</c>,
/// 10:36:00.578 to .579): the first read <c>gate-held:burrow</c> with Impenetrability and Bludgeon Bane up at level 0 of 3, the bot not due, no pass, and the read again the same.</item>
/// <item><see cref="AutopilotScenario.PassStandsAtHome"/>: the home arrow's "known-state -> buff: home" ran a second pass straight after the trip's, casting nothing (r5 2026-12-06 11:13:46.533 and 2026-12-07 05:08:28.499,
/// r6 2026-12-07 13:50:56.089: 3.6 s in all).</item>
/// </list>
/// </summary>
public sealed class AutopilotGatePassTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(true, "gate-held:burrow", 2, true)] // 10:36:00: the two armour lines just learned, never cast: the pass runs, then the read
    [InlineData(true, "gate-held:burrow", -1, true)] // the lines unread: the pass reads them itself
    [InlineData(true, "gate-held:burrow", 0, false)] // a pass ran in the trip (beside the round, or after a failed stop): none twice
    [InlineData(false, "gate-held:burrow", 2, false)] // the option off: no read again, no pass for it
    [InlineData(true, "band", 2, false)] // a read nothing at home changes
    [InlineData(true, null, 2, false)] // the first read moved her
    public void Her_pass_runs_before_the_read_again_only_when_the_gate_held_and_she_has_lines_to_cast(bool on, string? first, int casts, bool pass)
    {
        Assert.Equal(pass, GateScrollRule.PassBeforeReadAgain(on, first, casts, out var why));
        Assert.Contains(GateScrollRule.Token, why, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(100, 50, 200, 200, 0, true, "stands")] // r6 13:50:56: the pass ended seconds ago, nothing to cast
    [InlineData(double.NaN, 50, 200, 200, 0, false, "no whole pass")]
    [InlineData(100, 101, 200, 200, 0, false, "a fight began")]
    [InlineData(100, 50, 199, 200, 0, false, "spellbook changed")] // a scroll read since: its line is cast
    [InlineData(100, 50, 200, 200, 3, false, "3 line(s) are due")]
    [InlineData(100, 50, 200, 200, -1, false, "cannot be read")]
    public void A_pass_ended_in_the_run_stands_for_the_home_arrows_with_no_fight_since_the_same_book_and_nothing_to_cast(double endedAt, double fightAt, int passBook, int book, int casts, bool stands, string words)
    {
        Assert.Equal(stands, AutopilotScenario.PassStandsAtHome(110, endedAt, fightAt, passBook, book, casts, out var why));
        Assert.Contains(words, why, StringComparison.Ordinal);
    }

    [Fact]
    public void The_level_up_job_owns_the_gate_pass_and_a_pass_it_ends_well_stands_for_the_home_arrows()
    {
        var w = new ApWorld("holtburg-outskirts", output, atHome: true);
        w.Level(10);
        w.OwnKit();
        JourneyContext? context = null;
        w.Prime = c => context = c;
        var autopilot = w.Autopilot(new AutopilotOptions { Job = AutopilotJob.LevelUp, Minutes = 30, LadderQuests = false });
        var owner = Assert.IsAssignableFrom<IGatePassOwner>(context!.Facts.GatePass);

        Assert.Null(owner.Begin(w.Trip.View)); // no read of the rung held her at a gate: no pass for it
        Assert.Contains(w.Lines, l => l.StartsWith("ladder: pass: before the rung is read again at the trip's home: check before: no read again (", StringComparison.Ordinal));

        ArmourBuffLedger.For(w.Trip.Vendor.State).MarkSeeded(); // the lines are read: this world's character has none her pass would cast
        owner.Ended(w.Trip.View, ok: true, "rebuffed=yes");
        Assert.Contains(w.Lines, l => l.StartsWith("ladder: pass: before the rung is read again: check after: a whole pass ended at the trip's home", StringComparison.Ordinal));
        Assert.True(double.IsFinite(autopilot.HandOver.PassEndedAt)); // the pass's end is the run's, which the home arrow reads (PassStandsAtHome)
    }
}
