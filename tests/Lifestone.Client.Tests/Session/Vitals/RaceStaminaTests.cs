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
        var his = new RaceStamina(0, 155, 0, cost) { Spell = new StaminaSpell(BuffStatMods.TransferOf(1273)!.Value, casts, 3) };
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

    /// <summary>
    /// A kit gives him 20 in 2 s and takes 4 of his stamina: he uses none under 5. At 40 health, where he takes to them, he swings 2.5 s in 5 s and is at 5. A drink then costs him 15 health and brings him to 29, the next 4 s of swings
    /// take 8 s, and a second drink pays for the rest. If the drinks waited for his last point he would swing 2.5 s with no heal before each of them, and fall. One drink is not enough.
    /// </summary>
    [Theory] // the drinks; when it falls, and when he does
    [InlineData(2, 26, Lasts)]
    [InlineData(1, 20.5, 19.25)]
    public void A_drink_goes_as_the_next_kit_would_take_the_last_of_his_stamina(int drinks, double killed, double falls)
    {
        var his = new RaceStamina(20, 100, 0, new StaminaCost(0, 2, 10, 20)) { Drinks = new StaminaDrinks(drinks, 30, 3), Heals = new HealStock(10, 20, 2, 40) };
        var walk = his.Walk(40, 5, 5, 0, 10, 1, 10);

        Assert.Equal((killed, falls), (Math.Round(walk.KillSeconds, 9), Math.Round(walk.FallsAt, 9)));
    }

    /// <summary>
    /// He does not come down to the health he heals at, so no kit waits for stamina: the drink goes with his last point. 4 s of swings, 3 s for the drink, and 18 s more on the 20 his bar holds. Drunk at once it would be 20 s of swings of
    /// the 22 he needs.
    /// </summary>
    [Fact]
    public void Over_the_health_he_heals_at_a_drink_waits_for_his_last_stamina()
    {
        var his = new RaceStamina(4, 20, 0, new StaminaCost(22, 0, 1, 60)) { Drinks = new StaminaDrinks(1, 30, 3), Heals = new HealStock(10, 20, 2, 10) };
        var walk = his.Walk(60, 1, 5, 0, 10, 1, 22);

        Assert.Equal((Lasts, 25, Lasts), (walk.GoneAt, Math.Round(walk.KillSeconds, 9), walk.FallsAt));
    }

    /// <summary>
    /// He stands at the 60 he heals at, and the next kit would take the last of his 5 stamina. A drink gives 22 and takes 3 s, in which he loses 15. The rest of a drink's stamina holds him for 5.5 s of swings, 11 s by the clock, but
    /// the third drink takes him under the largest hit. Healed back, the 15 are a use and a half: 3 s and 6 stamina. The other 16 hold him for 4 s of swings, so he needs a fifth drink, and he lives.
    /// </summary>
    [Theory]
    [InlineData(false, 48, 30)]
    [InlineData(true, 66, Lasts)]
    public void What_a_drink_cost_him_is_healed_back_in_the_fight_he_is_in(bool back, double killed, double falls)
    {
        var his = new RaceStamina(5, 100, 0, new StaminaCost(36, 0, 9, 40)) { Drinks = new StaminaDrinks(10, 22, 3), Heals = new HealStock(100, 20, 2, 60), HealsBack = back };
        var walk = his.Walk(60, 5, 20, 0, 10, 1, 18);

        Assert.Equal((killed, falls), (Math.Round(walk.KillSeconds, 9), Math.Round(walk.FallsAt, 9)));
    }

    /// <summary>
    /// He left five Tusker Redeemers at 146 of 148 health with 233 uses of 54.1 health and 18 stamina drinks in his pack: over the drinks of 122 s of swings the race had him fall. Played 400 times on such figures, he died on the way
    /// home in 6 and in no fight he stayed in.
    /// </summary>
    [Theory]
    [InlineData(false, true, false)]
    [InlineData(true, false, true)]
    public void He_stays_in_a_long_fight_whose_drinks_his_kits_make_good(bool back, bool lost, bool lives)
    {
        var fight = new LosingRaceInput(146, 3.4, 21, 24.2, RemedyTimes.KitInCombat, RemedyTimes.Lifestone)
        {
            TrendPerSecond = -5.6,
            WayOutBinds = true,
            Attackers = 5,
            AttackersHealth = 1210,
            KillPerSecond = 10.9,
            HealPaid = true,
            Stamina = new RaceStamina(45, 186, 0.3, new StaminaCost(64.2, 1.82, 14, 183) { InPeace = new(5.27, 13.29, 18) })
            {
                Drinks = new StaminaDrinks(18, 36.7, RemedyTimes.Drink(CombatModes.Melee).Whole),
                Heals = new HealStock(233, 54.1, RemedyTimes.KitInCombat, 89),
                HealsBack = back,
            },
        };
        var answer = LosingRace.Decide(in fight);

        Assert.True((lost, lives) == (answer.Lost, answer.LivesToTheEnd), LosingRace.Words(in fight, in answer));
    }

    [Theory] // the part of his heals that kits give, his stamina; how long he lives
    [InlineData(1, 4, 12.5)] // a kit would take the last of it, so he lives on the 50 he has over the hit
    [InlineData(0, 4, Lasts)] // a drink takes none
    [InlineData(0, 1, Lasts)]
    public void Only_a_kit_waits_for_stamina(double kits, double stamina, double lives)
    {
        var his = new RaceStamina(stamina, 100, 0, new StaminaCost(0, 0, 4, 60)) { Heals = new HealStock(30, 20, 2, 40) { KitShare = kits } };

        Assert.Equal(lives, Math.Round(his.Walk(60, 4, 10, 0, 10, 1, 60).LiveSeconds, 3));
    }

    /// <summary>One cast and 20 s of swings leave him 5.5 s with an empty bar, which he lives through at 10 a second from 80 health. A second cast in their place would leave him 25, and a largest hit takes 20.</summary>
    [Fact]
    public void It_counts_no_more_casts_than_he_needs()
    {
        var cost = new StaminaCost(127.5, 0, 10, 25.5) { InPeace = new BlowsInPeace(4, 10, 30), WithStamina = 1 };
        var walk = (new RaceStamina(0, 155, 0, cost) { Spell = new StaminaSpell(BuffStatMods.TransferOf(1273)!.Value, 7, 3) }).Walk(230, 10, 20, 0, 0, 1, 25.5);

        Assert.Equal((1, 28.5, Lasts), (walk.Casts, Math.Round(walk.KillSeconds, 9), walk.FallsAt));
    }

    /// <summary>
    /// A cast takes half his health for 50 stamina, and he is at 50 with 4 a second on him: 2.5 s of swings to the 40 he heals at. From there a use, 20 health in 2 s, holds him for 3 s of swings, and after the last one he has 7.5 s.
    /// </summary>
    [Theory] // the uses he holds, of which none goes while he has no stamina; whether he lives, and when the last falls
    [InlineData(0, false, 25.5)] // 13 s, and it is nearer to it than the 12 of 60 s without the cast
    [InlineData(4, false, 33.5)] // enough for 22 s of swings, and the kill takes 22.5
    [InlineData(5, true, 35.5)]
    [InlineData(10, true, 38.333)] // 5.75 of them: with 5 stamina left the next would take the last of it
    public void His_kits_heal_again_on_the_stamina_a_cast_gives(int uses, bool lives, double killed)
    {
        var cost = new StaminaCost(20, 0, 10, 60) { InPeace = new BlowsInPeace(4, 10, 30), WithStamina = 4 };
        var his = new RaceStamina(0, 155, 0, cost) { Heals = new HealStock(uses, 20, 2, 40), Spell = new StaminaSpell(BuffStatMods.TransferOf(1273)!.Value, 1, 3) };
        var walk = his.Walk(130, 10, 10, 0, 10, 1, 22.5);

        Assert.Equal((1, lives, killed), (walk.Casts, double.IsPositiveInfinity(walk.FallsAt), Math.Round(walk.KillSeconds, 3)));
    }

    /// <summary>
    /// 60 health against 4 a second and a largest hit of 10, for a kill of 60 s of swings. He swings for the 5 s down to the 40 he heals at. A use gives 20 and takes 2 s, in which he loses 8: the other 12 are 3 s of swings.
    /// </summary>
    [Theory] // the uses he holds; when the last falls by the clock, how long he lives, and whether the heals hold him
    [InlineData(0, 60, 12.5, false)]
    [InlineData(1, 62, 17.5, false)]
    [InlineData(10, 80, 62.5, false)]
    [InlineData(15, 90, 87.5, false)]
    [InlineData(16, 92, Lasts, true)] // 48 s of swings on them, and the last 7 on his own health
    [InlineData(30, 96.667, Lasts, true)] // the 55 s he needs, at 5 s of the clock for 3 of swings
    public void His_heals_end_with_the_uses_left(int uses, double killed, double lives, bool holds)
    {
        var his = new RaceStamina(100, 100, 0, new StaminaCost(0, 0, 4, 60)) { Heals = new HealStock(uses, 20, 2, 40) };
        var walk = his.Walk(60, 4, 10, 0, 10, 1, 60);
        var race = LosingRace.Forecast(new LosingRaceInput(60, 4, 10, 10, 2, 0) { Attackers = 1, AttackersHealth = 600, KillPerSecond = 10, HealPaid = true, Stamina = his });

        Assert.Equal((killed, lives), (Math.Round(walk.KillSeconds, 3), Math.Round(walk.LiveSeconds, 3)));
        Assert.Equal((holds, holds), (race.HealHolds, race.OutlastsKills));
    }

    /// <summary>
    /// Two on him, 8 a second between them, and he can fell neither with an empty bar. He swings for the 2.5 s down to the 40 he heals at. From there a second of swings takes 0.67 of a use and 3.17 stamina, by the clock
    /// 1.67 s. A use takes 4 stamina, so with 5 left he uses no more, and lives on what he has over the hit.
    /// </summary>
    [Theory] // his stamina; when it is gone, when the last falls and how long he lives
    [InlineData(20, 19.737, Lasts, 13.487)]
    [InlineData(62, 41.944, Lasts, 35.72)]
    [InlineData(91, Lasts, 56.556, 56.329)] // it lasts, and would not with both of them hitting him to the end
    [InlineData(98, Lasts, 56.667, Lasts)]
    public void What_he_can_not_fell_without_stamina_leaves_him_the_seconds_his_health_lasts(int stamina, double gone, double killed, double lives)
    {
        var walk = new RaceStamina(stamina, 200, 0, new StaminaCost(20, 0, 8, Lasts)) { Heals = new HealStock(100, 20, 1, 40) }.Walk(60, 8, 10, 0, 10, 2, 40);

        Assert.Equal((gone, killed, lives), (Math.Round(walk.GoneAt, 3), Math.Round(walk.KillSeconds, 3), Math.Round(walk.LiveSeconds, 3)));
    }

    /// <summary>With no stock said, a heal goes on for the whole fight and takes no swing from it.</summary>
    [Fact]
    public void A_heal_that_no_stock_ends_holds_to_the_end()
    {
        var walk = new RaceStamina(100, 100, 0, new StaminaCost(0, 0, 4, 60)).Walk(60, 4, 10, 0, 10, 1, 60);

        Assert.Equal((60, Lasts), (walk.KillSeconds, walk.LiveSeconds));
    }

    [Theory] // the damage a second, his stamina; how long he lives with 30 uses, where one that gives 20 takes 2 s and 4 stamina
    [InlineData(4, 100, Lasts)]
    [InlineData(10, 100, 5)] // as much as they take in its seconds: it holds nothing
    [InlineData(12, 100, 4.167)] // less
    [InlineData(4, 10, 18.75)] // it pays for 1.25 uses, to 11.25 s, and the next would take the last of it: the 30 over the hit last 7.5 s more
    public void A_use_is_worth_what_it_gives_over_what_its_seconds_take(double incoming, double stamina, double lives)
    {
        var his = new RaceStamina(stamina, 100, 0, new StaminaCost(0, 0, 4, 60)) { Heals = new HealStock(30, 20, 2, 40) };

        Assert.Equal(lives, Math.Round(his.Walk(60, incoming, 10, 0, 10, 1, 60).LiveSeconds, 3));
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
