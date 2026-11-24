using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Rendering;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Magic;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The spellbook tab of the spell page (panel 13, <c>gmSpellbookUI</c> 0x1000002E, tab element 0x100002AC; M3 2.2 slice b3, docs/milestones/m3-plan.md section 4.6): the spells the character knows
/// (<see cref="Spellbook.Spells"/>) as icons on the item list 0x10000295, in retail's order, behind the school and level filter buttons. A left or right press on a spell selects it, a double click puts it at the end of
/// the open spell bar, a filter click sends the word to the server, and the delete button asks retail's question and removes the selected spell (retail gap S09).
/// </summary>
/// <remarks>
/// <para>
/// <b>Retail.</b> <c>gmSpellbookUI::UpdateFromPlayerDesc</c> (11.6096 0x0048BDD0) empties the list, asks the description for the spell ids (<c>CACQualities::TranscribeSpells</c>), adds each with
/// <c>AddSpell</c> (0x0048BA80: the spell's base from the SpellTable, dropped when <c>IsFilteredOut</c> (0x0048B190) says so, otherwise inserted at <c>GetSortedInsertionPlace</c> (0x0048B720): before the first cell whose
/// spell has a greater display order) and resets the filter buttons (<c>ResetFilterButtons</c>, 0x0048B270: button state 6, highlight, when the filter's bit is set, else 1). <c>IsFilteredOut</c> shows a spell when the
/// word has its school's bit (creature 1, item 2, life 4, war 8, void 0x2000) and the bit of its level by <c>CSpellBase::InqSpellLevelByRoughHeuristic</c> (11.6096 0x005981D0) (levels 1 to 9: 0x10 up to 0x800, then 0x1000); a spell whose
/// level the heuristic does not give (a first component that is no scarab) is filtered out. A click on a filter button (<c>ListenToElementMessage</c>, 0x0048C2B0 over <c>UpdateFilter</c>, 0x0048B8C0) sets or clears the
/// bit, sends it to the server (<c>CM_Character::Event_SpellbookFilterEvent</c>), rebuilds the list and scrolls to its top. A new spell (<c>RecvNotice_SpellAdded</c>, 0x0048BBB0) is added, selected
/// (<c>SetSelected</c>, 0x0048B820) and scrolled into view. The delete button (<c>DeleteSpell</c>, 0x0048C030) asks a Yes/No question naming the selected spell (a Confirmation in the default queue, the spell in property
/// 0x1000003F), and Yes (<c>DeleteSpellDialogCallback</c>, 0x0048BEF0) sends GameAction 0x01A8 (<c>CM_Magic::Event_RemoveSpell</c>, 0x006A4040); ACE's GameEvent 0x01A8 answer takes the spell out of the book and the
/// list is rebuilt (<c>RecvNotice_SpellRemoved</c>, 0x0048BEE0). A press on a cell selects it, the left (message param 7) and the right (8) alike; a left double press (10) sends
/// <c>CM_Magic::SendNotice_AddSpellShortcut</c> (0x006A4190), which the spellcasting window answers by adding the spell to the end of its open bar.
/// </para>
/// <para>
/// <b>Lifestone.</b> The layout shows no selected-spell name or details (its two texts are the "Spell Schools" and "Spell Levels" captions), so a selection is the cell's highlight only. The list is planned when the tab
/// shows or the book changes (the known ids filtered and sorted by display order, ties by spell id: retail's tie order is its hash table's), then written over frames (<see cref="SpellsPerFrame"/> a frame, in place: a cell that
/// already shows the right spell is left alone) so the 247 spells of a mage cost no frame more than a few milliseconds. The spell names and icons come from the SpellTable through
/// <see cref="IGameSessionView.Spell"/>, which answers null until the table has loaded: the list stays empty until it does and fills when it arrives (never a guess). The filter word is the session's
/// (<see cref="Spellbook.Filters"/>, retail's player module): a click sends GameAction 0x0286 through <see cref="IActionApi.SetSpellbookFilters"/>, and the list is rebuilt with the clicked word at once, as retail stores the word before it sends; the book takes it at the send. A
/// refused send (outside the world) puts the buttons back to the book's word. A learned spell is selected (and highlighted) only when the filter shows it (<c>RecvNotice_SpellAdded</c> 0x0048BBB0). Only the pressed button's bit changes, so a bit no button sets (0x1000, level 9: <c>IsFilteredOut</c> 0x0048B190 reads it,
/// <c>UpdateFilter</c> has no button for it) is sent as the book holds it. The double click calls <see cref="AddToSpellBar"/> (the seam sets it to <see cref="GameSpellcastingPanel.AddSpellToOpenTab"/>). A spell is
/// dragged from the list onto a spell bar (M5 6 s1: the list is a drag source; the drop is <see cref="GameSpellcastingPanel"/>'s). The right press's other half, retail's spell examine
/// (<c>UIElement_ItemList::ListenToElementMessage</c> 0x004E59E0 → <c>ClientUISystem::ExamineSpell</c> 0x00565810), is the list's own (<see cref="UiItemList.Examine"/>, which opens <see cref="GameExaminePanel.OpenSpell"/>); the page does not mark the press handled.
/// </para>
/// <para>
/// <b>Retail's glitch (fixed by default).</b> A rebuilt list (a description, a filter click, a removal: <c>UpdateFromPlayerDesc</c> 0x0048BDD0) highlights no cell (<c>AddSpell</c>), but the selected id stays, so Delete asks about a spell no cell shows (one a filter
/// hides, or one already removed, which ACE refuses with no answer), and two clicks queue two questions. Lifestone keeps the highlight, asks only about a spell the list shows and the book knows, one question at a time,
/// and clears the selection when its spell is removed; <c>--retail-spellbook-delete</c> (<see cref="UiRetailGlitches.SpellbookDelete"/>) restores retail's.
/// </para>
/// </remarks>
public sealed class GameSpellbookPage : IGamePanel, IUiElementListener, IDisposable
{
    /// <summary>The panel id of the spell page.</summary>
    public const uint Page = 13;

    /// <summary>The tab's element, <c>gmSpellbookUI</c> (class 0x1000002E).</summary>
    public const uint TabId = 0x100002AC;

    /// <summary>The page's Spellbook tab button, what <c>UIElement_Panel::OpenTab</c> takes.</summary>
    public const uint TabButtonId = 0x100002A9;

    /// <summary>The class id of <c>gmSpellbookUI</c>.</summary>
    public const uint ClassId = 0x1000002E;

    /// <summary>The spell list (0x10000295).</summary>
    public const uint ListId = 0x10000295;

    /// <summary>The delete-spell button (0x100002A5).</summary>
    public const uint DeleteButtonId = 0x100002A5;

    /// <summary>How many spells are written to the list each frame.</summary>
    public const int SpellsPerFrame = 8;

    /// <summary>How many surplus cells are deleted each frame after a filter narrowed the list.</summary>
    public const int TrimPerFrame = 24;

    private static readonly (uint Id, uint Bit)[] FilterButtons =
    [
        (0x10000298, 0x1), // creature
        (0x10000299, 0x2), // item
        (0x1000029A, 0x4), // life
        (0x1000029B, 0x8), // war
        (0x100005C0, 0x2000), // void
        (0x1000029C, 0x10), // level 1
        (0x1000029D, 0x20),
        (0x1000029E, 0x40),
        (0x1000029F, 0x80),
        (0x100002A0, 0x100),
        (0x100002A1, 0x200),
        (0x100002A2, 0x400),
        (0x1000054E, 0x800), // level 8
    ];

    private readonly UiLoginContext _context;
    private readonly UiElement _tab;
    private readonly UiItemList _list;
    private readonly UiButton?[] _buttons = new UiButton?[FilterButtons.Length];
    private readonly IDisposable _subscription;
    private readonly List<PlanItem> _plan = new(256);
    private readonly Func<uint, UiSpellIcon?> _spellIcon; // the picture fields of a dragged spell (UiDrag.SpellIconOf)
    private bool _pageShown;
    private bool _dirty = true;
    private bool _awaitingTable;
    private bool _filling;
    private int _fillIndex;
    private uint _filters;
    private uint _selectedSpell;
    private uint _retailHighlight; // under --retail-spellbook-delete: the one cell retail shows highlighted (SetSelected's), lost at a rebuild
    private bool _clearHighlight; // the next plan is retail's UpdateFromPlayerDesc rebuild (a description, a removal, a filter word)
    private uint? _pendingFilters; // UpdateFilter's word while its send is queued: retail stores it before it sends
    private bool _scrollToTop;
    private bool _scrollToSelected;
    private uint _deleteDialog;
    private bool _filterRefusedLogged;
    private bool _noSpellBarLogged;
    private bool _unknownSpellLogged;
    private uint _probe;

    private GameSpellbookPage(UiLoginContext context, UiElement tab, UiItemList list)
    {
        _context = context;
        _tab = tab;
        _list = list;
        for (var i = 0; i < FilterButtons.Length; i++)
        {
            _buttons[i] = tab.GetChildRecursive(FilterButtons[i].Id) as UiButton;
        }

        tab.RegisterForElementMessages(this);
        _list.ItemSelected += OnSpellSelected;
        _list.ItemActivated += OnSpellActivated;
        _list.DragSource = true; // M5 6 s1: a spell is dragged from the book onto a spell bar (gmSpellcastingUI::HandleDropRelease 0x004C8520); every item target refuses it
        _spellIcon = id => context.Session.Spell(id) is { } spell ? UiSpellIcon.Of(spell) : null;
        context.Manager.Input.Drag.SpellIconOf ??= _spellIcon;
        _subscription = context.Session.Events.Subscribe<SpellbookChanged>(OnSpellbookChanged);
    }

    /// <inheritdoc/>
    public uint PanelId => Page;

    /// <summary>The spell list.</summary>
    public UiItemList List => _list;

    /// <summary>The filter word the buttons show now (the book's, <see cref="Spellbook.Filters"/>, or a clicked word whose send is still queued).</summary>
    public uint Filters => _filters;

    /// <summary>The spell selected (0 for none).</summary>
    public uint SelectedSpell => _selectedSpell;

    /// <summary>The open delete question's dialog context, or 0.</summary>
    public uint DeleteDialog => _deleteDialog;

    /// <summary>The last filter send (retail gap S09), or null.</summary>
    public ActionHandle? LastFilterAction { get; private set; }

    /// <summary>The last spell removal sent by a Yes (retail gap S09), or null.</summary>
    public ActionHandle? LastDeleteAction { get; private set; }

    /// <summary>
    /// What a double click on a spell does: retail's <c>CM_Magic::SendNotice_AddSpellShortcut</c> (11.6096 0x006A4190), heard by the spellcasting window
    /// (<c>gmSpellcastingUI::RecvNotice_AddSpellShortcut</c>, 0x004C8660). The S09 seam sets it to <see cref="GameSpellcastingPanel.AddSpellToOpenTab"/>; null logs once.
    /// </summary>
    public Action<uint>? AddToSpellBar { get; set; }

    /// <summary>True while the list is still being written (or waiting for the SpellTable).</summary>
    public bool IsFilling => _filling || _awaitingTable;

    /// <summary>True while the list waits for the SpellTable to load (<see cref="IGameSessionView.Spell"/> answers null).</summary>
    public bool AwaitingSpellTable => _awaitingTable;

    /// <summary>How many spells the plan holds (the known spells that pass the filters), once planned.</summary>
    public int PlannedCount => _plan.Count;

    /// <summary>How many times the list was planned (a change of the book or a filter plans it again).</summary>
    public int Plans { get; private set; }

    /// <summary>The largest number of spells one frame wrote (the test checks it against <see cref="SpellsPerFrame"/>).</summary>
    public int MostWrittenInAFrame { get; private set; }

    /// <summary>The ids the list shows, in list order.</summary>
    public IEnumerable<uint> ShownSpells
    {
        get
        {
            for (var i = 0; i < _list.CellCount; i++)
            {
                if (_list.CellAt(i) is { SpellId: not 0 } cell)
                {
                    yield return cell.SpellId;
                }
            }
        }
    }

    /// <summary>The filter button for <paramref name="bit"/> (0x1 creature ... 0x800 level 8), or null.</summary>
    public UiButton? ButtonFor(uint bit)
    {
        for (var i = 0; i < FilterButtons.Length; i++)
        {
            if (FilterButtons[i].Bit == bit)
            {
                return _buttons[i];
            }
        }

        return null;
    }

    /// <summary>The controller for the tab, or null (logged) when the page, the tab or the list is missing from the layout or the item list class is not registered.</summary>
    public static GameSpellbookPage? Create(UiLoginContext context, GamePanelHost host)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(host);
        var tab = host.ElementFor(Page)?.GetChildRecursive(TabId);
        if (tab is null || tab.GetChildRecursive(ListId) is not UiItemList list)
        {
            context.Manager.Services.Log.Warn("retailui", "the spellbook tab (0x100002AC) or its item list (0x10000295) is missing from the spell page, or UIElement_ItemList is not registered; no controller (TODO(m3-spellbook-page))");
            return null;
        }

        return new GameSpellbookPage(context, tab, list);
    }

    /// <summary>
    /// <c>IsFilteredOut</c> (11.6096 0x0048B190): true when the spell of <paramref name="school"/> and rough <paramref name="level"/> is hidden by the filter word <paramref name="filters"/> (only its low 16 bits count).
    /// </summary>
    public static bool IsFilteredOut(uint filters, uint school, int level)
    {
        var word = filters & 0xFFFF;
        var schoolBit = school switch
        {
            4 => 0x1u,
            3 => 0x2u,
            2 => 0x4u,
            1 => 0x8u,
            5 => 0x2000u,
            _ => 0u,
        };
        if (schoolBit == 0 || (word & schoolBit) == 0)
        {
            return true;
        }

        var levelBit = level switch
        {
            1 => 0x10u,
            2 => 0x20u,
            3 => 0x40u,
            4 => 0x80u,
            5 => 0x100u,
            6 => 0x200u,
            7 => 0x400u,
            8 => 0x800u,
            9 => 0x1000u,
            _ => 0u,
        };
        return levelBit == 0 || (word & levelBit) == 0;
    }

    /// <summary><see cref="IsFilteredOut(uint, uint, int)"/> for a SpellTable spell (its school and <c>InqSpellLevelByRoughHeuristic</c>, 11.6096 0x005981D0).</summary>
    public static bool IsFilteredOut(uint filters, SpellInfo spell)
    {
        ArgumentNullException.ThrowIfNull(spell);
        return IsFilteredOut(filters, (uint)spell.School, SpellFormulaRules.LevelByRoughHeuristic(spell.Formula));
    }

    /// <summary>The ids of the known spells that pass <paramref name="filters"/>, in the order the list shows them (display order, then id), for the tests and the play check.</summary>
    public static List<uint> SortedSpells(Spellbook book, IGameSessionView session, uint filters)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(session);
        var items = new List<PlanItem>(book.Count);
        foreach (var id in book.Spells.Keys)
        {
            if (session.Spell(id) is { } info && !IsFilteredOut(filters, info))
            {
                items.Add(new PlanItem(info.DisplayOrder, id, UiSpellIcon.Of(info), info.Name));
            }
        }

        items.Sort(PlanItem.Compare);
        var ids = new List<uint>(items.Count);
        foreach (var item in items)
        {
            ids.Add(item.SpellId);
        }

        return ids;
    }

    /// <inheritdoc/>
    public void OnShown()
    {
        _pageShown = true;
        if (_tab.Visible)
        {
            _list.BeginFill();
            Refresh();
        }
    }

    /// <inheritdoc/>
    public void OnHidden() => _pageShown = false;

    /// <inheritdoc/>
    public void Step(double now)
    {
        if (!_pageShown || !_tab.Visible)
        {
            return;
        }

        if (_awaitingTable)
        {
            // The SpellTable decodes on a worker; ask again each frame until it answers (a dictionary lookup).
            if (TableReady())
            {
                _dirty = true;
            }
        }

        if (_pendingFilters is not null && LastFilterAction is not { IsCompleted: false })
        {
            _pendingFilters = null; // sent (the book holds it) or refused later (the book's word comes back)
            _dirty = true;
        }

        if (_dirty)
        {
            Refresh();
        }

        if (_filling)
        {
            FillSome();
        }
    }

    /// <summary>Plans the list from the session now (the tests and the play check call it; the page calls it as it shows and on a change).</summary>
    public void Refresh()
    {
        _dirty = false;
        var session = _context.Session;
        var book = session.State.Self.Spellbook;
        if (!book.IsKnown)
        {
            // The description has not arrived: nothing to list, nothing to guess.
            _plan.Clear();
            _filling = true; // FillSome clears what a previous book left
            _fillIndex = 0;
            _awaitingTable = false;
            _probe = 0;
            return;
        }

        // The word lives in the session (retail's player module): IsFilteredOut and ResetFilterButtons read it at every rebuild (UpdateFromPlayerDesc, 0x0048BDD0).
        _filters = EffectiveFilters(book);
        ResetFilterButtons();
        if (_clearHighlight)
        {
            _clearHighlight = false;
            _retailHighlight = 0; // UpdateFromPlayerDesc's AddSpell highlights no cell
        }

        _plan.Clear();
        _awaitingTable = false;
        _probe = 0;
        foreach (var id in book.Spells.Keys)
        {
            if (_probe == 0)
            {
                _probe = id;
            }

            var info = session.Spell(id);
            if (info is null)
            {
                if (session.Spell(_probe) is null)
                {
                    _awaitingTable = true;
                    break;
                }

                if (!_unknownSpellLogged)
                {
                    _unknownSpellLogged = true;
                    _context.Manager.Services.Log.Warn("retailui", $"TODO(m3-spellbook-unknown-spell): spell {id} is in the book but not in the SpellTable; retail's InqSpellBase fails for it and the spell is left out of the list");
                }

                continue;
            }

            if (!IsFilteredOut(_filters, info))
            {
                _plan.Add(new PlanItem(info.DisplayOrder, id, UiSpellIcon.Of(info), info.Name));
            }
        }

        if (_awaitingTable)
        {
            _plan.Clear();
            _filling = false;
            return;
        }

        _plan.Sort(PlanItem.Compare);
        Plans++;
        _fillIndex = 0;
        _filling = true;
    }

    /// <summary>
    /// Writes the next spells of the plan into the list now (one frame's worth; <see cref="Step"/> calls it).
    /// <c>TODO(m3-spellbook-first-paint)</c> (4.2 x4, from the code; the live frame is the lead's check): the compositor paints a window's surface only when every image in its dirty area is decoded
    /// (<c>UiCompositor.ImagesReady</c>), and the game's image source decodes on a worker, so cells written ahead of their icons kept the surface unpainted and the previous page on screen for as long as the fill
    /// kept adding undecoded icons (247 spells, 8 a frame). A cell is now written only once its icon has decoded: the next batch's icons are requested ahead, the fill stops at the first one still pending
    /// and goes on next frame, so the page area paints (its frame, then the spells as they come) from the first frame it is open.
    /// </summary>
    public void FillSome()
    {
        var limit = Math.Min(_plan.Count, _fillIndex + SpellsPerFrame);
        var look = Math.Min(_plan.Count, limit + SpellsPerFrame);
        var end = _fillIndex;
        var stalled = false;
        for (var i = _fillIndex; i < look; i++)
        {
            var pending = IconPending(_plan[i].Icon); // also asks the source to start decoding its layers (and composes it when they are ready)
            if (i < limit && !stalled)
            {
                if (pending)
                {
                    stalled = true;
                }
                else
                {
                    end = i + 1;
                }
            }
        }

        var written = 0;
        if (end > _fillIndex)
        {
            _list.EnsureCells(end);
            for (var i = _fillIndex; i < end; i++)
            {
                if (_list.CellAt(i) is not { } cell)
                {
                    break; // the template or layout is missing: the list logs it and stays short
                }

                var item = _plan[i];
                if (cell.SpellId != item.SpellId)
                {
                    cell.ShowSpell(item.Icon, item.Name);
                    written++;
                }

                // Retail's rebuild (UpdateFromPlayerDesc 0x0048BDD0 over AddSpell 0x0048BA80) highlights no cell, and only a click or a learn (SetSelected 0x0048B820) highlights one; Lifestone keeps the selection's highlight
                // (--retail-spellbook-delete restores retail's).
                cell.SetSelected(item.SpellId == (RetailSelection ? _retailHighlight : _selectedSpell));
                _fillIndex = i + 1;
            }
        }

        if (written > MostWrittenInAFrame)
        {
            MostWrittenInAFrame = written;
        }

        if (_fillIndex < _plan.Count)
        {
            return;
        }

        // Done writing: the cells beyond the plan go (a filter narrowed the list), a few a frame.
        var trim = TrimPerFrame;
        while (_list.CellCount > _plan.Count && trim-- > 0)
        {
            _list.DeleteItem(_list.CellCount - 1);
        }

        if (_list.CellCount > _plan.Count)
        {
            return;
        }

        _filling = false;
        if (_scrollToTop)
        {
            _scrollToTop = false;
            _scrollToSelected = false;
            if (_list.CellCount > 0)
            {
                _list.ScrollToShow(0); // UpdateFilter's caller scrolls to the first row (ListenToElementMessage, 0x0048C2B0)
            }
        }
        else if (_scrollToSelected)
        {
            _scrollToSelected = false;
            var index = IndexOfPlanned(_selectedSpell);
            if (index >= 0)
            {
                _list.ScrollToShow(index); // SetSelected scrolls the new spell into view (0x0048B820)
            }
        }
    }

    /// <summary>A click on a filter button, as the listener hears it; the tests call it after toggling the button.</summary>
    public void FilterClicked(uint buttonId)
    {
        for (var i = 0; i < FilterButtons.Length; i++)
        {
            if (FilterButtons[i].Id != buttonId || _buttons[i] is not { } button)
            {
                continue;
            }

            // UpdateFilter (0x0048B8C0): the button's state after the click (6, highlighted: the bit is set) sets or clears its bit in the player module's word; only a changed word is stored and sent
            // (CM_Character::Event_SpellbookFilterEvent, 0x006A2850), and the list is rebuilt from the top. Every other bit goes as the book holds it.
            var bit = FilterButtons[i].Bit;
            var current = EffectiveFilters(_context.Session.State.Self.Spellbook);
            var word = button.Highlighted ? current | bit : current & ~bit;
            if (word == current)
            {
                return;
            }

            _scrollToTop = true;
            var handle = _context.Session.Actions.SetSpellbookFilters(word, ActionSource.Ui);
            LastFilterAction = handle;
            if (handle.IsCompleted && handle.Outcome is { Kind: ActionOutcomeKind.Refused } refused)
            {
                if (!_filterRefusedLogged)
                {
                    _filterRefusedLogged = true;
                    _context.Manager.Services.Log.Warn("retailui", "gmSpellbookUI: the filter change was refused: " + refused.Detail + "; the buttons show the book's word again");
                }

                _scrollToTop = false;
                _filters = current;
                ResetFilterButtons();
                return;
            }

            // Retail stores the word before it sends (UpdateFilter) and rebuilds at once; the send may wait for the next pump, so the page plans with the clicked word until it lands.
            _pendingFilters = handle.IsCompleted ? null : word;
            _clearHighlight = true;
            _dirty = true;
            return;
        }
    }

    /// <inheritdoc/>
    public UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (message.MessageId == UiMessageIds.VisibilityChanged && ReferenceEquals(message.Element, _tab) && message.Param1 != 0)
        {
            _list.BeginFill();
            Refresh(); // the tab was opened
            return UiListenResult.Handled;
        }

        if (message.MessageId == UiMessageIds.MouseDown && message.Param1 == UiMouseActions.Right && _list.GetItemUnderMouse() is UiItem { SpellId: not 0 } pressed)
        {
            // ListenToElementMessage (0x0048C2B0) param 8: the right press selects too. Not handled: the list's own right press examines the spell (UiItemList.Examine).
            OnSpellSelected(_list, pressed);
            return UiListenResult.Default;
        }

        if (message.MessageId == UiMessageIds.ButtonClick)
        {
            var id = message.Element.Desc.ElementId;
            if (id == DeleteButtonId)
            {
                DeleteSpell();
                return UiListenResult.Handled;
            }

            FilterClicked(id);
        }

        return UiListenResult.Default;
    }

    /// <summary>
    /// <c>gmSpellbookUI::DeleteSpell</c> (11.6096 0x0048C030): asks whether to remove the selected spell, naming it; Yes removes it (<see cref="OnDeleteAnswer"/>). Retail needs only a selected id and the spell's name;
    /// Lifestone also needs the book to know it, the list to show it and no question already open (<c>--retail-spellbook-delete</c> drops those three). True when a question was asked.
    /// </summary>
    public bool DeleteSpell()
    {
        var spell = _selectedSpell;
        if (spell == 0 || _context.Session.Spell(spell) is not { } info)
        {
            return false;
        }

        if (!RetailSelection && (_deleteDialog != 0 || !_context.Session.State.Self.Spellbook.Knows(spell) || IndexOfPlanned(spell) < 0))
        {
            return false;
        }

        var text = UiStringRef.FromLiteral(SpellPageRules.DeleteQuestion(info.Name)); // retail's literal (a sprintf, not a table string)
        var data = UiDialogData.Of(UiDialogType.Confirmation, text).WithQueue(DialogFactory.DefaultQueue); // no 0xC3 property: the default queue
        _deleteDialog = _context.Manager.Dialogs.MakeCallbackDialog(data, answer => OnDeleteAnswer(answer, spell)); // the closure carries the spell, retail's property 0x1000003F
        return _deleteDialog != 0;
    }

    /// <summary><c>DeleteSpellDialogCallback</c> (0x0048BEF0): Yes sends GameAction 0x01A8 for the spell the question named (by default only while the book still knows it); No does nothing.</summary>
    private void OnDeleteAnswer(UiDialogData answer, uint spell)
    {
        _deleteDialog = 0;
        if (answer.ConfirmationResponse != true || spell == 0 || (!RetailSelection && !_context.Session.State.Self.Spellbook.Knows(spell)))
        {
            return;
        }

        LastDeleteAction = _context.Session.Actions.RemoveSpell(spell, ActionSource.Ui);
        _context.Manager.Services.Log.Info(UiElementManager.Category, "gmSpellbookUI: delete spell " + spell);
    }

    /// <summary>The word the list filters by: a clicked word whose send is still queued, else the book's.</summary>
    private uint EffectiveFilters(Spellbook book) => _pendingFilters is { } pending && LastFilterAction is { IsCompleted: false } ? pending : book.Filters;

    /// <summary>True under <c>--retail-spellbook-delete</c>: retail's stale, unhighlighted selection.</summary>
    private bool RetailSelection => (_context.Manager.Services.RetailGlitches & UiRetailGlitches.SpellbookDelete) != 0;

    /// <inheritdoc/>
    public void Dispose()
    {
        _subscription.Dispose();
        _list.ItemSelected -= OnSpellSelected;
        _list.ItemActivated -= OnSpellActivated;
        _list.DragSource = false;
        if (ReferenceEquals(_context.Manager.Input.Drag.SpellIconOf, _spellIcon))
        {
            _context.Manager.Input.Drag.SpellIconOf = null;
        }
    }

    /// <summary>True while a layer of <paramref name="icon"/>'s composed picture is still decoding (never when the page has no source, as in a host that decodes at once); once they are ready the picture is composed and kept (<see cref="UiSpellIcons"/>).</summary>
    private bool IconPending(in UiSpellIcon icon) => _context.Manager.SpellIcons.TryGetSpell(icon, out _) == UiImageLookup.Pending;

    /// <summary>The table answers null for every id until it has loaded; probe with the first id the book held when it was planned (no enumerator per frame).</summary>
    private bool TableReady() => _probe == 0 || _context.Session.Spell(_probe) is not null;

    private int IndexOfPlanned(uint spellId)
    {
        for (var i = 0; i < _plan.Count; i++)
        {
            if (_plan[i].SpellId == spellId)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary><c>ResetFilterButtons</c> (0x0048B270): each button in state 6 (highlight) when its bit is set, else 1 (normal).</summary>
    private void ResetFilterButtons()
    {
        for (var i = 0; i < FilterButtons.Length; i++)
        {
            _buttons[i]?.SetState((_filters & FilterButtons[i].Bit) != 0 ? UiStateIds.Highlight : UiStateIds.Normal);
        }
    }

    private void OnSpellbookChanged(in SpellbookChanged change)
    {
        if (change.Change is SpellbookChange.Favorites or SpellbookChange.DesiredComponents)
        {
            return; // the spell bars' and the components page's: the book's list does not change (retail rebuilds it only from UpdateFromPlayerDesc and AddSpell)
        }

        _dirty = true;
        if (change.Change is SpellbookChange.Description or SpellbookChange.Removed || (change.Change == SpellbookChange.Filters && _pendingFilters is null))
        {
            _clearHighlight = true; // UpdateFromPlayerDesc (0x0048BDD0) rebuilds the list; a queued click's own word landing was that click's rebuild already
        }

        if (change is { Change: SpellbookChange.Learned, IsNew: true })
        {
            // RecvNotice_SpellAdded (0x0048BBB0): the new spell is selected (highlighted) and scrolled into view, only when the filter shows it.
            if (_context.Session.Spell(change.SpellId) is { } info && !IsFilteredOut(EffectiveFilters(_context.Session.State.Self.Spellbook), info))
            {
                _selectedSpell = change.SpellId;
                _retailHighlight = change.SpellId;
                _scrollToSelected = true;
            }
        }
        else if (change.Change == SpellbookChange.Removed && change.SpellId == _selectedSpell && !RetailSelection)
        {
            _selectedSpell = 0; // retail keeps the id (nothing clears m_selectedSpellID); Lifestone lets go of a removed spell
        }
    }

    /// <summary>A left double press on a cell (<c>ListenToElementMessage</c> param 10): <c>SendNotice_AddSpellShortcut</c> (0x006A4190), the spell goes to the end of the open spell bar.</summary>
    private void OnSpellActivated(UiItemList list, UiItem cell)
    {
        if (cell.SpellId == 0)
        {
            return;
        }

        if (AddToSpellBar is { } add)
        {
            add(cell.SpellId);
        }
        else if (!_noSpellBarLogged)
        {
            _noSpellBarLogged = true;
            _context.Manager.Services.Log.Warn("retailui", "gmSpellbookUI: a double click on a spell found no spell bar to add it to (the spellcasting window is not attached)");
        }
    }

    /// <summary><c>ListenToElementMessage</c> (0x0048C2B0), a click on a cell: <c>SetSelected</c> (0x0048B820) highlights that spell's cell and clears the others.</summary>
    private void OnSpellSelected(UiItemList list, UiItem cell)
    {
        if (cell.SpellId == 0)
        {
            return;
        }

        _selectedSpell = cell.SpellId;
        _retailHighlight = cell.SpellId;
        for (var i = 0; i < list.CellCount; i++)
        {
            if (list.CellAt(i) is { } other)
            {
                other.SetSelected(other.SpellId == _selectedSpell);
            }
        }
    }

    /// <summary>One spell of the plan: its display order (<c>CSpellBase::_display_order</c>), id, picture fields (<see cref="UiSpellIcon"/>) and name.</summary>
    public readonly record struct PlanItem(uint DisplayOrder, uint SpellId, UiSpellIcon Icon, string Name)
    {
        /// <summary>Display order, then spell id.</summary>
        public static int Compare(PlanItem a, PlanItem b) => a.DisplayOrder != b.DisplayOrder ? a.DisplayOrder.CompareTo(b.DisplayOrder) : a.SpellId.CompareTo(b.SpellId);
    }
}
