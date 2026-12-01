using Lifestone.Client.Tests.Session;
using Lifestone.Tests.Shared.Net;
using Lifestone.Net.Diagnostics;
using Lifestone.Client.Session.Tools;
using Lifestone.Client.Session.Bus;
using Lifestone.Client.Session;
using System.Collections.Immutable;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Tests.Session.Fighter;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>
/// The owner's armour rule on her side of the bank and the villa (docs/autopilot-rules.md, "Gear and supplies"): one view of the cantrip armour she owns, in her packs, with the bot and in the villa's chests
/// (<see cref="ArmourStore.View(GameState, IEnumerable{BankedPiece}, VillaArmourBook, Func{uint, string?}, out int)"/>); the bank takes the cantrip armour she keeps while she wears a robe, never a piece of the set she is putting on
/// (<see cref="BankBook.Deposits"/>); the set's pieces with the bot are asked back (<see cref="BankBook.AskBacks"/>); and each move has its plain sentence (<see cref="AutopilotPlain.ArmourStory"/>).
/// </summary>
public sealed class ArmourStoreTests
{
    private const uint MajorFocus = 2574, MinorFocus = 2581, MajorQuickness = 2575, MajorEndurance = 2573; // ACE's ids: the cantrip extract's rows (CantripRows); a kept piece needs a Major or better (the owner, 2026-11-28)
    private const uint Robe = 0x8C0F0001, Breastplate = 0x8C0F0002, Plain = 0x8C0F0003, Unread = 0x8C0F0004, Leggings = 0x8C0F0005;
    private const uint Chest = 0x400, Legs = 0x300;
    private const uint Chest1 = 0x70389000, Chest2 = 0x70389001;

    private static string? Name(uint id) => id switch
    {
        MajorFocus => "Major Focus",
        MinorFocus => "Minor Focus",
        MajorQuickness => "Major Quickness",
        MajorEndurance => "Major Endurance",
        _ => null,
    };

    /// <summary>A rig with the Pathwarden Robe worn (or not) and armour pieces in her pack, each with its coverage, appraised with the spells given (null: not appraised).</summary>
    private static WorldActionRig Rig(bool robe, params (uint Guid, string Name, uint Coverage, uint[]? Spells)[] pack)
    {
        var r = new WorldActionRig();
        var all = pack.ToList();
        if (robe)
        {
            all.Add((Robe, "Pathwarden Robe", 0x17F00, []));
        }

        foreach (var p in all)
        {
            var o = LootRulesTests.Item(0x2, 1500, 400, p.Guid, p.Name, 9200);
            r.H.R.Reducer.OnCreateObject(r.H.R.Context, o.Created with { Weenie = o.Created.Weenie with { Header = o.Created.Weenie.Header | WeenieHeaderFlags.Container | WeenieHeaderFlags.Priority | WeenieHeaderFlags.ValidLocations, ContainerId = WorldActionRig.Player, Priority = p.Coverage, ValidLocations = p.Coverage } }, isUpdate: false);
        }

        r.H.Describe(new PlayerDescriptionMsg
        {
            Inventory = [.. pack.Select(p => new ContentDesc(p.Guid, 0))],
            Equipped = robe ? [new EquippedDesc(Robe, 0x7F00, 0x17F00)] : [],
        });
        foreach (var p in pack.Where(p => p.Spells is not null))
        {
            r.H.State.Appraisals.Add(KeepAsideRuleTests.Answer(p.Guid, null, p.Spells!), 0);
        }

        return r;
    }

    private static BankedPiece Banked(int number, string name, uint coverage, BankedKind kind = BankedKind.Armour) =>
        new(number, name, 9200, kind, 0x2, coverage, coverage, 400, ImmutableDictionary<uint, int>.Empty, ImmutableDictionary<uint, uint>.Empty, [MajorFocus]);

    [Fact]
    public void One_view_merges_her_pack_the_bots_bank_and_the_villas_chests()
    {
        var r = Rig(true, (Breastplate, "Breastplate", Chest, [MajorFocus]), (Plain, "Plain Leggings", Legs, []), (Unread, "Unread Girth", 0x800, null));
        var state = r.H.State;
        var bank = new[] { Banked(3, "Banked Leggings", Legs), Banked(4, "Banked Necklace", 0, BankedKind.Great) };
        var villa = new VillaArmourBook();
        var chests = VillaChestMemory.For(state);
        chests.Saw(Chest1, [new ChestThing(0x8C0F0101, 9200, "Villa Helm", 1)]);
        chests.Saw(Chest2, []);
        villa.Stored(Chest1, new GearCandidate(0x8C0F0101, "Villa Helm", 0x2, 0x4000, 0x4000, 400, KeepAsideRuleTests.Appraised(0x8C0F0101, null, MajorFocus)));
        villa.Stored(Chest2, new GearCandidate(0x8C0F0102, "Gone Boots", 0x2, 0x10000, 0x10000, 400, KeepAsideRuleTests.Appraised(0x8C0F0102, null, MajorFocus))); // no longer listed in its chest: left out

        var view = ArmourStore.View(state, bank, villa, Name, out var unread);

        Assert.Equal(
            [("Breastplate", ArmourPlace.Pack), ("Banked Leggings", ArmourPlace.Koji), ("Villa Helm", ArmourPlace.Villa)],
            view.Select(v => (v.Piece.Name, v.Place)));
        Assert.Equal(1, unread); // the girth with no appraisal: counted, never judged on a guess
        Assert.Equal(3, view[1].BankNumber);
        Assert.Equal(Chest1, view[2].Chest);
        Assert.DoesNotContain(view, v => v.Guid == Robe); // what she wears is the search's, not the view's
    }

    [Fact]
    public void While_she_wears_a_robe_a_minor_cantrip_piece_is_no_set_armour_for_the_bank_and_a_piece_of_the_set_she_is_putting_on_is_never_banked()
    {
        // the owner, 2026-11-28: no Minor cantrip is kept, so a Minor-only piece is no cantrip armour saved for a set (the sale's, not the bank's)
        var r = Rig(true, (Breastplate, "Breastplate", Chest, [MinorFocus]), (Leggings, "Leggings", Legs, [MinorFocus]), (Plain, "Plain Girth", 0x800, []));
        var state = r.H.State;
        var lines = new List<string>();
        Assert.Empty(BankBook.Deposits(state, Name, lines.Add));

        var memory = ArmourSetMemory.For(state);
        memory.Plan = new ArmourSetPlan(ArmourSetKind.Fetch, [new OwnedArmour(new GearCandidate(Leggings, "Leggings", 0x2, Legs, Legs, 400, null), ArmourPlace.Pack)], [], 1, "a test's set");
        Assert.Empty(BankBook.Deposits(state, Name, lines.Add));
        Assert.Contains(lines, l => l.Contains("'Leggings'", StringComparison.Ordinal) && l.Contains("a piece of the armour set she is putting on: not banked", StringComparison.Ordinal));
    }

    /// <summary>
    /// The owner, 2026-11-29: out of the robe at three great lines. While she wears a robe and her cantrip armour lights three great cantrip lines (Focus, Quickness, Endurance), the sale keeps the best plain piece of each shape over
    /// the parts that armour leaves open; out of the robe, or with two lines, a plain piece stays plain loot. A plain piece over a part a great piece covers is never kept as a filler.
    /// </summary>
    [Theory]
    [InlineData(true, 3, true)]
    [InlineData(false, 3, false)]
    [InlineData(true, 2, false)]
    public void A_filler_is_kept_from_the_sale_only_under_the_robe_with_three_great_lines_owned(bool robe, int lines, bool kept)
    {
        const uint Hands = 0x8000, Head = 0x4000, PlainGloves = 0x8C0F0010, PlainChest = 0x8C0F0011, Helm = 0x8C0F0012;
        var r = Rig(
            robe,
            (Breastplate, "Breastplate", Chest, [MajorFocus]),
            (Leggings, "Leggings", Legs, [MajorQuickness]),
            (Helm, "Helm", Head, lines >= 3 ? [MajorEndurance] : []),
            (PlainGloves, "Plain Gloves", Hands, []),
            (PlainChest, "Plain Shirt", Chest, []));
        var state = r.H.State;
        var saves = ArmourStore.Saves(state, Name, () => (new SelfEquipJudge([], 0x10, Name, [0x4]).Context(new QualitiesSkills(state.Self.Qualities)), WearTerms.Default));
        Assert.Equal(kept, saves(PlainGloves) is not null);
        Assert.Null(saves(PlainChest));
        if (kept)
        {
            Assert.Contains("saved to fill a set out of the robe: her cantrip armour lights 3 great cantrip lines", saves(PlainGloves), StringComparison.Ordinal);
        }
    }

    private static Func<(GearContext Context, WearTerms Terms)> Scorer(GameState state) => () => (new SelfEquipJudge([], 0x10, Name, [0x4]).Context(new QualitiesSkills(state.Self.Qualities)), WearTerms.Default);

    private static BankedPiece BankedFiller(int number, string name, uint coverage) =>
        new(number, name, 9200, BankedKind.Filler, 0x2, coverage, coverage, 400, ImmutableDictionary<uint, int>.Empty, ImmutableDictionary<uint, uint>.Empty, []);

    /// <summary>
    /// The owner, 2026-11-30: she need not carry fillers. A filler the sale keeps (under the robe, her cantrip armour lighting three great lines) goes to the bank as <see cref="BankedKind.Filler"/>; a filler the sale does not
    /// keep (two lines, or out of the robe) stays plain loot. Her great pieces she does not wear are banked as before (spares, the rig's Majors being useful great pieces).
    /// </summary>
    [Theory]
    [InlineData(true, 3, new[] { "Breastplate:Spare", "Helm:Spare", "Leggings:Spare", "Plain Gloves:Filler" })]
    [InlineData(true, 2, new[] { "Breastplate:Spare", "Leggings:Spare" })]
    [InlineData(false, 3, new[] { "Breastplate:Spare", "Helm:Spare", "Leggings:Spare" })]
    public void A_filler_the_sale_keeps_is_banked_beside_her_cantrip_armour(bool robe, int lines, string[] banked)
    {
        const uint Hands = 0x8000, Head = 0x4000, PlainGloves = 0x8C0F0010, Helm = 0x8C0F0012;
        var r = Rig(
            robe,
            (Breastplate, "Breastplate", Chest, [MajorFocus]),
            (Leggings, "Leggings", Legs, [MajorQuickness]),
            (Helm, "Helm", Head, lines >= 3 ? [MajorEndurance] : []),
            (PlainGloves, "Plain Gloves", Hands, []));
        var state = r.H.State;
        var deposits = BankBook.Deposits(state, Name, _ => { }, ArmourStore.FillerKeeps(state, Name, Scorer(state), []));
        var names = new Dictionary<uint, string> { [Breastplate] = "Breastplate", [Leggings] = "Leggings", [Helm] = "Helm", [PlainGloves] = "Plain Gloves" };
        Assert.Equal(banked, deposits.Select(d => names[d.Guid] + ":" + d.Kind).Order(StringComparer.Ordinal));
        Assert.All(deposits.Where(d => d.Kind == BankedKind.Filler), d => Assert.Contains("a filler she keeps for a set out of the robe (saved to fill a set out of the robe", d.Why, StringComparison.Ordinal));
    }

    /// <summary>
    /// The owner, 2026-11-30: she keeps nothing carelessly. A banked filler the sale's keep still holds stays with the bot; one it no longer holds (a better plain piece of its shape, a great piece now over its part, or she is
    /// out of the robe) is asked back, and the sale takes it as plain loot.
    /// </summary>
    [Theory]
    [InlineData("kept", null)]
    [InlineData("better", "a filler no longer kept: not the best of its ClothingPriority")]
    [InlineData("major", "a filler no longer kept: not the best of its ClothingPriority")]
    [InlineData("robe-off", "a filler no longer kept: she is out of the robe")]
    public void A_banked_filler_the_sale_no_longer_keeps_is_asked_back(string change, string? why)
    {
        const uint Hands = 0x8000, Head = 0x4000, Helm = 0x8C0F0012, Gloves = 0x8C0F0013;
        var pack = new List<(uint, string, uint, uint[]?)> { (Breastplate, "Breastplate", Chest, [MajorFocus]), (Leggings, "Leggings", Legs, [MajorQuickness]), (Helm, "Helm", Head, [MajorEndurance]) };
        if (change == "better")
        {
            pack.Add((Gloves, "Minor Gloves", Hands, [MinorFocus]));
        }
        else if (change == "major")
        {
            pack.Add((Gloves, "Major Gauntlets", Hands, [MajorFocus]));
        }

        var r = Rig(change != "robe-off", [.. pack]);
        var state = r.H.State;
        var book = new BankBook();
        book.Add(BankedFiller(7, "Banked Gloves", Hands));
        // "better": the keep's own ranking (ArmourSetRule.FillersFrom) with a worth that puts her pack's gloves over the banked ones, as the wear pick's score would for a better piece
        var keep = change == "better"
            ? ArmourSetRule.FillersFrom(ArmourStore.View(state, book.Pieces, new VillaArmourBook(), Name, out _, fillers: true), Name, CantripJudge.Of(state), p => p.Place == ArmourPlace.Pack ? 2 : 1).ToDictionary(x => x.Piece.Guid, x => x.Why).GetValueOrDefault
            : ArmourStore.FillerKeeps(state, Name, Scorer(state), book.Pieces);
        var back = book.AskBacks(state, keep);
        if (why is null)
        {
            Assert.Empty(back);
            return;
        }

        var asked = Assert.Single(back);
        Assert.Equal(7, asked.Piece.Number);
        Assert.StartsWith(why, asked.Why, StringComparison.Ordinal);
    }

    /// <summary>A banked filler joins the set search as a filler with the bot, and a set that names it fetches it back (the owner, 2026-11-30).</summary>
    [Fact]
    public void A_banked_filler_is_a_filler_of_the_set_search_and_a_set_fetches_it_back()
    {
        var r = Rig(true);
        var state = r.H.State;
        var book = new BankBook();
        book.Add(BankedFiller(8, "Banked Gloves", 0x8000));
        var owned = Assert.Single(ArmourStore.View(state, book.Pieces, new VillaArmourBook(), Name, out _, fillers: true));
        Assert.True(owned.Filler);
        Assert.Equal((ArmourPlace.Koji, 8), (owned.Place, owned.BankNumber));

        ArmourSetMemory.For(state).Plan = new ArmourSetPlan(ArmourSetKind.Fetch, [owned], [], 1, "a test's set");
        var back = Assert.Single(book.AskBacks(state));
        Assert.Equal(8, back.Piece.Number);
        Assert.Contains("full armour set", back.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void The_sets_pieces_with_the_bot_are_asked_back()
    {
        var r = Rig(true);
        var state = r.H.State;
        var book = new BankBook();
        var leggings = Banked(4, "Banked Leggings", Legs);
        book.Add(leggings);
        book.Add(Banked(5, "Banked Sleeves", 0x3000));
        Assert.Empty(book.AskBacks(state)); // saved for a set: never asked back on its own

        ArmourSetMemory.For(state).Plan = new ArmourSetPlan(ArmourSetKind.Fetch, [new OwnedArmour(leggings.Candidate(), ArmourPlace.Koji, BankNumber: 4)], [], 1, "a test's set");
        var back = Assert.Single(book.AskBacks(state));
        Assert.Equal(4, back.Piece.Number);
        Assert.Contains("full armour set", back.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_move_of_the_armour_rule_has_a_plain_sentence_with_the_why_first()
    {
        foreach (var kind in Enum.GetValues<ArmourStoreEventKind>())
        {
            var text = AutopilotPlain.ArmourStory(new ArmourStoreEvent(kind, 3));
            Assert.Null(AutopilotPlain.Jargon(text));
            Assert.DoesNotContain("Not explained yet", text, StringComparison.Ordinal);
        }

        Assert.Equal($"Saving armour for a full set of cantrip armour: left 3 pieces with {BuffBotWire.Name} rather than carry them.", AutopilotPlain.ArmourStory(new ArmourStoreEvent(ArmourStoreEventKind.Banked, 3)));
        Assert.Equal("Her cantrip armour serves her better than the robe: put on the full set of 7 pieces.", AutopilotPlain.ArmourStory(new ArmourStoreEvent(ArmourStoreEventKind.SetWorn, 7)));
        var dark = AutopilotPlain.ArmourStory(new ArmourStoreEvent(ArmourStoreEventKind.SetWorn, 7, Dark: 2));
        Assert.Null(AutopilotPlain.Jargon(dark));
        Assert.Equal("Her cantrip armour serves her better than the robe: put on the full set of 7 pieces, 2 pieces of it waiting on her Arcane Lore to light.", dark);
    }

    [Fact]
    public void The_memory_hands_each_event_once_and_drops_a_count_of_none()
    {
        var memory = new WorldActionRig().H.State is { } state ? ArmourSetMemory.For(state) : null!;
        memory.Note(ArmourStoreEventKind.Stored, 0);
        memory.Note(ArmourStoreEventKind.Stored, 2);
        Assert.Equal([new ArmourStoreEvent(ArmourStoreEventKind.Stored, 2)], memory.TakeEvents());
        Assert.Empty(memory.TakeEvents());
    }

    /// <summary>
    /// Try 5 r1 (<c>cache/m6/sprint/run-fresh-r1/step3-levelup.log</c>, 2026-11-26 11:05:56 UTC): the bot's stop asked a set piece back and swapped 12 ms later, before the piece was read in her pack, and the swap was refused
    /// armour-set-piece-away. The stop now waits until no piece of the set is away from her (<see cref="ArmourSetSwap.AwayFromBot"/>), bounded by <see cref="BuffBotStation.SetArrivalSeconds"/>: a piece is away until an item of its
    /// name, coverage and type is in her packs.
    /// </summary>
    [Fact]
    public void A_set_piece_given_back_is_away_until_it_is_read_in_her_pack()
    {
        var piece = new OwnedArmour(Banked(25, "Breastplate", Chest).Candidate(), ArmourPlace.Koji, BankNumber: 25);
        var before = Rig(robe: true);
        Assert.Equal([piece], ArmourSetSwap.AwayFromBot(before.H.State, [piece]));

        var after = Rig(robe: true, (Breastplate, "Breastplate", Chest, [MajorFocus]));
        Assert.Empty(ArmourSetSwap.AwayFromBot(after.H.State, [piece]));
        Assert.Equal(Breastplate, ArmourSetSwap.FetchedGuid(after.H.State, piece));
    }

    /// <summary>
    /// Try 5 (<c>cache/m6/sprint/run-fresh/one-window.log</c>, 2026-11-26 08:37:25 UTC): the plan of 07:02 named Leather Vest 0x8000513F worn, which a later equip pass had replaced with another vest, and every swap since was refused
    /// on it. A piece the plan has on her or in her packs that is gone marks the plan stale (<see cref="ArmourSwapResult.Stale"/>), and its callers drop it; a piece away with the bot does not.
    /// </summary>
    [Fact]
    public void A_plan_whose_worn_piece_is_gone_is_stale_and_one_waiting_on_the_bot_is_not()
    {
        var r = Rig(robe: true);
        var view = new SessionView(r.H);
        var gone = new ArmourSetPlan(ArmourSetKind.Wear, [new OwnedArmour(new GearCandidate(Leggings, "Leggings", 0x2, Legs, Legs, 400, null), ArmourPlace.Worn)], [], 1, "a test's set");
        var stale = new ArmourSwapResult();
        Assert.Empty(ArmourSetSwap.Run(view, gone, _ => { }, _ => string.Empty, stale).ToList());
        Assert.True(stale.Stale);
        Assert.StartsWith("armour-set-piece-away: 'Leggings' 0x8C0F0005 worn is not on her or in her packs; the plan is older than what she wears", stale.Why, StringComparison.Ordinal);

        var atBot = new ArmourSetPlan(ArmourSetKind.Fetch, [new OwnedArmour(Banked(4, "Leggings", Legs).Candidate(), ArmourPlace.Koji, BankNumber: 4)], [], 1, "a test's set");
        var waiting = new ArmourSwapResult();
        Assert.Empty(ArmourSetSwap.Run(view, atBot, _ => { }, _ => string.Empty, waiting).ToList());
        Assert.False(waiting.Stale);
    }

    private sealed class SessionView(ActionHarness h) : IGameSessionView
    {
        public GameState State => h.State;

        public IEventBus Events => h.R.Bus;

        public IActionApi Actions => h.Api;

        public PlayerTools Tools => null!;

        public SessionClock Clock => h.R.Clock;

        public ActionLog ActionLog => h.ActionLog;

        public LinkStats Link => default;
    }
}
