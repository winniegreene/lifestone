using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Game.Sessions;

// Retail-gap slice S13 (salvage): The salvage window (gmSalvageUI 0x10000011, docs/retail-ui.md section 23.20). This file is the slice's alone: its play checks on the stand-in, run by PlayChecks.Panels.cs after the built pages' checks.
// Each row judges the session's state (the Action API's outcome, the inventory model, GameState.TradeStates and LastSalvage, the window's list), never the stand-in's counters. PLACEHOLDER content: the stand-in's six salvage weenies
// (TODO(salvage-standin-model)). The rows leave the pack as they found it.
public sealed partial class PlayChecks
{
    /// <summary>The weenie class ids the rows grant through the tool path: the Ust, the Stormwood Axe and Mace (Oak, 75) and Jaleh's Leggings (Armoredillo Hide, 53) (read-only SELECT of ace_world).</summary>
    private const uint SalvageUstWcid = 20646, SalvageAxeWcid = 53308, SalvageMaceWcid = 53312, SalvageLeggingsWcid = 24173;

    /// <summary>The salvage bags' class ids (ACE's <c>MaterialSalvage</c>: Oak 75 to 20989, Armoredillo Hide 53 to 20981).</summary>
    private const uint SalvageOakBagWcid = 20989, SalvageHideBagWcid = 20981;

    /// <summary>
    /// The salvage window on the stand-in: a use of the Ust opens it and sends nothing (<c>salvage-window-opens-from-the-ust</c>); the axe and the mace are listed with their trade marks and the leggings, of another material, are
    /// refused unless SalvageMultiple is on (<c>salvage-window-takes-oak-and-refuses-another-material</c>; the review frame <c>salvage-window</c>); the Salvage button sends them and the stand-in's 0x02B4 writes its line
    /// (<c>salvage-button-salvages-and-reports</c>); a listed item is locked (<c>salvage-listed-item-is-locked</c>); the close button closes it (<c>salvage-window-closes</c>); the pack ends as found
    /// (<c>salvage-checks-leave-the-pack-as-found</c>).
    /// </summary>
    private async Task PanelS13ChecksAsync(GamePlayScreen shell)
    {
        const string opens = "salvage-window-opens-from-the-ust";
        const string takes = "salvage-window-takes-oak-and-refuses-another-material";
        const string salvages = "salvage-button-salvages-and-reports";
        const string locked = "salvage-listed-item-is-locked";
        const string closes = "salvage-window-closes";
        const string asFound = "salvage-checks-leave-the-pack-as-found";
        var session = _host.Session;
        var window = shell.Root?.GetChildRecursive(GameSalvagePanel.WindowId) as GameSalvagePanel;
        if (session is null || window is null || _ui?.Manager is not { } manager)
        {
            foreach (var name in (ReadOnlySpan<string>)[opens, takes, salvages, locked, closes, asFound])
            {
                Check(name, false, $"session={session is not null} salvage_window={window is not null} ui_manager={_ui?.Manager is not null}");
            }

            return;
        }

        var inventory = session.State.Self.Inventory;
        var countBefore = inventory.Count;
        var ust = await SalvageSpawnAsync(session, SalvageUstWcid);
        var axe = await SalvageSpawnAsync(session, SalvageAxeWcid);
        var mace = await SalvageSpawnAsync(session, SalvageMaceWcid);
        var leggings = await SalvageSpawnAsync(session, SalvageLeggingsWcid);

        // --- the open: a use of the Ust is local (DetermineUseResult 6), the window and the floaty show, empty, the button ghosted ---
        var use = session.Actions.Use(ust, ActionSource.Ui);
        var shown = await WaitFor(() => window.Visible, 5.0);
        Check(
            opens,
            ust != 0 && use.Outcome?.Kind == ActionOutcomeKind.Local && shown && window.ShownTool == ust && window.Items.Count == 0 && window.ButtonGhosted && window.Parent?.Visible == true,
            $"ust=0x{ust:X8} use={use.Outcome?.Kind.ToString() ?? "pending"} ({use.Outcome?.Detail}) shown={shown} tool=0x{window.ShownTool:X8} items={window.Items.Count} ghosted={window.ButtonGhosted} floaty={window.Parent?.Visible}");

        // --- the list: two Oak items, then the leggings (refused unless SalvageMultiple is on) ---
        var multiple = SalvageRules.SalvageMultiple(session.State.Self.Qualities);
        var addAxe = window.TryAdd(axe);
        var addMace = window.TryAdd(mace);
        var addLeggings = window.TryAdd(leggings);
        await Frames(2);
        var axeMarked = window.List?.FindItem(axe) is { TradeState: true } && session.State.TradeStates.IsTrading(axe);
        var leggingsOk = multiple ? addLeggings == SalvageAdd.Added : addLeggings == SalvageAdd.NotSuitable;
        Check(
            takes,
            addAxe == SalvageAdd.Added && addMace == SalvageAdd.Added && leggingsOk && window.Material == 75 && !window.ButtonGhosted && axeMarked,
            $"axe={addAxe} mace={addMace} leggings={addLeggings} salvage_multiple={multiple} material={window.Material} ghosted={window.ButtonGhosted} axe_marked={axeMarked} items=[{string.Join(",", window.Items.Select(static i => $"0x{i:X8}"))}]");

        // --- the review frame `salvage-window` (with --play-frames): the window over Holtburg with the two Oak items. PLACEHOLDER: the stand-in's granted items. Review only, never judged. ---
        if (_framesDirectory is not null)
        {
            HideLightsHud();
            await Frames(4);
            SaveExtraFrame(PanelFramesPlan.SalvageWindowFrame);
            RestoreLightsHud();
        }

        // --- the lock: a listed item cannot be dropped (retail's line, written on the spew box), and nothing goes out ---
        var drop = session.Actions.Drop(axe, ActionSource.Ui);
        var lockLine = TradeLockText.For(TradeLockText.DropFormat, session.State.Objects.TryGet(axe, out var axeObject) ? axeObject.Name : string.Empty);
        await Frames(2);
        var spewed = shell.Chat?.Spew?.Lines.Any(l => l.Contains(lockLine, StringComparison.Ordinal)) == true;
        Check(
            locked,
            drop.Outcome?.Kind == ActionOutcomeKind.Refused && drop.Outcome?.Detail == lockLine && spewed && inventory.Contains(axe) && window.Items.Contains(axe),
            $"drop={drop.Outcome?.Kind.ToString() ?? "pending"} ('{drop.Outcome?.Detail}', want '{lockLine}') spew_line={spewed} held={inventory.Contains(axe)} listed={window.Items.Contains(axe)}");

        // --- the Salvage button: 0x027D, the list emptied, the marks gone, the window open; the stand-in's 0x02B4 writes the line ---
        if (multiple)
        {
            window.RemoveItem(leggings); // the second material is salvaged by the clean-up below
        }

        var revision = session.State.SalvageRevision;
        var button = window.GetChildRecursive(GameSalvagePanel.SalvageButtonId);
        var clicked = button is not null && ClickVendorElement(manager, button);
        var handle = window.LastSalvage;
        var done = handle is not null && await WaitFor(() => handle.IsCompleted, 15.0);
        var gone = await WaitFor(() => !inventory.Contains(axe) && !inventory.Contains(mace), 5.0);
        var bag = await WaitFor(() => SalvageBag(session, SalvageOakBagWcid) != 0, 5.0);
        var last = session.State.LastSalvage;
        var lines = window.LastResultLines;
        Check(
            salvages,
            clicked && done && handle!.Outcome?.Kind == ActionOutcomeKind.Confirmed && gone && bag && session.State.SalvageRevision > revision && last is not null && last.Results.Any(static r => r.Material == 75)
                && lines.Count == 1 && lines[0].StartsWith("You obtain ", StringComparison.Ordinal) && window.Items.Count == 0 && window.ButtonGhosted && window.Visible && session.State.TradeStates.Count == 0,
            $"clicked={clicked} outcome={handle?.Outcome?.Kind.ToString() ?? "pending"} ({handle?.Outcome?.Detail}) items_gone={gone} oak_bag={bag} line='{(lines.Count > 0 ? lines[0] : string.Empty)}' list={window.Items.Count} ghosted={window.ButtonGhosted} visible={window.Visible} trade_states={session.State.TradeStates.Count}");

        // --- the close button ---
        var close = window.GetChildRecursive(GameSalvagePanel.CloseButtonId);
        var closed = close is not null && ClickVendorElement(manager, close) && await WaitFor(() => !window.Visible, 5.0);
        Check(closes, closed && window.ShownTool == 0 && window.Items.Count == 0, $"closed={closed} tool=0x{window.ShownTool:X8} items={window.Items.Count} floaty={window.Parent?.Visible}");

        // --- the clean-up: the leggings salvaged through the window, then the Ust and the two bags dropped ---
        session.Actions.Use(ust, ActionSource.Ui);
        await WaitFor(() => window.Visible, 5.0);
        window.TryAdd(leggings);
        var second = window.PressSalvage();
        if (second is not null)
        {
            await WaitFor(() => second.IsCompleted, 15.0);
        }

        await WaitFor(() => SalvageBag(session, SalvageHideBagWcid) != 0, 5.0);
        window.Close();
        foreach (var guid in new[] { ust, SalvageBag(session, SalvageOakBagWcid), SalvageBag(session, SalvageHideBagWcid) })
        {
            if (guid != 0)
            {
                var d = session.Actions.Drop(guid, ActionSource.Host);
                await WaitFor(() => d.IsCompleted, 10.0);
            }
        }

        var settled = await WaitFor(() => inventory.Count == countBefore, 10.0);
        Check(asFound, settled, $"pack items {countBefore} -> {inventory.Count} (granted 4, salvaged 3, made 2 bags, dropped 3)");
    }

    private async Task<uint> SalvageSpawnAsync(IGameSessionView session, uint wcid)
    {
        var spawn = session.Tools.SpawnItem(wcid, null, ActionSource.Host);
        var done = await WaitFor(() => spawn.IsCompleted, 10.0);
        var guid = done ? spawn.Result?.Guid ?? 0 : 0;
        await WaitFor(() => guid != 0 && session.State.Objects.TryGet(guid, out _) && session.State.Self.Inventory.Contains(guid), 5.0);
        return guid;
    }

    private static uint SalvageBag(IGameSessionView session, uint wcid)
    {
        foreach (var entry in session.State.Self.Inventory.Pack)
        {
            if (session.State.Objects.TryGet(entry.Guid, out var o) && o.Weenie.WeenieClassId == wcid)
            {
                return entry.Guid;
            }
        }

        return 0;
    }
}
