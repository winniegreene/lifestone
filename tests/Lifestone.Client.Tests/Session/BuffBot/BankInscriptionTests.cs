using Lifestone.Client.Session;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.ServerTools;
using Lifestone.Tests.Shared;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>
/// The inscription she writes before a give to the real bot and his give-back by its words (docs/session.md section 216): the words built from a piece's material, cantrips and name; her write, read back, on the stand-in's
/// inscribable book and its refusal of a pyreal; his give-back by number and by words; his list and his notebook carrying it.
/// </summary>
public sealed class BankInscriptionTests
{
    private const uint Qwinnie = 0x50000001;
    private const uint Winnie = 0x50000002;
    private static readonly DateTime At = new(2026, 11, 24, 12, 0, 0, DateTimeKind.Utc);

    // ------------------------------------------------------------------------------------------------ (a) the words

    [Theory]
    [InlineData("Gold", "Major Focus", "Shirt", "gold major focus shirt")]
    [InlineData("Gold", "Major Focus|Epic Willpower", "Shirt", "gold major focus epic willpower shirt")] // the spell book's order
    [InlineData("Copper", "", "Copper Amuli Coat", "copper amuli coat")] // ACE takes the material out of a name that holds it
    [InlineData("Gromnie Hide", "Major Sprint", "Studded Leather Bracers", "gromnie hide major sprint studded leather bracers")]
    [InlineData(null, "Major Focus", "Shirt", "major focus shirt")] // no material: left out
    [InlineData("Gold", "", "Shirt", "gold shirt")] // no cantrip: left out
    [InlineData(null, "", "  Wand  ", "wand")]
    public void The_words_are_material_cantrips_and_name_in_lower_case(string? material, string cantrips, string name, string expected)
    {
        Assert.Equal(expected, BankInscription.Text(material, cantrips.Split('|', StringSplitOptions.RemoveEmptyEntries), name, out var cut));
        Assert.False(cut);
    }

    [Fact]
    public void Nothing_named_is_no_inscription_and_a_long_one_is_cut_to_the_retail_box()
    {
        Assert.Null(BankInscription.Text(null, [], "  ", out _));
        var text = BankInscription.Text("Gold", Enumerable.Repeat("Legendary Something Long", 20), "Shirt", out var cut);
        Assert.True(cut);
        Assert.True(text!.Length <= BankInscription.MaxLength);
    }

    [Fact]
    public void For_a_piece_reads_its_material_name_and_cantrips_and_names_what_it_leaves_out()
    {
        using var rig = new Rig();
        var book = rig.Spawn(StandInServer.BookWcid);
        var lines = new List<string>();

        // A stand-in book has no material and no appraisal yet: its name alone, and the cantrips left out by name.
        var text = BankInscription.For(rig.Session.State, book, _ => null, _ => null, lines.Add);
        Assert.Equal(rig.Session.State.Objects.TryGet(book, out var o) ? o!.Name.ToLowerInvariant() : null, text);
        Assert.Contains(lines, l => l.Contains("no appraisal", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------------------------------------ (b) her write before the give

    [Fact]
    public void An_inscribable_piece_is_inscribed_then_read_back()
    {
        using var rig = new Rig();
        var book = rig.Spawn(StandInServer.BookWcid);
        var lines = new List<string>();
        var outcome = rig.Write(book, "gold major focus shirt", lines);

        Assert.Equal((BankInscribed.Inscribed, "gold major focus shirt"), (outcome.Kind, outcome.ReadBack));
        Assert.Equal(("gold major focus shirt", "Stand-in Alpha"), rig.World.Inscriptions[book]);
        Assert.Contains(lines, l => l.Contains("read back", StringComparison.Ordinal));

        // Asked again, it reads the same words and writes nothing.
        Assert.Equal(BankInscribed.Already, rig.Write(book, "gold major focus shirt", lines).Kind);
    }

    [Fact]
    public void A_piece_that_is_not_inscribable_is_given_uninscribed_with_its_line()
    {
        using var rig = new Rig();
        var pyreal = rig.Spawn(StandInItemKind.PyrealWcid);
        var lines = new List<string>();
        var outcome = rig.Write(pyreal, "pyreal", lines);

        Assert.Equal(BankInscribed.NotInscribable, outcome.Kind);
        Assert.False(rig.World.Inscriptions.ContainsKey(pyreal));
        Assert.Contains(lines, l => l.Contains("is not inscribable", StringComparison.Ordinal) && l.Contains($"0x{pyreal:X8}", StringComparison.Ordinal));
        Assert.Equal(BankInscribed.NoWords, rig.Write(pyreal, null, lines).Kind);
    }

    [Fact]
    public void A_write_that_did_not_take_is_named_loudly_and_left_to_the_give()
    {
        using var rig = new Rig();
        var book = rig.Spawn(StandInServer.BookWcid);
        var lines = new List<string>();

        // Other words land between her write and her read: the appraisal after does not read what she wrote.
        var outcome = rig.Write(book, "gold shirt", lines, between: () => rig.Session.Actions.SetInscription(book, "something else", ActionSource.Host));

        Assert.Equal((BankInscribed.NotTaken, "something else"), (outcome.Kind, outcome.ReadBack));
        Assert.Contains(lines, l => l.StartsWith("bank-inscription-missed:", StringComparison.Ordinal) && l.Contains("given anyway", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------------------------------------ (c) his give-back

    private static BotBank Bank()
    {
        var bank = new BotBank();
        bank.Deposit(Qwinnie, "Qwinnie", 0x80000010, 2367, "Gold Shirt", At, "gold major focus shirt");
        bank.Deposit(Qwinnie, "Qwinnie", 0x80000011, 2367, "Gold Shirt", At, "gold shirt");
        bank.Deposit(Qwinnie, "Qwinnie", 0x80000012, 2367, "Gold Shirt", At, "gold major sprint shirt");
        bank.Deposit(Qwinnie, "Qwinnie", 0x80000013, 300, "Wand", At); // banked before inscriptions: blank
        bank.Deposit(Winnie, "Winnie", 0x80000020, 300, "Copper Wand", At, "copper major focus wand");
        return bank;
    }

    [Theory]
    [InlineData("giveback 2", 2)]
    [InlineData("giveback #4", 4)]
    [InlineData("GiveBack Gold Major Focus Shirt", 1)] // every word, in order
    [InlineData("giveback focus gold", 1)] // every word asked is one of its words, in any order
    [InlineData("giveback gold shirt", 2)] // an inscription that is exactly the words wins over those that hold them
    [InlineData("giveback sprint", 3)]
    public void A_give_back_by_number_or_by_words_names_one_piece(string text, int number)
    {
        Assert.True(BotTells.TryHook(text, Bank(), Qwinnie, out var hook, out var answer));
        Assert.Null(answer);
        Assert.Equal(new BuffBotBankCommand(BuffBotBankAsk.GiveBack, number), hook.Bank);
    }

    [Theory]
    [InlineData("giveback wand")] // her wand has no inscription, and Winnie's is not hers (D144)
    [InlineData("giveback focus wand")]
    [InlineData("giveback x")]
    public void Words_that_name_none_of_the_tellers_pieces_are_told_so_and_give_nothing(string text)
    {
        Assert.False(BotTells.TryHook(text, Bank(), Qwinnie, out _, out var answer));
        Assert.StartsWith("No piece of yours is inscribed", answer, StringComparison.Ordinal);
    }

    [Fact]
    public void Words_that_name_several_pieces_are_told_with_their_numbers_and_give_nothing()
    {
        Assert.False(BotTells.TryHook("giveback major shirt", Bank(), Qwinnie, out _, out var answer));
        Assert.Equal("2 pieces of yours are inscribed \"major shirt\": #1, #3. Tell me giveback and one number.", answer);
    }

    [Theory]
    [InlineData("held", BuffBotBankAsk.Held)]
    [InlineData("giveback all", BuffBotBankAsk.GiveBackAll)]
    public void The_other_bank_words_are_as_they_were(string text, BuffBotBankAsk ask)
    {
        Assert.True(BotTells.TryHook(text, Bank(), Qwinnie, out var hook, out _));
        Assert.Equal(ask, hook.Bank!.Value.Ask);
        Assert.Contains(BankInscription.Help, BotTells.Help, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------------------------------------ (d) his list and his notebook

    [Fact]
    public void His_held_list_carries_each_inscription_and_her_reader_takes_it_apart()
    {
        var lines = Bank().HeldAnswer(Qwinnie, 90, 102);
        Assert.Equal("Held #1: Gold Shirt (inscribed \"gold major focus shirt\")", lines[0]);
        Assert.Equal("Held #4: Wand", lines[3]);
        var read = lines.Take(4).Select(l => BankInscription.TryReadHeld(l, out var n, out var name, out var words) ? (n, name, words) : default).ToList();
        Assert.Equal([(1, "Gold Shirt", "gold major focus shirt"), (2, "Gold Shirt", "gold shirt"), (3, "Gold Shirt", "gold major sprint shirt"), (4, "Wand", string.Empty)], read);
        Assert.True(BuffBotBankWire.TryReadHeldEnd(lines[4], out var count));
        Assert.Equal(4, count);
    }

    [Fact]
    public void The_notebook_keeps_the_inscription_and_reads_an_older_file_as_uninscribed()
    {
        var bank = Bank();
        var json = bank.ToJson(At);
        var back = BotBank.FromJson(json);
        Assert.Equal(bank.Entries, back.Entries);
        Assert.Equal("gold major focus shirt", back.Find(Qwinnie, 1)!.Inscription);

        var old = BotBank.FromJson("""{"version":1,"last_numbers":[{"giver":"0x50000001","last":1}],"pieces":[{"item":"0x80000010","wcid":1,"name":"a","giver":"0x50000001","giver_name":"Q","number":1,"given_utc":"2026-11-21T20:00:00Z"}]}""");
        Assert.Equal(string.Empty, old.Find(Qwinnie, 1)!.Inscription);
    }

    [Fact]
    public void A_deposit_keeps_the_inscription_his_appraisal_read()
    {
        var bank = new BotBank();
        var acts = BotBankClerk.Deposit(bank, Qwinnie, "Qwinnie", 0x80000010, 2367, "Gold Shirt", false, 102, 102, At, " gold major focus shirt ");
        Assert.Equal("gold major focus shirt", bank.Find(Qwinnie, 1)!.Inscription);
        Assert.Contains(acts, a => a.Kind == BotBankActKind.Log && a.Text!.Contains("inscribed 'gold major focus shirt'", StringComparison.Ordinal));
    }

    private sealed class Rig : IDisposable
    {
        private readonly ManualTimeProvider _time = new();

        public Rig()
        {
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
                new RecordingLogSink());
            Run(3.0);
        }

        public GameSession Session { get; }

        public StandInWorld World => Session.Reducer.LocalResponder!.World!;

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

        /// <summary>Runs <see cref="BankInscription.Write"/> as a station does: each handle it yields is waited for, at most 6 s; <paramref name="between"/> runs once, after the first.</summary>
        public BankInscription.Outcome Write(uint guid, string? text, List<string> lines, Action? between = null)
        {
            var outcome = new BankInscription.Outcome();
            foreach (var handle in BankInscription.Write(Session, guid, text, lines.Add, outcome))
            {
                for (var t = 0.0; handle is not null && !handle.IsCompleted && t < 6.0; t += 0.1)
                {
                    Run(0.1);
                }

                Assert.True(handle?.IsCompleted ?? true, handle?.Summary);
                if (between is not null)
                {
                    between();
                    Run(0.5);
                    between = null;
                }
            }

            return outcome;
        }

        public void Dispose() => Session.Dispose();
    }
}
