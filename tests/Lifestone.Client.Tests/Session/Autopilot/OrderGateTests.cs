using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M7 S5 (owner decision 2 of docs/instructions.md section 14, decision E13): the gate an order's step ground must pass (<see cref="OrderGate.Of"/>). A ground a rung names takes its kill task's gate (<see cref="RungOwner.KillTaskGate"/>); a
/// ground no rung names takes the trial gate of the rung whose band holds its entry portal's least level (<see cref="RungOwner.TrialGate"/>); with no such gate, none, with the reason. Every expected answer is read here from the ladder
/// file (<c>war-mage.json</c>, <see cref="LadderLoader.WarMage"/>) and the ground profiles (<see cref="GroundCatalog"/>), never typed: the ground keys are the design's inputs, the rungs and gates are the data's.
/// </summary>
public sealed class OrderGateTests
{
    /// <summary>The profiles the design names as the grounds no rung names (docs/instructions.md section 13, the gate row): the inputs, not the answers.</summary>
    private static readonly string[] DesignUnnamed = ["black-spawn-den-sho", "cave-of-alabree", "crater-caves", "crystalline-portal-70", "low-b-belt", "low-north-forest-mix", "tusker-temple-20-40"];

    /// <summary>The daily kill tasks' outdoor grounds (docs/session.md section 115): no rung names them either, and no order gate holds them (no entry portal); the daily rule gives each her own band's gate.</summary>
    private static readonly string[] DailyGrounds = ["crystalline-crag", "dryreach-tumerok-siege", "kryst-mosswart-holding", "tusker-island-chitticks"];

    private static Ladder WarMage => LadderLoader.WarMage;

    private static bool Named(string ground) => WarMage.Rungs.Any(r => r.GroundKey == ground || r.Alternates.Any(a => a.GroundKey == ground));

    [Fact]
    public void The_designs_profiles_and_the_daily_grounds_are_the_ground_profiles_no_rung_of_the_ladder_names()
    {
        var unnamed = GroundCatalog.All.Select(g => g.Key).Where(k => !Named(k)).Order(StringComparer.Ordinal).ToList();

        const string storage = "tusker-food-storage";
        Assert.Equal(DesignUnnamed.Concat(DailyGrounds).Append(storage).Order(StringComparer.Ordinal), unnamed);
        Assert.NotNull(OrderGate.Of(WarMage, storage, out _));
        Assert.All(DailyGrounds, g => Assert.Null(OrderGate.Of(WarMage, g, out _)));
    }

    [Fact]
    public void A_ground_a_rung_names_takes_its_kill_tasks_gate()
    {
        var named = GroundCatalog.All.Select(g => g.Key).Where(Named).ToList();
        Assert.NotEmpty(named);
        var gated = 0;
        foreach (var ground in named)
        {
            if (RungOwner.KillTaskGate(WarMage, ground) is not { } expected)
            {
                continue; // a rung with no gate at or before it (the read falls to the least level: the next test's rule)
            }

            gated++;
            var gate = OrderGate.Of(WarMage, ground, out var none);
            Assert.Same(expected, gate);
            Assert.Null(none);
        }

        Assert.True(gated > 0, "no ground a rung names has a gate: the data changed under the test");
    }

    [Fact]
    public void A_ground_no_rung_names_takes_the_trial_gate_of_the_rung_whose_band_holds_its_entrys_least_level()
    {
        var gated = 0;
        foreach (var ground in DesignUnnamed)
        {
            if (GroundCatalog.Get(ground).Entry?.MinLevel is not { } min)
            {
                continue; // no least level: the next test's rule
            }

            var rung = WarMage.Rungs.First(r => r.Band.Holds(min));
            var expected = RungOwner.TrialGate(WarMage, rung);
            var gate = OrderGate.Of(WarMage, ground, out var none);
            if (expected is null)
            {
                Assert.Null(gate);
                Assert.Contains(rung.Key, none, StringComparison.Ordinal); // the reason names the rung whose band held it
                Assert.Contains(ground, none, StringComparison.Ordinal);
                continue;
            }

            gated++;
            Assert.Same(expected, gate);
            Assert.Null(none);
        }

        Assert.True(gated > 0, "no ground of the six resolves to a gate: the data changed under the test");
    }

    [Fact]
    public void A_ground_no_rung_names_whose_profile_reads_no_least_level_has_no_gate_and_says_why()
    {
        var unread = DesignUnnamed.Where(g => GroundCatalog.Get(g).Entry?.MinLevel is null).ToList();
        Assert.NotEmpty(unread);
        foreach (var ground in unread)
        {
            var gate = OrderGate.Of(WarMage, ground, out var none);
            Assert.Null(gate);
            Assert.Contains(ground, none, StringComparison.Ordinal);
            Assert.Contains("least level", none, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_key_with_no_ground_profile_has_no_gate_and_says_why()
    {
        var gate = OrderGate.Of(WarMage, "no-such-ground", out var none);

        Assert.Null(gate);
        Assert.Contains("no-such-ground has no ground profile", none, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("black-spawn-den-sho")]
    [InlineData("cave-of-alabree")]
    [InlineData("crater-caves")]
    [InlineData("low-b-belt")]
    [InlineData("low-north-forest-mix")]
    [InlineData("tusker-temple-20-40")]
    public void A_kill_task_on_a_ground_no_rung_names_passes_the_gate_of_its_entrys_least_level_or_is_refused_by_the_rule_that_reads_none(string ground)
    {
        var entry = GroundCatalog.Get(ground).Entry;
        var level = entry is null ? 40 : Math.Max(entry.MinLevel ?? 1, 1);
        var refusal = RungOwner.KillTaskRefusal(WarMage, ground, level, out var gate);

        if (entry is null)
        {
            Assert.StartsWith("portal: ", refusal, StringComparison.Ordinal); // no entry portal: the level range cannot be read
        }
        else if (AutopilotScenario.GroundRefusal(ground) is { } unfightable)
        {
            Assert.Equal("unfightable: " + unfightable, refusal);
        }
        else if (OrderGate.Of(WarMage, ground, out var none) is { } expected)
        {
            Assert.Null(refusal);
            Assert.Same(expected, gate);
        }
        else
        {
            Assert.StartsWith("gate: ", refusal, StringComparison.Ordinal);
            Assert.EndsWith(none!, refusal, StringComparison.Ordinal);
            Assert.DoesNotContain("TODO", refusal, StringComparison.Ordinal);
        }
    }
}
