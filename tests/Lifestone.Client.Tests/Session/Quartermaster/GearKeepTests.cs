using System.Collections.Immutable;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Net.Messages;
using Lifestone.ServerTools;
using Xunit;
using Xunit.Abstractions;
using S = Lifestone.Client.Tests.Session.Quartermaster.OutfitSearchTests;

namespace Lifestone.Client.Tests.Session.Quartermaster;

/// <summary>
/// The bounded gear keep (<see cref="GearKeep"/>; docs/rating.md, "The gear keep"). Table tests that draw nothing: the outfit search's stand-in sheet and grounds (<see cref="OutfitSearchTests"/>), and the room plan on stand-in books.
/// The spell ids are the world table's extract (<see cref="Lifestone.Data.Magic.AceCantripStatMods"/>); the coverage bits are ACE's <c>CoverageMask</c>, the slots its <c>EquipMask</c>; the bank's 102 slots are the
/// <c>human</c> weenie's main pack (design section 5: PropertyInt 6).
/// </summary>
public sealed class GearKeepTests(ITestOutputHelper output)
{
    private const int BankCapacity = 102;
    private const uint Wrists = 0x30000; // EquipMask WristWearLeft | WristWearRight
    private const uint MajorAlchemy = 2501; // Major Alchemical Prowess: (0x9010, 38) in the extract
    private const uint HeavyWeapons = 44; // ACE's skill id: a skill her plan never trains

    /// <summary>Her numbers as the search's stand-in has them, with Heavy Weapons untrained.</summary>
    private sealed class Untrained : IGearSkills
    {
        private readonly S.Skills _her = new();

        public int Level => _her.Level;

        public int AdvancementClass(uint skill) => skill == HeavyWeapons ? 1 : _her.AdvancementClass(skill);

        public int? Current(uint skill) => _her.Current(skill);

        public int? Base(uint skill) => _her.Base(skill);

        public int? VitalMax(uint vital) => _her.VitalMax(vital);
    }

    private sealed class Sink(List<string> lines) : Lifestone.Client.Diagnostics.ILogSink
    {
        public bool IsEnabled(Lifestone.Client.Diagnostics.LogSeverity severity) => true;

        public void Write(Lifestone.Client.Diagnostics.LogSeverity severity, string category, string message, ReadOnlySpan<Lifestone.Client.Diagnostics.LogField> fields) => lines.Add(message);
    }

    private static GearContext Context(Func<uint, bool>? pinned = null) =>
        new SelfEquipJudge([], 0x10, _ => null, [0x4]).WithWear(S.Terms()).Context(new Untrained()) with { Pinned = pinned };

    private static OutfitProfile Now() => new("now", "melee", "the Melee Grounds", new OutfitTerms(GearJudgeMode.On, "melee", S.SheetOf, S.Melee), null);

    private static OutfitProfile Next() => new("next 1", "caster", "the Caster Grounds", new OutfitTerms(GearJudgeMode.On, "caster", S.SheetOf, S.Caster), null);

    private static int _number;

    /// <summary>A piece the bot holds, read by its book guid, as <see cref="ArmourStore.ViewAll(GameState, out int)"/> lists it.</summary>
    private static (BankedPiece Book, OwnedArmour Owned) Banked(string name, uint itemType, uint slots, uint coverage, int armour, params uint[] spells)
    {
        var number = ++_number;
        var ints = ImmutableDictionary<uint, int>.Empty.Add(28, armour).Add(5, 40).Add(107, 1_000).Add(108, 1_000);
        var book = new BankedPiece(number, name, 9200, BankedKind.Great, itemType, slots, coverage, 40, ints, ImmutableDictionary<uint, uint>.Empty, [.. spells]);
        return (book, new OwnedArmour(book.Candidate(), ArmourPlace.Koji, number));
    }

    private static uint _guid = 0x8000A000;

    /// <summary>A piece whose magic asks Heavy Weapons trained (PropertyInt 366): it can never light for her.</summary>
    private static OwnedArmour Never(string name, uint slots, params uint[] spells)
    {
        var guid = ++_guid;
        var ints = new Dictionary<uint, int> { [28] = 0, [5] = 40, [107] = 1_000, [108] = 1_000, [SelfEquipJudge.UseRequiresSkillInt] = (int)HeavyWeapons }.ToImmutableDictionary();
        var a = new Appraisal(new IdentifyResponseMsg(guid, IdentifyResponseFlags.IntStatsTable | IdentifyResponseFlags.SpellBook, true, ints, ImmutableDictionary<uint, long>.Empty, ImmutableDictionary<uint, bool>.Empty, ImmutableDictionary<uint, double>.Empty, ImmutableDictionary<uint, string>.Empty, ImmutableDictionary<uint, uint>.Empty, [.. spells], null, null, null, null, null, null, null, null), 1, 0);
        return new OwnedArmour(new GearCandidate(guid, name, S.JewelleryType, slots, 0, 10, a), ArmourPlace.Pack);
    }

    private GearKeepPlan Keep(IReadOnlyList<OwnedArmour> owned, IReadOnlyList<OutfitProfile> profiles, Func<OwnedArmour, string?>? heldBack = null, IReadOnlyList<GearKeepJob>? jobs = null, bool report = false, Func<uint, bool>? pinned = null)
    {
        var worn = owned.Where(p => p.Place == ArmourPlace.Worn).Select(p => S.AsWorn(p, p.Piece.ValidLocations)).ToList();
        var context = Context(pinned);
        var job = OutfitSearch.Prepare(owned, worn, context, S.Terms(), profiles, TimeProvider.System);
        job.RunExact();
        var search = job.Finish(report);
        var keep = GearKeep.Build(search, owned, worn, context, heldBack ?? (_ => null), jobs, report)!;
        foreach (var line in search.Lines.Concat(keep.Lines))
        {
            output.WriteLine(line);
        }

        return keep;
    }

    private static GearKeepPiece Piece(BankedPiece book, bool held, GearKeepReason? reason, GearLetGo cls, double key, double worth = 0) =>
        new(new OwnedArmour(book.Candidate(), ArmourPlace.Koji, book.Number), held, reason, worth, held ? "the Melee Grounds" : string.Empty, cls, key, "a test's piece");

    [Fact]
    public void The_incident_ends_under_the_banks_capacity()
    {
        // 2026-12-06: the bot's 102 slots filled with Major pieces, 8 bracelets, 7 necklaces and 4 rings among them (design section 4, "Intake")
        uint[] majors = [S.MajorWar, S.MajorLife, S.MajorEndurance, S.MajorFocus, S.MajorStrength, S.MajorWillpower, S.MajorCoordination, S.MajorQuickness];
        uint[] shapes = [S.Coat, S.Legs, S.Head, S.Feet];
        var bank = new List<(BankedPiece Book, OwnedArmour Owned)>();
        for (var i = 0; i < 8; i++)
        {
            bank.Add(Banked("Bracelet " + i, S.JewelleryType, Wrists, 0, 0, majors[i]));
        }

        for (var i = 0; i < 7; i++)
        {
            bank.Add(Banked("Necklace " + i, S.JewelleryType, S.Neck, 0, 0, majors[i]));
        }

        for (var i = 0; i < 4; i++)
        {
            bank.Add(Banked("Ring " + i, S.JewelleryType, S.Fingers, 0, 0, majors[i * 2]));
        }

        for (var i = 0; bank.Count < BankCapacity; i++)
        {
            bank.Add(Banked("Body " + i, S.ArmourType, shapes[i % 4], shapes[i % 4], 100 + (i / 32 * 10), majors[i / 4 % 8]));
        }

        Assert.Equal((BankCapacity, 8, 7, 4), (bank.Count, bank.Count(b => b.Book.ValidLocations == Wrists), bank.Count(b => b.Book.ValidLocations == S.Neck), bank.Count(b => b.Book.ValidLocations == S.Fingers)));
        List<OutfitProfile> profiles = [Now(), Next()];
        var made = Keep([S.Robe(), .. bank.Select(b => b.Owned)], profiles);

        // the keep is at most one outfit a profile: four body places or the robe, a neck, two wrists and two fingers each, and the robe she wears
        var held = made.Pieces.Count(p => p.Held);
        Assert.InRange(held, 1, (profiles.Count * 9) + 1);
        Assert.All(made.Pieces.Where(p => !p.Held), p => Assert.Contains("the sale takes it", GearKeep.Line(p, false), StringComparison.Ordinal));

        // five finds from her packs the keep holds over everything banked, to deposit at this stop
        var finds = Enumerable.Range(0, 5).Select(i => new GearKeepPiece(S.Armour("Find " + i, S.Coat, 300), true, GearKeepReason.Worn, 50 + i, "the Melee Grounds", GearLetGo.Worth, 50 + i, "now")).ToList();
        var keep = new GearKeepPlan([.. made.Pieces, .. finds], made.Ground, made.Lines, report: false);
        var deposits = finds.OrderBy(p => keep.RankOf(p.Guid)).Select(p => new BankDeposit(p.Guid, BankedKind.Kept, p.Why)).ToList();

        // no vendor after the stop: as many not held are asked back as the deposits need, then as many as bring the bank down to the fill target
        var room = GearKeep.Room(keep, [.. bank.Select(b => b.Book)], deposits, free: 0, BankCapacity, vendorAfter: false, villaRoom: false);
        Assert.Equal(deposits, room.Offer);
        Assert.Equal(deposits.Count + BankCapacity - GearKeep.TargetSlots(BankCapacity), room.AskBack.Count);
        Assert.Equal(BankCapacity - GearKeep.TargetSlots(BankCapacity), room.Trimmed.Count);
        Assert.Empty(room.LetGo);

        // with a vendor after it, every piece not held comes back: the bank ends with the held pieces and the deposits, under its capacity
        var all = GearKeep.Room(keep, [.. bank.Select(b => b.Book)], deposits, free: 0, BankCapacity, vendorAfter: true, villaRoom: false);
        var after = bank.Count - all.AskBack.Count + all.Offer.Count;
        Assert.Equal(bank.Count(b => keep.Holds(b.Book.Guid)) + deposits.Count, after);
        Assert.True(after < BankCapacity, $"the bank ends at {after} of {BankCapacity}");
        foreach (var line in room.Lines.Concat(all.Lines))
        {
            output.WriteLine(line);
        }
    }

    [Fact]
    public void Pieces_are_let_go_in_the_stated_order()
    {
        var books = Enumerable.Range(0, 8).Select(i => Banked("Piece " + i, S.ArmourType, S.Coat, S.Coat, 100).Book).ToList();
        var pieces = new List<GearKeepPiece>
        {
            Piece(books[0], true, GearKeepReason.NextGround, GearLetGo.Worth, 3.0, 3.0), // the lowest positive worth: last
            Piece(books[1], true, GearKeepReason.Growth, GearLetGo.Growth, 0.5, 5.0),
            Piece(books[2], true, GearKeepReason.Growth, GearLetGo.Growth, 0.1, 1.0), // the lowest gain a point of lore: the first growth piece
            Piece(books[3], false, null, GearLetGo.UtilityEnded, 0),
            Piece(books[4], false, null, GearLetGo.WorthZero, 0),
            Piece(books[5], false, null, GearLetGo.Dominated, 0),
            Piece(books[6], false, null, GearLetGo.NeverLights, 0),
            Piece(books[7], true, GearKeepReason.Utility, GearLetGo.Worth, 0), // a utility piece: under every positive worth
        };
        var keep = new GearKeepPlan(pieces, "the Melee Grounds", [], report: false);
        var order = pieces.Order(Comparer<GearKeepPiece>.Create(GearKeep.LetGoOrder)).Select(p => p.Guid).ToList();
        Assert.Equal([books[6].Guid, books[5].Guid, books[4].Guid, books[3].Guid, books[2].Guid, books[1].Guid, books[7].Guid, books[0].Guid], order);
        Assert.Equal(1, keep.RankOf(books[0].Guid)); // the last let go is the best ranked
        Assert.Equal(pieces.Count, keep.RankOf(books[6].Guid));

        // a full bank, and eight deposits of a worth above every piece banked: the room lets them all go, in that order
        var deposits = Enumerable.Range(0, 8).Select(i => new BankDeposit(0x80001000u + (uint)i, BankedKind.Kept, "a better find")).ToList();
        var better = deposits.Select(d => new GearKeepPiece(new OwnedArmour(new GearCandidate(d.Guid, "Find", S.ArmourType, S.Coat, S.Coat, 40, null), ArmourPlace.Pack), true, GearKeepReason.Worn, 50, "the Melee Grounds", GearLetGo.Worth, 50 + d.Guid, "worn"));
        keep = new GearKeepPlan([.. pieces, .. better], "the Melee Grounds", [], report: false);
        var room = GearKeep.Room(keep, books, deposits, free: 0, BankCapacity, vendorAfter: false, villaRoom: false);
        Assert.Equal(order, room.AskBack.Select(a => a.Piece.Guid));
        Assert.Equal([books[2].Guid, books[1].Guid, books[7].Guid, books[0].Guid], room.LetGo.Select(b => b.Guid));
        Assert.Equal(deposits, room.Offer);
        Assert.Equal(4, room.Lines.Count(l => l.StartsWith("gear-keep: let go '", StringComparison.Ordinal)));
    }

    [Fact]
    public void Pins_order_keeps_and_quest_materials_are_never_let_go()
    {
        var pinned = S.Armour("Pinned Coat", S.Coat, 50);
        var ordered = S.Armour("Ordered Leggings", S.Legs, 50);
        var quest = S.Jewel("Quest Necklace", S.Neck);
        var keep = Keep([S.Robe(), pinned, ordered, quest], [Now()], heldBack: p => p.Guid == ordered.Guid ? "kept by an order (keep 9222)" : p.Guid == quest.Guid ? "a quest uses it" : null, pinned: g => g == pinned.Guid);
        Assert.All(new[] { ordered, quest }, p => Assert.Equal((true, GearKeepReason.Held, 0), (keep.Holds(p.Guid), keep.Of(p.Guid)!.Reason, keep.RankOf(p.Guid))));

        // as banked pieces under a full bank and a deposit that outranks everything: neither is let go
        var a = Banked("Order Coat", S.ArmourType, S.Coat, S.Coat, 50).Book;
        var b = Banked("Quest Ring", S.JewelleryType, S.Fingers, 0, 0).Book;
        var find = new GearKeepPiece(S.Armour("Find", S.Coat, 300), true, GearKeepReason.Worn, 40, "the Melee Grounds", GearLetGo.Worth, 40, "worn");
        var plan = new GearKeepPlan([Piece(a, true, GearKeepReason.Held, GearLetGo.Worth, double.MaxValue), Piece(b, true, GearKeepReason.Held, GearLetGo.Worth, double.MaxValue), find], "the Melee Grounds", [], report: false);
        var room = GearKeep.Room(plan, [a, b], [new BankDeposit(find.Guid, BankedKind.Kept, "worn")], free: 0, BankCapacity, vendorAfter: true, villaRoom: false);
        Assert.Empty(room.AskBack);
        Assert.Empty(room.Offer);
        Assert.Equal([find.Guid], room.ToSale);
    }

    [Fact]
    public void A_deposit_ranked_under_everything_banked_is_not_banked()
    {
        var books = Enumerable.Range(0, 3).Select(i => Banked("Good " + i, S.ArmourType, S.Coat, S.Coat, 100).Book).ToList();
        var good = books.Select((b, i) => Piece(b, true, GearKeepReason.NextGround, GearLetGo.Worth, 10 + i, 10 + i)).ToList();
        var low = new GearKeepPiece(S.Armour("Low Coat", S.Coat, 60), true, GearKeepReason.NextGround, 0.5, "the Caster Grounds", GearLetGo.Worth, 0.5, "next 1");
        var plan = new GearKeepPlan([.. good, low], "the Melee Grounds", [], report: false);
        var room = GearKeep.Room(plan, books, [new BankDeposit(low.Guid, BankedKind.Kept, "next 1")], free: 0, capacity: 3, vendorAfter: false, villaRoom: false);
        Assert.Empty(room.Offer);
        Assert.Empty(room.AskBack);
        Assert.Equal([low.Guid], room.ToSale);
        Assert.Contains(room.Lines, l => l.StartsWith("gear-keep: room: 0 of 3 free with the bot, 0 to deposit, 0 let go, 0 to the villa, 1 to the sale", StringComparison.Ordinal));
    }

    [Fact]
    public void Nothing_is_offered_into_a_full_bank()
    {
        var full = new BotBankRoom();
        full.Read(0, BankCapacity, 0);
        var book = Banked("Good Coat", S.ArmourType, S.Coat, S.Coat, 100).Book;
        var find = new GearKeepPiece(S.Armour("Find", S.Coat, 60), true, GearKeepReason.Growth, 2, "the Melee Grounds", GearLetGo.Growth, 1, "reach");
        var plan = new GearKeepPlan([Piece(book, true, GearKeepReason.Worn, GearLetGo.Worth, 30, 30), find], "the Melee Grounds", [], report: false);
        var deposits = new List<BankDeposit> { new(find.Guid, BankedKind.Kept, "reach") };
        var room = GearKeep.Room(plan, [book], deposits, full.Free, full.Capacity, vendorAfter: false, villaRoom: false);
        Assert.Empty(room.Offer); // the room plan offers nothing past the free slots it reads
        Assert.Empty(full.Plan(deposits).Offer); // and the bot's room guard offers nothing into a full pack
        Assert.Equal(1, full.Plan(deposits).Waiting);
    }

    [Fact]
    public void A_piece_that_never_lights_is_sold_unless_a_job_names_its_line()
    {
        var never = Never("Alchemist's Ring", S.Fingers, MajorAlchemy);
        var keep = Keep([S.Robe(), never], [Now()]);
        var piece = keep.Of(never.Guid)!;
        Assert.Equal((false, GearLetGo.NeverLights, true), (piece.Held, piece.Class, piece.NeverLights));
        Assert.Contains(keep.Lines, l => l.StartsWith("gear-keep: not held 'Alchemist's Ring'", StringComparison.Ordinal) && l.EndsWith("the sale takes it", StringComparison.Ordinal));

        var memory = new GearKeepMemory { Plan = keep };
        Assert.Equal("Sold the Alchemist's Ring: its magic can never work for her.", memory.SoldSentence(never.Guid, "Alchemist's Ring"));
        Assert.False(memory.Answer(never.Guid)!.Value.Held);

        var forJob = Keep([S.Robe(), never], [Now()], jobs: [new GearKeepJob(MageTemplate.Alchemy, "atlan-wand")]);
        Assert.Equal((true, GearKeepReason.Utility), (forJob.Holds(never.Guid), forJob.Of(never.Guid)!.Reason));
    }

    [Fact]
    public void A_utility_piece_is_held_until_its_job_ends()
    {
        var weak = S.Jewel("Minor Alchemy Bracelet", Wrists, spells: 2536); // Minor Alchemical Prowess: 5 in the extract
        var strong = S.Jewel("Major Alchemy Bracelet", Wrists, spells: MajorAlchemy); // 15
        List<OwnedArmour> owned = [S.Robe(), weak, strong, S.Jewel("Left Bracelet", Wrists, ArmourPlace.Worn), S.Jewel("Right Bracelet", Wrists, ArmourPlace.Worn)]; // both wrists worn: a tie never replaces a worn piece
        var job = Keep(owned, [Now()], jobs: [new GearKeepJob(MageTemplate.Alchemy, "atlan-wand")]);
        Assert.Equal((true, GearKeepReason.Utility, GearLetGo.Worth), (job.Holds(strong.Guid), job.Of(strong.Guid)!.Reason, job.Of(strong.Guid)!.Class)); // the best piece of the line
        Assert.Contains(job.Lines, l => l.Contains(GearKeep.UtilityWorthTodo, StringComparison.Ordinal));
        Assert.False(job.Holds(weak.Guid));

        var ended = Keep(owned, [Now()], jobs: []);
        Assert.Equal((false, GearLetGo.UtilityEnded), (ended.Holds(strong.Guid), ended.Of(strong.Guid)!.Class));
        Assert.Contains(Keep(owned, [Now()], jobs: null).Lines, l => l.Contains("TODO(gear-keep-utility-source)", StringComparison.Ordinal));
    }

    [Fact]
    public void The_villa_takes_gear_only_when_the_bank_cannot()
    {
        var book = Banked("Good Coat", S.ArmourType, S.Coat, S.Coat, 100).Book;
        var coat = new GearKeepPiece(S.Armour("Low Coat", S.Coat, 60), true, GearKeepReason.NextGround, 1, "the Caster Grounds", GearLetGo.Worth, 1, "next 1");
        var ring = new GearKeepPiece(S.Jewel("Low Ring", S.Fingers), true, GearKeepReason.NextGround, 1, "the Caster Grounds", GearLetGo.Worth, 1, "next 1");
        var plan = new GearKeepPlan([Piece(book, true, GearKeepReason.Worn, GearLetGo.Worth, 30, 30), coat, ring], "the Melee Grounds", [], report: false);
        List<BankDeposit> deposits = [new(coat.Guid, BankedKind.Kept, "next 1"), new(ring.Guid, BankedKind.Kept, "next 1")];

        var room = GearKeep.Room(plan, [book], deposits, free: 2, capacity: 3, vendorAfter: false, villaRoom: true);
        Assert.Equal(deposits, room.Offer); // the bank has room: the villa takes nothing
        Assert.Empty(room.ToVilla);

        room = GearKeep.Room(plan, [book], deposits, free: 0, capacity: 1, vendorAfter: false, villaRoom: true);
        Assert.Equal([coat.Guid], room.ToVilla); // the bank holds only a better piece
        Assert.Equal([ring.Guid], room.ToSale); // the villa's book records no jewellery
        Assert.Contains(room.Lines, l => l.Contains("TODO(gear-keep-villa-jewellery)", StringComparison.Ordinal));

        room = GearKeep.Room(plan, [book], deposits, free: 0, capacity: 1, vendorAfter: false, villaRoom: false);
        Assert.Equal([coat.Guid, ring.Guid], room.ToSale); // no storage trip with room: the sale takes both
    }

    [Fact]
    public void Report_writes_every_line_and_moves_nothing()
    {
        var spare = S.Armour("Spare Coat", S.Coat, 20, spells: S.MajorWar);
        var never = Never("Alchemist's Ring", S.Fingers, MajorAlchemy);
        var keep = Keep([S.Robe(), S.Armour("Plate Coat", S.Coat, 300, spells: S.MajorWar), spare, never], [Now(), Next()], report: true);
        Assert.True(keep.Report);
        Assert.NotEmpty(keep.Lines);
        Assert.All(keep.Lines.Where(l => !l.Contains("TODO(", StringComparison.Ordinal)), l => Assert.StartsWith("gear-keep: would ", l, StringComparison.Ordinal));
        Assert.Contains(keep.Lines, l => l.Contains("the sale would take it", StringComparison.Ordinal));

        var book = Banked("Old Coat", S.ArmourType, S.Coat, S.Coat, 10).Book;
        var room = GearKeep.Room(keep, [book], [], free: 0, BankCapacity, vendorAfter: true, villaRoom: false);
        Assert.All(room.Lines, l => Assert.Contains("would", l, StringComparison.Ordinal));

        // nothing acts on a report keep: the sale, the bank and the villa read no answer from it
        var memory = new GearKeepMemory { Plan = keep };
        Assert.False(memory.Acts(GearJudgeMode.Report));
        Assert.False(memory.Acts(GearJudgeMode.On));
        Assert.True(new GearKeepMemory { Plan = Keep([S.Robe(), spare], [Now()]) }.Acts(GearJudgeMode.On));
    }

    private const uint Hands = 0x8000; // CoverageMask Hands

    /// <summary>
    /// A bot of 10 slots holding nine of hers: three held (a glove, a bracelet and a coat of an outfit) and six not held, each of its own slot so the balance stays out of it, ranked never lights, dominated, worth 0
    /// three times by guid, utility whose job ended.
    /// </summary>
    private static (GearKeepPlan Keep, List<BankedPiece> Books, List<BankedPiece> LetGoOrder) TargetBank(bool report = false)
    {
        var glove = Banked("Held Gloves", S.ArmourType, 0x20, Hands, 100).Book;
        var bracelet = Banked("Held Bracelet", S.JewelleryType, Wrists, 0, 0).Book;
        var heldCoat = Banked("Held Coat", S.ArmourType, S.Coat, S.Coat, 100).Book;
        var never = Banked("Never Coat", S.ArmourType, S.Coat, S.Coat, 100).Book;
        var dominated = Banked("Dominated Leggings", S.ArmourType, S.Legs, S.Legs, 100).Book;
        var head = Banked("Spare Helm", S.ArmourType, S.Head, S.Head, 100).Book;
        var neck = Banked("Spare Necklace", S.JewelleryType, S.Neck, 0, 0).Book;
        var ring = Banked("Spare Ring", S.JewelleryType, S.Fingers, 0, 0).Book;
        var ended = Banked("Alchemy Boots", S.ArmourType, S.Feet, S.Feet, 100).Book;
        List<GearKeepPiece> pieces =
        [
            Piece(glove, true, GearKeepReason.Worn, GearLetGo.Worth, 5, 5),
            Piece(bracelet, true, GearKeepReason.NextGround, GearLetGo.Worth, 3, 3),
            Piece(heldCoat, true, GearKeepReason.Growth, GearLetGo.Growth, 0.4, 4),
            Piece(never, false, null, GearLetGo.NeverLights, 0),
            Piece(dominated, false, null, GearLetGo.Dominated, 0),
            Piece(head, false, null, GearLetGo.WorthZero, 0),
            Piece(neck, false, null, GearLetGo.WorthZero, 0),
            Piece(ring, false, null, GearLetGo.WorthZero, 0),
            Piece(ended, false, null, GearLetGo.UtilityEnded, 0),
        ];
        return (new GearKeepPlan(pieces, "the Melee Grounds", [], report), [glove, bracelet, heldCoat, never, dominated, head, neck, ring, ended], [never, dominated, head, neck, ring, ended]);
    }

    [Theory]
    [InlineData(3, 0, 0)] // 6 of 10 used, under the 8 of the target: nothing goes
    [InlineData(1, 0, 1)] // 9 used: one goes
    [InlineData(0, 0, 2)] // 10 used: two go
    [InlineData(0, 1, 2)] // 10 used and a deposit: one asked back for its room, then two for the target
    public void The_fill_target_is_met_by_letting_go_the_lowest_ranked_pieces(int free, int deposits, int trimmed)
    {
        const int capacity = 10;
        var (keep, books, order) = TargetBank();
        var find = new GearKeepPiece(S.Armour("Find", S.Head, 300), true, GearKeepReason.Worn, 40, "the Melee Grounds", GearLetGo.Worth, 40, "now");
        var plan = new GearKeepPlan([.. keep.Pieces, find], keep.Ground, [], report: false);
        List<BankDeposit> offered = deposits == 0 ? [] : [new(find.Guid, BankedKind.Kept, "now")];
        var used = capacity - free;

        var room = GearKeep.Room(plan, books, offered, free, capacity, vendorAfter: false, villaRoom: false);
        foreach (var line in room.Lines.Concat(room.Discards))
        {
            output.WriteLine(line);
        }

        Assert.Equal(offered, room.Offer);
        Assert.Equal(order.Take(deposits + trimmed).Select(b => b.Guid), room.AskBack.Select(a => a.Piece.Guid));
        Assert.Equal(order.Skip(deposits).Take(trimmed).Select(b => b.Guid), room.Trimmed.Select(b => b.Guid));
        Assert.True(used - room.AskBack.Count + room.Offer.Count <= GearKeep.TargetSlots(capacity));
        Assert.Equal(trimmed, room.Lines.Count(l => l.StartsWith("gear-keep: let go '", StringComparison.Ordinal) && l.Contains(" for the fill target: ", StringComparison.Ordinal)));
        Assert.Equal(deposits + trimmed, room.Discards.Count);
        Assert.DoesNotContain(room.Lines, l => l.Contains("fill target is not met", StringComparison.Ordinal));
    }

    [Fact]
    public void A_held_outfit_piece_is_never_let_go_for_the_target()
    {
        var books = new[] { S.Coat, S.Legs, S.Head, S.Feet }.Select((shape, i) => Banked("Outfit " + i, S.ArmourType, shape, shape, 100).Book).ToList();
        var plan = new GearKeepPlan(
            [
                Piece(books[0], true, GearKeepReason.Worn, GearLetGo.Worth, 0.5, 0.5),
                Piece(books[1], true, GearKeepReason.NextGround, GearLetGo.Worth, 1, 1),
                Piece(books[2], true, GearKeepReason.Growth, GearLetGo.Growth, 0.1, 1),
                Piece(books[3], true, GearKeepReason.Worn, GearLetGo.WorthZero, 0, 0),
            ],
            "the Melee Grounds",
            [],
            report: false);

        // four of hers and two of the bot's own in six slots: 100% against a target of four
        var room = GearKeep.Room(plan, books, [], free: 0, capacity: 6, vendorAfter: false, villaRoom: false);
        Assert.Empty(room.AskBack);
        Assert.Empty(room.Trimmed);
        Assert.Contains(
            "gear-keep: room: the fill target is not met: 100% (6 of 6) after this stop, over 66.7% (4 of 6); she leaves 4 piece(s) with the bot and deposits 0: 4 held for an outfit for now, next or reach, or a job, 0 pinned, kept by an order or a quest's, 0 not judged by this visit's keep, and the other 2 slot(s) not hers; a held piece is never let go for the target",
            room.Lines);
    }

    [Fact]
    public void The_balance_puts_a_second_spare_glove_behind_a_first_spare_of_another_slot()
    {
        // held: two gloves worth 5 and 4, a coat worth 2. By worth alone the coat goes first; the glove worth 4 is the second spare of its slot, so it goes before the coat's first
        var gloveA = Banked("Gloves A", S.ArmourType, 0x20, Hands, 100).Book;
        var gloveB = Banked("Gloves B", S.ArmourType, 0x20, Hands, 100).Book;
        var coat = Banked("Coat", S.ArmourType, S.Coat, S.Coat, 100).Book;
        var held = new GearKeepPlan([Piece(gloveA, true, GearKeepReason.Worn, GearLetGo.Worth, 5, 5), Piece(gloveB, true, GearKeepReason.NextGround, GearLetGo.Worth, 4, 4), Piece(coat, true, GearKeepReason.Worn, GearLetGo.Worth, 2, 2)], "the Melee Grounds", [], report: false);
        Assert.Equal([gloveB.Guid, coat.Guid, gloveA.Guid], held.Pieces.OrderByDescending(p => held.RankOf(p.Guid)).Select(p => p.Guid));
        Assert.Equal((1, 2, 1), (held.Of(gloveA.Guid)!.Spare, held.Of(gloveB.Guid)!.Spare, held.Of(coat.Guid)!.Spare));

        // not held, all of worth 0: a spare coat (the lowest guid, so first by guid alone) and three spare gloves beside a held one. The target lets go the gloves of the highest spare first, not the coat
        var spareCoat = Banked("Spare Coat", S.ArmourType, S.Coat, S.Coat, 100).Book;
        var spares = Enumerable.Range(1, 3).Select(i => Banked("Spare Gloves " + i, S.ArmourType, 0x20, Hands, 100).Book).ToList();
        var keptGlove = Banked("Kept Gloves", S.ArmourType, 0x20, Hands, 100).Book;
        var plan = new GearKeepPlan([Piece(keptGlove, true, GearKeepReason.Worn, GearLetGo.Worth, 5, 5), Piece(spareCoat, false, null, GearLetGo.WorthZero, 0), .. spares.Select(b => Piece(b, false, null, GearLetGo.WorthZero, 0))], "the Melee Grounds", [], report: false);
        Assert.Equal([4, 3, 2], spares.Select(b => plan.Of(b.Guid)!.Spare));
        Assert.Equal(1, plan.Of(spareCoat.Guid)!.Spare);
        var room = GearKeep.Room(plan, [keptGlove, spareCoat, .. spares], [], free: 0, capacity: 6, vendorAfter: false, villaRoom: false);
        Assert.Equal([spares[0].Guid, spares[1].Guid], room.Trimmed.Select(b => b.Guid));
    }

    [Fact]
    public void Report_writes_the_target_with_would_and_moves_nothing()
    {
        var (keep, books, order) = TargetBank(report: true);
        var room = GearKeep.Room(keep, books, [], free: 0, capacity: 10, vendorAfter: false, villaRoom: false);
        Assert.Equal(order.Take(2).Select(b => b.Guid), room.Trimmed.Select(b => b.Guid)); // the plan is the same as on: only the station acts on it
        Assert.All(room.Lines, l => Assert.Contains("would", l, StringComparison.Ordinal));
        Assert.All(room.Discards, l => Assert.StartsWith("would let go '", l, StringComparison.Ordinal));
        Assert.StartsWith("# gear-keep discard list (report: nothing moved), ", GearKeep.DiscardList(keep, room, DateTimeOffset.UnixEpoch), StringComparison.Ordinal);

        // the station acts only when the memory acts, and a report keep never does: nothing is trimmed, and the sale's answer is the keep's own
        var memory = new GearKeepMemory { Plan = keep };
        Assert.False(memory.Acts(GearJudgeMode.On));
        Assert.Empty(memory.Trimmed);
        Assert.Equal("Sold the Never Coat: no outfit she plans wears it, and Koji the Enchanter's bank is kept 80% full or less.", new GearKeepMemory { Trimmed = { order[0].Guid } }.SoldSentence(order[0].Guid, "Never Coat"));
    }

    [Fact]
    public void The_target_lines_and_the_discard_list_read_as_stated()
    {
        var (keep, books, order) = TargetBank();
        var room = GearKeep.Room(keep, books, [], free: 0, capacity: 10, vendorAfter: false, villaRoom: false);
        var never = order[0];
        Assert.Contains(
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"gear-keep: let go 'Never Coat' 0x{never.Guid:X8} #{never.Number} for the fill target: worth 0% of the hour (never lights), slot armour ClothingPriority 0x3C00 (chest, abdomen, upper arm, lower arm), spare 2, rank 9; the bot's fill 100% (10 of 10) to 90% (9 of 10)"),
            room.Lines);
        Assert.Contains(room.Lines, l => l.StartsWith("gear-keep: let go 'Dominated Leggings' ", StringComparison.Ordinal) && l.EndsWith("the bot's fill 90% (9 of 10) to 80% (8 of 10)", StringComparison.Ordinal));
        Assert.EndsWith(
            "0 to deposit, 0 let go, 0 to the villa, 0 to the sale; 0 not held asked back, 2 let go for the fill target; the bot's fill 100% (10 of 10) before, 80% (8 of 10) after, target 80% (8 of 10)",
            room.Lines[^1],
            StringComparison.Ordinal);
        Assert.Contains("gear-keep: room: 4 piece(s) not held wait with the bot: no vendor follows this stop, and neither the room nor the fill target needs them now", room.Lines);

        var list = GearKeep.DiscardList(keep, room, new DateTimeOffset(2026, 12, 7, 18, 0, 0, TimeSpan.Zero)).Split('\n');
        Assert.Equal("# gear-keep discard list, 2026-12-07T18:00:00Z, the keep for the Melee Grounds: 2 piece(s); the bot's fill 100% (10 of 10) before, 80% (8 of 10) after, target 80% (8 of 10)", list[0]);
        Assert.Equal(room.Discards, list[1..3]);
        Assert.Equal(room.Lines.Where(l => l.Contains(" for the fill target: ", StringComparison.Ordinal)).Select(l => l["gear-keep: ".Length..]), room.Discards);

        // without the room read there is no target
        var unread = GearKeep.Room(keep, books, [], free: null, capacity: 0, vendorAfter: false, villaRoom: false);
        Assert.Empty(unread.Trimmed);
        Assert.EndsWith("; the bot's fill not read", unread.Lines[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void The_keep_reads_off_without_the_search_and_names_why()
    {
        var desk = OutfitScoreDesk.For(new GameState());
        var lines = new List<string>();
        desk.Arm(GearJudgeMode.Off, new Sink(lines), () => 0, GearJudgeMode.Off, GearJudgeMode.On);
        Assert.Equal(GearJudgeMode.Off, desk.KeepMode);
        Assert.Contains(lines, l => l.Contains("TODO(gear-keep-needs-search)", StringComparison.Ordinal));
        desk.Arm(GearJudgeMode.On, new Sink(lines), () => 0, GearJudgeMode.Report, GearJudgeMode.On);
        Assert.Equal(GearJudgeMode.On, desk.KeepMode);
    }

    [Fact]
    public void The_keeps_sentences_name_the_piece_and_the_place()
    {
        string[] lines =
        [
            AutopilotPlain.GearKept(3, "Crater Caves", BuffBotWire.Name),
            AutopilotPlain.GearLetGo("Studded Leather Boots", BuffBotWire.Name),
            AutopilotPlain.GearNeverWorks("Kite Shield"),
            AutopilotPlain.GearToVilla(BuffBotWire.Name, 1),
        ];
        foreach (var line in lines)
        {
            Assert.True(AutopilotPlain.Jargon(line) is null, $"jargon '{AutopilotPlain.Jargon(line)}' in: {line}");
        }

        Assert.Equal($"Kept 3 pieces for Crater Caves: left them with {BuffBotWire.Name} rather than carry them.", lines[0]);
        Assert.Equal($"{BuffBotWire.Name} holds only better pieces: put 1 piece in the villa's chests.", lines[3]);
    }
}
