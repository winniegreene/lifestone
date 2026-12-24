using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>A losing race whose way out is /lifestone: he leaves while his health covers the whole motion, and fights on under that.</summary>
public sealed class LosingRaceByCommandTests
{
    private static LosingRaceInput At(double health, CharacterRole role) => new((uint)health, 3, 8, 1, RemedyTimes.KitInCombat, RecallWayOut.SecondsOf(role))
    {
        WayOutBinds = role.HomeByCommand,
        Attackers = 1,
        AttackersHealth = 500,
        KillPerSecond = 10,
    };

    [Fact]
    public void He_leaves_while_the_motion_is_covered_and_fights_on_under_it()
    {
        var need = (3 * RemedyTimes.Lifestone) + 8;
        var leaves = LosingRace.Decide(At(Math.Ceiling(need + 1), CharacterRole.Fighter));
        Assert.Equal((true, false, "lost"), (leaves.Lost, leaves.NoWayOut, LosingRace.Verdict(in leaves)));

        var stays = LosingRace.Decide(At(Math.Floor(need), CharacterRole.Fighter));
        Assert.Equal((false, true, "no-way-out"), (stays.Lost, stays.NoWayOut, LosingRace.Verdict(in stays)));
    }

    /// <summary>
    /// Nothing heals him in the motion of /lifestone, so while a heal keeps up he stays at every health, and the words say why. Her recall is a cast of a few seconds: out of time she leaves, whatever heal keeps up.
    /// </summary>
    [Fact]
    public void With_a_heal_that_keeps_up_he_stays_where_a_mage_leaves()
    {
        static LosingRaceInput Healed(double health, CharacterRole role) => At(health, role) with { HealPerSecond = 9, TrendPerSecond = -3 };
        for (var health = 1; health <= 100; health++)
        {
            var race = Healed(health, CharacterRole.Fighter);
            var his = LosingRace.Decide(in race);
            Assert.Equal((false, false, false, "holding"), (his.Lost, his.OutOfTime, his.NoWayOut, LosingRace.Verdict(in his)));
            Assert.Equal(health <= his.LeaveLine, LosingRace.Words(in race, in his).Contains("he stays: the heal keeps up", StringComparison.Ordinal));
        }

        Assert.True(LosingRace.Decide(Healed(20, CharacterRole.WarMage)).Lost);
    }

    /// <summary>The same healths for a war mage: her recall is a cast of a few seconds, so neither is low enough to be judged, and at her own line she still leaves.</summary>
    [Fact]
    public void A_mage_is_judged_by_her_own_way_out()
    {
        var early = LosingRace.Decide(At(54, CharacterRole.WarMage));
        Assert.Equal((false, true, false), (early.Lost, early.NotYet, early.NoWayOut));

        var late = LosingRace.Decide(At(15, CharacterRole.WarMage));
        Assert.Equal((true, false), (late.Lost, late.NoWayOut));
    }

    [Theory]
    [InlineData(true, RemedyTimes.Lifestone)]
    [InlineData(false, RecallWayOut.Seconds)]
    public void The_retreat_line_of_the_attackers_present_is_over_the_seconds_of_the_role(bool command, double seconds)
    {
        var role = command ? CharacterRole.Fighter : CharacterRole.WarMage;
        var line = FightLines.DeriveAttackers(100, [], 2, 5, RecallWayOut.SecondsOf(role));
        Assert.Equal((2 * seconds) + 5, line.Loss, 6);
    }
}
