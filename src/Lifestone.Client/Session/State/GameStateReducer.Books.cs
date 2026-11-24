using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.State;

/// <summary>
/// The books (docs/retail-ui.md section 23.19): the five answers ACE sends (<c>GameEventBook*Response</c>) stored in
/// <see cref="GameState.Books"/> as the server said them, each published for the books page (retail's four <c>CM_Writing</c> notices, and the
/// modify answer retail drops). The window keeps its own copy of the pages, as retail's <c>gmBookUI</c> does.
/// </summary>
internal sealed partial class GameStateReducer
{
    /// <summary>GE 0x00B4: a book opened by a Use or sent again for a BookData.</summary>
    public void OnBookData(in InboundContext context, in GameEventHeader header, BookDataMsg message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var pages = new BookPageContent[message.Pages.Length];
        for (var i = 0; i < pages.Length; i++)
        {
            pages[i] = Page(message.Pages[i]);
        }

        var data = new BookContents(message.Book, message.MaxPages, message.MaxCharsPerPage, pages, message.Inscription, message.ScribeId, message.ScribeName);
        var books = _state.Books;
        books.LastData = data;
        books.DataRevision++;
        Changed();
        _log.Info(
            SessionLog.Category,
            "a book opened",
            new LogField("book", message.Book),
            new LogField("pages", pages.Length),
            new LogField("max_pages", message.MaxPages),
            new LogField("max_chars", message.MaxCharsPerPage),
            new LogField("scribe", message.ScribeId));
        if (message.ListMaxPages != message.MaxPages)
        {
            _log.Warn(SessionLog.Category, "a book's page list names another maximum than the event (the window uses the event's, as gmBookUI::OpenBook does)", new LogField("book", message.Book), new LogField("event", message.MaxPages), new LogField("list", message.ListMaxPages));
        }

        Publish(new BookDataArrived(data));
    }

    /// <summary>GE 0x00B8: one page's text.</summary>
    public void OnBookPageData(in InboundContext context, in GameEventHeader header, BookPageDataMsg message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var page = new BookPageContents(message.Book, message.Page, Page(message.Data));
        var books = _state.Books;
        books.LastPage = page;
        books.PageRevision++;
        books.Remember(BookAnswerKind.Page, books.PageRevision, new BookAnswer(message.Book, message.Page, true));
        Changed();
        if (_log.IsEnabled(LogSeverity.Debug))
        {
            _log.Debug(SessionLog.Category, "a book page arrived", new LogField("book", message.Book), new LogField("page", message.Page), new LogField("chars", message.Data.Text.Length));
        }

        Publish(new BookPageArrived(page));
    }

    /// <summary>GE 0x00B6: the page a BookAddPage appended (ACE never sends a false one).</summary>
    public void OnBookAddPageResponse(in InboundContext context, in GameEventHeader header, in BookPageAnswer message)
    {
        var answer = new BookAnswer(message.Book, message.Page, message.Success);
        var books = _state.Books;
        books.LastAdd = answer;
        books.AddRevision++;
        Changed();
        LogAnswer("a book page added", answer);
        Publish(new BookPageAdded(answer));
    }

    /// <summary>GE 0x00B7: a page deleted, or refused.</summary>
    public void OnBookDeletePageResponse(in InboundContext context, in GameEventHeader header, in BookPageAnswer message)
    {
        var answer = new BookAnswer(message.Book, message.Page, message.Success);
        var books = _state.Books;
        books.LastDelete = answer;
        books.DeleteRevision++;
        books.Remember(BookAnswerKind.Delete, books.DeleteRevision, answer);
        Changed();
        LogAnswer("a book page deleted", answer);
        Publish(new BookPageDeleted(answer));
    }

    /// <summary>GE 0x00B5: a page write answered (ACE: true always).</summary>
    public void OnBookModifyPageResponse(in InboundContext context, in GameEventHeader header, in BookPageAnswer message)
    {
        var answer = new BookAnswer(message.Book, message.Page, message.Success);
        var books = _state.Books;
        books.LastModify = answer;
        books.ModifyRevision++;
        books.Remember(BookAnswerKind.Modify, books.ModifyRevision, answer);
        Changed();
        if (_log.IsEnabled(LogSeverity.Debug))
        {
            _log.Debug(SessionLog.Category, "a book page write answered", new LogField("book", answer.Book), new LogField("page", answer.Page), new LogField("success", answer.Success));
        }

        Publish(new BookPageModified(answer));
    }

    /// <summary>The world was left: the server's book answers are forgotten.</summary>
    private void DropBooksForLeave() => _state.Books = new BookExchange();

    private static BookPageContent Page(BookPage page) =>
        new(page.AuthorId, page.AuthorName, page.AuthorAccount, page.TextIncluded, page.IgnoreAuthor, page.Text);

    private void LogAnswer(string what, BookAnswer answer)
    {
        if (answer.Success)
        {
            _log.Info(SessionLog.Category, what, new LogField("book", answer.Book), new LogField("page", answer.Page));
        }
        else
        {
            _log.Warn(SessionLog.Category, what + ": the server says it failed", new LogField("book", answer.Book), new LogField("page", answer.Page));
        }
    }
}
