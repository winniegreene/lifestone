namespace Lifestone.ServerMod.Tests;

public sealed class ResumeChestsTests
{
    private static readonly ResumeItem A = new(4, 10, 1);
    private static readonly ResumeItem B = new(5, 11, 75);
    private static readonly ResumeChest First = new(2, [A, B]);
    private static readonly ResumeChest Second = new(3, []);
    private static readonly ResumeChests Plan = new(1, [First, Second]);

    [Fact]
    public void RequiresOfflineOwnerAndMatchingVillaInBothDirections()
    {
        void Verify(string name = "Qwinnie", uint player = 1, bool online = false, uint instance = 9,
            uint? owner = 1, uint? house = 1423, bool villa = true) =>
            Plan.RequireOwner(name, player, online, instance, 9, owner, house, 1423, villa);

        Verify();
        Assert.Throws<InvalidOperationException>(() => Verify(name: "Dora"));
        Assert.Throws<InvalidOperationException>(() => Verify(online: true));
        Assert.Throws<InvalidOperationException>(() => Verify(player: 8));
        Assert.Throws<InvalidOperationException>(() => Verify(instance: 8));
        Assert.Throws<InvalidOperationException>(() => Verify(owner: null));
        Assert.Throws<InvalidOperationException>(() => Verify(owner: 6));
        Assert.Throws<InvalidOperationException>(() => Verify(house: 7));
        Assert.Throws<InvalidOperationException>(() => Verify(villa: false));
        var pinned = Plan with { House = 10 };
        Assert.Throws<InvalidOperationException>(() =>
            pinned.RequireOwner("Qwinnie", 1, false, 9, 9, 1, 1423, 1423, true));
    }

    [Fact]
    public void RejectsInvalidManifests()
    {
        Plan.Validate();
        void Reject(params ResumeChest[] chests) =>
            Assert.Throws<InvalidDataException>(() => new ResumeChests(1, chests).Validate());

        Reject(First);
        Reject(First, First);
        Reject(First, new(3, [A]));
        Reject(First, new(3, [new(1, 10, 1)]));
        Reject(new(2, [A with { Count = 0 }]), Second);
    }

    [Fact]
    public void RefusesAnOccupiedPackSlotEvenWithFreeRegularSlots()
    {
        ResumeChests.RequireFlatInventory(26, 26, false);
        Assert.Throws<InvalidOperationException>(() => ResumeChests.RequireFlatInventory(26, 1, true));
        Assert.Throws<InvalidOperationException>(() => ResumeChests.RequireFlatInventory(26, 27, false));
        Assert.Throws<InvalidOperationException>(() => ResumeChests.RequireFlatInventory(null, 0, false));
    }

    [Fact]
    public void BothFullListsAndBothEmptyListsMustMatch()
    {
        Plan.RequireMatch([Second, new(2, [B, A])]);
        void Reject(params ResumeChest[] chests) =>
            Assert.Throws<InvalidOperationException>(() => Plan.RequireMatch(chests));

        Reject(new(2, [A]), new(3, [B]));
        Reject(new(2, [A, B with { Count = 74 }]), Second);
        Reject(new(2, [A, B with { Guid = 6 }]), Second);
        Reject(new(2, [A, B with { Wcid = 12 }]), Second);
        Reject(First, new(6, []));
        Assert.Throws<InvalidOperationException>(() => Plan.RequireMatch([First, Second], empty: true));
        Plan.RequireMatch([new(2, []), Second], empty: true);
    }

    [Fact]
    public void ReceiptBindsTheExactSavedBytesToTheRequest()
    {
        const string id = "abc";
        var receipt = ResumeChests.Receipt(id, "abc");
        Assert.Equal("archived abc BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD", receipt);
        Assert.NotEqual(receipt, ResumeChests.Receipt(id, "abc\n"));
        Assert.NotEqual(receipt, ResumeChests.Receipt("def", "abc"));
    }
}
