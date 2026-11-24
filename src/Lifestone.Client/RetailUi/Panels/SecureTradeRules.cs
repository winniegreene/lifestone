using System.Globalization;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>What <see cref="SecureTradeRules.Acceptable"/> says of an item dragged onto the trade window's own list (<c>gmSecureTradeUI::DragItemAcceptable</c>, 11.6096 0x004CB290).</summary>
public enum TradeDropVerdict
{
    /// <summary>The item may be offered.</summary>
    Ok,

    /// <summary>The object is not known.</summary>
    Missing,

    /// <summary>The player does not carry it ("You can only trade items you are carrying").</summary>
    NotCarried,

    /// <summary>It is already in the player's list (refused silently).</summary>
    AlreadyListed,
}

/// <summary>What a drop onto the trade window's own list does (<c>gmSecureTradeUI::AcceptDragObject</c>, 11.6096 0x004CB630).</summary>
public enum TradeDropPlan
{
    /// <summary>Refused (<see cref="SecureTradeRules.Acceptable"/> said no).</summary>
    Refuse,

    /// <summary>The whole stack (or the item) is added, its contents for a pack (<c>AddItem</c> with addContents).</summary>
    AddWhole,

    /// <summary>A partial stack: split into the pack first, then the new stack is added when it appears.</summary>
    SplitFirst,
}

/// <summary>
/// The secure trade window's rules, pure and unit-tested: <c>gmSecureTradeUI</c>'s (11.6096 0x004CA2F0 to 0x004CBA70) and the use and drop
/// rules that open a trade (<c>ItemHolder::DetermineUseResult</c> 0x00589290, <c>ClientTradeSystem::AttemptToOpenTradeNegotiations</c> 0x0056EC90).
/// </summary>
public static class SecureTradeRules
{
    /// <summary>How often the partner's range is checked while the window shows (seconds; <c>gmSecureTradeUI::RecvNotice_RegisterTrade</c> 0x004CB1B0's <c>RegisterObjectRangeHandler</c> call).</summary>
    public const double RangeCheckSeconds = 1.0;

    /// <summary>How far the partner may be before the trade closes (metres, cylinder distance; the same call).</summary>
    public const float RangeMetres = 5.0f;

    /// <summary>BF_PLAYER, bit 0x8 of the public weenie description's bitfield (<c>ACCWeenieObject::IsPlayer</c> 0x0058D6C0).</summary>
    public const uint PlayerFlag = WorldObjectTable.PlayerFlag;

    /// <summary>"You are already trading with someone else." (<c>ClientTradeSystem::AttemptToTradeItem</c> 0x0056ED30).</summary>
    public const string OtherTradeLine = "You are already trading with someone else.";

    /// <summary>"Trading contents of %s" (<c>gmSecureTradeUI::AddItem</c> 0x004CB370).</summary>
    public const string ContentsLineFormat = "Trading contents of {0}";

    /// <summary>"Splitting the %s before trading them" (<c>gmSecureTradeUI::AcceptDragObject</c> 0x004CB630).</summary>
    public const string SplittingLineFormat = "Splitting the {0} before trading them";

    /// <summary>"Cannot split the stack to trade it" (<c>gmSecureTradeUI::AcceptDragObject</c> 0x004CB630).</summary>
    public const string CannotSplitLine = "Cannot split the stack to trade it";

    /// <summary>"You must split the stack before trading it." (<c>gmSecureTradeUI::TradeAnItemForDummies</c> 0x004CB940).</summary>
    public const string MustSplitLine = "You must split the stack before trading it.";

    /// <summary>"You are trading the %s, it cannot be dropped" (<c>ItemHolder::AttemptPlaceIn3D</c> 0x00589430).</summary>
    public const string TradingNoDropLineFormat = "You are trading the {0}, it cannot be dropped";

    /// <summary>
    /// <c>gmSecureTradeUI::UpdateTradeButtonState</c> (11.6096 0x004CA2F0): with no cell in either list a Normal or Highlight button is ghosted; a ghosted button with any cell becomes Normal; any other state stays.
    /// </summary>
    /// <param name="now">The button's state now (<see cref="UiStateIds"/>).</param>
    /// <param name="cells">The cells of both lists.</param>
    public static uint NextButtonState(uint now, int cells)
    {
        if (cells == 0 && now is UiStateIds.Normal or UiStateIds.Highlight)
        {
            return UiStateIds.Ghosted;
        }

        return cells > 0 && now == UiStateIds.Ghosted ? UiStateIds.Normal : now;
    }

    /// <summary>The trade button's state for the model: Highlight while the player has accepted, else Normal (retail's <c>RecvNotice_AcceptTrade</c> 0x004CA8D0), then <see cref="NextButtonState"/>.</summary>
    public static uint ButtonStateFor(bool accepted, int cells) => NextButtonState(accepted ? UiStateIds.Highlight : UiStateIds.Normal, cells);

    /// <summary>The partner's light: state 6 while the partner has accepted, else ghosted 0x0D (<c>RecvNotice_AcceptTrade</c>, <c>RecvNotice_DeclineTrade</c> 0x004CA960).</summary>
    public static uint LightStateFor(bool partnerAccepted) => partnerAccepted ? UiStateIds.Highlight : UiStateIds.Ghosted;

    /// <summary>
    /// <c>ItemHolder::DetermineUseResult</c> (11.6096 0x00589290) answering 5 (open a trade): the object exists and is not the player, lies in the world (not in a container, not
    /// wielded), has an items or containers capacity, is not useable (<c>ItemUses::IsUseable</c> is true when bit 0 of the useability is clear, so <c>Usable</c> must be present with bit 0
    /// set; ACE sends players 1) and carries BF_PLAYER. A missing or zero <c>Usable</c> is useable in retail: an ordinary Use.
    /// </summary>
    public static bool OpensTrade(GameState state, uint guid)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (guid == 0 || guid == state.Self.Guid || !state.Objects.TryGet(guid, out var o))
        {
            return false;
        }

        if (o.ContainerId is > 0 || o.WielderId is > 0 || !o.HasCapacity())
        {
            return false;
        }

        return o.UsableOf() is { } usable && (usable & 1) != 0 && (o.DescriptionFlags & PlayerFlag) != 0;
    }

    /// <summary>The DragItemOnPlayerOpensSecureTrade option: character option word 1 bit 0x4000000 (<c>PlayerModule::DragItemOnPlayerOpensSecureTrade</c> 0x005D41B0; <c>PlayerOptionTable</c>).</summary>
    public const uint DragOnPlayerTradesOption = 0x4000000;

    /// <summary>
    /// <c>ItemHolder::AttemptPlaceIn3D</c>'s trade branch (11.6096 0x00589430): with DragItemOnPlayerOpensSecureTrade on and a target that is another player (BF_PLAYER, the slot-4 test), a drop on it trades the item.
    /// Off, retail's branch for a creature-typed target is a give (<c>UIAttemptGive</c> 0x0058E450: <see cref="GamePlaceRules.WorldDrop"/>'s <see cref="PlaceKind.Give"/>).
    /// </summary>
    public static bool DropTrades(GameState state, uint target)
    {
        ArgumentNullException.ThrowIfNull(state);
        return (state.Self.Qualities.CharacterOptions1 & DragOnPlayerTradesOption) != 0 && target != 0 && target != state.Self.Guid
            && state.Objects.TryGet(target, out var o) && (o.DescriptionFlags & PlayerFlag) != 0;
    }

    /// <summary>True when the player is in peace mode for a trade (<c>AttemptToOpenTradeNegotiations</c>: combat mode 1); a mode not sent yet (0) is left to the server.</summary>
    public static bool InPeace(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var mode = state.Self.Qualities.CombatMode;
        return mode is 0 or CombatModes.NonCombat;
    }

    /// <summary>
    /// <c>gmSecureTradeUI::DragItemAcceptable</c> (11.6096 0x004CB290): the object must exist, the player must carry it and it must not be listed already. Retail tests its own list's cells
    /// (<c>ItemList_IsInList</c>), which hold the adds still waiting for the server: <paramref name="pending"/> names those.
    /// </summary>
    /// <param name="state">The session's state.</param>
    /// <param name="item">The dragged item.</param>
    /// <param name="pending">The window's adds not answered yet, or null.</param>
    public static TradeDropVerdict Acceptable(GameState state, uint item, IReadOnlySet<uint>? pending = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (item == 0 || !state.Objects.TryGet(item, out _))
        {
            return TradeDropVerdict.Missing;
        }

        if (!state.Self.Inventory.Contains(item))
        {
            return TradeDropVerdict.NotCarried;
        }

        return Listed(state, item, pending) ? TradeDropVerdict.AlreadyListed : TradeDropVerdict.Ok;
    }

    /// <summary>True when <paramref name="item"/> is in the player's list or among the window's <paramref name="pending"/> adds.</summary>
    public static bool Listed(GameState state, uint item, IReadOnlySet<uint>? pending)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Trade.IsMine(item) || pending?.Contains(item) == true;
    }

    /// <summary>
    /// <c>gmSecureTradeUI::AcceptDragObject</c> (11.6096 0x004CB630): refused when not acceptable; a split amount below the stack splits first (<c>GenItemHolder::splitSize</c> against
    /// <c>maxSplitSize</c>); else the whole.
    /// </summary>
    /// <param name="state">The session's state.</param>
    /// <param name="item">The dropped item.</param>
    /// <param name="splitAmount">The drag's split amount, or null when the drag carries none (the whole stack).</param>
    /// <param name="pending">The window's adds not answered yet, or null.</param>
    public static TradeDropPlan Plan(GameState state, uint item, int? splitAmount, IReadOnlySet<uint>? pending = null)
    {
        if (Acceptable(state, item, pending) != TradeDropVerdict.Ok)
        {
            return TradeDropPlan.Refuse;
        }

        var stack = state.Objects.TryGet(item, out var o) ? o.StackSizeOr1() : 1u;
        return splitAmount is { } amount && amount > 0 && amount < stack ? TradeDropPlan.SplitFirst : TradeDropPlan.AddWhole;
    }

    /// <summary>
    /// Where <c>gmSecureTradeUI::AcceptDragObject</c> (11.6096 0x004CB630) splits a part of a stack before its offer: <c>ItemHolder::AttemptToPlaceInContainer</c> (0x00588F70) into the player with the stack's own
    /// container preferred and no auto-merge, so the stack's own pack, else the main pack, else the first side pack with room. A refusal carries that walk's line ("Backpack is completely full!"), which retail prints before
    /// <see cref="CannotSplitLine"/>. A container listed in the trade (or among <paramref name="pending"/>) takes nothing. <paramref name="materialName"/> names a material in the walk's lines (null names none).
    /// </summary>
    public static PlaceVerdict SplitDestination(GameState state, uint stack, int amount, IReadOnlySet<uint>? pending = null, Func<uint, string?>? materialName = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        var own = state.Objects.TryGet(stack, out var o) ? o.ContainerId ?? 0 : 0;
        return GamePlaceRules.ChooseContainer(state, stack, GamePlaceRules.PlayerOf(state), own, autoMerge: false, 0, amount, guid => Listed(state, guid, pending), materialName);
    }

    /// <summary>"Splitting the %s before trading them" for <paramref name="stack"/>, named with NAME_APPROPRIATE as <c>AcceptDragObject</c> names it (the plural above one, the material in front through <paramref name="materialName"/>; null names none).</summary>
    public static string SplittingLine(GameState state, uint stack, Func<uint, string?>? materialName = null) =>
        string.Format(CultureInfo.InvariantCulture, SplittingLineFormat, GamePlaceRules.NameOf(state, stack, materialName));

    /// <summary>
    /// <c>gmSecureTradeUI::AddItem</c>'s contents rule (11.6096 0x004CB370): an item that holds nothing is itself; a pack that holds items gives its direct items that hold nothing
    /// themselves and are not listed yet (<paramref name="pending"/> counts as listed), in the pack's order (each <c>AddItem</c> without contents); a pack whose items all hold something gives none.
    /// </summary>
    public static IReadOnlyList<uint> ItemsToAdd(GameState state, uint item, IReadOnlySet<uint>? pending = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        var inventory = state.Self.Inventory;
        var contents = inventory.ItemsIn(item);
        if (contents.Count == 0 || item == state.Self.Guid)
        {
            return Listed(state, item, pending) ? [] : [item];
        }

        var items = new List<uint>(contents.Count);
        foreach (var entry in contents)
        {
            if (inventory.ItemsIn(entry.Guid).Count == 0 && !Listed(state, entry.Guid, pending))
            {
                items.Add(entry.Guid);
            }
        }

        return items;
    }

    /// <summary>True when <paramref name="item"/> holds items (a pack with contents: retail's "Trading contents of" line).</summary>
    public static bool HoldsItems(GameState state, uint item)
    {
        ArgumentNullException.ThrowIfNull(state);
        return item != state.Self.Guid && state.Self.Inventory.ItemsIn(item).Count > 0;
    }

    /// <summary>
    /// The range watch's verdict (<c>CPlayerSystem::CalculateObjectRangeChecks</c> 0x005600D0 over <c>ACCWeenieObject::ObjectsInRange</c> 0x0058CFD0): a missing partner is an exit; a known
    /// distance beyond <see cref="RangeMetres"/> is an exit; an unknown distance (no bodies) is not (the caller logs it).
    /// </summary>
    public static bool ShouldClose(float? distance, bool partnerKnown) => !partnerKnown || distance is > RangeMetres;
}
