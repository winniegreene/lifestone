using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.Tests;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using Xunit;
using Xunit.Abstractions;
using S = Lifestone.Client.Tests.Session.Quartermaster.OutfitSearchTests;

namespace Lifestone.Client.Tests.Session.Quartermaster;

/// <summary>
/// The sale asks the outfit score (docs/rating.md section 14, "The sale asks the score"): a piece the gear keep holds as worn, next ground or growth is never sold, whatever <c>--gear-keep</c>'s mode, and a Minor cantrip or a ward is
/// a line like any other. Table tests that draw nothing: the outfit search's stand-in sheet and grounds (<see cref="OutfitSearchTests"/>), the sale's hand-made context (<see cref="SaleVerdictTests.Trip"/>). The spell ids are the
/// world table's extract (<see cref="Lifestone.Data.Magic.AceCantripStatMods"/>).
/// </summary>
public sealed class SaleAsksOutfitTests(ITestOutputHelper output)
{
    /// <summary>Minor Frost Ward: (0x5008, 68) x0.9 in the extract.</summary>
    private const uint MinorFrostWard = 2619;

    private const uint Jewelry = 0x8;

    private static OutfitProfile Now() => new("now", "melee", "the Melee Grounds", new OutfitTerms(GearJudgeMode.On, "melee", S.SheetOf, S.Melee), null);

    private static OutfitProfile Next() => new("next 1", "caster", "the Caster Grounds", new OutfitTerms(GearJudgeMode.On, "caster", S.SheetOf, S.Caster), null);

    /// <summary>The keep of a visit as the town visit makes it on master: the search, then the keep in report (<c>--gear-keep</c>'s default).</summary>
    private GearKeepPlan ReportKeep(IReadOnlyList<OwnedArmour> owned) => KeepOf(owned, report: true);

    /// <summary>The keep of a visit: the search, then the keep, in report or acting.</summary>
    private GearKeepPlan KeepOf(IReadOnlyList<OwnedArmour> owned, bool report)
    {
        var worn = owned.Where(p => p.Place == ArmourPlace.Worn).Select(p => S.AsWorn(p, p.Piece.ValidLocations)).ToList();
        var job = OutfitSearch.Prepare(owned, worn, S.Context(), S.Terms(), [Now(), Next()], TimeProvider.System);
        job.RunExact();
        var search = job.Finish(report);
        var keep = GearKeep.Build(search, owned, worn, S.Context(), _ => null, [], report)!;
        foreach (var line in search.Lines.Concat(keep.Lines))
        {
            output.WriteLine(line);
        }

        return keep;
    }

    [Fact]
    public void A_minor_and_a_ward_the_outfit_search_picks_are_held_and_the_sale_keeps_them_while_the_keep_reports()
    {
        var necklace = S.Jewel("Necklace", S.Neck, spells: S.MinorWar);
        var ring = S.Jewel("Ring", S.Fingers, spells: MinorFrostWard);
        var keep = ReportKeep([S.Robe(), necklace, ring]);

        // the keep treats both as ordinary lines: the Minor War Magic shortens every kill; the ward, lit and on a tie here, takes her empty finger (a free place asks no margin) and cuts the caster ground's cold bolts
        Assert.Equal((true, GearKeepReason.Worn), (keep.Of(necklace.Guid)!.Held, keep.Of(necklace.Guid)!.Reason));
        Assert.Equal((true, GearKeepReason.Worn), (keep.Of(ring.Guid)!.Held, keep.Of(ring.Guid)!.Reason));
        Assert.True(keep.Report);

        // the sale of before sells both: a Minor and a ward keep nothing by the cantrip judge
        var trip = new SaleVerdictTests.Trip();
        trip.Appraisals[necklace.Guid] = necklace.Piece.Appraisal!;
        trip.Appraisals[ring.Guid] = ring.Piece.Appraisal!;
        var necklaceItem = SaleVerdictTests.Item(necklace.Guid, 9301, "Necklace", Jewelry, 2_500);
        var ringItem = SaleVerdictTests.Item(ring.Guid, 9302, "Ring", Jewelry, 2_500);
        Assert.Equal(("gear-loot", PackAction.Sell), Answer(necklaceItem, trip.Book));
        Assert.Equal(("gear-loot", PackAction.Sell), Answer(ringItem, trip.Book));

        // the sale that asks the keep keeps both, with the keep's reason, and the keep's sell side stays report
        var memory = new GearKeepMemory { Plan = keep };
        var asks = trip.Book with { OutfitHolds = memory.OutfitHold };
        Assert.Equal((SaleVerdict.OutfitHeldRule, PackAction.Keep), Answer(necklaceItem, asks));
        Assert.Equal((SaleVerdict.OutfitHeldRule, PackAction.Keep), Answer(ringItem, asks));
        Assert.StartsWith("kept: the outfit score wears it for the Melee Grounds (worth ", SaleVerdict.Of(necklace.Guid, necklaceItem, false, asks).Detail, StringComparison.Ordinal);
        Assert.StartsWith("kept: the outfit score wears it for the Melee Grounds (worth ", SaleVerdict.Of(ring.Guid, ringItem, false, asks).Detail, StringComparison.Ordinal);
        Assert.False(memory.Acts(GearJudgeMode.Report));

        // a piece the keep let go is sold again, and a piece the keep never judged goes on to the rows of before
        memory.Released.Add(ring.Guid);
        Assert.Equal(("gear-loot", PackAction.Sell), Answer(ringItem, asks));
        Assert.Equal(("gear-loot", PackAction.Sell), Answer(SaleVerdictTests.Item(0x8000F001, 9303, "Other Ring", Jewelry, 2_500), asks));
    }

    [Fact]
    public void The_sessions_context_asks_the_keep_only_with_the_outfit_search_on_and_a_keep_made()
    {
        var necklace = S.Jewel("Necklace", S.Neck, spells: S.MinorWar);
        var keep = ReportKeep([S.Robe(), necklace]);
        var ground = GroundCatalog.Get("black-spawn-den-aluvian");
        var spells = new Dictionary<uint, Lifestone.Data.Magic.SpellInfo>();

        string? Asked(GameState state) => SaleContext.For(state, ground, null, spells).OutfitHolds(necklace.Guid);

        // the search on (the score on, the keep in report, master's defaults): the keep is asked once a visit has made one
        var on = new GameState();
        OutfitScoreDesk.For(on).Arm(GearJudgeMode.On, NullLogSink.Instance, () => 0, search: GearJudgeMode.On, keep: GearJudgeMode.Report);
        Assert.Null(Asked(on));
        GearKeepMemory.For(on).Plan = keep;
        Assert.StartsWith("kept: the outfit score wears it for the Melee Grounds", Asked(on), StringComparison.Ordinal);

        // the search off: the sale of before, keep or no keep
        var off = new GameState();
        OutfitScoreDesk.For(off).Arm(GearJudgeMode.On, NullLogSink.Instance, () => 0, search: GearJudgeMode.Off);
        GearKeepMemory.For(off).Plan = keep;
        Assert.Null(Asked(off));
    }

    /// <summary>The search weighs no outfit for a role that swings, so a piece he took off a corpse waits for none.</summary>
    [RequiresDatsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_sale_waits_for_the_outfit_search_only_where_the_search_runs(bool swings)
    {
        const uint Boots = 0x8000F010;
        using var data = new DatSetFixture();
        var rig = new WorldActionRig();
        var hands = new HandsServer(rig, Boots - 1);
        var state = rig.H.State;
        state.Policy = swings ? Policies.Swordsman() : Policies.Climber();
        var desk = OutfitScoreDesk.For(state);
        desk.Arm(GearJudgeMode.On, NullLogSink.Instance, () => 0, search: GearJudgeMode.On, keep: GearJudgeMode.On);
        desk.Rating = new RatingDesk(data.Dats, null, string.Empty, NullLogSink.Instance, static (_, _) => Task.CompletedTask, TimeProvider.System);
        Assert.Equal(Boots, hands.Give(new HandItem("Steel Toed Boots", 2605, 0x2, EquipMask.FootWear, 405, ArmorLevel: 80) { Coverage = 0x4000, Value = 900 }));
        rig.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, Boots, new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [28] = 80 } }));
        rig.Tick();

        var why = SaleContext.For(state, GroundCatalog.Get("holtburg-redoubt"), null, new Dictionary<uint, Lifestone.Data.Magic.SpellInfo>()).OutfitUnweighed(Boots);

        Assert.Equal(!swings, why?.StartsWith("kept: no outfit search has weighed it yet this session", StringComparison.Ordinal) ?? false);
    }

    [Fact]
    public void A_piece_no_keep_has_weighed_is_kept_for_the_search_and_sold_once_a_keep_lets_it_go()
    {
        // Dora's run (cache/dora/armour-r2, 2026-12-08 01:31:37 UTC): the town visit's sale sold her Studded Leather Cuirass, Kote, Hood, rings and bracelet by the rules of before at t=26.0, and the outfit search ran at t=80.3
        // over the 8 pieces left. The search now runs before every sale; a piece it did not have is kept for the next search before a sale
        var necklace = S.Jewel("Necklace", S.Neck, spells: S.MinorWar);
        var fresh = SaleVerdictTests.Item(0x8000F002, 9304, "Fresh Ring", Jewelry, 2_500);
        var trip = new SaleVerdictTests.Trip();
        Assert.Equal(("gear-loot", PackAction.Sell), Answer(fresh, trip.Book)); // the sale of before

        var none = new GearKeepMemory();
        var first = trip.Book with { OutfitHolds = none.OutfitHold, OutfitUnweighed = none.Unweighed };
        Assert.Equal(("gear-loot", PackAction.Sell), Answer(fresh, SaleEstimate.BeforeVisit(first)));
        Assert.Equal(PackAction.Keep, SaleVerdict.Of(fresh.Guid, fresh, false, SaleEstimate.BeforeVisit(first with { OrderPinned = _ => true })).Action);
        Assert.Equal(PackAction.Keep, SaleVerdict.Of(fresh.Guid, fresh, false, SaleEstimate.BeforeVisit(first with { OutfitHolds = _ => "next ground" })).Action);
        Assert.Equal((SaleVerdict.OutfitHeldRule, PackAction.Keep), Answer(fresh, first));
        Assert.StartsWith("kept: no outfit search has weighed it yet this session", SaleVerdict.Of(fresh.Guid, fresh, false, first).Detail, StringComparison.Ordinal);

        var memory = new GearKeepMemory { Plan = ReportKeep([S.Robe(), necklace]) };
        var later = trip.Book with { OutfitHolds = memory.OutfitHold, OutfitUnweighed = memory.Unweighed };
        Assert.StartsWith("kept: the outfit search before this sale did not have it", SaleVerdict.Of(fresh.Guid, fresh, false, later).Detail, StringComparison.Ordinal);

        // a piece the keep judged and does not hold goes on to the rows of before, as does one it let go
        var judged = ReportKeep([S.Robe(), necklace, S.Jewel("Plain Ring", S.Fingers)]);
        var plain = judged.Pieces.Single(p => p.Piece.Piece.Name == "Plain Ring");
        Assert.False(plain.Held);
        var after = new GearKeepMemory { Plan = judged };
        var asks = trip.Book with { OutfitHolds = after.OutfitHold, OutfitUnweighed = after.Unweighed };
        Assert.Equal(("gear-loot", PackAction.Sell), Answer(SaleVerdictTests.Item(plain.Guid, 9305, "Plain Ring", Jewelry, 2_500), asks));
        after.Released.Add(fresh.Guid);
        Assert.Equal(("gear-loot", PackAction.Sell), Answer(fresh, asks));

        // a piece she owned when a search finished is weighed, whether or not a keep was made (the keep off) or its pool took it (a wield unmet): the rows of before
        var searched = new GearKeepMemory();
        var field = new OutfitField();
        field.Mark(fresh.Guid, "Fresh Ring");
        field.Mark(0x8000F003, "Newer Ring");
        var search = new OutfitSearchResult(new ArmourSetPlan(ArmourSetKind.Keep, [], [], 0, "test"), [], []);
        var snapshot = new HashSet<uint> { fresh.Guid };
        searched.RecordSearch(search with { Made = false }, snapshot, field);
        Assert.NotNull(searched.Unweighed(fresh.Guid));
        Assert.Equal(2, field.Due.Count);
        searched.RecordSearch(search, snapshot, field);
        Assert.Equal(0x8000F003u, Assert.Single(field.Due).Guid);
        var weighed = trip.Book with { OutfitHolds = searched.OutfitHold, OutfitUnweighed = searched.Unweighed };
        Assert.Equal(("gear-loot", PackAction.Sell), Answer(fresh, weighed));
        var newer = SaleVerdictTests.Item(0x8000F003, 9304, "Newer Ring", Jewelry, 2_500);
        Assert.StartsWith("kept: the outfit search before this sale did not have it", SaleVerdict.Of(newer.Guid, newer, false, weighed).Detail, StringComparison.Ordinal);
    }

    /// <summary>One piece the wear pick keeps for review, as the trip stands: whether the keep acts, and how the piece stands with it.</summary>
    public sealed record ReviewCase(string Name, bool Acting, string Piece, string Rule, PackAction Action);

    public static TheoryData<ReviewCase> ReviewCases() =>
    [
        // the keep acts: it alone keeps or sells a piece it judged, the wear review asked for none of them
        new("the keep holds it for an outfit she plans", true, "held", "armour-set-saved", PackAction.Keep),
        new("the keep does not hold it", true, "not held", "gear-loot", PackAction.Sell), // the r7 loop: gear-review kept it at every visit
        new("the keep let it go for a better piece", true, "released", "gear-loot", PackAction.Sell),
        new("the keep never judged it", true, "unjudged", "gear-review", PackAction.Keep), // the rows of before: kept for the next visit's review
        // the keep in report: the rows of before, the wear review first
        new("in report, the keep would hold it", false, "held", "gear-review", PackAction.Keep),
        new("in report, the keep would not hold it", false, "not held", "gear-review", PackAction.Keep),
    ];

    /// <summary>
    /// The wear review asks the gear keep while it acts (<see cref="GearKeepMemory.Deciding"/>): a piece the keep judged is kept only when it holds it, and the table's <c>gear-review</c> row is asked only of a piece the keep
    /// did not judge. Every piece is in the wear review, as the gear phase left 'Leather Sleeves' 0x80004343 at each visit of run 7 (07:18:50 to 11:38:45) while the keep said "not held ... the sale takes it".
    /// </summary>
    [Theory]
    [MemberData(nameof(ReviewCases))]
    public void A_piece_in_the_wear_review_is_the_gear_keeps_while_it_acts(ReviewCase c)
    {
        var necklace = S.Jewel("Necklace", S.Neck, spells: S.MinorWar);
        var plainRing = S.Jewel("Plain Ring", S.Fingers);
        var keep = KeepOf([S.Robe(), necklace, plainRing], report: !c.Acting);
        Assert.Equal((true, false), (keep.Holds(necklace.Guid), keep.Holds(plainRing.Guid))); // the plan as the search made it
        var state = new GameState();
        OutfitScoreDesk.For(state).Arm(GearJudgeMode.On, NullLogSink.Instance, () => 0, search: GearJudgeMode.On, keep: c.Acting ? GearJudgeMode.On : GearJudgeMode.Report);
        var memory = GearKeepMemory.For(state);
        memory.Plan = keep;
        var released = SaleVerdictTests.Item(0x8000F010, 9306, "Old Ring", Jewelry, 2_500);
        memory.Released.Add(released.Guid);
        var item = c.Piece switch
        {
            "held" => SaleVerdictTests.Item(necklace.Guid, 9301, "Necklace", Jewelry, 2_500),
            "not held" => SaleVerdictTests.Item(plainRing.Guid, 9305, "Plain Ring", Jewelry, 2_500),
            "released" => released,
            _ => SaleVerdictTests.Item(0x8000F011, 9307, "Fresh Ring", Jewelry, 2_500),
        };
        var trip = new SaleVerdictTests.Trip();
        trip.Packs.WearReview.Add(item.Guid);
        trip.Memory.KeptAside.Add(item.Guid); // the review's own note, as KeepForReview writes it
        var book = trip.Book with { GearKeep = GearKeepMemory.Deciding(state), OutfitHolds = memory.OutfitHold };

        Assert.Equal((c.Rule, c.Action), Answer(item, book));
    }

    /// <summary>
    /// The care the fix owes: while the keep acts, no piece it holds or its outfit plan wears is sold, whatever the wear review, the loot step's note or the rotation say of it; and a piece it does not hold is sold whatever
    /// they say. Every combination of the three old keepers is asked over every piece of the plan.
    /// </summary>
    [Fact]
    public void While_the_keep_acts_no_piece_it_holds_is_sold_and_no_old_keeper_holds_one_it_does_not()
    {
        var necklace = S.Jewel("Necklace", S.Neck, spells: S.MinorWar);
        var ring = S.Jewel("Ring", S.Fingers, spells: MinorFrostWard);
        var plainRing = S.Jewel("Plain Ring", S.Fingers);
        var keep = KeepOf([S.Robe(), necklace, ring, plainRing], report: false);
        var state = new GameState();
        OutfitScoreDesk.For(state).Arm(GearJudgeMode.On, NullLogSink.Instance, () => 0, search: GearJudgeMode.On, keep: GearJudgeMode.On);
        GearKeepMemory.For(state).Plan = keep;
        var pieces = keep.Pieces.Where(p => p.Piece.Place != ArmourPlace.Worn).ToList();
        Assert.Contains(pieces, p => p.Held);
        Assert.Contains(pieces, p => !p.Held);

        foreach (var p in pieces)
        {
            for (var old = 0; old < 8; old++)
            {
                var trip = new SaleVerdictTests.Trip();
                if ((old & 1) != 0)
                {
                    trip.Packs.WearReview.Add(p.Guid);
                }

                if ((old & 2) != 0)
                {
                    trip.Memory.KeptAside.Add(p.Guid);
                }

                if ((old & 4) != 0)
                {
                    trip.Packs.Rotation.Add(p.Guid);
                }

                var item = SaleVerdictTests.Item(p.Guid, 9310, p.Piece.Piece.Name, Jewelry, 2_500);
                var answer = Answer(item, trip.Book with { GearKeep = GearKeepMemory.Deciding(state), OutfitHolds = GearKeepMemory.For(state).OutfitHold });
                Assert.True(p.Held ? answer == ("armour-set-saved", PackAction.Keep) : answer == ("gear-loot", PackAction.Sell), $"{p.Piece.Piece.Name} held={p.Held} old keepers={old}: {answer}");
            }
        }
    }

    /// <summary>
    /// A side pack shields no gear the keep let go: 'Yoroi Leggings' 0x80008F8D lay in the review pack and was told "the sale takes it" at three visits of the reload m6r16g (14:15, 14:16 and 15:55 UTC) and never sold.
    /// The same answer through the sale's verdict and through the question the trip's estimate and the town stop's sale list ask (<see cref="SaleVerdict.WillSell"/>).
    /// </summary>
    [Theory]
    [InlineData(true, "held", "side-pack-held", PackAction.Keep)]
    [InlineData(true, "not held", "gear-loot", PackAction.Sell)]
    [InlineData(true, "released", "gear-loot", PackAction.Sell)]
    [InlineData(true, "unjudged", "side-pack-held", PackAction.Keep)] // no keep judged it: held for the next search
    [InlineData(false, "not held", "side-pack-held", PackAction.Keep)] // in report the keep decides nothing
    public void A_piece_the_keep_lets_go_is_sold_from_a_side_pack_too(bool acting, string piece, string rule, PackAction action)
    {
        var necklace = S.Jewel("Necklace", S.Neck, spells: S.MinorWar);
        var plainRing = S.Jewel("Plain Ring", S.Fingers);
        var state = new GameState();
        OutfitScoreDesk.For(state).Arm(GearJudgeMode.On, NullLogSink.Instance, () => 0, search: GearJudgeMode.On, keep: acting ? GearJudgeMode.On : GearJudgeMode.Report);
        var memory = GearKeepMemory.For(state);
        memory.Plan = KeepOf([S.Robe(), necklace, plainRing], report: !acting);
        var released = SaleVerdictTests.Item(0x8000F010, 9306, "Old Ring", Jewelry, 2_500);
        memory.Released.Add(released.Guid);
        var item = piece switch
        {
            "held" => SaleVerdictTests.Item(necklace.Guid, 9301, "Necklace", Jewelry, 2_500),
            "not held" => SaleVerdictTests.Item(plainRing.Guid, 9305, "Plain Ring", Jewelry, 2_500),
            "released" => released,
            _ => SaleVerdictTests.Item(0x8000F011, 9307, "Fresh Ring", Jewelry, 2_500),
        };
        var book = new SaleVerdictTests.Trip().Book with { GearKeep = GearKeepMemory.Deciding(state), OutfitHolds = memory.OutfitHold };

        var answer = SaleVerdict.Of(item.Guid, item, inSidePack: true, book);
        Assert.Equal((rule, action), (answer.Rule, answer.Action));
        Assert.Equal(action == PackAction.Sell && (item.ItemType & book.Ground.SellableItemTypes) != 0, SaleVerdict.WillSell(item.Guid, item, inSidePack: true, book));
        Assert.True((item.ItemType & book.Ground.SellableItemTypes) != 0, "the test's ground has a buyer of jewellery, so the second caller is asked for real");
    }

    private static (string Rule, PackAction Action) Answer(WorldObject item, SaleContext book)
    {
        var a = SaleVerdict.Of(item.Guid, item, false, book);
        return (a.Rule, a.Action);
    }
}
