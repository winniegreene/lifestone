using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The toolbar's inventory button as a drop target (retail-gap S10, docs/retail-ui.md section 23.10): <c>gmToolbarUI::ListenToElementMessage</c> (11.6096 0x004BFB20) sends a release over 0x100001B1 to
/// <c>gmToolbarUI::HandleDropRelease</c> (0x004BF450) and a drag over it to <c>HandleInventoryButtonDragOver</c> (0x004BDE10): over it an item drag puts the overlay 0x1000046C in state 0x10000046, leaving puts it back to 0x1000003F;
/// a release of a held item runs <c>CPlayerSystem::PlaceInBackpack</c> (0x0055E5E0: the open side pack first unless MainPackPreferred, merging onto a matching stack, a ghosted pending cell at the pack's first cell), of an item not held
/// (a corpse's) <c>ItemHolder::AttemptToPlaceInContainer</c> into the player with auto-merge and no pending cell.
/// </summary>
public sealed class GameToolbarPackDrop(UiLoginContext context, UiElement? overlay) : IUiDropTarget, IUiDropHover
{
    /// <summary>The toolbar's inventory button.</summary>
    public const uint InventoryButtonId = 0x100001B1;

    /// <summary>The button's drag overlay.</summary>
    public const uint OverlayId = 0x1000046C;

    /// <summary>The overlay's state while an item drag is over the button.</summary>
    public const uint OverState = 0x10000046;

    /// <summary>The overlay's state otherwise.</summary>
    public const uint RestState = 0x1000003F;

    /// <summary>What the drops share; the S10 wiring gives every target one instance.</summary>
    public GameDropState Shared { get; set; } = new();

    /// <summary>The last move a drop sent, or null.</summary>
    public ActionHandle? LastAction { get; private set; }

    /// <summary>The overlay's state now (0 without an overlay).</summary>
    public uint OverlayState => overlay?.State ?? 0;

    /// <inheritdoc/>
    public bool HighlightsCell => false;

    /// <inheritdoc/>
    public bool Accepts(in UiDragPayload drag, UiItem? cell) => drag.ItemId != 0; // drop flags without 0xE: an item, not a spell, a shortcut or a vendor's icon

    /// <inheritdoc/>
    public string? Refusal(in UiDragPayload drag, UiItem? cell) => "a spell or a shortcut does not go into the pack";

    /// <inheritdoc/>
    public void Drop(in UiDragPayload drag, UiItem? cell)
    {
        var session = context.Session;
        var split = drag.Amount > 0 ? drag.Amount : GamePlaceRules.StackOf(session.State, drag.ItemId).Stack;
        if (session.State.Self.Inventory.Find(drag.ItemId).Held)
        {
            LastAction = GameDrops.PlaceInBackpack(context, Shared, drag.ItemId, split);
        }
        else
        {
            if (!GamePlaceRules.ReadyForUiMove(session, Shared.LastMove, out var busy))
            {
                Shared.Say(busy);
                return;
            }

            var verdict = GamePlaceRules.ChooseContainer(session.State, drag.ItemId, GamePlaceRules.PlayerOf(session.State), 0, autoMerge: true, 0, split, Shared.Traded, context.Manager.Services.MaterialName);
            Shared.Say(verdict.Line);
            LastAction = GameDrops.Send(session, drag.ItemId, verdict);
            Shared.Sent(context, drag.ItemId, LastAction, verdict);
        }

        context.Manager.Input.Drag.KeepGhostUntil(LastAction);
        context.Manager.Services.Log.Info("retailui", string.Create(CultureInfo.InvariantCulture, $"drag: item 0x{drag.ItemId:X8} x{split} dropped on the toolbar's inventory button: {LastAction?.Summary ?? "nothing sent"}"));
    }

    /// <inheritdoc/>
    public void DragOver(in UiDragPayload drag)
    {
        if (Accepts(drag, null) && overlay is not null && overlay.State != OverState && overlay.Desc.States.ContainsKey(OverState))
        {
            overlay.SetState(OverState);
        }
    }

    /// <inheritdoc/>
    public void DragLeft()
    {
        if (overlay is not null && overlay.State != RestState && overlay.Desc.States.ContainsKey(RestState))
        {
            overlay.SetState(RestState);
        }
    }
}
