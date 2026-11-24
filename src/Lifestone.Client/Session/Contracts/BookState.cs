namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// One page of a book as the server sent it (retail <c>PageData</c>; docs/retail-ui.md section 23.19), without the
/// net layer's type: what the books page reads.
/// </summary>
/// <param name="AuthorId">The author's guid (the world's pages carry 0xFFFFFFFF).</param>
/// <param name="AuthorName">The author's name ("" for a page with no author).</param>
/// <param name="AuthorAccount">The author's account (ACE sends a filler string to anyone but an admin).</param>
/// <param name="TextIncluded">True when the text came with the page (a page without it is asked for by BookPageData).</param>
/// <param name="IgnoreAuthor">True when anyone may change the page.</param>
/// <param name="Text">The text ("" when not included).</param>
public sealed record BookPageContent(uint AuthorId, string AuthorName, string AuthorAccount, bool TextIncluded, bool IgnoreAuthor, string Text);

/// <summary>A book the server opened (GameEvent 0x00B4 BookDataResponse; retail-gap S12).</summary>
/// <param name="Book">The book's guid.</param>
/// <param name="MaxPages">The window's maxNumPages (the event's own; the page list's copy is the same in ACE).</param>
/// <param name="MaxCharsPerPage">The page list's maxNumCharsPerPage (the window caps the text by its layout, 999).</param>
/// <param name="Pages">The pages, in order.</param>
/// <param name="Inscription">The book's inscription ("" when none).</param>
/// <param name="ScribeId">The inscriber's guid, 0 when none.</param>
/// <param name="ScribeName">The inscriber's name (retail shows it nowhere).</param>
public sealed record BookContents(uint Book, int MaxPages, int MaxCharsPerPage, IReadOnlyList<BookPageContent> Pages, string Inscription, uint ScribeId, string ScribeName);

/// <summary>One page's text (GameEvent 0x00B8 BookPageDataResponse; retail-gap S12).</summary>
/// <param name="Book">The book's guid.</param>
/// <param name="Page">The page (0-based).</param>
/// <param name="Data">The page.</param>
public sealed record BookPageContents(uint Book, int Page, BookPageContent Data);

/// <summary>A page answer (GameEvents 0x00B5 modify, 0x00B6 add, 0x00B7 delete; retail-gap S12).</summary>
/// <param name="Book">The book's guid.</param>
/// <param name="Page">The page (0-based).</param>
/// <param name="Success">The server's success word.</param>
public readonly record struct BookAnswer(uint Book, int Page, bool Success);

/// <summary>
/// The server's last word on books (<see cref="GameState.Books"/>, never null; retail-gap S12): each of the five answers as it last
/// arrived, with a revision that rises on every one. The books page owns its own working copy of the pages (retail's <c>gmBookUI</c> owns
/// its <c>PageDataList</c>); this keeps only what the server said, for the trackers and tests. Forgotten when the world is left.
/// </summary>
public sealed class BookExchange
{
    /// <summary>The last BookDataResponse, or null.</summary>
    public BookContents? LastData { get; internal set; }

    /// <summary>Rises with every BookDataResponse.</summary>
    public long DataRevision { get; internal set; }

    /// <summary>The last BookPageDataResponse, or null.</summary>
    public BookPageContents? LastPage { get; internal set; }

    /// <summary>Rises with every BookPageDataResponse.</summary>
    public long PageRevision { get; internal set; }

    /// <summary>The last BookAddPageResponse.</summary>
    public BookAnswer LastAdd { get; internal set; }

    /// <summary>Rises with every BookAddPageResponse.</summary>
    public long AddRevision { get; internal set; }

    /// <summary>The last BookDeletePageResponse.</summary>
    public BookAnswer LastDelete { get; internal set; }

    /// <summary>Rises with every BookDeletePageResponse.</summary>
    public long DeleteRevision { get; internal set; }

    /// <summary>The last BookModifyPageResponse.</summary>
    public BookAnswer LastModify { get; internal set; }

    /// <summary>Rises with every BookModifyPageResponse.</summary>
    public long ModifyRevision { get; internal set; }

    /// <summary>How many page answers <see cref="Recent"/> keeps (a Lifestone bound: more answers than this in one tick lose the oldest).</summary>
    public const int RecentLimit = 16;

    private readonly List<BookAnswerMark> _recent = new(RecentLimit);

    /// <summary>
    /// The latest page answers (0x00B8, 0x00B5, 0x00B7), oldest first, each with its kind's revision: the trackers match every answer since their send, so two answers of one kind in one tick
    /// confirm both requests.
    /// </summary>
    public IReadOnlyList<BookAnswerMark> Recent => _recent;

    /// <summary>Keeps one page answer in <see cref="Recent"/>, dropping the oldest past <see cref="RecentLimit"/>.</summary>
    internal void Remember(BookAnswerKind kind, long revision, BookAnswer answer)
    {
        if (_recent.Count == RecentLimit)
        {
            _recent.RemoveAt(0);
        }

        _recent.Add(new BookAnswerMark(kind, revision, answer));
    }
}

/// <summary>Which page answer a <see cref="BookAnswerMark"/> is.</summary>
public enum BookAnswerKind
{
    /// <summary>0x00B8 BookPageDataResponse (its success is true).</summary>
    Page,

    /// <summary>0x00B5 BookModifyPageResponse.</summary>
    Modify,

    /// <summary>0x00B7 BookDeletePageResponse.</summary>
    Delete,
}

/// <summary>One page answer of <see cref="BookExchange.Recent"/>.</summary>
/// <param name="Kind">The answer.</param>
/// <param name="Revision">Its kind's revision once it arrived.</param>
/// <param name="Answer">The book, the page and the success word.</param>
public readonly record struct BookAnswerMark(BookAnswerKind Kind, long Revision, BookAnswer Answer);

/// <summary>A book opened (0x00B4; retail-gap S12): retail's <c>CM_Writing::SendNotice_OpenBook</c> (11.6096 0x006AA670).</summary>
/// <param name="Data">The book.</param>
public readonly record struct BookDataArrived(BookContents Data) : IGameEvent;

/// <summary>A page's text arrived (0x00B8; retail-gap S12): <c>SendNotice_BookPageDataResponse</c> (0x006AA610).</summary>
/// <param name="Page">The page.</param>
public readonly record struct BookPageArrived(BookPageContents Page) : IGameEvent;

/// <summary>A page was added (0x00B6; retail-gap S12): <c>SendNotice_BookAddPageResponse</c> (0x006AA550).</summary>
/// <param name="Answer">The answer.</param>
public readonly record struct BookPageAdded(BookAnswer Answer) : IGameEvent;

/// <summary>A page was deleted (0x00B7; retail-gap S12): <c>SendNotice_BookDeletePageResponse</c> (0x006AA5B0), which retail's window ignores.</summary>
/// <param name="Answer">The answer.</param>
public readonly record struct BookPageDeleted(BookAnswer Answer) : IGameEvent;

/// <summary>A page write was answered (0x00B5; retail-gap S12): retail drops it (no case in <c>ProcessNetBlobData</c>).</summary>
/// <param name="Answer">The answer (ACE's success is true whatever happened).</param>
public readonly record struct BookPageModified(BookAnswer Answer) : IGameEvent;

/// <summary>The books page's range check through the contract (the retail UI may not name the net layer or the reducer).</summary>
public static class WorldObjectNames
{
    /// <summary>
    /// The metres the vendor model adds to an object's use radius before it closes a window on it (<c>GameStateReducer.VendorCloseMarginMetres</c>: the two cylinder radii, unread; a named placeholder,
    /// <c>TODO(m4-vendor-close-rule)</c>). The books page's range check uses the same.
    /// </summary>
    public const double CloseMarginMetres = State.GameStateReducer.VendorCloseMarginMetres;

    /// <summary>The use radius <paramref name="obj"/>'s CreateObject sent, else the use radius of an object that sends none (<c>GameStateReducer.VendorDefaultUseRadius</c>, ACE's <c>IsWithinUseRadiusOf</c> default).</summary>
    public static float UseRadiusOf(this WorldObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        return obj.Weenie.UseRadius ?? State.GameStateReducer.VendorDefaultUseRadius;
    }
}
