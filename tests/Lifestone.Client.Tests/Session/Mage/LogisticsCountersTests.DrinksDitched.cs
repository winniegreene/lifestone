using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Journey;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 sprint (<c>m6-drinks-ditched</c>, docs/session.md section 143; the owner's rule of 2026-11-14: while the stamina dance covers her mana, no potion is bought or kept): the counters and the start audit read the dance live.
/// Run 8 (<c>cache/m6/sprint/run8/step3-levelup.log</c>, 2026-11-20 UTC, the Tusker Quarters): a new session's start audit read <c>autopilot audit kit: short: Mana Potion 0&lt;2; fix=a trip to Holtburg first</c> at 18:34:30.022, and
/// the trip's resupply read <c>potions: ditched: the stamina dance pays</c> 15.7 s later (18:34:45.724): the counters had read the resupply's memory of the dance, empty in a new session until a resupply runs. The Quarters' Mana Potion
/// line is the profile's (keep 5, trip_under 2, stop_under 0).
/// </summary>
public sealed partial class LogisticsCountersTests
{
    private const string Quarters = "tusker-quarters";

    /// <summary>The checks before a measured window: past the 30 calls after which the runtime queues a method for its optimised version.</summary>
    private const int WarmChecks = 200;

    /// <summary>Run 8's shape: the Quarters' stock at its keeps but no Mana Potion, the dance's casts paid in the pack; with <paramref name="dance"/> her book, Mana Conversion and the session's SpellTable stated.</summary>
    private static Pack RunEight(bool dance, bool manaConversion = true)
    {
        var ground = Ground(Quarters);
        var table = DrinksDitchedShape.Table();
        var pack = new Pack([.. With(ground, ManaPotion, 0), .. DrinksDitchedShape.PackOf(table).Select(p => (p.Key, (uint)p.Value))], burden: 100);
        if (dance)
        {
            DrinksDitchedShape.Qualities(pack.State, manaConversion);
            SaleDesk.For(pack.State).StateJob(null, table, new JourneyFacts()); // the job's statement at its first step (AutopilotScenario.BindTrips), before the audit
        }

        return pack;
    }

    /// <summary>The counted check's read of the dance is whole once, then reused while its inputs stand (no allocation, as every check), and whole again when one changes.</summary>
    [Fact]
    public void M6_sprint_the_checks_read_of_the_dance_allocates_nothing_while_its_inputs_stand()
    {
        var ground = Ground(Quarters);
        var pack = RunEight(dance: true);
        var counters = new LogisticsCounters(ground, learnHolds: new LearnHolds(), componentNeeds: new ComponentNeeds());

        // A full collection first trims the runtime's pools and caches, which the warm-up then refills, and gives gen 0 its whole budget, so no collection is due inside the window.
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        for (var i = 0; i < WarmChecks; i++)
        {
            counters.Check(pack.State);
        }

        Assert.Equal(1, counters.DrinkReads);

        var window = AllocationWindow.Open();
        for (var i = 0; i < 1000; i++)
        {
            counters.Check(pack.State);
        }

        var (bytes, gcInside) = window.Close();
        Assert.True(bytes == 0, $"1,000 checks after {WarmChecks} warm ones allocated {bytes:N0} bytes on the test's thread ({(gcInside ? "a collection ran inside the window" : "no collection ran inside the window")})");
        Assert.Equal(1, counters.DrinkReads);
        Assert.True(counters.DrinksDitched);

        DrinksDitchedShape.Qualities(pack.State, manaConversion: false); // an input changed: read whole again
        counters.Check(pack.State);
        Assert.Equal(2, counters.DrinkReads);
        Assert.False(counters.DrinksDitched);
    }
}
