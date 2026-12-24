using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>
/// M6 rest dance (docs/session.md section 211): the rest point's choice by spells or the rest (<see cref="PullRestSpells"/>, pure), and the rest's stamina target (<see cref="PullRestRule.Decide"/>). The high book's numbers are run 15's
/// (<c>cache/m6/sprint/run15/step3-levelup.log</c> 12:59:40 to 13:00:24 UTC: Qwinnie at level 73, mana 111 of 417 under the policy's 33% line of 138, stamina 324 of 400; the stretch lying 4.25 stamina a second, the rest 0.49 mana a second;
/// Meditative Trance and Robustification 3.22 s each, first try) with Mana Conversion 285 (<c>tools\fight-sim.ps1 matchup 11540 --her Qwinnie</c>); the transfer and boost rows are ACE's (<see cref="BuffStatMods"/>), the costs the Mana
/// Conversion model's. The low book's are r3d's at level 10 (stamina 50, no Mana Conversion, PullRestRuleTests).
/// </summary>
public sealed class PullRestSpellsTests
{
    private const uint MeditativeTrance = 2345;
    private const uint Robustification = 2083;
    private const uint StaminaToManaI = 1676;
    private const uint RevitalizeSelfI = 1177;

    /// <summary>A press of <paramref name="id"/> from <paramref name="stamina"/> as the fight reads it: ACE's transfer cut at the missing mana, less the expected cost at its base mana and power.</summary>
    private static PressMeans Press(uint id, uint baseMana, uint power, uint stamina, uint mana, uint manaMax, uint conversion, double seconds)
    {
        BuffStatMods.Transfer(BuffStatMods.TransferOf(id)!.Value, stamina, manaMax - mana, out var taken, out var given);
        return new PressMeans(given - Math.Min(ManaConversionModel.ExpectedCost(baseMana, power, conversion), mana), taken, seconds);
    }

    /// <summary>Revitalize Self <paramref name="id"/> as the fight reads it: its boost row's mean and top roll, its expected cost.</summary>
    private static RefillMeans Refill(uint id, uint baseMana, uint power, uint conversion, double seconds)
    {
        var row = BuffStatMods.BoostOf(id)!.Value;
        return new RefillMeans((row.Boost + row.Max) / 2.0, (uint)row.Max, ManaConversionModel.ExpectedCost(baseMana, power, conversion), seconds);
    }

    /// <summary>Run 15 at 12:59:40 UTC: the rest that lay twice. The bases and powers are the SpellTable's (VII: 70 mana, power 300).</summary>
    private static PullRestSpellInput Live(uint mana = 111, uint stamina = 324, uint need = 138) => new()
    {
        Mana = mana,
        ManaMax = 417,
        Stamina = stamina,
        StaminaMax = 400,
        ManaNeed = need,
        Now = Press(MeditativeTrance, 70, 300, stamina, mana, 417, 285, 3.22),
        AtShare = Press(MeditativeTrance, 70, 300, Math.Max(stamina, 360), mana, 417, 285, 3.22),
        Refill = Refill(Robustification, 70, 300, 285, 3.22),
        RefillNow = Refill(Robustification, 70, 300, 285, 3.22),
        RestStaminaPerSecond = 4.25,
        RestManaPerSecond = 0.49,
        PressShare = PullRestRule.PressStaminaShare,
    };

    [Fact]
    public void Run_15s_rest_at_level_73_is_a_press_now_and_not_a_lie_down()
    {
        var f = Live();
        Assert.True(f.Now.Net >= 138 - 111, $"the press from 324 stamina covers the 27 short: {f.Now.Net}");

        var d = PullRestSpells.Decide(in f);

        Assert.Equal(PullRestSpellMove.Press, d.Move);
        Assert.Equal(PullRestSpells.PressCovers, d.Why);
        Assert.Equal(36u, d.WaitFor); // 360, the share of 400, less 324: what the rest lay 8.9 s for
        Assert.Equal((36 / 4.25) + 3.22, d.RestSeconds, 3);
        Assert.Equal(3.22 + (36 / (150 / 3.22)), d.SpellSeconds, 3); // the press now, and the 36 given back by Robustification's 150 a cast
        Assert.Equal(27 / 0.49, d.RegenSeconds, 3);
        Assert.True(d.SpellSeconds < d.RestSeconds);
    }

    [Fact]
    public void A_health_rest_short_of_the_heal_itself_presses_for_its_price()
    {
        var d = PullRestSpells.Decide(Live(mana: 61, stamina: 318, need: 70));

        Assert.Equal(PullRestSpellMove.Press, d.Move);
        Assert.Equal(PullRestSpells.PressCovers, d.Why);
    }

    [Fact]
    public void At_the_need_nothing_is_cast()
    {
        var d = PullRestSpells.Decide(Live(mana: 138));

        Assert.Equal(PullRestSpellMove.None, d.Move);
        Assert.Equal(PullRestSpells.AtTheNeed, d.Why);
    }

    /// <summary>r3d at level 10: mana 57 of 133, stamina 40 of 50, Stamina to Mana I alone and no Mana Conversion (the press costs its whole base 10).</summary>
    private static PullRestSpellInput LowBook(RefillMeans refill = default) => new()
    {
        Mana = 57,
        ManaMax = 133,
        Stamina = 40,
        StaminaMax = 50,
        ManaNeed = 120,
        Now = Press(StaminaToManaI, 10, 1, 40, 57, 133, 0, 1.74),
        AtShare = Press(StaminaToManaI, 10, 1, 45, 57, 133, 0, 1.74),
        Refill = refill,
        RefillNow = refill,
        RestStaminaPerSecond = VitalsPolicy.StaminaAtOne, // standing in peace
        RestManaPerSecond = PullRestRule.SeedManaPerSecond,
        PressShare = PullRestRule.PressStaminaShare,
    };

    [Fact]
    public void One_ready_conversion_restores_the_pull_floor_even_when_a_refill_would_overflow()
    {
        // Tusker Armory, 09:43:51 UTC. A full-price heal would leave 85. Reuse the measured conversion as a lower bound.
        var f = new PullRestSpellInput
        {
            Mana = 85, ManaMax = 407, ManaNeed = 94,
            Stamina = 402, StaminaMax = 402, PressShare = PullRestRule.PressStaminaShare,
            Now = new(234.3, 144, 4.13), AtShare = new(234.3, 144, 4.13),
            RestStaminaPerSecond = 1.29, RestManaPerSecond = 0.25,
        };

        var d = PullRestSpells.Decide(f);
        Assert.Equal(PullRestSpellMove.Press, d.Move);
        Assert.Equal(f.Now.Seconds, d.SpellSeconds);
        Assert.Equal(36, d.RegenSeconds);
        Assert.Equal(PullRestSpellMove.Press, PullRestSpells.Decide(f with { StaminaFloor = 258 }).Move);
        Assert.Equal(PullRestSpellMove.None, PullRestSpells.Decide(f with { StaminaFloor = 259 }).Move);
        Assert.Equal(PullRestSpellMove.None, PullRestSpells.Decide(f with { Now = new(8, 144, 4.13) }).Move);
        Assert.Equal(PullRestSpellMove.Press, PullRestSpells.Decide(f with { Stamina = 330 }).Move);
    }

    [Fact]
    public void Candidate_two_uses_one_safe_conversion_below_the_share_when_no_refill_is_available()
    {
        // Candidate 2's one-window.log at 14:07:53 UTC in Tusker Armory.
        var f = new PullRestSpellInput
        {
            Mana = 132, ManaMax = 385, ManaNeed = 151,
            Stamina = 324, StaminaMax = 370, PressShare = PullRestRule.PressStaminaShare,
            Now = new(231.8, 144, 3.38), AtShare = new(231.8, 145, 3.38),
            RestStaminaPerSecond = 1.29, RestManaPerSecond = 0.25,
        };

        var d = PullRestSpells.Decide(f with { StaminaTarget = 180 });
        Assert.Equal(PullRestSpellMove.Press, d.Move);
        Assert.Equal(PullRestSpells.SinglePress, d.Why);
        Assert.Equal(9u, d.WaitFor);
        Assert.Equal(3.38, d.SpellSeconds);
        Assert.Equal(76, d.RegenSeconds);
        Assert.True(d.SpellSeconds < d.RestSeconds);

        Assert.Equal(PullRestSpellMove.None, PullRestSpells.Decide(f with { StaminaTarget = 181 }).Move);
        Assert.Equal(PullRestSpellMove.None, PullRestSpells.Decide(f with { StaminaFloor = 181 }).Move);
        Assert.Equal(PullRestSpellMove.None, PullRestSpells.Decide(f with { Now = f.Now with { Net = 18 } }).Move);
        Assert.Equal(PullRestSpellMove.None, PullRestSpells.Decide(f with { Now = f.Now with { Seconds = double.NaN } }).Move);
        Assert.Equal(PullRestSpellMove.None, PullRestSpells.Decide(f with { RestManaPerSecond = 10 }).Move);
        Assert.Equal(PullRestSpellMove.None, PullRestSpells.Decide(f with { Now = f.Now with { Seconds = 11 } }).Move);
    }

    [Fact]
    public void A_low_book_with_no_Revitalize_Self_rests_as_before()
    {
        var d = PullRestSpells.Decide(LowBook());

        Assert.Equal(PullRestSpellMove.None, d.Move);
        Assert.Equal(PullRestSpells.NoRefill, d.Why);
        Assert.Equal(5u, d.WaitFor); // 45, the share of 50, less 40
    }

    [Fact]
    public void A_Revitalize_Self_that_costs_more_than_its_stamina_presses_for_is_no_means()
    {
        // Revitalize Self I at no Mana Conversion: 15 mana for a mean of 25 stamina, which Stamina to Mana I from the 45 share of a 50 bar presses for 25 x 10 / 22 = 11.4
        var refill = Refill(RevitalizeSelfI, 15, 1, 0, 1.74);
        var f = LowBook(refill);
        Assert.True(PullRestSpells.WorthAPoint(in f) * refill.Mean < refill.Cost);

        var d = PullRestSpells.Decide(in f);

        Assert.Equal(PullRestSpellMove.None, d.Move);
        Assert.Equal(PullRestSpells.RefillDoesNotPay, d.Why);
    }

    [Fact]
    public void With_no_press_landing_now_or_at_the_share_the_rest_regenerates_the_mana()
    {
        var f = Live() with { Now = default, AtShare = default }; // the dance set aside, or no level lands on the mana held

        var d = PullRestSpells.Decide(in f);

        Assert.Equal(PullRestSpellMove.None, d.Move);
        Assert.Equal(PullRestSpells.NoPress, d.Why);
    }

    [Fact]
    public void A_Revitalize_Self_no_faster_than_lying_is_no_means()
    {
        var f = Live() with { RestStaminaPerSecond = 150 / 3.22 };

        var d = PullRestSpells.Decide(in f);

        Assert.Equal(PullRestSpellMove.None, d.Move);
        Assert.Equal(PullRestSpells.RefillNoFaster, d.Why);
    }

    [Fact]
    public void Revitalize_Self_with_its_seconds_not_known_is_a_loud_todo_and_the_rest_stands()
    {
        var f = Live() with { Refill = Live().Refill with { Seconds = double.NaN } };

        var d = PullRestSpells.Decide(in f);

        Assert.Equal(PullRestSpellMove.None, d.Move);
        Assert.StartsWith("TODO(m6-rest-dance-seconds)", d.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void The_grounds_stamina_line_is_never_crossed_the_full_bar_keeps_its_lying_recharge()
    {
        var f = Live() with { StaminaFloor = 400 }; // M6 7 AN's bar at 100%: any press takes her under it

        var d = PullRestSpells.Decide(in f);

        Assert.Equal(PullRestSpellMove.None, d.Move);
        Assert.Equal(PullRestSpells.NoMoveKeepsFloor, d.Why);
    }

    [Fact]
    public void A_press_short_of_the_need_with_room_for_a_whole_roll_is_Revitalize_Self_first()
    {
        // stamina 100 of 400: the press gives 88 (50 drained, times 1.75) less its cost, short of the 300; Robustification's top roll 200 fits the 300 missing
        var f = Live(mana: 50, stamina: 100, need: 350);
        Assert.True(f.Now.Net > 0 && f.Now.Net < 300);

        var d = PullRestSpells.Decide(in f);

        Assert.Equal(PullRestSpellMove.Revitalize, d.Move);
        Assert.Equal(PullRestSpells.RefillFirst, d.Why);
        Assert.Equal(3.22 + 3.22, d.SpellSeconds, 3);
    }

    [Fact]
    public void A_press_short_of_the_need_with_no_room_for_a_whole_roll_is_the_press_now()
    {
        // stamina 300 of 400: 100 missing, under Robustification's top roll 200 (the refill's no-overheal check)
        var f = Live(mana: 20, stamina: 300, need: 417);

        var d = PullRestSpells.Decide(in f);

        Assert.Equal(PullRestSpellMove.Press, d.Move);
        Assert.Equal(PullRestSpells.PressShort, d.Why);
    }

    [Fact]
    public void A_rest_on_a_ground_with_no_stamina_line_holds_no_stamina_target()
    {
        // The policy's pull rule of run 15 (mana 33%, health 66%, stamina none, no bar, to the lines): the rest began at stamina 324 and its own press took it to 190.
        var policy = new GroundPullRest(33, 66, 66, 25, StaminaPercent: 0, FullPercent: 0, ToFloors: true);
        var plan = PullRestRule.Decide(new PullRestInput(111, 417, 244, 264, policy, 0.49, 324, 400));

        Assert.True(plan.Wanted);
        Assert.Equal(138u, plan.ManaTarget);
        Assert.Equal(0u, plan.StaminaTarget);
        Assert.True(190 >= plan.StaminaTarget, "the stamina the rest's press left holds nothing");
    }

    [Fact]
    public void A_stamina_line_targets_its_own_share_and_not_the_stamina_she_began_with()
    {
        var bar = GroundCatalog.Get("tusker-burrow").PullRest!; // the full bar: the line is the whole bar
        Assert.Equal(100u, PullRestRule.Decide(new PullRestInput(40, 100, 100, 100, bar, 0.25, 60, 100)).StaminaTarget);
    }
}
