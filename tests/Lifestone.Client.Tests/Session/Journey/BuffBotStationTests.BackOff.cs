using System.Globalization;
using System.Text.RegularExpressions;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Animation;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The owner's ruling of 2026-11-23: after the fee's give, which walks her to the bot (the rig's <see cref="Bot.PullOnGive"/>, as ACE's give does), she steps back to stand
/// <see cref="BuffBotStation.BackOffNearMetres"/> to <see cref="BuffBotStation.BackOffFarMetres"/> from him before the word, by the walk-back key; one named recovery, then the step is given up by name and the round goes on.
/// </summary>
public sealed partial class BuffBotStationTests
{
    private static double BackOffAfter(string line) =>
        double.Parse(Regex.Match(line, @"back off: check after: she stands (\d+\.\d) m").Groups[1].Value, CultureInfo.InvariantCulture);

    private static Bot PaidPulled(int stuckPresses = 0)
    {
        var bot = new Bot { PullOnGive = 1 };
        bot.Level(74);
        bot.Scarabs(ScarabStack, 3);
        bot.Body.StuckPresses = stuckPresses;
        return bot;
    }

    [Fact]
    public void After_the_give_she_steps_back_to_four_to_five_metres_then_faces_the_bot_and_tells_the_word()
    {
        var bot = PaidPulled();
        var (run, status, f) = bot.Run();

        Assert.True(status == ScenarioStatus.Succeeded && run.Ok, run.Failure + " / " + run.VerdictFields());
        Assert.Equal(("ok", 1, 0, N), (f.Groups["backoff"].Value, Int(f, "gave"), Int(f, "recoveries"), Int(f, "landed")));
        Assert.Equal([(MotionCommands.WalkBackwards, true), (MotionCommands.WalkBackwards, false)], bot.Body.Walks); // one press, one release, none held after

        var lines = bot.Log.ToList();
        var gave = At(lines, "give: one Platinum Scarab");
        var before = At(lines, "back off: check before: she stands 1.0 m from the bot after the give");
        var after = lines.FindIndex(l => l.Contains("back off: check after: she stands ", StringComparison.Ordinal));
        var face = lines.FindLastIndex(l => l.Contains("face the bot: check before: she stands ", StringComparison.Ordinal));
        var told = At(lines, "told 'tusker'");
        Assert.True(gave >= 0 && before > gave && after > before && face > after && told > face, "the give, check before, the step, check after, the face, then the word");
        Assert.InRange(BackOffAfter(lines[after]), BuffBotStation.BackOffNearMetres, BuffBotStation.BackOffFarMetres);
        Assert.Contains($"face the bot: check before: she stands {BackOffAfter(lines[after]):0.0} m from it", lines[face], StringComparison.Ordinal); // the face step reads the same body
    }

    [Fact]
    public void A_step_that_does_not_move_her_takes_its_one_recovery_and_ends_in_the_stand()
    {
        var bot = PaidPulled(stuckPresses: 1);
        var (run, status, f) = bot.Run();

        Assert.True(status == ScenarioStatus.Succeeded && run.Ok, run.Failure + " / " + run.VerdictFields());
        Assert.Equal(("recovered", 1), (f.Groups["backoff"].Value, Int(f, "recoveries")));
        Assert.Equal(4, bot.Body.Walks.Count); // two presses and their releases
        var lines = bot.Log.ToList();
        var first = lines.FindIndex(l => l.Contains("back off: check after: she stands 1.0 m from the bot after 6.0 s", StringComparison.Ordinal)); // held its whole allowance, moved nowhere
        var recovery = At(lines, "recovery=back-off-again: she stands 1.0 m from the bot, outside 4 to 5 m: one more step back");
        var second = lines.FindLastIndex(l => l.Contains("back off: check after: she stands ", StringComparison.Ordinal));
        Assert.True(first >= 0 && recovery > first && second > recovery, "check after, the recovery, check after");
        Assert.InRange(BackOffAfter(lines[second]), BuffBotStation.BackOffNearMetres, BuffBotStation.BackOffFarMetres);
    }

    [Fact]
    public void A_step_blocked_through_its_recovery_is_given_up_by_name_and_the_round_goes_on_where_she_stands()
    {
        var bot = PaidPulled(stuckPresses: 2);
        var (run, status, f) = bot.Run();

        Assert.True(status == ScenarioStatus.Succeeded && run.Ok, run.Failure + " / " + run.VerdictFields()); // the round's spells reach her at 1 m
        Assert.Equal(("given-up", 1, N), (f.Groups["backoff"].Value, Int(f, "recoveries"), Int(f, "landed")));
        Assert.Equal(4, bot.Body.Walks.Count); // bounded: the step and its one recovery, no third press
        var lines = bot.Log.ToList();
        Assert.Single(lines, l => l.Contains("WARNING: back off: given up: she stands 1.0 m from the bot after one step and its recovery; the stop goes on where she stands", StringComparison.Ordinal));
        Assert.True(At(lines, "WARNING: back off: given up") < At(lines, "told 'tusker'"));
    }

    [Fact]
    public void With_no_give_she_takes_no_step_back()
    {
        // A free round: no give, no step.
        var free = new Bot { PullOnGive = 1 };
        var (run, status, f) = free.Run();
        Assert.True(status == ScenarioStatus.Succeeded && run.Ok, run.Failure);
        Assert.False(f.Groups["backoff"].Success);
        Assert.DoesNotContain(free.Log, l => l.Contains("back off:", StringComparison.Ordinal));
        Assert.Empty(free.Body.Walks);

        // A paid round on a credit she holds: no give, so she stands where the walk left her and the step is not needed.
        var held = new Bot { Credits = 2, PullOnGive = 1 };
        held.Level(74);
        var (run2, status2, f2) = held.Run();
        Assert.True(status2 == ScenarioStatus.Succeeded && run2.Ok, run2.Failure);
        Assert.False(f2.Groups["backoff"].Success);
        Assert.Empty(held.Body.Walks);
        Assert.Single(held.Log, l => l.Contains("back off: check before: she stands ", StringComparison.Ordinal) && l.Contains("not nearer than 4 m: no step", StringComparison.Ordinal));
    }
}
