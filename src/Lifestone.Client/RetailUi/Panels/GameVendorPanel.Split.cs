using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Panels;

// Selling part of a stack (retail-gap S11; docs/retail-ui.md section 23.11.1): a stack dropped on the sell list with a split below its size is first split into a pack (VendorSellUI::AcceptDragObject, 11.6096 0x004C5AF0;
// ItemHolder::AttemptToPlaceInContainer 0x00588F70; ACCWeenieObject::UIAttemptSplitToContainer 0x0058E600, GameAction 0x0055) and the new stack takes its place in the list when it arrives (VendorSellUI::ItemAttributesChanged, under
// gmVendorUI::RecvNotice_ItemAttributesChanged 0x004C50E0). G6 (the original waits in the list, marked) is fixed unless --retail-vendor-window.
public sealed partial class GameVendorPanel
{
    /// <summary>
    /// How long the window waits for the new stack once the split is confirmed (a Lifestone wait, the Action API's wait for a trade's objects, <c>ActionPolicy.TradeObjectsSeconds</c>); retail has none and waits on
    /// <c>ItemAttributesChanged</c> for as long as the window is open.
    /// </summary>
    public const double SplitArrivalSeconds = 5;

    /// <summary>The sell page's line when a confirmed split's new stack did not arrive within <see cref="SplitArrivalSeconds"/> (a Lifestone literal: retail never gives up).</summary>
    public const string SplitLostText = "The split stack did not arrive; drag it again to sell it";

    private readonly HashSet<uint> _splitTouched = [];
    private uint _splitStack;
    private uint _splitAmount;
    private uint _splitTarget;
    private uint _splitClass;
    private uint _splitNew;
    private double _splitConfirmedAt = -1;

    /// <summary>The SplitToContainer the window sent for a partial sale, or null.</summary>
    public ActionHandle? LastSplit { get; private set; }

    /// <summary>The stack being split before it is sold (0: none). It clears when the new stack has arrived with the split's size (its F745), or when the split is refused.</summary>
    public uint PendingSplitStack => _splitStack;

    /// <summary>The guid of the new stack the server announced for the pending split (its 0022), or 0.</summary>
    public uint PendingSplitNew => _splitNew;

    /// <summary>A seam for the tests, as <see cref="ReplacePendingTrade"/>: the offline rig refuses the split at once, so a test hands the window a handle of its own.</summary>
    internal void ReplacePendingSplit(ActionHandle handle) => LastSplit = handle;

    // AcceptDragObject with a split below the stack: the container (AttemptToPlaceInContainer with the player as the top container, the stack's own container preferred, no auto-merge, place 0: the one placement owner,
    // GamePlaceRules.ChooseContainer), then the split; the placeholder waits in the sell list.
    private void StartSplitSale(WorldObject item, uint split)
    {
        var context = _context!;
        var state = context.Session.State;
        var busy = _splitStack != 0 || _pending is { IsCompleted: false };
        var verdict = busy
            ? PlaceVerdict.Refused()
            : GamePlaceRules.ChooseContainer(state, item.Guid, GamePlaceRules.PlayerOf(state), item.ContainerId ?? 0, autoMerge: false, 0, (int)split, null, context.Manager.Services.MaterialName);
        if (verdict.Kind != PlaceKind.Split)
        {
            var why = busy ? "an inventory request is outstanding (no text, IsPlayerReadyToMakeInventoryRequest)" : verdict.Line ?? "no container takes it";
            context.Manager.Services.Log.Info("retailui", $"vendor window: '{why}' then '{VendorRules.CannotSplitText}' for 0x{item.Guid:X8}");
            if (!busy && !string.IsNullOrEmpty(verdict.Line))
            {
                // AttemptToPlaceInContainer runs loud here: its lines (a hook's, a lock's, a trade's, "completely full") go out as notice 0x1A before the sell page's own (ECM_UI::SendNotice_DisplayStringInfo).
                foreach (var line in verdict.Line.Split('\n'))
                {
                    context.Notices?.DisplayStringInfo(UiNoticeRouter.SpewBoxTextType, UiStringRef.FromLiteral(line));
                }
            }

            SetStatus(VendorRules.CannotSplitText, SellTabId);
            return;
        }

        _splitStack = item.Guid;
        _splitAmount = split;
        _splitTarget = verdict.Target;
        _splitClass = item.WeenieClassOf();
        _splitNew = 0;
        _splitTouched.Clear();
        _splitConfirmedAt = -1;
        _lastSale = 0; // AcceptDragObject goes on to AddItemToSell, which clears m_last_sale (G7)
        LastSplit = context.Session.Actions.SplitToContainer(item.Guid, verdict.Target, verdict.Placement, verdict.Amount, ActionSource.Ui);
        context.Manager.Services.Log.Info("retailui", $"vendor window: split sent for a sale: {LastSplit.Summary}");
        if (Retail && !_sells.Contains(item.Guid))
        {
            _sells.Add(item.Guid); // G6: the original waits in the list, sell mark on it
        }

        SetStatus(VendorRules.SplittingText(RetailObjectName.Plural(item.Name, item.PluralNameOf(), RetailPlural)), SellTabId);
        OpenTab(SellTabId);
        RedrawSell();
        SyncMarks();
    }

    // The new stack's 0022 into the split's container names its guid (it comes before the object's F745: capture C4); retail's G6 match looks only at the objects that changed after the send. An alternate-currency
    // vendor's counts follow the currency held, so its texts are written again when the packs change.
    private void OnInventoryChanged(in InventoryChanged changed)
    {
        if (_splitStack != 0 && changed.Kind is InventoryChangeKind.Added or InventoryChangeKind.StackChanged)
        {
            _splitTouched.Add(changed.Guid);
        }

        if (_splitStack != 0 && _splitNew == 0 && changed.Kind == InventoryChangeKind.Added && changed.Guid != _splitStack && changed.Container == _splitTarget && OfSplitClass(changed.Guid) != false)
        {
            _splitNew = changed.Guid;
        }

        if (Visible && _context?.Session.State.Vendor is { AlternateCurrencyWcid: not 0 } && changed.Kind is InventoryChangeKind.Added or InventoryChangeKind.Removed or InventoryChangeKind.StackChanged or InventoryChangeKind.Dropped or InventoryChangeKind.Reset)
        {
            RedrawTexts();
        }
    }

    // True or false once the object is known; null while only its 0022 has come (its F745 follows).
    private bool? OfSplitClass(uint guid) =>
        _context is not null && _context.Session.State.Objects.TryGet(guid, out var o) ? o.WeenieClassOf() == _splitClass : null;

    // Each frame while a split is pending: the new stack in place of the placeholder once it exists with the split's size; a refused split takes the placeholder away.
    private void PollSplit()
    {
        if (_splitStack == 0 || _context is null)
        {
            return;
        }

        var state = _context.Session.State;
        if (LastSplit is { IsCompleted: true } done && done.Outcome is not { Kind: ActionOutcomeKind.Confirmed })
        {
            var text = string.IsNullOrWhiteSpace(done.Outcome?.Detail) ? "The split was refused: " + done.Outcome?.Kind : done.Outcome!.Value.Detail!;
            ResetSplit(); // retail's G6: the original stays listed whole
            SetStatus(text, SellTabId);
            RedrawSell();
            return;
        }

        if (_splitNew != 0 && OfSplitClass(_splitNew) == false)
        {
            _splitNew = 0; // another object landed in the pack first: keep waiting for the split's own
        }

        var arrived = Retail ? FindAnyOfSplit(state) : _splitNew != 0 && state.Objects.TryGet(_splitNew, out var made) && made.StackSizeOr1() == _splitAmount ? _splitNew : 0;
        if (arrived == 0)
        {
            if (!Retail && LastSplit is { IsCompleted: true })
            {
                var now = _context.Manager.Now;
                if (_splitConfirmedAt < 0)
                {
                    _splitConfirmedAt = now;
                }
                else if (now - _splitConfirmedAt > SplitArrivalSeconds)
                {
                    var stack = _splitStack;
                    ResetSplit();
                    _context.Manager.Services.Log.Warn("retailui", $"vendor window: the split of 0x{stack:X8} was confirmed but no new stack of its class and size arrived within {SplitArrivalSeconds} s; the placeholder is taken away");
                    SetStatus(SplitLostText, SellTabId);
                    RedrawSell();
                }
            }

            return;
        }

        var original = _splitStack;
        ResetSplit();
        var at = _sells.IndexOf(original);
        if (Retail && at >= 0)
        {
            _sells[at] = arrived; // ItemAttributesChanged: the object of that class and size takes the original's place
        }
        else if (!_sells.Contains(arrived))
        {
            _sells.Add(arrived);
        }

        ClearStatus();
        RedrawSell();
        SyncMarks();
        _sellList?.SelectItem(arrived);
    }

    // Retail's G6 match (VendorSellUI::ItemAttributesChanged, run for an object whose attributes changed): a held object that arrived or changed stack after the send, of the stack's class and the split's size (the original
    // itself when it was halved).
    private uint FindAnyOfSplit(GameState state)
    {
        var inventory = state.Self.Inventory;
        foreach (var guid in _splitTouched)
        {
            if (inventory.Find(guid).Held && state.Objects.TryGet(guid, out var o) && o.WeenieClassOf() == _splitClass && o.StackSizeOr1() == _splitAmount && (guid == _splitStack || !_sells.Contains(guid)))
            {
                return guid;
            }
        }

        return 0;
    }

    private void ResetSplit()
    {
        _splitStack = 0;
        _splitAmount = 0;
        _splitTarget = 0;
        _splitClass = 0;
        _splitNew = 0;
        _splitTouched.Clear();
        _splitConfirmedAt = -1;
    }

    // The fixed G6: a placeholder cell for the pending split (the stack's picture with the split's count, no sell mark), not in the trade.
    private void AddSplitPlaceholder()
    {
        if (_splitStack == 0 || Retail || _context is null || !_context.Session.State.Objects.TryGet(_splitStack, out var item))
        {
            return;
        }

        _rows.Add((_splitStack, GameInventoryPage.IconOf(item) with { StackSize = (int)_splitAmount }));
        _context.Manager.LogOnce("vendor:split-placeholder", LogSeverity.Info, "vendor window: a stack being split for a sale shows as a placeholder cell (the split's count, no sell mark) until the new stack arrives (retail-gap S11 G6 fixed; --retail-vendor-window lists the original)");
    }

    // VendorSellUI::UpdateTransactionValue 0x004C41A0: "Selling N" counts the listed stacks' sizes.
    private long SellUnits()
    {
        long n = 0;
        var objects = _context?.Session.State.Objects;
        foreach (var guid in _sells)
        {
            n += objects is not null && objects.TryGet(guid, out var item) ? item.StackSizeOr1() : 1;
        }

        return n;
    }
}
