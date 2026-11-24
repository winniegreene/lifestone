using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Scenarios;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 sprint (session.md section 145, report-only): the corpses the fight gives up. Run 9 gave up 73 corpses past their 270 s retry window (04:18 to 04:51 UTC, 2026-11-20) and run 11 left 137 kills unlooted under the keeper's hold,
/// while every <c>[ladder]</c> line read <c>corpses_lost=0</c> (that field counts the death's corpse trips). The fight now counts them (<c>loot_given_up=</c>, the queued part <c>loot_left_queued=</c>) and the ladder line sums them
/// (<c>corpses_given_up=</c>, next to <c>corpses_lost=</c>, which keeps its meaning).
/// </summary>
public sealed partial class FightScenarioTests
{
    [Fact]
    public void A_corpse_put_off_is_counted_given_up_while_it_waits_in_the_queue_and_once_its_window_passes_and_a_looted_one_is_not()
    {
        var r = new Rig(fight: LootRetryFight()) { Corpses = true };
        r.Add(SlaveA, TuskerSlave, Den, 30);
        r.Add(SlaveB, TuskerSlave, Den, 34, hitsToKill: 100_000); // never dies: the corpse beside it is put off and never retried
        var scenario = r.Scenario(new FakeWalk());
        var start = r.Now;

        while (r.Now < start + 250)
        {
            r.Frame(scenario);
        }

        Assert.EndsWith(" loot_given_up=1 loot_left_queued=1 loot_left_unlooked=0", scenario.LootFields(), StringComparison.Ordinal); // still queued: given up if the fight ended now (the queue does not outlive it)

        while (r.Now < start + 300)
        {
            r.Frame(scenario);
        }

        Assert.Equal(1, LinesWith(r, "left to decay: its retry window of 270 s from the kill has passed"));
        Assert.EndsWith(" loot_given_up=1 loot_left_queued=0 loot_left_unlooked=0", scenario.LootFields(), StringComparison.Ordinal); // counted once: left, no longer queued
    }

    [Fact]
    public void A_fight_whose_corpses_are_all_looted_gives_none_up_and_the_field_is_left_out()
    {
        var r = new Rig(fight: LootRetryFight()) { Corpses = true };
        r.Add(SlaveA, TuskerSlave, Den, 30);
        r.Add(SlaveB, TuskerSlave, Den, 34);
        var scenario = r.Scenario(new FakeWalk());

        for (var i = 0; i < 400 && (r.Opened.Count < 2 || scenario.LootBusy); i++)
        {
            r.Frame(scenario);
        }

        Assert.Equal(2, r.Opened.Count);
        Assert.DoesNotContain("loot_given_up=", scenario.LootFields(), StringComparison.Ordinal);
    }

    [Fact]
    public void Kills_held_unlooked_until_the_fights_end_are_counted_given_up_where_before_they_were_only_logged()
    {
        // run 11, 14:55:12 to 15:28:54 UTC: the keeper's fight-back held the loot (m6-loot-hold) and 137 kills were never opened; at the fight's end they were "left" in one log line and counted nowhere
        var r = new Rig(fight: new FightOptions { Kills = 2, Loot = true, LootThresholds = RigLoot }) { Corpses = true };
        r.Add(SlaveA, TuskerSlave, Den, 30);
        r.Add(SlaveB, TuskerSlave, Den, 34);
        var scenario = r.Scenario(new FakeWalk());
        scenario.HoldLoot("a keeper's fight-back (the test)");

        Assert.Equal(ScenarioStatus.Succeeded, r.Run(scenario));

        Assert.Empty(r.Opened);
        Assert.EndsWith(" loot_given_up=2 loot_left_queued=0 loot_left_unlooked=2", scenario.LootFields(), StringComparison.Ordinal);
        Assert.Contains(r.Log.Lines, l => l.Contains("kill(s) not yet looked at are left", StringComparison.Ordinal) && l.Contains("(counted given up: 2 this fight)", StringComparison.Ordinal));
    }

    [Fact]
    public void The_ladder_line_carries_the_corpses_given_up_next_to_the_corpse_trips_lost_and_the_tallies_sum_them()
    {
        var cycle = new AutopilotTally { CorpsesGivenUp = 73, CorpsesLost = 0 };
        var run = new AutopilotTally();
        run.Add(cycle);
        run.Add(new AutopilotTally { CorpsesGivenUp = 9 });
        Assert.Equal(82, run.CorpsesGivenUp);

        var text = new LadderLine("cycle", 4, 61, "tusker-barracks", "tusker-barracks", cycle, 0, null, null).Text();
        Assert.Contains(" corpses_given_up=73 corpses_lost=0 ", text, StringComparison.Ordinal);
        Assert.Equal(["corpses_given_up", "corpses_lost"], LadderLine.FieldNames.SkipWhile(f => f != "corpses_given_up").Take(2));
        Assert.DoesNotContain("corpses_given_up", cycle.Fields(), StringComparison.Ordinal); // not on the cycle line, as corpses_lost is not
    }
}
