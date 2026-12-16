using Lifestone.Client.Session.Scenarios;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 sprint (m6-loot-close-after-pickup; run 4, 2026-11-19 04:02:21-22 UTC): a trip's stop stood the loot down 1 s into a pick-up and closed the corpse at once; ACE, still running the pick-up's motion, then no longer found the item
/// ("Source item not found!", one of ACE's own messages no retail player saw) and a 4,000-value essence stayed in the corpse. The close now waits for the pick-up in flight to land, as long as the server takes. Over the same scripted
/// ACE as the other loot tests, with the pick-up's motion timed.
/// </summary>
public sealed partial class FightScenarioTests
{
    [Fact]
    public void A_stop_asked_while_a_pick_up_is_in_flight_closes_the_corpse_only_after_it_lands_M6_sprint()
    {
        var r = new Rig(fight: LootRetryFight(kills: 1)) { Corpses = true, PickSeconds = 1.35 };
        r.CorpseItems.Add((0x80004001, 49227, 0x80, 4000, 50, "Frost Skeleton Minion Essence (50)")); // run 4's lost essence (wcid 49227, value 4000, burden 50: its loot line)
        r.Add(SlaveA, TuskerSlave, Den, 30);
        var scenario = r.Scenario(new FakeWalk());
        var status = ScenarioStatus.Running;
        for (var i = 0; i < 4000 && status == ScenarioStatus.Running && r.Picked.Count == 0; i++)
        {
            status = r.Frame(scenario);
        }

        Assert.True(status == ScenarioStatus.Running && r.Picked.Count == 1, $"status {status}, picked {r.Picked.Count}, opened {r.Opened.Count}: " + string.Join(" | ", r.Log.Lines.TakeLast(25)));
        Assert.Empty(r.Closed);

        scenario.RequestStop(FightStopReason.LogisticsTrip);
        Assert.Equal(ScenarioStatus.Succeeded, r.Run(scenario, 60));

        Assert.Empty(r.PicksLost); // the pick-up landed: the corpse was still open
        Assert.Equal([CorpseA], r.Closed);
        Assert.Equal(1, LinesWith(r, "waits for the pick-up in flight to land (m6-loot-close-after-pickup)"));
        Assert.Equal(1, LinesWith(r, "the corpse is closed (m6-loot-close-after-pickup)"));
    }

    /// <summary>
    /// M6 sprint (m6-loot-close-after-pickup; run 12, 2026-11-21 UTC): pick-up #5358 of the Lightning K'nath Essence went at 20:06:15.333, an Armored Tusker's swing put the corpse off at 15.982, its close #5359 was confirmed at 16.013,
    /// and ACE answered the pick-up "Source item not found!" at 16.814, on screen. Here the Virindi hits her in the frame the first pick-up is sent: the corpse is put off, the fight goes first, and the close waits until the pick-up lands.
    /// </summary>
    [Fact]
    public void An_attack_while_a_pick_up_is_in_flight_puts_the_corpse_off_and_closes_it_only_after_the_pick_up_lands_M6_sprint()
    {
        var r = new Rig(fight: LootRetryFight(kills: 3, defendForget: 5)) { Corpses = true, PickSeconds = 1.35 };
        StockCorpse(r);
        var a = r.Add(SlaveA, TuskerSlave, Den, 30);
        r.Add(VirindiGuid, Virindi, Den, 40, "Virindi", hitsToKill: 100_000, flags: Attackable); // 20 m off, 10 m from the corpse: not beside it, in range with a line
        var scenario = r.Scenario(new FakeWalk());
        var hit = false;
        uint first = 0;
        var closedWhileInFlight = false;
        var castBeforeClose = false;

        for (var i = 0; i < 400 && !hit; i++)
        {
            FrameWith(r, scenario, () =>
            {
                if (a.Dead && !hit && r.Picked.Count == 1)
                {
                    hit = true;
                    first = r.Picked[0];
                    MeleeHit(r); // the Virindi hits the mage in the frame the first pick-up went out: it is in flight for 1.35 s
                }
            });
        }

        for (var i = 0; i < 40; i++)
        {
            r.Frame(scenario);
            closedWhileInFlight |= r.Closed.Count > 0 && !r.View.State.Self.Inventory.Find(first).Held;
            castBeforeClose |= r.Closed.Count == 0 && r.CastTargets.Contains(VirindiGuid);
        }

        Assert.True(hit);
        Assert.Empty(r.PicksLost); // the pick-up landed: the corpse was still open when ACE ran it
        Assert.True(r.View.State.Self.Inventory.Find(first).Held, "the item in flight is in her pack");
        Assert.False(closedWhileInFlight, "no close went while the pick-up was in flight");
        Assert.Equal([CorpseA], r.Closed); // one close, after the landing
        Assert.Equal(1, LinesWith(r, "is put off: Virindi 0x80002001 attacked the mage 0 s ago while the corpse was being looted"));
        Assert.Equal(1, LinesWith(r, "loot: the close of 0x80001101 waits for the pick-up in flight to land (m6-loot-close-after-pickup); the corpse is put off and the fight goes first meanwhile (check before: the pick-up of "));
        Assert.Equal(1, LinesWith(r, "loot: the pick-up in flight from 0x80001101 settled "));
        Assert.Equal(1, LinesWith(r, "the corpse is closed (m6-loot-close-after-pickup)"));
        Assert.Equal(1, LinesWith(r, "loot: the corpse 0x80001101 is closed (the view confirms it)")); // the check after
        Assert.Equal(0, LinesWith(r, "loot: the open corpse 0x80001101 is closed first"));
        Assert.True(castBeforeClose, "the fight answered the attacker while the pick-up was in flight (D88)");
    }

    /// <summary>
    /// M6 sprint (m6-loot-close-after-pickup): run 12's #5358 was asked 3 ms after #5357's answer, so it waited in the Inventory lane behind #5357's chain when the corpse was put off 0.65 s later, and it went out after the close. Here the
    /// Virindi hits her while the second pick-up waits its turn: it is withdrawn, nothing is sent, and the close goes at once.
    /// </summary>
    [Fact]
    public void A_put_off_withdraws_a_pick_up_still_waiting_in_the_lane_and_closes_at_once_M6_sprint()
    {
        var r = new Rig(fight: LootRetryFight(kills: 3, defendForget: 5)) { Corpses = true, PickSeconds = 1.35 };
        StockCorpse(r);
        var a = r.Add(SlaveA, TuskerSlave, Den, 30);
        r.Add(VirindiGuid, Virindi, Den, 40, "Virindi", hitsToKill: 100_000, flags: Attackable);
        var scenario = r.Scenario(new FakeWalk());
        var hit = false;

        for (var i = 0; i < 400 && !hit; i++)
        {
            FrameWith(r, scenario, () =>
            {
                if (a.Dead && !hit && r.Picked.Count == 1 && LinesWith(r, "loot: taking ") == 2)
                {
                    hit = true;
                    MeleeHit(r); // the first pick-up landed; the second is asked and waits behind its chain
                }
            });
        }

        for (var i = 0; i < 4; i++)
        {
            r.Frame(scenario);
        }

        Assert.True(hit);
        Assert.Single(r.Picked); // the second never left the lane
        Assert.Equal(1, LinesWith(r, "was still waiting its turn in the Inventory lane at the abandon: withdrawn, nothing was sent (the corpse is put off and closed; m6-loot-close-after-pickup)"));
        Assert.Equal(1, LinesWith(r, "loot: the open corpse 0x80001101 is closed first (its view was open; the close is sent, the view is read again)"));
        Assert.Equal(0, LinesWith(r, "waits for the pick-up in flight to land"));
        Assert.Equal([CorpseA], r.Closed);
        for (var i = 0; i < 40; i++)
        {
            r.Frame(scenario);
        }

        Assert.Empty(r.PicksLost); // nothing went into the closed corpse, then or later
    }
}
