using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The discard list's drop at the home (docs/instructions.md section 4, "The discard list"), check, act, check: a piece on the list is dropped and struck once gone from her packs; an attuned one is struck undropped (ACE
/// refuses its drop, Player_Inventory.cs:1389-1393 @95ef426d) and named as a warning; a pinned one stays in her packs and on the list; one she no longer holds is struck. Every piece is a test argument.
/// </summary>
public sealed partial class ResupplyStationTests
{
    [Fact]
    public void The_discard_list_is_dropped_at_the_home_and_an_attuned_or_pinned_piece_is_never_dropped()
    {
        var home = new Home(Den, 1_000);
        var sword = home.Own("Rusted Sword", 3_000_101, MiscType, 5);
        var cap = home.Own("Attuned Cap", 3_000_102, ClothingType, 50);
        var ring = home.Own("Pinned Ring", 3_000_103, MiscType, 50);
        const uint gone = 0x80009999;
        Appraise(home, sword);
        Appraise(home, cap, ints: new() { [114] = 1 }); // PropertyInt 114 Attuned
        Appraise(home, ring);
        var keeps = OrderKeeps.For(home.Vendor.State);
        keeps.StateDiscards(new Dictionary<uint, string> { [sword] = "discard sword by o1", [cap] = "discard cap by o1", [ring] = "discard ring by o1", [gone] = "discard gone by o1" });
        Wardrobe.For(home.Vendor.State).StatePins(new HashSet<uint> { ring }, 1);
        var run = home.Start(new ResupplyOptions(true));

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 4000));

        var inventory = home.Vendor.State.Self.Inventory;
        Assert.False(inventory.Contains(sword));
        Assert.True(inventory.Contains(cap));
        Assert.True(inventory.Contains(ring));
        Assert.True(run.DiscardsDropped == 1, string.Join(" | ", home.Lines.Where(l => l.Contains("discard", StringComparison.Ordinal) || l.Contains("resupply:", StringComparison.Ordinal))));
        Assert.Equal([sword], home.Vendor.H.Net.Of(FakeSendKind.DropItem).Select(s => s.Guid)); // the one drop sent
        Assert.Equal([(gone, "not-held"), (cap, "attuned"), (sword, OrderKeeps.Dropped)], keeps.TakeDiscardEnds().OrderBy(e => e.Outcome == "not-held" ? 0 : e.Outcome == "attuned" ? 1 : 2));
        Assert.Equal([ring], keeps.Discards.Keys); // the pinned piece waits on the list for the owner's unpin
        Assert.True(home.Logged($"discard: drop 'Rusted Sword' 0x{sword:X8} (discard sword by o1) at the home: "));
        Assert.True(home.Logged("check after: gone from her packs: struck from the list"));
        Assert.True(home.Logged($"discard: 'Attuned Cap' 0x{cap:X8} is attuned: ACE refuses its drop"));
        Assert.True(home.Logged($"discard: 'Pinned Ring' 0x{ring:X8} (discard ring by o1) is held by the policy (pin 0x{ring:X8}): not dropped"));
        Assert.True(home.Logged($"discard: '?' 0x{gone:X8} (discard gone by o1) is no longer in her packs: struck from the list"));
    }
}
