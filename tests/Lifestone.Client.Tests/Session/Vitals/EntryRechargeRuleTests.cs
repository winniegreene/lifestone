using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>
/// The recharge's choice at a door and before a hostile drop (<see cref="RechargeRule"/>, pure). She never sits or lies down to recharge (the owner, 2026-11-23): every choice is a spell, a drink or going on. The numbers are the live
/// case's of 2026-11-13 19:36 UTC at the Tusker Barracks' front (mana 81 of 362, stamina 210 of 252), the transfer rows ACE's (<see cref="BuffStatMods.StaminaToMana"/>), the cast seconds the ladder's, and Revitalize Self VI's mean and
/// base mana the world database's and the SpellTable's (<see cref="BuffStatMods.Revitalize"/>, <see cref="BuffStatMods.RevitalizeBaseMana"/>). Mana Conversion is 0, so every cost is the spell's whole base.
/// </summary>
public sealed class EntryRechargeRuleTests
{
    /// <summary>Revitalize Self VI (1182): its index in the line, its mean of ACE's roll in [80, 160], and its base mana (the most it costs, the whole cost at Mana Conversion 0).</summary>
    private const int RevitalizeSix = 5;

    /// <summary>Stamina to Mana Self I and VI as the rule reads them: base mana 10 and 60, the ladder's seconds 1.74 and 3.78.</summary>
    private static readonly FillLevel[] Presses =
    [
        new(0, 1, 10, 50, 1.74, BuffStatMods.StaminaToMana[0]),
        new(5, 6, 60, 250, 3.78, BuffStatMods.StaminaToMana[5]),
    ];

    private static uint RevitalizeSixMana => BuffStatMods.RevitalizeBaseMana[RevitalizeSix];

    private static RechargeFacts Live() => new()
    {
        Mana = 81,
        ManaMax = 362,
        Stamina = 210,
        StaminaMax = 252,
        ManaTarget = 362,
        StaminaTarget = 252,
        ManaFloor = RechargeRule.FloorOf(60, 60, Presses), // Flame Bolt VI, Heal Self VI and the cheapest press
        Presses = Presses,
        DrinkSeconds = RechargeRule.DrinkSeconds,
        RevitalizeIndex = -1,
    };

    /// <summary>The live facts with Revitalize Self VI in her book.</summary>
    private static RechargeFacts WithRevitalize() => Live() with
    {
        RevitalizeIndex = RevitalizeSix,
        RevitalizeBoost = StaminaDance.RevitalizeMean(VitalsMeans.RevitalizeSelf[RevitalizeSix]),
        RevitalizeMana = RevitalizeSixMana,
        RevitalizeCost = RevitalizeSixMana,
    };

    [Fact]
    public void The_floor_is_the_bolt_the_heal_and_the_cheapest_press_at_their_base_mana()
    {
        Assert.Equal(130u, RechargeRule.FloorOf(60, 60, Presses));
        Assert.Equal(60u, RechargeRule.FloorOf(60, 0, []));
    }

    [Fact]
    public void Revitalize_Self_VI_restores_120_on_average_from_the_world_databases_row()
    {
        Assert.Equal(1182u, VitalsMeans.RevitalizeSelf[RevitalizeSix]); // SELECT id, name, boost, boost_variance FROM ace_world.spell WHERE id = 1182: Revitalize Self VI, 80, 80
        Assert.Equal(120, StaminaDance.RevitalizeMean(1182));
        Assert.Equal(150, StaminaDance.RevitalizeMean(2083)); // Robustification: 100, 100
    }

    /// <summary>The move set holds spells, drinks, going on and the rest, which only the rest policy's lie-down opens (the owner's ruling amended 2026-11-24; RestPolicyTests covers it).</summary>
    [Fact]
    public void The_rules_only_rest_is_the_rest_policys()
    {
        Assert.Equal(new[] { "Done", "Press", "Drink", "Revitalize", "StaminaDrink", "GoOn", "Rest" }, Enum.GetNames<RechargeMove>());
        var f = Live() with { Mana = 0, Presses = ReadOnlyMemory<FillLevel>.Empty, DrinkBoost = 0, RevitalizeIndex = -1, MayRest = false };
        Assert.Equal(RechargeMove.GoOn, RechargeRule.Decide(in f).Move);
    }

    /// <summary>The live case: under the floor the press goes at once from the 210 of 252 she has.</summary>
    [Fact]
    public void Under_the_floor_the_press_goes_at_once_from_the_stamina_she_has()
    {
        var f = Live();
        var choice = RechargeRule.Decide(in f);
        Assert.Equal(RechargeMove.Press, choice.Move);
        Assert.Equal(5, choice.Index); // level VI: 105 stamina for 158 mana less its 60, the fewest seconds a point
        Assert.Equal("under the floor: the press at once from the stamina she has", choice.Why);
        Assert.StartsWith("recharge policy: press level 6 (under the floor", RechargeRule.Line(in f, in choice), StringComparison.Ordinal);
    }

    /// <summary>
    /// The table over her bars: mana full (362), three-quarters (272) and under the floor (81); stamina full (252), three-quarters (189) and low (10); the stamina's need the ground's bar (252) or none (0, the vitals policy's). The
    /// choice is a spell, a drink or going on, each named; never a rest, and a stamina within one cast or one drink of its need is gone on with.
    /// </summary>
    [Theory]
    // mana full
    [InlineData(362u, 252u, 252u, 0u, 0u, false, RechargeMove.Done)]
    [InlineData(362u, 189u, 0u, 0u, 0u, false, RechargeMove.Done)] // no need: no top-off (sprint 18's door, 19:26:30 UTC)
    [InlineData(362u, 189u, 252u, 0u, 0u, false, RechargeMove.GoOn)] // 63 short: Revitalize Self VI's 120 does not fit whole, no drink
    [InlineData(362u, 189u, 252u, 0u, 25u, false, RechargeMove.StaminaDrink)] // a Stamina Potion's 25 fits
    [InlineData(362u, 10u, 252u, 0u, 0u, false, RechargeMove.Revitalize)] // 242 short: Revitalize Self VI fits whole
    [InlineData(362u, 10u, 0u, 0u, 0u, false, RechargeMove.Done)]

    // mana three-quarters
    [InlineData(272u, 252u, 252u, 0u, 0u, false, RechargeMove.Press)]
    [InlineData(272u, 189u, 0u, 0u, 0u, false, RechargeMove.Press)]
    [InlineData(272u, 10u, 252u, 0u, 0u, false, RechargeMove.GoOn)] // no press nets from 10; the press after Revitalize Self VI nets 38, not over its 70
    [InlineData(272u, 10u, 252u, 0u, 0u, true, RechargeMove.Revitalize)] // the same at an expected cost of 20: the round pays
    [InlineData(272u, 10u, 252u, 50u, 0u, false, RechargeMove.GoOn)] // over the floor and no potion line: the drinks are the reserve

    // mana under the floor
    [InlineData(81u, 252u, 252u, 0u, 0u, false, RechargeMove.Press)]
    [InlineData(81u, 189u, 0u, 0u, 0u, false, RechargeMove.Press)]
    [InlineData(81u, 10u, 252u, 0u, 0u, false, RechargeMove.GoOn)]
    [InlineData(81u, 10u, 252u, 50u, 0u, false, RechargeMove.Drink)]
    [InlineData(81u, 10u, 252u, 0u, 25u, true, RechargeMove.Revitalize)] // mana first: the stamina drink waits for the mana's fill
    public void Every_bar_state_picks_a_spell_a_drink_or_going_on_never_a_rest(uint mana, uint stamina, uint need, uint drink, uint staminaDrink, bool roundPays, RechargeMove expected)
    {
        var f = WithRevitalize() with
        {
            Mana = mana,
            Stamina = stamina,
            StaminaTarget = need,
            DrinkBoost = drink,
            StaminaDrinkBoost = staminaDrink,
            RevitalizeCost = roundPays ? 20 : RevitalizeSixMana,
        };
        var choice = RechargeRule.Decide(in f);
        var line = RechargeRule.Line(in f, in choice);

        Assert.True(expected == choice.Move, line);
        Assert.DoesNotContain(" rest", line, StringComparison.Ordinal);
        Assert.DoesNotContain("lie", line, StringComparison.Ordinal);
        Assert.True(expected is RechargeMove.Press or RechargeMove.Revitalize ? choice.Index >= 0 : choice.Index == -1, line);
    }

    /// <summary>Sprint 18's door (cache/m6/sprint/run18/step3-levelup.log 19:26:30 UTC): full mana, stamina 301 of 401. Under the vitals policy the fight needs no stamina, so she enters; held to the old full bar she still never lies down.</summary>
    [Fact]
    public void Sprint_18s_door_full_mana_and_three_quarters_stamina_is_no_reason_to_stop()
    {
        var f = new RechargeFacts
        {
            Mana = 417,
            ManaMax = 417,
            Stamina = 301,
            StaminaMax = 401,
            ManaTarget = 417,
            StaminaTarget = 0,
            ManaFloor = 125,
            Presses = Presses,
            DrinkSeconds = RechargeRule.DrinkSeconds,
            RevitalizeIndex = 6,
            RevitalizeBoost = StaminaDance.RevitalizeMean(2083),
        };

        Assert.Equal(RechargeMove.Done, RechargeRule.Decide(in f).Move);
        var bar = f with { StaminaTarget = 401 };
        var choice = RechargeRule.Decide(in bar);
        Assert.Equal(RechargeMove.GoOn, choice.Move); // 100 short: Robustification's 150 does not fit whole, and no potion is held
        Assert.Equal("the stamina under its need, but no Revitalize Self or Stamina Potion she has fits whole: she goes on", choice.Why);
    }

    /// <summary>A drink goes under the ground's potion line when it is the fewest seconds a point; never over the line, and never one that would overflow.</summary>
    [Fact]
    public void A_drink_goes_under_the_potion_line_and_never_over_it_or_overflowing()
    {
        var f = Live() with { Mana = 200, ManaTarget = 272, StaminaTarget = 38, Presses = ReadOnlyMemory<FillLevel>.Empty, DrinkBoost = 50, DrinkLine = 272 };
        Assert.Equal(RechargeMove.Drink, RechargeRule.Decide(in f).Move);
        Assert.Equal(RechargeMove.GoOn, RechargeRule.Decide(f with { ManaTarget = 362, Mana = 280 }).Move); // over the line: the drinks are the reserve
        Assert.Equal(RechargeMove.GoOn, RechargeRule.Decide(f with { ManaTarget = 362, Mana = 340, DrinkLine = 362 }).Move); // 22 missing: a drink of 50 would overflow

        // under the floor with little stamina, the drink's 50 in 2.5 s beats a press's few points: the fewest seconds a point
        var low = Live() with { Stamina = 40, DrinkBoost = 50 };
        var under = RechargeRule.Decide(in low);
        Assert.Equal(RechargeMove.Drink, under.Move);
        Assert.Equal("under the floor: the drink, fewer seconds a point than any press", under.Why);
    }

    /// <summary>At the targets she goes on; under the floor with no press that nets, no drink and no Revitalize Self, she goes on by name.</summary>
    [Fact]
    public void At_the_targets_it_is_done_and_with_no_fill_under_the_floor_she_goes_on_by_name()
    {
        var full = Live() with { Mana = 362, Stamina = 252 };
        Assert.Equal(RechargeMove.Done, RechargeRule.Decide(in full).Move);
        var none = Live() with { Presses = ReadOnlyMemory<FillLevel>.Empty };
        var choice = RechargeRule.Decide(in none);
        Assert.Equal(RechargeMove.GoOn, choice.Move);
        Assert.Equal("under the floor, and no press nets, no drink fits and no Revitalize Self feeds a press: she goes on", choice.Why);
        Assert.StartsWith("recharge policy: go on (under the floor", RechargeRule.Line(in none, in choice), StringComparison.Ordinal);
    }
}
