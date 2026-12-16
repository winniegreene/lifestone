using System.Collections.Immutable;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios.Journey;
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
    private static (BankedPiece Book, OwnedArmour Owned) Banked(string name, uint itemType, uint slots, uint coverage, int armour, params uint[] spells) => Made(name, itemType, slots, coverage, armour, null, spells);

    /// <summary><see cref="Banked"/> with a workmanship (PropertyInt 105 ItemWorkmanship).</summary>
    private static (BankedPiece Book, OwnedArmour Owned) Made(string name, uint itemType, uint slots, uint coverage, int armour, int? workmanship, params uint[] spells)
    {
        var number = ++_number;
        var ints = ImmutableDictionary<uint, int>.Empty.Add(28, armour).Add(5, 40).Add(107, 1_000).Add(108, 1_000);
        ints = workmanship is { } w ? ints.Add(105, w) : ints;
        var whole = (uint)(IdentifyResponseFlags.IntStatsTable | IdentifyResponseFlags.SpellBook); // a record of now: one of before the book kept the whole appraisal is made by hand where a test is about it
        var book = new BankedPiece(number, name, 9200, BankedKind.Great, itemType, slots, coverage, 40, ints, ImmutableDictionary<uint, uint>.Empty, [.. spells]) { Flags = whole };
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

    private GearKeepPlan Keep(IReadOnlyList<OwnedArmour> owned, IReadOnlyList<OutfitProfile> profiles, Func<OwnedArmour, string?>? heldBack = null, IReadOnlyList<GearKeepJob>? jobs = null, bool report = false, Func<uint, bool>? pinned = null, GearSpareTerms? spares = null)
    {
        var worn = owned.Where(p => p.Place == ArmourPlace.Worn).Select(p => S.AsWorn(p, p.Piece.ValidLocations)).ToList();
        var context = Context(pinned);
        var job = OutfitSearch.Prepare(owned, worn, context, S.Terms(), profiles, TimeProvider.System);
        job.RunExact();
        var search = job.Finish(report);
        var keep = GearKeep.Build(search, owned, worn, context, heldBack ?? (_ => null), jobs, report, spares)!;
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
        Assert.Equal([coat.Guid, ring.Guid], room.ToVilla); // the bank holds only a better piece: the chests take both, jewellery too
        Assert.Empty(room.ToSale);

        room = GearKeep.Room(plan, [book], deposits, free: 0, capacity: 1, vendorAfter: false, villaRoom: false);
        Assert.Equal([coat.Guid, ring.Guid], room.ToSale); // no storage trip with room: the sale takes both

        // a full bag of salvage the bank has no room for goes to the chests, or waits with her: never the sale
        BankDeposit bag = new(0x80000BA6, BankedKind.Salvage, "a full bag of salvage");
        room = GearKeep.Room(plan, [book], [bag], free: 0, capacity: 1, vendorAfter: false, villaRoom: true);
        Assert.Equal([bag.Guid], room.ToVilla);
        room = GearKeep.Room(plan, [book], [bag], free: 0, capacity: 1, vendorAfter: false, villaRoom: false);
        Assert.Empty(room.ToSale);
        Assert.Empty(room.ToVilla);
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
            "gear-keep: room: the fill target is not met: 100% (6 of 6) after this stop, over 66.7% (4 of 6); she leaves 4 piece(s) with the bot and deposits 0: 4 held for an outfit for now, next or reach, or a job, 0 pinned, kept by an order or a quest's, 0 not judged by this visit's keep, and the other 2 slot(s) not hers; a held piece that is no spare is never let go for the target",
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

    private static readonly uint[] Majors = [S.MajorWar, S.MajorLife, S.MajorEndurance, S.MajorFocus, S.MajorStrength, S.MajorWillpower, S.MajorCoordination, S.MajorQuickness, S.MajorFrostWard];

    /// <summary>The spare rule's terms over the stand-in sheet: a piece with a Major is one the store may take; the swap margin is the ladder's.</summary>
    private static GearSpareTerms Spares(int? horizon, bool report = false) =>
        new(horizon, horizon is { } h ? $"Arcane Lore {h} (a test's)" : "not read (a test's)", S.Terms().Weights.SwapMargin, p => p.Piece.Appraisal!.Spells.Any(Majors.Contains), report);

    [Fact]
    public void The_best_stand_in_of_a_planned_piece_is_a_spare_only_over_the_bar()
    {
        var first = S.Jewel("War Necklace", S.Neck, ArmourPlace.Pack, 0, S.MajorWar);
        var twin = S.Jewel("War Necklace", S.Neck, ArmourPlace.Koji, 0, S.MajorWar);
        var quick = S.Jewel("Quick Necklace", S.Neck, ArmourPlace.Pack, 0, S.MajorQuickness);
        var minor = S.Jewel("Small War Necklace", S.Neck, ArmourPlace.Pack, 0, S.MinorWar);

        // with no terms no stand-in is kept: the keep of before
        var none = Keep([S.Robe(), first, twin, quick], [Now()]);
        Assert.Equal(1, new[] { first, twin }.Count(p => none.Holds(p.Guid)));
        Assert.DoesNotContain(none.Pieces, p => p.IsSpare);

        // the twin of the necklace she wears recovers all of it: a spare, though the pool leaves it out as dominated
        var keep = Keep([S.Robe(), first, twin, quick], [Now()], spares: Spares(horizon: 300));
        var worn = new[] { first, twin }.Single(p => keep.Of(p.Guid)!.Reason == GearKeepReason.Worn);
        var spare = keep.Of(new[] { first, twin }.Single(p => p.Guid != worn.Guid).Guid)!;
        Assert.Equal((true, GearKeepReason.Spare, GearLetGo.Spare, 1.0), (spare.Held, spare.Reason, spare.Class, spare.Key));
        Assert.Contains("it recovers 100% of what that piece gives, over the bar 50%", spare.Why, StringComparison.Ordinal);
        Assert.Contains(keep.Lines, l => l.StartsWith("gear-keep: holds 'War Necklace'", StringComparison.Ordinal) && l.Contains(" as a spare: the stand-in for 'War Necklace' (now, the Melee Grounds)", StringComparison.Ordinal));
        Assert.Contains(keep.Lines, l => l.StartsWith("gear-keep: stand-in for 'War Necklace'", StringComparison.Ordinal) && l.EndsWith("recovers 100% of it (the bar 50%): a spare", StringComparison.Ordinal));
        Assert.Contains(keep.Lines, l => l.StartsWith("gear-keep: spares: ", StringComparison.Ordinal) && l.Contains("the horizon: Arcane Lore 300 (a test's)", StringComparison.Ordinal) && l.EndsWith(GearKeep.SpareBarTodo, StringComparison.Ordinal));

        // one stand-in a planned piece: the necklace that adds nothing to this sheet is no one's stand-in, and the sale takes it
        Assert.Equal((false, GearLetGo.WorthZero), (keep.Of(quick.Guid)!.Held, keep.Of(quick.Guid)!.Class));
        Assert.True(keep.RankOf(spare.Guid) > keep.RankOf(worn.Guid)); // the spare is let go before the piece she wears

        // alone behind the worn necklace, the best stand-in recovers nothing of it: under the bar, let go; in report it is held as the lowest spare and says so
        var under = Keep([S.Robe(), first, quick], [Now()], spares: Spares(horizon: 300));
        Assert.Equal((false, GearLetGo.WorthZero), (under.Of(quick.Guid)!.Held, under.Of(quick.Guid)!.Class));
        Assert.Contains("it recovers 0% of what that piece gives, under the bar 50%", under.Of(quick.Guid)!.Why, StringComparison.Ordinal);
        Assert.Equal("Sold the Quick Necklace: too weak to stand in for her War Necklace.", new GearKeepMemory { Plan = under }.SoldSentence(quick.Guid, "Quick Necklace"));
        var would = Keep([S.Robe(), first, quick], [Now()], spares: Spares(horizon: 300, report: true)).Of(quick.Guid)!;
        Assert.Equal((true, true, true), (would.Held, would.IsSpare, would.WouldLetGo));
        Assert.Contains("(--gear-spares=report: it would be let go)", GearKeep.Line(would, false), StringComparison.Ordinal);

        // a stand-in the store may not take (no Major or better) is no spare, in report too
        var plain = Keep([S.Robe(), first, minor], [Now()], spares: Spares(horizon: 300, report: true));
        Assert.False(plain.Of(minor.Guid)!.Held);
    }

    [Fact]
    public void A_piece_past_the_horizon_is_let_go_unless_she_would_wear_it_at_its_lore()
    {
        var major = S.Jewel("War Necklace", S.Neck, ArmourPlace.Pack, 0, S.MajorWar);
        var minor = S.Jewel("Small War Necklace", S.Neck, ArmourPlace.Pack, 0, S.MinorWar);
        var far = S.Jewel("Far War Necklace", S.Neck, ArmourPlace.Koji, 400, S.MajorWar); // lights at Arcane Lore 400; hers is 209

        // beside a Major she wears it adds nothing at its lore: too far off
        var gone = Keep([S.Robe(), major, far], [Now()], spares: Spares(horizon: 300)).Of(far.Guid)!;
        Assert.Equal((false, GearLetGo.TooFar), (gone.Held, gone.Class));
        Assert.Contains("lights at Arcane Lore 400, past the 300 she reaches in 30 levels", gone.Why, StringComparison.Ordinal);
        Assert.Equal("Sold the Far War Necklace: its magic would not work for her for 30 levels or more.", new GearKeepMemory { Plan = Keep([S.Robe(), major, far], [Now()], spares: Spares(horizon: 300)) }.SoldSentence(far.Guid, "Far War Necklace"));

        // beside a Minor she would wear it at that lore: kept, above every stand-in
        var kept = Keep([S.Robe(), minor, far], [Now()], spares: Spares(horizon: 300)).Of(far.Guid)!;
        Assert.Equal((true, GearKeepReason.Spare), (kept.Held, kept.Reason));
        Assert.True(kept.Key > 1);
        Assert.Contains("at that lore she would wear it in place of 'Small War Necklace'", kept.Why, StringComparison.Ordinal);

        // within the horizon it is weighed as a stand-in at the lore it needs: the twin of the Major recovers all of it
        var near = Keep([S.Robe(), major, far], [Now()], spares: Spares(horizon: 450)).Of(far.Guid)!;
        Assert.Equal((true, GearKeepReason.Spare, 1.0), (near.Held, near.Reason, near.Key));

        // the horizon not read: no piece is too far off
        Assert.True(Keep([S.Robe(), major, far], [Now()], spares: Spares(horizon: null)).Of(far.Guid)!.Held);
    }

    [Fact]
    public void A_stand_ins_share_is_its_gain_over_the_empty_slot_against_the_worn_pieces()
    {
        static OutfitVerdict Rate(double xp, bool survives = true) => new(xp, survives, survives ? 0 : 0.5, "a test's");
        Assert.Equal(0.5, GearKeep.Share(Rate(100), Rate(200), Rate(150), null), 6);
        Assert.Equal(1, GearKeep.Share(Rate(100), Rate(200), Rate(200), null));
        Assert.Equal(1, GearKeep.Share(Rate(100), Rate(200), Rate(250), null));
        Assert.Equal(0, GearKeep.Share(Rate(100), Rate(200), Rate(90), null)); // worse than the slot empty
        Assert.Equal(0, GearKeep.Share(Rate(100), Rate(100), Rate(90), null)); // the worn piece gains nothing: no spare for it
        Assert.Equal(1, GearKeep.Share(Rate(0, survives: false), Rate(200), Rate(150), null)); // both make her survive where the empty slot does not: 100 over 100

        // an armour piece costs the hour a little (its burden) and cuts the health lost by less than the health key's 5%: no gain in either unit, so the share is read on the health it saves a fight
        static OutfitVerdict Lost(double health, double xp) => new(xp, true, 0, "a test's") { HealthLost = health };
        var tie = new OutfitHealthTie(0.1);
        Assert.Equal(0.95, GearKeep.Share(Lost(72, 100.2), Lost(70, 100), Lost(70.1, 99.9), tie), 6);
        Assert.Equal(0.95, GearKeep.Share(Lost(72, 100.2), Lost(70, 100), Lost(70.1, 99.9), null), 6);
        Assert.Equal(1, GearKeep.Share(Lost(72, 100.2), Lost(70, 100), Lost(70.1, 100), tie)); // as good by the score: the hour the same, the health within the key's 5%
        Assert.Equal(0, GearKeep.Share(Lost(72, 100.2), Lost(70, 100), Lost(73, 99.9), tie)); // worse than the slot empty
        Assert.Equal(0, GearKeep.Share(Lost(72, 100.2), Lost(72, 100), Lost(71, 99.9), tie)); // the worn piece saves none: no spare for it
        Assert.Equal(0, GearKeep.Share(Rate(100.2), Rate(100), Rate(99.9), tie)); // the health not read: nothing to take the share on
    }

    [Fact]
    public void The_full_record_lists_every_piece_with_all_the_server_said_the_keeps_answer_and_its_fight_score()
    {
        var coat = Made("Coat", S.ArmourType, S.Coat, S.Coat, 250, 4, S.MajorWar).Book with { Armor = new AppraisalArmorProfile(1.2f, 0.8f, 1f, 0.5f, 0.6f, 0.3f, 0f, 0.8f), Floats = ImmutableDictionary<uint, double>.Empty.Add(5, -0.05) };
        var old = Banked("Old Coat", S.ArmourType, S.Coat, S.Coat, 200).Book with { Flags = null };
        var plan = new GearKeepPlan(
            [
                Piece(coat, true, GearKeepReason.Spare, GearLetGo.Spare, 0.9) with { Showing = new FightShowing("Worn Coat", "the Melee Grounds", 0.9, 4.5, 12), StandsInFor = "Worn Coat" },
                Piece(old, false, null, GearLetGo.WorthZero, 0),
            ],
            "the Melee Grounds", [], report: false);
        var book = new[] { coat, old }.ToDictionary(b => b.Number);

        using var doc = System.Text.Json.JsonDocument.Parse(GearLedger.Json(plan, id => id == S.MajorWar ? "Major War Magic Aptitude" : null, DateTimeOffset.UnixEpoch, n => book.GetValueOrDefault(n)));
        var root = doc.RootElement;
        Assert.Equal((2, "1970-01-01T00:00:00.000Z", "the Melee Grounds"), (root.GetProperty("count").GetInt32(), root.GetProperty("at_utc").GetString(), root.GetProperty("ground").GetString()));
        var first = root.GetProperty("pieces")[0];
        Assert.Equal(("Coat", "koji", coat.Number, true), (first.GetProperty("name").GetString(), first.GetProperty("place").GetString(), first.GetProperty("bank_number").GetInt32(), first.GetProperty("record_whole").GetBoolean()));
        Assert.Equal((true, "Spare", "Worn Coat"), (first.GetProperty("keep").GetProperty("held").GetBoolean(), first.GetProperty("keep").GetProperty("reason").GetString(), first.GetProperty("keep").GetProperty("stands_in_for").GetString()));
        Assert.Equal((0.9, 4.5, 12.0), (first.GetProperty("fight").GetProperty("share").GetDouble(), first.GetProperty("fight").GetProperty("gain_over_empty").GetDouble(), first.GetProperty("fight").GetProperty("health_saved_a_fight").GetDouble()));
        var stats = first.GetProperty("stats");
        Assert.Equal((250, 4), (stats.GetProperty("armor_level").GetInt32(), stats.GetProperty("workmanship").GetInt32()));
        Assert.Equal(1.0, stats.GetProperty("protections").GetProperty("bludgeoning").GetDouble(), 4);
        Assert.Contains("Major War Magic Aptitude", stats.GetProperty("spells").GetRawText(), StringComparison.Ordinal);

        // a record of before says so, and has no protections to show
        var second = root.GetProperty("pieces")[1];
        Assert.False(second.GetProperty("record_whole").GetBoolean());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, second.GetProperty("fight").ValueKind);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, second.GetProperty("stats").GetProperty("protections").ValueKind);
    }

    [Fact]
    public void She_keeps_two_spares_a_slot_four_for_rings_the_lower_workmanship_first()
    {
        // four necklaces, workmanship 8, 3, none, 5, shares 0.9, 0.6, 0.95, 0.7: she keeps the two of the lowest workmanship (3 and 5), not the two highest shares
        int?[] made = [8, 3, null, 5];
        double[] shares = [0.9, 0.6, 0.95, 0.7];
        var necks = made.Select((w, i) => Made("Necklace " + i, S.JewelleryType, S.Neck, 0, 0, w, S.MajorWar).Book).ToList();
        var rings = Enumerable.Range(0, 5).Select(i => Made("Ring " + i, S.JewelleryType, S.Fingers, 0, 0, 5, S.MajorWar).Book).ToList();
        var worn = Banked("Worn Necklace", S.JewelleryType, S.Neck, 0, 0, S.MajorWar).Book;
        List<GearKeepPiece> pieces =
        [
            .. necks.Select((b, i) => Piece(b, true, GearKeepReason.Spare, GearLetGo.Spare, shares[i]) with { StandsInFor = "Worn Necklace" }),
            .. rings.Select((b, i) => Piece(b, true, GearKeepReason.Spare, GearLetGo.Spare, 0.9 - (i * 0.1)) with { StandsInFor = "Worn Ring" }),
            Piece(worn, true, GearKeepReason.Worn, GearLetGo.Worth, 5, 5),
        ];

        // acting: necklaces 1 and 3 stay; four of the five rings stay (two fingers), the lowest share goes; the worn necklace is no spare
        var acts = GearKeep.SlotSpares(pieces, Spares(horizon: 300));
        Assert.Equal([false, true, false, true], acts.Take(4).Select(p => p.Held));
        Assert.Equal([true, true, true, true, false], acts.Skip(4).Take(5).Select(p => p.Held));
        Assert.True(acts[9].Held);
        Assert.All(new[] { acts[0], acts[2] }, p => Assert.Equal((GearLetGo.WorthZero, "Necklace 3"), (p.Class, p.OutdoneBy)));
        Assert.StartsWith("she keeps 2 spare(s) of this slot (", acts[0].Why, StringComparison.Ordinal);
        Assert.StartsWith("she keeps 4 spare(s) of this slot (", acts[8].Why, StringComparison.Ordinal);
        Assert.Contains("is the better one; a test's piece", acts[0].Why, StringComparison.Ordinal);
        Assert.Equal("Sold the Necklace 0: she keeps only her best backups for each place she wears gear, and her Necklace 3 is better.", new GearKeepMemory { Plan = new GearKeepPlan(acts, "the Melee Grounds", [], report: false) }.SoldSentence(necks[0].Guid, "Necklace 0"));

        // in report they stay held, marked, under every acting spare
        var would = GearKeep.SlotSpares(pieces, Spares(horizon: 300, report: true));
        Assert.All(would, p => Assert.True(p.Held));
        Assert.Equal([true, false, true, false], would.Take(4).Select(p => p.WouldLetGo));
        Assert.All(new[] { would[0], would[2] }, p => Assert.True(p.Key < 0));

        // a spare held only for the report takes no place: the next by workmanship is kept
        var marked = pieces.Select((p, i) => i == 1 ? p with { WouldLetGo = true, Key = -0.1 } : p).ToList();
        Assert.Equal([true, false, false, true], GearKeep.SlotSpares(marked, Spares(horizon: 300)).Take(4).Select(p => p.Held && !p.WouldLetGo));
    }

    [Fact]
    public void She_keeps_ten_fantastic_pieces_beside_her_spares_ranked_by_what_they_add_to_her_fight()
    {
        var books = Enumerable.Range(0, 15).Select(i => Made("Piece " + i, S.JewelleryType, S.Neck, 0, 0, i % 3, S.MajorWar).Book).ToList();
        var pieces = books.Select(b => Piece(b, false, null, GearLetGo.WorthZero, 0)).ToList();
        pieces[13] = pieces[13] with { NeverLights = true };
        pieces[14] = Piece(books[14], true, GearKeepReason.Worn, GearLetGo.Worth, 5, 5);

        // pieces 0 to 10: as good as the planned piece, their gain over the slot empty falling from 20 by 1; 11: 99% of it, a spare's matter; 12: not weighed; 13: can never light; 14: worn
        FightShowing? Read(GearKeepPiece p)
        {
            var i = books.FindIndex(b => b.Guid == p.Guid);
            return i switch { <= 10 => new("Worn Necklace", "the Melee Grounds", 1, 20 - i, 3), 11 => new("Worn Necklace", "the Melee Grounds", 0.99, 50, 9), 12 => null, _ => new("Worn Necklace", "the Melee Grounds", 1, 99, 9) };
        }

        // eleven qualify and ten are kept: the lowest gain (piece 10) is out
        var kept = GearKeep.Fantastics(pieces, Read);
        Assert.Equal(Enumerable.Range(0, 10), Enumerable.Range(0, 15).Where(i => kept[i].Fantastic));
        Assert.All(kept.Take(10), p => Assert.Equal((true, GearKeepReason.Spare, GearLetGo.Spare, false, "Worn Necklace"), (p.Held, p.Reason, p.Class, p.WouldLetGo, p.StandsInFor)));
        Assert.All(new[] { 10, 11, 12, 13 }, i => Assert.False(kept[i].Held));
        Assert.Equal(GearKeepReason.Worn, kept[14].Reason);
        Assert.StartsWith("a fantastic piece: in her fight it is as good as 'Worn Necklace' she plans to wear (the Melee Grounds): over the slot empty it gains 20 and saves 3 health a fight; ", kept[0].Why, StringComparison.Ordinal);
        Assert.Contains(" as a fantastic piece: ", GearKeep.Line(kept[0], false), StringComparison.Ordinal);

        // the same gain: the more health saved first, then the lower workmanship (pieces 0, 1 and 2 have workmanship 0, 1 and 2)
        FightShowing? Even(GearKeepPiece p) => books.FindIndex(b => b.Guid == p.Guid) is var i && i <= 10 ? new("Worn Necklace", "the Melee Grounds", 1, 5, i == 10 ? 4 : 3) : null;
        var even = GearKeep.Fantastics(pieces, Even);
        Assert.True(even[10].Fantastic); // the most health saved
        Assert.Equal([8], Enumerable.Range(0, 11).Where(i => !even[i].Fantastic)); // nine of the ten others: workmanship 0 (0, 3, 6, 9), 1 (1, 4, 7) and, of workmanship 2, the lower guids (2, 5)

        // as good as a planned piece that adds nothing to her fight is not fantastic
        Assert.DoesNotContain(GearKeep.Fantastics(pieces, _ => new("Worn Necklace", "the Melee Grounds", 1, 0, 0)), p => p.Fantastic);

        // every fantastic piece is let go for room after every plain spare
        var plain = Piece(books[11], true, GearKeepReason.Spare, GearLetGo.Spare, 1.0);
        Assert.All(kept.Take(10), p => Assert.True(GearKeep.LetGoOrder(plain, p) < 0));
    }

    [Fact]
    public void Over_the_ceiling_the_spares_go_the_lowest_share_first_and_no_other_held_piece()
    {
        var worn = Enumerable.Range(0, 6).Select(i => Banked("Worn " + i, S.ArmourType, S.Coat, S.Coat, 100).Book).ToList();
        var spare = Enumerable.Range(0, 4).Select(i => Banked("Spare " + i, S.JewelleryType, S.Neck, 0, 0, S.MajorWar).Book).ToList();
        double[] shares = [0.9, 0.6, 0.8, 0.7];
        var plan = new GearKeepPlan(
            [.. worn.Select((b, i) => Piece(b, true, GearKeepReason.Worn, GearLetGo.Worth, 10 + i, 10 + i)), .. spare.Select((b, i) => Piece(b, true, GearKeepReason.Spare, GearLetGo.Spare, shares[i]))],
            "the Melee Grounds", [], report: false);

        // 10 of 10 slots, the ceiling 8: two spares go, the shares 0.6 and 0.7
        var room = GearKeep.Room(plan, [.. worn, .. spare], [], free: 0, capacity: 10, vendorAfter: true, villaRoom: false);
        Assert.Equal([spare[1].Number, spare[3].Number], room.Trimmed.Select(b => b.Number));
        Assert.Equal(2, room.AskBack.Count);
        Assert.All(room.AskBack, a => Assert.StartsWith("a spare let go to keep the bot's bank at 80% of its slots or under", a.Why, StringComparison.Ordinal));

        // with no spare left the ceiling takes nothing more: 6 held of 6 slots stay, and the stop says the target is not met
        var held = GearKeep.Room(new GearKeepPlan([.. worn.Select((b, i) => Piece(b, true, GearKeepReason.Worn, GearLetGo.Worth, 10 + i, 10 + i))], "the Melee Grounds", [], report: false), worn, [], free: 0, capacity: 6, vendorAfter: true, villaRoom: false);
        Assert.Empty(held.AskBack);
        Assert.Contains(held.Lines, l => l.Contains("the fill target is not met", StringComparison.Ordinal) && l.EndsWith("a held piece that is no spare is never let go for the target", StringComparison.Ordinal));
    }

    [Fact]
    public void A_spare_offered_over_the_ceiling_is_not_banked_when_it_ranks_under_the_spares_he_holds()
    {
        var worn = Enumerable.Range(0, 6).Select(i => Banked("Worn " + i, S.ArmourType, S.Coat, S.Coat, 100).Book).ToList();
        var spare = Enumerable.Range(0, 2).Select(i => Banked("Spare " + i, S.JewelleryType, S.Neck, 0, 0, S.MajorWar).Book).ToList();
        var carried = Enumerable.Range(0, 2).Select(i => Banked("Carried " + i, S.JewelleryType, S.Neck, 0, 0, S.MajorWar).Book).ToList(); // in her packs: read by their own guids
        double[] shares = [0.9, 0.6];
        double[] carriedShares = [0.5, 0.8];
        var plan = new GearKeepPlan(
            [
                .. worn.Select((b, i) => Piece(b, true, GearKeepReason.Worn, GearLetGo.Worth, 10 + i, 10 + i)),
                .. spare.Select((b, i) => Piece(b, true, GearKeepReason.Spare, GearLetGo.Spare, shares[i])),
                .. carried.Select((b, i) => Piece(b, true, GearKeepReason.Spare, GearLetGo.Spare, carriedShares[i])),
            ],
            "the Melee Grounds", [], report: false);
        var deposits = carried.Select(b => new BankDeposit(b.Guid, BankedKind.Kept, "a spare")).ToList();

        // 8 of 10 slots used, the ceiling 8: two offers would make 10. The two lowest of the four spares go: the offer at 0.5 is not banked, the banked one at 0.6 comes back
        foreach (var villaRoom in new[] { false, true })
        {
            var room = GearKeep.Room(plan, [.. worn, .. spare], deposits, free: 2, capacity: 10, vendorAfter: false, villaRoom);
            Assert.Equal([carried[1].Guid], room.Offer.Select(d => d.Guid));
            Assert.Equal([spare[1].Number], room.Trimmed.Select(b => b.Number));
            Assert.Equal(villaRoom ? [] : [carried[0].Guid], room.ToSale);
            Assert.Equal(villaRoom ? [carried[0].Guid] : [], room.ToVilla); // the villa's own ceiling judges it there
            Assert.Contains(room.Lines, l => l.StartsWith("gear-keep: room: the spare 'Carried 0'", StringComparison.Ordinal) && l.Contains("not go to the bot", StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData(29, 26560, 29850, 217, true, null)] // room and load to spare
    [InlineData(6, 26560, 29850, 217, true, null)] // the last slot above the five she keeps
    [InlineData(5, 26560, 29850, 217, false, "her packs have 5 free slot(s) and keep 5 free")]
    [InlineData(29, 44558, 29850, 217, true, null)] // 44,775 is 150% of 29,850: the piece lands on the line
    [InlineData(29, 44559, 29850, 217, false, "her burden 44559 and the piece's 217 pass 150% of her capacity 29850 (44775)")]
    [InlineData(29, null, 29850, 217, true, null)] // her burden not read: the slots alone
    [InlineData(29, 44559, 0, 217, true, null)] // her capacity not read: the slots alone
    public void She_takes_back_a_piece_for_the_sale_only_with_five_slots_to_spare_and_at_150_percent_of_her_capacity_or_under(int freeSlots, int? burden, int capacity, int pieceBurden, bool takes, string? stop)
    {
        Assert.Equal(takes, GearKeep.TakesBack(freeSlots, burden, capacity, pieceBurden, out var why));
        Assert.Equal(stop, why);
    }

    [Theory]
    [InlineData(true, false, false, true, true)] // held, a Major, no bank on the way: stored
    [InlineData(true, true, true, true, true)] // the room plan sent it
    [InlineData(true, false, true, true, false)] // the bank is on the way and takes it
    [InlineData(true, false, false, false, false)] // held with no Major or better of use: it rides with her, as at the bank
    [InlineData(false, true, false, true, false)] // not held: the sale's
    public void The_villa_takes_a_held_piece_only_with_a_Major_or_better_of_use_as_the_bank_does(bool held, bool sentByRoom, bool bankOnWay, bool great, bool takes) =>
        Assert.Equal(takes, GearKeep.VillaTakes(held, sentByRoom, bankOnWay, great));

    [Fact]
    public void The_villas_chests_keep_the_same_ceiling_and_only_spares_pay_for_it()
    {
        var held = Enumerable.Range(0, 3).Select(i => Banked("Held " + i, S.ArmourType, S.Coat, S.Coat, 100).Book).ToList();
        var spare = Enumerable.Range(0, 4).Select(i => Banked("Spare " + i, S.JewelleryType, S.Neck, 0, 0, S.MajorWar).Book).ToList();
        var gone = Banked("Gone", S.JewelleryType, S.Neck, 0, 0).Book;
        double[] shares = [0.9, 0.6, 0.8, 0.7];
        var plan = new GearKeepPlan(
            [
                .. held.Select((b, i) => Piece(b, true, GearKeepReason.NextGround, GearLetGo.Worth, 10 + i, 10 + i)),
                .. spare.Select((b, i) => Piece(b, true, GearKeepReason.Spare, GearLetGo.Spare, shares[i])),
                Piece(gone, false, null, GearLetGo.WorthZero, 0),
            ],
            "the Melee Grounds", [], report: false);

        // a piece not held comes out whatever the fill; nothing else at 3 of 10
        var quiet = GearKeep.Villa(plan, [held[0].Guid, spare[0].Guid, gone.Guid], [], used: 3, capacity: 10);
        Assert.Equal([gone.Guid], quiet.TakeOut);
        Assert.Equal((0, 0), (quiet.Trimmed.Count, quiet.Lines.Count));

        // storing at 6 of 10, the ceiling 8: the held piece always, then the spares the highest share first while the chests stay at 8 or under
        var store = GearKeep.Villa(plan, [], [spare[1].Guid, held[1].Guid, spare[0].Guid, spare[2].Guid], used: 6, capacity: 10);
        Assert.Equal([held[1].Guid, spare[0].Guid], store.Store);
        Assert.Equal([spare[2].Guid, spare[1].Guid], store.Refused);
        Assert.Equal(2, store.Lines.Count(l => l.StartsWith("gear-keep: villa: the spare 'Spare ", StringComparison.Ordinal) && l.EndsWith("the sale takes it", StringComparison.Ordinal)));

        // over the ceiling the stored spares come out, the lowest share first, and no other held piece
        var over = GearKeep.Villa(plan, [.. held.Select(b => b.Guid), .. spare.Select(b => b.Guid)], [], used: 10, capacity: 10);
        Assert.Equal([spare[1].Guid, spare[3].Guid], over.Trimmed);
        Assert.Equal(over.Trimmed, over.TakeOut);
        var full = GearKeep.Villa(plan, [.. held.Select(b => b.Guid)], [held[0].Guid], used: 10, capacity: 10);
        Assert.Empty(full.TakeOut);
        Assert.Contains(full.Lines, l => l.StartsWith("gear-keep: villa: the ceiling is not met", StringComparison.Ordinal));

        // a chest unread: the fill is not known, so nothing is refused or trimmed
        var unread = GearKeep.Villa(plan, [spare[1].Guid], [spare[3].Guid], used: null, capacity: 10);
        Assert.Equal([spare[3].Guid], unread.Store);
        Assert.Equal((0, 0), (unread.Refused.Count, unread.TakeOut.Count));

        // a spare the ceiling lets go is the sale's, with the villa's own sentence
        var memory = new GearKeepMemory { Plan = plan };
        memory.Released.UnionWith(over.Trimmed);
        memory.VillaTrimmed.UnionWith(over.Trimmed);
        Assert.Equal(new GearKeepAnswer(false, "the keep let it go to keep the villa's chests at 80% of their item slots or under"), memory.Answer(spare[1].Guid));
        Assert.Equal("Sold the Spare: no outfit she plans wears it, and the villa's chests are kept 80% full or less.", memory.SoldSentence(spare[1].Guid, "Spare"));

        // a piece let go since the plan is not held: it comes out, and is not stored
        var released = GearKeep.Villa(plan, [spare[0].Guid], [spare[2].Guid], used: 1, capacity: 10, new HashSet<uint> { spare[0].Guid, spare[2].Guid });
        Assert.Equal([spare[0].Guid], released.TakeOut);
        Assert.Empty(released.Store);
    }

    [Fact]
    public void The_bank_touch_counts_what_the_bot_holds_for_the_sale_and_for_the_outfit()
    {
        var wears = Banked("Worn Now", S.ArmourType, S.Coat, S.Coat, 100).Book;
        var next = Banked("Next Ground", S.ArmourType, S.Legs, S.Legs, 100).Book;
        var spare = Banked("Spare", S.JewelleryType, S.Neck, 0, 0, S.MajorWar).Book;
        var gone = Banked("Gone", S.JewelleryType, S.Neck, 0, 0).Book;
        var stranger = Banked("Not Judged", S.JewelleryType, S.Neck, 0, 0).Book;
        var plan = new GearKeepPlan(
            [
                Piece(wears, true, GearKeepReason.Worn, GearLetGo.Worth, 3, 3),
                Piece(next, true, GearKeepReason.NextGround, GearLetGo.Worth, 2, 2),
                Piece(spare, true, GearKeepReason.Spare, GearLetGo.Spare, 0.9),
                Piece(gone, false, null, GearLetGo.WorthZero, 0),
            ],
            "the Melee Grounds", [], report: false);

        Assert.Equal((1, 1), ResupplyRun.BankTouchDue(plan, [wears, next, spare, gone, stranger], new HashSet<uint>()));
        Assert.Equal((2, 1), ResupplyRun.BankTouchDue(plan, [wears, next, spare, gone, stranger], new HashSet<uint> { spare.Guid })); // a spare let go since the plan is the sale's
        Assert.Equal((0, 0), ResupplyRun.BankTouchDue(plan, [next, spare, stranger], new HashSet<uint>())); // nothing to take back: no touch

        // an armour piece her book holds no protections for comes back to be read again, held or not; jewellery has none to read
        Assert.Equal((1, 0), ResupplyRun.BankTouchDue(plan, [next with { Flags = null }, spare with { Flags = null }, stranger], new HashSet<uint>()));
    }
}
