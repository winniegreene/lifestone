using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>A town trip of the swordsman (<see cref="CharacterRole.Fighter"/>) from his starter pack: his hands by <see cref="HandsServer"/>'s rules, the counters by the scripted shops.</summary>
public sealed partial class ResupplyStationTests
{
    [Fact]
    public void A_town_trip_puts_the_swordsmans_weapon_and_shield_in_his_hands_and_no_wand()
    {
        var home = new Home("holtburg-outskirts", 1000, held: _ => 0);
        home.Vendor.State.Policy = Policies.Swordsman();
        home.Vendor.H.Describe(SwordsmanSheet.Description(level: 5, coins: 1000));
        var hands = new HandsServer(home.Vendor.R);
        SwordsmanSheet.StarterPack(hands);
        foreach (var piece in SwordsmanSheet.Plate)
        {
            hands.Wear(piece);
        }

        var status = home.Stations.Run(home.Start(new ResupplyOptions(true, () => [], Gear: true)), 900, pump: () =>
        {
            home.Shops.Pump();
            hands.Pump();
        });

        Assert.True(status == ScenarioStatus.Succeeded, string.Join("\n", home.Lines));
        Assert.Equal("Training Dirk + Round Shield", hands.Hands);
        Assert.Equal(["wield:Training Dirk", "wield:Round Shield"], hands.Ops.Where(o => !o.StartsWith("read:", StringComparison.Ordinal)));
        Assert.True(home.Logged("casters=1 refused=0 (none)"));

        // His Healing is trained, so the kit of his starter pack is not sold (a mage's is: SaleVerdictTests)
        Assert.True(home.Logged("pack rule healing-kits-in-use (HealingKits): keep 'Handy Healing Kit' x1"));
        Assert.Contains("Handy Healing Kit", hands.Held, StringComparison.Ordinal);

        // The one wand stays in the pack, the plate on him, and nothing that only a cast burns is bought
        Assert.Contains("Training Wand", hands.Held, StringComparison.Ordinal);
        Assert.True(home.Logged("gear floor: level 5 (floor 5), casters=1, chest 'Pathwarden Plate Hauberk', purse 1000: nothing to buy"));
        Assert.All(SwordsmanSheet.Plate, p => Assert.Contains(home.Vendor.State.Self.Inventory.Equipped, e => home.Vendor.State.Objects.TryGet(e.Guid, out var o) && o.Weenie.WeenieClassId == p.Wcid));
        Assert.All(new[] { SwordsmanSheet.LeadScarabs, SwordsmanSheet.PrismaticTapers }, s => Assert.False(home.Logged($"buy {s.Name}") || home.Logged($"bought {s.Name}")));
    }

    /// <summary>He has no wand and the purse does not pay for one: the trip goes on, and a sale pays for his healing kits first and then for the wand. The same purse stops a mage's trip.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_town_trip_without_a_wand_sells_first_and_buys_it_from_the_sale(bool loot)
    {
        var home = new Home("holtburg-outskirts", 100, held: _ => 0);
        home.Vendor.State.Policy = Policies.Swordsman();
        home.Vendor.H.Describe(SwordsmanSheet.Description(level: 5, coins: 100));
        var hands = new HandsServer(home.Vendor.R);
        hands.Give(HandItem.TrainingDirk);
        hands.Give(HandItem.RoundShield);
        IReadOnlyList<uint> kept = loot ? [home.Own("Peridot", 9_301, GemType, 58_302)] : [];

        var status = home.Stations.Run(home.Start(new ResupplyOptions(true, () => kept, Gear: true)), 900, pump: () =>
        {
            home.Shops.Pump();
            hands.Pump();
        });

        var lines = home.Lines.ToList();
        var town = string.Join("\n", lines);
        Assert.True(status == ScenarioStatus.Succeeded, town);
        Assert.Equal("Training Dirk + Round Shield", hands.Hands);
        var wand = GearFloor.CheapestCaster(home.Ground)!.Value;
        Assert.True(wand.Ware.Price > 100);
        Assert.True(home.Logged($"the purse 100 is short of the {wand.Ware.Name}'s {wand.Ware.Price} at {wand.Vendor.Name} (the trip goes on: he fights with a weapon"), town);
        Assert.Equal(loot ? 1 : 0, GearInventory.CountOf(home.Vendor.State, [], wand.Ware.Wcid));
        var bought = lines.FindIndex(l => l.Contains($"{wand.Ware.Name} ({wand.Ware.Price}) is bought at", StringComparison.Ordinal));
        Assert.Equal(loot, bought >= 0);
        Assert.True(!loot || lines.FindIndex(l => l.Contains("Healing Kit", StringComparison.Ordinal) && l.Contains(" is bought at", StringComparison.Ordinal)) < bought, town);
    }

    /// <summary>What keeps his weapon and shield out of his hands costs him neither: only the spare he would not wield is sold.</summary>
    [Theory]
    [InlineData(EmptyHands.Refused)]
    [InlineData(EmptyHands.Unread)]
    [InlineData(EmptyHands.PinnedWand)]
    public void A_town_trip_never_sells_the_weapon_and_the_shield_his_hands_could_not_take(EmptyHands why)
    {
        var home = new Home("holtburg-outskirts", 1000, held: _ => 0);
        home.Vendor.State.Policy = Policies.Swordsman();
        home.Vendor.H.Describe(SwordsmanSheet.Description(level: 5, coins: 1000));
        var hands = new HandsServer(home.Vendor.R);
        hands.Give(HandItem.AcademyDirk);
        hands.Give(HandItem.RoundShield);
        var spare = hands.Give(HandItem.TrainingDirk);
        hands.StayEmpty(why, home.Vendor.State);

        var status = home.Stations.Run(home.Start(new ResupplyOptions(true, () => [], Gear: true)), 900, pump: () =>
        {
            home.Shops.Pump();
            hands.Pump();
        });

        Assert.True(status == ScenarioStatus.Succeeded, string.Join("\n", home.Lines));
        Assert.DoesNotContain("Dirk", hands.Hands, StringComparison.Ordinal);
        uint[] sold = why == EmptyHands.Unread ? [] : [spare]; // unread, it may be the better one
        Assert.Equal(sold, home.Vendor.H.Net.Of(FakeSendKind.Sell).SelectMany(s => s.Items ?? []).Select(i => i.item));
        Assert.Single(home.Lines, l => l.Contains("sale: 'Academy Dirk' 0x", StringComparison.Ordinal) && l.Contains(" is kept for the hands (", StringComparison.Ordinal));
        Assert.Single(home.Lines, l => l.Contains("sale: 'Round Shield' 0x", StringComparison.Ordinal) && l.Contains(" is kept for the hands (", StringComparison.Ordinal));
    }
}
