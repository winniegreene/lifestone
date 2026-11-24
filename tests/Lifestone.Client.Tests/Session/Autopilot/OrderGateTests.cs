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
    /// <summary>The six profiles the design names as the grounds no rung names (docs/instructions.md section 13, the gate row): the inputs, not the answers.</summary>
    private static readonly string[] DesignUnnamed = ["black-spawn-den-sho", "cave-of-alabree", "crater-caves", "low-b-belt", "low-north-forest-mix", "tusker-temple-20-40"];

    private static Ladder WarMage => LadderLoader.WarMage;

    private static bool Named(string ground) => WarMage.Rungs.Any(r => r.GroundKey == ground || r.Alternates.Any(a => a.GroundKey == ground));

    [Fact]
    public void The_designs_six_profiles_are_the_ground_profiles_no_rung_of_the_ladder_names()
    {
        var unnamed = GroundCatalog.All.Select(g => g.Key).Where(k => !Named(k)).Order(StringComparer.Ordinal).ToList();

        Assert.Equal(DesignUnnamed.Order(StringComparer.Ordinal), unnamed);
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
}
