using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// M6 sprint, fresh-climb trips (docs/session.md section 194; sprint run 5, cache/m6/sprint/run5/step3-levelup.log, 2026-11-19 UTC). Proved here, on the counters the fight's trigger and the way out share:
/// <list type="bullet">
/// <item><c>m6-gate-learn-floor</c>: at level 10 on the Redoubt (the outskirts rung), with Item Enchantment trained and its standing skill casting Impenetrability IV at the buff bar, a purse of 2,231 (her purse at 15:02:58) calls the
/// learn trip for the burrow gate's Impenetrability III, the gate's scrolls paid from the whole purse; before the fix the plan wanted IV and the batch rule at the trip's 60% share held it ("learn held back");</item>
/// <item><c>m6-spare-burn</c>: on the Burrow the Red Taper, a spare at keep 2 on its trip and stop lines 2, stands at keep 3 in the counters (one burn over its line), and a visit's measure of one burned in 20 minutes raises it to 2
/// plus 75 minutes of that use.</item>
/// </list>
/// </summary>
public sealed partial class ResupplyStationTests
{
    private const uint RedTaper = 1650;

    /// <summary>A level-<paramref name="level"/> climber: Focus and Self 100, Item Enchantment trained with <paramref name="itemRanks"/> ranks (her only school here, so the plan holds the gate's lines and the travel lines), an empty book.</summary>
    private static PlayerDescriptionMsg GateClimber(int level, int itemRanks) => new()
    {
        IntProperties = ImmutableDictionary<uint, int>.Empty.Add(PlayerQualities.LevelProperty, level),
        Attributes = [new AttributeDesc(1, 0, 100, 0), new AttributeDesc(MageTemplate.Focus, 0, 100, 0), new AttributeDesc(MageTemplate.Self, 0, 100, 0)],
        Skills = [new SkillDesc(MageTemplate.ItemEnchantment, (ushort)itemRanks, 1, 2u, 0, 0u, 0, 0)],
        Spells = ImmutableDictionary<uint, float>.Empty,
    };

    [Fact]
    public void M6_sprint_at_level_10_the_burrow_gates_level_III_scrolls_call_the_learn_trip_from_the_whole_purse()
    {
        var home = new Home("holtburg-redoubt", 2_231, notes: false, description: GateClimber(10, 120));
        var counters = new LogisticsCounters(home.Ground, learnHolds: new LearnHolds());
        var verdict = counters.Check(home.Vendor.State);
        var due = counters.LearnDue(home.Vendor.State);

        Assert.NotNull(due);
        Assert.Equal("burrow", due!.Gate);
        Assert.Equal(3, due.Target); // the whole purse pays the gate's own III and III (2,000), not the plan's IV and IV (10,000)
        Assert.Equal("learn:Impenetrability III", verdict.Trigger);
        Assert.Contains("m6-gate-learn-floor", due.Why, StringComparison.Ordinal);

        // the 60% share (1,338) does not pay the two scrolls (2,000): only the whole purse does, as a gate asks
        Assert.True(2 * home.Ground.PriceOf(due.Spell!.ScrollWcid)!.Value > 2_231 * home.Ground.Supplies.Purse.TripSpendPercent / 100);

        // a purse that pays the plan's levels buys them: the plan's IV, never a level III bought before it
        var rich = new Home("holtburg-redoubt", 12_000, notes: false, description: GateClimber(10, 120));
        Assert.Equal("learn:Impenetrability IV", new LogisticsCounters(rich.Ground, learnHolds: new LearnHolds()).Check(rich.Vendor.State).Trigger);

        // a purse short of the gate's two scrolls at either level calls none of them, and says why
        var poor = new Home("holtburg-redoubt", 1_500, notes: false, description: GateClimber(10, 120));
        var short_ = new LogisticsCounters(poor.Ground, learnHolds: new LearnHolds());
        Assert.NotEqual(LogisticsCause.Learn, short_.Check(poor.Vendor.State).Cause);
        Assert.Contains("the burrow gate's scroll(s) are asked first", short_.LearnWaitNote(poor.Vendor.State), StringComparison.Ordinal);
    }

    [Fact]
    public void M6_sprint_a_spare_stands_one_burn_over_its_line_and_a_visit_sizes_it_by_75_minutes_of_her_use()
    {
        var burrow = GroundCatalog.Get("tusker-burrow");
        Assert.DoesNotContain(burrow.Supplies.Stock, l => l.Wcid == RedTaper); // M6 D148 (the owner, 2026-12-01) removed the account formula's lines; the backup line the Burrow kept is added back to prove the spare rule
        var ground = burrow with { Supplies = burrow.Supplies with { Stock = [.. burrow.Supplies.Stock, new StockLine(RedTaper, "Red Taper", 2, 2, 2)] } };
        var index = ground.Supplies.Stock.ToList().FindIndex(l => l.Wcid == RedTaper);
        var profile = ground.Supplies.Stock[index];

        var counters = new LogisticsCounters(ground, learnHolds: new LearnHolds(), componentNeeds: new ComponentNeeds());
        Assert.Equal(3, counters.LineAt(index).Keep); // one burn leaves it at its line 2: no stop, no trip of its own

        var measure = new PackUseMeasure(20, new Dictionary<uint, int> { [RedTaper] = 1 }, 0, 0, 0, 0, 0);
        var said = counters.SizeSpares(measure, ground.Supplies.Stock);
        Assert.Equal(2 + (int)Math.Ceiling(PackBudgetRule.SupplyMinutes / 20), counters.LineAt(index).Keep);
        Assert.Contains(said, l => l.Contains("spare Red Taper", StringComparison.Ordinal) && l.Contains("m6-spare-burn", StringComparison.Ordinal));
        Assert.Empty(counters.SizeSpares(measure, ground.Supplies.Stock)); // a keep is raised once, never lowered
    }
}
