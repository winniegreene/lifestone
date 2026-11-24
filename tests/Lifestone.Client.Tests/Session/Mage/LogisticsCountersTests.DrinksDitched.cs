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

    [Fact]
    public void M6_sprint_a_new_sessions_counters_read_the_dance_live_so_the_start_audit_calls_no_trip_for_a_Mana_Potion()
    {
        var ground = Ground(Quarters);
        var line = ground.Supplies.Stock.Single(l => l.Wcid == ManaPotion);
        Assert.Equal((5, 2, 0), (line.Keep, line.TripUnder, line.StopUnder)); // the profile's line, run 8's "Mana Potion 0<2"

        var pack = RunEight(dance: true);
        Assert.True(StaminaDance.Covers(pack.State, SaleDesk.For(pack.State).Spells, out var why), why);
        Assert.Null(PackRoomMemory.For(pack.State).DrinksDitched); // a new session: no resupply has read the dance yet
        var counters = new LogisticsCounters(ground, learnHolds: new LearnHolds(), componentNeeds: new ComponentNeeds());

        var verdict = counters.Check(pack.State);
        var kit = StartupAudit.ReadKit(pack.State, ground, counters);

        Assert.NotEqual(ManaPotion, verdict.Line?.Wcid ?? 0); // no stop, no trip for it
        Assert.True(counters.IsSuspended(IndexOf(counters, ManaPotion)));
        Assert.True(counters.DrinksDitched);
        Assert.StartsWith("the stamina dance pays: Revitalize Self VI restores 120 stamina", counters.DrinksWhy, StringComparison.Ordinal);
        Assert.DoesNotContain(kit.Short.Concat(kit.Low), l => l.StartsWith("Mana Potion", StringComparison.Ordinal)); // run 8's audit listed "Mana Potion 0<2" and made the trip for it
        Assert.True(kit.DrinksDitched);
        Assert.Equal(counters.DrinksWhy, kit.DrinksWhy);
    }

    /// <summary>
    /// When the dance stops covering her (here Mana Conversion untrained: a skill lost; a lower level, a level the pack no longer pays and a new character read the same), the drink line calls its trip again at the next check, whatever the
    /// resupply's memory says; trained again, it is suspended again.
    /// </summary>
    [Fact]
    public void M6_sprint_when_the_dance_stops_covering_her_the_drink_line_calls_its_trip_again_whatever_the_memory_says()
    {
        var ground = Ground(Quarters);
        var pack = RunEight(dance: true, manaConversion: false);
        PackRoomMemory.For(pack.State).DrinksDitched = "the stamina dance pays (a reading from before the skill was lost)";
        var counters = new LogisticsCounters(ground, learnHolds: new LearnHolds(), componentNeeds: new ComponentNeeds());

        var lost = counters.Check(pack.State);

        Assert.Equal((LogisticsKind.Trip, LogisticsCause.StockLow, ManaPotion), (lost.Kind, lost.Cause, lost.Line?.Wcid ?? 0));
        Assert.False(counters.DrinksDitched);
        Assert.StartsWith("Mana Conversion is not trained", counters.DrinksWhy, StringComparison.Ordinal);
        Assert.Contains(StartupAudit.ReadKit(pack.State, ground, counters).Low, l => l == "Mana Potion 0<2");

        DrinksDitchedShape.Qualities(pack.State); // trained again
        Assert.NotEqual(ManaPotion, counters.Check(pack.State).Line?.Wcid ?? 0);
        Assert.True(counters.DrinksDitched);
    }

    /// <summary>The counted check's read of the dance is whole once, then reused while its inputs stand (no allocation, as every check), and whole again when one changes.</summary>
    [Fact]
    public void M6_sprint_the_checks_read_of_the_dance_allocates_nothing_while_its_inputs_stand()
    {
        var ground = Ground(Quarters);
        var pack = RunEight(dance: true);
        var counters = new LogisticsCounters(ground, learnHolds: new LearnHolds(), componentNeeds: new ComponentNeeds());
        counters.Check(pack.State); // warms every path
        Assert.Equal(1, counters.DrinkReads);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            counters.Check(pack.State);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(1, counters.DrinkReads);
        Assert.True(counters.DrinksDitched);

        DrinksDitchedShape.Qualities(pack.State, manaConversion: false); // an input changed: read whole again
        counters.Check(pack.State);
        Assert.Equal(2, counters.DrinkReads);
        Assert.False(counters.DrinksDitched);
    }
}
