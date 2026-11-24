using System.Numerics;
using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Radar;
using Lifestone.Client.RetailUi.Selection;

namespace Lifestone.Client.Tests.RetailUi.Selection;

/// <summary>
/// Retail's keyboard selection rules (<see cref="KeyboardSelectionRules"/>: <c>CPlayerSystem::SelectNext</c> 11.6096 0x00560710 and its helpers), Escape's chain
/// (<see cref="WorldEscapeRules"/>: <c>ClientUISystem::OnAction</c> 0x00565930) and the previous selection (<see cref="ObjectSelection.Previous"/>), docs/retail-ui.md section 10.1.
/// </summary>
public sealed class KeyboardSelectionRulesTests
{
    private const uint Player = 0x50000001;

    private static SelectionCandidate Obj(uint guid, float x, float y, float z = 0f, uint flags = RadarRules.PortalBit, uint itemType = 0x80, byte radar = 4, uint wielder = 0,
        uint state = 0, bool attackable = false, bool fellow = false, bool opened = false, bool inCell = true, bool removed = false) =>
        new(guid, new Vector3(x, y, z), flags, itemType, wielder, radar, state, true, inCell, removed, attackable, fellow, opened);

    private static uint Next(SelectionCandidate[] objs, uint reference, Vector3? at, bool closer, bool extreme, UiSelectionType type = UiSelectionType.CompassItem, bool outdoor = true,
        int combat = 1, bool ignoreWielded = false) =>
        KeyboardSelectionRules.SelectNext(objs, reference, at, closer, extreme, type, ignoreWielded, Player, combat, outdoor);

    private static readonly SelectionCandidate[] Three = [Obj(1, 0, 5), Obj(2, 0, 10), Obj(3, 0, 20)];

    [Fact]
    public void Extreme_closer_is_the_nearest_and_extreme_farther_the_farthest()
    {
        Assert.Equal(1u, Next(Three, 0, null, closer: true, extreme: true));
        Assert.Equal(3u, Next(Three, 0, null, closer: false, extreme: true));
    }

    [Fact]
    public void With_a_reference_closer_and_farther_are_one_sided_and_leave_the_reference_out()
    {
        Assert.Equal(1u, Next(Three, 2, new Vector3(0, 10, 0), closer: true, extreme: false));
        Assert.Equal(3u, Next(Three, 2, new Vector3(0, 10, 0), closer: false, extreme: false));
        Assert.Equal(0u, Next(Three, 3, new Vector3(0, 20, 0), closer: false, extreme: false)); // nothing beyond the farthest
    }

    [Fact]
    public void With_no_reference_next_selects_the_farthest_and_previous_the_nearest()
    {
        Assert.Equal(3u, Next(Three, 0, null, closer: false, extreme: false));
        Assert.Equal(1u, Next(Three, 0, null, closer: true, extreme: false));
        Assert.Equal(3u, Next(Three, 2, null, closer: false, extreme: false)); // a reference with no place in a cell is no reference
    }

    [Fact]
    public void Cycle_wraps_next_to_the_nearest_and_previous_to_the_farthest()
    {
        Assert.Equal(1u, KeyboardSelectionRules.Cycle(Three, 3, 3, new Vector3(0, 20, 0), closer: false, UiSelectionType.CompassItem, Player, 1, true));
        Assert.Equal(3u, KeyboardSelectionRules.Cycle(Three, 1, 1, new Vector3(0, 5, 0), closer: true, UiSelectionType.CompassItem, Player, 1, true));
        Assert.Equal(2u, KeyboardSelectionRules.Cycle(Three, 1, 1, new Vector3(0, 5, 0), closer: false, UiSelectionType.CompassItem, Player, 1, true));
    }

    [Fact]
    public void Equal_distances_are_ordered_by_id_and_the_height_weighs_one_point_two()
    {
        SelectionCandidate[] tie = [Obj(7, 0, 10), Obj(5, 10, 0)];
        Assert.Equal(5u, Next(tie, 0, null, closer: true, extreme: true));
        Assert.Equal(7u, Next(tie, 0, null, closer: false, extreme: true));
        Assert.True(KeyboardSelectionRules.Farther(1.0, 2, 1.0, 1));
        Assert.Equal(3.0 + (1.2 * 2.0), KeyboardSelectionRules.Distance(new Vector3(0, 3, -2)), 6);
        SelectionCandidate[] high = [Obj(1, 0, 5, z: 4), Obj(2, 0, 9)]; // 5 + 4.8 = 9.8 against 9
        Assert.Equal(2u, Next(high, 0, null, closer: true, extreme: true));
    }

    [Theory]
    [InlineData(true, 75f, true)]
    [InlineData(true, 75.01f, false)]
    [InlineData(false, 25f, true)]
    [InlineData(false, 25.5f, false)]
    public void The_candidates_lie_within_the_radar_radius_in_two_dimensions(bool outdoor, float distance, bool found)
    {
        SelectionCandidate[] one = [Obj(9, 0, distance, z: 40)];
        Assert.Equal(found ? 9u : 0u, Next(one, 0, null, closer: true, extreme: true, outdoor: outdoor));
    }

    [Fact]
    public void The_last_attacker_range_is_strict()
    {
        Assert.False(KeyboardSelectionRules.WithinRadarRange(new Vector3(0, 75, 0), outdoor: true));
        Assert.True(KeyboardSelectionRules.WithinRadarRange(new Vector3(0, 24.9f, 0), outdoor: false));
    }

    [Fact]
    public void The_type_rules_follow_SelectNext()
    {
        bool Is(SelectionCandidate c, UiSelectionType t, int combat = 1, bool ignoreWielded = false) => KeyboardSelectionRules.IsCandidate(c, t, ignoreWielded, Player, combat);

        // items: no wielder; no radar behaviour, or a portal, lifestone or bindstone
        Assert.True(Is(Obj(1, 0, 1, flags: 0, radar: 0), UiSelectionType.Item));
        Assert.False(Is(Obj(1, 0, 1, flags: 0, radar: 4), UiSelectionType.Item));
        Assert.True(Is(Obj(1, 0, 1, flags: KeyboardSelectionRules.LifeStoneBit), UiSelectionType.Item));
        Assert.True(Is(Obj(1, 0, 1, flags: KeyboardSelectionRules.BindStoneBit), UiSelectionType.Item));
        Assert.False(Is(Obj(1, 0, 1, flags: 0, radar: 0, wielder: 0x77), UiSelectionType.Item));

        // the compass: places or showable; in melee or missile only attackable non-fellow non-vendor objects that are not environment
        Assert.True(Is(Obj(1, 0, 1, flags: 0, radar: 2), UiSelectionType.CompassItem));
        Assert.False(Is(Obj(1, 0, 1, flags: 0, radar: 1), UiSelectionType.CompassItem));
        Assert.False(Is(Obj(1, 0, 1, flags: 0), UiSelectionType.CompassItem, combat: 2));
        Assert.True(Is(Obj(1, 0, 1, flags: 0, attackable: true), UiSelectionType.CompassItem, combat: 4));
        Assert.False(Is(Obj(1, 0, 1, flags: 0, attackable: true, fellow: true), UiSelectionType.CompassItem, combat: 2));
        Assert.False(Is(Obj(1, 0, 1, flags: RadarRules.VendorBit, attackable: true), UiSelectionType.CompassItem, combat: 2));
        Assert.False(Is(Obj(1, 0, 1, flags: 0, attackable: true, state: KeyboardSelectionRules.EnvironmentState), UiSelectionType.CompassItem, combat: 2));
        Assert.True(Is(Obj(1, 0, 1, flags: 0), UiSelectionType.CompassItem, combat: 8));

        // monsters, players, corpses
        Assert.True(Is(Obj(1, 0, 1, flags: 0, attackable: true), UiSelectionType.Monster));
        Assert.False(Is(Obj(1, 0, 1, flags: RadarRules.VendorBit, attackable: true), UiSelectionType.Monster));
        Assert.False(Is(Obj(1, 0, 1, flags: 0, attackable: true, radar: 0), UiSelectionType.Monster));
        Assert.False(Is(Obj(1, 0, 1, flags: 0, attackable: true, fellow: true), UiSelectionType.Monster));
        Assert.True(Is(Obj(1, 0, 1, flags: RadarRules.PlayerBit), UiSelectionType.Player));
        Assert.False(Is(Obj(1, 0, 1, flags: 0), UiSelectionType.Player));
        Assert.True(Is(Obj(1, 0, 1, flags: KeyboardSelectionRules.CorpseBit), UiSelectionType.UnopenedCorpse));
        Assert.False(Is(Obj(1, 0, 1, flags: KeyboardSelectionRules.CorpseBit, opened: true), UiSelectionType.UnopenedCorpse));

        // never: hidden from the UI, cloaked, out of a cell, being removed, the player, wielded by the player when asked
        Assert.False(Is(Obj(1, 0, 1, flags: RadarRules.PortalBit | RadarRules.UiHiddenBit), UiSelectionType.CompassItem));
        Assert.False(Is(Obj(1, 0, 1, state: KeyboardSelectionRules.CloakedState), UiSelectionType.CompassItem));
        Assert.False(Is(Obj(1, 0, 1, inCell: false), UiSelectionType.CompassItem));
        Assert.False(Is(Obj(1, 0, 1, removed: true), UiSelectionType.CompassItem));
        Assert.False(Is(Obj(Player, 0, 1), UiSelectionType.CompassItem));
        Assert.False(Is(Obj(1, 0, 1, wielder: Player), UiSelectionType.CompassItem, ignoreWielded: true));
        Assert.True(Is(Obj(1, 0, 1, wielder: Player), UiSelectionType.CompassItem));
    }

    [Theory]
    [InlineData(0u, 0u, 0u, 0u, 0u, true)] // none
    [InlineData(Player, 0u, 0x10u, 0u, 0u, true)] // the player
    [InlineData(2u, RadarRules.AttackableBit, 0x80u, 0u, 0u, false)] // not a creature
    [InlineData(2u, RadarRules.AttackableBit, 0x10u, 0u, 0u, true)]
    [InlineData(2u, RadarRules.AttackableBit, 0x10u, 0x5000000Au, 0u, false)] // a pet
    [InlineData(2u, 0u, 0x10u, 0u, 0u, false)] // a creature that is not attackable
    [InlineData(2u, RadarRules.FreePkBit, 0x10u, 0u, 0u, true)]
    [InlineData(2u, 0u, 0x10u, 0u, RadarRules.FreePkBit, true)]
    [InlineData(2u, RadarRules.PlayerBit | RadarRules.PlayerKillerBit, 0x10u, 0u, RadarRules.PlayerKillerBit, true)]
    [InlineData(2u, RadarRules.PlayerBit | RadarRules.PlayerKillerBit, 0x10u, 0u, 0u, false)]
    [InlineData(2u, RadarRules.PlayerBit | RadarRules.PkLiteBit, 0x10u, 0u, RadarRules.PkLiteBit, true)]
    [InlineData(2u, RadarRules.PlayerBit | RadarRules.AttackableBit, 0x10u, 0u, 0u, false)]
    public void Attackable_follows_ObjectIsAttackable(uint guid, uint flags, uint itemType, uint petOwner, uint playerFlags, bool attackable) =>
        Assert.Equal(attackable, KeyboardSelectionRules.IsAttackable(guid, flags, itemType, petOwner, Player, playerFlags));

    [Fact]
    public void The_fellow_cycle_wraps_as_retail_s_table_walk_does()
    {
        uint[] members = [11, 12, 13];
        Assert.Equal(11u, KeyboardSelectionRules.NextFellow(members, 99));
        Assert.Equal(12u, KeyboardSelectionRules.NextFellow(members, 11));
        Assert.Equal(11u, KeyboardSelectionRules.NextFellow(members, 13));
        Assert.Equal(13u, KeyboardSelectionRules.PreviousFellow(members, 99));
        Assert.Equal(13u, KeyboardSelectionRules.PreviousFellow(members, 11));
        Assert.Equal(12u, KeyboardSelectionRules.PreviousFellow(members, 13));
        Assert.Equal(0u, KeyboardSelectionRules.NextFellow([], 11));
        Assert.Equal(0u, KeyboardSelectionRules.PreviousFellow([], 11));
    }

    [Fact]
    public void The_previous_selection_is_the_old_id_on_every_change()
    {
        var selection = new ObjectSelection();
        selection.Select(0xA);
        Assert.Equal(0u, selection.Previous); // from nothing
        selection.Select(0xB);
        Assert.Equal(0xAu, selection.Previous);
        selection.Clear();
        Assert.Equal(0xBu, selection.Previous); // a clear keeps the cleared id
        selection.Select(0xC);
        Assert.Equal(0u, selection.Previous);
        selection.Reset();
        Assert.Equal((0u, 0u), (selection.Selected, selection.Previous));
    }

    [Theory]
    [InlineData(true, false, true, false, false, false, WorldEscapeStep.FinishJump, false, false, true)]
    [InlineData(false, true, false, false, true, true, WorldEscapeStep.RelinquishFocus, false, false, true)]
    [InlineData(false, false, true, false, true, true, WorldEscapeStep.EndTargetMode, false, false, true)]
    [InlineData(false, false, true, false, false, true, WorldEscapeStep.ClearSelection, false, false, true)]
    [InlineData(false, false, true, false, false, false, WorldEscapeStep.ToggleGameplayOptions, false, false, true)]
    [InlineData(false, false, false, false, false, true, WorldEscapeStep.StopCompletely, true, false, false)] // moving: stops, "Action interrupted", not taken
    [InlineData(false, false, true, true, false, true, WorldEscapeStep.StopCompletely, false, true, false)] // auto-repeat with the bar up: stops and aborts, the selection kept
    [InlineData(false, false, false, true, false, false, WorldEscapeStep.StopCompletely, true, true, false)]
    public void Escape_follows_ClientUISystem_OnAction(bool jump, bool focus, bool still, bool repeat, bool target, bool selected, WorldEscapeStep step, bool interrupted, bool abort, bool taken) =>
        Assert.Equal(new WorldEscapeVerdict(step, interrupted, abort, taken), WorldEscapeRules.Decide(new WorldEscapeState(jump, focus, still, repeat, target, selected)));
}
