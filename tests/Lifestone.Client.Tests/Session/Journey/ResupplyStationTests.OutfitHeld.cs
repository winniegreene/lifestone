using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The town trip's sale asks the outfit score's keep (docs/rating.md section 14, "The sale asks the score"): with the outfit search on and the keep in report, a piece the last visit's keep holds is not offered, its line names the
/// keep's reason, and no sale memory outlives the keep; before any keep the trip says so once a session.
/// </summary>
public sealed partial class ResupplyStationTests
{
    [Fact]
    public void The_sale_keeps_a_piece_the_outfit_keep_holds_while_the_keep_reports_and_says_once_when_no_keep_is_made()
    {
        var floor = new FloorHome(coins: 3_000);
        var home = floor.Home;
        var state = home.Vendor.State;
        OutfitScoreDesk.For(state).Arm(GearJudgeMode.On, NullLogSink.Instance, () => 0, search: GearJudgeMode.On, keep: GearJudgeMode.Report);
        var held = home.Own("Shirt", 130, ClothingType, 100); // gear-loot by the rows of before
        var loose = home.Own("Shirt", 130, ClothingType, 100);

        // no keep this session yet: both are sold, and the trip says why once
        var first = home.Start(new ResupplyOptions(true, () => [], Memory: home.Memory), MixedSpells, character: MageTemplate.ClimberName);
        Assert.Equal(ScenarioStatus.Succeeded, floor.Run(first));
        Assert.Single(home.Lines, l => l.Contains("sale: the outfit search has made no keep of her outfits this session yet", StringComparison.Ordinal));
        Assert.Equal(new[] { held, loose }.Order(), home.Vendor.H.Net.Of(FakeSendKind.Sell).SelectMany(s => s.Items ?? []).Select(i => i.item).Order());

        // a keep made at a visit holds one of two new shirts as a next ground's piece; the keep reports, the sale keeps it
        var kept = home.Own("Shirt", 130, ClothingType, 100);
        var sold = home.Own("Shirt", 130, ClothingType, 100);
        var piece = new GearKeepPiece(new OwnedArmour(new GearCandidate(kept, "Shirt", ClothingType, 0x2, 0x8, 10, null), ArmourPlace.Pack), true, GearKeepReason.NextGround, 0.25, "Tusker Armory", GearLetGo.Worth, 0.25, "next 1");
        GearKeepMemory.For(state).Plan = new GearKeepPlan([piece], "Tusker Abode", [], report: true);
        var sells = home.Vendor.H.Net.Of(FakeSendKind.Sell).Count;
        var second = home.Start(new ResupplyOptions(true, () => [], Memory: home.Memory), MixedSpells, character: MageTemplate.ClimberName);
        Assert.Equal(ScenarioStatus.Succeeded, floor.Run(second));

        Assert.Equal(new[] { sold }, home.Vendor.H.Net.Of(FakeSendKind.Sell).Skip(sells).SelectMany(s => s.Items ?? []).Select(i => i.item));
        Assert.True(state.Self.Inventory.Contains(kept));
        Assert.Contains(home.Lines, l => l.Contains($"sale: 'Shirt' 0x{kept:X8} kept: the outfit score wears it for Tusker Armory, a ground she goes to next (worth 0.25% of the hour; the gear keep of the last visit, in report): not offered", StringComparison.Ordinal));
        Assert.DoesNotContain(kept, home.Memory.KeptAside); // the hold lasts while a keep holds it: no note that would keep it after
        Assert.Single(home.Lines, l => l.Contains("sale: the outfit search has made no keep", StringComparison.Ordinal));
    }
}
