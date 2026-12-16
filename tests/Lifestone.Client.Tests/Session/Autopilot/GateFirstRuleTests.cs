using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;
using Xunit;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// <see cref="GateFirstRule"/> (<c>--autopilot-gate-first</c>, docs/session.md section 195.4), pure. The facts are Qwinnie's live log of 2026-12-10 UTC: at level 10 after the worcer errand the cycle's check sent her on two
/// ladder errands before the Redoubt, where the burrow gate was held (<c>gate-held:burrow</c>, the purse 1,961 paying neither the gate's scrolls nor its level); the scrolls were bought a trip later. The scripted-world proofs are
/// in <c>LadderErrandTests.GateFirst</c> (rule 2) and <c>ResupplyStationTests.GateFirst</c> (the counters' trip for rule 1).
/// </summary>
public sealed class GateFirstRuleTests
{
    [Theory]
    [InlineData(false, true, "gate-held:burrow", "burrow", false, false, "off")]
    [InlineData(true, false, "gate-held:burrow", "burrow", false, false, "not at home")]
    [InlineData(true, true, "band", "burrow", false, false, "not held by a gate")]
    [InlineData(true, true, "gate-open:burrow", "burrow", false, false, "not held by a gate")]
    [InlineData(true, true, null, "burrow", false, false, "was not read")]
    [InlineData(true, true, "gate-held:burrow", null, false, false, "no scroll of it is payable")] // the purse and the sale do not pay: the errand's own rule decides
    [InlineData(true, true, "gate-held:burrow", "cave", false, false, "the payable scroll is the cave gate's")]
    [InlineData(true, true, "gate-held:burrow", "burrow", true, false, "asked at this level already")] // once a gate a level: a scroll the trip could not buy never loops
    [InlineData(true, true, "gate-held:burrow", "burrow", false, true, "bought and read in town before any ladder errand")]
    public void The_gates_trip_is_made_before_an_errand_only_for_a_held_gate_whose_scrolls_are_payable(bool on, bool atHome, string? reason, string? scrollGate, bool asked, bool due, string why)
    {
        Assert.Equal(due, GateFirstRule.TripDue(on, atHome, reason, scrollGate, asked, out var said));
        Assert.Contains(why.Replace("off", "=off", StringComparison.Ordinal), said, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, false, true)] // off: today's behaviour, the errand always runs
    [InlineData(false, true, true)]
    [InlineData(true, false, true)] // the next rung is shut: her level is under its band, or its gate is held after rule 1
    [InlineData(true, true, false)] // the next rung is open: she changes rung
    public void An_errand_runs_only_while_the_next_rung_is_shut(bool on, bool open, bool allowed)
    {
        Assert.Equal(allowed, GateFirstRule.ErrandAllowed(on, open, out var why));
        Assert.False(string.IsNullOrEmpty(why));
    }

    [Fact]
    public void The_option_is_registered_off_by_default_and_parses_on()
    {
        static AutopilotOptions Parse(params string[] args) => AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(args));
        Assert.False(Parse("--autopilot-job=level-up").GateFirst);
        var on = Parse("--autopilot-job=level-up", "--autopilot-gate-first=on");
        Assert.Empty(on.Errors);
        Assert.True(on.GateFirst);
        Assert.False(Parse("--autopilot-gate-first=off").GateFirst);
        Assert.NotEmpty(Parse("--autopilot-gate-first=maybe").Errors); // a bad value fails the run
        Assert.True(OptionCatalog.Registry.IsKnown(GateFirstRule.Option));
    }

    [Fact]
    public void Each_new_move_has_its_player_sentence_and_no_jargon()
    {
        string[] lines =
        [
            AutopilotPlain.GateFirstShopping("Impenetrability III", "Holtburg", "Tusker Retreat"),
            AutopilotPlain.GateFirstBought("Impenetrability III", "Holtburg", "Tusker Retreat"),
            AutopilotPlain.ErrandSkippedOpen("Nen Ai's errand", "Tusker Retreat"),
        ];

        Assert.Equal("Bought Impenetrability III in Holtburg: Tusker Retreat needs it.", lines[1]);
        Assert.StartsWith("Skipped Nen Ai's errand: Tusker Retreat is open", lines[2], StringComparison.Ordinal);
        foreach (var line in lines)
        {
            Assert.True(AutopilotPlain.Jargon(line) is null, $"jargon '{AutopilotPlain.Jargon(line)}' in: {line}");
        }
    }
}
