using Lifestone.FightSim;

namespace Lifestone.Client.Tests.Tools;

/// <summary>
/// The plain part of the simulator's <c>--wear</c> (docs/fight-sim.md, "Commands"): <c>tools/fight-sim/WearPlan.cs</c>, compiled into this project too. The masks are the pieces' own, read by a SELECT of
/// ClothingPriority (PropertyInt 4), ValidLocations (9) and CurrentWieldedLocation (10) from the world weenies and a climber's save: Pathwarden Robe (weenie 40439), Studded Leather Coat (48), Jerkin (124),
/// Baggy Pants (2598), Studded Leather Boots (116) and Ring (297).
/// </summary>
public sealed class WearPlanTests
{
    private static readonly WearPlan.Worn Robe = new(1, "Pathwarden Robe", 98048, 32513);
    private static readonly WearPlan.Worn Jerkin = new(2, "Jerkin", 8, 6);
    private static readonly WearPlan.Worn Pants = new(3, "Baggy Pants", 22, 196);
    private static readonly WearPlan.Worn RingOnRight = new(4, "Ring", 0, 0x80000);
    private static readonly WearPlan.Worn[] Outfit = [Robe, Jerkin, Pants, RingOnRight];

    [Fact]
    public void Wear_names_pieces_by_name_id_or_weenie()
    {
        var picks = WearPlan.Parse(" Studded Leather Coat ;0x80004A0A; wcid:48");

        Assert.Equal(
            [new("Studded Leather Coat", "Studded Leather Coat", null, null), new("0x80004A0A", null, 0x80004A0Au, null), new WearPlan.Pick("wcid:48", null, null, 48u)],
            picks);
    }

    [Theory]
    [InlineData("Coat;;Boots")]
    [InlineData("wcid:")]
    [InlineData("wcid:coat")]
    [InlineData("0xNOTHEX")]
    public void Wear_refuses_a_piece_it_cannot_read(string wear) => Assert.Throws<ArgumentException>(() => WearPlan.Parse(wear));

    /// <summary>The coat goes on at its whole ValidLocations and takes off the robe its ClothingPriority overlaps on the chest, abdomen and arms; the jerkin and pants under it stay.</summary>
    [Fact]
    public void A_chest_piece_takes_off_the_robe_and_leaves_what_is_under_it()
    {
        var slot = WearPlan.Slot(isClothing: true, validLocations: 7680, Outfit);
        var off = WearPlan.TakenOff(isClothing: true, clothingPriority: 15360, slot, Outfit);

        Assert.Equal(7680u, slot);
        Assert.Equal([Robe], off);
    }

    /// <summary>Boots share LowerLegWear (0x80) with the pants' locations, and ACE compares clothing by ClothingPriority alone, so the pants stay; the robe covers the feet and comes off.</summary>
    [Fact]
    public void Boots_take_off_what_covers_the_feet_not_the_pants_beside_them()
    {
        var slot = WearPlan.Slot(isClothing: true, validLocations: 384, Outfit);

        Assert.Equal([Robe], WearPlan.TakenOff(isClothing: true, clothingPriority: 65536, slot, Outfit));
    }

    /// <summary>A ring, which fits either finger, goes on the free left one and takes nothing off; with both fingers held it goes on the left over the ring there.</summary>
    [Fact]
    public void A_ring_goes_on_the_free_finger_first()
    {
        Assert.Equal(0x40000u, WearPlan.Slot(isClothing: false, validLocations: 786432, Outfit));
        Assert.Empty(WearPlan.TakenOff(isClothing: false, clothingPriority: 0, 0x40000, Outfit));

        var left = new WearPlan.Worn(5, "Ring", 0, 0x40000);
        WearPlan.Worn[] both = [.. Outfit, left];
        var slot = WearPlan.Slot(isClothing: false, validLocations: 786432, both);
        Assert.Equal(0x40000u, slot);
        Assert.Equal([left], WearPlan.TakenOff(isClothing: false, clothingPriority: 0, slot, both));
    }
}
