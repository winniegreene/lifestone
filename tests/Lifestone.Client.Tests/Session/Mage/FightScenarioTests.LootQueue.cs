using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The corpse open waits behind the action in hand (<c>--fight-loot-open-queue</c>, docs/session.md section 147.3). Qwinnie's sprint of 2026-12-06 sent every busy-refused open 54 to 100 ms after the last pick-up's 0022 (379
/// before level 40, each one refusal, each opened by the resend 1.0 s later): ACE keeps her busy through <c>EnqueuePickupDone</c> (Player_Inventory.cs:765-787 @95ef426d). Here the scripted ACE refuses an open inside that window.
/// </summary>
public sealed partial class FightScenarioTests
{
    private const double FrameSeconds = 0.05; // short frames, so the next open follows the close as closely as live (the sprint's 54 to 100 ms)

    private const double AcePickUpBusy = 0.733; // EnqueuePickupDone's delay for the human table's Pickup reach (CastGesturePlanner.AceAnimationLength over 0x09000001, NonCombat)

    private static Rig SplashPair(FightOptions fight, double pickUpBusy = AcePickUpBusy)
    {
        var r = new Rig(fight: fight with { LootAggroMetres = 0 }) { Corpses = true, PickUpBusySeconds = pickUpBusy };
        r.ItemsOfCreature[SlaveA] = [(0x80004001, 49227, 0x80, 4000, 50, "Frost Skeleton Minion Essence (50)")];
        r.ItemsOfCreature[SlaveB] = [(0x80004002, 49227, 0x80, 4000, 50, "Frost Skeleton Minion Essence (50)")];
        r.Add(SlaveA, TuskerSlave, Den, 30);
        r.Splash[SlaveA] = r.Add(SlaveB, TuskerSlave, Den, 33, hitsToKill: 100); // both corpses wait: the second is opened right after the first's last pick-up, as in the sprint
        return r;
    }

    [Fact]
    public void The_next_corpse_open_waits_behind_the_last_pick_up_and_is_sent_once_when_ACE_would_take_it()
    {
        var r = SplashPair(LootRetryFight(kills: 2));
        var scenario = r.Scenario(new FakeWalk());

        Assert.Equal(ScenarioStatus.Succeeded, r.Run(scenario, dt: FrameSeconds));

        Assert.Equal([CorpseA, CorpseB], r.Opened); // before the queue: [A, B, B], the first B answered busy and sent again a second later
        Assert.Equal(0, LinesWith(r, "was answered busy (0x001D"));
        Assert.Equal(1, LinesWith(r, "waits behind the action in hand: the Inventory lane holds a move's chain"));
        Assert.Equal(1, LinesWith(r, "is sent: the action in hand ended"));
        Assert.Equal(0, scenario.LootCorpsesLeft);
        Assert.Contains(" loot_busy_waits=0 ", scenario.LootFields(), StringComparison.Ordinal);
    }

    [Fact]
    public void With_the_queue_off_the_open_goes_into_the_busy_answer_and_is_sent_again_a_second_later()
    {
        var r = SplashPair(LootRetryFight(kills: 2) with { LootOpenQueue = false });
        var scenario = r.Scenario(new FakeWalk());

        Assert.Equal(ScenarioStatus.Succeeded, r.Run(scenario, dt: FrameSeconds));

        Assert.Equal([CorpseA, CorpseB, CorpseB], r.Opened);
        Assert.Equal(1, LinesWith(r, "was answered busy (0x001D"));
        Assert.Equal(0, LinesWith(r, "waits behind the action in hand"));
        Assert.Contains(" loot_busy_waits=1 ", scenario.LootFields(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_busy_answer_met_all_the_same_is_sent_again_once_and_a_second_leaves_the_corpse_by_name()
    {
        var once = new Rig(fight: LootRetryFight(kills: 1)) { Corpses = true, BusyOpens = 1 };
        once.Add(SlaveA, TuskerSlave, Den, 30);
        var first = once.Scenario(new FakeWalk());
        Assert.Equal(ScenarioStatus.Succeeded, once.Run(first));
        Assert.Equal([CorpseA, CorpseA], once.Opened);
        Assert.Equal(1, LinesWith(once, "(at most 1 new open(s); recovery=open-after-busy)"));
        Assert.Equal(0, first.LootCorpsesLeft);

        var twice = new Rig(fight: LootRetryFight(kills: 1)) { Corpses = true, BusyOpens = 2 };
        twice.Add(SlaveA, TuskerSlave, Den, 30);
        var second = twice.Scenario(new FakeWalk());
        Assert.Equal(ScenarioStatus.Succeeded, twice.Run(second));
        Assert.Equal(1 + FightScenario.LootQueuedBusyRetries, twice.Opened.Count);
        Assert.Equal(1, LinesWith(twice, "left: busy (0x001D \"You're too busy!\") 2 times in a row, 1 new open(s)"));
        Assert.Equal(1, second.LootCorpsesLeft);
        Assert.Contains(" loot_left_busy=1", second.LootFields(), StringComparison.Ordinal);
    }

    [Fact]
    public void An_open_still_held_behind_an_action_at_its_bound_is_sent_anyway_by_name()
    {
        var r = new Rig(fight: LootRetryFight(kills: 1)) { Corpses = true };
        r.Add(SlaveA, TuskerSlave, Den, 30);
        const uint Lever = 0x80007777;
        r.R.Create(Lever, 1f, missile: false);
        var scenario = r.Scenario(new FakeWalk());
        var held = false;
        for (var i = 0; i < 2000 && r.Opened.Count == 0; i++)
        {
            r.Frame(scenario);
            if (!held && r.View.Actions.UseBusyReason is null && LinesWith(r, "waits for the loot step") > 0)
            {
                held = true;
                _ = r.R.Api.Use(Lever, ActionSource.Ui); // a use the scripted ACE never answers: the Use lane stays in flight past the open's bound
            }
        }

        Assert.True(held);
        Assert.Equal(1, LinesWith(r, "waits behind the action in hand: a use is in flight"));
        Assert.Equal(1, LinesWith(r, "recovery=open-after-queue-cap"));
        Assert.Contains(" loot_open_queue_capped=1", scenario.VerdictFields(), StringComparison.Ordinal);
    }
}
