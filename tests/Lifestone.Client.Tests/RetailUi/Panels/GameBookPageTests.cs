using System.Numerics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The books page over the real layout (<see cref="GameBookPage"/>; docs/retail-ui.md section 23.19), through the shell the game builds (the seam <c>GamePanels.S12.cs</c>) and the stand-in's
/// books (ACE's rules, <c>StandInWorld.Books.cs</c>). Every page text is Lifestone's own placeholder.
/// </summary>
public sealed class GameBookPageTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint Stranger = 0x50009999;

    private sealed class Rig(LoginRig login, GamePlayScreen screen, IAcSessionSink sink) : IDisposable
    {
        public LoginRig Login { get; } = login;

        public GamePlayScreen Screen { get; } = screen;

        public IAcSessionSink Sink { get; } = sink;

        public StandInServer Server { get; } = StandInSessions.Server(login.Session.Reducer);

        public GameBookPage Books => Assert.Single(Screen.PanelControllers!.ControllersOf(GameBookPage.Page).OfType<GameBookPage>());

        public UiElement PageElement => Screen.PanelHost!.ElementFor(GameBookPage.Page)!;

        public bool Shown => Screen.PanelHost!.CurrentPanel == GameBookPage.Page && PageElement.IsShown;

        public void Dispose() => Login.Dispose();

        public uint Spawn(uint wcid)
        {
            var spawn = Login.Session.Tools.SpawnItem(wcid, null, ActionSource.Host);
            Assert.True(Login.RunUntil(() => spawn.IsCompleted && Login.Session.State.Objects.TryGet(spawn.Result?.Guid ?? 0, out _), 5), "the spawn did not finish: " + spawn.Summary);
            return spawn.Result!.Guid;
        }

        public void Use(uint book)
        {
            var opens = Books.Opens;
            Login.Session.Actions.Use(book, ActionSource.Ui);
            Assert.True(Login.RunUntil(() => Books.Opens > opens && !Books.RequestPending, 5), "the book did not open");
            Login.Frame();
        }

        public void Settle() => Assert.True(Login.RunUntil(() => !Books.RequestPending, 7), "the page still waits");

        public void Click(uint id)
        {
            Assert.True(Login.Click(PageElement.GetChildRecursive(id)!), $"0x{id:X8} took no click");
            Login.Frame();
        }

        public void Feed(BookDataMsg data)
        {
            Sink.OnBookData(new InboundContext(0, MessageQueue.Ui, 0), new GameEventHeader(Login.Session.State.Self.Guid, 0, GameEventTypes.BookDataResponse), data);
            Login.Frame();
        }
    }

    /// <summary>The shell in the world of a stand-in visit (the shell tests' entry), with the stand-in's Book and Parchment known to its item request.</summary>
    private Rig EnterWorld(UiRetailGlitches glitches = UiRetailGlitches.None)
    {
        var visit = new StandInVisit { EnterAfter = 0.2, UnhideAfter = 1.0, Items = StandInServer.WithBooks() };
        IInboundMessageHandler? handler = null;
        var login = new LoginRig(
            fixture,
            h =>
            {
                handler = h;
                StandInSessions.CharacterSelect(h);
                StandInSessions.PlayerVisits(h, visit);
                StandInSessions.AnswerWorld(h, visit, TimeSpan.FromSeconds(0.1));
            },
            startMode: Lifestone.Client.RetailUi.Flow.UiModes.GamePlay,
            liveGame: true,
            glitches: glitches);
        login.Run(3.0);
        var screen = Assert.IsType<GamePlayScreen>(login.Flow.CurrentScreen);
        Assert.True(login.RunUntil(() => screen.PanelControllers?.ControllersOf(GameBookPage.Page).OfType<GameBookPage>().Any() == true, 5), "the books page was not built");
        return new Rig(login, screen, Assert.IsAssignableFrom<IAcSessionSink>(handler));
    }

    [RequiresLocalDatsFact]
    public void The_page_is_built_and_the_layout_is_retails()
    {
        using var rig = EnterWorld();
        Assert.Equal(PanelPageKind.Built, rig.Screen.PanelHost!.KindOf(GameBookPage.Page));
        var page = rig.PageElement;
        Assert.Equal((GameBookPage.PageElementId, GameBookPage.ClassId), (page.ElementId, page.ClassId));
        Assert.Equal(0x10000004u, page.VisibilityToggleAction);
        Assert.True(page.TryGetBoolProperty(0x10000049, out var overlay) && overlay); // an overlay page: the page below comes back
        Assert.IsAssignableFrom<UiTextElement>(page.GetChildRecursive(GameBookPage.TitleId));
        var text = Assert.IsAssignableFrom<UiTextElement>(page.GetChildRecursive(GameBookPage.TextId));
        Assert.True(text.TryGetIntegerProperty(0x1E, out var max) && max == 999);
        Assert.IsAssignableFrom<UiButton>(page.GetChildRecursive(GameBookPage.PrevId));
        Assert.IsAssignableFrom<UiButton>(page.GetChildRecursive(GameBookPage.NextId));
        Assert.IsAssignableFrom<UiMenu>(page.GetChildRecursive(GameBookPage.MenuId));
        Assert.IsAssignableFrom<UiTextElement>(page.GetChildRecursive(GameBookPage.MenuLabelId));
        Assert.NotNull(page.GetChildRecursive(GameBookPage.CloseId));
        Assert.DoesNotContain(rig.Login.Log.Lines, static l => l.Contains("TODO(book-layout)", StringComparison.Ordinal));

        // The never-opened page is read-only with the fix.
        Assert.False(rig.Books.PageEditable);
    }

    [RequiresLocalDatsFact]
    public void The_never_opened_page_keeps_the_layouts_editable_text_with_the_retail_flag()
    {
        using var rig = EnterWorld(UiRetailGlitches.BookStalePage);
        Assert.True(rig.Books.PageEditable);
    }

    [RequiresLocalDatsFact]
    public void A_blank_book_opens_over_the_inventory_adds_the_players_page_and_closing_brings_the_inventory_back()
    {
        using var rig = EnterWorld();
        var book = rig.Spawn(StandInServer.BookWcid);
        Assert.True(rig.Screen.PanelHost!.Toggle(7)); // the inventory page
        rig.Login.Frame();
        Assert.Equal(7u, rig.Screen.PanelHost.CurrentPanel);

        rig.Use(book);

        var books = rig.Books;
        Assert.True(rig.Shown);
        Assert.Equal(("Book", 0, 1, 50), (books.Title, books.CurrentPage, books.PageCount, books.MaxPages));
        Assert.True(books.PageEditable);
        var rows = books.MenuRows();
        Assert.Equal(50, rows.Count);
        Assert.Equal(("- " + rig.Login.Session.State.Self.Name, "Page 1"), rows[0]);
        Assert.All(rows.Skip(1), static r => Assert.Equal(BookRules.BlankRow, r.Text));
        Assert.Equal("Page 50", rows[49].Label);
        Assert.Equal("Page 1", books.MenuLabel);
        Assert.Equal("- " + rig.Login.Session.State.Self.Name, books.MenuFace);
        Assert.True(books.PrevGhosted);
        Assert.False(books.NextGhosted);
        Assert.Single(rig.Server.BookSends, static s => s.Type == GameActionTypes.BookAddPage);

        rig.Click(GameBookPage.CloseId);
        Assert.False(rig.Shown);
        Assert.Equal(7u, rig.Screen.PanelHost.CurrentPanel); // the overlay closed: the inventory is back
        Assert.Equal(0u, books.Book);

        // The blank page the player left is deleted on the close (CloseCurPage), and the fix clears the page.
        Assert.Contains(rig.Server.BookSends, static s => s.Type == GameActionTypes.BookDeletePage);
        Assert.Equal((string.Empty, string.Empty, 0, false), (books.Title, books.PageText, books.MenuRows().Count, books.PageEditable));
        Assert.Equal((string.Empty, string.Empty), (books.MenuFace, books.MenuLabel)); // the menu's face too, not a stale "- NAME"
    }

    [RequiresLocalDatsFact]
    public void A_written_page_is_saved_on_Next_the_label_follows_and_a_blank_new_page_is_deleted_on_Prev()
    {
        using var rig = EnterWorld();
        var book = rig.Spawn(StandInServer.BookWcid);
        rig.Use(book);
        var books = rig.Books;

        books.TextElement!.SetText("A Lifestone placeholder line.");
        rig.Click(GameBookPage.NextId);
        rig.Settle();

        Assert.Equal("A Lifestone placeholder line.", rig.Server.BookPages(book)[0].Text);
        Assert.Equal((1, 2), (books.CurrentPage, books.PageCount));
        Assert.Equal("Page 2", books.MenuLabel); // the re-entrant MenuSelection reached the label
        Assert.Equal("- " + rig.Login.Session.State.Self.Name, books.MenuRows()[1].Text);
        Assert.False(books.PrevGhosted);

        rig.Click(GameBookPage.PrevId);
        Assert.Equal(0, books.CurrentPage);
        Assert.Equal("A Lifestone placeholder line.", books.PageText);
        Assert.Equal("Page 1", books.MenuLabel);
        Assert.True(rig.Login.RunUntil(() => rig.Server.BookPages(book).Count == 1, 3), "the blank page was not deleted");
        Assert.Equal(BookRules.BlankRow, books.MenuRows()[1].Text);
    }

    [RequiresLocalDatsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_blank_row_two_past_the_end_goes_to_the_first_new_page_and_retail_refuses_it(bool retail)
    {
        using var rig = EnterWorld(retail ? UiRetailGlitches.BookBlankJump : UiRetailGlitches.None);
        var book = rig.Spawn(StandInServer.BookWcid);
        rig.Use(book);
        var books = rig.Books;
        books.TextElement!.SetText("A Lifestone placeholder line.");

        books.Menu!.SetSelectedItem(books.Menu.GetItem(3), broadcast: true);
        rig.Login.Frame();
        rig.Settle();

        if (retail)
        {
            Assert.Equal("The Book is already open to a blank page", books.LastSpewLine);
            Assert.Equal(0, books.CurrentPage);
            Assert.Equal("Page 1", books.MenuLabel); // the label keeps the current page's number
        }
        else
        {
            Assert.Null(books.LastSpewLine);
            Assert.Equal((1, "Page 2"), (books.CurrentPage, books.MenuLabel));
            Assert.Equal(2, rig.Server.BookPages(book).Count);
        }
    }

    [RequiresLocalDatsFact]
    public void Another_authors_page_is_read_only_a_click_names_the_author_and_the_close_writes_nothing()
    {
        using var rig = EnterWorld();
        var parchment = rig.Spawn(StandInServer.ParchmentWcid);
        Assert.True(rig.Server.SeedBookPages(parchment, Stranger, "Stand-in Scribe", false, "A placeholder page by another author."));
        rig.Use(parchment);
        var books = rig.Books;

        Assert.Equal(("Parchment", "A placeholder page by another author."), (books.Title, books.PageText));
        Assert.False(books.PageEditable);
        Assert.True(books.NextGhosted); // one page of one
        rig.Click(GameBookPage.TextId);
        Assert.Equal("Only Stand-in Scribe can change this page", books.LastSpewLine);

        var before = rig.Server.BookSends.Count;
        rig.Screen.PanelHost!.SetPanelVisibility(GameBookPage.Page, false);
        rig.Login.Frame();
        Assert.Equal(before, rig.Server.BookSends.Count); // no 0x00AB or 0x00AD for a page that is not the player's
    }

    [RequiresLocalDatsFact]
    public void A_Use_sends_the_books_ignore_author_and_a_page_that_ignores_its_author_is_editable_at_once()
    {
        using var rig = EnterWorld();
        var parchment = rig.Spawn(StandInServer.ParchmentWcid);
        Assert.True(rig.Server.SeedBookPages(parchment, Stranger, "Stand-in Scribe", true, "An open placeholder page."));
        rig.Use(parchment);
        var books = rig.Books;

        // A Use sends the book's IgnoreAuthor on every page (ACE's GameEventBookDataResponse), which is off for the stand-in's book: the page shows read-only.
        Assert.False(books.PageEditable);
        Assert.Equal("Only Stand-in Scribe can change this page", ClickText(rig));

        // A page that ignores its author (as a BookPageData answer carries it) opens on the click.
        rig.Feed(new BookDataMsg(parchment, 1, 1, 1000, [new BookPage(Stranger, "Stand-in Scribe", "beer good", true, true, "An open placeholder page.")], string.Empty, 0, string.Empty));
        Assert.True(books.PageEditable); // DisplayPageData: an ignore-author page is editable at once
    }

    private static string? ClickText(Rig rig)
    {
        rig.Click(GameBookPage.TextId);
        return rig.Books.LastSpewLine;
    }

    [RequiresLocalDatsFact]
    public void An_inscribed_book_takes_its_inscription_as_title()
    {
        using var rig = EnterWorld();
        var book = rig.Spawn(StandInServer.BookWcid);
        rig.Login.Session.Actions.SetInscription(book, "A Lifestone inscription.", ActionSource.Ui);
        rig.Login.Run(1.0);
        rig.Use(book);

        Assert.Equal("A Lifestone inscription.", rig.Books.Title);
        Assert.Equal(rig.Login.Session.State.Self.Name, rig.Books.ScribeName);
    }

    [RequiresLocalDatsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_unanswered_add_is_dropped_after_its_time_and_retail_waits(bool retail)
    {
        using var rig = EnterWorld(retail ? UiRetailGlitches.BookUnansweredWait : UiRetailGlitches.None);
        var book = rig.Spawn(StandInServer.BookWcid);
        Assert.True(rig.Server.SeedBookPages(book, rig.Login.Session.State.Self.Guid, rig.Login.Session.State.Self.Name!, false, "A placeholder page."));
        rig.Use(book);
        Assert.True(rig.Server.MakeBookFull(book)); // ACE then answers an add with nothing
        var books = rig.Books;
        books.TextElement!.SetText("A placeholder page.");

        rig.Click(GameBookPage.NextId);
        Assert.True(books.RequestPending);
        rig.Login.Run(6.5);

        Assert.Equal(retail, books.RequestPending);
        Assert.Equal(!retail, rig.Login.Log.Lines.Any(static l => l.Contains("a book request got no answer, so the page drops it", StringComparison.Ordinal)));
        rig.Click(GameBookPage.PrevId);
        Assert.Equal(retail ? 1 : 0, books.CurrentPage);
    }

    [RequiresLocalDatsFact]
    public void A_dropped_page_request_leaves_its_page_unwritten_when_it_is_left()
    {
        using var rig = EnterWorld();
        const uint Unknown = 0x7A00BEEF; // no object: the stand-in answers nothing for it, and the page has no range check
        var me = rig.Login.Session.State.Self.Guid;
        var name = rig.Login.Session.State.Self.Name!;
        rig.Feed(new BookDataMsg(Unknown, 50, 50, 1000, [new BookPage(me, name, "beer good", true, false, "A placeholder page."), new BookPage(me, name, "beer good", false, false, string.Empty)], string.Empty, 0, string.Empty));
        var books = rig.Books;
        books.RetailUnconfirmed = true; // page 0's write goes unanswered too; this test keeps the window's copy, as retail
        Assert.True(rig.Shown);

        rig.Click(GameBookPage.NextId);
        Assert.True(books.RequestPending); // page 1's text is asked for (0x00AE)
        rig.Login.Run(6.5);
        Assert.False(books.RequestPending); // dropped at its time
        Assert.Equal((1, string.Empty), (books.CurrentPage, books.PageText));

        rig.Click(GameBookPage.NextId);
        Assert.DoesNotContain(rig.Server.BookSends, static s => s.Type == GameActionTypes.BookDeletePage || (s.Type == GameActionTypes.BookModifyPage && s.Page == 1));
        Assert.Contains(rig.Login.Log.Lines, static l => l.Contains("the window keeps its copy (--retail-book-unconfirmed)", StringComparison.Ordinal)); // page 0's write got no answer either
    }

    // Retail drops the answers to its page writes (gmBookUI::CloseCurPage, 11.6096 0x004BBFD0), so a write the server refused still shows as written. The fix asks for the open book again (0x00AA)
    // after the server's own refusal (ACE's HandleActionBookDeletePage answers success false for a page that is not the player's) and the reopen shows the server's pages; --retail-book-unconfirmed
    // keeps the window's copy.
    [RequiresLocalDatsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_refused_page_delete_asks_for_the_book_again_so_the_page_shows_the_servers_pages(bool retail)
    {
        using var rig = EnterWorld();
        var book = rig.Spawn(StandInServer.BookWcid);
        Assert.True(rig.Server.SeedBookPages(book, Stranger, "Stand-in Scribe", false, "A stranger's placeholder page.", "A second stranger's placeholder page."));
        var me = rig.Login.Session.State.Self.Guid;
        var name = rig.Login.Session.State.Self.Name!;
        rig.Feed(new BookDataMsg(book, 50, 50, 1000, [new BookPage(me, name, "beer good", true, false, "A stranger's placeholder page."), new BookPage(me, name, "beer good", true, false, "A second stranger's placeholder page.")], string.Empty, 0, string.Empty)); // the window's copy names the player
        var books = rig.Books;
        books.RetailUnconfirmed = retail;
        Assert.True(books.PageEditable);
        var reads = rig.Server.BookSends.Count(static s => s.Type == GameActionTypes.BookData);
        books.TextElement!.SetText(string.Empty);
        rig.Click(GameBookPage.NextId); // the player's blank page 0 is deleted (0x00AD) from the window's list, and the stand-in refuses it: the page is the stranger's
        Assert.Equal(1, books.PageCount);
        rig.Login.Run(2.0); // the refusal, then (with the fix) the book's answer: the stand-in answers each after 0.6 s
        rig.Settle();

        Assert.Contains(rig.Server.BookSends, static s => s.Type == GameActionTypes.BookDeletePage && s.Page == 0);
        Assert.Equal(retail ? reads : reads + 1, rig.Server.BookSends.Count(static s => s.Type == GameActionTypes.BookData));
        Assert.False(books.RequestPending);
        if (retail)
        {
            Assert.Equal((1, 0, "A second stranger's placeholder page."), (books.PageCount, books.CurrentPage, books.PageText)); // the window's copy, which the server never changed
            return;
        }

        Assert.Equal((2, 0, "A stranger's placeholder page."), (books.PageCount, books.CurrentPage, books.PageText)); // the server's pages, the page kept
        Assert.False(books.PageEditable);
    }

    // A write ACE leaves unanswered is one for a book it cannot find (Player_Book.cs: FindObject(MyInventory | LastUsedHook) returns before any answer), and its ReadBook runs the same search, so the fix
    // does not ask for the book again: the page is not locked by a request that cannot be answered.
    [RequiresLocalDatsFact]
    public void An_unanswered_page_write_does_not_ask_for_the_book_again()
    {
        using var rig = EnterWorld();
        const uint Unknown = 0x7A00BEEF; // no object: the stand-in answers nothing for it, so page 0's write is never confirmed
        var me = rig.Login.Session.State.Self.Guid;
        var name = rig.Login.Session.State.Self.Name!;
        rig.Feed(new BookDataMsg(Unknown, 50, 50, 1000, [new BookPage(me, name, "beer good", true, false, "A placeholder page."), new BookPage(me, name, "beer good", true, false, "A second placeholder page.")], string.Empty, 0, string.Empty));
        var books = rig.Books;
        books.TextElement!.SetText("A placeholder page, rewritten.");
        rig.Click(GameBookPage.NextId); // page 0 is saved (0x00AB) and page 1, held, shows
        var reads = rig.Server.BookSends.Count(static s => s.Type == GameActionTypes.BookData);
        rig.Login.Run(6.5); // the write's action times out

        Assert.Equal(reads, rig.Server.BookSends.Count(static s => s.Type == GameActionTypes.BookData));
        Assert.False(books.RequestPending);
        Assert.Contains(rig.Login.Log.Lines, static l => l.Contains("so the book is not asked for again", StringComparison.Ordinal));
        rig.Click(GameBookPage.PrevId);
        Assert.Equal((0, "A placeholder page, rewritten."), (books.CurrentPage, books.PageText)); // the window's copy: nothing came back to replace it
    }

    // The fix's ask again is Lifestone's own request: when it goes unanswered too (the book left the server's reach after the refusal), it is dropped at its time even under --retail-book-wait, since
    // retail never sends it and never waits on it.
    [RequiresLocalDatsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_unanswered_ask_again_is_dropped_at_its_time_whatever_the_wait_flag_says(bool retailWait)
    {
        using var rig = EnterWorld(retailWait ? UiRetailGlitches.BookUnansweredWait : UiRetailGlitches.None);
        const uint Unknown = 0x7A00BEEF; // no object: the stand-in answers nothing for it, so the BookData the fix sends is never answered
        var me = rig.Login.Session.State.Self.Guid;
        var name = rig.Login.Session.State.Self.Name!;
        rig.Feed(new BookDataMsg(Unknown, 50, 50, 1000, [new BookPage(me, name, "beer good", true, false, "A placeholder page."), new BookPage(me, name, "beer good", true, false, "A second placeholder page.")], string.Empty, 0, string.Empty));
        var books = rig.Books;
        books.TextElement!.SetText(string.Empty);
        rig.Click(GameBookPage.NextId); // the blank page 0 is deleted (0x00AD)
        Assert.Contains(rig.Server.BookSends, static s => s.Type == GameActionTypes.BookDeletePage && s.Page == 0);
        var reads = rig.Server.BookSends.Count(static s => s.Type == GameActionTypes.BookData);
        rig.Sink.OnBookDeletePageResponse(new InboundContext(0, MessageQueue.Ui, 0), new GameEventHeader(me, 0, GameEventTypes.BookDeletePageResponse), new BookPageAnswer(Unknown, 0, false)); // the refusal, by hand
        Assert.True(rig.Login.RunUntil(() => rig.Server.BookSends.Count(static s => s.Type == GameActionTypes.BookData) == reads + 1, 2), "the book was not asked for again");
        Assert.True(books.RequestPending);

        rig.Login.Run(6.5); // the ask again's action times out
        Assert.False(books.RequestPending);
        Assert.Contains(rig.Login.Log.Lines, static l => l.Contains("retail never sends that request, so the page drops it", StringComparison.Ordinal));
        rig.Click(GameBookPage.NextId);
        Assert.Equal(1, books.CurrentPage); // turns work again
    }

    [RequiresLocalDatsFact]
    public void A_book_with_no_object_has_no_range_check_and_no_name()
    {
        using var rig = EnterWorld();
        rig.Feed(new BookDataMsg(0x7A00BEEF, 1, 1, 1000, [new BookPage(Stranger, "Stand-in Scribe", "beer good", true, false, "A placeholder page.")], string.Empty, 0, string.Empty));
        rig.Login.Run(2.5);
        Assert.True(rig.Shown); // OpenBook registers no handler for an object it does not find
        Assert.Equal(string.Empty, rig.Books.Title);
        Assert.Contains(rig.Login.Log.Lines, static l => l.Contains("TODO(book-no-object)", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void A_book_not_owned_closes_beyond_its_reach_or_when_its_object_goes_and_a_pack_book_stays()
    {
        using var rig = EnterWorld();
        const uint Ground = 0x7A001234;
        Assert.NotNull(rig.Server.PlaceChest(Ground, new Vector3(0.5f, 0f, 0f)));
        rig.Login.Run(0.5);
        Assert.True(rig.Login.Session.State.Objects.TryGet(Ground, out var ground));

        rig.Feed(new BookDataMsg(Ground, 1, 1, 1000, [new BookPage(Stranger, "Stand-in Scribe", "beer good", true, false, "A placeholder page.")], string.Empty, 0, string.Empty));
        Assert.True(rig.Shown);
        rig.Login.Run(2.5);
        Assert.True(rig.Shown); // within reach

        var here = rig.Login.Session.State.Self.Position!.Value;
        ground.Position = here with { Frame = new Lifestone.Data.Animation.AcFrame(here.Frame.Origin + new Vector3(10f, 0f, 0f), here.Frame.Orientation) };
        rig.Login.Run(1.5);
        Assert.False(rig.Shown); // OnObjectRangeExit

        rig.Feed(new BookDataMsg(Ground, 1, 1, 1000, [new BookPage(Stranger, "Stand-in Scribe", "beer good", true, false, "A placeholder page.")], string.Empty, 0, string.Empty));
        ground.Position = here;
        Assert.True(rig.Shown);
        rig.Server.Remove(Ground);
        rig.Login.Run(1.5);
        Assert.False(rig.Shown); // ObjectsInRange answers "not in range" for a missing object

        // A book in the pack has no range check: retail keeps it open whatever happens to it.
        var book = rig.Spawn(StandInServer.BookWcid);
        rig.Use(book);
        rig.Login.Run(2.5);
        Assert.True(rig.Shown);
    }

    // ACCWeenieObject::ObjectsInRange (11.6096 0x0058CFD0) measures the book's physics object: a held one moves with its holder (CPhysicsObj::UpdateChild 0x00513850), and one out of the world has
    // cell 0 (CPhysicsObj::leave_world 0x005160A0), which LandDefs::get_block_offset (0x0043E7D0) measures from landblock 0x0000, far from any player.
    [RequiresLocalDatsFact]
    public void A_book_with_no_position_is_measured_at_its_holder_or_at_the_maps_corner()
    {
        using var rig = EnterWorld();
        const uint Ground = 0x7A001235;
        Assert.NotNull(rig.Server.PlaceChest(Ground, new Vector3(0.5f, 0f, 0f)));
        rig.Login.Run(0.5);
        Assert.True(rig.Login.Session.State.Objects.TryGet(Ground, out var ground));
        rig.Feed(new BookDataMsg(Ground, 1, 1, 1000, [new BookPage(Stranger, "Stand-in Scribe", "beer good", true, false, "A placeholder page.")], string.Empty, 0, string.Empty));
        Assert.True(rig.Shown);

        ground.Position = null;
        ground.Parent = new ObjectAttachment(rig.Login.Session.State.Self.Guid, 1, 0);
        rig.Login.Run(2.5);
        Assert.True(rig.Shown); // held: measured at the holder, who stands beside it

        ground.Parent = null;
        rig.Login.Run(1.5);
        Assert.False(rig.Shown); // out of the world: measured at landblock 0x0000
        Assert.DoesNotContain(rig.Login.Log.Lines, static l => l.Contains("TODO(book-range-no-position)", StringComparison.Ordinal));
        Assert.Single(rig.Login.Log.Lines, static l => l.Contains("TODO(book-range-cell0-origin)", StringComparison.Ordinal)); // the corner is a placeholder, said once
    }
}
