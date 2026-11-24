using System.Globalization;
using System.Text;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>One page of the books page's working copy (retail's <c>PageData</c>: author id, name, account, textIncluded, ignoreAuthor, text).</summary>
public sealed class BookModelPage
{
    /// <summary>A page.</summary>
    public BookModelPage(uint authorId, string authorName, string authorAccount, bool textIncluded, bool ignoreAuthor, string text)
    {
        AuthorId = authorId;
        AuthorName = authorName ?? string.Empty;
        AuthorAccount = authorAccount ?? string.Empty;
        TextIncluded = textIncluded;
        IgnoreAuthor = ignoreAuthor;
        Text = text ?? string.Empty;
    }

    /// <summary>The author's guid.</summary>
    public uint AuthorId { get; }

    /// <summary>The author's name.</summary>
    public string AuthorName { get; }

    /// <summary>The author's account (ACE sends a filler to anyone but an admin).</summary>
    public string AuthorAccount { get; }

    /// <summary>True when the text is held (else the window asks for it).</summary>
    public bool TextIncluded { get; }

    /// <summary>True when anyone may change the page.</summary>
    public bool IgnoreAuthor { get; }

    /// <summary>The text (<c>PageData::SetPageText</c>, 11.6096 0x004BB980, as <c>CloseCurPage</c> saves it).</summary>
    public string Text { get; set; }

    /// <summary>The page of a session answer.</summary>
    public static BookModelPage From(BookPageContent page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return new BookModelPage(page.AuthorId, page.AuthorName, page.AuthorAccount, page.TextIncluded, page.IgnoreAuthor, page.Text);
    }
}

/// <summary>A request the books page sends (<c>CM_Writing</c>).</summary>
public enum BookSendKind
{
    /// <summary>0x00AA BookData (<c>Event_BookData</c>, 11.6096 0x006AA260).</summary>
    ReadBook,

    /// <summary>0x00AE BookPageData (<c>Event_BookPageData</c>, 0x006AA440).</summary>
    ReadPage,

    /// <summary>0x00AC BookAddPage (<c>Event_BookAddPage</c>, 0x006AA190).</summary>
    AddPage,

    /// <summary>0x00AB BookModifyPage (<c>Event_BookModifyPage</c>, 0x006AA6E0).</summary>
    ModifyPage,

    /// <summary>0x00AD BookDeletePage (<c>Event_BookDeletePage</c>, 0x006AA330).</summary>
    DeletePage,
}

/// <summary>One request the model decided on, in order.</summary>
/// <param name="Kind">The request.</param>
/// <param name="Page">The page (0 for the book-wide ones).</param>
/// <param name="Text">The text of a modify, else null.</param>
public readonly record struct BookSend(BookSendKind Kind, int Page, string? Text);

/// <summary>What <c>CloseCurPage</c> did.</summary>
public enum BookCloseKind
{
    /// <summary>Nothing (no list, a request out, no current page, or not the player's page).</summary>
    None,

    /// <summary>The page's text was saved and a BookModifyPage sent (even when unchanged).</summary>
    Modified,

    /// <summary>The player's own blank page was deleted from the list and a BookDeletePage sent.</summary>
    Deleted,
}

/// <summary>What <c>SetCurPage</c> did.</summary>
public enum BookTurnKind
{
    /// <summary>Nothing (no list, a request out, out of range, or the page already shown).</summary>
    Ignored,

    /// <summary>Refused: "The %s is already open to a blank page".</summary>
    Refused,

    /// <summary>The page is shown from the list.</summary>
    Shown,

    /// <summary>The page exists without its text: the window clears and asks (BookPageData).</summary>
    AskedPage,

    /// <summary>A new page: the window clears and asks the server to add one (BookAddPage).</summary>
    AskedAdd,
}

/// <summary>The outcome of one <c>SetCurPage</c>.</summary>
/// <param name="Kind">What happened.</param>
/// <param name="Closed">What <c>CloseCurPage</c> did first (only for the last three kinds).</param>
/// <param name="Target">The page now current (after a delete's shift), or the page asked for when refused or ignored.</param>
public readonly record struct BookTurn(BookTurnKind Kind, BookCloseKind Closed, int Target);

/// <summary>What the add-page answer did (<c>BookAddPageResponseEvent</c>).</summary>
public enum BookAddResult
{
    /// <summary>Another book's answer: ignored.</summary>
    Ignored,

    /// <summary>A failure, or a page that is not the current one: the whole book is asked for again (BookData), the request stays out.</summary>
    ReAsked,

    /// <summary>The new page is the player's: inserted and shown, editable; the request is over.</summary>
    Inserted,
}

/// <summary>What a click on the page text while it cannot be written does (<c>ListenToElementMessage</c>, message 0x19).</summary>
public enum BookClickResult
{
    /// <summary>Nothing (no list or no current page).</summary>
    None,

    /// <summary>A page that ignores its author becomes editable; the click goes on into the text.</summary>
    MakeEditable,

    /// <summary>The spew box says "Only %hs can change this page".</summary>
    OnlyAuthor,

    /// <summary>The spew box says "You cannot change this page".</summary>
    CannotChange,
}

/// <summary>
/// The books page's working copy of an open book (retail's <c>gmBookUI</c> state, constructor 11.6096 <c>gmBookUI::gmBookUI</c>, from 11.4186 0x004BAA50; docs/retail-ui.md section 23.19): book id (0 = none),
/// maxNumPages, the page list (null = none), the current page (-1 = none), the pending request, the inscription and the scribe. Every decision of the window is here, pure; the controller
/// (<see cref="GameBookPage"/>) applies it to the elements and sends <see cref="Outbox"/>.
/// </summary>
public sealed class BookModel
{
    /// <summary>The open book's guid, or 0.</summary>
    public uint Book { get; private set; }

    /// <summary>The window's maxNumPages (the BookDataResponse's own).</summary>
    public int MaxPages { get; private set; }

    /// <summary>The page list, or null when no book is open.</summary>
    public List<BookModelPage>? Pages { get; private set; }

    /// <summary>The number of pages in the list (0 without one).</summary>
    public int PageCount => Pages?.Count ?? 0;

    /// <summary>The current page, or -1.</summary>
    public int Current { get; set; } = -1;

    /// <summary>True while a request is out: page turns and the menu do nothing.</summary>
    public bool RequestPending { get; set; }

    /// <summary>The book's inscription ("" when none).</summary>
    public string Inscription { get; private set; } = string.Empty;

    /// <summary>The inscriber's guid, 0 when none.</summary>
    public uint ScribeId { get; private set; }

    /// <summary>The inscriber's name (retail stores it and shows it nowhere).</summary>
    public string ScribeName { get; private set; } = string.Empty;

    /// <summary>The requests decided since the controller last drained it, in order.</summary>
    public List<BookSend> Outbox { get; } = new(4);

    /// <summary>
    /// True while the page text element holds the current page (shown from the list or by its answer); false while its request is out, or after the fix dropped an unanswered one, when the
    /// element holds nothing of the page.
    /// </summary>
    public bool CurrentShown { get; private set; }

    /// <summary>
    /// True for retail's close (<c>--retail-book-wait</c>): <see cref="CloseCurPage"/> then acts on a page that is not shown. Retail never reaches that state, because its request stays out for good;
    /// the fix's dropped request does, and the close would then delete or blank the page with the empty element's text.
    /// </summary>
    public bool RetailUnshownClose { get; set; }

    /// <summary>The current page, or null when it does not exist.</summary>
    public BookModelPage? CurrentPage => Pages is { } pages && Current >= 0 && Current < pages.Count ? pages[Current] : null;

    /// <summary>
    /// <c>gmBookUI::OpenBook</c> (11.4186 0x004BBCA0; 11.6096 0x004BC930 by the class's constant offset, absent from the symbol table) steps 3 and 5: the book, its maxNumPages, a copy of its pages, the
    /// inscription and the scribe; no page current, no request out. The caller closes any open book first and then turns to <see cref="BookRules.OpenPage"/>.
    /// </summary>
    public void Open(BookContents data)
    {
        ArgumentNullException.ThrowIfNull(data);
        Book = data.Book;
        MaxPages = data.MaxPages;
        Pages = new List<BookModelPage>(data.Pages.Count);
        foreach (var page in data.Pages)
        {
            Pages.Add(BookModelPage.From(page));
        }

        Current = -1;
        CurrentShown = false;
        RequestPending = false;
        Inscription = data.Inscription ?? string.Empty;
        ScribeId = data.ScribeId;
        ScribeName = data.ScribeName ?? string.Empty;
    }

    /// <summary><c>gmBookUI::CloseBook</c> (11.6096 0x004BC190), after its <c>CloseCurPage</c>: everything forgotten.</summary>
    public void Close()
    {
        Book = 0;
        MaxPages = 0;
        Pages = null;
        Current = -1;
        CurrentShown = false;
        RequestPending = false;
        Inscription = string.Empty;
        ScribeId = 0;
        ScribeName = string.Empty;
    }

    /// <summary>
    /// <c>gmBookUI::CloseCurPage</c> (11.6096 0x004BBFD0): only with a book, a list, no request out and a current page that exists and is the player's or ignores its author: the player's own blank page
    /// is deleted (BookDeletePage, removed from the list); any other is saved with <paramref name="pageText"/> narrowed as retail narrows it (<see cref="BookRules.Narrow"/>; BookModifyPage, sent even
    /// when unchanged). With the fix (<see cref="RetailUnshownClose"/> false) a page that is not shown is left alone.
    /// </summary>
    public BookCloseKind CloseCurPage(string pageText, uint player)
    {
        if (Book == 0 || Pages is not { } pages || RequestPending || CurrentPage is not { } page || !BookRules.IsEditable(page, player))
        {
            return BookCloseKind.None;
        }

        if (!CurrentShown && !RetailUnshownClose)
        {
            return BookCloseKind.None;
        }

        if (BookRules.IsBlank(pageText) && page.AuthorId == player)
        {
            Outbox.Add(new BookSend(BookSendKind.DeletePage, Current, null));
            pages.RemoveAt(Current);
            return BookCloseKind.Deleted;
        }

        page.Text = BookRules.Narrow(pageText);
        Outbox.Add(new BookSend(BookSendKind.ModifyPage, Current, page.Text));
        return BookCloseKind.Modified;
    }

    /// <summary>
    /// <c>gmBookUI::SetCurPage</c> (11.6096 0x004BC200): see <see cref="BookTurnKind"/>. With <paramref name="retailBlankJump"/> false (the default fix, <c>--retail-book-blank-jump</c> restores retail), a page beyond the
    /// first new one becomes the first new one before retail's rules run.
    /// </summary>
    public BookTurn SetCurPage(int n, string pageText, uint player, bool retailBlankJump)
    {
        if (Pages is not { } pages)
        {
            return new BookTurn(BookTurnKind.Ignored, BookCloseKind.None, n);
        }

        if (!retailBlankJump && n > pages.Count)
        {
            n = pages.Count;
        }

        if (RequestPending || n < 0 || n >= MaxPages || n == Current)
        {
            return new BookTurn(BookTurnKind.Ignored, BookCloseKind.None, n);
        }

        if (n > pages.Count)
        {
            return new BookTurn(BookTurnKind.Refused, BookCloseKind.None, n);
        }

        if (Current != -1 && Current == pages.Count - 1 && n > Current && BookRules.IsBlank(pageText) && CurrentPage is { } last && last.AuthorId == player)
        {
            return new BookTurn(BookTurnKind.Refused, BookCloseKind.None, n);
        }

        var closed = CloseCurPage(pageText, player);
        if (closed == BookCloseKind.Deleted && n > Current)
        {
            n--;
        }

        Current = n;
        if (n < pages.Count)
        {
            if (pages[n].TextIncluded)
            {
                CurrentShown = true;
                return new BookTurn(BookTurnKind.Shown, closed, n);
            }

            Outbox.Add(new BookSend(BookSendKind.ReadPage, n, null));
            RequestPending = true;
            CurrentShown = false;
            return new BookTurn(BookTurnKind.AskedPage, closed, n);
        }

        Outbox.Add(new BookSend(BookSendKind.AddPage, 0, null));
        RequestPending = true;
        CurrentShown = false;
        return new BookTurn(BookTurnKind.AskedAdd, closed, n);
    }

    /// <summary>
    /// <c>gmBookUI::BookPageDataResponseEvent</c> (11.4186 0x004BB470; 11.6096 0x004BC100 by the class's offset, absent from the table): for the open book only, page <paramref name="answer"/>'s page replaces the list's (inserted
    /// when absent) and the request is over. True when the page is the current one (the window then shows it).
    /// </summary>
    public bool OnPage(BookPageContents answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        if (Book == 0 || answer.Book != Book || Pages is not { } pages)
        {
            return false;
        }

        var page = BookModelPage.From(answer.Data);
        if (answer.Page >= 0 && answer.Page < pages.Count)
        {
            pages[answer.Page] = page;
        }
        else
        {
            pages.Insert(Math.Clamp(answer.Page, 0, pages.Count), page);
        }

        RequestPending = false;
        if (answer.Page != Current)
        {
            return false;
        }

        CurrentShown = true;
        return true;
    }

    /// <summary>
    /// <c>gmBookUI::BookAddPageResponseEvent</c> (11.6096 0x004BC4B0): for the open book only. A failure asks for the whole book (BookData); a success for another page makes it current and asks the same; a
    /// success for the current page inserts the player's new page (name <paramref name="playerName"/>, account and text empty, the text held, ignoreAuthor 0: <c>PageData::PageData</c> 11.4186 0x005D2020) and the
    /// request is over. The two re-asks leave the request out until the BookDataResponse reopens the book.
    /// </summary>
    public BookAddResult OnAdd(BookAnswer answer, uint player, string playerName)
    {
        if (Book == 0 || answer.Book != Book || Pages is not { } pages)
        {
            return BookAddResult.Ignored;
        }

        if (!answer.Success)
        {
            Outbox.Add(new BookSend(BookSendKind.ReadBook, 0, null));
            return BookAddResult.ReAsked;
        }

        if (answer.Page != Current)
        {
            Current = answer.Page;
            CurrentShown = false;
            Outbox.Add(new BookSend(BookSendKind.ReadBook, 0, null));
            return BookAddResult.ReAsked;
        }

        pages.Insert(Math.Clamp(answer.Page, 0, pages.Count), new BookModelPage(player, playerName ?? string.Empty, string.Empty, true, false, string.Empty));
        RequestPending = false;
        CurrentShown = true;
        return BookAddResult.Inserted;
    }

    /// <summary>
    /// Lifestone's fix for a page write or delete the server refused (retail drops those answers and keeps the window's copy; <c>--retail-book-unconfirmed</c>): the whole book is asked for again
    /// (BookData), as the add's failure asks it, so the reopen shows the pages the server holds. False, with nothing asked, without a book or while a request is out.
    /// </summary>
    public bool AskBookAgain()
    {
        if (Book == 0 || RequestPending)
        {
            return false;
        }

        Outbox.Add(new BookSend(BookSendKind.ReadBook, 0, null));
        RequestPending = true;
        return true;
    }

    /// <summary>The click of a page text that cannot be written (<c>ListenToElementMessage</c> 11.6096 0x004BC6A0, message 0x19): see <see cref="BookClickResult"/>.</summary>
    public BookClickResult Click()
    {
        if (Pages is null || CurrentPage is not { } page)
        {
            return BookClickResult.None;
        }

        if (page.IgnoreAuthor)
        {
            return BookClickResult.MakeEditable;
        }

        return page.AuthorName.Length > 0 && page.AuthorName != " " ? BookClickResult.OnlyAuthor : BookClickResult.CannotChange;
    }
}

/// <summary>
/// The rules and the sentences of the books page (<c>gmBookUI</c>, class 0x10000019; 11.6096 0x004BB6E0 to 0x004BCB30; docs/retail-ui.md section 23.19). Pure.
/// </summary>
/// <remarks>
/// The sentences are the user's own client's (11.6096 <c>.rdata</c>, wide strings, read in place): "Page %d" 0x007B4450, "(blank)" 0x007B4460, "- %hs" 0x007B4470, "- %hs &lt;%hs&gt;" 0x007B447C,
/// "The %s is already open to a blank page" 0x007B4498, "You cannot change this page" 0x007B44E8, "Only %hs can change this page" 0x007B4520.
/// </remarks>
public static class BookRules
{
    /// <summary>The row of a page that does not exist yet (<c>UpdateMenu</c> 0x004BBC10; .rdata 0x007B4460).</summary>
    public const string BlankRow = "(blank)";

    /// <summary>The refusal's head and tail ("The %s is already open to a blank page", 0x007B4498).</summary>
    private const string AlreadyOpenHead = "The ";

    private const string AlreadyOpenTail = " is already open to a blank page";

    /// <summary>"You cannot change this page" (0x007B44E8).</summary>
    public const string CannotChangeLine = "You cannot change this page";

    private const string OnlyHead = "Only ";

    private const string OnlyTail = " can change this page";

    /// <summary>
    /// Windows-1252 with .NET's default encoder fallback: a best-fit character where the code page has one, else "?", as <c>WideCharToMultiByte</c> does with flags 0 and the default character "?"
    /// that <c>PStringBase&lt;unsigned short&gt;::to_spstring</c> (11.6096 0x00408FD0) passes.
    /// </summary>
    private static readonly Encoding NarrowEncoding = CodePagesEncodingProvider.Instance.GetEncoding(1252)
        ?? throw new InvalidOperationException("the runtime's CodePagesEncodingProvider has no code page 1252");

    /// <summary>The player qualities <c>PlayerDesc::PlayerIsPSR</c> (11.6096 0x00593E30) and <c>PlayerIsPSRLead</c> (0x00593DE0) read: bool 0x61, or 0x2C or 0x2D.</summary>
    public static readonly uint[] PsrBools = [0x61, 0x2C, 0x2D];

    /// <summary><c>gmBookUI::PageTextBlank</c> (11.6096 0x004BBF10): true when every character is a space, a line feed or a NUL (an empty text is blank).</summary>
    public static bool IsBlank(string? text)
    {
        if (text is null)
        {
            return true;
        }

        foreach (var c in text)
        {
            if (c is not (' ' or '\n' or '\0'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The page text as <c>CloseCurPage</c> stores and sends it: <c>to_spstring</c> narrows the wide text to the system's ANSI code page (its argument 0, CP_ACP), so a character the code page lacks
    /// becomes "?". Lifestone narrows to Windows-1252, the wire's code page (docs/protocol.md "Conventions"), which ACE decodes the text with.
    /// </summary>
    public static string Narrow(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        return NarrowEncoding.GetString(NarrowEncoding.GetBytes(text));
    }

    /// <summary><c>DisplayPageData</c> (0x004BBE70): the page may be written when its author is the player or it ignores its author.</summary>
    public static bool IsEditable(BookModelPage page, uint player)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.AuthorId == player || page.IgnoreAuthor;
    }

    /// <summary><c>UpdateMenu</c> (0x004BBC10): a page's row: "" for an empty author name, "- NAME", or "- NAME &lt;ACCOUNT&gt;" for a PSR.</summary>
    public static string MenuText(BookModelPage page, bool psr)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page.AuthorName.Length == 0)
        {
            return string.Empty;
        }

        return psr ? "- " + page.AuthorName + " <" + page.AuthorAccount + ">" : "- " + page.AuthorName;
    }

    /// <summary>The row <c>BookAddPageResponseEvent</c> gives the player's new page: "- NAME" always, a PSR's too.</summary>
    public static string NewPageText(string playerName) => "- " + (playerName ?? string.Empty);

    /// <summary>"Page %d" (0x007B4450) of a 0-based index, in invariant digits (<c>AddPageInfo</c> 0x004BBB20, <c>UpdateMenuSelectionInfo</c> 0x004BBBB0).</summary>
    public static string PageLabel(int index) => "Page " + (index + 1).ToString(CultureInfo.InvariantCulture);

    /// <summary><c>OpenBook</c> step 4: the remembered page clamped to the last existing page; 0 for a book with no page (0 then asks the server to add one).</summary>
    public static int OpenPage(int count, int keep) => count <= 0 ? 0 : Math.Clamp(keep, 0, count - 1);

    /// <summary><c>OpenBook</c> step 5: the title is the inscription when the scribe id is not 0, else the book's own name.</summary>
    public static string TitleOf(BookModel model, string bookName)
    {
        ArgumentNullException.ThrowIfNull(model);
        return model.ScribeId != 0 ? model.Inscription : bookName ?? string.Empty;
    }

    /// <summary>"The %s is already open to a blank page" with the book's name.</summary>
    public static string AlreadyOpenLine(string bookName) => AlreadyOpenHead + bookName + AlreadyOpenTail;

    /// <summary>"Only %hs can change this page" with the author's name.</summary>
    public static string OnlyAuthorLine(string author) => OnlyHead + author + OnlyTail;

    /// <summary>True for a PSR or a PSR lead (<see cref="PsrBools"/>).</summary>
    public static bool IsPsr(PlayerQualities? qualities)
    {
        if (qualities is null)
        {
            return false;
        }

        foreach (var key in PsrBools)
        {
            if (qualities.TryGetBool(key, out var on) && on)
            {
                return true;
            }
        }

        return false;
    }
}
