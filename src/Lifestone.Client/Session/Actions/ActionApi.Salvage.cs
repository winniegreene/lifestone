using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Actions.Trackers;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Recording;

namespace Lifestone.Client.Session.Actions;

/// <summary>
/// The salvage window's actions and the trade-state lock (docs/retail-ui.md section 23.20): <see cref="OpenSalvagePanel"/>,
/// <see cref="Salvage"/>, <see cref="SetTradeState"/>, and the refusals retail's <c>ItemHolder</c> makes for an object whose trade state is set
/// (<see cref="TradeLock(uint, uint, string, bool)"/>, one early return in each guarded entry point).
/// </summary>
internal sealed partial class ActionApi
{
    /// <inheritdoc/>
    public ActionHandle OpenSalvagePanel(uint tool, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.OpenSalvagePanel");
        var handle = NewHandle(ActionKind.Use, source, "OpenSalvagePanel tool=" + ActionText.Hex(tool));
        return Accept(new SalvagePanelTracker(handle, tool), source == ActionSource.Ui ? null : InventoryRequestNotReady(tool), now: true);
    }

    /// <inheritdoc/>
    public ActionHandle Salvage(uint tool, IReadOnlyList<uint> items, ActionSource source = ActionSource.Host)
    {
        CheckThread("IActionApi.Salvage");
        var list = items is null ? [] : items.ToArray();
        var handle = NewHandle(ActionKind.Salvage, source, "Salvage tool=" + ActionText.Hex(tool) + " items=" + ActionText.Count(list.Length));
        var problem = tool == 0 ? "no salvage tool" : list.Length == 0 ? "the salvage list is empty (retail's gmSalvageUI::Salvage sends nothing)" : null;
        return Accept(new SalvageTracker(handle, tool, list), problem is null ? null : Refused(problem));
    }

    /// <inheritdoc/>
    public ActionHandle SetTradeState(uint item, int state, ActionSource source = ActionSource.Ui)
    {
        CheckThread("IActionApi.SetTradeState");
        var handle = NewHandle(ActionKind.TradeState, source, "SetTradeState item=" + ActionText.Hex(item) + " state=" + state);
        return Accept(new TradeStateTracker(handle, item, state), now: true);
    }

    /// <summary>
    /// Publishes <see cref="SalvagePanelOpened"/>, after recording notice <see cref="ActionNotices.SalvagePanelOpened"/> so a replay publishes it again
    /// (retail's <c>CM_Inventory::SendNotice_OpenSalvagePanel</c>, 11.6096 0x006AD4F0).
    /// </summary>
    internal void PublishSalvagePanelOpened(uint tool, ActionSource source)
    {
        _reducer.Recorder?.Notice(Clock.Now, new RecordingNotice(ActionNotices.SalvagePanelOpened, tool, source.ToString()));
        Log.Info(SessionLog.Category, "salvage panel opened (a use of a salvage tool sends nothing: CPlayerSystem::UsingItem case 6)", new LogField("tool", tool), new LogField("source", source.ToString()));
        _bus.Publish(new SalvagePanelOpened(tool, source));
    }

    /// <summary>
    /// The trade-state lock: retail's refusal for an action on <paramref name="item"/> while its trade state is set, as a refused outcome with retail's
    /// line (<see cref="TradeLockText"/>) naming the item, else null. <paramref name="anyState"/> is the drop's test (any state not 0); every other check is
    /// state 1.
    /// </summary>
    internal ActionOutcome? TradeLock(uint item, string format, bool anyState = false) => TradeLock(item, item, format, anyState);

    /// <summary>
    /// The trade-state lock with the object tested and the object the line names apart (retail's <c>TargetCompatibleWithObject</c> tests the target and
    /// names the tool). The refusal is logged and its line published as <see cref="ItemRefusalLine"/>, which the UI writes on the spew box (text type 0x1A,
    /// as each of retail's <c>ItemHolder</c> refusals does).
    /// </summary>
    internal ActionOutcome? TradeLock(uint tested, uint named, string format, bool anyState = false)
    {
        var states = State.TradeStates;
        if (tested == 0 || states.Count == 0 || !(anyState ? states.Any(tested) : states.IsTrading(tested)))
        {
            return null;
        }

        var name = State.Objects.TryGet(named, out var o) ? o.Name : ActionText.Hex(named);
        var line = format.Contains("{0}", StringComparison.Ordinal) ? TradeLockText.For(format, name) : format;
        Log.Info(SessionLog.Category, "refused: the object's trade state is set (the salvage window or a trade lists it)", new LogField("tested", tested), new LogField("named", named), new LogField("line", line));
        return RefusedWithLine(tested, line);
    }

    /// <summary>
    /// A move into <paramref name="container"/>: retail's <c>ItemHolder::AttemptToPlaceInContainer_IsContainerLegal</c> (11.6096 0x005887E0) tests the
    /// destination container's trade state, not the item's, and names the container. 0 is the main pack, which never has a trade state.
    /// </summary>
    internal ActionOutcome? ContainerTradeLock(uint container) => container == 0 ? null : TradeLock(container, TradeLockText.MoveFormat);

    /// <summary>
    /// A targeted use of <paramref name="tool"/> on <paramref name="target"/>: retail's <c>ItemHolder::UseObject</c> (0x005898B0) first tests the tool
    /// itself ("You cannot use the ... because you are trading it"), then <c>TargetCompatibleWithObject</c> (0x00588350) tests the target and names the tool.
    /// </summary>
    internal ActionOutcome? TargetedTradeLock(uint tool, uint target) =>
        TradeLock(tool, TradeLockText.UseFormat) ?? TradeLock(target, tool, TradeLockText.TargetFormat);

    /// <summary>
    /// The Action API's form of <c>ACCWeenieObject::IsPlayerReadyToMakeInventoryRequest</c> (11.6096 0x0058DE80) for an open of the salvage window by a caller other than the UI: refused with
    /// retail's line while an attack is in flight on the Attack lane, or while any caller's inventory request is on the Inventory lane, else null. An <see cref="ActionSource.Ui"/> open skips it:
    /// the UI's test is <c>GamePlaceRules.ReadyForUiMove</c>, retail's flags, which a person's use passes before it gets here, and the lanes are busy in windows where retail's flags are clear
    /// (an attack's approach before any 0x01B8, an automation's move).
    /// </summary>
    internal ActionOutcome? InventoryRequestNotReady(uint item)
    {
        if (LaneActionInFlight(ActionLane.Attack))
        {
            return RefusedWithLine(item, TradeLockText.WhileAttacking);
        }

        return LaneActionInFlight(ActionLane.Inventory) ? RefusedWithLine(item, TradeLockText.OneAtATime) : null;
    }

    private ActionOutcome RefusedWithLine(uint item, string line)
    {
        _bus.Publish(new ItemRefusalLine(item, line));
        return Refused(line);
    }
}
