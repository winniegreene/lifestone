using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>The kits and the drinks that heal a man who casts nothing in the field.</summary>
public sealed class FieldHealTests
{
    private const string Category = "field";

    private static readonly Remedy Handy = new(FieldHealRig.Kit, "Handy Healing Kit", true, Remedies.Health, 50, 1, 20);
    private static readonly Remedy Potion = new(FieldHealRig.Drink, "Potion of Healing", false, Remedies.Health, 25, 1, 3);
    private static readonly Remedy Draught = new(FieldHealRig.SmallDrink, "Health Draught", false, Remedies.Health, 10, 1, 2);
    private static readonly Remedy Tonic = new(FieldHealRig.Tonic, "Stamina Tonic", false, Remedies.Stamina, 60, 1, 2);

    private static IncomingRead Hits(double perSecond, double biggest, double every = 2, double since = 0) => new(perSecond, biggest, every, since, 5, true);

    private static FieldHealInput At(uint health, uint max, IncomingRead read, uint stamina = 60, int healing = 86, int mode = CombatModes.Melee) => new(health, max, stamina, healing, false, mode, read);

    [Theory]
    [InlineData("both, and he lives through the kit", 20u, 60u, 60u, 1.0, 5.0, "Handy Healing Kit", HealthDrinkCall.HealFirst)]
    [InlineData("both, and the next hit kills", 5u, 60u, 60u, 1.0, 5.0, "Potion of Healing", HealthDrinkCall.NextHitKills)]
    [InlineData("both, and the hits outrun the kit", 11u, 60u, 60u, 5.0, 5.0, "Potion of Healing", HealthDrinkCall.Desperate)]
    [InlineData("both, and no stamina is left for the kit", 20u, 60u, 0u, 1.0, 5.0, "Potion of Healing", HealthDrinkCall.NoHealPaid)]
    public void The_kit_goes_first_and_the_drinks_are_kept_for_what_it_can_not_do(string what, uint health, uint max, uint stamina, double perSecond, double biggest, string use, HealthDrinkCall call)
    {
        var pick = FieldHeal.Choose([Draught, Handy, Potion], At(health, max, Hits(perSecond, biggest), stamina));
        Assert.True(use == pick.Use?.Name && call == pick.Call, $"{what}: {pick.Use?.Name}, {pick.Words}");
    }

    /// <summary>
    /// With 7 stamina this kit gives back 29.5 of the 40 he misses, and ACE takes a fifth of that from it (<c>Healer.GetHealAmount</c>). With 6 it gives 27.1 and leaves him 0.6. Under attack he uses none that leaves him less than a point: at 0
    /// every attack lands. The better kit takes 7.9 of 8.
    /// </summary>
    [Theory] // his stamina, whether he is under attack, what he holds; what he uses
    [InlineData(7u, true, false, false, "Handy Healing Kit")]
    [InlineData(6u, true, false, false, null)]
    [InlineData(6u, false, false, false, "Handy Healing Kit")]
    [InlineData(6u, true, true, false, "Potion of Healing")]
    [InlineData(60u, true, false, true, "Excellent Healing Kit")]
    [InlineData(8u, true, false, true, "Handy Healing Kit")]
    public void Under_attack_no_kit_takes_the_last_of_his_stamina(uint stamina, bool attacked, bool drink, bool better, string? use)
    {
        List<Remedy> held = [Handy];
        held.AddRange(drink ? [Potion] : []);
        held.AddRange(better ? [new Remedy(0x80000C02, "Excellent Healing Kit", true, Remedies.Health, 100, 2, 20)] : []);
        var pick = FieldHeal.Choose(held, At(20, 60, Hits(1, 5), stamina) with { KeepsStamina = attacked });
        Assert.True(use == pick.Use?.Name, pick.Words);
        Assert.Equal(pick.StaminaShort, pick.Words.EndsWith("a kit would take the last of his stamina, and his defence with it", StringComparison.Ordinal));
        Assert.Equal(use is null or "Potion of Healing", pick.StaminaShort);
    }

    /// <summary>
    /// With 6 stamina this kit takes the last of it. A drink of stamina goes before it and before a drink of health, unless the hits outrun its motion of 2.7 s. The two together then count as the heal.
    /// </summary>
    [Theory] // his stamina, the damage a second, whether he is under attack, whether he holds the kit and the drink of health; what he uses
    [InlineData(6u, 1, true, true, true, "Stamina Tonic")]
    [InlineData(6u, 1, true, true, false, "Stamina Tonic")]
    [InlineData(0u, 1, true, true, true, "Stamina Tonic")]
    [InlineData(6u, 8, true, true, true, "Potion of Healing")]
    [InlineData(6u, 8, true, true, false, null)]
    [InlineData(6u, 1, false, true, true, "Handy Healing Kit")]
    [InlineData(60u, 1, true, true, true, "Handy Healing Kit")]
    [InlineData(0u, 1, true, false, true, "Potion of Healing")]
    public void A_drink_of_stamina_goes_before_the_kit_that_waits_for_it(uint stamina, double perSecond, bool attacked, bool kit, bool drink, string? use)
    {
        List<Remedy> held = [.. kit ? new[] { Handy } : [], .. drink ? new[] { Potion } : []];
        var pick = FieldHeal.Choose(held, At(20, 60, Hits(perSecond, 5), stamina) with { KeepsStamina = attacked }, Tonic);

        Assert.True(use == pick.Use?.Name, pick.Words);
        Assert.Equal(use == "Stamina Tonic", pick.StaminaFirst);
        if (pick.StaminaFirst)
        {
            var rested = FieldHeal.Kit(Handy, At(20, 60, Hits(perSecond, 5)));
            Assert.Equal((rested.Heal, rested.CastSeconds + RemedyTimes.Drink(CombatModes.Melee).Whole), (pick.Kit.Heal, pick.Kit.CastSeconds));
            Assert.EndsWith("so a drink of stamina goes before it", pick.Words, StringComparison.Ordinal);
        }

        var worth = pick.Use is null ? default : pick.StaminaFirst || pick.Use.Value.IsKit ? pick.Kit : pick.Drink; // what the race counts: the kit that comes after the drink of stamina, not that drink
        Assert.Equal(pick.Use is null ? (0, 0, false) : (HealPick.Sustained(in worth), worth.CastSeconds, true), AutopilotVitalsGuard.Priced(in pick));
        Assert.False(FieldHeal.Choose(held, At(20, 60, Hits(perSecond, 5), stamina) with { KeepsStamina = attacked, KitFloor = 1.01 }, Tonic).StaminaFirst); // for a kit that fails too often it is not drunk
    }

    [Fact]
    public void With_one_kind_held_it_is_that_one_and_with_neither_it_is_nothing()
    {
        var hurt = At(20, 60, Hits(1, 5));
        Assert.Equal((Handy.Guid, HealthDrinkCall.NoneHeld), (FieldHeal.Choose([Handy], hurt).Use!.Value.Guid, FieldHeal.Choose([Handy], hurt).Call));
        Assert.Equal((Potion.Guid, HealthDrinkCall.NoHealPaid), (FieldHeal.Choose([Potion], hurt).Use!.Value.Guid, FieldHeal.Choose([Potion], hurt).Call));
        Assert.Null(FieldHeal.Choose([], hurt).Use);
        Assert.Null(FieldHeal.Choose([Handy, Potion], At(60, 60, Hits(1, 5))).Use); // nothing is missing
    }

    /// <summary>Between two states a kit under the chance wanted leaves the turn to a drink, and goes all the same with none held; under the floor it does not go. ACE's chance here: 86 in Healing and a boost of 50, trained, against the health missing.</summary>
    [Theory]
    [InlineData(10u, true, "Handy Healing Kit")] // 98 %
    [InlineData(75u, true, "Potion of Healing")] // 50 %
    [InlineData(75u, false, "Handy Healing Kit")]
    [InlineData(100u, false, null)] // 18 %
    public void A_kit_of_little_chance_is_kept_out_of_a_fight(uint missing, bool drink, string? use)
    {
        var calm = At(90, 90 + missing, default, mode: CombatModes.NonCombat) with { KitChance = 0.7, KitFloor = 0.3 };
        var pick = FieldHeal.Choose(drink ? [Handy, Potion] : [Handy], calm);
        Assert.True(use == pick.Use?.Name, pick.Words);
        Assert.Equal("Handy Healing Kit", FieldHeal.Choose([Handy, Potion], At(90, 90 + missing, Hits(1, 5))).Use?.Name); // in a fight any chance is better than none
    }

    /// <summary>Only the drink that is not wasted in part, while there is one; of a small health every drink is, and the smallest is drunk all the same.</summary>
    [Fact]
    public void The_drink_is_the_biggest_that_fits_or_the_smallest()
    {
        Assert.Equal(Potion.Guid, FieldHeal.Choose([Draught, Potion], At(20, 60, Hits(1, 5))).Use!.Value.Guid);
        Assert.Equal(Draught.Guid, FieldHeal.Choose([Draught, Potion], At(45, 60, Hits(1, 5))).Use!.Value.Guid);
        Assert.Equal(Draught.Guid, FieldHeal.Choose([Potion, Draught], At(3, 9, Hits(1, 2))).Use!.Value.Guid);
    }

    /// <summary>A Health Draught at 3 of 60 does not lift him over a hit of 14, and a kit does.</summary>
    [Fact]
    public void A_drink_too_small_to_save_him_gives_way_to_the_kit()
    {
        var pick = FieldHeal.Choose([Draught, Handy], At(3, 60, Hits(4, 14, every: 4)));
        Assert.True(pick.Use?.Guid == Handy.Guid, pick.Words);
    }

    /// <summary>The kit's heal is the mean of <c>Healer.GetHealAmount</c>'s roll, worked out by hand: 86 in Healing rolls 17.2 to 43, twice that in a tenth of the uses, and never more than is missing or than five times his stamina.</summary>
    [Theory]
    [InlineData(100u, 60u, (0.9 * 30.1) + (0.1 * 60.2))] // nothing cuts it
    [InlineData(10u, 60u, 10)] // every roll is over what is missing
    [InlineData(100u, 2u, 10)] // and over what 2 stamina pay for
    [InlineData(100u, 0u, 0)] // at 0 stamina a kit heals nothing
    [InlineData(30u, 60u, (0.9 * (((((30 * 30) - (17.2 * 17.2)) / 2) + (30 * 13)) / 25.8)) + (0.1 * 30))]
    public void A_kit_heals_the_mean_of_the_servers_roll(uint missing, uint stamina, double heal)
    {
        var kit = FieldHeal.Kit(in Handy, At(100, 100 + missing, Hits(1, 5), stamina));
        Assert.Equal(heal, kit.Heal, 6);
        Assert.Equal(HealChance.Estimate(86, 50, false, (int)missing, true), kit.Chance, 6);
        Assert.Equal(RemedyTimes.KitInCombat, kit.CastSeconds);
        Assert.Equal(RemedyTimes.KitInPeace, FieldHeal.Kit(in Handy, At(100, 100 + missing, Hits(1, 5), stamina, mode: CombatModes.NonCombat)).CastSeconds);
    }

    /// <summary>What a thing is comes from the server's description and its appraisal: neither its name nor its class is on any list of the client.</summary>
    [Fact]
    public void Kits_and_drinks_are_found_by_what_the_server_says_of_them()
    {
        var rig = new FieldHealRig(20, 60).Holds(FieldHealRig.Kit, "Odd Bandage", true, 75, 4, mod: 1.6).Holds(FieldHealRig.Drink, "Odd Stew", false, 40, 2).Holds(FieldHealRig.Tonic, "Odd Tea", false, 30, 5, vital: Remedies.Stamina).Enter();
        var heal = new FieldHeal(rig.R.H.Log, Category);
        List<uint> scratch = [];
        List<Remedy> held = [];
        Remedies.Held(rig.Session.State, scratch, Remedies.Health, held, out var unread);
        Assert.True(held.Count == 0 && unread != 0, "nothing is known of them before the server is asked");
        rig.Run(5, () => heal.Learn(rig.Session, rig.Now));
        Remedies.Held(rig.Session.State, scratch, Remedies.Health, held, out unread);
        Assert.Equal(0u, unread);
        Assert.Equal([new Remedy(FieldHealRig.Kit, "Odd Bandage", true, Remedies.Health, 75, 1.6, 4), new Remedy(FieldHealRig.Drink, "Odd Stew", false, Remedies.Health, 40, 1, 2)], held.OrderBy(x => x.Guid));
        Remedies.Held(rig.Session.State, scratch, Remedies.Stamina, held, out _);
        Assert.Equal("Odd Tea", Assert.Single(held).Name);
    }

    /// <summary>What a fight counts on: every use left in the pack, each at what one of them gives and takes on average.</summary>
    [Fact]
    public void The_stock_is_every_use_left_at_what_one_gives_on_average()
    {
        var kit = Stock(r => r.Holds(FieldHealRig.Kit, "Handy Healing Kit", true, 50, 3));
        var drink = Stock(r => r.Holds(FieldHealRig.Drink, "Potion of Healing", false, 25, 5));
        var both = Stock(r => r.Holds(FieldHealRig.Kit, "Handy Healing Kit", true, 50, 3).Holds(FieldHealRig.Drink, "Potion of Healing", false, 25, 5));

        Assert.Equal((3, RemedyTimes.KitInCombat, 20), (kit.Uses, kit.Seconds, kit.From));
        Assert.Equal((5, 25), (drink.Uses, Math.Round(drink.Gift, 9)));
        Assert.Equal((8, 20), (both.Uses, both.From));
        Assert.Equal(((3 * kit.Gift) + (5 * drink.Gift)) / 8, both.Gift, 9);
        Assert.Equal(((3 * kit.Seconds) + (5 * drink.Seconds)) / 8, both.Seconds, 9);
        Assert.Equal((1, 0, 3 * kit.Gift / (8 * both.Gift)), (kit.KitShare, drink.KitShare, both.KitShare));
        Assert.Equal(default, Stock(r => r));

        static HealStock Stock(Func<FieldHealRig, FieldHealRig> holds)
        {
            var rig = holds(new FieldHealRig(20, 60)).Enter();
            var heal = new FieldHeal(rig.R.H.Log, Category);
            rig.Run(5, () => heal.Learn(rig.Session, rig.Now));
            return heal.Stock(rig.Session, 20, 60);
        }
    }

    [Fact]
    public void What_the_server_never_describes_is_named_and_not_used()
    {
        var rig = new FieldHealRig(20, 60) { Appraises = false }.Holds(FieldHealRig.Kit, "Odd Bandage", true, 75, 4).Enter();
        var heal = new FieldHeal(rig.R.H.Log, Category);
        rig.Run(60, () => heal.Step(rig.Session, rig.Now, Hits(1, 5), "emergency"));
        Assert.Empty(rig.Used);
        Assert.Single(rig.Lines(Category), l => l.Contains("TODO(remedy-unread)") && l.Contains("Odd Bandage"));
        Assert.Single(rig.Lines(Category), l => l.Contains("nothing to heal with"));
    }

    /// <summary>He keeps his weapon up, holds still for the kit's motion and no longer, and the log says what the server did.</summary>
    [Fact]
    public void A_kit_is_used_in_the_combat_stance_and_holds_his_hands_for_its_motion()
    {
        var rig = new FieldHealRig(20, 60).Holds(FieldHealRig.Kit, "Handy Healing Kit", true, 50, 20).Enter();
        var heal = new FieldHeal(rig.R.H.Log, Category);
        rig.Run(3, () => heal.Learn(rig.Session, rig.Now));
        Assert.True(heal.Step(rig.Session, rig.Now, Hits(1, 5), "emergency"));
        rig.Run(RemedyTimes.KitInCombat - 0.1, () => Assert.True(heal.Pending));
        Assert.Empty(rig.Used);
        rig.Run(0.3, () => { });
        Assert.False(heal.Pending);
        Assert.Equal(["Handy Healing Kit"], rig.Used);
        Assert.Equal((1, 10L, 30u), (heal.Heals, heal.Restored, rig.Health));
        Assert.Equal(CombatModes.Melee, rig.Session.State.Self.Qualities.CombatMode);
        Assert.DoesNotContain(rig.R.H.Net.Sends, s => s.Kind == FakeSendKind.ChangeCombatMode);
        Assert.Contains(rig.Lines(Category), l => l.Contains("uses left 19"));
    }

    [Fact]
    public void The_log_names_the_last_use_and_the_last_drink()
    {
        var rig = new FieldHealRig(5, 60).Holds(FieldHealRig.Kit, "Handy Healing Kit", true, 50, 2).Holds(FieldHealRig.Drink, "Potion of Healing", false, 25, 1).Enter();
        rig.Rolls.Enqueue(false); // a lost roll spends a use too, and is no refusal
        var heal = new FieldHeal(rig.R.H.Log, Category);
        rig.Run(30, () => heal.Step(rig.Session, rig.Now, Hits(0.5, 2), "emergency"));
        Assert.Equal(["Handy Healing Kit", "Handy Healing Kit", "Potion of Healing"], rig.Used);
        Assert.Contains(rig.Lines(Category), l => l == "the last use of the Handy Healing Kit is gone: 0 kit use(s) and 1 health drink(s) are left");
        Assert.Contains(rig.Lines(Category), l => l == "the last Potion of Healing is gone: 0 kit use(s) and 0 health drink(s) are left");
        Assert.DoesNotContain(rig.Lines(Category), l => l.Contains("in a row"));
    }

    [Fact]
    public void Two_refusals_in_a_row_set_the_pack_aside_for_a_while()
    {
        var rig = new FieldHealRig(20, 60) { Refusal = 0x1D }.Holds(FieldHealRig.Kit, "Handy Healing Kit", true, 50, 20).Enter();
        var heal = new FieldHeal(rig.R.H.Log, Category);
        rig.Run(8, () => heal.Step(rig.Session, rig.Now, Hits(1, 5), "emergency"));
        Assert.Equal(FieldHeal.MaxRefusals, rig.R.H.Net.Of(FakeSendKind.UseWithTarget).Count);
        rig.Refusal = 0;
        rig.Run(8, () => heal.Step(rig.Session, rig.Now, Hits(1, 5), "emergency"));
        Assert.NotEmpty(rig.Used);
    }
}
