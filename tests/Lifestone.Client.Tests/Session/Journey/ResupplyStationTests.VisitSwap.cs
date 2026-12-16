using System.Collections.Immutable;
using DatReaderWriter.Enums;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The Sack's swap is a task of the Pack seller's stop (live, sprint m6r16, 2026-12-12 18:24 UTC: the swap after the route walked her to Shopkeeper Renald the Elder a second time): through the trip's resupply, every
/// store is walked to once.
/// </summary>
public sealed partial class ResupplyStationTests
{
    private const string Renald = "Shopkeeper Renald the Elder";

    /// <summary>The Sack holding two items and the main pack's foci: all of them, or all but the Foci of Artifice (a school she holds a spell of, so the visit buys it from the sales).</summary>
    private static (FloorHome Floor, Home Home) SackHome(int coins, bool allFoci)
    {
        var recall = WorldActionRig.Spell(PortalRecallScroll, SpellType.Enchantment) with { Name = "Primary Portal Recall", School = MagicSchool.ItemEnchantment, Formula = [6, 63, 7, 63, 25, 37, 63, 49], FormulaVersion = 1 };
        var book = GateClimber(10, 120) with { Spells = ImmutableDictionary<uint, float>.Empty.Add(PortalRecallScroll, 2f) };
        var f = new FloorHome(coins: coins, notes: false, description: book);
        var home = f.Home;
        home.Vendor.State.Self.Name = MageTemplate.ClimberName;
        home.Vendor.State.Policy = Policies.Climber();
        AddScriveners(home);
        foreach (var focus in new[] { Enchantment, Artifice })
        {
            home.ShopOf(focus).ContainerTypes[focus] = FocusContainerType;
        }

        var sack = home.Vendor.NextGuid();
        home.Vendor.Arrive(sack, "Sack", PackSwap.SackWcid, 0x200, 65);
        home.Vendor.R.Raw(AceM3Writers.PutObjInContainer(VendorRig.Player, 8_100, sack, VendorRig.Player, 0, 1));
        foreach (var name in new[] { "Gem", "Ore" })
        {
            var item = home.Vendor.NextGuid();
            home.Vendor.Arrive(item, name, 99_100, MiscType, 0);
            home.Vendor.Put(item, sack);
        }

        foreach (var wcid in GearKit.MageFociWcids.Where(w => allFoci || w != Artifice))
        {
            home.Vendor.Put(home.Own("Focus", wcid, MiscType, 25_000), containerType: FocusContainerType);
        }

        return (f, home);
    }

    private static ResupplyRun SwapVisit(Home home, uint[] sale, string? stop = null) =>
        home.Start(new ResupplyOptions(true, () => [.. sale], Gear: true, Memory: home.Memory, Stop: stop), new Dictionary<uint, SpellInfo> { [PortalRecallScroll] = WorldActionRig.Spell(PortalRecallScroll, SpellType.Enchantment) with { Name = "Primary Portal Recall", School = MagicSchool.ItemEnchantment, Formula = [6, 63, 7, 63, 25, 37, 63, 49], FormulaVersion = 1 } }, character: MageTemplate.ClimberName);

    private static string SwapLog(Home home) => string.Join("\n", home.Lines.Where(l => l.Contains("swap", StringComparison.Ordinal) || l.Contains("town visit", StringComparison.Ordinal) || l.Contains("WARNING", StringComparison.Ordinal) || l.Contains("foci", StringComparison.Ordinal)));

    [Fact]
    public void The_swap_due_at_the_start_is_done_at_the_Pack_sellers_one_stop()
    {
        var (f, home) = SackHome(20_000, allFoci: true);
        var run = SwapVisit(home, []);

        var status = f.Run(run);

        var log = SwapLog(home);
        Assert.True(status == ScenarioStatus.Succeeded, log);
        Assert.True(home.Logged($"packs: swap: the empty Sack"), log);
        Assert.True(home.Logged($"resupply: bought 1 Pack at {Renald}"), log); // the rig lands a bought Pack in the main pack, so the swap's own check after is the live run's to prove
        Assert.Single(run.WalkedTo, v => v.Name == Renald);
        Assert.Empty(TownVisitRoute.WalkedTwice(run.WalkedTo));
        Assert.False(home.Logged("WARNING: town visit: check after: walked"), log);
    }

    [Fact]
    public void The_live_case_a_focus_bought_after_the_sale_at_Renald_defers_the_swap_by_name_and_the_next_visit_swaps_at_his_one_stop()
    {
        var (f, home) = SackHome(4, allFoci: false);
        var tusk = home.Own("Sword", 140, 0x1, 58_302); // sold to Renald; its coin pays the focus, a rest buy at a later stop
        var first = SwapVisit(home, [tusk]);

        var status = f.Run(first);

        var log = SwapLog(home);
        Assert.True(status == ScenarioStatus.Succeeded, log);
        Assert.Equal(1, HeldOf(home, Artifice));
        Assert.True(home.Logged($"the Sack's swap at {Renald} waits for the next visit"), log);
        Assert.False(home.Logged("packs: swap: check before"), log);
        Assert.Single(first.WalkedTo, v => v.Name == Renald);
        Assert.Empty(TownVisitRoute.WalkedTwice(first.WalkedTo));
        Assert.False(home.Logged("WARNING: town visit: check after: walked"), log);

        var before = home.Lines.Count();
        home.Vendor.StandAt(home.Ground.Home.LifestoneCell, home.Ground.Home.LifestonePoint); // the next visit begins at the lifestone
        var second = SwapVisit(home, []);
        var status2 = f.Run(second);
        Assert.True(status2 == ScenarioStatus.Succeeded, second.Failure + "\n" + string.Join("\n", home.Lines.Skip(before).Where(l => l.Contains("refus", StringComparison.Ordinal) || l.Contains("fail", StringComparison.OrdinalIgnoreCase) || l.Contains("WARNING", StringComparison.Ordinal)).Select(l => l.Length > 300 ? l[..300] : l)));

        var again = string.Join("\n", home.Lines.Skip(before).Where(l => l.Contains("swap", StringComparison.Ordinal) || l.Contains("WARNING", StringComparison.Ordinal)));
        Assert.Contains("packs: swap: the empty Sack", again, StringComparison.Ordinal);
        Assert.Single(second.WalkedTo, v => v.Name == Renald);
        Assert.Empty(TownVisitRoute.WalkedTwice(second.WalkedTo));
    }

    [Fact]
    public void The_town_stops_sale_walks_each_store_once_and_leaves_the_swap_to_the_trip()
    {
        var (f, home) = SackHome(20_000, allFoci: true);
        var tusk = home.Own("Tusker Tusk", 99_001, MiscType, 300);
        var run = SwapVisit(home, [tusk], stop: "the test's stop");

        Assert.Equal(ScenarioStatus.Succeeded, f.Run(run));

        Assert.False(home.Logged("packs: swap:"), SwapLog(home));
        Assert.Empty(TownVisitRoute.WalkedTwice(run.WalkedTo));
    }
}
