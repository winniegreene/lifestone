using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Xunit;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>Her mana back at rest (docs/rating.md, "Her rest"), on the synthetic sheet with ACE's rows of Stamina to Mana Self VI and Revitalize Self VI. The sheet's own numbers are no game facts.</summary>
public sealed class RestManaTests
{
    private static readonly TransferRow PressVi = BuffStatMods.StaminaToMana[5]; // half the stamina held, given back one and a half times
    private static readonly BoostRow RevitalizeVi = BuffStatMods.Revitalize[5]; // 80 to 160

    private static HerSheet Dancer(double staminaRegen = 0, bool revitalize = true) => RatingFixtures.Synthetic() with
    {
        StaminaMax = 300,
        ManaConversion = 0, // untrained: every cast costs its base
        StaminaRegen = staminaRegen,
        Presses = [new FillLevel(0, 6, 60, 250, 3.0, PressVi)],
        Revitalizes = revitalize ? [new BoostLevel(0, 6, 70, 250, 3.0, RevitalizeVi)] : [],
    };

    /// <summary>
    /// The dance settles where one Revitalize puts back what one press takes: its mean 120 is half of 240 stamina. A press from 240 takes 120 and gives 180; the Revitalize after it finds 180 missing, which its top roll of
    /// 160 fits; the press after that finds 60 missing, which it does not. A round is 180 less the two casts' 60 and 70, in their 6 seconds.
    /// </summary>
    [Fact]
    public void The_dance_settles_at_the_round_the_client_s_rules_play()
    {
        var her = Dancer();
        Assert.Equal((0.5f, -0.5f, 80, 160), (PressVi.Proportion, PressVi.LossPercent, RevitalizeVi.Boost, RevitalizeVi.Max));
        var rest = her.Rest;
        Assert.Equal((180 - 60 - 70) / 6.0, rest.PressesPerSecond, 6);
        Assert.Equal(her.ManaRegen + rest.PressesPerSecond, her.RestManaPerSecond, 12);
        Assert.Equal(rest.Presses, rest.Revitalizes);
    }

    [Fact]
    public void The_client_loop_s_seconds_are_on_every_cast_and_a_copy_is_worked_out_again()
    {
        var her = Dancer();
        var slower = her with { LoopSeconds = 1.0 };
        Assert.Equal((180 - 60 - 70) / 8.0, slower.Rest.PressesPerSecond, 6);
        Assert.Equal((180 - 60 - 70) / 6.0, her.Rest.PressesPerSecond, 6);
    }

    /// <summary>With no Revitalize Self the presses are fed by her stamina's regeneration alone; with it, the regeneration is stamina no Revitalize has to give.</summary>
    [Fact]
    public void Her_stamina_s_regeneration_feeds_the_presses()
    {
        var alone = Dancer(staminaRegen: 0.6, revitalize: false).Rest;
        var both = Dancer(staminaRegen: 0.6).Rest;
        var none = Dancer(staminaRegen: 0, revitalize: false).Rest;
        Assert.Equal(0, alone.Revitalizes);
        Assert.InRange(alone.PressesPerSecond, 0.01, Dancer().Rest.PressesPerSecond);
        Assert.True(both.PressesPerSecond > Dancer().Rest.PressesPerSecond);
        Assert.Equal(0, none.PressesPerSecond); // the bar runs down and nothing fills it
    }

    [Fact]
    public void With_no_press_her_rest_is_her_regeneration()
    {
        var her = RatingFixtures.Synthetic();
        Assert.Equal((her.ManaRegen, 0.0, 0), (her.Rest.PerSecond, her.Rest.PressesPerSecond, her.Rest.Presses));
    }
}
