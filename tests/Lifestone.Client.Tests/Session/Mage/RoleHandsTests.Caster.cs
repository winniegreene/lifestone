using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Data.Magic;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Mage;

/// <content>The caster of a role that casts only on itself (<see cref="RoleCaster"/>): the gear floor, the sale, the rearm and the swap read the same one.</content>
public sealed partial class RoleHandsTests
{
    // The wand he looted and kept in place of his own: SELECT type, value FROM ace_shard.biota_properties_int, biota_properties_float and SELECT spell FROM ace_shard.biota_properties_spell_book WHERE object_Id = 2147530469
    private static readonly HandItem LootedWand = new("Wand", 2472, 0x8000, EquipMask.Held, 50)
    {
        Value = 5060,
        Spells = [1479, 2558, 3251],
        Ints = new Dictionary<uint, int> { [107] = 1876, [108] = 1876, [109] = 211 },
        Floats = new Dictionary<uint, double> { [29] = 1.08, [144] = 0.04 },
    };

    private static List<string> KeptFor(World w, IReadOnlyDictionary<uint, SpellInfo>? spells = null) =>
        [.. CasterKeep.Decide(w.State, spells ?? new Dictionary<uint, SpellInfo>(), _ => Wardrobe.For(w.State).RearmJudge(), 0, 0.95, _ => false, []).Select(v => $"{v.Name}: {v.KeptFor ?? "loot"}").Order(StringComparer.Ordinal)];

    /// <summary>
    /// The Academy's wand is his for good. A looted wand whose spells ask a skill he has not casts for him too, so the floor counts it as the sale does, and it is loot beside his own.
    /// </summary>
    [Fact]
    public void His_own_wand_is_kept_and_every_reader_counts_the_same_casters()
    {
        var w = new World();
        var own = w.Hands.Give(HandItem.AcademyWand);
        var looted = w.Hands.Give(LootedWand);
        w.Reads(own);
        w.Reads(looted);

        Assert.Equal(2, GearFloor.CastersHeld(w.State));
        Assert.Equal(["Academy Wand: its own caster, kept for good", "Wand: loot"], KeptFor(w));
        Assert.Equal(own, HeldCaster.Rearm(w.State, Wardrobe.For(w.State).RearmJudge(), out _)?.Guid);
        Assert.True(SwapHands.OfRole.FindCaster(w.State, out var swap, out var wielded, out _));
        Assert.Equal((own, false), (swap, wielded));
    }

    /// <summary>With his own gone the looted wand is the one kept, and the floor buys no other.</summary>
    [Fact]
    public void Without_his_own_wand_a_looted_one_he_may_wield_is_his_caster()
    {
        var w = new World();
        var looted = w.Hands.Give(LootedWand);
        w.Reads(looted);
        var unread = w.Hands.Give(LootedWand with { Name = "Sceptre", Wcid = 2548 });

        List<string> notRead = [];
        Assert.Equal(2, GearFloor.CastersHeld(w.State, notRead));
        Assert.Equal(["Sceptre"], notRead);
        Assert.Equal(["Sceptre: not appraised: never sold blind", "Wand: the caster it casts its own lines with"], KeptFor(w));
        Assert.Equal(looted, HeldCaster.Rearm(w.State, Wardrobe.For(w.State).RearmJudge(), out _)?.Guid);
        Assert.NotEqual(0u, unread);
        Assert.Null(GearFloor.Plan(GroundCatalog.Get("holtburg-redoubt"), GearFloor.StateOf(w.State, 1000), 1).Lines.FirstOrDefault(l => l.Kind == GearFloorKind.Caster));
    }

    /// <summary>One in the hand stays there, whichever it is.</summary>
    [Fact]
    public void The_caster_in_his_hand_is_kept()
    {
        var w = new World();
        w.Hands.Give(HandItem.AcademyWand);
        var inHand = w.Hands.Wear(LootedWand);
        w.Reads(inHand);

        Assert.Contains("Wand: in the hand", KeptFor(w));
        Assert.Equal((true, true), (SwapHands.OfRole.FindCaster(w.State, out var guid, out var wielded, out _), wielded));
        Assert.Equal(inHand, guid);
    }

    /// <summary>Her casters are judged by her war spells still: a wand whose spells stay off is no spare of hers.</summary>
    [Fact]
    public void A_war_mages_floor_counts_a_caster_as_before()
    {
        var w = new World(Policies.Climber());
        w.Reads(w.Hands.Give(HandItem.AcademyWand));
        w.Reads(w.Hands.Give(LootedWand));

        Assert.Equal(1, GearFloor.CastersHeld(w.State));
    }
}
