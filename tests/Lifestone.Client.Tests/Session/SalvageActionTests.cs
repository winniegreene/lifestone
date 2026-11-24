using System.Collections.Immutable;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Actions.Trackers;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session;

/// <summary>Builds world rigs that hold salvage tools and salvageable items, with the weenie fields the client rules read.</summary>
internal static class SalvageRig
{
    public const uint Player = WorldActionRig.Player;
    public const uint Ust = 0x80000301;
    public const uint Axe = 0x80000302;
    public const uint Mace = 0x80000303;
    public const uint Leggings = 0x80000304;
    public const uint Bag = 0x80000305;
    public const uint Coins = 0x80000306;

    /// <summary>One held item: its guid, ItemType, MaterialType (null: none), Structure (null: none), description bits and name.</summary>
    public readonly record struct Held(uint Guid, uint ItemType, uint? Material = null, ushort? Structure = null, uint Flags = 0, string Name = "Item", sbyte? CombatUse = null, uint? ValidLocations = null, ushort? Stack = null);

    /// <summary>The rig of the action tests: a Ust, two Oak weapons (material 75), leggings of Armoredillo Hide (53) and a stack of coins in the main pack.</summary>
    public static WorldActionRig Standard() => Holding(
        new Held(Ust, SalvageRules.TinkeringToolType, Name: "Ust"),
        new Held(Axe, 1, 75, Name: "Stormwood Axe"),
        new Held(Mace, 1, 75, Name: "Stormwood Mace"),
        new Held(Leggings, 2, 53, Name: "Jaleh's Leggings"),
        new Held(Coins, 0x40, Name: "Pyreal", Stack: 100));

    public static WorldActionRig Holding(params Held[] items)
    {
        var r = new WorldActionRig();
        r.Describe(pack: [.. items.Select(static i => new ContentDesc(i.Guid, 0))]);
        foreach (var item in items)
        {
            Create(r, item);
        }

        return r;
    }

    public static void Create(WorldActionRig r, Held item, uint container = Player)
    {
        var basis = ReducerHarness.Create(item.Guid, ReducerHarness.Stamps(), null, name: item.Name, itemType: item.ItemType);
        var header = WeenieHeaderFlags.Container | (item.Material is null ? 0 : WeenieHeaderFlags.MaterialType) | (item.Structure is null ? 0 : WeenieHeaderFlags.Structure) | (item.Stack is null ? 0 : WeenieHeaderFlags.StackSize);
        r.H.R.Reducer.OnCreateObject(
            r.H.R.Context,
            basis with
            {
                Weenie = basis.Weenie with
                {
                    Header = header,
                    ContainerId = container,
                    MaterialType = item.Material,
                    Structure = item.Structure,
                    ObjectDescriptionFlags = item.Flags,
                    CombatUse = item.CombatUse,
                    ValidLocations = item.ValidLocations,
                    StackSize = item.Stack,
                },
            },
            isUpdate: false);
    }

    /// <summary>GameEvent 0x02B4 as ACE writes it, through the reducer.</summary>
    public static void Results(WorldActionRig r, uint skill, params (uint Material, double Workmanship, uint Units)[] results) =>
        r.H.R.Reducer.OnSalvageResults(r.H.R.Context, new GameEventHeader(Player, 9, GameEventTypes.SalvageOperationsResult), new SalvageResultsMsg(skill, [], [.. results.Select(static x => new SalvageResultEntry(x.Material, x.Workmanship, x.Units))], 0));
}

/// <summary>
/// The salvage window's actions: a Use of a held Ust is local and opens the panel (retail <c>CPlayerSystem::UsingItem</c> case 6, 11.6096
/// 0x00563D10), CreateTinkeringTool 0x027D and how ACE's answers end it (<c>Player_Crafting.HandleSalvaging</c>), and the reducer's 0x02B4.
/// </summary>
public sealed class SalvageActionTests
{
    [Fact]
    public void Use_of_a_held_Ust_sends_nothing_completes_Local_and_opens_the_panel()
    {
        var r = SalvageRig.Standard();
        var use = r.Api.Use(SalvageRig.Ust, ActionSource.Ui);
        r.Tick();

        Assert.Equal(ActionOutcomeKind.Local, use.Outcome!.Value.Kind);
        Assert.Equal(ActionKind.Use, use.Kind);
        Assert.Empty(r.H.Net.Of(FakeSendKind.Use));
        Assert.Equal(new SalvagePanelOpened(SalvageRig.Ust, ActionSource.Ui), Assert.Single(r.H.R.Of<SalvagePanelOpened>()));
    }

    [Fact]
    public void The_recorded_notice_replays_the_open()
    {
        var r = SalvageRig.Standard();

        ActionNotices.Publish(r.H.R.Bus, new Lifestone.Client.Session.Recording.RecordingNotice(ActionNotices.SalvagePanelOpened, SalvageRig.Ust, nameof(ActionSource.Automation)), 1.0);

        Assert.Equal([new SalvagePanelOpened(SalvageRig.Ust, ActionSource.Automation)], r.H.R.Of<SalvagePanelOpened>());
        Assert.True(ActionNotices.Owns(ActionNotices.SalvagePanelOpened));
    }

    [Fact]
    public void Use_of_anything_else_still_sends_0x0036()
    {
        var r = SalvageRig.Standard();

        r.Api.Use(SalvageRig.Axe, ActionSource.Ui);
        r.Tick();

        Assert.Single(r.H.Net.Of(FakeSendKind.Use));
        Assert.Empty(r.H.R.Of<SalvagePanelOpened>());
    }

    [Fact]
    public void OpenSalvagePanel_refuses_a_non_tool_and_an_object_not_held()
    {
        var r = SalvageRig.Standard();

        Assert.Equal(ActionOutcomeKind.Refused, r.Api.OpenSalvagePanel(SalvageRig.Axe, ActionSource.Ui).Outcome!.Value.Kind);
        Assert.Equal(ActionOutcomeKind.Refused, r.Api.OpenSalvagePanel(0x80000999, ActionSource.Ui).Outcome!.Value.Kind);
        Assert.Empty(r.H.R.Of<SalvagePanelOpened>());
    }

    [Fact]
    public void A_UI_open_skips_the_lanes_ready_test_and_any_other_caller_waits_for_the_inventory_lane()
    {
        // ACCWeenieObject::IsPlayerReadyToMakeInventoryRequest (11.6096 0x0058DE80) reads retail's own flags, which the UI's rule asks before a person's use comes here; the lanes stay the other callers' test.
        var r = SalvageRig.Holding(new SalvageRig.Held(SalvageRig.Ust, SalvageRules.TinkeringToolType, Name: "Ust"), new SalvageRig.Held(SalvageRig.Axe, 1, 75, Name: "Stormwood Axe"));
        r.Create(0x80000307, 12f, missile: false); // an item on the ground near the player
        var pick = r.Api.PickUp(0x80000307, 0, 0, ActionSource.Automation);
        r.Tick();
        Assert.False(pick.IsCompleted); // in flight on the Inventory lane: no server answer in this rig

        var automation = r.Api.OpenSalvagePanel(SalvageRig.Ust, ActionSource.Automation);
        Assert.Equal((ActionOutcomeKind.Refused, TradeLockText.OneAtATime), (automation.Outcome!.Value.Kind, automation.Outcome!.Value.Detail));
        Assert.Empty(r.H.R.Of<SalvagePanelOpened>());

        var ui = r.Api.OpenSalvagePanel(SalvageRig.Ust, ActionSource.Ui);
        Assert.Equal(ActionOutcomeKind.Local, ui.Outcome!.Value.Kind);
        Assert.Equal(new SalvagePanelOpened(SalvageRig.Ust, ActionSource.Ui), Assert.Single(r.H.R.Of<SalvagePanelOpened>()));
    }

    [Fact]
    public void Salvage_sends_0x027D_with_the_ids_and_a_0x02B4_confirms_it()
    {
        var r = SalvageRig.Standard();

        var salvage = r.Api.Salvage(SalvageRig.Ust, [SalvageRig.Mace, SalvageRig.Axe], ActionSource.Ui);
        r.Tick();
        var sent = Assert.Single(r.H.Net.Of(FakeSendKind.CreateTinkeringTool));
        Assert.Equal(SalvageRig.Ust, sent.Guid);
        Assert.Equal([SalvageRig.Mace, SalvageRig.Axe], sent.Items!.Select(static i => i.item));

        SalvageRig.Results(r, 40, (75, 8.0, 12));
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Confirmed, salvage.Outcome!.Value.Kind);
        Assert.Equal(1, r.H.State.SalvageRevision);
        var last = r.H.State.LastSalvage!;
        Assert.Equal((40u, 0), (last.Skill, last.AugBonus));
        Assert.Equal(new SalvageResultLine(75, 8.0, 12), Assert.Single(last.Results));
        Assert.Single(r.H.R.Of<SalvageResultsReceived>());
    }

    [Fact]
    public void Salvage_refuses_an_empty_list_and_tool_0_and_sends_nothing()
    {
        var r = SalvageRig.Standard();

        Assert.Equal(ActionOutcomeKind.Refused, r.Api.Salvage(SalvageRig.Ust, [], ActionSource.Ui).Outcome!.Value.Kind);
        Assert.Equal(ActionOutcomeKind.Refused, r.Api.Salvage(0, [SalvageRig.Axe], ActionSource.Ui).Outcome!.Value.Kind);
        r.Tick();
        Assert.Empty(r.H.Net.Of(FakeSendKind.CreateTinkeringTool));
    }

    [Theory]
    [InlineData(0x052Au)]
    [InlineData(0x04BDu)]
    [InlineData(0x04C2u)]
    public void ACE_s_tool_refusals_end_it_as_a_server_error(uint error)
    {
        var r = SalvageRig.Standard();
        var salvage = r.Api.Salvage(SalvageRig.Ust, [SalvageRig.Axe], ActionSource.Ui);
        r.Tick();

        r.WeenieError(error);
        r.Tick();
        Assert.Equal((ActionOutcomeKind.ServerError, error), (salvage.Outcome!.Value.Kind, salvage.Outcome.Value.Code));
    }

    [Fact]
    public void An_item_in_a_trade_is_noted_and_the_salvage_goes_on()
    {
        var r = SalvageRig.Standard();
        var salvage = r.Api.Salvage(SalvageRig.Ust, [SalvageRig.Axe, SalvageRig.Mace], ActionSource.Ui);
        r.Tick();

        r.WeenieError(SalvageTracker.ItemInTrade);
        r.Tick();
        Assert.Null(salvage.Outcome);
        SalvageRig.Results(r, 40, (75, 8.0, 6));
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Confirmed, salvage.Outcome!.Value.Kind);
        Assert.Contains("0x04C3", salvage.Outcome.Value.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void With_no_result_event_it_is_confirmed_once_every_sent_item_left_the_packs()
    {
        // ACE sends no 0x02B4 while the character squelches Salvaging text (Player_Crafting.HandleSalvaging), yet it consumes the items (0x0024).
        var r = SalvageRig.Standard();
        var salvage = r.Api.Salvage(SalvageRig.Ust, [SalvageRig.Axe, SalvageRig.Mace], ActionSource.Ui);
        r.Tick();

        r.H.R.Reducer.OnInventoryRemoveObject(r.H.R.Context, new InventoryRemoveObjectMsg(SalvageRig.Axe));
        r.Tick();
        Assert.Null(salvage.Outcome); // one item is still held
        r.H.R.Reducer.OnInventoryRemoveObject(r.H.R.Context, new InventoryRemoveObjectMsg(SalvageRig.Mace));
        r.Tick();
        Assert.Null(salvage.Outcome); // the grace for a 0x02B4 that comes in a later packet
        r.Tick(ActionPolicySalvage.ResultGraceSeconds + 0.1);
        Assert.Equal(ActionOutcomeKind.Confirmed, salvage.Outcome!.Value.Kind);
        Assert.Contains("no result event", salvage.Outcome.Value.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_item_refused_as_in_a_trade_is_the_server_s_refusal()
    {
        var r = SalvageRig.Standard();
        var salvage = r.Api.Salvage(SalvageRig.Ust, [SalvageRig.Axe, SalvageRig.Mace], ActionSource.Ui);
        r.Tick();

        r.WeenieError(SalvageTracker.ItemInTrade);
        r.WeenieError(SalvageTracker.ItemInTrade);
        r.Tick();
        Assert.Equal((ActionOutcomeKind.ServerError, SalvageTracker.ItemInTrade), (salvage.Outcome!.Value.Kind, salvage.Outcome.Value.Code));
    }

    [Fact]
    public void Nothing_salvaged_times_out()
    {
        var r = SalvageRig.Standard();
        var salvage = r.Api.Salvage(SalvageRig.Ust, [SalvageRig.Axe], ActionSource.Ui);
        r.Tick();

        r.Tick(ActionPolicySalvage.Seconds + 1);
        Assert.Equal(ActionOutcomeKind.TimedOut, salvage.Outcome!.Value.Kind);
    }
}

/// <summary>
/// The trade-state lock: while an object's trade state is set, the Action API refuses what retail's <c>ItemHolder</c> refuses
/// (<c>AttemptPlaceIn3D</c> 0x00589430, <c>AttemptToPlaceInContainer_IsContainerLegal</c> 0x005887E0, <c>IsMergeAttemptLegal</c> 0x00587D60,
/// <c>TargetCompatibleWithObject</c> 0x00588350, <c>UseObject</c> 0x005898B0), each with retail's line and nothing sent.
/// </summary>
public sealed class TradeLockTests
{
    private const uint Npc = 0x50000777;

    [Fact]
    public void SetTradeState_is_local_and_sends_nothing()
    {
        var r = SalvageRig.Standard();
        var sends = r.H.Net.Sends.Count;

        var set = r.Api.SetTradeState(SalvageRig.Axe, 1);

        Assert.Equal(ActionOutcomeKind.Local, set.Outcome!.Value.Kind);
        Assert.True(r.H.State.TradeStates.IsTrading(SalvageRig.Axe));
        Assert.Equal(sends, r.H.Net.Sends.Count);
        r.Api.SetTradeState(SalvageRig.Axe, 0);
        Assert.Equal(0, r.H.State.TradeStates.Count);
    }

    [Fact]
    public void A_locked_item_is_refused_with_retail_s_lines_and_nothing_is_sent()
    {
        var r = SalvageRig.Standard();
        r.Api.SetTradeState(SalvageRig.Leggings, 1);
        r.Api.SetTradeState(SalvageRig.Coins, 1);
        var sends = r.H.Net.SendsBesidesTheSetupQuery;

        Assert.Equal("You are trading the Jaleh's Leggings, it cannot be dropped", Refusal(r.Api.Drop(SalvageRig.Leggings)));
        Assert.Equal("You are trading the Jaleh's Leggings, it cannot be dropped", Refusal(r.Api.Give(Npc, SalvageRig.Leggings, 1)));
        Assert.Equal("You are trading the Pyreal, it cannot be dropped", Refusal(r.Api.SplitTo3D(SalvageRig.Coins, 10)));
        Assert.Equal("You cannot merge items while they are being traded.", Refusal(r.Api.MergeStack(SalvageRig.Coins, SalvageRig.Bag, 1)));
        Assert.Equal("You cannot merge items while they are being traded.", Refusal(r.Api.MergeStack(SalvageRig.Bag, SalvageRig.Coins, 1)));
        Assert.Equal("You can't use the Stormwood Axe on an item you are trading", Refusal(r.Api.UseRecipe(SalvageRig.Axe, SalvageRig.Leggings))); // TargetCompatibleWithObject names the tool
        Assert.Equal("You can't use the Stormwood Axe on an item you are trading", Refusal(r.Api.UseManaStone(SalvageRig.Axe, SalvageRig.Leggings)));
        Assert.Equal("You can't use the Stormwood Axe on an item you are trading", Refusal(r.Api.UseWithTarget(SalvageRig.Axe, SalvageRig.Leggings)));
        Assert.Equal("You cannot use the Jaleh's Leggings because you are trading it", Refusal(r.Api.Use(SalvageRig.Leggings, ActionSource.Ui)));
        r.Tick();
        Assert.Equal(sends, r.H.Net.SendsBesidesTheSetupQuery);
        Assert.Equal(9, r.H.R.Of<ItemRefusalLine>().Count); // each line goes to the spew box
        Assert.Equal(new ItemRefusalLine(SalvageRig.Leggings, "You cannot use the Jaleh's Leggings because you are trading it"), r.H.R.Of<ItemRefusalLine>()[^1]);
    }

    [Fact]
    public void A_listed_tool_stone_or_bag_is_refused_as_the_thing_used()
    {
        // ItemHolder::UseObject (0x005898B0) tests the used object itself before TargetCompatibleWithObject tests the target.
        var r = SalvageRig.Standard();
        r.Api.SetTradeState(SalvageRig.Mace, 1);

        Assert.Equal("You cannot use the Stormwood Mace because you are trading it", Refusal(r.Api.UseWithTarget(SalvageRig.Mace, SalvageRig.Axe)));
        Assert.Equal("You cannot use the Stormwood Mace because you are trading it", Refusal(r.Api.UseManaStone(SalvageRig.Mace, SalvageRig.Axe)));
        Assert.Equal("You cannot use the Stormwood Mace because you are trading it", Refusal(r.Api.UseRecipe(SalvageRig.Mace, SalvageRig.Axe)));
    }

    [Fact]
    public void The_item_uses_tool_on_a_target_is_refused_as_the_other_targeted_uses_are()
    {
        // UseOnTarget (the UI's tool on a target) is ItemHolder::UseObject's targeted path: the tool is tested first, then TargetCompatibleWithObject (0x00588350) tests the target and names the tool.
        var r = SalvageRig.Standard();
        r.Api.SetTradeState(SalvageRig.Leggings, 1);
        var sends = r.H.Net.SendsBesidesTheSetupQuery;

        Assert.Equal("You can't use the Stormwood Axe on an item you are trading", Refusal(r.Api.UseOnTarget(SalvageRig.Axe, SalvageRig.Leggings)));
        Assert.Equal("You cannot use the Jaleh's Leggings because you are trading it", Refusal(r.Api.UseOnTarget(SalvageRig.Leggings, SalvageRig.Axe)));
        r.Tick();
        Assert.Equal(sends, r.H.Net.SendsBesidesTheSetupQuery);
        Assert.Equal(2, r.H.R.Of<ItemRefusalLine>().Count);
    }

    [Fact]
    public void A_listed_item_moves_freely_but_nothing_moves_into_a_listed_container()
    {
        // ItemHolder::AttemptToPlaceInContainer_IsContainerLegal (0x005887E0) tests the destination's trade state and names it; IsItemLegal has no trade test.
        var r = SalvageRig.Standard();
        SalvageRig.Create(r, new SalvageRig.Held(SalvageRig.Bag, 0x200, 75, Name: "Oak Pack"));
        r.Api.SetTradeState(SalvageRig.Leggings, 1);
        r.Api.SetTradeState(SalvageRig.Bag, 1);

        Assert.Null(r.Api.MoveToPack(SalvageRig.Leggings, 0, 0).Outcome);
        Assert.Equal("The Oak Pack is being traded", Refusal(r.Api.MoveToPack(SalvageRig.Axe, SalvageRig.Bag, 0)));
        Assert.Equal("The Oak Pack is being traded", Refusal(r.Api.SplitToContainer(SalvageRig.Coins, SalvageRig.Bag, 0, 10)));
        Assert.Equal("The Oak Pack is being traded", Refusal(r.Api.MoveToPack(0x80000999, SalvageRig.Bag, 0))); // a pick-up into it, too
    }

    [Fact]
    public void A_use_that_wields_or_wears_a_listed_item_is_not_refused()
    {
        // UseObject skips the trade test when DetermineUseResult answers 2 to 7; a WieldLeft wield is 8 and is refused.
        var r = SalvageRig.Holding(
            new SalvageRig.Held(SalvageRig.Axe, 1, 75, Name: "Stormwood Axe", CombatUse: 1),
            new SalvageRig.Held(SalvageRig.Mace, 1, 75, Name: "Stormwood Mace", CombatUse: 1, Flags: SalvageRules.WieldLeftFlag),
            new SalvageRig.Held(SalvageRig.Leggings, 2, 53, Name: "Jaleh's Leggings", ValidLocations: 0x00000100));
        r.Api.SetTradeState(SalvageRig.Axe, 1);
        r.Api.SetTradeState(SalvageRig.Mace, 1);
        r.Api.SetTradeState(SalvageRig.Leggings, 1);

        Assert.Equal(3, SalvageRules.HeldUseResult(r.H.State, SalvageRig.Axe));
        Assert.Equal(8, SalvageRules.HeldUseResult(r.H.State, SalvageRig.Mace));
        Assert.Equal(4, SalvageRules.HeldUseResult(r.H.State, SalvageRig.Leggings));
        Assert.Null(r.Api.Use(SalvageRig.Axe, ActionSource.Ui).Outcome);
        Assert.Null(r.Api.Use(SalvageRig.Leggings, ActionSource.Ui).Outcome);
        Assert.Equal("You cannot use the Stormwood Mace because you are trading it", Refusal(r.Api.Use(SalvageRig.Mace, ActionSource.Ui)));
    }

    [Fact]
    public void Cleared_or_never_set_the_same_calls_send_as_before()
    {
        var r = SalvageRig.Standard();
        r.Api.SetTradeState(SalvageRig.Leggings, 1);
        r.Api.SetTradeState(SalvageRig.Leggings, 0);

        Assert.Null(r.Api.Drop(SalvageRig.Leggings).Outcome);
        Assert.Null(r.Api.Use(SalvageRig.Mace, ActionSource.Ui).Outcome);
        r.Tick();
        Assert.Single(r.H.Net.Of(FakeSendKind.DropItem));
        Assert.Single(r.H.Net.Of(FakeSendKind.Use));
    }

    [Fact]
    public void A_deleted_object_loses_its_state_and_leaving_the_world_clears_the_store()
    {
        var r = SalvageRig.Standard();
        r.Api.SetTradeState(SalvageRig.Axe, 1);
        r.Api.SetTradeState(SalvageRig.Mace, 1);

        r.H.R.Reducer.OnDeleteObject(r.H.R.Context, new DeleteObjectMsg(SalvageRig.Axe, 1));
        Assert.False(r.H.State.TradeStates.IsTrading(SalvageRig.Axe));
        Assert.True(r.H.State.TradeStates.IsTrading(SalvageRig.Mace));

        r.H.R.Reducer.OnCharacterLogOff(r.H.R.Context);
        Assert.Equal(0, r.H.State.TradeStates.Count);
    }

    private static string Refusal(ActionHandle handle)
    {
        Assert.Equal(ActionOutcomeKind.Refused, handle.Outcome!.Value.Kind);
        return handle.Outcome.Value.Detail ?? string.Empty;
    }
}
