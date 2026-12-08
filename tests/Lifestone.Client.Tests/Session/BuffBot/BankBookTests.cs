using System.Collections.Immutable;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Fighter;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>
/// M6 item 17 R5: her side of the real bot. Her stop finds the real Koji first, a player of the bot's name on its landblock, and the stand-in only when he is not there (<see cref="BuffBotRule.FindBot"/>); her book follows the
/// bot's <c>held</c> list (<see cref="BankBook.Sync"/>); a banked great piece keeps the appraisal she read and comes back once ACE would light it, a banked caster when she holds fewer than her floor wants
/// (<see cref="BankBook.AskBacks"/>), empty or not (a stone fills it); and the bank takes a great piece whose activation she does not meet, never one that lights or one short only of item mana (<see cref="BankBook.Deposits"/>).
/// </summary>
public sealed class BankBookTests
{
    private const uint MajorFocus = 2574; // ACE's id (the cantrip extract's row): an attribute, useful to every mage
    private const uint Holtburg = 0xA9B40019;
    private const uint Real = 0x5000010C;

    private static void Place(WorldActionRig r, uint guid, string name, uint cell, uint flags)
    {
        var h = r.H.R;
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), ReducerHarness.Position(cell, 77, 6), name: name);
        h.Reducer.OnCreateObject(h.Context, basis with { Weenie = basis.Weenie with { ObjectDescriptionFlags = flags } }, isUpdate: false);
    }

    private static BankedPiece Piece(int number, BankedKind kind, int lore, int mana = 100) =>
        new(number, "Piece " + number, 9200, kind, 0x2, 0x200, 0x400, 100, ImmutableDictionary<uint, int>.Empty.Add(AppraisalIds.ArcaneLore, lore).Add(AppraisalIds.ManaCurrent, mana), ImmutableDictionary<uint, uint>.Empty, [MajorFocus]);

    [Fact]
    public void The_stop_finds_the_real_bot_first_and_the_stand_in_only_without_him()
    {
        var r = new WorldActionRig();
        Assert.False(BuffBotRule.FindBot(r.H.State, out _, out _));

        Place(r, BuffBotWire.Guid, BuffBotWire.Name, Holtburg, 0);
        Assert.True(BuffBotRule.FindBot(r.H.State, out var guid, out var real));
        Assert.Equal((BuffBotWire.Guid, false), (guid, real));

        Place(r, 0x5000099A, BuffBotWire.Name, 0x8602019A, WorldObjectTable.PlayerFlag); // a player of the name on another landblock: not the bot
        Place(r, 0x80001111, BuffBotWire.Name, Holtburg, 0); // a thing of the name that is not a player: not the real bot
        Assert.True(BuffBotRule.FindBot(r.H.State, out guid, out real));
        Assert.Equal((BuffBotWire.Guid, false), (guid, real));

        Place(r, Real, BuffBotWire.Name, Holtburg, WorldObjectTable.PlayerFlag);
        Assert.True(BuffBotRule.FindBot(r.H.State, out guid, out real));
        Assert.Equal((Real, true), (guid, real));
    }

    [Fact]
    public void Her_book_follows_the_bots_held_list()
    {
        var book = new BankBook();
        book.Add(Piece(1, BankedKind.Great, 400));
        book.Add(Piece(2, BankedKind.Caster, 0));
        var lines = new List<string>();
        var unknown = book.Sync([(2, "Piece 2"), (3, "Gold Necklace")], lines.Add);
        Assert.Equal([3], unknown); // held by the bot, unknown to her: asked back, to be judged anew
        Assert.Equal([2], book.Pieces.Select(p => p.Number)); // #1 is not held: dropped
        Assert.Equal(2, lines.Count);
        Assert.Null(book.Find(1));
    }

    [Fact]
    public void A_banked_piece_keeps_the_appraisal_she_read_and_counts_for_her_lore()
    {
        var piece = Piece(7, BankedKind.Great, 400);
        var a = piece.Appraisal();
        Assert.Equal(400, a.Int(AppraisalIds.ArcaneLore));
        Assert.Equal(100, a.ItemMana);
        Assert.Equal(new[] { MajorFocus }, a.Spells.ToArray());
        Assert.Equal(BankBook.GuidBase | 7u, piece.Guid);
        Assert.True(piece.Guid is < 0x50000000); // outside the ids the server gives

        var book = new BankBook();
        book.Add(piece);
        book.Add(Piece(8, BankedKind.Caster, 0));
        Assert.Equal([piece.Guid], book.Candidates().Select(c => c.Guid)); // the great piece only
    }

    [Fact]
    public void A_great_piece_comes_back_once_ACE_would_light_it_and_a_caster_when_she_holds_too_few()
    {
        var r = new WorldActionRig();
        r.H.Describe(new PlayerDescriptionMsg());
        var book = new BankBook();
        book.Add(Piece(1, BankedKind.Great, 400)); // her Arcane Lore reads 0: it waits
        book.Add(Piece(2, BankedKind.Great, 0)); // no Lore asked: it lights
        book.Add(Piece(3, BankedKind.Caster, 0)); // she holds no caster: under her floor's two
        book.Add(Piece(4, BankedKind.Great, 0, mana: 0)); // its activation is met and it is empty: it comes back all the same, for a stone
        book.Add(Piece(5, BankedKind.Spare, 0)); // a spare: only on a word
        var back = book.AskBacks(r.H.State);
        Assert.Equal([2, 4, 3], back.Select(b => b.Piece.Number));
        Assert.Contains("ACE would light", back[0].Why, StringComparison.Ordinal);
        Assert.Contains("no item mana", back[1].Why, StringComparison.Ordinal);
        Assert.Contains("caster", back[2].Why, StringComparison.Ordinal);
    }

    [Fact]
    public void The_bank_takes_every_great_piece_she_does_not_wear_the_heaviest_first_and_marks_what_waits_on_her_growth()
    {
        const uint Waits = 0x8C0E0001, Lights = 0x8C0E0002, EmptyWaits = 0x8C0E0003, EmptyOnly = 0x8C0E0004;
        var r = new WorldActionRig();
        var items = new (uint Guid, string Name, int Lore, int Mana, ushort Burden)[] { (Waits, "Kote", 400, 100, 100), (Lights, "Doublet", 0, 100, 400), (EmptyWaits, "Girth", 400, 0, 150), (EmptyOnly, "Sleeves", 0, 0, 50) };
        foreach (var i in items)
        {
            var o = LootRulesTests.Item(0x2, 1500, i.Burden, i.Guid, i.Name, 9200);
            r.H.R.Reducer.OnCreateObject(r.H.R.Context, o.Created with { Weenie = o.Created.Weenie with { Header = o.Created.Weenie.Header | WeenieHeaderFlags.Container, ContainerId = WorldActionRig.Player } }, isUpdate: false);
        }

        r.H.Describe(new PlayerDescriptionMsg { Inventory = [.. items.Select(i => new ContentDesc(i.Guid, 0))] });
        foreach (var i in items)
        {
            var answer = KeepAsideRuleTests.Answer(i.Guid, null, MajorFocus);
            r.H.State.Appraisals.Add(answer with { IntProperties = answer.IntProperties.Add(AppraisalIds.ArcaneLore, i.Lore).Add(AppraisalIds.ManaCurrent, i.Mana) }, 0);
        }

        Lifestone.Client.Session.Mage.PackMemory.Shared.Rotation.Add(Lights); // live, 2026-11-22: a piece her wear pick took off is banked too (it is the plainest spare)
        List<BankDeposit> deposits;
        try
        {
            deposits = BankBook.Deposits(r.H.State, id => id == MajorFocus ? "Major Focus" : null);
        }
        finally
        {
            Lifestone.Client.Session.Mage.PackMemory.Shared.Rotation.Remove(Lights);
        }

        // The owner (2026-11-22): she hands off the great pieces she is not using, the heaviest first. The two short of Arcane Lore wait on her growth (asked back when it is met); the two she could wear are spares (asked back on a word).
        Assert.Equal([(Lights, BankedKind.Spare), (EmptyWaits, BankedKind.Great), (Waits, BankedKind.Great), (EmptyOnly, BankedKind.Spare)], deposits.Select(d => (d.Guid, d.Kind)));
        Assert.All(deposits.Where(d => d.Kind == BankedKind.Great), d => Assert.Contains("Arcane Lore", d.Why, StringComparison.Ordinal));
        Assert.Contains("burden 400", deposits[0].Why, StringComparison.Ordinal);

        var record = BankBook.Record(r.H.State, Waits, 5, BankedKind.Great);
        Assert.NotNull(record);
        Assert.Equal((5, "Kote", 400), (record!.Number, record.Name, record.Appraisal().Int(AppraisalIds.ArcaneLore) ?? 0));
    }

    [Fact]
    public void The_bank_takes_a_keeper_that_can_never_light_for_her_never_one_that_needs_a_defence_skill_and_never_asks_a_keeper_back()
    {
        // A keeper (the owner, 2026-11-18): its magic asks a skill her plan never trains (ACE's 44, Heavy Weapons). Live, 2026-11-22 (sprint 15): 23 great pieces whose magic asked a defence rode in her review pack,
        // 12,427 burden (a read-only SELECT); by the owner's ruling of that day such a piece is never picked up, so it is no keeper and not banked: the sale takes it.
        const uint Never = 0x8C0E0011, Lights = 0x8C0E0012, Defence = 0x8C0E0013;
        var r = new WorldActionRig();
        var items = new (uint Guid, string Name, int UseSkill, ushort Burden)[] { (Never, "Kite Shield", 44, 1380), (Lights, "Doublet", 0, 400), (Defence, "Tenassa Leggings", 6, 1726) }; // ACE's skill 6: Melee Defense
        foreach (var i in items)
        {
            var o = LootRulesTests.Item(0x2, 1500, i.Burden, i.Guid, i.Name, 9200);
            r.H.R.Reducer.OnCreateObject(r.H.R.Context, o.Created with { Weenie = o.Created.Weenie with { Header = o.Created.Weenie.Header | WeenieHeaderFlags.Container, ContainerId = WorldActionRig.Player } }, isUpdate: false);
        }

        r.H.Describe(new PlayerDescriptionMsg { Inventory = [.. items.Select(i => new ContentDesc(i.Guid, 0))] });
        foreach (var i in items)
        {
            var answer = KeepAsideRuleTests.Answer(i.Guid, null, MajorFocus);
            var ints = answer.IntProperties.Add(AppraisalIds.ArcaneLore, 0).Add(AppraisalIds.ManaCurrent, 100);
            r.H.State.Appraisals.Add(answer with { IntProperties = i.UseSkill > 0 ? ints.Add(Lifestone.Client.Session.Mage.SelfEquipJudge.UseRequiresSkillInt, i.UseSkill) : ints }, 0);
        }

        var deposits = BankBook.Deposits(r.H.State, id => id == MajorFocus ? "Major Focus" : null);
        Assert.Equal([(Never, BankedKind.Keeper), (Lights, BankedKind.Spare)], deposits.Select(d => (d.Guid, d.Kind)));
        Assert.Contains("can never light", deposits[0].Why, StringComparison.Ordinal);
        Assert.False(Lifestone.Client.Session.Mage.CantripRoom.IsUsefulGreatPiece(r.H.State, Defence, id => id == MajorFocus ? "Major Focus" : null)); // no keeper: the sale's
        Assert.Equal("Melee Defense trained (its magic)", Lifestone.Client.Session.Mage.KeepAsideRule.DefenceSkillNeeded(r.H.State.Appraisals.TryGet(Defence, out var d) ? d : null));

        var book = new BankBook();
        book.Add(BankBook.Record(r.H.State, Never, 9, BankedKind.Keeper)!);
        Assert.Empty(book.AskBacks(r.H.State)); // back only on a word
        Assert.Empty(book.Candidates()); // it never counts for her Arcane Lore: it can never light
    }

    [Fact]
    public void The_bank_takes_no_pinned_piece_and_no_weenie_a_keep_names()
    {
        // docs/instructions.md section 4, "Pins and keeps": a pin and a keep hold a piece from the bank as from the sale. Three spares she could wear (the Doublet of the keeper test); the guids and weenies are test arguments.
        const uint Pinned = 0x8C0E0021, Kept = 0x8C0E0022, Plain = 0x8C0E0023;
        var r = new WorldActionRig();
        var items = new (uint Guid, string Name, uint Wcid)[] { (Pinned, "Doublet", 9221), (Kept, "Doublet", 9222), (Plain, "Doublet", 9223) };
        foreach (var i in items)
        {
            var o = LootRulesTests.Item(0x2, 1500, 400, i.Guid, i.Name, i.Wcid);
            r.H.R.Reducer.OnCreateObject(r.H.R.Context, o.Created with { Weenie = o.Created.Weenie with { Header = o.Created.Weenie.Header | WeenieHeaderFlags.Container, ContainerId = WorldActionRig.Player } }, isUpdate: false);
        }

        r.H.Describe(new PlayerDescriptionMsg { Inventory = [.. items.Select(i => new ContentDesc(i.Guid, 0))] });
        foreach (var i in items)
        {
            var answer = KeepAsideRuleTests.Answer(i.Guid, null, MajorFocus);
            r.H.State.Appraisals.Add(answer with { IntProperties = answer.IntProperties.Add(AppraisalIds.ArcaneLore, 0).Add(AppraisalIds.ManaCurrent, 100) }, 0);
        }

        var before = BankBook.Deposits(r.H.State, id => id == MajorFocus ? "Major Focus" : null);
        Lifestone.Client.Session.Quartermaster.Wardrobe.For(r.H.State).StatePins(new HashSet<uint> { Pinned }, 1);
        Lifestone.Client.Session.Quartermaster.OrderKeeps.For(r.H.State).State(new Dictionary<uint, string> { [9222] = "keep 9222 (1) by o1" }, 1);
        var lines = new List<string>();
        var after = BankBook.Deposits(r.H.State, id => id == MajorFocus ? "Major Focus" : null, lines.Add);

        Assert.Equal([Pinned, Kept, Plain], before.Select(d => d.Guid).Order()); // with neither, all three are spares to bank
        Assert.Equal([Plain], after.Select(d => d.Guid));
        Assert.Equal(
            [$"bank: 'Doublet' 0x{Pinned:X8} is pinned (policy): not banked", $"bank: 'Doublet' 0x{Kept:X8} is kept by an order (keep 9222 (1) by o1): not banked"],
            lines);
    }

    /// <summary>Her packs with each item an appraised armour piece of Major Focus, as the tests above place them.</summary>
    private static WorldActionRig Holding(params (uint Guid, string Name, int Lore, ushort Burden)[] items)
    {
        var r = new WorldActionRig();
        foreach (var i in items)
        {
            var o = LootRulesTests.Item(0x2, 1500, i.Burden, i.Guid, i.Name, 9200);
            r.H.R.Reducer.OnCreateObject(r.H.R.Context, o.Created with { Weenie = o.Created.Weenie with { Header = o.Created.Weenie.Header | WeenieHeaderFlags.Container, ContainerId = WorldActionRig.Player } }, isUpdate: false);
        }

        r.H.Describe(new PlayerDescriptionMsg { Inventory = [.. items.Select(i => new ContentDesc(i.Guid, 0))] });
        foreach (var i in items)
        {
            var answer = KeepAsideRuleTests.Answer(i.Guid, null, MajorFocus);
            r.H.State.Appraisals.Add(answer with { IntProperties = answer.IntProperties.Add(AppraisalIds.ArcaneLore, i.Lore).Add(AppraisalIds.ManaCurrent, 100) }, 0);
        }

        return r;
    }

    private static Lifestone.Client.Session.Quartermaster.GearKeepPiece Kept(uint guid, bool held, double worth) =>
        new(new Lifestone.Client.Session.Quartermaster.OwnedArmour(new Lifestone.Client.Session.Mage.GearCandidate(guid, "Piece", 0x2, 0x200, 0x400, 100, null), Lifestone.Client.Session.Quartermaster.ArmourPlace.Pack), held, held ? Lifestone.Client.Session.Quartermaster.GearKeepReason.NextGround : null, worth, "the Caster Grounds", held ? Lifestone.Client.Session.Quartermaster.GearLetGo.Worth : Lifestone.Client.Session.Quartermaster.GearLetGo.WorthZero, worth, "next 1");

    [Fact]
    public void With_the_option_off_Deposits_and_AskBacks_answer_as_before()
    {
        // the keep's parameters at null are the rules of before: the same deposits, kinds and order, and the same asks
        const uint Waits = 0x8C0E0031, Lights = 0x8C0E0032;
        var r = Holding((Waits, "Kote", 400, 100), (Lights, "Doublet", 0, 400));
        string? Name(uint id) => id == MajorFocus ? "Major Focus" : null;
        var before = BankBook.Deposits(r.H.State, Name);
        var off = BankBook.Deposits(r.H.State, Name, null, null, null, null);
        Assert.Equal([(Lights, BankedKind.Spare), (Waits, BankedKind.Great)], before.Select(d => (d.Guid, d.Kind)));
        Assert.Equal(before, off);

        var book = new BankBook();
        book.Add(Piece(1, BankedKind.Great, 0));
        book.Add(Piece(2, BankedKind.Kept, 0));
        book.Add(Piece(3, BankedKind.Caster, 0));
        Assert.Equal(book.AskBacks(r.H.State).Select(b => (b.Piece.Number, b.Why)), book.AskBacks(r.H.State, null, null).Select(b => (b.Piece.Number, b.Why)));
        Assert.Equal([1, 3], book.AskBacks(r.H.State).Select(b => b.Piece.Number)); // a kept piece is never asked back by the rules of before
    }

    [Fact]
    public void With_the_keep_the_bank_takes_only_what_it_holds_the_highest_worth_first()
    {
        const uint Low = 0x8C0E0041, High = 0x8C0E0042, Loot = 0x8C0E0043, Pinned = 0x8C0E0044;
        var r = Holding((Low, "Kote", 0, 900), (High, "Doublet", 0, 100), (Loot, "Girth", 400, 1500), (Pinned, "Sleeves", 0, 50));
        Lifestone.Client.Session.Quartermaster.Wardrobe.For(r.H.State).StatePins(new HashSet<uint> { Pinned }, 1);
        var keep = new Lifestone.Client.Session.Quartermaster.GearKeepPlan([Kept(Low, true, 2), Kept(High, true, 9), Kept(Loot, false, 0), Kept(Pinned, true, 5)], "the Melee Grounds", [], report: false);
        var lines = new List<string>();
        var deposits = BankBook.Deposits(r.H.State, id => id == MajorFocus ? "Major Focus" : null, lines.Add, null, keep);
        Assert.Equal([(High, BankedKind.Kept), (Low, BankedKind.Kept)], deposits.Select(d => (d.Guid, d.Kind))); // the highest worth first, not the heaviest; the piece not held is the sale's
        Assert.Contains("as next ground, worth 9% of the hour", deposits[0].Why, StringComparison.Ordinal);
        Assert.Equal([$"bank: 'Sleeves' 0x{Pinned:X8} is pinned (policy): not banked"], lines);
        Assert.Equal([Low], BankBook.Deposits(r.H.State, _ => null, lines.Add, null, keep, new HashSet<uint> { High }).Select(d => d.Guid)); // a piece let go since is no longer held

        // the asks are the room plan's, and a caster under her floor still comes back
        var book = new BankBook();
        var stale = Piece(5, BankedKind.Great, 0); // its activation is met: the rules of before would ask it back
        book.Add(stale);
        book.Add(Piece(6, BankedKind.Caster, 0));
        var room = new Lifestone.Client.Session.Quartermaster.GearKeepRoom([(Piece(7, BankedKind.Kept, 0), "not in her book"), (stale with { Kind = BankedKind.Great }, "the keep no longer holds it")], [], [], [], [], [], [], [], "not read");
        Assert.Equal([(5, "the keep no longer holds it"), (6, "she holds 0 caster(s), under her floor's 2")], book.AskBacks(r.H.State, null, room).Select(b => (b.Piece.Number, b.Why)));
    }

    [Fact]
    public void Her_book_crosses_a_restart_in_the_checkpoint_for_the_same_character_only()
    {
        var pieces = new List<BankedPiece> { Piece(3, BankedKind.Great, 400), Piece(4, BankedKind.Caster, 0, mana: 7) };
        var store = new MemoryCheckpointStore { Json = new AutopilotCheckpoint { Character = "Qwinnie", CharacterGuid = 0x5000010B, Completed = true, Banked = pieces }.ToJson() };

        var back = AutopilotCheckpoint.ReadBanked(store, "Qwinnie", 0x5000010B, out var note);
        Assert.NotNull(back);
        Assert.Equal([3, 4], back!.Select(p => p.Number));
        Assert.Equal((BankedKind.Great, 400, 100), (back[0].Kind, back[0].Appraisal().Int(AppraisalIds.ArcaneLore) ?? 0, back[0].Appraisal().ItemMana ?? 0));
        Assert.Equal((BankedKind.Caster, 7), (back[1].Kind, back[1].Appraisal().ItemMana ?? 0));
        Assert.Equal(new[] { MajorFocus }, back[0].Spells.ToArray());
        Assert.Contains("carried from the checkpoint: 2 piece(s)", note, StringComparison.Ordinal);

        Assert.Null(AutopilotCheckpoint.ReadBanked(store, "Qwinnie", 0x5000010C, out note)); // re-created under the same name
        Assert.Contains("not this character's", note, StringComparison.Ordinal);
        Assert.Null(AutopilotCheckpoint.ReadBanked(new MemoryCheckpointStore { Json = new AutopilotCheckpoint { Character = "Qwinnie", CharacterGuid = 0x5000010B }.ToJson() }, "Qwinnie", 0x5000010B, out _)); // none banked
    }

    /// <summary>M6 item 17 (the owner, 2026-11-22): she hands the bot what she holds over her own taper line's clear count (850 keep, 300 trip line: 575), never more than it asks; none on a ground with no taper line.</summary>
    [Theory]
    [InlineData(663, 913, 88)] // her live count: 88 over the clear count
    [InlineData(850, 913, 275)] // after a town visit
    [InlineData(850, 50, 50)] // never more than it asks
    [InlineData(500, 913, 0)] // under the clear count: none
    public void She_spares_the_bot_what_her_taper_line_holds_over_its_clear_count(int held, int want, int give) =>
        Assert.Equal(give, BuffBotRule.TapersToSpare(new Lifestone.Client.Session.Grounds.StockLine(BuffBotWire.TaperWcid, BuffBotWire.TaperName, 850, 300, 5), held, want));

    [Fact]
    public void She_spares_nothing_on_a_ground_with_no_taper_line() => Assert.Equal(0, BuffBotRule.TapersToSpare(null, 900, 913));

    /// <summary>M6 item 17 (the owner, 2026-11-22: she is in town and buys them back at once): at a town visit's stop she hands the whole ask, down to her line's stop line (5).</summary>
    [Theory]
    [InlineData(663, 913, 658)] // her live count: all but her stop line's 5
    [InlineData(1200, 913, 913)] // the whole ask
    [InlineData(4, 913, 0)] // under her stop line: none
    public void At_a_town_visit_she_hands_the_whole_ask_down_to_her_stop_line(int held, int want, int give) =>
        Assert.Equal(give, BuffBotRule.TapersToSpare(new Lifestone.Client.Session.Grounds.StockLine(BuffBotWire.TaperWcid, BuffBotWire.TaperName, 850, 300, 5), held, want, buyBack: true));

    [Theory]
    [InlineData("bot=5000010C word=all lines=28 landed=28 told=1 recoveries=0 s=70 min_left_s=3590 fee=paid credits=2 gave=0 bot_kind=real banked=3 back=0 tapers_given=658 ok=yes", 658)]
    [InlineData("bot=7A9B4F14 word=all lines=28 landed=28 told=1 recoveries=0 s=70 min_left_s=3590 fee=free credits=- gave=0 ok=yes", 0)]
    [InlineData(null, 0)]
    public void The_visit_reads_the_tapers_given_from_the_stops_line(string? verdict, int given) => Assert.Equal(given, BuffBotRule.TapersGivenIn(verdict));
}
