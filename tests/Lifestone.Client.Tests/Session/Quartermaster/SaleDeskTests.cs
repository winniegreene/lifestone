using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Quartermaster;

/// <summary>The sale desk is one a session: what the pack layout, the self-equip and the trips' sales remember lives on it, and a second session starts with none of it.</summary>
public sealed class SaleDeskTests
{
    private const uint Guid = 0x8E5D0001;

    [Fact]
    public void A_potential_upgrade_is_reserved_only_when_its_pickup_is_confirmed()
    {
        var rig = new VendorRig();
        var desk = SaleDesk.For(rig.State);
        desk.ReviewHeldUpgrade(Guid);
        Assert.DoesNotContain(Guid, desk.Packs.WearReview);

        rig.Arrive(Guid, "Shirt", 130, 4, 100);
        rig.Put(Guid);
        desk.ReviewHeldUpgrade(Guid);
        Assert.Contains(Guid, desk.Packs.WearReview);
    }

    private static readonly Dictionary<string, (Action<SaleDesk, GameState> Write, Func<SaleDesk, GameState, bool> Has)> Rows = new(StringComparer.Ordinal)
    {
        ["Packs.Rotation"] = ((d, _) => d.Packs.Rotation.Add(Guid), (d, _) => d.Packs.Rotation.Contains(Guid)),
        ["Packs.Shed"] = ((d, _) => d.Packs.Shed.Add(Guid), (d, _) => d.Packs.Shed.Contains(Guid)),
        ["Packs.WearReview"] = ((d, _) => d.Packs.WearReview.Add(Guid), (d, _) => d.Packs.WearReview.Contains(Guid)),
        ["Memory.Refused"] = ((d, _) => d.Memory.Refused[Guid] = 1, (d, _) => d.Memory.Refused.ContainsKey(Guid)),
        ["Memory.Dropped"] = ((d, _) => d.Memory.Dropped.Add(Guid), (d, _) => d.Memory.Dropped.Contains(Guid)),
        ["Memory.KeptAside"] = ((d, _) => d.Memory.KeptAside.Add(Guid), (d, _) => d.Memory.KeptAside.Contains(Guid)),
        ["Memory.FociRefused"] = ((d, _) => d.Memory.FociRefused.Add(Guid), (d, _) => d.Memory.FociRefused.Contains(Guid)),
        ["Memory.BoughtUnseen"] = ((d, s) => d.Memory.BoughtUnseen(s)[Guid] = 1, (d, s) => d.Memory.BoughtUnseen(s).ContainsKey(Guid)),
        ["Memory.ComponentShopping"] = ((d, _) => d.Memory.ComponentShopping[Guid] = new ComponentShoppingLine("x", 1, "y"), (d, _) => d.Memory.ComponentShopping.ContainsKey(Guid)),
        ["Memory.SellableClass"] = ((d, _) => d.Memory.SellableClass[Guid] = true, (d, _) => d.Memory.SellableClass.ContainsKey(Guid)),
        ["Memory.LearnRefused"] = ((d, _) => d.Memory.LearnRefused[Guid] = default, (d, _) => d.Memory.LearnRefused.ContainsKey(Guid)),
    };

    public static TheoryData<string> Members() => [.. Rows.Keys];

    [Theory]
    [MemberData(nameof(Members))]
    public void Each_session_has_its_own_memories(string member)
    {
        var first = new GameState();
        var second = new GameState();
        var (write, has) = Rows[member];

        write(SaleDesk.For(first), first);

        Assert.True(has(SaleDesk.For(first), first));
        Assert.False(has(SaleDesk.For(second), second));
        Assert.Same(SaleDesk.For(first).Packs, SaleDesk.For(first).Packs);
        Assert.NotSame(SaleDesk.For(first).Packs, SaleDesk.For(second).Packs);
        Assert.Same(SaleDesk.For(first).Memory, SaleDesk.For(first).Memory);
        Assert.NotSame(SaleDesk.For(first).Memory, SaleDesk.For(second).Memory);
    }
}
