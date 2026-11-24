using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.World;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>
/// M6 item 17 R6: the real bot's post (<see cref="BotBrainScenario.PostFor"/>). The stand-in yields its post while the real bot is online (the mod's keeper), so the real bot stands on it; while a stand-in stands there all the same
/// (a mod from before R6), the real bot stands 2.5 m east of it, in the same outdoor cell, within the reach her stop reads as the post (3 m).
/// </summary>
public sealed class BotBrainPostTests
{
    [Fact]
    public void The_real_bot_takes_the_stand_ins_post_and_stands_beside_it_only_while_it_is_there()
    {
        var own = BotBrainScenario.PostFor(standInInView: false);
        Assert.Equal((BuffBotWire.Cell, BuffBotWire.X, BuffBotWire.Y), (own.CellId, own.Origin.X, own.Origin.Y));

        var beside = BotBrainScenario.PostFor(standInInView: true);
        Assert.Equal(BuffBotWire.Cell, beside.CellId);
        Assert.Equal(2.5, own.ToGlobal().DistanceTo(beside.ToGlobal()), 3);
        Assert.InRange(own.ToGlobal().DistanceTo(beside.ToGlobal()), 0, Lifestone.Client.Session.Scenarios.Journey.BuffBotRule.PostMetres); // her stop reads either as the bot at its post
    }
}
