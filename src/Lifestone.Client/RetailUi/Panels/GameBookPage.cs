using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.World;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The books page (panel 2; <c>gmBookUI</c>, class 0x10000019, page 0x10000182; 11.6096 0x004BB6E0 to 0x004BCB30; docs/retail-ui.md section 23.19): a book, a note or a scroll read page by page, and the
/// player's own pages written, added and deleted. The server opens it (a Use of the book: ACE's <c>Book.ActOnUse</c> sends the BookDataResponse); its toggle (<see cref="ToggleAction"/>, the close button
/// 0x1000010E) closes it through the host. <see cref="BookModel"/> holds every decision; this controller applies them to the elements and sends the model's requests.
/// </summary>
/// <remarks>
/// <para><b>Built</b> (<c>gmBookUI::PostInit</c> 0x004BB9F0): the title 0x1000010F, the page text 0x10000111 (999 characters, the layout's 0x1E), Prev 0x10000114, Next 0x10000115, the page menu 0x10000470
/// with its closed face's label 0x1000047B; the four notices (the session's <see cref="BookDataArrived"/>, <see cref="BookPageAdded"/>, <see cref="BookPageDeleted"/>, <see cref="BookPageArrived"/>; the
/// modify answer, which retail drops, is only logged).</para>
/// <para><b>The range check</b> (<c>OpenBook</c>, <c>CPlayerSystem::RegisterObjectRangeHandler</c> 0x00561040): a book in the object table that the player does not own when it opens closes once a second's check finds it beyond its
/// use radius, both radii counted, in 3D (<c>ObjectsInRange</c> 0x0058CFD0), or gone from the object table (<c>gmBookUI::OnObjectRangeExit</c> 0x004BB6E0). The radii are unread: the vendor model's
/// margin stands in (<c>TODO(m4-vendor-close-rule)</c>, logged once).</para>
/// <para><b>Fixes</b> (each restored by its flag): <see cref="UiRetailGlitches.BookStalePage"/>, <see cref="UiRetailGlitches.BookBlankJump"/>, <see cref="UiRetailGlitches.BookUnansweredWait"/>.</para>
/// </remarks>
public sealed class GameBookPage : IGamePanel, IUiElementListener, IDisposable
{
    /// <summary>The books page's panel id.</summary>
    public const uint Page = 2;

    /// <summary>gmBookUI's class (<c>gmBookUI::Register</c>, 11.6096 0x004BBB00).</summary>
    public const uint ClassId = 0x10000019;

    /// <summary>The page element (layout 0x21000019's 0x10000182, from source layout 0x2100006E).</summary>
    public const uint PageElementId = 0x10000182;

    /// <summary>The title (<c>m_titleText</c>).</summary>
    public const uint TitleId = 0x1000010F;

    /// <summary>The page text (<c>m_pageText</c>).</summary>
    public const uint TextId = 0x10000111;

    /// <summary>Prev (<c>m_prevButton</c>).</summary>
    public const uint PrevId = 0x10000114;

    /// <summary>Next (<c>m_nextButton</c>).</summary>
    public const uint NextId = 0x10000115;

    /// <summary>The page menu (<c>m_pageMenu</c>).</summary>
    public const uint MenuId = 0x10000470;

    /// <summary>The menu's selection display (its property 0x08), which <c>UIElement_Menu::NewSelection</c> fills with the selected row's text.</summary>
    public const uint MenuFaceId = 0x10000473;

    /// <summary>The "Page N" label of the menu's closed face (<c>m_menuSelectionPageNumText</c>).</summary>
    public const uint MenuLabelId = 0x1000047B;

    /// <summary>The "Page N" label inside each menu row (<c>AddPageInfo</c>).</summary>
    public const uint RowLabelId = 0x10000479;

    /// <summary>The close button (its input action is the page's toggle, <see cref="ToggleAction"/>).</summary>
    public const uint CloseId = 0x1000010E;

    /// <summary>
    /// The page's toggle: an action of map 0x10000009 with class 0 and no name in ActionMap 0x26000000, so the keyboard window cannot bind it, and neither KEYMAP 0x10000001 nor KEYMAP 1 binds it.
    /// Retail has no key for the page: the server's open and the close button are the ways.
    /// </summary>
    public const uint ToggleAction = 0x10000004;

    /// <summary><c>CalculateObjectRangeChecks</c>' interval for the book's handler (the 1.0 <c>OpenBook</c> passes).</summary>
    public const double RangeCheckSeconds = 1.0;

    private readonly UiLoginContext _context;
    private readonly GamePanelHost _host;
    private readonly UiElementManager _manager;
    private readonly IGameSessionView _session;
    private readonly UiElement _page;
    private readonly UiTextElement? _title;
    private readonly UiTextElement? _text;
    private readonly UiButton? _prev;
    private readonly UiButton? _next;
    private readonly UiMenu? _menu;
    private readonly UiTextElement? _menuLabel;
    private readonly IDisposable[] _subscriptions;
    private readonly BookModel _model = new();
    private readonly List<(ActionHandle Handle, uint Book)> _writes = new(2);
    private ActionHandle? _pending;
    private bool _askAgain;
    private uint _askedAgainFor;
    private ActionHandle? _askAgainRequest;
    private bool _rangeChecked;
    private double _nextRangeCheck = double.NaN;
    private string _bookName = string.Empty;
    private bool _disposed;

    private GameBookPage(UiLoginContext context, GamePanelHost host, UiElement page)
    {
        _context = context;
        _host = host;
        _manager = context.Manager;
        _session = context.Session;
        _page = page;
        _title = Find<UiTextElement>(TitleId, "title");
        _text = Find<UiTextElement>(TextId, "page text");
        _prev = Find<UiButton>(PrevId, "Prev button");
        _next = Find<UiButton>(NextId, "Next button");
        _menu = Find<UiMenu>(MenuId, "page menu");
        _menuLabel = Find<UiTextElement>(MenuLabelId, "menu label");
        _model.RetailUnshownClose = Retail(UiRetailGlitches.BookUnansweredWait);
        RetailUnconfirmed = _manager.Services.RetailBookUnconfirmed;

        // The never-opened page: the layout makes the text editable (0x16 = true); with the fix it is read-only until a book's page says otherwise.
        if (!Retail(UiRetailGlitches.BookStalePage))
        {
            SetEditable(false);
        }

        _subscriptions =
        [
            _session.Events.Subscribe<BookDataArrived>(OnBookData),
            _session.Events.Subscribe<BookPageArrived>(OnBookPage),
            _session.Events.Subscribe<BookPageAdded>(OnBookPageAdded),
            _session.Events.Subscribe<BookPageDeleted>(OnBookPageDeleted),
            _session.Events.Subscribe<BookPageModified>(OnBookPageModified),
        ];
        page.RegisterForElementMessages(this);
    }

    /// <summary>Makes the books page's controller (the factory <c>GamePanels.S12.cs</c> queues); null, with the reason logged, when the page is missing.</summary>
    public static GameBookPage? Create(GamePanels panels)
    {
        ArgumentNullException.ThrowIfNull(panels);
        if (panels.Host.ElementFor(Page) is not { } page)
        {
            panels.Context.Manager.Services.Log.Error(UiElementManager.Category, $"gmBookUI: the books page (panel {Page}) is missing from the layout; it is not built (TODO(book-layout))");
            return null;
        }

        return new GameBookPage(panels.Context, panels.Host, page);
    }

    /// <inheritdoc/>
    public uint PanelId => Page;

    /// <summary>The open book's guid, or 0.</summary>
    public uint Book => _model.Book;

    /// <summary>The current page (0-based), or -1.</summary>
    public int CurrentPage => _model.Current;

    /// <summary>The pages in the window's list.</summary>
    public int PageCount => _model.PageCount;

    /// <summary>The open book's maxNumPages.</summary>
    public int MaxPages => _model.MaxPages;

    /// <summary>True while a request is out.</summary>
    public bool RequestPending => _model.RequestPending;

    /// <summary>The scribe name the open book came with (retail stores it and shows it nowhere; tests).</summary>
    public string ScribeName => _model.ScribeName;

    /// <summary>The title as shown.</summary>
    public string Title => _title?.Text ?? string.Empty;

    /// <summary>The page text as shown.</summary>
    public string PageText => _text?.Text ?? string.Empty;

    /// <summary>True while the page text may be written.</summary>
    public bool PageEditable => _text?.Editable == true;

    /// <summary>The text element of the page (play checks type into it).</summary>
    public UiTextElement? TextElement => _text;

    /// <summary>The page menu.</summary>
    public UiMenu? Menu => _menu;

    /// <summary>The closed face's selection display as shown (the selected row's text).</summary>
    public string MenuFace => (_menu?.GetChildRecursive(MenuFaceId) as UiTextElement)?.Text ?? string.Empty;

    /// <summary>The closed face's "Page N" label as shown.</summary>
    public string MenuLabel => _menuLabel?.Text ?? string.Empty;

    /// <summary>True while Prev is ghosted.</summary>
    public bool PrevGhosted => _prev?.State == UiStateIds.Ghosted;

    /// <summary>True while Next is ghosted.</summary>
    public bool NextGhosted => _next?.State == UiStateIds.Ghosted;

    /// <summary>The last line the page put in the spew box, or null.</summary>
    public string? LastSpewLine { get; private set; }

    /// <summary>How many books the page opened.</summary>
    public int Opens { get; private set; }

    /// <summary>The menu's rows: each row's text and its "Page N" label.</summary>
    public IReadOnlyList<(string Text, string Label)> MenuRows()
    {
        if (_menu is not { } menu)
        {
            return [];
        }

        var rows = new (string, string)[menu.ItemCount];
        for (var i = 0; i < rows.Length; i++)
        {
            var row = menu.GetItem(i) as UiTextElement;
            var label = row?.GetChildRecursive(RowLabelId) as UiTextElement;
            rows[i] = (row?.Text ?? string.Empty, label?.Text ?? string.Empty);
        }

        return rows;
    }

    /// <inheritdoc/>
    public void OnShown()
    {
    }

    /// <inheritdoc/>
    /// <remarks><c>gmBookUI::OnVisibilityChanged</c> (0x004BC8F0): the range check is dropped and the book closed.</remarks>
    public void OnHidden()
    {
        CloseBook();
        _askedAgainFor = 0;
    }

    /// <inheritdoc/>
    public void Step(double now)
    {
        CheckWrites();
        if (_model.Book == 0)
        {
            return;
        }

        if (_pending is { IsCompleted: true } pending)
        {
            _pending = null;
            var askedAgain = ReferenceEquals(pending, _askAgainRequest);
            _askAgainRequest = null;
            if (_model.RequestPending && pending.Outcome is { Kind: not (ActionOutcomeKind.Confirmed or ActionOutcomeKind.ServerError) } outcome)
            {
                Unanswered(pending, outcome, askedAgain);
            }
        }

        if (_askAgain && _model.AskBookAgain())
        {
            _askAgain = false;
            _askedAgainFor = _model.Book;
            _manager.Services.Log.Info(UiElementManager.Category, $"gmBookUI: the server refused a page write, so the book 0x{_model.Book:X8} is asked for again and its pages show as the server holds them");
            SendOutbox();
            _askAgainRequest = _pending;
        }

        if (!_rangeChecked)
        {
            return;
        }

        if (double.IsNaN(_nextRangeCheck))
        {
            _nextRangeCheck = now + RangeCheckSeconds;
            return;
        }

        if (now < _nextRangeCheck)
        {
            return;
        }

        _nextRangeCheck = now + RangeCheckSeconds;
        if (OutOfRange(out var why))
        {
            _manager.Services.Log.Info(UiElementManager.Category, $"gmBookUI: the book 0x{_model.Book:X8} is out of range ({why}); the page closes (OnObjectRangeExit)");
            _host.SetPanelVisibility(Page, false);
        }
    }

    /// <inheritdoc/>
    /// <remarks><c>gmBookUI::ListenToElementMessage</c> (11.6096 0x004BC6A0).</remarks>
    public UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        var element = message.Element;
        switch (message.MessageId)
        {
            case UiMessageIds.ButtonClick when ReferenceEquals(element, _prev):
                SetCurPage(_model.Current - 1);
                break;
            case UiMessageIds.ButtonClick when ReferenceEquals(element, _next):
                SetCurPage(_model.Current + 1);
                break;
            case UiMessageIds.MenuSelection when ReferenceEquals(element, _menu):
                SetCurPage(_menu!.SelectedIndex);
                _menuLabel?.SetText(BookRules.PageLabel(_menu.SelectedIndex)); // UpdateMenuSelectionInfo (0x004BBBB0): the index read again after the turn
                break;
            case UiMessageIds.Click when ReferenceEquals(element, _text) && !_text!.Editable:
                ClickedReadOnly();
                break;
        }

        return UiListenResult.Default;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        _page.UnregisterForElementMessages(this);
    }

    private T? Find<T>(uint id, string what)
        where T : UiElement
    {
        if (_page.GetChildRecursive(id) is T found)
        {
            return found;
        }

        _manager.Services.Log.Error(UiElementManager.Category, $"gmBookUI: the books page lacks its {what} 0x{id:X8} (or it is not a {typeof(T).Name}); the page works without it (TODO(book-layout))");
        return null;
    }

    private bool Retail(UiRetailGlitches glitch) => (_manager.Services.RetailGlitches & glitch) != 0;

    private uint Player => _session.State.Self.Guid;

    private string PlayerName => _session.State.Self.Name ?? string.Empty;

    /// <summary><c>gmBookUI::OpenBook</c> (see <see cref="BookModel.Open"/>).</summary>
    private void OnBookData(in BookDataArrived e)
    {
        var data = e.Data;
        _host.SetPanelVisibility(Page, true);
        var keep = _model.Book == data.Book ? _model.Current : 0;
        if (_model.Book != 0)
        {
            CloseBook();
        }

        Opens++;
        _model.Open(data);
        UpdateMenu();
        SetCurPage(BookRules.OpenPage(_model.PageCount, keep));
        _bookName = BookName(data.Book);
        _title?.SetText(BookRules.TitleOf(_model, _bookName));
        _rangeChecked = _session.State.Objects.TryGet(data.Book, out _) && !Holds(data.Book); // OpenBook registers the check only for an object it finds that is not owned
        _nextRangeCheck = double.NaN;
        _manager.Services.Log.Info(UiElementManager.Category, $"gmBookUI: book 0x{data.Book:X8} opened: {_model.PageCount} of {_model.MaxPages} pages, page {_model.Current + 1}, range check {(_rangeChecked ? "on" : "off")}");
    }

    /// <summary><c>BookPageDataResponseEvent</c> (see <see cref="BookModel.OnPage"/>).</summary>
    private void OnBookPage(in BookPageArrived e)
    {
        if (_model.OnPage(e.Page))
        {
            DisplayPageData();
        }

        if (!_model.RequestPending)
        {
            _pending = null;
        }
    }

    /// <summary><c>BookAddPageResponseEvent</c> (see <see cref="BookModel.OnAdd"/>).</summary>
    private void OnBookPageAdded(in BookPageAdded e)
    {
        switch (_model.OnAdd(e.Answer, Player, PlayerName))
        {
            case BookAddResult.Inserted:
                _pending = null;
                AddPageInfo(_model.Current, BookRules.NewPageText(PlayerName));
                DisplayPageData();
                break;
            case BookAddResult.ReAsked:
                SendOutbox();
                break;
        }
    }

    private void OnBookPageDeleted(in BookPageDeleted e) =>
        _manager.Services.Log.Debug(UiElementManager.Category, $"gmBookUI: a delete answer for book 0x{e.Answer.Book:X8} page {e.Answer.Page} success {e.Answer.Success} (retail's window ignores it)");

    private void OnBookPageModified(in BookPageModified e) =>
        _manager.Services.Log.Debug(UiElementManager.Category, $"gmBookUI: a write answer for book 0x{e.Answer.Book:X8} page {e.Answer.Page} (retail drops it)");

    /// <summary><c>gmBookUI::SetCurPage</c> (see <see cref="BookModel.SetCurPage"/>), with its effects on the elements.</summary>
    private void SetCurPage(int n)
    {
        var turn = _model.SetCurPage(n, PageText, Player, Retail(UiRetailGlitches.BookBlankJump));
        SendOutbox();
        if (turn.Closed == BookCloseKind.Deleted)
        {
            UpdateMenu(); // CloseCurPage's own UpdateMenu after the delete
        }

        switch (turn.Kind)
        {
            case BookTurnKind.Ignored:
                return;
            case BookTurnKind.Refused:
                Spew(BookRules.AlreadyOpenLine(_bookName));
                SelectRow(_model.Current);
                return;
            case BookTurnKind.Shown:
                DisplayPageData();
                break;
            default:
                ClearPage();
                break;
        }

        SelectRow(_model.Current);
        _prev?.SetState(_model.Current > 0 ? UiStateIds.Normal : UiStateIds.Ghosted);
        _next?.SetState(_model.Current < _model.MaxPages - 1 ? UiStateIds.Normal : UiStateIds.Ghosted);
    }

    /// <summary>The menu selects row <paramref name="index"/> with a broadcast when its selection differs (its MenuSelection updates the closed face's label).</summary>
    private void SelectRow(int index)
    {
        if (_menu is not { } menu || menu.SelectedIndex == index)
        {
            return;
        }

        menu.SetSelectedItem(menu.GetItem(index), broadcast: true);
    }

    /// <summary><c>gmBookUI::UpdateMenu</c> (0x004BBC10): one row per page (its author), then "(blank)" up to the window's maxNumPages; nothing without a list.</summary>
    private void UpdateMenu()
    {
        if (_menu is not { } menu)
        {
            return;
        }

        menu.Flush();
        if (_model.Pages is not { } pages)
        {
            return;
        }

        var psr = BookRules.IsPsr(_session.State.Self.Qualities);
        for (var i = 0; i < pages.Count; i++)
        {
            AddPageInfo(i, BookRules.MenuText(pages[i], psr));
        }

        for (var i = pages.Count; i < _model.MaxPages; i++)
        {
            AddPageInfo(i, BookRules.BlankRow);
        }
    }

    /// <summary><c>gmBookUI::AddPageInfo</c> (0x004BBB20): row <paramref name="index"/> replaced by <paramref name="text"/>, its label "Page N".</summary>
    private void AddPageInfo(int index, string text)
    {
        if (_menu is not { } menu || index < 0)
        {
            return;
        }

        var row = menu.ReplaceTextItem(UiStringRef.FromLiteral(text), Math.Min(index, menu.ItemCount));
        if (row?.GetChildRecursive(RowLabelId) is UiTextElement label)
        {
            label.SetText(BookRules.PageLabel(index));
        }
        else if (row is not null)
        {
            _manager.LogOnce("book:row-label", LogSeverity.Error, $"gmBookUI: a page menu row lacks its label 0x{RowLabelId:X8}; the rows show the author only (TODO(book-layout))");
        }
    }

    /// <summary><c>gmBookUI::DisplayPageData</c> (0x004BBE70): the current page's text, editable when it is the player's or ignores its author.</summary>
    private void DisplayPageData()
    {
        if (_model.CurrentPage is not { } page || _text is not { } text)
        {
            return;
        }

        text.SetText(page.Text);
        var editable = BookRules.IsEditable(page, Player);
        if (!editable)
        {
            text.Deselect();
        }

        SetEditable(editable);
    }

    /// <summary>The page while a request is out: cleared, deselected and read-only.</summary>
    private void ClearPage()
    {
        if (_text is not { } text)
        {
            return;
        }

        text.SetText(string.Empty);
        text.Deselect();
        SetEditable(false);
    }

    /// <summary><c>gmBookUI::SetEditable</c> (0x004BB8E0): the text's attribute 0x16 only.</summary>
    private void SetEditable(bool editable) => _text?.SetBoolProperty(UiPropertyIds.TextEditable, editable);

    /// <summary>A click on the page text while it cannot be written (see <see cref="BookModel.Click"/>).</summary>
    private void ClickedReadOnly()
    {
        switch (_model.Click())
        {
            case BookClickResult.MakeEditable:
                SetEditable(true);
                break;
            case BookClickResult.OnlyAuthor:
                Spew(BookRules.OnlyAuthorLine(_model.CurrentPage!.AuthorName));
                break;
            case BookClickResult.CannotChange:
                Spew(BookRules.CannotChangeLine);
                break;
        }
    }

    /// <summary><c>gmBookUI::CloseBook</c> (0x004BC190): the current page saved or deleted, the book forgotten; with the fix the elements clear too (<see cref="UiRetailGlitches.BookStalePage"/>).</summary>
    private void CloseBook()
    {
        if (_model.Book != 0)
        {
            var closed = _model.CloseCurPage(PageText, Player);
            SendOutbox();
            if (closed == BookCloseKind.Deleted && Retail(UiRetailGlitches.BookStalePage))
            {
                UpdateMenu();
            }
        }

        _model.Close();
        _askAgain = false;
        _pending = null;
        _askAgainRequest = null;
        _rangeChecked = false;
        _nextRangeCheck = double.NaN;
        if (Retail(UiRetailGlitches.BookStalePage))
        {
            return;
        }

        _title?.SetText(string.Empty);
        _menu?.Flush();
        _menu?.SetSelectedItem(null, broadcast: false); // Flush drops the selection without NewSelection (11.6096 0x0046D140), which clears the face's display
        _menuLabel?.SetText(string.Empty);
        ClearPage();
    }

    /// <summary>Sends the model's requests in order; a page or book request becomes the pending one.</summary>
    private void SendOutbox()
    {
        if (_model.Outbox.Count == 0)
        {
            return;
        }

        var actions = _session.Actions;
        var book = _model.Book;
        foreach (var send in _model.Outbox)
        {
            switch (send.Kind)
            {
                case BookSendKind.ReadBook:
                    _pending = actions.ReadBook(book, ActionSource.Ui);
                    break;
                case BookSendKind.ReadPage:
                    _pending = actions.ReadBookPage(book, send.Page, ActionSource.Ui);
                    break;
                case BookSendKind.AddPage:
                    _pending = actions.AddBookPage(book, ActionSource.Ui);
                    break;
                case BookSendKind.ModifyPage:
                    _writes.Add((actions.ModifyBookPage(book, send.Page, send.Text ?? string.Empty, ActionSource.Ui), book));
                    break;
                default:
                    _writes.Add((actions.DeleteBookPage(book, send.Page, ActionSource.Ui), book));
                    break;
            }
        }

        _model.Outbox.Clear();
    }

    /// <summary>The fix for a refused page write is off (<c>--retail-book-unconfirmed</c>, <see cref="UiServices.RetailBookUnconfirmed"/>): the window keeps its copy, as retail's.</summary>
    public bool RetailUnconfirmed { get; set; }

    /// <summary>
    /// The page writes and deletes the window sent: one that ends other than Confirmed (refused at send, timed out, or refused by the server) is logged, since the window's copy already holds the change.
    /// Retail drops the answers and keeps that copy (<see cref="RetailUnconfirmed"/>). The fix asks for the same book again while it is open (<see cref="BookModel.AskBookAgain"/>, at the next free
    /// moment), so the page shows what the server holds, but only after the server's own refusal (ServerError): ACE answers a write whenever it finds the book (<c>Player.HandleActionBookModifyPage</c>
    /// always true, <c>HandleActionBookDeletePage</c> with the success), and its <c>ReadBook</c> runs the same <c>FindObject(MyInventory | LastUsedHook)</c>, so after a write that timed out the BookData
    /// would go unanswered too.
    /// </summary>
    private void CheckWrites()
    {
        for (var i = _writes.Count - 1; i >= 0; i--)
        {
            var (write, book) = _writes[i];
            if (!write.IsCompleted)
            {
                continue;
            }

            _writes.RemoveAt(i);
            if (write.Outcome is not { } outcome || outcome.Kind == ActionOutcomeKind.Confirmed)
            {
                if (book == _askedAgainFor)
                {
                    _askedAgainFor = 0; // the server took a write again: a later failure may ask once more
                }

                continue;
            }

            var open = book != 0 && book == _model.Book;
            var refused = outcome.Kind == ActionOutcomeKind.ServerError;
            var again = !RetailUnconfirmed && open && refused && book != _askedAgainFor; // once until a write of the book is confirmed: the reopen saves its current page, which a server that refuses it would refuse again
            _askAgain |= again;
            var what = again ? ", so the book is asked for again"
                : RetailUnconfirmed ? "; the window keeps its copy (--retail-book-unconfirmed)"
                : !open ? "; the book is no longer open"
                : !refused ? "; the server did not answer it, and ACE answers a book request only for a book it finds, so the book is not asked for again"
                : "; the book was asked for again already and no write has been confirmed since, so it is not asked again";
            _manager.Services.Log.Warn(UiElementManager.Category, $"gmBookUI: the page request {write.Summary} ended {outcome.Kind} ({outcome.Detail}); the server may not hold what the window showed{what}");
        }
    }

    /// <summary>
    /// A request that ended without its answer (<see cref="UiRetailGlitches.BookUnansweredWait"/>: retail waits for good). The fix's own ask again (<paramref name="askedAgain"/>) is a request retail never
    /// sends, so it is dropped at its time whatever that flag says.
    /// </summary>
    private void Unanswered(ActionHandle pending, ActionOutcome outcome, bool askedAgain)
    {
        if (askedAgain)
        {
            _model.RequestPending = false;
            _manager.Services.Log.Warn(UiElementManager.Category, $"gmBookUI: the book asked for again after a refused write ({pending.Summary}) ended {outcome.Kind} ({outcome.Detail}); retail never sends that request, so the page drops it and keeps its copy");
            return;
        }

        if (Retail(UiRetailGlitches.BookUnansweredWait))
        {
            _manager.LogOnce("book:wait", LogSeverity.Warning, $"gmBookUI: a book request ended without an answer ({pending.Summary}: {outcome.Kind}); the page waits for good, as retail's does (--retail-book-wait)");
            return;
        }

        _model.RequestPending = false;
        _manager.LogOnce("book:unanswered", LogSeverity.Warning, "gmBookUI: a book request got no answer, so the page drops it (retail waits for good; --retail-book-wait restores that)");
        _manager.Services.Log.Warn(UiElementManager.Category, $"gmBookUI: the book request {pending.Summary} ended {outcome.Kind} ({outcome.Detail}); the page no longer waits for it");
    }

    private void Spew(string line)
    {
        LastSpewLine = line;
        _manager.Services.Log.Info(UiElementManager.Category, $"gmBookUI: \"{line}\"");
        _context.Notices?.DisplayStringInfo(UiNoticeRouter.SpewBoxTextType, UiStringRef.FromLiteral(line));
    }

    /// <summary>The book's NAME_APPROPRIATE name (<see cref="RetailObjectName"/>), or "" when its object is not known.</summary>
    private string BookName(uint book)
    {
        if (!_session.State.Objects.TryGet(book, out var obj))
        {
            _manager.LogOnce("book:no-object", LogSeverity.Warning, $"gmBookUI: the book 0x{book:X8} is not in the object table, so it has no name for the title (TODO(book-no-object))");
            return string.Empty;
        }

        return RetailObjectName.Appropriate(obj, _manager.Services.MaterialName);
    }

    /// <summary><c>ACCWeenieObject::IsOwnedByPlayer</c>: worn, in the main pack, or in a pack the player holds.</summary>
    private bool Holds(uint guid)
    {
        var state = _session.State;
        if (guid == 0)
        {
            return false;
        }

        if (state.Self.Inventory.Contains(guid))
        {
            return true;
        }

        return state.Objects.TryGet(guid, out var obj) && (obj.WielderId == state.Self.Guid || obj.ContainerId == state.Self.Guid || (obj.ContainerId is { } pack && state.Self.Inventory.Contains(pack)));
    }

    /// <summary>
    /// <c>ACCWeenieObject::ObjectsInRange</c> (11.6096 0x0058CFD0) as the book's handler asks it: missing objects are out of range; else the 3D centre distance beyond the use radius plus the radii's stand-in
    /// margin. A book with no position of its own is measured where retail's physics object is: a held one at its holder (<c>CPhysicsObj::UpdateChild</c> 0x00513850 moves a child with its parent; the
    /// holding location's offset is left out), and any other at landblock 0x0000's corner, since <c>CPhysicsObj::leave_world</c> (0x005160A0) zeroes the cell id and <c>LandDefs::get_block_offset</c>
    /// (0x0043E7D0) gives cell 0 the offset of landblock 0x0000 (the local origin the object kept is not tracked here, so the corner stands in for it: <c>TODO(book-range-cell0-origin)</c>, logged once). The player without a position (before the first one)
    /// waits.
    /// </summary>
    private bool OutOfRange(out string why)
    {
        var state = _session.State;
        if (!state.Objects.TryGet(_model.Book, out var book))
        {
            why = "its object is gone";
            return true;
        }

        if (state.Self.Position is not { } here)
        {
            why = string.Empty;
            return false;
        }

        _manager.LogOnce("book:radii", LogSeverity.Info, "gmBookUI: the range check's radii are unread; the vendor model's margin stands in (TODO(m4-vendor-close-rule))");
        var radius = book.UseRadiusOf();
        var a = here.ToGlobal();
        GlobalPosition b;
        if (book.Position is { } there)
        {
            b = there.ToGlobal();
        }
        else if (book.Parent is { } held && state.Objects.TryGet(held.ParentGuid, out var holder) && holder.Position is { } holderAt)
        {
            b = holderAt.ToGlobal();
        }
        else
        {
            _manager.LogOnce("book:range-cell0", LogSeverity.Warning, "gmBookUI: a book with no position and no holder is measured from landblock 0x0000's corner, a placeholder for the local origin retail's physics object keeps (TODO(book-range-cell0-origin))");
            b = new GlobalPosition(0.0, 0.0, 0.0); // cell 0: landblock 0x0000's south-west corner
        }

        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        var dz = a.Z - b.Z;
        var distance = Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
        if (distance > radius + WorldObjectNames.CloseMarginMetres)
        {
            why = distance.ToString("0.0", CultureInfo.InvariantCulture) + " m away, beyond the use radius " + radius.ToString("0.0##", CultureInfo.InvariantCulture);
            return true;
        }

        why = string.Empty;
        return false;
    }
}
