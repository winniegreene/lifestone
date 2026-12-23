using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Quests;
using static Lifestone.Client.Tests.Session.Autopilot.Instructions.InstructionKindsTests;

namespace Lifestone.Client.Tests.Session.Autopilot.Instructions;

/// <summary>
/// The retrieve and discard kinds (docs/instructions.md section 3; docs/session.md section 117, "Retrieve and discard"): the binders' table over their one argument, and the order's check at its ask by name over villa
/// 1423's chests (<see cref="VillaFacts.HouseAt"/>), this session's views and an earlier session's. The Pyreal Mote (6353) is the Atlan wand's material, as <c>StorageQuestMaterialsTests</c> reads it.
/// </summary>
public sealed class StorageKindTests
{
    private const uint Mote = 6353;

    [Theory]
    [InlineData("""{"do":"retrieve","items":"0x80001234"}""", "retrieve 0x80001234")]
    [InlineData("""{"do":"retrieve","items":"0x80001234,0x80005678"}""", "retrieve 0x80001234,0x80005678")]
    [InlineData("""{"do":"retrieve","items":"0x1234, 0X80005678"}""", "retrieve 0x00001234,0x80005678")] // a space after the comma and a capital X read; the line writes eight hex digits
    [InlineData("""{"do":"discard","items":"0x80001234,0x80005678"}""", "discard 0x80001234,0x80005678")]
    public void The_pieces_bind_to_one_word_of_hex_guids(string item, string line)
    {
        var element = Json(item);
        var bound = InstructionKinds.Find(element.GetProperty("do").GetString()!)!.Bind(element);
        Assert.Null(bound.Refusal);
        Assert.Equal(line, bound.Line);
    }

    [Theory]
    [InlineData("""{"do":"retrieve"}""", "needs items")]
    [InlineData("""{"do":"retrieve","items":""}""", "a non-empty string")]
    [InlineData("""{"do":"retrieve","items":7}""", "a non-empty string")]
    [InlineData("""{"do":"retrieve","items":"80001234"}""", "'80001234' is not a guid")]
    [InlineData("""{"do":"retrieve","items":"0x"}""", "'0x' is not a guid")]
    [InlineData("""{"do":"retrieve","items":"0x0"}""", "'0x0' is not a guid")]
    [InlineData("""{"do":"discard","items":"0x80001234,"}""", "'' is not a guid")]
    [InlineData("""{"do":"discard","items":"0x8000123G"}""", "'0x8000123G' is not a guid")]
    [InlineData("""{"do":"discard","items":"0x180001234"}""", "'0x180001234' is not a guid")]
    [InlineData("""{"do":"discard","items":"0x80001234,0x80001234"}""", "0x80001234 is named twice")]
    [InlineData("""{"do":"discard","items":"0x80001234","pin":"yes"}""", "'pin' is no argument of discard; it takes items")]
    public void A_line_that_does_not_read_is_bad_args_by_name(string item, string detail)
    {
        var element = Json(item);
        var bound = InstructionKinds.Find(element.GetProperty("do").GetString()!)!.Bind(element);
        RefusedAs(bound, "bad-args");
        Assert.Contains(detail, bound.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_chest_holds_26_items_so_an_order_names_at_most_26()
    {
        var all = Enumerable.Range(1, VillaFacts.ChestItems + 1).Select(i => 0x80001000u + (uint)i).ToList();
        Assert.Equal(VillaFacts.ChestItems, StorageOrderRule.ParseItems(StorageOrderRule.ItemsText(all.Take(VillaFacts.ChestItems)), out _)!.Count);
        Assert.Null(StorageOrderRule.ParseItems(StorageOrderRule.ItemsText(all), out var fault));
        Assert.Equal("items names 27 pieces; at most 26 (a chest's item slots)", fault);

        var kind = InstructionKinds.Find("retrieve")!;
        Assert.Equal("it takes the pieces as one word: hex guids joined by commas (0x80001234,0x80005678)", kind.LineRefusal!(["0x80001234", "0x80005678"])!.Detail); // the chat line: one word
        Assert.Null(kind.LineRefusal!(["0x80001234,0x80005678"]));
    }

    private static readonly VillaHouse House = VillaFacts.HouseAt(0xCB640127)!;

    private const uint Ring = 0x80003001, Sword = 0x80003002, Stored = 0x80003003, Bot = 0x0BA00005, Unknown = 0x80009999, Held = 0x80003004, HeldMote = 0x80003005;

    private static VillaChestMemory Memory()
    {
        var memory = new VillaChestMemory();
        memory.Saw(House.Chests[0].Guid, [new ChestThing(Ring, 3_000_000, "Ring", 1), new ChestThing(Stored, Mote, "Pyreal Mote", 2)]);
        memory.Recall(House.Chests[1].Guid, new ChestView(new DateTimeOffset(2026, 11, 23, 20, 0, 0, TimeSpan.Zero), [new ChestThing(Sword, 3_000_001, "Sword", 1)])); // an earlier session's view
        return memory;
    }

    private static StorageOrderVerdict Judge(bool discard, uint[] guids, HouseOwnership status = HouseOwnership.Owned, VillaHouse? house = null) =>
        StorageOrderRule.Judge(
            discard,
            guids,
            status,
            status == HouseOwnership.Owned ? house ?? House : null,
            Memory(),
            g => g == Bot ? "Gold Ring" : null,
            g => g switch
            {
                Held => new ChestThing(Held, 3_000_002, "Bracelet", 1), // what she holds: a take before a cut took it, or a piece she carries
                HeldMote => new ChestThing(HeldMote, Mote, "Pyreal Mote", 1),
                HeldPinned => new ChestThing(HeldPinned, 3_000_003, "Amuli Coat", 1),
                _ => null,
            },
            () => QuestMaterials.Of([QuestCatalog.Get("atlan-wand")]),
            g => g == HeldPinned);

    private const uint HeldPinned = 0x80003006;

    /// <summary>
    /// A discard whose every piece she carries reads no house: it runs with the house status unread or no villa owned, each piece held, and its words say she drops them where she stands; a pinned piece she carries is
    /// refused naming the unpin; with no villa, a piece she does not hold is not-held; a quest material she carries is refused as ever, and the bot's piece is his.
    /// </summary>
    [Fact]
    public void A_discard_of_pieces_she_carries_needs_no_villa_and_refuses_a_pinned_piece_and_one_not_held_by_name()
    {
        (string Case, StorageOrderVerdict Verdict, StorageOrderAnswer Answer, string Token, string Detail)[] table =
        [
            ("carried, no villa", Judge(true, [Held], HouseOwnership.None), StorageOrderAnswer.Run, "run", "1 piece(s) she carries, to drop where she stands: 0x80003004 'Bracelet' in her packs already"),
            ("carried, the house status unread", Judge(true, [Held], HouseOwnership.Unknown), StorageOrderAnswer.Run, "run", "she carries, to drop where she stands"),
            ("carried, a house whose walk is not established", Judge(true, [Held], house: VillaFacts.HouseAt(0x038B011F)), StorageOrderAnswer.Run, "run", "she carries"),
            ("a pinned piece she carries", Judge(true, [Held, HeldPinned], HouseOwnership.None), StorageOrderAnswer.Refuse, "pinned", "0x80003006 'Amuli Coat' is pinned: send its unpin first (/unpin 0x80003006"),
            ("a piece she does not hold, no villa", Judge(true, [Held, Unknown], HouseOwnership.None), StorageOrderAnswer.Refuse, "not-held", "0x80009999 is not in her packs, and the account owns no villa to take it from"),
            ("a piece she does not hold, the house status unread", Judge(true, [Held, Unknown], HouseOwnership.Unknown), StorageOrderAnswer.Hold, "status-unread", "the house status is unread"),
            ("a quest material she carries, no villa", Judge(true, [HeldMote], HouseOwnership.None), StorageOrderAnswer.Refuse, "quest-material", "is a quest material"),
            ("the bot's piece, no villa", Judge(true, [Held, Bot], HouseOwnership.None), StorageOrderAnswer.Refuse, "koji-holds", "his own drop order discards it"),
            ("a retrieve of a pinned piece she holds", Judge(false, [HeldPinned]), StorageOrderAnswer.Run, "run", "to take from house 1423"), // a pin limits a discard only
            ("a mixed discard reads the house", Judge(true, [Held, Ring], house: VillaFacts.HouseAt(0x038B011F)), StorageOrderAnswer.Refuse, "walk-missing", "is not established"),
        ];
        foreach (var row in table)
        {
            Assert.True(row.Verdict.Answer == row.Answer && row.Verdict.Token == row.Token && row.Verdict.Detail.Contains(row.Detail, StringComparison.Ordinal), $"{row.Case}: {row.Verdict.Answer} {row.Verdict.Token}: {row.Verdict.Detail}");
        }

        Assert.Equal([(Held, true), (Ring, false)], Judge(true, [Held, Ring]).Pieces.Select(p => (p.Guid, p.Held))); // a mixed discard: each piece routed by where it is
    }

    [Fact]
    public void The_check_finds_each_piece_in_this_sessions_view_or_an_earlier_sessions_and_refuses_by_name()
    {
        var run = Judge(false, [Ring, Sword]);
        Assert.Equal((StorageOrderAnswer.Run, StorageOrderRule.RunToken), (run.Answer, run.Token));
        Assert.Equal([(Ring, House.Chests[0].Guid, false), (Sword, House.Chests[1].Guid, true)], run.Pieces.Select(p => (p.Guid, p.Chest, p.Earlier)));
        Assert.Contains("0x80003002 'Sword' in the chest 0x70389001 (an earlier session's view)", run.Detail, StringComparison.Ordinal);
        Assert.Equal([true, false], Judge(false, [Held, Ring]).Pieces.Select(p => p.Held)); // the take opens no chest for a piece she holds

        (string Case, StorageOrderVerdict Verdict, StorageOrderAnswer Answer, string Token, string Detail)[] table =
        [
            ("the house status unread", Judge(false, [Ring], HouseOwnership.Unknown), StorageOrderAnswer.Hold, "status-unread", "the house status is unread"),
            ("no house", Judge(false, [Ring], HouseOwnership.None), StorageOrderAnswer.Refuse, "no-villa", "the account owns no villa"),
            ("a house whose portal walk is not established", Judge(false, [Ring], house: VillaFacts.HouseAt(0x038B011F)), StorageOrderAnswer.Refuse, "walk-missing", "is not established"),
            ("a guid no view lists", Judge(true, [Ring, Unknown]), StorageOrderAnswer.Refuse, "not-in-storage", "0x80009999 is in no chest of house 1423"),
            ("a retrieve of the bot's piece", Judge(false, [Bot]), StorageOrderAnswer.Refuse, "not-built", "TODO(m7-retrieve-koji): 0x0BA00005 'Gold Ring' is held by the buff bot"),
            ("a discard of the bot's piece", Judge(true, [Ring, Bot]), StorageOrderAnswer.Refuse, "koji-holds", "his own drop order discards it"),
            ("a discard of a quest material", Judge(true, [Stored]), StorageOrderAnswer.Refuse, "quest-material", "0x80003003 'Pyreal Mote' is a quest material (the quest atlan-wand uses it)"),
            ("a retrieve of a quest material", Judge(false, [Stored]), StorageOrderAnswer.Run, "run", "0x80003003 'Pyreal Mote' in the chest 0x70389000"),
            ("a piece she holds already (a take before a cut)", Judge(true, [Held, Ring]), StorageOrderAnswer.Run, "run", "0x80003004 'Bracelet' in her packs already; 0x80003001 'Ring' in the chest 0x70389000"),
            ("a discard of a quest material she holds", Judge(true, [HeldMote]), StorageOrderAnswer.Refuse, "quest-material", "0x80003005 'Pyreal Mote' is a quest material"),
        ];
        foreach (var row in table)
        {
            Assert.True(row.Verdict.Answer == row.Answer && row.Verdict.Token == row.Token && row.Verdict.Detail.Contains(row.Detail, StringComparison.Ordinal), $"{row.Case}: {row.Verdict.Answer} {row.Verdict.Token}: {row.Verdict.Detail}");
        }
    }

    [Fact]
    public void The_storage_trips_spec_carries_the_orders_pieces_to_its_station()
    {
        var spec = VillaStations.Spec(VillaStep.Storage, items: [], take: [Ring, Sword]);
        Assert.Equal("80003001,80003002", spec.Arguments[VillaStations.TakeArgument]);
        var station = Assert.IsType<StorageTripStation>(VillaStations.Create(spec));
        Assert.Equal([Ring, Sword], station.Take);
        Assert.Empty(station.Items);
        Assert.False(VillaStations.Spec(VillaStep.Storage, items: []).Arguments.ContainsKey(VillaStations.TakeArgument)); // her own storage trip names none
    }
}
