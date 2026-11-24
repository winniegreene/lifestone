using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The books page's rules (<see cref="BookModel"/>, <see cref="BookRules"/>; docs/retail-ui.md section 23.19): every branch of retail's <c>gmBookUI</c> (SetCurPage, CloseCurPage, the two answers,
/// the click, the menu texts, the title, the open clamp), without the dats. The pages are made-up Lifestone text.
/// </summary>
public sealed class BookRulesTests
{
    private const uint Me = 0x50000001;
    private const uint Other = 0x50000002;
    private const uint BookId = 0x80000A01;

    private static BookPageContent Page(uint author, string text, string name = "Stand-in Alpha", bool included = true, bool ignore = false) => new(author, name, "beer good", included, ignore, text);

    private static BookModel Open(int maxPages, params BookPageContent[] pages)
    {
        var model = new BookModel();
        model.Open(new BookContents(BookId, maxPages, 1000, pages, string.Empty, 0, string.Empty));
        return model;
    }

    [Theory]
    [InlineData("", true)]
    [InlineData(" \n\0 ", true)]
    [InlineData(null, true)]
    [InlineData(" a ", false)]
    [InlineData("\t", false)] // PageTextBlank counts only space, line feed and NUL
    public void A_page_is_blank_when_it_holds_only_spaces_line_feeds_and_nuls(string? text, bool blank) => Assert.Equal(blank, BookRules.IsBlank(text));

    [Fact]
    public void The_menu_texts_and_labels_are_retails()
    {
        Assert.Equal(string.Empty, BookRules.MenuText(BookModelPage.From(Page(Other, "x", name: string.Empty)), psr: false));
        Assert.Equal("- Stand-in Alpha", BookRules.MenuText(BookModelPage.From(Page(Me, "x")), psr: false));
        Assert.Equal("- Stand-in Alpha <beer good>", BookRules.MenuText(BookModelPage.From(Page(Me, "x")), psr: true));
        Assert.Equal("- Stand-in Alpha", BookRules.NewPageText("Stand-in Alpha"));
        Assert.Equal("(blank)", BookRules.BlankRow);
        Assert.Equal("Page 1", BookRules.PageLabel(0));
        Assert.Equal("Page 50", BookRules.PageLabel(49));
        Assert.Equal("The Book is already open to a blank page", BookRules.AlreadyOpenLine("Book"));
        Assert.Equal("Only Stand-in Scribe can change this page", BookRules.OnlyAuthorLine("Stand-in Scribe"));
        Assert.Equal("You cannot change this page", BookRules.CannotChangeLine);
    }

    [Fact]
    public void The_title_is_the_inscription_only_for_a_scribed_book()
    {
        var plain = new BookModel();
        plain.Open(new BookContents(BookId, 50, 1000, [], "An inscription", 0, string.Empty));
        Assert.Equal("Book", BookRules.TitleOf(plain, "Book"));

        var scribed = new BookModel();
        scribed.Open(new BookContents(BookId, 50, 1000, [], "An inscription", Me, "Stand-in Alpha"));
        Assert.Equal("An inscription", BookRules.TitleOf(scribed, "Book"));
        Assert.Equal("Stand-in Alpha", scribed.ScribeName);
    }

    [Theory]
    [InlineData(0, 5, 0)]
    [InlineData(3, 7, 2)]
    [InlineData(3, 1, 1)]
    [InlineData(3, -2, 0)]
    public void The_open_page_is_the_kept_one_clamped_to_the_last_page(int count, int keep, int expected) => Assert.Equal(expected, BookRules.OpenPage(count, keep));

    [Fact]
    public void A_turn_does_nothing_without_a_list_while_waiting_out_of_range_or_to_the_same_page()
    {
        var none = new BookModel();
        Assert.Equal(BookTurnKind.Ignored, none.SetCurPage(0, string.Empty, Me, false).Kind);

        var model = Open(3, Page(Me, "one"));
        Assert.Equal(BookTurnKind.Shown, model.SetCurPage(0, string.Empty, Me, false).Kind);
        Assert.Equal(BookTurnKind.Ignored, model.SetCurPage(0, "one", Me, false).Kind);
        Assert.Equal(BookTurnKind.Ignored, model.SetCurPage(-1, "one", Me, false).Kind);
        Assert.Equal(BookTurnKind.Ignored, model.SetCurPage(3, "one", Me, true).Kind); // n >= maxNumPages
        model.RequestPending = true;
        Assert.Equal(BookTurnKind.Ignored, model.SetCurPage(1, "one", Me, false).Kind);
        Assert.DoesNotContain(model.Outbox, static s => s.Kind != BookSendKind.ModifyPage);
    }

    [Fact]
    public void A_blank_book_asks_for_a_page_and_the_add_answer_inserts_the_players_page()
    {
        var model = Open(50);
        var turn = model.SetCurPage(BookRules.OpenPage(0, 0), string.Empty, Me, false);
        Assert.Equal((BookTurnKind.AskedAdd, BookCloseKind.None, 0), (turn.Kind, turn.Closed, turn.Target));
        Assert.Equal([new BookSend(BookSendKind.AddPage, 0, null)], model.Outbox);
        Assert.True(model.RequestPending);

        Assert.Equal(BookAddResult.Ignored, model.OnAdd(new BookAnswer(0x80000BBB, 0, true), Me, "Stand-in Alpha"));
        Assert.Equal(BookAddResult.Inserted, model.OnAdd(new BookAnswer(BookId, 0, true), Me, "Stand-in Alpha"));
        Assert.False(model.RequestPending);
        var page = Assert.Single(model.Pages!);
        Assert.Equal((Me, "Stand-in Alpha", string.Empty, true, false, string.Empty), (page.AuthorId, page.AuthorName, page.AuthorAccount, page.TextIncluded, page.IgnoreAuthor, page.Text));
    }

    [Fact]
    public void A_failed_add_or_one_for_another_page_asks_for_the_whole_book_and_stays_pending()
    {
        var model = Open(50, Page(Me, "one"));
        model.SetCurPage(0, string.Empty, Me, false);
        model.SetCurPage(1, "one", Me, false);
        model.Outbox.Clear();

        Assert.Equal(BookAddResult.ReAsked, model.OnAdd(new BookAnswer(BookId, 1, false), Me, "Stand-in Alpha"));
        Assert.Equal([new BookSend(BookSendKind.ReadBook, 0, null)], model.Outbox);
        Assert.True(model.RequestPending);
        model.Outbox.Clear();

        Assert.Equal(BookAddResult.ReAsked, model.OnAdd(new BookAnswer(BookId, 4, true), Me, "Stand-in Alpha"));
        Assert.Equal(4, model.Current);
        Assert.Equal([new BookSend(BookSendKind.ReadBook, 0, null)], model.Outbox);
        Assert.True(model.RequestPending);
    }

    [Fact]
    public void Leaving_the_players_page_saves_it_even_unchanged_and_another_authors_page_sends_nothing()
    {
        var model = Open(50, Page(Me, "mine"), Page(Other, "theirs", "Stand-in Scribe"), Page(Me, "also mine"));
        model.SetCurPage(0, string.Empty, Me, false);

        var turn = model.SetCurPage(1, "mine", Me, false);
        Assert.Equal((BookTurnKind.Shown, BookCloseKind.Modified, 1), (turn.Kind, turn.Closed, turn.Target));
        Assert.Equal([new BookSend(BookSendKind.ModifyPage, 0, "mine")], model.Outbox);
        model.Outbox.Clear();

        turn = model.SetCurPage(2, "theirs", Me, false);
        Assert.Equal(BookCloseKind.None, turn.Closed);
        Assert.Empty(model.Outbox);
    }

    [Fact]
    public void An_ignore_author_page_is_saved_but_never_deleted_unless_it_is_the_players()
    {
        var model = Open(50, Page(Other, "open", "Stand-in Scribe", ignore: true), Page(Other, "next", "Stand-in Scribe"));
        model.SetCurPage(0, string.Empty, Me, false);

        Assert.Equal(BookCloseKind.Modified, model.SetCurPage(1, "   ", Me, false).Closed); // blank but not the player's: saved, not deleted
        Assert.Equal([new BookSend(BookSendKind.ModifyPage, 0, "   ")], model.Outbox);
        Assert.Equal(2, model.PageCount);
    }

    [Fact]
    public void The_players_blank_page_is_deleted_on_leaving_and_a_later_target_shifts_down()
    {
        var model = Open(50, Page(Me, "first"), Page(Me, string.Empty), Page(Me, "third"));
        model.SetCurPage(0, string.Empty, Me, false);
        model.SetCurPage(1, "first", Me, false);
        model.Outbox.Clear();

        var turn = model.SetCurPage(2, " \n", Me, false);
        Assert.Equal((BookTurnKind.Shown, BookCloseKind.Deleted, 1), (turn.Kind, turn.Closed, turn.Target)); // page 2 became page 1
        Assert.Equal([new BookSend(BookSendKind.DeletePage, 1, null)], model.Outbox);
        Assert.Equal(["first", "third"], model.Pages!.Select(static p => p.Text));
        Assert.Equal(1, model.Current);

        model.Outbox.Clear();
        turn = model.SetCurPage(0, string.Empty, Me, false); // back from a blank page: deleted, no shift
        Assert.Equal((BookCloseKind.Deleted, 0), (turn.Closed, turn.Target));
        Assert.Equal(["first"], model.Pages!.Select(static p => p.Text));
    }

    [Fact]
    public void Paging_forward_from_the_players_blank_last_page_is_refused()
    {
        var model = Open(50, Page(Me, string.Empty));
        model.SetCurPage(0, string.Empty, Me, false);

        var turn = model.SetCurPage(1, string.Empty, Me, false);
        Assert.Equal(BookTurnKind.Refused, turn.Kind);
        Assert.Equal(0, model.Current);
        Assert.Empty(model.Outbox);
    }

    [Fact]
    public void A_page_without_its_text_is_asked_for_and_its_answer_fills_it()
    {
        var model = Open(50, Page(Other, string.Empty, "Stand-in Scribe", included: false));
        var turn = model.SetCurPage(0, string.Empty, Me, false);
        Assert.Equal(BookTurnKind.AskedPage, turn.Kind);
        Assert.Equal([new BookSend(BookSendKind.ReadPage, 0, null)], model.Outbox);
        Assert.True(model.RequestPending);

        Assert.False(model.OnPage(new BookPageContents(0x80000BBB, 0, Page(Other, "x"))));
        Assert.True(model.RequestPending);
        Assert.True(model.OnPage(new BookPageContents(BookId, 0, Page(Other, "Arrived text.", "Stand-in Scribe"))));
        Assert.False(model.RequestPending);
        Assert.Equal("Arrived text.", model.CurrentPage!.Text);
    }

    [Fact]
    public void A_row_past_the_first_new_page_goes_to_it_with_the_fix_and_is_refused_by_retail()
    {
        var fixedModel = Open(50, Page(Me, "one"));
        fixedModel.SetCurPage(0, string.Empty, Me, false);
        var turn = fixedModel.SetCurPage(4, "one", Me, retailBlankJump: false);
        Assert.Equal((BookTurnKind.AskedAdd, BookCloseKind.Modified, 1), (turn.Kind, turn.Closed, turn.Target));

        var retail = Open(50, Page(Me, "one"));
        retail.SetCurPage(0, string.Empty, Me, false);
        turn = retail.SetCurPage(4, "one", Me, retailBlankJump: true);
        Assert.Equal(BookTurnKind.Refused, turn.Kind);
        Assert.Equal(0, retail.Current);
        Assert.Empty(retail.Outbox);
    }

    [Fact]
    public void After_an_unanswered_add_Next_is_a_no_op_with_the_fix_and_refused_by_retail_and_Prev_still_works()
    {
        foreach (var retail in new[] { false, true })
        {
            var model = Open(50, Page(Me, "one"));
            model.SetCurPage(0, string.Empty, Me, retail);
            model.SetCurPage(1, "one", Me, retail);
            model.RequestPending = false; // the timeout dropped it (G3 fixed)
            model.Outbox.Clear();

            var next = model.SetCurPage(2, string.Empty, Me, retail);
            Assert.Equal(retail ? BookTurnKind.Refused : BookTurnKind.Ignored, next.Kind);

            var prev = model.SetCurPage(0, string.Empty, Me, retail);
            Assert.Equal((BookTurnKind.Shown, BookCloseKind.None), (prev.Kind, prev.Closed)); // no page at cur: CloseCurPage sends nothing
            Assert.Empty(model.Outbox);
        }
    }

    [Fact]
    public void A_click_on_a_read_only_page_names_its_author_opens_an_ignore_author_page_or_refuses()
    {
        Assert.Equal(BookClickResult.None, new BookModel().Click());

        var named = Open(50, Page(Other, "x", "Stand-in Scribe"));
        named.SetCurPage(0, string.Empty, Me, false);
        Assert.Equal(BookClickResult.OnlyAuthor, named.Click());

        var anonymous = Open(50, Page(Other, "x", " "));
        anonymous.SetCurPage(0, string.Empty, Me, false);
        Assert.Equal(BookClickResult.CannotChange, anonymous.Click());

        var open = Open(50, Page(Other, "x", "Stand-in Scribe", ignore: true));
        open.SetCurPage(0, string.Empty, Me, false);
        Assert.Equal(BookClickResult.MakeEditable, open.Click());
    }

    [Fact]
    public void A_saved_page_is_narrowed_to_the_code_page_in_the_copy_and_the_request()
    {
        Assert.Equal(string.Empty, BookRules.Narrow(null));
        Assert.Equal("Café — ok", BookRules.Narrow("Café — ok")); // both are Windows-1252 characters
        Assert.Equal("a ? b", BookRules.Narrow("a 中 b")); // no byte and no best fit: the default character

        var model = Open(50, Page(Me, "one"), Page(Me, "two"));
        model.SetCurPage(0, string.Empty, Me, false);
        Assert.Equal(BookCloseKind.Modified, model.SetCurPage(1, "x 中", Me, false).Closed);
        Assert.Equal([new BookSend(BookSendKind.ModifyPage, 0, "x ?")], model.Outbox);
        Assert.Equal("x ?", model.Pages![0].Text);
    }

    [Fact]
    public void A_page_left_unshown_by_a_dropped_request_is_neither_saved_nor_deleted_with_the_fix_and_retail_deletes_it()
    {
        foreach (var retail in new[] { false, true })
        {
            var model = Open(50, Page(Me, "one"), Page(Me, string.Empty, included: false));
            model.RetailUnshownClose = retail;
            model.SetCurPage(0, string.Empty, Me, false);
            Assert.Equal(BookTurnKind.AskedPage, model.SetCurPage(1, "one", Me, false).Kind);
            Assert.False(model.CurrentShown);
            model.RequestPending = false; // the timeout dropped it (BookUnansweredWait fixed)
            model.Outbox.Clear();

            var prev = model.SetCurPage(0, string.Empty, Me, false); // the cleared element's text
            Assert.Equal(retail ? BookCloseKind.Deleted : BookCloseKind.None, prev.Closed);
            BookSend[] expected = retail ? [new BookSend(BookSendKind.DeletePage, 1, null)] : [];
            Assert.Equal(expected, model.Outbox);
            Assert.Equal(retail ? 1 : 2, model.PageCount);
            Assert.True(model.CurrentShown);
        }
    }

    [Fact]
    public void Closing_forgets_the_book()
    {
        var model = Open(50, Page(Me, "one"));
        model.SetCurPage(0, string.Empty, Me, false);
        Assert.Equal(BookCloseKind.Modified, model.CloseCurPage("one", Me));
        model.Close();
        Assert.Equal((0u, 0, -1, false, 0), (model.Book, model.MaxPages, model.Current, model.RequestPending, model.PageCount));
        Assert.Null(model.Pages);
    }
}
