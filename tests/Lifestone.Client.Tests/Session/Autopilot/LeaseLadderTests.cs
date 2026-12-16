using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The hunt lease over the ladder (docs/instructions.md section 3, the hunt row): a hunt order taken in a lull on her own rung's ground arms the process's lease, the cycle's check moves her to its ground by a normal rung change, its
/// kills count there, its end is made in a lull, and the next check takes her own rung back by a normal rung change. A death while it steers ends it by name, and the ladder resumes her rung after the recovery. Every ground, level and
/// count here is a test argument over the scripted world; no runner is in hand.
/// </summary>
public sealed class LeaseLadderTests(ITestOutputHelper output)
{
    internal const string Quarters = "tusker-quarters";
    internal const string Abode = "tusker-abode";
    internal const int Level = 39;

    /// <summary>
    /// The climber at <paramref name="level"/> over the scripted world, with the Quarters' and the Abode's stock in the pack (no supply trip is due) and <paramref name="stock"/>'s too, as the trial's tests stand her;
    /// <paramref name="onKill"/> at each scripted kill.
    /// </summary>
    internal static AutopilotMoveOnLoopTests.Climb Climb(ITestOutputHelper output, Func<AutopilotOptions, AutopilotOptions>? withOptions = null, Action<AutopilotRig.ApWorld, int>? onKill = null, int level = Level, params string[] stock)
    {
        var c = new AutopilotMoveOnLoopTests.Climb(output, tripFirst: false, level: level, withOptions: withOptions, onKill: onKill);
        foreach (var key in new[] { Quarters, Abode }.Concat(stock))
        {
            foreach (var line in GroundCatalog.Get(key).Supplies.Stock)
            {
                c.World.Trip.Own(line.Name, line.Wcid, VendorRig.MiscType, 1, (ushort)line.Keep);
            }
        }

        return c;
    }

    /// <summary>A hunt order as its owner asks it.</summary>
    internal static ScenarioOrder Hunt(string id, string ground, HuntUntilKind kind, int n, uint? wcid = null) => new(id, ScenarioOrderKind.Hunt) { Hunt = new HuntAsk(ground, new HuntUntil(kind, n, wcid), null) };

    internal static int Count(AutopilotMoveOnLoopTests.Climb c, string prefix) => c.Lines.Count(l => l.StartsWith(prefix, StringComparison.Ordinal));

    [Fact]
    public void A_hunt_taken_on_her_rung_moves_her_to_its_ground_counts_its_kills_there_and_her_own_rung_comes_back()
    {
        var c = Climb(output);
        c.Press();
        c.Run(x => x.FightsOn(Abode));
        Assert.True(c.FightsOn(Abode), "she fights on the Abode, her own rung");
        var order = Hunt("h1", Quarters, HuntUntilKind.Kills, 3);
        Assert.Null(c.Logic.Scenario!.AskOrder(order));

        c.Run(x => x.FightsOn(Quarters), frames: 4000);
        Assert.True(c.FightsOn(Quarters), "she fights on the hunt's ground");
        Assert.Equal((ScenarioOrderState.Done, "lease-armed:" + Quarters, "lull"), (order.State, order.Outcome, order.TakenAt));
        var lease = c.Options.Leases.Current!;
        Assert.Equal(LeasePhase.On, lease.Phase);
        Assert.Equal("order-hunt:h1", c.Logic.Scenario!.RungReason);

        c.Run(x => x.FightsOn(Abode), frames: 6000);
        c.Print();

        Assert.True(c.FightsOn(Abode), "she fights on the Abode after the hunt");
        Assert.Equal([Abode, Quarters, Abode], c.Grounds);
        Assert.Empty(c.Stopped);
        Assert.Equal(2, Count(c, "autopilot stop=rung-moved:abode"));
        Assert.Equal((LeasePhase.Ended, "done:hunt:" + Quarters + ":kills"), (lease.Phase, lease.Outcome));
        Assert.StartsWith("kills ", lease.OutcomeDetail, StringComparison.Ordinal);
        Assert.InRange(lease.Kills, 3, 4); // ended in the first lull past the third kill there: none of the Abode's kills counts
        Assert.Null(c.Options.Leases.Steering);

        // the warnings: her level is under the band of the Quarters' rung, a risk the order runs past
        var band = Assert.Single(order.Warnings);
        Assert.StartsWith("level:out-of-band:barracks ", band, StringComparison.Ordinal);
        Assert.Contains(band, lease.Warnings);
        Assert.Single(c.Lines, l => l.StartsWith("autopilot order: h1 hunt tusker-quarters: check before: warning level:out-of-band:barracks ", StringComparison.Ordinal) && l.EndsWith(": the order runs past it (owner ruling 5)", StringComparison.Ordinal));

        // the rung changes, both ways, by their own lines
        Assert.Single(c.Lines, l => l.StartsWith("ladder: move-on: level 39: the ordered hunt h1's rung change to tusker-quarters: ", StringComparison.Ordinal));
        Assert.Single(c.Lines, l => l.StartsWith("ladder: move-on: level 39: the ordered hunt on tusker-quarters is over: back to her own rung: ", StringComparison.Ordinal));
        Assert.Single(c.Lines, l => l.StartsWith("autopilot order: h1 hunt tusker-quarters: lease end: done:hunt:tusker-quarters:kills: ", StringComparison.Ordinal));
        Assert.Contains(c.Lines, l => l.StartsWith("autopilot cycle n=", StringComparison.Ordinal) && l.Contains(" state=lease ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_death_while_the_lease_steers_ends_it_and_the_ladder_resumes_her_own_rung_after_the_recovery()
    {
        var c = Climb(output, o => o with { TestDeath = true }); // the scripted death after the first kill (--autopilot-test-death)
        var lease = new HuntLease("h2", Quarters, new HuntUntil(HuntUntilKind.Kills, 50), DateTimeOffset.UnixEpoch);
        c.Options.Leases.Arm(lease); // armed before the press: the dial's start builds the first run on its ground

        c.Press();
        c.Run(x => x.FightsOn(Abode), frames: 8000);
        c.Print();

        Assert.True(c.FightsOn(Abode), "she fights on the Abode after the death's recovery");
        Assert.Equal([Quarters, Abode], c.Grounds);
        Assert.Equal((LeasePhase.Ended, "failed:hunt:" + Quarters + ":death"), (lease.Phase, lease.Outcome));
        Assert.Equal("a death while the hunt steered (deaths=1)", lease.OutcomeDetail);
        var died = Assert.Single(c.Lines, l => l.StartsWith("autopilot cycle n=", StringComparison.Ordinal) && l.Contains(" state=death ", StringComparison.Ordinal));
        var order = c.Lines.ToList();
        Assert.True(order.IndexOf(died) < order.FindIndex(l => l.StartsWith("autopilot stop=rung-moved:abode", StringComparison.Ordinal)), "the rung change follows the recovery");
        Assert.Single(c.Lines, l => l.StartsWith("ladder: move-on: level 39: the ordered hunt on tusker-quarters is over: back to her own rung: ", StringComparison.Ordinal));
    }

    /// <summary>The take of an order that asked for tries arms a lease that holds them, and its report says so (the order's tries are the lease's, read at the one take every route reaches).</summary>
    [Fact]
    public void A_hunt_order_that_asks_tries_is_taken_into_a_lease_that_holds_them_and_says_them()
    {
        var c = Climb(output);
        c.Press();
        c.Run(x => x.FightsOn(Abode));
        var order = new ScenarioOrder("h4", ScenarioOrderKind.Hunt) { Hunt = new HuntAsk(Quarters, new HuntUntil(HuntUntilKind.Kills, 3), null, 3) };
        Assert.Null(c.Logic.Scenario!.AskOrder(order));

        c.Run(x => x.FightsOn(Quarters), frames: 4000);

        var lease = c.Options.Leases.Current!;
        Assert.Equal(("lease-armed:" + Quarters, 3, 0), (order.Outcome, lease.Tries, lease.FailedTries));
        Assert.Contains(" until kills 3 tries 3 (", order.Detail, StringComparison.Ordinal);
        Assert.Single(c.Lines, l => l.StartsWith("autopilot order: h4 hunt tusker-quarters: lease on: she fights on its ground until kills 3 tries 3 (", StringComparison.Ordinal));
    }

    /// <summary>
    /// A death is one try of the order (docs/autopilot-rules.md, "A ground that fails her is set aside once for a buff cycle"): with a try left the lease goes on through the death's recovery and the cycle's check takes its ground
    /// again, so she fights on the same ground and no rung change is made. The death's set-aside is proved over the scripted ACE in <see cref="GroundFailureTests"/>.
    /// </summary>
    [Fact]
    public void A_death_before_the_last_try_leaves_the_lease_on_and_the_order_sends_her_back_to_its_ground_while_the_ladder_holds_it()
    {
        var c = Climb(output, o => o with { TestDeath = true }); // the scripted death after the first kill (--autopilot-test-death)
        var lease = new HuntLease("h2", Quarters, new HuntUntil(HuntUntilKind.Kills, 50), DateTimeOffset.UnixEpoch, null, tries: 2);
        c.Options.Leases.Arm(lease);

        c.Press();
        c.Run(x => Count(x, "autopilot fight: station den-fight starts") >= 2, frames: 12000); // the fight of the first cycle, then the fight of the cycle after the death's recovery
        c.Print();

        Assert.Equal((AutopilotState.Fight, Quarters), (c.Logic.Scenario!.State, c.Ground.Key)); // she fights on the order's ground again after the death's recovery
        Assert.Equal([Quarters], c.Grounds); // no rung change: the order took her back, as the ladder's rung would not
        Assert.Empty(c.Stopped);
        Assert.Equal((LeasePhase.On, null, null, 1, 1), (lease.Phase, lease.Outcome, lease.EndAsked, lease.FailedTries, lease.TriesLeft));
        Assert.Single(c.Lines, l => l == "autopilot order: h2 hunt " + Quarters + ": try 1 of 2 failed (death)");
        Assert.DoesNotContain(c.Lines, l => l.StartsWith("ladder: move-on: level 39: the ordered hunt on tusker-quarters is over", StringComparison.Ordinal));
    }

    [Fact]
    public void An_end_asked_while_a_hostile_is_in_reach_waits_for_the_lull()
    {
        var c = Climb(output);
        var lease = new HuntLease("h3", Abode, new HuntUntil(HuntUntilKind.Kills, 500), DateTimeOffset.UnixEpoch);
        c.Options.Leases.Arm(lease);
        c.Press();
        c.Run(x => lease.Kills >= 2, frames: 4000);
        Assert.Equal(LeasePhase.On, lease.Phase);

        var hit = 0;
        Hit(c);
        c.Run(x => hit >= 2, frames: 10, each: x => { hit++; Hit(x); }); // an attacker in reach first
        lease.AskEnd("cancelled:at-lull", "the test's cancel");
        c.Run(x => hit >= 40, frames: 200, each: x => { hit++; Hit(x); });
        Assert.Equal(LeasePhase.On, lease.Phase); // an attacker in reach: no lull yet
        Assert.Single(c.Lines, l => l.StartsWith("autopilot order: h3 hunt tusker-abode: cancelled:at-lull is asked: the fight ends in the next lull (", StringComparison.Ordinal));

        c.Run(x => lease.Phase == LeasePhase.Ended, frames: 2000);
        c.Print();

        Assert.Equal(("cancelled:at-lull", "the test's cancel"), (lease.Outcome, lease.OutcomeDetail));
        Assert.Equal([Abode], c.Grounds); // her own rung's ground: no rung change
        Assert.Empty(c.Stopped);
    }

    /// <summary>
    /// A busy ground: an attacker hits her on every frame from the lease's first kills on, so no lull ever comes. The end, once met, waits for the lull as a stop does and no longer (<see cref="AutopilotScenario.StopLullSeconds"/>):
    /// the lease ends done with the attacker still in reach, by the stop's own lines.
    /// </summary>
    [Fact]
    public void An_end_met_on_a_ground_that_never_lulls_ends_the_lease_at_the_stops_bound()
    {
        var c = Climb(output);
        var lease = new HuntLease("h5", Abode, new HuntUntil(HuntUntilKind.Kills, 4), DateTimeOffset.UnixEpoch);
        c.Options.Leases.Arm(lease);
        c.Press();
        c.Run(x => lease.Kills >= 1, frames: 4000);
        Assert.Equal(LeasePhase.On, lease.Phase);

        var frames = (int)(AutopilotScenario.StopLullSeconds / c.FrameSeconds);
        double metAt = double.NaN, endedAt = double.NaN;
        const string Asked = "autopilot order: h5 hunt tusker-abode: done:hunt:tusker-abode:kills is asked: the fight ends in the next lull (";
        Hit(c);
        c.Run(x => !double.IsNaN(endedAt), frames: 4000 + (2 * frames), each: x =>
        {
            Hit(x); // never a frame without an attacker in reach
            metAt = double.IsNaN(metAt) && x.Lines.Any(l => l.StartsWith(Asked, StringComparison.Ordinal)) ? x.World.Now : metAt;
            endedAt = lease.Phase == LeasePhase.Ended ? x.World.Now : endedAt;
        });
        c.Print();

        Assert.Equal((LeasePhase.Ended, "done:hunt:tusker-abode:kills"), (lease.Phase, lease.Outcome));
        Assert.Single(c.Lines, l => l.StartsWith(Asked, StringComparison.Ordinal) && l.EndsWith("), or 120 s from now with no lull", StringComparison.Ordinal));
        Assert.Single(c.Lines, l => l.StartsWith("autopilot fight: the stop (lease-over: h5 done:hunt:tusker-abode:kills) waits for the lull, at most 120 s: Tusker Guard attacked ", StringComparison.Ordinal));
        Assert.Single(c.Lines, l => l.StartsWith("autopilot fight: the stop (lease-over: h5 done:hunt:tusker-abode:kills) waited 120 s and a hostile is still in reach (Tusker Guard attacked ", StringComparison.Ordinal));
        Assert.InRange(endedAt - metAt, AutopilotScenario.StopLullSeconds, AutopilotScenario.StopLullSeconds + (4 * c.FrameSeconds)); // the bound, not a lull: she was hit on every frame of it
        Assert.Contains(c.Lines, l => l.StartsWith("autopilot fight: stop asked (lease-over) at kills=", StringComparison.Ordinal));
        Assert.Empty(c.Stopped);
    }

    [Fact]
    public void A_ground_whose_portal_stops_admitting_her_ends_the_lease_by_that_fact()
    {
        var c = Climb(output);
        var lease = new HuntLease("h4", "tusker-holding", new HuntUntil(HuntUntilKind.Kills, 5), DateTimeOffset.UnixEpoch);
        c.Options.Leases.Arm(lease); // by hand, past the take: the Holding's portal does not admit her at 39
        c.Press();
        c.Run(x => x.FightsOn(Abode));
        c.Print();

        Assert.Equal([Abode], c.Grounds);
        Assert.Equal((LeasePhase.Ended, "failed:hunt:tusker-holding:portal"), (lease.Phase, lease.Outcome));
        Assert.Contains("the entry portal 22680 of tusker-holding admits levels 60 and up; level 39 is not admitted", lease.OutcomeDetail, StringComparison.Ordinal);
    }

    /// <summary>
    /// A climber one level under the top a ground's entry admits, with a lease on that ground armed by hand (the take's own tests cover the take): the dial's start builds the first run there, and at the <paramref name="atKill"/>-th
    /// scripted kill she levels past the entry's top, with an attacker in reach when <paramref name="attacked"/>.
    /// </summary>
    private (AutopilotMoveOnLoopTests.Climb Climb, HuntLease Lease, int Top) PastThePortal(string id, HuntUntil until, int atKill, bool attacked)
    {
        var top = GroundCatalog.Get(Temple).Entry!.MaxLevel!.Value;
        var c = Climb(output, null, (w, kills) =>
        {
            if (kills == atKill)
            {
                if (attacked)
                {
                    w.Trip.Vendor.R.Server((p, seq) => AceM3Writers.DefenderNotification(p, seq, "Tusker Guard", 4, 0.1, 1, 4, false, 0));
                }

                w.Level(top + 1);
            }
        }, top, Temple);
        var lease = new HuntLease(id, Temple, until, DateTimeOffset.UnixEpoch);
        c.Options.Leases.Arm(lease);
        return (c, lease, top);
    }

    /// <summary>The temple of levels 20 to 40: a ground whose entry portal has a top level (tusker-temple-20-40.json, entry max_level).</summary>
    private const string Temple = "tusker-temple-20-40";

    /// <summary>An until-level lease whose level is one past its portal's top is done when she reaches it, though the portal stops admitting her at that level and an attacker is in reach.</summary>
    [Fact]
    public void An_until_level_met_one_past_the_portals_top_is_done_not_failed_by_the_portal()
    {
        var top = GroundCatalog.Get(Temple).Entry!.MaxLevel!.Value;
        var (c, lease, _) = PastThePortal("p1", new HuntUntil(HuntUntilKind.Level, top + 1), atKill: 2, attacked: true);
        c.Press();
        var read = $"ladder: rung: asked by the fight's read: level={top + 1} ";
        c.Run(x => lease.Phase == LeasePhase.Ended, frames: 6000, each: x =>
        {
            if (x.World.Trip.View.State.Self.Qualities.TryGetInt(Lifestone.Client.Session.Contracts.PlayerQualities.LevelProperty, out var level) && level > top && !x.Lines.Any(l => l.StartsWith(read, StringComparison.Ordinal)))
            {
                Hit(x); // the attacker stays in reach until the fight's read at the new level has run
            }
        });
        c.Run(x => x.Grounds.Count > 1 && x.Logic.Scenario?.CurrentRun is IStoppableFight, frames: 6000);
        c.Print();

        Assert.Contains(c.Lines, l => l.StartsWith(read, StringComparison.Ordinal) && l.Contains($"ordered=p1@{Temple}:refused:portal", StringComparison.Ordinal)); // the portal refused her at that read
        Assert.Contains(c.Lines, l => l.StartsWith($"autopilot order: p1 hunt {Temple}: done:hunt:{Temple}:level is asked: the fight ends in the next lull (", StringComparison.Ordinal)); // an attacker was in reach when the end was met
        Assert.Equal((LeasePhase.Ended, $"done:hunt:{Temple}:level"), (lease.Phase, lease.Outcome));
        Assert.Equal($"level {top + 1} of {top + 1} (PropertyInt 25)", lease.OutcomeDetail);
        Assert.Equal(Temple, c.Grounds[0]);
        Assert.Single(c.Lines, l => l.StartsWith($"ladder: move-on: level {top + 1}: the ordered hunt on {Temple} is over: back to her own rung: ", StringComparison.Ordinal));
        Assert.Empty(c.Stopped);
    }

    /// <summary>
    /// A kills lease whose portal stops admitting her mid-fight ends by that fact at the fight's next lull, and that lull ends the fight on its ground: the cycle's check takes her own rung by the lease's rung change back, with no
    /// supply trip, retreat or death between.
    /// </summary>
    [Fact]
    public void A_portal_that_stops_admitting_her_mid_fight_ends_the_lease_at_the_next_lull_and_she_leaves_its_ground()
    {
        var (c, lease, top) = PastThePortal("p2", new HuntUntil(HuntUntilKind.Kills, 500), atKill: 2, attacked: false);
        c.Press();
        c.Run(x => lease.Phase == LeasePhase.Ended, frames: 6000);
        c.Run(x => x.Grounds.Count > 1 && x.Logic.Scenario?.CurrentRun is IStoppableFight, frames: 400);
        c.Print();

        Assert.Equal((LeasePhase.Ended, $"failed:hunt:{Temple}:portal"), (lease.Phase, lease.Outcome));
        Assert.Contains($"the fight's read: portal: the entry portal {GroundCatalog.Get(Temple).Entry!.Wcid} of {Temple} admits levels 20 to {top}; level {top + 1} is not admitted", lease.OutcomeDetail, StringComparison.Ordinal);
        var lines = c.Lines.ToList();
        var asked = lines.FindIndex(l => l.StartsWith($"autopilot order: p2 hunt {Temple}: failed:hunt:{Temple}:portal is asked: a fact refuses the hunt now (", StringComparison.Ordinal));
        var ended = lines.FindIndex(l => l.StartsWith($"autopilot order: p2 hunt {Temple}: lease end: failed:hunt:{Temple}:portal: ", StringComparison.Ordinal));
        var stopped = lines.FindIndex(l => l.StartsWith("autopilot fight: station ", StringComparison.Ordinal) && l.EndsWith(" stop=lease-over", StringComparison.Ordinal));
        Assert.True(asked >= 0 && asked < ended && ended < stopped, $"the fact is asked ({asked}), the lease ends ({ended}), then the fight on its ground stops lease-over ({stopped})");
        Assert.Equal(Temple, c.Grounds[0]);
        Assert.True(c.Grounds.Count > 1 && c.Grounds[1] != Temple, "she never left the ground of the ended lease: " + string.Join(", ", c.Grounds));
        Assert.Single(c.Lines, l => l.StartsWith($"ladder: move-on: level {top + 1}: the ordered hunt on {Temple} is over: back to her own rung: ", StringComparison.Ordinal));
        Assert.DoesNotContain(c.Lines, l => l.StartsWith("autopilot cycle n=", StringComparison.Ordinal) && (l.Contains(" state=trip ", StringComparison.Ordinal) || l.Contains(" state=retreat ", StringComparison.Ordinal) || l.Contains(" state=death ", StringComparison.Ordinal)));
        Assert.Empty(c.Stopped);
    }

    private static void Hit(AutopilotMoveOnLoopTests.Climb c) => c.World.Trip.Vendor.R.Server((p, seq) => AceM3Writers.DefenderNotification(p, seq, "Tusker Guard", 4, 0.1, 1, 4, false, 0));
}
