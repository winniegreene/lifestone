using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>The owner, 2026-12-13: the town visit's sort (<c>SortPacks</c>) merges the portal gems she keeps and puts them in the components pack, as the packs sorter does (<c>PackGemTests</c>).</summary>
public sealed partial class ResupplyStationTests
{
    private const uint AphusGemWcid = 22729;

    [Fact]
    public void The_visits_sort_merges_five_single_portal_gems_and_puts_the_stack_in_the_components_pack()
    {
        var g = new GearHome(emptyStones: 0);
        var home = g.Home;
        var gems = Enumerable.Range(0, 5).Select(_ => home.Own("Aphus Lassel Portal Gem", AphusGemWcid, 0x800, 0, stack: 1, maxStack: 25)).ToList();
        var run = home.Start(new ResupplyOptions(true, () => [], Gear: true));

        Assert.Equal(ScenarioStatus.Succeeded, g.Run(run));

        var inventory = home.Vendor.State.Self.Inventory;
        var held = inventory.Pack.Concat(inventory.SidePacks.SelectMany(p => inventory.ItemsIn(p.Guid))).Select(e => e.Guid).Where(gems.Contains).ToList();
        var stack = Assert.Single(held);
        Assert.True(inventory.TryGetStack(stack, out var size, out _));
        Assert.Equal(5u, size);
        Assert.Equal(InventoryPlaceKind.InSidePack, inventory.Find(stack).Kind);
        Assert.DoesNotContain(inventory.Pack, e => e.ContainerType == 0 && gems.Contains(e.Guid));
        Assert.True(home.Logged("packs: merge 'Aphus Lassel Portal Gem'"));
        Assert.True(home.Logged("a portal gem she keeps"));
    }
}
