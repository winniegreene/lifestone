using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>A race whose way out is /lifestone: he stays in every fight he lives through, leaves one he does not while his health still pays for the motion, and fights on under that.</summary>
public sealed class LosingRaceByCommandTests
{
    private static LosingRaceInput At(double health, CharacterRole role) => new((uint)health, 3, 8, 1, RemedyTimes.KitInCombat, RecallWayOut.SecondsOf(role))
    {
        WayOutBinds = role.HomeByCommand,
        Attackers = 1,
        AttackersHealth = 500,
        KillPerSecond = 10,
    };

    /// <summary>
    /// 50 s of kills at a net loss of 2 a second leave him the largest hit from 108 health up. The motion takes 3 a second for 15.06 s and a hit of 8, together 53; he goes at the 71 that a kit's seconds before it and a second hit make.
    /// </summary>
    [Theory]
    [InlineData(108, "outlasts")]
    [InlineData(107, "stays")]
    [InlineData(72, "stays")]
    [InlineData(71, "lost")]
    [InlineData(54, "lost")]
    [InlineData(53, "no-way-out")]
    [InlineData(5, "no-way-out")]
    public void He_leaves_a_fight_he_will_not_live_through_while_his_health_pays_for_the_motion(int health, string verdict)
    {
        var input = At(health, CharacterRole.Fighter);
        var answer = LosingRace.Decide(in input);
        Assert.Equal(verdict, LosingRace.Verdict(in answer));
        Assert.Equal(verdict is "lost", answer.Lost);
        Assert.Equal(verdict is "no-way-out", answer.NoWayOut);
        Assert.Equal(health <= 71, LosingRace.Words(in input, in answer).Contains("the motion of /lifestone takes 53 of his health", StringComparison.Ordinal));
    }

    /// <summary>In peace mode more gets through. With no stamina it is most, and his may be gone by then: the line he goes at reads that, the price he pays now does not.</summary>
    [Fact]
    public void The_motion_is_priced_by_what_gets_through_in_peace_mode()
    {
        static LosingRaceInput Struck(double health, double stamina) => At(health, CharacterRole.Fighter) with
        {
            HealPerSecond = 0,
            HealPaid = false,
            AttackersHealth = null,
            KillPerSecond = null,
            Stamina = new RaceStamina(stamina, 90, 0, new StaminaCost(Kills: 0, PerSecond: 0.3, Incoming: 9, KillSeconds: 0) { InPeace = new(stamina > 0 ? 5 : 12, 12, 20) }),
        };

        var takes = (5 * RemedyTimes.Lifestone) + 20;
        var goes = (3 * (RemedyTimes.KitInCombat + RecallWayOut.SpreadSeconds)) + (12 * RemedyTimes.Lifestone) + 40;
        foreach (var (health, verdict) in new[] { (goes + 1, "stays"), (goes, "lost"), (takes + 1, "lost"), (takes, "no-way-out") })
        {
            var input = Struck(health, 90);
            var answer = LosingRace.Decide(in input);
            Assert.Equal(verdict, LosingRace.Verdict(in answer));
            Assert.Equal((takes, goes), (answer.WayOutTakes, answer.GoesHomeAt));
        }

        var spent = Struck(150, 0);
        var none = LosingRace.Decide(in spent);
        Assert.Equal(((12 * RemedyTimes.Lifestone) + 20, true), (none.WayOutTakes, none.NoWayOut));
    }

    /// <summary>
    /// The way home that killed a level 30 copy of him with six Tusker Redeemers on it (dora/t30-c, 2026-12-24 17:46:57 UTC). The race read 64 health as the price of the motion and sent it at 112. It took 113. The figures are that log's, but for
    /// the kills at no stamina, twice as long as with it, and what one of them does in peace mode (tools/fight-sim.ps1 matchup 22520 --peace: 3.69 a second, 9.68 with no stamina, 64 at most). With his kits he fights on, as he lives
    /// through the kills, and with an empty pack because no health of his pays for the motion.
    /// </summary>
    [Theory]
    [InlineData(true, "outlasts")]
    [InlineData(false, "no-way-out")]
    public void The_way_home_that_killed_him_is_not_begun(bool kits, string verdict)
    {
        const double killPerSecond = 10.1;
        const int theirHealth = 1431;
        var input = new LosingRaceInput(112, 3.45, 12, kits ? 21.4 : 0, RemedyTimes.KitInCombat, RemedyTimes.Lifestone)
        {
            WayOutBinds = true,
            HealPaid = kits,
            TrendPerSecond = -0.4,
            Attackers = 6,
            AttackersHealth = theirHealth,
            KillPerSecond = killPerSecond,
            Stamina = new RaceStamina(122, 155, 0.3, new StaminaCost(113.5, 2.19, 17.11, 2 * theirHealth / killPerSecond) { InPeace = new BlowsInPeace(3.69, 9.68, 64).Of(6) })
            {
                Drinks = new StaminaDrinks(8, 25, RemedyTimes.Drink(CombatModes.Melee).Whole),
            },
        };
        var answer = LosingRace.Decide(in input);

        Assert.Equal((verdict, false), (LosingRace.Verdict(in answer), answer.Lost));
        Assert.Equal((6 * 3.69 * RemedyTimes.Lifestone) + 64, answer.WayOutTakes, 6);
    }

    /// <summary>
    /// While a heal keeps up he stays at every health, and the words say why. Her recall is a cast of a few seconds: out of time she leaves, whatever heal keeps up.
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
            Assert.Equal(health <= his.GoesHomeAt, LosingRace.Words(in race, in his).Contains("he stays: the heal keeps up", StringComparison.Ordinal));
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

    /// <summary>With 23 health and a largest hit of 3, 1.2 a second leaves him alive for 16.7 s: a creature that falls sooner is fought to its end. Not when his stamina ends first and leaves him undefended.</summary>
    [Theory]
    [InlineData(16.6, 50, false)]
    [InlineData(16.8, 50, true)]
    [InlineData(16.6, 5, true)]
    public void He_does_not_leave_a_fight_he_lives_through(double killSeconds, double stamina, bool leaves)
    {
        var input = At(23, CharacterRole.Fighter) with
        {
            IncomingPerSecond = 1.2,
            BiggestHit = 3,
            HealPerSecond = 0,
            HealPaid = false,
            AttackersHealth = 10 * killSeconds,
            Stamina = new RaceStamina(stamina, 90, 0, new StaminaCost(Kills: 10, PerSecond: 0.3, Incoming: 5, KillSeconds: 2 * killSeconds)),
        };
        var answer = LosingRace.Decide(in input);
        Assert.Equal((leaves, !leaves), (answer.Lost, answer.LivesToTheEnd));
        Assert.True(LosingRace.Forecast(in input).Lost); // before a fight it still counts as one too many
    }

    /// <summary>Two are on him, and nobody has measured the kind of the second. With one more thrust for the first he fells it before he thinks of leaving. A way home begun now has both on him, and its price says so.</summary>
    [Theory]
    [InlineData(24, "fights-on")]
    [InlineData(240, "lost")]
    public void He_fells_the_next_one_before_he_leaves(double left, string verdict)
    {
        var input = At(120, CharacterRole.Fighter) with
        {
            IncomingPerSecond = 6,
            HealPerSecond = 0,
            HealPaid = false,
            Attackers = 2,
            AttackersHealth = null,
            KillPerSecond = null,
            BoltSeconds = 1.467,
            Each = new RaceAttacker[] { new(1, "Tusker Crimsonback", left, 0, 24, 5), new(2, "Tusker Guard", double.NaN, 0, 24, 1) },
        };
        var answer = LosingRace.Decide(in input);
        Assert.Equal(verdict, LosingRace.Verdict(in answer));
        Assert.Equal((false, verdict is "lost"), (answer.LivesThrough, answer.Lost));
        Assert.Equal((6 * RemedyTimes.Lifestone) + 8, answer.WayOutTakes, 6);
        Assert.Equal(verdict is not "lost", LosingRace.Words(in input, in answer).Contains("he stays: the next to fall goes first", StringComparison.Ordinal));
    }

    /// <summary>What his health still shows falling after the last attacker's death is over, and he rests where he is. With no attacker's hit in it the loss goes on, and he leaves.</summary>
    [Theory]
    [InlineData(0.3, false)]
    [InlineData(0, true)]
    public void The_hits_of_the_dead_send_him_nowhere(double withTheDead, bool leaves)
    {
        var input = At(12, CharacterRole.Fighter) with
        {
            IncomingPerSecond = 0,
            IncomingAllPerSecond = withTheDead,
            TrendPerSecond = -0.5,
            BiggestHit = 3,
            HealPerSecond = 0,
            HealPaid = false,
            NoHealWhy = "his pack is empty",
            Attackers = 0,
            AttackersHealth = null,
            KillPerSecond = null,
        };
        var answer = LosingRace.Decide(in input);
        Assert.Equal(leaves, answer.Lost);
        Assert.Equal(leaves, LosingRace.Words(in input, in answer).Contains("measured loss", StringComparison.Ordinal));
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
