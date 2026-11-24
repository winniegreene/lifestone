using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The paperdoll's part selection flash (retail-gap slice S16): <c>gmPaperDollUI::GetSelectionMaskFromObject</c> (11.6096 0x004A4EC0), <c>ApplyPartSelectionLighting</c> (0x004A4010) and the flip machine of
/// <c>BeginPartSelectionLighting</c> (0x004A4FC0) / <c>UpdatePartSelectionLighting</c> (0x004A46D0): bright at once, dark 0.2 s later, the parts' own light 0.4 s after the selection.
/// </summary>
public sealed class PaperDollPartLightingTests
{
    private const uint Player = 0x50000001;
    private const uint Coat = 0x80000203;

    [Fact]
    public void The_selection_mask_is_the_whole_body_for_the_player_and_the_regions_an_item_is_on_top_of_else_nothing()
    {
        // A synthetic coat over chest, abdomen, upper and lower arm armour (0x200 | 0x400 | 0x800 | 0x1000): its regions 2, 4, 8, 0x10.
        var coat = new EquippedItem(Coat, 0x200 | 0x400 | 0x800 | 0x1000, 0);
        var ring = new EquippedItem(0x80000207, 0x80000, 0);
        var cap = new EquippedItem(0x80000202, 0x1, 0x1);
        var hood = new EquippedItem(0x80000210, 0x1, 0x8);
        IReadOnlyList<EquippedItem> worn = [coat, ring, cap, hood];
        Assert.Equal(PaperDollPartLighting.WholeBody, PaperDollPartLighting.SelectionMask(worn, Player, Player));
        Assert.Equal(0x2u | 0x4u | 0x8u | 0x10u, PaperDollPartLighting.SelectionMask(worn, Coat, Player));
        Assert.Equal(0u, PaperDollPartLighting.SelectionMask(worn, ring.Guid, Player)); // a ring covers no body region: no flash
        Assert.Equal(0x1u, PaperDollPartLighting.SelectionMask(worn, hood.Guid, Player)); // the hood's priority 8 is over the cap's 1
        Assert.Equal(0u, PaperDollPartLighting.SelectionMask(worn, cap.Guid, Player)); // the cap under it
        Assert.Equal(0u, PaperDollPartLighting.SelectionMask(worn, 0, Player));
        Assert.Equal(0u, PaperDollPartLighting.SelectionMask(worn, 0x80000299, Player)); // an item in a pack

        // The kit coat (weenie 6600: chest, upper arm and lower arm armour, no abdomen, GearKit.cs) gives 0x1A; the kit leggings (6606: abdomen, upper and lower leg) 0xC4.
        Assert.Equal(0x1Au, PaperDollPartLighting.SelectionMask([new EquippedItem(Coat, 0x200 | 0x800 | 0x1000, 0)], Coat, Player));
        Assert.Equal(0xC4u, PaperDollPartLighting.SelectionMask([new EquippedItem(Coat, 0x400 | 0x2000 | 0x4000, 0)], Coat, Player));
    }

    [Fact]
    public void Each_region_lights_retails_setup_parts()
    {
        int[] Parts(uint mask)
        {
            Span<int> buffer = stackalloc int[PaperDollPartLighting.MaxParts];
            var n = PaperDollPartLighting.PartsOf(mask, buffer);
            return buffer[..n].ToArray();
        }

        Assert.Equal([16], Parts(0x1));
        Assert.Equal([9], Parts(0x2));
        Assert.Equal([9], Parts(0x200));
        Assert.Equal([0], Parts(0x4));
        Assert.Equal([10, 13], Parts(0x8));
        Assert.Equal([11, 14], Parts(0x1000));
        Assert.Equal([1, 5], Parts(0x40));
        Assert.Equal([2, 6], Parts(0x4000));
        Assert.Equal([12, 15], Parts(0x20));
        Assert.Equal([3, 7, 4, 8], Parts(0x100));
        Assert.Equal([9, 0, 10, 13, 11, 14], Parts(0x1E)); // the synthetic coat
        Assert.Equal([9, 10, 13, 11, 14], Parts(0x1A)); // the kit coat
        Assert.Empty(Parts(PaperDollPartLighting.WholeBody)); // every part: the caller lights them all
        Assert.Equal(17, Parts(0x1FF | 0x7E00).Length); // all nine regions: 17 parts, the buffer's size
    }

    [Fact]
    public void The_flash_is_bright_at_once_dark_after_a_fifth_of_a_second_and_over_after_two()
    {
        var flash = new PaperDollPartLighting();
        Assert.False(flash.Begin(0, 10.0)); // mask 0: nothing
        Assert.False(flash.Running);

        Assert.True(flash.Begin(0x1A, 10.0));
        Assert.False(flash.TryGetCurrent(out _, out _)); // nothing applied before the first tick
        Assert.True(flash.Update(10.0));
        Assert.True(flash.TryGetCurrent(out var l, out var d));
        Assert.Equal((0.99f, 1.0f), (l, d));
        Assert.False(flash.Update(10.1));
        Assert.True(flash.Update(10.2));
        Assert.True(flash.TryGetCurrent(out l, out d));
        Assert.Equal((0f, 0.35f), (l, d));
        Assert.False(flash.Update(10.3));
        Assert.True(flash.Update(10.4));
        Assert.False(flash.TryGetCurrent(out _, out _));
        Assert.Equal((0, 0u), (flash.FlipCount, flash.Mask));
        Assert.False(flash.Update(11.0));
    }

    [Fact]
    public void A_new_selection_restarts_the_flash_and_a_mask_of_zero_lets_a_running_one_run_out()
    {
        var flash = new PaperDollPartLighting();
        flash.Begin(0x1A, 0.0);
        flash.Update(0.0);
        flash.Update(0.2); // low
        Assert.False(flash.Begin(0, 0.25)); // a ring selected: the flash runs on, on the old mask
        Assert.Equal((3, 0x1Au), (flash.FlipCount, flash.Mask));
        Assert.True(flash.Begin(0x1, 0.3)); // the cap selected: a new flash, high again at once
        Assert.True(flash.Update(0.3));
        Assert.True(flash.TryGetCurrent(out var l, out _));
        Assert.Equal(0.99f, l);
        Assert.Equal(0x1u, flash.Mask);
        flash.End();
        Assert.False(flash.Running);
    }
}
