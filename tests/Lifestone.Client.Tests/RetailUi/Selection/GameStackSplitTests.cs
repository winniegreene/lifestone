using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Selection;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.RetailUi.Panels;
using Lifestone.Data.Tests;
using Lifestone.Net.Dispatch;
using Lifestone.Tests.Shared.Net;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Selection;

/// <summary>
/// The stack split on the toolbar's selection field (retail-gap S10, docs/retail-ui.md section 21.7): <c>gmToolbarUI::PostInit</c> (11.6096 0x004BF710) hides the box and the slider, <c>HandleSelectionChanged</c> (0x004C0010) shows them
/// for a stack above one with "N plural" and the whole stack, <c>ListenToElementMessage</c> (0x004BFB20) parses the box at its focus loss and reads the slider, Escape restores (<c>ListenToGlobalMessage</c> 0x004BF170), the split key
/// focuses the box (<c>RecvNotice_SplitStack</c> 0x004BDF30) and a new stack size resets the amount (<c>RecvNotice_ItemAttributesChanged</c> 0x004C0580). Over the real layout.
/// </summary>
public sealed class GameStackSplitTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    [RequiresLocalDatsFact]
    public void The_layout_has_retails_entry_box_and_slider_under_the_selection_field_and_the_field_has_the_stack_state()
    {
        using var g = StackRig.Enter(fixture, openPage: false);
        var field = g.Screen.Toolbar!.GetChildRecursive(GameSelection.FieldId)!;
        Assert.IsAssignableFrom<UiTextElement>(field.GetChildRecursive(GameStackSplit.EntryBoxId));
        Assert.IsAssignableFrom<UiScrollbar>(field.GetChildRecursive(GameStackSplit.SliderId));
        Assert.True(field.Desc.States.ContainsKey(GameStackSplit.StackStateId));
        Assert.NotEqual(0u, g.CoinClass); // WClassIDHelper::IsCoinstack's class resolves (enum 0x10000002 of group 12)
        Assert.Same(g.Split, g.Selection.Split);
    }

    [RequiresLocalDatsFact]
    public void The_box_and_slider_are_hidden_at_start_and_for_a_non_stack_and_shown_for_a_stack_with_its_size_and_no_health_query()
    {
        using var g = StackRig.Enter(fixture);
        Assert.False(g.Split.EntryBox!.Visible);
        Assert.False(g.Split.Slider!.Visible);
        g.Select(StackRig.Sword);
        Assert.False(g.Split.Shown);
        Assert.Equal(GameSelection.SelectedStateId, g.Selection.FieldState);
        Assert.Equal("Sword", g.Selection.NameText);

        var queries = g.Selection.Queries;
        g.Select(StackRig.Arrows);
        Assert.True(g.Split.Shown);
        Assert.True(g.Split.Slider.Visible);
        Assert.Equal("10 Arrows", g.Selection.NameText);
        Assert.Equal("10", g.Split.EntryBox.Text);
        Assert.Equal(1f, g.Split.Slider.Position);
        Assert.Equal(GameStackSplit.StackStateId, g.Selection.FieldState);
        Assert.Equal(queries, g.Selection.Queries); // no health query for a stack
        Assert.Equal(StackRig.Arrows, g.Split.Item);
        Assert.Equal(10, g.Split.SplitSize);
        Assert.Equal(10, g.Split.MaxSplitSize);
        Assert.False(g.Split.IsSplitting);

        g.Select(0);
        Assert.False(g.Split.Shown);
        Assert.Equal(0u, g.Split.Item);
    }

    [RequiresLocalDatsFact]
    public void A_single_object_is_named_with_its_material_and_without_a_hidden_admins_plus()
    {
        // HandleSelectionChanged (11.6096 0x004C0010) names every object with GetObjectName NAME_APPROPRIATE (0x0058F510), a stack of one too: the dats' "Gold" for ACE's MaterialType 0x3C goes in front, the HiddenAdmin
        // flag (0x40) drops the "+".
        using var g = StackRig.Enter(fixture);
        const uint Ring = 0x80000199;
        const uint Admin = 0x80000198;
        var ring = StackRig.Item(Ring, "Ring", 0x060011D0, 0x8);
        g.Create(ring with { Weenie = ring.Weenie with { MaterialType = 0x3C } });
        var admin = StackRig.Item(Admin, "+Sentinel", 0x060011D0, 0x10, container: null);
        g.Create(admin with { Weenie = admin.Weenie with { ObjectDescriptionFlags = RetailObjectName.HiddenAdminFlag } });
        g.Frames(1);

        g.Select(Ring);
        Assert.Equal("Gold Ring", g.Selection.NameText);
        g.Select(Admin);
        Assert.Equal("Sentinel", g.Selection.NameText);
    }

    [RequiresLocalDatsFact]
    public void A_carried_pyreal_stack_names_its_total_and_a_corpses_stack_does_not()
    {
        using var g = StackRig.Enter(fixture);
        g.Select(StackRig.Pyreal);
        Assert.Equal("250 Pyreals (of 250)", g.Selection.NameText);
        g.Select(StackRig.CorpseArrows);
        Assert.Equal("6 Arrows", g.Selection.NameText); // not owned: no "(of"
        Assert.True(g.Split.Shown);
    }

    [RequiresLocalDatsFact]
    public void Coins_arriving_in_another_stack_rewrite_the_total_and_keep_the_split()
    {
        using var g = StackRig.Enter(fixture);
        g.Select(StackRig.Pyreal);
        g.Split.SetAmount(100);
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(g.Context, AceWireWriters.PrivateUpdatePropertyInt(50, PlayerQualities.CoinValueProperty, 300), g.Handler).Outcome);
        g.Frames(1);
        Assert.Equal("250 Pyreals (of 300)", g.Selection.NameText); // retail keeps "(of 250)" (RecvNotice_ItemAttributesChanged 0x004C0580 reruns only for the stack's own size: --retail-stale-coin-total)
        Assert.Equal(100, g.Split.SplitSize); // the split the player set is kept
        Assert.Equal(250, g.Split.MaxSplitSize);
    }

    [RequiresLocalDatsFact]
    public void Typing_an_amount_and_losing_the_focus_sets_the_split_clamps_it_and_announces_it_once()
    {
        using var g = StackRig.Enter(fixture);
        g.Select(StackRig.Arrows);
        var changes = new List<(int, int)>();
        g.Split.Changed += (a, m) => changes.Add((a, m));
        var box = g.Split.EntryBox!;
        Assert.True(g.Split.BeginTyping());
        Assert.True(box.HasFocus);
        Assert.Equal("10", box.SelectedText); // the split key selects all
        Assert.True(g.Input.Character('7'));
        g.Input.Character('x');
        Assert.Equal("7", box.Text); // NumberInputFilter: digits only
        box.RelinquishFocus();
        Assert.Equal(7, g.Split.SplitSize);
        Assert.True(g.Split.IsSplitting);
        Assert.Equal(0.7f, g.Split.Slider!.Position, 3);
        Assert.Equal([(7, 10)], changes);
        Assert.Equal(7, g.Split.AmountFor(StackRig.Arrows));
        Assert.Equal(5, g.Split.AmountFor(StackRig.Arrows2)); // another stack moves whole
        Assert.Equal(1, g.Split.AmountFor(StackRig.Sword));

        box.TakeFocus();
        box.SetText("0");
        box.RelinquishFocus();
        Assert.Equal(1, g.Split.SplitSize);
        Assert.Equal("1", box.Text); // rewritten: clamped up

        box.TakeFocus();
        box.SetText("99999999999");
        box.RelinquishFocus();
        Assert.Equal(10, g.Split.SplitSize); // wcstoul saturates: the maximum, not 1
        Assert.Equal("10", box.Text);

        box.TakeFocus();
        box.SetText(string.Empty);
        box.RelinquishFocus();
        Assert.Equal(1, g.Split.SplitSize);
    }

    [RequiresLocalDatsFact]
    public void The_slider_sets_one_plus_its_position_times_the_stack()
    {
        using var g = StackRig.Enter(fixture);
        g.Select(StackRig.Arrows);
        var slider = g.Split.Slider!;
        slider.SetScrollbarPosition(0.5f);
        Assert.Equal(6, g.Split.SplitSize); // 1 + trunc(500 x 10 / 1000)
        Assert.Equal("6", g.Split.EntryBox!.Text);
        slider.SetScrollbarPosition(0f);
        Assert.Equal(1, g.Split.SplitSize);
        slider.SetScrollbarPosition(1f);
        Assert.Equal(10, g.Split.SplitSize);
    }

    [RequiresLocalDatsFact]
    public void Escape_in_the_focused_box_restores_the_shown_amount_and_changes_nothing()
    {
        using var g = StackRig.Enter(fixture);
        g.Select(StackRig.Arrows);
        Assert.True(g.Split.SetAmount(4));
        var announced = g.Split.Announced;
        var box = g.Split.EntryBox!;
        g.Split.BeginTyping();
        g.Input.Character('9');
        Assert.True(g.Input.KeyDown(DikScanCodes.Escape));
        Assert.False(box.HasFocus);
        Assert.Equal("4", box.Text);
        Assert.Equal(4, g.Split.SplitSize);
        Assert.Equal(announced, g.Split.Announced);
    }

    [RequiresLocalDatsFact]
    public void Enter_commits_the_typed_amount_and_a_digit_typed_into_the_box_uses_no_shortcut()
    {
        using var g = StackRig.Enter(fixture);
        g.Select(StackRig.Arrows);
        var mark = g.Mark();
        g.Split.BeginTyping();
        Assert.True(g.Input.KeyDown(DikScanCodes.D3)); // the shortcut key for slot 3 is not used while the box has the focus (ListenToGlobalMessage's else branch)
        g.Input.Character('3');
        g.Input.KeyDown(DikScanCodes.Return);
        if (g.Split.EntryBox!.HasFocus)
        {
            g.Split.EntryBox.RelinquishFocus(); // a box without 0xCC keeps the focus on Enter: the focus loss commits
        }

        Assert.Equal(3, g.Split.SplitSize);
        Assert.Equal(0, g.SentSince(mark));
    }

    [RequiresLocalDatsFact]
    public void A_new_stack_size_of_the_selected_stack_resets_the_amount_to_the_whole_stack()
    {
        using var g = StackRig.Enter(fixture);
        g.Select(StackRig.Arrows);
        g.Split.SetAmount(3);
        g.Handler.OnSetStackSize(g.Context, new SetStackSizeMsg(9, StackRig.Arrows, 8, 80));
        g.Frames(1);
        Assert.Equal(8, g.Split.MaxSplitSize);
        Assert.Equal(8, g.Split.SplitSize);
        Assert.Equal("8 Arrows", g.Selection.NameText);
        Assert.Equal("8", g.Split.EntryBox!.Text);
    }

    [RequiresLocalDatsFact]
    public void A_click_on_a_pack_stack_selects_it_for_the_whole_client_and_the_lists_follow_the_selection()
    {
        using var g = StackRig.Enter(fixture);
        var cell = StackRig.Cell(g.Page.PackList, StackRig.Arrows);
        g.Click(cell);
        g.Frames(1);
        Assert.Equal(StackRig.Arrows, g.Selected);
        Assert.Equal(StackRig.Arrows, g.Selection.Selected);
        Assert.True(g.Split.Shown);
        Assert.True(cell.IsSelected);

        g.Select(StackRig.Sword); // selected elsewhere (the world, the radar): the pack follows
        Assert.False(cell.IsSelected);
        Assert.True(StackRig.Cell(g.Page.PackList, StackRig.Sword).IsSelected);

        g.Select(StackRig.Corpse);
        Assert.Equal(0u, g.Page.PackList.SelectedItemId);
    }

    [Fact]
    public void The_entry_parse_reads_decimal_digits_saturates_and_reads_octal_only_with_the_flag()
    {
        Assert.Equal(7u, GameStackSplit.ParseAmount("007", octal: false));
        Assert.Equal(10u, GameStackSplit.ParseAmount("010", octal: false));
        Assert.Equal(uint.MaxValue, GameStackSplit.ParseAmount("99999999999", octal: false));
        Assert.Equal(0u, GameStackSplit.ParseAmount(string.Empty, octal: false));
        Assert.Equal(12u, GameStackSplit.ParseAmount("12ab", octal: false));
        Assert.Equal(8u, GameStackSplit.ParseAmount("010", octal: true)); // wcstoul base 0
        Assert.Equal(0u, GameStackSplit.ParseAmount("08", octal: true)); // stops at the 8: 0, so 1 after the clamp
        Assert.Equal(25u, GameStackSplit.ParseAmount("25", octal: true));
    }
}
