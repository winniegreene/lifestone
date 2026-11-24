using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Toolbar;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Magic;
using Lifestone.Game.Core;

namespace Lifestone.Game.Sessions;

// Retail-gap slice S09 (spells-shortcuts): Spellbook delete and filter, the component buy rate, spells on the shortcut bar and the shortcut select keys. This file is the slice's alone: its play checks on the stand-in (OpenPanelAsync, Check, ClosePanelAsync), run by PlayChecks.Panels.cs after the built pages' checks.
// Every check restores what it changed (the frames that follow expect the probe book's word, the probe bars and a peaceful, empty-handed player). The stand-in answers the sends as ACE's Player_Spells.cs does (StandInWorld.Spellbook.cs).
public sealed partial class PlayChecks
{
    private const string S09FilterName = "the-spellbook-filter-click-sends-0286-and-the-book-and-the-list-follow";
    private const string S09DeleteName = "deleting-a-spell-asks-retails-question-and-yes-sends-01a8-and-the-server-removes-it-from-the-book-and-the-bars";
    private const string S09NoName = "no-to-the-delete-question-keeps-the-spell";
    private const string S09BuyRateName = "a-typed-buy-rate-sends-0224-and-the-book-keeps-it-and-a-rate-over-5000-goes-back";
    private const string S09SelectName = "a-select-variant-of-a-shortcut-key-selects-its-item-and-uses-nothing";
    private const string S09MagicName = "magic-mode-ghosts-the-hotbars-item-numbers-and-the-spell-bar-shows-its-quickslot-digits";
    private const string S09DoubleClickName = "a-double-click-on-a-spell-puts-it-at-the-end-of-the-open-spell-bar";

    /// <summary>Opens page 13 on its Spellbook tab: null when both are open, else what is not.</summary>
    private async Task<string?> OpenSpellbookTabAsync(GamePlayScreen shell, int frames)
    {
        var opened = await OpenPanelAsync(shell, GameSpellbookPage.Page, frames);
        var page = shell.PanelHost?.ElementFor(GameSpellbookPage.Page) as UiPanel;
        var tabbed = page is not null && page.OpenTab(GameSpellbookPage.TabButtonId);
        await Frames(2);
        return opened && tabbed && page!.OpenTabId == GameSpellbookPage.TabButtonId ? null : $"spellbook_opened={opened} spellbook_tab_opened={tabbed} open_tab=0x{page?.OpenTabId ?? 0:X8}";
    }

    /// <summary>
    /// Puts page 13 back on its Spellbook tab while the page is open (a tab opened on the hidden panel shows it again: UiPanel, after <c>UIElement_Panel::ListenToElementMessage</c> 0x0046C370), and says
    /// whether it is: <c>spellbook_tab_back=True</c>, else the open tab, logged by name.
    /// </summary>
    private async Task<string> RestoreSpellbookTabAsync(UiPanel? panel)
    {
        panel?.OpenTab(GameSpellbookPage.TabButtonId);
        await Frames(2);
        var back = panel?.OpenTabId == GameSpellbookPage.TabButtonId;
        if (!back)
        {
            Log.Warn(LogCategory, "page 13 is not back on its Spellbook tab", ("open_tab", $"0x{panel?.OpenTabId ?? 0:X8}"));
        }

        return back ? "spellbook_tab_back=True" : $"spellbook_tab_back=False open_tab=0x{panel?.OpenTabId ?? 0:X8}";
    }

    /// <summary>Null when <paramref name="element"/> is shown and the pointer at its centre lands on it (or a child of it), else what is in the way, named by <paramref name="what"/>.</summary>
    private static string? S09Blocked(UiElementManager manager, UiElement element, string what)
    {
        if (!element.IsShown)
        {
            return $"{what} is not shown";
        }

        var box = element.ScreenBox;
        var hit = manager.HitTest((box.X0 + box.X1) / 2, (box.Y0 + box.Y1) / 2);
        for (var e = hit; e is not null; e = e.Parent)
        {
            if (ReferenceEquals(e, element))
            {
                return null;
            }
        }

        return $"{what} is under {hit?.GetType().Name ?? "nothing"} 0x{hit?.ElementId ?? 0:X8}";
    }

    private async Task PanelS09ChecksAsync(GamePlayScreen shell)
    {
        var session = _host.Session;
        var server = _host.StandIn;
        var manager = _ui?.Manager;
        var panels = shell.PanelControllers;
        var book = panels?.ControllersOf(GameSpellbookPage.Page).OfType<GameSpellbookPage>().FirstOrDefault();
        var components = panels?.ControllersOf(GameComponentsPage.Page).OfType<GameComponentsPage>().FirstOrDefault();
        var window = shell.Root?.GetChildRecursive(GameSpellcastingPanel.WindowId) as GameSpellcastingPanel;
        var hotbar = shell.ToolbarUi?.Hotbar;
        if (session is null || server is null || manager is null || book is null || components is null || window is null || hotbar is null)
        {
            Check(S09FilterName, false, $"missing: session={session is not null} stand_in={server is not null} manager={manager is not null} spellbook={book is not null} components={components is not null} spellcasting={window is not null} hotbar={hotbar is not null}");
            return;
        }

        await S09FilterAsync(shell, session, server, manager, book);
        await S09DeleteAsync(shell, session, server, manager, book);
        await S09NoAsync(shell, session, server, manager, book);
        await S09BuyRateAsync(shell, session, server, manager, components);
        await S09SelectAsync(shell, session, manager, hotbar);
        await S09MagicAsync(shell, session, window, hotbar);
        await S09DoubleClickAsync(shell, session, manager, book, window);
        await ClosePanelAsync(shell, GameSpellbookPage.Page);
    }

    // 1. UpdateFilter (0x0048B8C0): a click on the war button toggles its bit in the session's word, sends 0x0286, and the list follows; a second click puts the word back.
    private async Task S09FilterAsync(GamePlayScreen shell, Lifestone.Client.Session.GameSession session, Lifestone.Client.Session.StandIn.StandInServer server, UiElementManager manager, GameSpellbookPage book)
    {
        const uint warBit = 0x8; // UpdateFilter's war bit (gmSpellbookUI::UpdateFilter 0x0048B8C0)
        var notOpen = await OpenSpellbookTabAsync(shell, 6);
        await WaitFor(() => session.SpellTableLoaded.IsCompleted, 20.0);
        await WaitFor(() => !book.IsFilling, 15.0);
        var before = session.State.Self.Spellbook.Filters;
        var button = book.ButtonFor(warBit);
        var blocked = notOpen ?? (button is null ? "no war filter button" : S09Blocked(manager, button, "the war filter button"));
        if (blocked is not null)
        {
            Check(S09FilterName, false, blocked);
            return;
        }

        await ClickAsync(this, manager, button!);
        await WaitFor(() => !book.IsFilling, 10.0);
        var toggled = before ^ warBit;
        var word = session.State.Self.Spellbook.Filters;
        var sends = server.SpellbookSends;
        var lastSend = sends.Count > 0 ? sends[^1] : default;
        var warShown = book.ShownSpells.Count(id => session.Spell(id) is { } s && (uint)s.School == 1);
        var warHidden = (toggled & warBit) == 0;
        if (S09Blocked(manager, button!, "the war filter button, for the second click") is { } second)
        {
            var restore = session.Actions.SetSpellbookFilters(before, ActionSource.Host);
            var put = await WaitFor(() => restore.IsCompleted && session.State.Self.Spellbook.Filters == before, 5.0);
            Check(S09FilterName, false, $"{second} word_put_back={put}");
            return;
        }

        await ClickAsync(this, manager, button!);
        await WaitFor(() => !book.IsFilling, 10.0);
        var restored = session.State.Self.Spellbook.Filters;
        var restoredSend = server.SpellbookSends.Count > 0 ? server.SpellbookSends[^1] : default;
        Check(
            S09FilterName,
            word == toggled && lastSend == (Lifestone.Client.Session.StandIn.StandInServer.SpellbookFilterSend, toggled, 0) && (!warHidden || warShown == 0) && restored == before && restoredSend == (Lifestone.Client.Session.StandIn.StandInServer.SpellbookFilterSend, before, 0) && book.Filters == before,
            $"before=0x{before:X} after_click=0x{word:X} expected=0x{toggled:X} last_send=({lastSend.Type:X4},0x{lastSend.First:X}) war_listed_while_hidden={(warHidden ? warShown : -1)} restored=0x{restored:X} restore_send=0x{restoredSend.First:X} page_word=0x{book.Filters:X}");
    }

    // 2. DeleteSpell (0x0048C030) and DeleteSpellDialogCallback (0x0048BEF0): a spell learned for the check is asked about by name; Yes sends 0x01A8, ACE's answer takes it out of the book, and the spell bars drop it and tell the server.
    private async Task S09DeleteAsync(GamePlayScreen shell, Lifestone.Client.Session.GameSession session, Lifestone.Client.Session.StandIn.StandInServer server, UiElementManager manager, GameSpellbookPage book)
    {
        var spell = S09FreeSpell(session);
        if (spell is null)
        {
            Check(S09DeleteName, false, "no SpellTable spell the book lacks, with a rough level, that the book's word shows and no other check learns");
            return;
        }

        var learn = session.Tools.LearnSpells([spell.Id], ActionSource.Host);
        var learned = await WaitFor(() => learn.IsCompleted && session.State.Self.Spellbook.Knows(spell.Id), 10.0);
        var onBar = session.Actions.AddSpellFavorite(spell.Id, session.State.Self.Spellbook.Bar(7).Length, 7, ActionSource.Host);
        await WaitFor(() => onBar.IsCompleted, 5.0);
        var notOpen = await OpenSpellbookTabAsync(shell, 4);
        await WaitFor(() => !book.IsFilling, 10.0);
        var selected = book.SelectedSpell == spell.Id; // RecvNotice_SpellAdded selects a learned spell
        var delete = shell.PanelHost?.ElementFor(GameSpellbookPage.Page)?.GetChildRecursive(GameSpellbookPage.DeleteButtonId);
        var blocked = notOpen ?? (delete is null ? "the spell page has no delete button 0x100002A5" : S09Blocked(manager, delete, "the delete button"));
        if (blocked is not null)
        {
            Check(S09DeleteName, false, $"spell={spell.Id} {blocked}");
            return;
        }

        await ClickAsync(this, manager, delete!);
        var dialogs = manager.Dialogs.OpenDialogs.ToList();
        var question = dialogs.Count == 1 ? dialogs[0] as UiConfirmationDialog : null;
        var text = (question?.GetChildRecursive(UiDialog.TextElement) as Lifestone.Client.RetailUi.Text.UiTextElement)?.Text;
        var textOk = text == SpellPageRules.DeleteQuestion(spell.Name);
        if (_framesDirectory is not null)
        {
            HideLightsHud(); // the developer HUD would cover the question; the shell's own windows stay
            await Frames(3);
            SaveExtraFrame(PanelFramesPlan.SpellbookDeleteFrame);
            RestoreLightsHud();
        }

        var logMark = session.ActionLog.Count;
        if (question?.GetChildRecursive(UiConfirmationDialog.YesButton) is { } yes)
        {
            if (S09Blocked(manager, yes, "the question's Yes button") is { } yesBlocked)
            {
                manager.Dialogs.CloseDialog(question.Context); // no answer: the callback sends nothing (OnDeleteAnswer)
                var off = session.Actions.RemoveSpellFavorite(spell.Id, 7, ActionSource.Host);
                var cleaned = await WaitFor(() => off.IsCompleted && !session.State.Self.Spellbook.Bar(7).Contains(spell.Id), 5.0);
                Check(S09DeleteName, false, $"spell={spell.Id} {yesBlocked} question_closed={!manager.Dialogs.OpenDialogs.Any()} bar7_cleaned={cleaned}");
                return;
            }

            await ClickAsync(this, manager, yes);
        }

        var removed = await WaitFor(() => !session.State.Self.Spellbook.Knows(spell.Id), 10.0);
        await WaitFor(() => !book.IsFilling, 10.0);
        var sent = server.SpellbookSends.Any(s => s.Type == Lifestone.Client.Session.StandIn.StandInServer.RemoveSpellSend && s.First == spell.Id);
        var barCleaned = false;
        for (var i = logMark; i < session.ActionLog.Count; i++)
        {
            barCleaned |= session.ActionLog[i].Kind == ActionKind.RemoveSpellFavorite && session.ActionLog[i].Summary == $"RemoveSpellFavorite spell={spell.Id} bar=7";
        }

        var listed = book.ShownSpells.Contains(spell.Id);
        var again = book.DeleteSpell();
        Check(
            S09DeleteName,
            learned && selected && question is not null && textOk && sent && removed && !listed && book.SelectedSpell == 0 && barCleaned && !session.State.Self.Spellbook.Bar(7).Contains(spell.Id) && !again,
            $"spell={spell.Id} ({spell.Name}) learned={learned} selected={selected} dialogs={dialogs.Count} text_ok={textOk} sent_01a8={sent} removed={removed} listed={listed} selection={book.SelectedSpell} bar7_cleaned={barCleaned} second_delete_asks={again}");
    }

    // 3. No to the question: nothing is sent and the spell stays.
    private async Task S09NoAsync(GamePlayScreen shell, Lifestone.Client.Session.GameSession session, Lifestone.Client.Session.StandIn.StandInServer server, UiElementManager manager, GameSpellbookPage book)
    {
        var notOpen = await OpenSpellbookTabAsync(shell, 4);
        await WaitFor(() => !book.IsFilling, 10.0);
        var cell = S09CellsInView(book).FirstOrDefault();
        var delete = shell.PanelHost?.ElementFor(GameSpellbookPage.Page)?.GetChildRecursive(GameSpellbookPage.DeleteButtonId);
        var blocked = notOpen ?? (cell is null || cell.SpellId == 0 || delete is null
            ? $"cell={cell?.SpellId ?? 0} delete_button={delete is not null}"
            : S09Blocked(manager, cell, "the first spell in view") ?? S09Blocked(manager, delete, "the delete button"));
        if (blocked is not null)
        {
            Check(S09NoName, false, blocked);
            return;
        }

        var spell = cell!.SpellId;
        await ClickAsync(this, manager, cell);
        var sends = server.SpellbookSends.Count;
        await ClickAsync(this, manager, delete!);
        var question = manager.Dialogs.OpenDialogs.OfType<UiConfirmationDialog>().FirstOrDefault();
        if (question?.GetChildRecursive(UiConfirmationDialog.NoButton) is { } no)
        {
            if (S09Blocked(manager, no, "the question's No button") is { } noBlocked)
            {
                manager.Dialogs.CloseDialog(question.Context); // no answer: the callback sends nothing (OnDeleteAnswer)
                Check(S09NoName, false, $"spell={spell} {noBlocked} question_closed={!manager.Dialogs.OpenDialogs.Any()}");
                return;
            }

            await ClickAsync(this, manager, no);
        }

        await Frames(4);
        Check(
            S09NoName,
            question is not null && server.SpellbookSends.Count == sends && session.State.Self.Spellbook.Knows(spell) && book.ShownSpells.Contains(spell) && !manager.Dialogs.OpenDialogs.Any(),
            $"spell={spell} asked={question is not null} new_sends={server.SpellbookSends.Count - sends} known={session.State.Self.Spellbook.Knows(spell)} dialogs_left={manager.Dialogs.OpenDialogs.Count()}");
    }

    // 4. gmSpellComponentUI::ListenToElementMessage (0x0048A700): a typed rate 0 to 5000 is sent on the focus loss and kept; one over the bound puts the kept amount back; the first one is restored.
    private async Task S09BuyRateAsync(GamePlayScreen shell, Lifestone.Client.Session.GameSession session, Lifestone.Client.Session.StandIn.StandInServer server, UiElementManager manager, GameComponentsPage components)
    {
        await OpenPanelAsync(shell, GameComponentsPage.Page, 4);
        var panel = shell.PanelHost?.ElementFor(GameComponentsPage.Page) as UiPanel;
        var switched = panel is not null && panel.OpenTab(GameComponentsPage.TabButtonId);
        await Frames(6);
        await WaitFor(() => !components.IsBuilding, 10.0);
        var row = components.Rows.FirstOrDefault(static r => !r.IsTitle);
        var box = row.Wcid == 0 ? null : components.RowOf(row.Wcid)?.GetChildRecursive(GameComponentsPage.RowBuyRateId) as Lifestone.Client.RetailUi.Text.UiTextElement;
        if (!switched || box is null || !int.TryParse(row.BuyRate, out var before))
        {
            Check(S09BuyRateName, false, $"tab_switched={switched} component_row={row.Wcid} box={box is not null} shown='{row.BuyRate}' {await RestoreSpellbookTabAsync(panel)}");
            await ClosePanelAsync(shell, GameComponentsPage.Page);
            return;
        }

        async Task Type(string text)
        {
            manager.SetFocusElement(box);
            await Frames(1);
            box.SetText(text);
            manager.SetFocusElement(null);
            await Frames(3);
        }

        var wanted = before + 1;
        await Type(wanted.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var sent = server.SpellbookSends.Count > 0 ? server.SpellbookSends[^1] : default;
        var kept = session.State.Self.Spellbook.DesiredComponentAmount(row.Wcid);
        var shown = box.Text;
        var sends = server.SpellbookSends.Count;
        var over = Spellbook.MaxDesiredComponentLevel + 1000;
        await Type(over.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var overSent = server.SpellbookSends.Count - sends;
        var overShown = box.Text;
        await Type(before.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var restored = session.State.Self.Spellbook.DesiredComponentAmount(row.Wcid) == before && box.Text == row.BuyRate;
        var tabBack = await RestoreSpellbookTabAsync(panel);
        Check(
            S09BuyRateName,
            sent == (Lifestone.Client.Session.StandIn.StandInServer.SetDesiredComponentLevelSend, row.Wcid, wanted) && kept == wanted && shown == wanted.ToString(System.Globalization.CultureInfo.InvariantCulture) && overSent == 0 && overShown == shown && restored,
            $"wcid={row.Wcid} before={before} sent=({sent.Type:X4},{sent.First},{sent.Second}) kept={kept} shown='{shown}' over={over}: sent={overSent} shown='{overShown}' restored={restored} {tabBack}");
        await ClosePanelAsync(shell, GameComponentsPage.Page);
    }

    // 5. gmToolbarUI::UseShortcut(slot, false) (0x004BDFE0): the select variant selects the slot's object and uses nothing, and on an empty slot clears the selection (its cell's object is 0); in a target mode a slot's key runs the mode
    // and ends it, an empty slot's key only ends it; a press selects, a double press uses once.
    private async Task S09SelectAsync(GamePlayScreen shell, Lifestone.Client.Session.GameSession session, UiElementManager manager, GameHotbar hotbar)
    {
        var item = session.State.Self.Inventory.Pack.Select(static e => e.Guid).FirstOrDefault(g => session.State.Objects.TryGet(g, out var o) && o.IsSpellComponent());
        if (item == 0)
        {
            Check(S09SelectName, false, "the pack holds no spell component to put on the bar");
            return;
        }

        var add = session.Actions.AddShortcut(ShortcutBar.AutoSlot, item, ActionSource.Host);
        await WaitFor(() => add.IsCompleted, 5.0);
        await Frames(2);
        var slot = session.State.Self.Shortcuts.SlotOf(item);
        var empty = Enumerable.Range(0, GameHotbar.VisibleSlots).FirstOrDefault(s => session.State.Self.Shortcuts[s].IsEmpty, -1);
        if (slot < 0 || empty < 0)
        {
            Check(S09SelectName, false, $"slot={slot} empty_slot={empty}");
            return;
        }

        var selected = () => shell.SelectionUi?.SelectedProvider?.Invoke() ?? 0;
        var uses = hotbar.Uses;
        hotbar.Action(GameHotbar.FirstSelectAction + (uint)slot);
        await Frames(2);
        var selectedItem = selected() == item;
        hotbar.Action(GameHotbar.FirstSelectAction + (uint)empty);
        await Frames(2);
        var clearedByEmpty = selected() == 0;
        var used = hotbar.Uses - uses;

        var mode = manager.TargetMode;
        var beforeEmpty = mode.Executions;
        mode.Set(UiTargetModeKind.Examine);
        hotbar.Action(GameHotbar.FirstUseAction + (uint)empty);
        var endedOnEmpty = mode.Mode == UiTargetModeKind.None && mode.Executions == beforeEmpty;
        mode.Set(UiTargetModeKind.Examine);
        var executions = mode.Executions;
        hotbar.Action(GameHotbar.FirstUseAction + (uint)slot);
        var ranOnItem = mode.Executions == executions + 1 && mode.LastTarget == item && mode.Mode == UiTargetModeKind.None;
        mode.Escape();
        await Frames(4);
        if (shell.Root?.GetChildRecursive(GameExaminePanel.WindowId) is { Visible: true } examined && examined.GetChildRecursive(GameExaminePanel.CloseButtonId) is { } closeExamine)
        {
            await ClickAsync(this, manager, closeExamine); // the mode's examine opened the window: close it again for the checks that follow
        }

        // A press selects (UIElement_ItemList's param 7), a double press uses once (param 10).
        var cell = hotbar.CellOf(slot);
        var pressUses = hotbar.Uses;
        if (cell is not null)
        {
            await ClickAsync(this, manager, cell);
            await Frames(20);
            await S09DoubleClickAsync(manager, cell);
        }

        var pressed = hotbar.Uses - pressUses;
        Check(
            S09SelectName,
            selectedItem && clearedByEmpty && used == 0 && endedOnEmpty && ranOnItem && pressed == 1 && hotbar.Uses - uses == 1,
            $"item=0x{item:X8} slot={slot} selected={selectedItem} empty_slot_cleared_selection={clearedByEmpty} uses_by_select={used} target_mode_ended_on_empty_slot={endedOnEmpty} target_mode_ran_on_item={ranOnItem} uses_by_press_and_double_press={pressed}");

        var remove = session.Actions.RemoveShortcut(slot, ActionSource.Host);
        await WaitFor(() => remove.IsCompleted, 5.0);
    }

    // 6. gmToolbarUI::RecvNotice_SetCombatMode (0x004BE2A0): in Magic mode an item shortcut's number is the ghosted array's entry; SpellCastSubMenu::UpdateShortcutOverlays (0x004C67D0): the open tab's first cell shows digit 0.
    private async Task S09MagicAsync(GamePlayScreen shell, Lifestone.Client.Session.GameSession session, GameSpellcastingPanel window, GameHotbar hotbar)
    {
        var item = session.State.Self.Inventory.Pack.Select(static e => e.Guid).FirstOrDefault(g => session.State.Objects.TryGet(g, out var o) && o.IsSpellComponent());
        var add = session.Actions.AddShortcut(ShortcutBar.AutoSlot, item, ActionSource.Host);
        await WaitFor(() => add.IsCompleted, 5.0);
        await Frames(2);
        var slot = session.State.Self.Shortcuts.SlotOf(item);
        var caster = await HoldCasterAsync(session);
        var magic = session.Actions.SetCombatMode(CombatMode.Magic, ActionSource.Host);
        var inMagic = await WaitFor(() => magic.IsCompleted && session.State.Self.Qualities.CombatMode == CombatModes.Magic, 10.0);
        await Frames(4);
        var cell = slot >= 0 ? hotbar.CellOf(slot) : null;
        var ghosted = S09Digit(cell, slot, UiItem.ShortcutDigitsGhostedProperty);
        var ghostOk = cell is not null && ghosted != 0 && cell.ShortcutNumberImage == ghosted;
        var first = window.ListOf(window.OpenTab)?.CellAt(0);
        var digitText = first?.ShortcutNumberElement is null ? "the template has no number child" : $"cell0 number={first.ShortcutNumber} image=0x{first.ShortcutNumberImage:X8}";
        var digitOk = first is null || first.ShortcutNumberElement is null || (first.ShortcutNumber == 0 && first.ShortcutNumberImage == S09Digit(first, 0, UiItem.ShortcutDigitsProperty) && first.ShortcutNumberImage != 0)
            || (first.IsEmpty && first.ShortcutNumber == 0);
        if (_framesDirectory is not null)
        {
            HideLightsHud(); // the developer HUD would cover the toolbar and the spell bar; the shell's own windows stay
            await Frames(3);
            SaveExtraFrame(PanelFramesPlan.HotbarMagicFrame);
            RestoreLightsHud();
        }

        var peace = session.Actions.SetCombatMode(CombatMode.NonCombat, ActionSource.Host);
        await WaitFor(() => peace.IsCompleted && session.State.Self.Qualities.CombatMode == CombatModes.NonCombat, 10.0);
        await Frames(4);
        var plain = S09Digit(cell, slot, UiItem.ShortcutDigitsProperty);
        var plainOk = cell is not null && plain != 0 && cell.ShortcutNumberImage == plain;
        Check(
            S09MagicName,
            slot >= 0 && inMagic && hotbar.MagicMode == false && ghostOk && digitOk && plainOk,
            $"slot={slot} in_magic={inMagic} ghosted_image_ok={ghostOk} spell_bar: {digitText} digit_ok={digitOk} peace_plain_ok={plainOk}");
        await StowAsync(session, caster);
        if (slot >= 0)
        {
            var remove = session.Actions.RemoveShortcut(slot, ActionSource.Host);
            await WaitFor(() => remove.IsCompleted, 5.0);
        }
    }

    // 7. gmSpellbookUI's param 10 → gmSpellcastingUI::RecvNotice_AddSpellShortcut (0x004C8660): a spell not on the open bar goes to its end at the bar's count after the add; one the bar holds stays and nothing is sent.
    private async Task S09DoubleClickAsync(GamePlayScreen shell, Lifestone.Client.Session.GameSession session, UiElementManager manager, GameSpellbookPage book, GameSpellcastingPanel window)
    {
        var notOpen = await OpenSpellbookTabAsync(shell, 4);
        await WaitFor(() => !book.IsFilling, 10.0);
        if (notOpen is not null)
        {
            Check(S09DoubleClickName, false, notOpen);
            return;
        }

        var tab = window.OpenTab;
        var bar = session.State.Self.Spellbook.Bar(tab);
        UiItem? cell = null;
        UiItem? held = null;
        UiItem? spare = null;
        foreach (var c in S09CellsInView(book))
        {
            if (bar.Contains(c.SpellId))
            {
                held ??= c;
            }
            else if (cell is null)
            {
                cell = c;
            }
            else
            {
                spare ??= c;
            }
        }

        if (cell is null)
        {
            Check(S09DoubleClickName, false, $"no listed spell in view that the open tab {tab} lacks");
            return;
        }

        // The held case needs a spell in view that the bar holds: when none is, a second spell in view goes on the bar first, and comes off at the end.
        uint putOn = 0;
        if (held is null && spare is not null)
        {
            var put = session.Actions.AddSpellFavorite(spare.SpellId, bar.Length, tab, ActionSource.Host);
            if (await WaitFor(() => put.IsCompleted && session.State.Self.Spellbook.Bar(tab).Contains(spare.SpellId), 5.0))
            {
                putOn = spare.SpellId;
                held = spare;
                bar = session.State.Self.Spellbook.Bar(tab);
                await Frames(4);
            }
        }

        async Task TakeOffPutOn()
        {
            if (putOn != 0)
            {
                var off = session.Actions.RemoveSpellFavorite(putOn, tab, ActionSource.Host);
                await WaitFor(() => off.IsCompleted, 5.0);
            }
        }

        var blocked = held is null
            ? $"no spell in view that the open tab {tab} holds, and no second spell in view to put on it (spare={spare?.SpellId ?? 0})"
            : S09Blocked(manager, cell, $"spell {cell.SpellId}") ?? S09Blocked(manager, held, $"the bar's spell {held.SpellId}");
        if (blocked is not null)
        {
            await TakeOffPutOn();
            Check(S09DoubleClickName, false, $"tab={tab} {blocked}");
            return;
        }

        var mark = session.ActionLog.Count;
        await S09DoubleClickAsync(manager, cell);
        await Frames(4);
        var after = session.State.Self.Spellbook.Bar(tab);
        var expected = $"AddSpellFavorite spell={cell.SpellId} index={bar.Length + 1} bar={tab}";
        var adds = S09LogSince(session, mark, ActionKind.AddSpellFavorite);
        var addOk = adds.Count == 1 && adds[0] == expected && after.Length == bar.Length + 1 && after[^1] == cell.SpellId;
        var heldMark = session.ActionLog.Count;
        var selection = window.SelectedSpell;
        await Frames(20);
        await S09DoubleClickAsync(manager, held!);
        await Frames(4);
        var heldOk = S09LogSince(session, heldMark, ActionKind.AddSpellFavorite).Count == 0 && session.State.Self.Spellbook.Bar(tab).SequenceEqual(after) && window.SelectedSpell == selection;
        Check(
            S09DoubleClickName,
            addOk && heldOk,
            $"tab={tab} spell={cell.SpellId} sent=[{string.Join(";", adds)}] expected='{expected}' bar_length={bar.Length}->{after.Length} held_spell={held!.SpellId} put_on_for_the_check={putOn} held_unchanged={heldOk}");
        var undo = session.Actions.RemoveSpellFavorite(cell.SpellId, tab, ActionSource.Host);
        await WaitFor(() => undo.IsCompleted, 5.0);
        await TakeOffPutOn();
    }

    // The lowest SpellTable id the book lacks, with a rough level the book's word shows, that no other play check learns (their constants, read, not retyped; the learn check of PlayChecks.cs learns 2 and 3).
    private static SpellInfo? S09FreeSpell(Lifestone.Client.Session.GameSession session)
    {
        uint[] others = [BuffSpellId, FizzleSpellId, WindupSpellId, FlameBoltSpellId, ShockWaveSpellId, 2, 3];
        var book = session.State.Self.Spellbook;
        for (uint id = 1; id < ushort.MaxValue; id++)
        {
            if (Array.IndexOf(others, id) < 0 && !book.Knows(id) && session.Spell(id) is { } info && SpellFormulaRules.LevelByRoughHeuristic(info.Formula) is >= 1 and <= 9 && !GameSpellbookPage.IsFilteredOut(book.Filters, info))
            {
                return info;
            }
        }

        return null;
    }

    // The listed spells whose cell centre is inside the list's box: a learned spell scrolls the list to itself (RecvNotice_SpellAdded), so the first cells can be above the view.
    private static List<UiItem> S09CellsInView(GameSpellbookPage book)
    {
        var view = book.List.ScreenBox;
        var cells = new List<UiItem>();
        for (var i = 0; i < book.List.CellCount; i++)
        {
            if (book.List.CellAt(i) is { SpellId: not 0 } c)
            {
                var x = (c.ScreenBox.X0 + c.ScreenBox.X1) / 2;
                var y = (c.ScreenBox.Y0 + c.ScreenBox.Y1) / 2;
                if (view.X0 <= x && x < view.X1 && view.Y0 <= y && y < view.Y1)
                {
                    cells.Add(c);
                }
            }
        }

        return cells;
    }

    private static uint S09Digit(UiItem? cell, int slot, uint property) =>
        slot >= 0 && cell?.ShortcutNumberElement is { } element && element.InqProperty(property, out var found) && found is Lifestone.Data.Ui.UiArrayProperty array && slot < array.Items.Count && array.Items[slot] is Lifestone.Data.Ui.UiDataIdProperty id ? id.Value : 0;

    private static List<string> S09LogSince(Lifestone.Client.Session.GameSession session, int mark, ActionKind kind)
    {
        var list = new List<string>();
        for (var i = mark; i < session.ActionLog.Count; i++)
        {
            if (session.ActionLog[i].Kind == kind)
            {
                list.Add(session.ActionLog[i].Summary);
            }
        }

        return list;
    }

    private async Task S09DoubleClickAsync(UiElementManager manager, UiElement element)
    {
        var box = element.ScreenBox;
        var x = (box.X0 + box.X1) / 2;
        var y = (box.Y0 + box.Y1) / 2;
        manager.Input.MouseMove(x, y);
        await Frames(2);
        manager.Input.MouseButton(UiMouseButton.Left, true, doubleClick: true);
        manager.Input.MouseButton(UiMouseButton.Left, false);
        await Frames(2);
    }
}
