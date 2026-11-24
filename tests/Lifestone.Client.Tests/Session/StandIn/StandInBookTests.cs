using Lifestone.Client.Session;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// The stand-in's books (retail-gap S12; <c>StandInWorld.Books.cs</c>): each answer is ACE's (Book.cs, Player_Book.cs, cited there), read back through the real Action API, the reducer and
/// <see cref="GameState.Books"/>.
/// </summary>
public sealed class StandInBookTests
{
    private const uint Stranger = 0x50009999;

    private sealed class Rig : IDisposable
    {
        private readonly ManualTimeProvider _time = new();

        public Rig()
        {
            Log = new RecordingLogSink();
            var visit = new StandInVisit
            {
                EnterAfter = 0.2,
                UnhideAfter = 1.0,
                Stats = new StandInPlayerStats { Level = 10 },
                Items = StandInServer.WithBooks(),
            };
            Session = GameSession.Offline(
                h =>
                {
                    StandInSessions.CharacterSelect(h, new StandInCharacter("Stand-in Alpha"));
                    StandInSessions.PlayerVisits(h, visit);
                    StandInSessions.AnswerWorld(h, visit);
                },
                _time,
                Log);
            Server = StandInSessions.Server(Session.Reducer);
            Run(3.0);
        }

        public RecordingLogSink Log { get; }

        public GameSession Session { get; }

        public StandInServer Server { get; }

        public StandInWorld World => Session.Reducer.LocalResponder!.World!;

        public uint Player => Session.State.Self.Guid;

        public void Run(double seconds)
        {
            for (var t = 0.0; t < seconds - 1e-9; t += 0.1)
            {
                _time.Advance(TimeSpan.FromSeconds(0.1));
                Session.Tick(Session.Clock.Now);
            }
        }

        public uint Spawn(uint wcid)
        {
            var spawn = Session.Tools.SpawnItem(wcid, null, ActionSource.Host);
            Run(1.5);
            Assert.True(spawn.IsCompleted, spawn.Summary);
            return spawn.Result!.Guid;
        }

        public ActionOutcome Do(ActionHandle handle, double seconds = 1.0)
        {
            Run(seconds);
            Assert.True(handle.IsCompleted, handle.Summary);
            return handle.Outcome!.Value;
        }

        public void Dispose() => Session.Dispose();
    }

    [Fact]
    public void A_Use_of_a_blank_book_sends_its_data_before_the_UseDone_and_a_book_carries_ACEs_description_bits()
    {
        using var rig = new Rig();
        var book = rig.Spawn(StandInServer.BookWcid);
        Assert.True(rig.Session.State.Objects.TryGet(book, out var obj));
        Assert.Equal(StandInWorld.BookDescriptionFlags, obj.DescriptionFlags & StandInWorld.BookDescriptionFlags);
        Assert.Equal(StandInWorld.BookItemType, obj.Weenie.ItemType); // Writable, as the world database gives weenie 364

        var use = rig.Session.Actions.Use(book, ActionSource.Ui);
        rig.Run(1.0);

        Assert.True(use.IsCompleted, use.Summary);
        var log = rig.World.AnswerLog;
        Assert.True(log.IndexOf("00B4") >= 0 && log.IndexOf("00B4") < log.LastIndexOf("01C7"), string.Join(",", log));
        var data = rig.Session.State.Books.LastData!;
        Assert.Equal(book, data.Book);
        Assert.Equal(50, data.MaxPages);
        Assert.Equal(1000, data.MaxCharsPerPage);
        Assert.Empty(data.Pages);
        Assert.Equal(0u, data.ScribeId);
        Assert.Equal(string.Empty, data.Inscription);
    }

    [Fact]
    public void An_add_appends_the_players_page_and_a_full_book_answers_nothing()
    {
        using var rig = new Rig();
        var parchment = rig.Spawn(StandInServer.ParchmentWcid);

        Assert.Equal(ActionOutcomeKind.Confirmed, rig.Do(rig.Session.Actions.AddBookPage(parchment)).Kind);
        Assert.Equal(new BookAnswer(parchment, 0, true), rig.Session.State.Books.LastAdd);
        var page = Assert.Single(rig.Server.BookPages(parchment));
        Assert.Equal((rig.Player, "Stand-in Alpha", string.Empty), page);

        // Parchment 365 holds one page: ACE's Book.AddPage refuses and HandleActionBookAddPage sends nothing.
        var second = rig.Session.Actions.AddBookPage(parchment);
        Assert.Equal(ActionOutcomeKind.TimedOut, rig.Do(second, 6.0).Kind);
        Assert.Single(rig.Server.BookPages(parchment));
    }

    [Fact]
    public void A_write_is_answered_true_always_and_only_the_author_or_an_ignore_author_page_changes()
    {
        using var rig = new Rig();
        var book = rig.Spawn(StandInServer.BookWcid);
        rig.Do(rig.Session.Actions.AddBookPage(book));

        Assert.Equal(ActionOutcomeKind.Confirmed, rig.Do(rig.Session.Actions.ModifyBookPage(book, 0, "A Lifestone line.")).Kind);
        Assert.Equal("A Lifestone line.", rig.Server.BookPages(book)[0].Text);
        Assert.True(rig.Session.State.Books.LastModify.Success);

        Assert.True(rig.Server.SeedBookPages(book, Stranger, "Stand-in Scribe", false, "Placeholder page by another author."));
        Assert.Equal(ActionOutcomeKind.Confirmed, rig.Do(rig.Session.Actions.ModifyBookPage(book, 0, "Overwritten?")).Kind); // ACE: success true whatever happened
        Assert.Equal("Placeholder page by another author.", rig.Server.BookPages(book)[0].Text);

        Assert.True(rig.Server.SeedBookPages(book, Stranger, "Stand-in Scribe", true, "An open page."));
        rig.Do(rig.Session.Actions.ModifyBookPage(book, 0, "Written by the player."));
        Assert.Equal((rig.Player, "Stand-in Alpha", "Written by the player."), rig.Server.BookPages(book)[0]); // the writer becomes the author
    }

    [Fact]
    public void Two_writes_answered_in_one_tick_are_both_confirmed()
    {
        using var rig = new Rig();
        var book = rig.Spawn(StandInServer.BookWcid);
        Assert.True(rig.Server.SeedBookPages(book, rig.Player, "Stand-in Alpha", false, "Placeholder one.", "Placeholder two."));

        var first = rig.Session.Actions.ModifyBookPage(book, 1, "Second page.");
        var second = rig.Session.Actions.ModifyBookPage(book, 0, "First page.");
        rig.Run(1.0);

        Assert.Equal((ActionOutcomeKind.Confirmed, ActionOutcomeKind.Confirmed), (first.Outcome!.Value.Kind, second.Outcome!.Value.Kind));
        Assert.Equal(new BookAnswer(book, 0, true), rig.Session.State.Books.LastModify); // the last answer is page 0's: page 1's tracker matched it in Recent
        Assert.Contains(rig.Session.State.Books.Recent, m => m.Kind == BookAnswerKind.Modify && m.Answer == new BookAnswer(book, 1, true));
    }

    [Fact]
    public void A_delete_succeeds_for_the_author_only_and_a_page_request_answers_the_page()
    {
        using var rig = new Rig();
        var book = rig.Spawn(StandInServer.BookWcid);
        Assert.True(rig.Server.SeedBookPages(book, Stranger, "Stand-in Scribe", false, "Placeholder one.", "Placeholder two."));

        Assert.Equal(ActionOutcomeKind.ServerError, rig.Do(rig.Session.Actions.DeleteBookPage(book, 1)).Kind);
        Assert.Equal(2, rig.Server.BookPages(book).Count);

        Assert.Equal(ActionOutcomeKind.Confirmed, rig.Do(rig.Session.Actions.ReadBookPage(book, 1)).Kind);
        var page = rig.Session.State.Books.LastPage!;
        Assert.Equal((book, 1, "Placeholder two.", StandInWorld.HiddenAccountInPage), (page.Book, page.Page, page.Data.Text, page.Data.AuthorAccount));

        rig.Do(rig.Session.Actions.AddBookPage(book));
        Assert.Equal(ActionOutcomeKind.Confirmed, rig.Do(rig.Session.Actions.DeleteBookPage(book, 2)).Kind);
        Assert.Equal(2, rig.Server.BookPages(book).Count);
    }

    [Fact]
    public void A_book_not_in_the_pack_gets_no_answer_and_a_ReadBook_resends_the_whole_book()
    {
        using var rig = new Rig();
        Assert.Equal(ActionOutcomeKind.TimedOut, rig.Do(rig.Session.Actions.AddBookPage(0x80001234), 6.0).Kind);
        Assert.Equal(0, rig.Session.State.Books.AddRevision);

        var book = rig.Spawn(StandInServer.BookWcid);
        Assert.True(rig.Server.SeedBookPages(book, Stranger, "Stand-in Scribe", false, "Placeholder one."));
        Assert.Equal(ActionOutcomeKind.Confirmed, rig.Do(rig.Session.Actions.ReadBook(book)).Kind);
        var data = rig.Session.State.Books.LastData!;
        Assert.Equal(StandInWorld.HiddenAccountInData, Assert.Single(data.Pages).AuthorAccount);
        Assert.Equal([(GameActionTypes.BookAddPage, 0x80001234u, 0), (GameActionTypes.BookData, book, 0)], rig.Server.BookSends.ToArray());
    }

    [Fact]
    public void An_inscribed_book_names_its_scribe_the_player()
    {
        using var rig = new Rig();
        var book = rig.Spawn(StandInServer.BookWcid);
        rig.Run(0.5);
        rig.Session.Actions.SetInscription(book, "A Lifestone inscription.", ActionSource.Ui);
        rig.Run(1.0);

        rig.Do(rig.Session.Actions.ReadBook(book));
        var data = rig.Session.State.Books.LastData!;
        Assert.Equal(("A Lifestone inscription.", rig.Player, "Stand-in Alpha"), (data.Inscription, data.ScribeId, data.ScribeName));
    }
}
