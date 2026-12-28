using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Tests.Session.Journey;

namespace Lifestone.Client.Tests.Session.Housing;

public sealed class KnowledgeGemHandInTests
{
    private const uint Agent = 0x800002EC, First = 0x80005CB4, Second = 0x80005FC6;

    private static QuestRig AtHome()
    {
        var rig = new QuestRig();
        var agent = WritFacts.HoltburgAgent;
        rig.Npc(Agent, agent.Name, agent.Wcid, agent.Cell, agent.Point, creature: true);
        rig.PackItem(First, 43185, "Gem of Knowledge");
        rig.PackItem(Second, 43185, "Gem of Knowledge");
        rig.PackItem(0x80000001, 43185, "Gem of Knowledge");
        return rig;
    }

    [Fact]
    public void Only_a_single_confirmed_gain_can_be_redeemed_including_a_stack_merge()
    {
        var before = new Dictionary<uint, int> { [First] = 2 };
        Assert.Null(KnowledgeGemHandIn.Pickup(before, before));
        Assert.Equal(new KnowledgeGemHandIn.Gift(First, 3),
            KnowledgeGemHandIn.Pickup(before, new Dictionary<uint, int> { [First] = 3 }));
        Assert.Equal(new KnowledgeGemHandIn.Gift(Second, 1),
            KnowledgeGemHandIn.Pickup(before, new Dictionary<uint, int> { [First] = 2, [Second] = 1 }));
        Assert.Null(KnowledgeGemHandIn.Pickup(before, new Dictionary<uint, int> { [Second] = 1 }));
        Assert.Null(KnowledgeGemHandIn.Pickup(before, new Dictionary<uint, int> { [First] = 3, [Second] = 1 }));
    }

    [Fact]
    public void No_drop_requires_no_walk_or_give()
    {
        var rig = AtHome();
        var (run, _) = rig.Run(new KnowledgeGemHandIn(rig.Context(), []));
        Assert.True(run.Ok);
        Assert.Empty(rig.Travel.Requests);
        Assert.DoesNotContain(rig.Events, e => e.StartsWith("give:", StringComparison.Ordinal));
    }

    [Fact]
    public void Two_openings_share_one_indoor_walk_and_wait_for_both_bonus_awards()
    {
        var rig = AtHome();
        var trade = new KnowledgeGemHandIn(rig.Context(), [new(First, 1), new(Second, 1)]);
        rig.OnGive[Agent] = id =>
        {
            Assert.Equal(id == Second ? 0 : 52_000_000, rig.Experience);
            rig.Taken(id, Agent, WritFacts.HoltburgAgent.Name, "Gem of Knowledge");
            rig.Tell(Agent, WritFacts.HoltburgAgent.Name, KnowledgeGemHandIn.Reply);
            rig.After(1.5, () => rig.Award(52_000_000));
        };
        var (run, status) = rig.Run(trade);
        Assert.True(status == ScenarioStatus.Succeeded && run.Ok, run.Failure);
        var walk = Assert.Single(rig.Travel.Requests);
        Assert.True(walk.WalkIndoors);
        Assert.Equal(Agent, walk.ObjectGuid);
        Assert.Equal(["give:80005FC6@800002EC", "give:80005CB4@800002EC"],
            rig.Events.Where(e => e.StartsWith("give:", StringComparison.Ordinal)));
        Assert.Equal(2, trade.Redeemed);
        Assert.Equal(104_000_000, trade.Experience);
    }

    [Fact]
    public void Only_a_busy_refusal_with_the_same_gem_allows_one_retry()
    {
        var rig = AtHome();
        var trade = new KnowledgeGemHandIn(rig.Context(), [new(First, 1)]);
        var tries = 0;
        rig.OnGive[Agent] = id =>
        {
            if (++tries == 1) rig.Refused(id, QuestReads.BusyCode, WritFacts.HoltburgAgent.Name);
            else
            {
                rig.Taken(id, Agent, WritFacts.HoltburgAgent.Name, "Gem of Knowledge");
                rig.Tell(Agent, WritFacts.HoltburgAgent.Name, KnowledgeGemHandIn.Reply);
                rig.Award(50_000_000);
            }
        };
        var (run, _) = rig.Run(trade);
        Assert.True(run.Ok, run.Failure);
        Assert.Equal(2, tries);
        Assert.Equal(50_000_000, trade.Experience);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void A_missing_confirmation_preserves_the_next_gem(bool reply, bool xp)
    {
        var rig = AtHome();
        var trade = new KnowledgeGemHandIn(rig.Context(), [new(First, 1), new(Second, 1)]);
        rig.OnGive[Agent] = id =>
        {
            rig.Taken(id, Agent, WritFacts.HoltburgAgent.Name, "Gem of Knowledge");
            rig.Tell(reply ? Agent : 123, WritFacts.HoltburgAgent.Name, KnowledgeGemHandIn.Reply);
            if (xp) rig.Award(52_000_000);
        };
        var (run, _) = rig.Run(trade);
        Assert.False(run.Ok);
        Assert.Contains("knowledge:unconfirmed", run.Failure, StringComparison.Ordinal);
        Assert.Single(rig.Events, e => e.StartsWith("give:", StringComparison.Ordinal));
        Assert.Equal(0, trade.Redeemed);
    }
}
