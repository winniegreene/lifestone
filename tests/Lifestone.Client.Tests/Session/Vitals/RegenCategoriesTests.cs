using System.Collections.Immutable;
using Lifestone.Client.Session.Vitals;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>
/// The regeneration multiplier reads ACE's top layer per spell category and multiplies across categories (<c>EnchantmentManager.GetRegenerationMod</c> over <c>GetEnchantmentsTopLayerByStatModType</c> @95ef426d),
/// and the refill's payable level is the base mana plus the next bolt's (<c>VitalsPolicy.DanceRevitalize</c>).
/// </summary>
public sealed class RegenCategoriesTests
{
    private const uint Multiplicative = 0x8;
    private const uint ManaRateKey = 5;

    private static EnchantmentDesc Rate(ushort spell, ushort category, uint power, float value) =>
        new(spell, 1, category, 0, power, 0, -1.0, 0x50000001, 0f, 0f, 0.0, Multiplicative, ManaRateKey, value, 0, EnchantmentBucket.Multiplicative);

    [Fact]
    public void One_category_takes_its_top_power_and_two_categories_multiply()
    {
        var same = ImmutableArray.Create(Rate(1, 10, 150, 1.5f), Rate(2, 10, 250, 2.0f));
        Assert.Equal(2.0, VitalsPolicy.RegenMultipliersOver(same).Mana, 4);

        var two = ImmutableArray.Create(Rate(1, 10, 150, 1.5f), Rate(2, 10, 250, 2.0f), Rate(3, 11, 100, 1.25f));
        Assert.Equal(2.5, VitalsPolicy.RegenMultipliersOver(two).Mana, 4);

        var none = VitalsPolicy.RegenMultipliersOver(default);
        Assert.Equal((1.0, 1.0, 1.0), none);
    }

    [Fact]
    public void At_mana_20_only_the_lowest_bolt_leaves_room_for_Revitalize_Self_I()
    {
        // Revitalize Self I base mana 15 and Flame Bolt I base mana 5 (tools\fight-sim.ps1 cast): 15 + 5 = 20 pays; any dearer next bolt does not (m6r7 16:42:07 UTC, mana 20).
        RevitalizeLevel[] levels = [new(1177, 15)];
        Assert.Equal(0, VitalsPolicy.DanceRevitalize(levels, new RevitalizeAsk(Mana: 20, Reserve: 5, Stamina: 0, StaminaMax: 500, Needed: true), out _));
        Assert.Equal(-1, VitalsPolicy.DanceRevitalize(levels, new RevitalizeAsk(Mana: 20, Reserve: 6, Stamina: 0, StaminaMax: 500, Needed: true), out var none));
        Assert.Equal(RefillFit.None, none);
    }
}
