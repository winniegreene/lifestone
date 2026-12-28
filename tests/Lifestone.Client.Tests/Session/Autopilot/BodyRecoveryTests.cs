using Lifestone.Client.Session.Autopilot;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>The body-recovery rule's table (<see cref="BodyRecovery.Next"/>) and its HUD sentences, docs/milestones/m6-finalization.md row F-0183.</summary>
public sealed class BodyRecoveryTests
{
    public static TheoryData<string, BodyAsk, BodyAnswer> Rows => new()
    {
        { "a death with none open: try at once", new(BodyEvent.Death, BodyTryEnd.None, false, false, 0, 0, true), new(BodyMove.TryNow, 0, 0, false) },
        { "recovered on try 1: done", new(BodyEvent.TryEnded, BodyTryEnd.Recovered, true, false, 0, 0, true), new(BodyMove.Done, 0, 0, false) },
        { "nothing owed: done", new(BodyEvent.TryEnded, BodyTryEnd.NothingOwed, true, false, 0, 0, true), new(BodyMove.Done, 0, 0, false) },
        { "coin only, not fetched: done, never a stop", new(BodyEvent.TryEnded, BodyTryEnd.CoinOnly, true, false, 0, 0, true), new(BodyMove.Done, 0, 0, false) },
        { "health under on try 1: burn, rung held", new(BodyEvent.TryEnded, BodyTryEnd.Aborted, true, false, 0, 0, true), new(BodyMove.Burn, 1, 0, true) },
        { "not found on try 1: burn", new(BodyEvent.TryEnded, BodyTryEnd.NotFound, true, false, 0, 0, true), new(BodyMove.Burn, 1, 0, true) },
        { "clock-rotted on try 1: burn, no stop", new(BodyEvent.TryEnded, BodyTryEnd.Rotted, true, false, 0, 0, true), new(BodyMove.Burn, 1, 0, true) },
        { "corpse lost on try 1: burn", new(BodyEvent.TryEnded, BodyTryEnd.CorpseLost, true, false, 0, 0, true), new(BodyMove.Burn, 1, 0, true) },
        { "death on try 1: burn, older body kept, newer queued, try counted", new(BodyEvent.Death, BodyTryEnd.None, true, true, 0, 0, true), new(BodyMove.Burn, 1, 1, true) },
        { "death during the burn: burn goes on, older kept, tries unchanged", new(BodyEvent.Death, BodyTryEnd.None, true, false, 1, 0, true), new(BodyMove.Burn, 1, 1, true) },
        { "a second death during the burn queues too", new(BodyEvent.Death, BodyTryEnd.None, true, false, 1, 1, true), new(BodyMove.Burn, 1, 2, true) },
        { "burn over: try 2", new(BodyEvent.BurnOver, BodyTryEnd.None, true, false, 1, 0, true), new(BodyMove.TryNow, 1, 0, false) },
        { "any failure on try 2: stop", new(BodyEvent.TryEnded, BodyTryEnd.NotFound, true, false, 1, 0, true), new(BodyMove.Stop, 2, 0, false) },
        { "death on try 2: stop", new(BodyEvent.Death, BodyTryEnd.None, true, true, 1, 0, true), new(BodyMove.Stop, 2, 1, false) },
        { "no rung below after try 1: burn with no hold", new(BodyEvent.TryEnded, BodyTryEnd.Aborted, true, false, 0, 0, false), new(BodyMove.Burn, 1, 0, false) },
        { "older body recovered, newer queued: go for the newer, tries restart", new(BodyEvent.TryEnded, BodyTryEnd.Recovered, true, false, 1, 1, true), new(BodyMove.TryNow, 0, 0, false) },
        { "older body coin only, two queued: next at once, one left queued", new(BodyEvent.TryEnded, BodyTryEnd.CoinOnly, true, false, 0, 2, true), new(BodyMove.TryNow, 0, 1, false) },
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void The_rule_answers_each_event(string row, BodyAsk ask, BodyAnswer answer)
    {
        Assert.True(row.Length > 0);
        Assert.Equal(answer, BodyRecovery.Next(in ask));
    }

    [Fact]
    public void The_hud_sentences_read_plain_and_name_what_they_hold()
    {
        var sentences = new[]
        {
            AutopilotPlain.BodyFirstTry("Crater Caves"),
            AutopilotPlain.BodyBurn("Crater Caves", AutopilotPlain.BodyWhy(BodyTryEnd.Aborted, "health-under-40"), "Olthoi Den", 85),
            AutopilotPlain.BodySecondTry("Crater Caves", true),
            AutopilotPlain.BodySecondTry("Crater Caves", false),
            AutopilotPlain.BodyDiedAgain("Crater Caves"),
            AutopilotPlain.BodyLostStop,
            AutopilotPlain.StopReason("body-lost"),
            AutopilotPlain.BodyWhy(BodyTryEnd.NotFound, null),
            AutopilotPlain.BodyWhy(BodyTryEnd.CorpseLost, null),
            AutopilotPlain.BodyWhy(BodyTryEnd.Aborted, "trip-over-90s"),
            AutopilotPlain.BodyWhy(BodyTryEnd.Aborted, "open-refused"),
            AutopilotPlain.BodyWhy(BodyTryEnd.Aborted, "gate-shut"),
            AutopilotPlain.BodyWhy(BodyTryEnd.Aborted, "round-short"),
            AutopilotPlain.BodyWhy(BodyTryEnd.Aborted, "no-runner"),
            AutopilotPlain.BodyWhy(BodyTryEnd.Aborted, null, diedOnTheWay: true),
        };
        foreach (var text in sentences)
        {
            Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon '{AutopilotPlain.Jargon(text)}' in: {text}");
        }

        Assert.Equal("Could not get her body back from Crater Caves: her health ran low on the way. Hunting Olthoi Den until her death's weakness wears off (85% left), then she tries again.", sentences[1]);
        Assert.Equal(AutopilotPlain.BodyLostStop, sentences[6]);
    }
}
