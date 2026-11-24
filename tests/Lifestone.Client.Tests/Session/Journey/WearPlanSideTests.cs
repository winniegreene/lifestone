using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The side-aware wear plan (<see cref="PathwardenWear.Plan"/>) and the wield's slot rule it shares (<see cref="WieldSlotChoice"/>; docs/instructions.md section 4, "Pins and keeps"): for a ring or a bracelet only the side the
/// wield will use is in the way (the right if free, else the left if free, else the side not pinned, else the right), so one ring's wear takes off one ring; a pinned piece in the way is kept on, the plan's blocker; a piece with
/// coverage is planned by its coverage, as before. ACE refuses a wield into a taken location (<c>DoHandleActionGetAndWieldItem</c>, <c>Player_Inventory.cs</c> 1801-1810 @95ef426d), so the side the plan frees is the side the
/// wield must name.
/// </summary>
/// <remarks>The masks are <see cref="EquipMask"/>'s finger and wrist bits; the guids and weenie classes are test arguments.</remarks>
public sealed class WearPlanSideTests
{
    private const uint Left = (uint)EquipMask.FingerWearLeft, Right = (uint)EquipMask.FingerWearRight, Ring = Left | Right;
    private const uint LeftWrist = (uint)EquipMask.WristWearLeft, RightWrist = (uint)EquipMask.WristWearRight, Bracelet = LeftWrist | RightWrist;
    private const uint NewPiece = 0x80000900, OnRight = 0x80000901, OnLeft = 0x80000902, Quest = 9_999;
    private static readonly HashSet<uint> NoQuest = [];

    private static PathwardenWear.WornPiece Worn(uint guid, uint location, uint coverage = 0, uint wcid = 1) => new(guid, wcid, $"piece {guid:X}", location, coverage);

    private static Func<uint, bool> PinnedOf(params uint[] guids) => guids.Contains;

    public static TheoryData<uint, uint, uint> Pairs => new() { { Ring, Right, Left }, { Bracelet, RightWrist, LeftWrist } };

    [Theory]
    [MemberData(nameof(Pairs))]
    public void One_piece_of_a_pair_comes_off_for_a_third_the_right_unless_it_is_pinned_and_none_when_both_are(uint valid, uint right, uint left)
    {
        var worn = new[] { Worn(OnRight, right), Worn(OnLeft, left) };

        var free = PathwardenWear.Plan(NewPiece, worn, 0, valid, NoQuest);
        Assert.Equal([OnRight], free.TakeOff.Select(t => t.Guid)); // one comes off, not both
        Assert.Null(free.Blocker);

        var rightPinned = PathwardenWear.Plan(NewPiece, worn, 0, valid, NoQuest, PinnedOf(OnRight));
        Assert.Equal([OnLeft], rightPinned.TakeOff.Select(t => t.Guid));
        Assert.Null(rightPinned.Blocker);

        Assert.Equal([OnRight], PathwardenWear.Plan(NewPiece, worn, 0, valid, NoQuest, PinnedOf(OnLeft)).TakeOff.Select(t => t.Guid));

        var both = PathwardenWear.Plan(NewPiece, worn, 0, valid, NoQuest, PinnedOf(OnRight, OnLeft));
        Assert.Empty(both.TakeOff);
        Assert.Equal(OnRight, both.Blocker?.Guid); // the side the wield would name, kept on
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void A_free_side_takes_nothing_off(uint valid, uint right, uint left)
    {
        Assert.Empty(PathwardenWear.Plan(NewPiece, [Worn(OnLeft, left)], 0, valid, NoQuest).TakeOff); // the right is free
        Assert.Empty(PathwardenWear.Plan(NewPiece, [Worn(OnRight, right)], 0, valid, NoQuest).TakeOff); // the left is free
        var pinnedRight = PathwardenWear.Plan(NewPiece, [Worn(OnRight, right)], 0, valid, NoQuest, PinnedOf(OnRight));
        Assert.Empty(pinnedRight.TakeOff);
        Assert.Null(pinnedRight.Blocker);
    }

    [Fact]
    public void A_piece_with_coverage_is_planned_by_its_coverage_and_a_pinned_piece_in_it_is_kept_on()
    {
        const uint Chest = 0x400, Abdomen = 0x800;
        var worn = new[] { Worn(0x80000911, 0x200, Chest), Worn(0x80000912, 0x400, Abdomen), Worn(0x80000913, Left) };

        Assert.Equal([0x80000911u, 0x80000912u], PathwardenWear.Plan(NewPiece, worn, Chest | Abdomen, 0x600, NoQuest).TakeOff.Select(t => t.Guid));

        var one = PathwardenWear.Plan(NewPiece, worn, Chest | Abdomen, 0x600, NoQuest, PinnedOf(0x80000912));
        Assert.Equal([0x80000911u], one.TakeOff.Select(t => t.Guid));
        Assert.Equal(0x80000912u, one.Blocker?.Guid);

        // the quest's own piece is the blocker before a pinned one
        var quest = PathwardenWear.Plan(NewPiece, [Worn(0x80000911, 0x200, Chest), Worn(0x80000912, 0x400, Abdomen, Quest)], Chest | Abdomen, 0x600, new HashSet<uint> { Quest }, PinnedOf(0x80000911));
        Assert.Empty(quest.TakeOff);
        Assert.Equal(0x80000912u, quest.Blocker?.Guid);
    }

    [Fact]
    public void The_slot_rule_counts_a_pinned_side_as_taken_and_names_the_side_not_pinned_when_both_are_taken()
    {
        static PlayerInventory Wearing(params uint[] locations)
        {
            var inventory = new PlayerInventory();
            inventory.Replace([], locations.Select((l, i) => new EquippedItem(0x80000920u + (uint)i, l, 0)), true);
            return inventory;
        }

        Assert.Equal(Right, WieldSlotChoice.Choose(Wearing(), Ring));
        Assert.Equal(Left, WieldSlotChoice.Choose(Wearing(), Ring, blocked: Right));
        Assert.Equal(Right, WieldSlotChoice.Choose(Wearing(Right, Left), Ring)); // both taken, none pinned: the right, as before
        Assert.Equal(Left, WieldSlotChoice.Choose(Wearing(Right, Left), Ring, blocked: Right));
        Assert.Equal(Right, WieldSlotChoice.Choose(Wearing(Right, Left), Ring, blocked: Left));
        Assert.Equal(Right, WieldSlotChoice.Choose(Wearing(Right, Left), Ring, blocked: Ring));
        Assert.Equal(LeftWrist, WieldSlotChoice.Choose(Wearing(RightWrist), Bracelet, blocked: RightWrist));
        Assert.Equal(0x200u, WieldSlotChoice.Choose(Wearing(0x200), 0x200, blocked: 0x200)); // no pair: the mask goes out whole
    }
}
