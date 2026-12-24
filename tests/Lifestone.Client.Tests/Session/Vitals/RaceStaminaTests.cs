using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Autopilot;
using Lifestone.Client.Tests.Session.Mage;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>The stamina side of the losing race by hand-worked figures; with the live ones it is held against the simulator in <see cref="Fighter.SwingPackTests"/>.</summary>
public sealed class RaceStaminaTests
{
    private const double Lasts = double.PositiveInfinity;

    private static LosingRaceInput One(double incoming, double kill, double heal = 0) => new(100, incoming, 20, heal, 0, 5)
    {
        Attackers = 1,
        AttackersHealth = kill * 10,
        KillPerSecond = 10,
        HealPaid = heal > 0,
    };

    [Theory] // the damage a second, the seconds of the kill, the health a second he can heal
    [InlineData(5, 10, 0)]
    [InlineData(5, 30, 0)]
    [InlineData(5, 30, 2)]
    [InlineData(5, 30, 6)]
    [InlineData(40, 3, 0)]
    public void With_stamina_to_spare_one_creature_is_the_race_as_it_is_without_it(double incoming, double kill, double heal)
    {
        var input = One(incoming, kill, heal);
        var (without, with) = (LosingRace.Forecast(input), LosingRace.Forecast(input with { Stamina = new RaceStamina(1000, 1000, 1, new StaminaCost(kill, 0.5, 9, kill * 2)) }));

        Assert.Equal((without.Losing, without.Lost, without.KillsFirst, without.KillSeconds, without.Need), (with.Losing, with.Lost, with.KillsFirst, with.KillSeconds, with.Need));
        Assert.True(double.IsInfinity(with.StaminaSeconds) && (double.IsInfinity(with.LiveSeconds) ? without.LiveSeconds >= kill : Math.Abs(without.LiveSeconds - with.LiveSeconds) < 1e-9), $"{without.LiveSeconds} and {with.LiveSeconds}");
    }

    [Theory] // his stamina, what the kill takes, what comes back a second; when it is gone, when the last falls, how long he lives
    [InlineData(30, 20, 0, Lasts, 20, Lasts)] // more than the kill takes
    [InlineData(10, 20, 0, 10, 30, 17.5)] // half way: the other half takes twice as long, at 4 health a second and not 1
    [InlineData(10, 20, 0.5, Lasts, 20, Lasts)] // what comes back closes it
    [InlineData(0, 20, 5, 0, 40, 10)] // none to begin with: nothing that comes back counts, for a swing takes it at once
    public void At_none_the_kill_takes_longer_and_every_attack_hits(double now, double kills, double back, double gone, double killed, double lives)
    {
        var walk = new RaceStamina(now, 100, back, new StaminaCost(kills, 0, 4, 40)).Walk(50, 1, 10, 0, 0, 1, 20);

        Assert.Equal((gone, killed, lives), (walk.GoneAt, walk.KillSeconds, walk.LiveSeconds));
    }

    [Theory] // no stamina and 20 a second at none, or 10; his health, the seconds of the kill at none, the casts his mana pays for; the casts that count, when the last falls
    [InlineData(130, 40, 2, 1, 23)] // he would fall after 11 s: 3 s with the caster at 10 a second, 50 health for 50 stamina, and 20 s of swings at 1 a second
    [InlineData(130, 5, 2, 0, 5)] // he kills it first, his bar empty
    [InlineData(60, 40, 2, 0, 40)] // the cast would leave him 15, and a hit takes up to 20
    [InlineData(130, 40, 0, 0, 40)] // no mana
    [InlineData(130, Lasts, 2, 0, Lasts)] // no kill to count on
    public void The_spell_counts_only_where_he_falls_without_it_and_lives_with_it(double health, double atNone, int casts, int counted, double killed)
    {
        var cost = new StaminaCost(40, 0, 10, atNone) { InPeace = new BlowsInPeace(4, 10, 30), WithStamina = 1 };
        var his = new RaceStamina(0, 155, 0, cost) { Spell = new StaminaSpell(BuffStatMods.TransferOf(1273)!.Value, casts, 3, 0) };
        var walk = his.Walk(health, 10, 20, 0, 0, 1, double.IsFinite(atNone) ? 20 : Lasts); // 10 a second: read with his bar empty

        Assert.Equal((counted, killed), (walk.Casts, Math.Round(walk.KillSeconds, 9)));
        Assert.Equal(counted > 0 || atNone < 10, double.IsPositiveInfinity(walk.FallsAt));
        if (counted > 0)
        {
            // the same with the way out by the command: with the spell he stays, without it he goes home
            var fight = new LosingRaceInput((uint)health, 10, 20, 0, 0, 5) { Attackers = 1, AttackersHealth = 200, KillPerSecond = 10, WayOutBinds = true, HealPaid = false, Stamina = his };
            Assert.True(LosingRace.Decide(in fight) is { Lost: false, LivesToTheEnd: true, StaminaCasts: > 0 });
            Assert.True(LosingRace.Decide(fight with { Stamina = his with { Spell = default } }) is { LivesToTheEnd: false, StaminaCasts: 0 });
        }
    }

    /// <summary>One cast and 20 s of swings leave him 5.5 s with an empty bar, which he lives through at 10 a second from 80 health. A second cast in their place would leave him 25, and a largest hit takes 20.</summary>
    [Fact]
    public void It_counts_no_more_casts_than_he_needs()
    {
        var cost = new StaminaCost(127.5, 0, 10, 25.5) { InPeace = new BlowsInPeace(4, 10, 30), WithStamina = 1 };
        var walk = (new RaceStamina(0, 155, 0, cost) { Spell = new StaminaSpell(BuffStatMods.TransferOf(1273)!.Value, 7, 3, 0) }).Walk(230, 10, 20, 0, 0, 1, 25.5);

        Assert.Equal((1, 28.5, Lasts), (walk.Casts, Math.Round(walk.KillSeconds, 9), walk.FallsAt));
    }

    [Theory] // one of 20 s, with stamina for the half: his drinks, what one gives, what the attacks take a second; when he has none left, when it falls, how long he lives
    [InlineData(1, 10, 0, Lasts, 23, Lasts)] // he drinks for 3 s and has what the other half takes
    [InlineData(1, 4, 0, 17, 29, 22.75)] // 4 s more of it, and the last 6 take 12
    [InlineData(2, 5, 0, Lasts, 26, Lasts)]
    [InlineData(1, 13, 1, 13, 33, 19.75)] // the attacks take theirs while he drinks too
    [InlineData(5, 0, 0, 10, 30, 17.5)] // drinks that give nothing are none
    public void A_drink_goes_as_the_last_of_his_stamina_goes(int drinks, double gives, double attacks, double gone, double killed, double lives)
    {
        var his = new RaceStamina(10, 100, 0, new StaminaCost(20, attacks, 4, 40)) { Drinks = new StaminaDrinks(drinks, gives, 3) };
        var walk = his.Walk(50, 1, 10, 0, 0, 1, 20);

        Assert.Equal((gone, killed, lives), (Math.Round(walk.GoneAt, 9), Math.Round(walk.KillSeconds, 9), Math.Round(walk.LiveSeconds, 9)));
    }

    [Fact]
    public void With_no_stamina_to_begin_with_he_drinks_first()
    {
        var walk = (new RaceStamina(0, 100, 0, new StaminaCost(20, 0, 4, 40)) { Drinks = new StaminaDrinks(1, 25, 3) }).Walk(50, 1, 10, 0, 0, 1, 20);

        Assert.Equal((Lasts, 23), (walk.GoneAt, walk.KillSeconds));
    }

    /// <summary>
    /// A copy of him went home from the Tusker Abode at full health, as its race did not count the stamina potions of its pack. The figures are its log's (dora/t30-a), but for the 86 s of the kills at no stamina: twice the 43 s with it.
    /// With three times the health on him he does not outlast them without a drink.
    /// </summary>
    [Theory]
    [InlineData(0, 804, "outlasts", false)]
    [InlineData(1, 804, "holding", true)]
    [InlineData(8, 804, "holding", true)]
    [InlineData(0, 2412, "lost", false)]
    [InlineData(8, 2412, "outlasts", false)]
    public void With_a_stamina_drink_in_his_pack_he_stays_in_a_fight_his_kits_hold(int drinks, int health, string verdict, bool holds)
    {
        var input = new LosingRaceInput(129, 5.2, 31, 21, 2.3, RemedyTimes.Lifestone)
        {
            WayOutBinds = true,
            Attackers = 4,
            AttackersHealth = health,
            KillPerSecond = 18.7,
            TrendPerSecond = -6.1,
            HealPaid = true,
            Stamina = new RaceStamina(85, 155, 0.3, new StaminaCost(34.3 * health / 804, 1.47, 15.76, 86.0 * health / 804)) { Drinks = new StaminaDrinks(drinks, 25, RemedyTimes.Drink(CombatModes.Melee).Whole) },
        };
        var answer = LosingRace.Decide(in input);

        Assert.Equal((verdict, holds), (LosingRace.Verdict(in answer), answer.HealHolds));
        Assert.Contains(holds ? "21/s, holds the incoming" : "21/s, holds, while his stamina lasts, the incoming", LosingRace.Words(in input, in answer), StringComparison.Ordinal);
    }

    [Fact]
    public void A_role_that_casts_its_attack_has_no_stamina_in_its_race()
    {
        var rig = new FightManaTests.Rig(mana: 300, stamina: 200, knowsDrain: true);
        AutopilotF30Tests.Settle(rig);
        using var watch = new HostileWatch(rig.View, rig.Fight.GroundProfile, 20);
        var guard = new AutopilotVitalsGuard(rig.Caster.Table, rig.Fight.GroundProfile, new AutopilotOptions(), 0.9, watch, rig.Log);

        Assert.True(guard.Race(rig.View, rig.Now, out var race, out _));
        Assert.Null(race.Stamina);
    }

    [Fact]
    public void The_attacks_of_those_that_have_fallen_take_nothing_more()
    {
        // two of 10 s each, 1 stamina a second from each: 20 in the first ten seconds, 10 in the second
        var his = new RaceStamina(30, 100, 0, new StaminaCost(0, 2, 0, 20));

        Assert.True(double.IsInfinity(his.Walk(100, 0, 0, 0, 0, 2, 20).GoneAt));
        Assert.Equal(19, (his with { Now = 29 }).Walk(100, 0, 0, 0, 0, 2, 20).GoneAt);
    }

    [Fact]
    public void A_kits_heal_takes_a_fifth_of_it_in_stamina_and_none_heals_at_none()
    {
        // 10 health a second dealt and healed for 10 s: 2 stamina a second, gone after 5 s, and from there nothing heals
        var walk = new RaceStamina(10, 100, 0, new StaminaCost(0, 0, 10, 10)).Walk(40, 10, 0, 0, 10, 1, 10);

        Assert.Equal((5, 9), (walk.GoneAt, walk.LiveSeconds));
    }

    [Fact]
    public void The_way_out_is_priced_with_the_stamina_that_is_left_for_it()
    {
        var his = new RaceStamina(6, 100, 1, new StaminaCost(0, 3, 9, 0)); // 2 a second net: 3 s of defence in a way out of 15 s

        Assert.Equal((3 * 2) + (12 * 9), his.WayOutLoss(2, 15));
        Assert.Equal(15 * 2, (his with { Now = 100 }).WayOutLoss(2, 15));
        Assert.Equal((15 * 9) + 20, RecallWayOut.Need(2, 20, 15, his with { Now = 0 }));
    }

    [Fact]
    public void After_the_kills_about_to_land_he_has_spent_what_they_took()
    {
        var after = new RaceStamina(50, 100, 1, new StaminaCost(20, 3, 8, 40)).After(5, 0.5, 0.25); // half of their health and three of four gone in 5 s

        Assert.Equal(new RaceStamina(30, 100, 1, new StaminaCost(10, 0.75, 2, 20)), after);
    }
}
