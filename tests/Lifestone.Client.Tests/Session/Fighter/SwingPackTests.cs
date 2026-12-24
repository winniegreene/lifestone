using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>
/// How many of a kind the group rule (<see cref="PullOnPurpose"/>) lets him take on at once on his own kill time (<see cref="SwingChoice"/>), against what the simulator has such a pack do to him with no heal:
/// <c>tools/fight-sim.ps1 packs</c> for him at the level with the bot's round, as <see cref="SwingSimulatorTests"/> builds him. The creature's blows are the ones <c>matchup</c> prints ("ITS ATTACKS ON HIM"). The rule counts no
/// stamina, so the packs that outlast his are not here (docs/hazzard.md, "How a hunt goes").
/// </summary>
public sealed class SwingPackTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    [RequiresDatsTheory] // level, creature, health its blows take a second, the most one takes, his health; how many the rule lets him take on
    [InlineData(12, 1627, 0.22, 8, 61, 6)] // he dies in 0.8 % of such packs, in 77.1 % of 8
    [InlineData(12, 235, 0.39, 8, 61, 4)] // 0.7 %, 14.1 % of 5
    [InlineData(35, 24306, 0.50, 5, 159, 4)] // 0.0 %, 9.6 % of 5
    [InlineData(35, 22520, 0.01, 4, 159, 10)] // 0.0 %
    public void The_group_rule_takes_on_as_many_as_the_simulator_has_him_live_through(int level, uint wcid, double perSecond, double largest, uint health, int count)
    {
        var unknown = new List<string>();
        var it = SwingTarget.Of(wcid, SkillTableData.Load(fixture.Dats), unknown);
        Assert.Empty(unknown);
        var kill = SwingChoice.Of(SwingSimulatorTests.Him(level, "bot"), it, SwingMotions.For(fixture.Dats)!).Kill!;
        var pack = Enumerable.Range(1, 10).Select(i => new ComingCreature((uint)i, it.Name, 5, false, perSecond, largest, it.Health, kill.Seconds, "matchup")).ToArray();

        var rule = PullOnPurpose.Decide(new LosingRaceInput(health, 0, 0, HealPerSecond: 0, NextCastSeconds: 0, RecallWayOut.Seconds) { KillUnknown = "no attacker on him" }, pack, health);

        output.WriteLine($"level {level}, {it.Name}: a kill in {kill.Seconds:0.0} s; {rule.Why}");
        Assert.Equal(count, rule.Fits);
    }
}
