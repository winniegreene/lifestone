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
}
