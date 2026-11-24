// Re-expresses ACEmulator/ACE@95ef426d Source/ACE.Server/WorldObjects/Book.cs (ActOnUse, AddPage, ModifyPage, DeletePage) and Player_Book.cs (ReadBook, ReadBookPage, HandleActionBookAddPage,
// HandleActionBookModifyPage, HandleActionBookDeletePage) (AGPL-3.0)
// [with changes: the stand-in's books are its own (a pack item of weenie 364 or 365), their pages Lifestone's own placeholder text; the account is a placeholder; no Sentinel or Admin exception].
using System.Collections.Immutable;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;

namespace Lifestone.Client.Session.StandIn;

/// <summary>One page of a stand-in book (ACE's <c>PropertiesBookPageData</c>).</summary>
internal sealed class StandInBookPage(uint authorId, string authorName, string authorAccount, bool ignoreAuthor, string text)
{
    public uint AuthorId { get; set; } = authorId;

    public string AuthorName { get; set; } = authorName;

    public string AuthorAccount { get; set; } = authorAccount;

    public bool IgnoreAuthor { get; set; } = ignoreAuthor;

    public string Text { get; set; } = text;
}

/// <summary>A stand-in book (ACE's <c>Book</c> with its <c>PropertiesBook</c> and page list).</summary>
internal sealed class StandInBook(uint guid, int maxPages, int maxChars)
{
    public uint Guid { get; } = guid;

    public int MaxPages { get; set; } = maxPages;

    public int MaxChars { get; } = maxChars;

    /// <summary>The book-level IgnoreAuthor (PropertyBool 92), which a Use sends on every page.</summary>
    public bool IgnoreAuthor { get; set; }

    public List<StandInBookPage> Pages { get; } = [];
}

// Retail-gap S12 (docs/retail-ui.md section 23.19): the stand-in's books, so the books page works offline. ACE's rules exactly, on the stand-in's own books.
internal sealed partial class StandInWorld
{
    /// <summary>
    /// ACE's "Book" (weenie 364): 50 pages of 1,000 characters (<c>weenie_properties_book</c>, ace_world, read-only SELECT 2026-11-22), ItemType Writable, Inscribable (PropertyBool 22).
    /// </summary>
    internal const uint BookWcid = 364;

    /// <summary>ACE's "Parchment" (weenie 365): 1 page of 1,000 characters (the same SELECT).</summary>
    internal const uint ParchmentWcid = 365;

    /// <summary>ACE's <c>ObjectDescriptionFlag.Book</c> (0x100, set by <c>Book</c>'s constructor) and <c>Inscribable</c> (0x2, from PropertyBool 22): what a stand-in book's CreateObject carries.</summary>
    internal const uint BookDescriptionFlags = 0x100 | 0x2;

    /// <summary>ItemType Writable (8192) of weenies 364 and 365: <c>weenie_properties_int</c> type 1 (ace_world, read-only SELECT 2026-11-22); ACE's <c>ItemType.Writable</c> 0x2000.</summary>
    internal const uint BookItemType = 0x2000;

    /// <summary>The account the stand-in writes on the player's pages (a placeholder: the stand-in has no account name to give).</summary>
    internal const string StandInAccount = "stand-in account (placeholder)";

    /// <summary>What ACE sends anyone but an admin in place of a page's account in a BookDataResponse (<c>GameEventBookDataResponse</c>).</summary>
    internal const string HiddenAccountInData = "beer good";

    /// <summary>What ACE sends anyone but an admin in place of a page's account in a BookPageDataResponse (<c>GameEventBookPageDataResponse</c>).</summary>
    internal const string HiddenAccountInPage = "Password is cheese";

    private readonly Dictionary<uint, StandInBook> _books = [];

    /// <summary>The kinds a visit's <c>Items</c> must hold for the <c>item</c> request to spawn the stand-in's Book and Parchment.</summary>
    internal static ImmutableDictionary<uint, StandInItemKind> WithStandInBooks(IReadOnlyDictionary<uint, StandInItemKind> kinds) =>
        kinds.ToImmutableDictionary()
            .SetItem(BookWcid, new StandInItemKind("Book", null))
            .SetItem(ParchmentWcid, new StandInItemKind("Parchment", null));

    /// <summary>True for the weenies the stand-in serves as books.</summary>
    internal static bool IsBookWcid(uint wcid) => wcid is BookWcid or ParchmentWcid;

    /// <summary>
    /// The stand-in book <paramref name="guid"/> when it is a book in the player's pack: ACE's <c>FindObject(MyInventory | LastUsedHook)</c> (the stand-in has no hooks). A pack item of a book weenie becomes a
    /// blank book on first touch.
    /// </summary>
    internal bool TryBook(uint guid, out StandInBook book)
    {
        if (_books.TryGetValue(guid, out book!) && InPack(guid, out _))
        {
            return true;
        }

        if (!InPack(guid, out var entry) || !IsBookWcid(entry.Wcid))
        {
            book = null!;
            return false;
        }

        Placeholder("s12-standin-books", "the stand-in's books (weenies 364 Book and 365 Parchment) start blank and hold Lifestone's own placeholder pages, not a real book's text");
        book = new StandInBook(guid, entry.Wcid == BookWcid ? 50 : 1, 1000);
        _books[guid] = book;
        return true;
    }

    /// <summary>The stand-in book <paramref name="guid"/> as it is stored (tests and play checks), or null.</summary>
    internal StandInBook? Book(uint guid) => _books.TryGetValue(guid, out var book) ? book : TryBook(guid, out var made) ? made : null;

    /// <summary>A Use of a book (<c>Book.ActOnUse</c>): the BookDataResponse with every page's text, then the UseDone (Player_Use.cs <c>TryUseItem</c>).</summary>
    internal OutboundTicket OpenBook(StandInBook book)
    {
        Later(sink =>
        {
            SendBookData(sink, book);
            UseDone(sink, 0);
        });
        return Ticket();
    }

    /// <summary>0x00AA BookData (<c>Player.ReadBook</c>): the same answer, for a pack book only.</summary>
    internal OutboundTicket ReadBook(uint guid)
    {
        if (TryBook(guid, out var book))
        {
            Later(sink => SendBookData(sink, book));
        }

        return Ticket();
    }

    /// <summary>0x00AE BookPageData (<c>Player.ReadBookPage</c>): the page with its own IgnoreAuthor, or nothing for a page that does not exist.</summary>
    internal OutboundTicket ReadBookPage(uint guid, int page)
    {
        if (TryBook(guid, out var book) && page >= 0 && page < book.Pages.Count)
        {
            var p = book.Pages[page];
            var data = new BookPageDataMsg(guid, page, new BookPage(p.AuthorId, p.AuthorName, HiddenAccountInPage, true, p.IgnoreAuthor, p.Text));
            Later(sink =>
            {
                AnswerLog.Add("00B8");
                sink.OnBookPageData(Context(sink), Header(GameEventTypes.BookPageDataResponse), data);
            });
        }

        return Ticket();
    }

    /// <summary>0x00AC BookAddPage (<c>HandleActionBookAddPage</c>, <c>Book.AddPage</c>): a page by the player with the book's IgnoreAuthor and no text, appended; nothing at all for a full book.</summary>
    internal OutboundTicket AddBookPage(uint guid)
    {
        if (TryBook(guid, out var book) && book.Pages.Count < book.MaxPages)
        {
            var self = _reducer.State.Self;
            book.Pages.Add(new StandInBookPage(self.Guid, self.Name ?? string.Empty, StandInAccount, book.IgnoreAuthor, string.Empty));
            var index = book.Pages.Count - 1;
            Later(sink =>
            {
                AnswerLog.Add("00B6");
                sink.OnBookAddPageResponse(Context(sink), Header(GameEventTypes.BookAddPageResponse), new BookPageAnswer(guid, index, true));
            });
        }

        return Ticket();
    }

    /// <summary>
    /// 0x00AB BookModifyPage (<c>Book.ModifyPage</c>): written when the page ignores its author or the player is its author (guid, name and account), and the writer becomes the author; no change for a missing page or the
    /// same text; the answer is success true always.
    /// </summary>
    internal OutboundTicket ModifyBookPage(uint guid, int page, string text)
    {
        if (TryBook(guid, out var book))
        {
            var self = _reducer.State.Self;
            var name = self.Name ?? string.Empty;
            if (page >= 0 && page < book.Pages.Count && book.Pages[page] is { } p && !string.Equals(p.Text, text, StringComparison.Ordinal)
                && (p.IgnoreAuthor || (p.AuthorId == self.Guid && p.AuthorName == name && p.AuthorAccount == StandInAccount)))
            {
                p.AuthorId = self.Guid;
                p.AuthorName = name;
                p.AuthorAccount = StandInAccount;
                p.Text = text;
            }

            Later(sink =>
            {
                AnswerLog.Add("00B5");
                sink.OnBookModifyPageResponse(Context(sink), Header(GameEventTypes.BookModifyPageResponse), new BookPageAnswer(guid, page, true));
            });
        }

        return Ticket();
    }

    /// <summary>0x00AD BookDeletePage (<c>Book.DeletePage</c>): removed when the page ignores its author or the player is its author (guid); the answer carries the success.</summary>
    internal OutboundTicket DeleteBookPage(uint guid, int page)
    {
        if (TryBook(guid, out var book))
        {
            var self = _reducer.State.Self;
            var success = page >= 0 && page < book.Pages.Count && (book.Pages[page].IgnoreAuthor || book.Pages[page].AuthorId == self.Guid);
            if (success)
            {
                book.Pages.RemoveAt(page);
            }

            Later(sink =>
            {
                AnswerLog.Add("00B7");
                sink.OnBookDeletePageResponse(Context(sink), Header(GameEventTypes.BookDeletePageResponse), new BookPageAnswer(guid, page, success));
            });
        }

        return Ticket();
    }

    /// <summary>Test lever: replaces the pages of the pack book <paramref name="guid"/> (Lifestone's own text only); false when it is not one.</summary>
    internal bool SeedBookPages(uint guid, IEnumerable<StandInBookPage> pages)
    {
        if (!TryBook(guid, out var book))
        {
            return false;
        }

        book.Pages.Clear();
        book.Pages.AddRange(pages);
        return true;
    }

    /// <summary>Test lever: the pack book <paramref name="guid"/> holds no more pages than it has now (ACE then answers an add with nothing).</summary>
    internal bool MakeBookFull(uint guid)
    {
        if (!TryBook(guid, out var book))
        {
            return false;
        }

        book.MaxPages = book.Pages.Count;
        return true;
    }

    /// <summary>
    /// <c>GameEventBookDataResponse</c> as <c>Book.ActOnUse</c> fills it: every page with its text, the book's IgnoreAuthor on every page, the account hidden, the inscription and scribe from the stand-in's inscription store
    /// (ACE <c>HandleActionSetInscription</c> makes the inscriber the scribe: the player's guid and name), else "", 0 and "".
    /// </summary>
    private void SendBookData(IAcSessionSink sink, StandInBook book)
    {
        var pages = ImmutableArray.CreateBuilder<BookPage>(book.Pages.Count);
        foreach (var p in book.Pages)
        {
            pages.Add(new BookPage(p.AuthorId, p.AuthorName, HiddenAccountInData, true, book.IgnoreAuthor, p.Text));
        }

        var self = _reducer.State.Self;
        var inscribed = _inscriptions.TryGetValue(book.Guid, out var inscription);
        var data = new BookDataMsg(
            book.Guid,
            book.MaxPages,
            book.MaxPages,
            book.MaxChars,
            pages.MoveToImmutable(),
            inscribed ? inscription.Text : string.Empty,
            inscribed ? self.Guid : 0,
            inscribed ? inscription.Scribe : string.Empty);
        AnswerLog.Add("00B4");
        sink.OnBookData(Context(sink), Header(GameEventTypes.BookDataResponse), data);
    }
}
