using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Session;

namespace Lifestone.Client.Session.Actions.Trackers;

/// <summary>Which book request a <see cref="BookTracker"/> carries (retail-gap S12).</summary>
internal enum BookRequest : byte
{
    /// <summary>0x00AA BookData: answered by a BookDataResponse.</summary>
    Data,

    /// <summary>0x00AE BookPageData: answered by a BookPageDataResponse for the page.</summary>
    PageData,

    /// <summary>0x00AC BookAddPage: answered by a BookAddPageResponse.</summary>
    AddPage,

    /// <summary>0x00AB BookModifyPage: answered by a BookModifyPageResponse for the page.</summary>
    ModifyPage,

    /// <summary>0x00AD BookDeletePage: answered by a BookDeletePageResponse for the page.</summary>
    DeletePage,
}

/// <summary>
/// The five book requests (docs/retail-ui.md section 23.19): <see cref="IActionApi.ReadBook"/>, <see cref="IActionApi.ReadBookPage"/>,
/// <see cref="IActionApi.AddBookPage"/>, <see cref="IActionApi.ModifyBookPage"/> and <see cref="IActionApi.DeleteBookPage"/>, as retail's <c>CM_Writing</c> sends them
/// (<c>Event_BookData</c> 11.6096 0x006AA260, <c>Event_BookPageData</c> 0x006AA440, <c>Event_BookAddPage</c> 0x006AA190, <c>Event_BookModifyPage</c> 0x006AA6E0,
/// <c>Event_BookDeletePage</c> 0x006AA330).
/// </summary>
/// <remarks>
/// <para>Lane Immediate: retail sends at once (the books page keeps one request out at a time with its own pending flag), with a finite time,
/// <see cref="ActionPolicyBook.AnswerSeconds"/> (a Lifestone policy, not a game number). <see cref="Poll"/> confirms when the matching answer's revision rises
/// with the matching book (and page), never on any other answer: a page turn sends a modify and then an add or a page request in one call. A page answer is matched against every
/// answer of its kind since the send (<see cref="BookExchange.Recent"/>), so two answers in one tick confirm both requests.</para>
/// <para>ACE's silences (Player_Book.cs, Book.cs): nothing at all for a book that is neither in the pack nor the last-used hook, nothing for an add to a full
/// book (count at MaxNumPages), nothing for a page request of a page that does not exist. Those end as <see cref="ActionOutcomeKind.TimedOut"/>, whose detail names them.</para>
/// </remarks>
internal sealed class BookTracker(ActionHandle handle, BookRequest request, uint book, int page, string? text)
    : ActionTracker(handle, ActionLane.Immediate, ActionPolicyBook.AnswerSeconds)
{
    private long _revisionAtSend = -1;

    /// <summary>The request.</summary>
    internal BookRequest Request => request;

    /// <inheritdoc/>
    internal override string WouldSend => request switch
    {
        BookRequest.Data => "GameAction 0x00AA BookData book=" + ActionText.Hex(book),
        BookRequest.PageData => "GameAction 0x00AE BookPageData book=" + ActionText.Hex(book) + " page=" + page,
        BookRequest.AddPage => "GameAction 0x00AC BookAddPage book=" + ActionText.Hex(book),
        BookRequest.ModifyPage => "GameAction 0x00AB BookModifyPage book=" + ActionText.Hex(book) + " page=" + page + " (" + ActionText.Count(text?.Length ?? 0) + " characters)",
        _ => "GameAction 0x00AD BookDeletePage book=" + ActionText.Hex(book) + " page=" + page,
    };

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api) => WorldTrackers.NotInWorld(api);

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        _revisionAtSend = Revision(api.State.Books);
        switch (request)
        {
            case BookRequest.Data:
                session!.SendBookData(book);
                break;
            case BookRequest.PageData:
                session!.SendBookPageData(book, page);
                break;
            case BookRequest.AddPage:
                session!.SendBookAddPage(book);
                break;
            case BookRequest.ModifyPage:
                session!.SendBookModifyPage(book, page, text);
                break;
            default:
                session!.SendBookDeletePage(book, page);
                break;
        }

        return null;
    }

    /// <inheritdoc/>
    internal override void Poll(ActionApi api)
    {
        if (_revisionAtSend < 0 || Resolution is not null)
        {
            return;
        }

        var books = api.State.Books;
        if (Revision(books) <= _revisionAtSend)
        {
            return;
        }

        switch (request)
        {
            case BookRequest.Data when books.LastData is { } data && data.Book == book:
                Resolve(new ActionOutcome(ActionOutcomeKind.Confirmed, 0, "the book arrived: " + data.Pages.Count + " of " + data.MaxPages + " pages"));
                break;
            case BookRequest.PageData when Answered(books, BookAnswerKind.Page) is not null:
                Resolve(new ActionOutcome(ActionOutcomeKind.Confirmed, 0, "page " + page + " arrived"));
                break;
            case BookRequest.AddPage when books.LastAdd.Book == book:
                Resolve(books.LastAdd.Success
                    ? new ActionOutcome(ActionOutcomeKind.Confirmed, 0, "page " + books.LastAdd.Page + " added")
                    : new ActionOutcome(ActionOutcomeKind.ServerError, 0, "the server refused the new page"));
                break;
            case BookRequest.ModifyPage when Answered(books, BookAnswerKind.Modify) is not null:
                Resolve(new ActionOutcome(ActionOutcomeKind.Confirmed, 0, "page " + page + " written (ACE answers true whether or not it changed)"));
                break;
            case BookRequest.DeletePage when Answered(books, BookAnswerKind.Delete) is { } deleted:
                Resolve(deleted.Success
                    ? new ActionOutcome(ActionOutcomeKind.Confirmed, 0, "page " + page + " deleted")
                    : new ActionOutcome(ActionOutcomeKind.ServerError, 0, "the server refused to delete page " + page + " (not the player's page)"));
                break;
            default:
                // Another book's answer, or another page's: keep waiting from here.
                _revisionAtSend = Revision(books);
                break;
        }
    }

    /// <inheritdoc/>
    internal override void OnTimedOut(ActionApi api) =>
        api.Log.Warn(SessionLog.Category, "a book request got " + SilenceDetail, new LogField("action", WouldSend));

    /// <summary>The detail of a timeout: ACE's silent cases for this request.</summary>
    internal string SilenceDetail => request switch
    {
        BookRequest.AddPage => "no answer: ACE sends nothing for a full book or a book outside the pack and the last-used hook",
        BookRequest.PageData => "no answer: ACE sends nothing for a page that does not exist or a book outside the pack and the last-used hook",
        _ => "no answer: ACE sends nothing for a book outside the pack and the last-used hook",
    };

    /// <summary>The first answer of <paramref name="kind"/> for this book and page since the send, or null (<see cref="BookExchange.Recent"/>).</summary>
    private BookAnswer? Answered(BookExchange books, BookAnswerKind kind)
    {
        foreach (var mark in books.Recent)
        {
            if (mark.Kind == kind && mark.Revision > _revisionAtSend && mark.Answer.Book == book && mark.Answer.Page == page)
            {
                return mark.Answer;
            }
        }

        return null;
    }

    private long Revision(BookExchange books) => request switch
    {
        BookRequest.Data => books.DataRevision,
        BookRequest.PageData => books.PageRevision,
        BookRequest.AddPage => books.AddRevision,
        BookRequest.ModifyPage => books.ModifyRevision,
        _ => books.DeleteRevision,
    };
}

/// <summary>The book requests' time limit (retail-gap S12).</summary>
internal static class ActionPolicyBook
{
    /// <summary>One answer back (a Lifestone policy, the house query's; not a game number).</summary>
    internal const double AnswerSeconds = 5;
}
