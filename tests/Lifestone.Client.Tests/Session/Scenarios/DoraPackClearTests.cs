using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Fighter;
using Lifestone.Client.Tests.Session.Quartermaster;

namespace Lifestone.Client.Tests.Session.Scenarios;

/// <summary>
/// Dora's pack clear before her supply fit (<see cref="DoraBuild.ClearOf"/>, <see cref="DoraBuild.KitBlocked"/>, docs/session.md section 219) over the pack of her live level-40 build on tusker-temple-fort-tethana, whose supply fit
/// failed on 2026-12-02 at 20:03:00 UTC with 5373 burden held outside her supplies. Each item is the live one: its weenie, ItemType, Value, burden and attunement by a read-only SELECT of <c>ace_world.weenie_properties_int</c>
/// (types 1, 19, 5 and 114). The verdicts are the pack rules' own (<see cref="SaleVerdict.Of"/>) over a hand-made context on that ground.
/// </summary>
public sealed class DoraPackClearTests
{
    private const uint Armor = 0x2, Clothing = 0x4, Food = 0x20, Money = 0x40, Misc = 0x80, Gem = 0x800, Writable = 0x2000, Caster = 0x8000, TinkeringTool = 0x20000000;
    private const uint Robe = 40439, Gauntlets = 33606, Sollerets = 33605, Trinket = 41513, DhoRobe = 5910, TrainingWand = 12748, SilverScarab = 688;

    private static readonly HuntingGround Tethana = GroundCatalog.Get("tusker-temple-fort-tethana");

    /// <summary>The worn outfit: the Pathwarden Robe (ClothingPriority 0x17F00, the same SELECT's type 4), the gauntlets and the trinket; the sollerets stay in her pack under the robe.</summary>
    private static readonly PathwardenWear.WornPiece[] Worn =
    [
        new(0x80000001, Robe, "Pathwarden Robe", 0x7F01, 0x17F00),
        new(0x80000002, Gauntlets, "Pathwarden Gauntlets", 0x20, 0x8000),
        new(0x80000003, Trinket, "Pathwarden Trinket", 0x04000000, 0),
    ];

    /// <summary>Her build at level 40 on the ground: its items with a buff-pass need (the Silver Scarab her pass lacked), her outfit.</summary>
    private static readonly DoraBuildPlan Plan = new(
        DoraBuild.Default, 40, 0, [], [], [],
        DoraBuild.WithNeeds([.. Tethana.Supplies.Stock.Select(l => new DoraGrant(l.Wcid, l.Keep, l.Name, true))], [new DoraGrant(SilverScarab, 6, "Silver Scarab: her buff pass's need")]),
        0, Tethana.Key)
    { Outfit = DoraBuild.PathwardenOutfit() };

    private sealed record Row(uint Guid, uint Wcid, string Name, uint Type, uint Value, ushort Burden, bool Attuned = false, ushort Stack = 1);

    /// <summary>Her pack as her last inventory sheet lists it, with the burdens and the values of the world database; then a line of her build of each kind.</summary>
    private static readonly Row[] Pack =
    [
        new(0x80000101, 13218, "Academy Coat", Armor, 150, 600),
        new(0x80000102, Sollerets, "Pathwarden Sollerets", Armor, 0, 540, Attuned: true),
        new(0x80000103, 115, "Leather Boots", Armor, 1100, 420),
        new(0x80000104, DhoRobe, "Dho War Master Robe", Clothing, 8000, 200),
        new(0x80000105, TrainingWand, "Training Wand", Caster, 25, 50),
        new(0x80000106, 259, "Bread", Food, 5, 35),
        new(0x80000107, 20646, "Ust", TinkeringTool, 10, 10),
        new(0x80000108, ResupplyRun.OilOfRenderingWcid, "Oil of Rendering", Misc, 0, 5, Attuned: true),
        new(0x80000109, 30985, "Letter From Home", Writable, 10, 5),
        new(0x8000010A, 5084, "Calling Stone", Gem, 0, 5, Attuned: true),
        new(0x8000010B, 33613, "Pathwarden Token", Misc, 0, 10, Attuned: true),
        new(0x8000010C, 49563, "Facility Hub Portal Gem", Gem, 0, 10),
        new(0x8000010D, GearKit.PyrealWcid, "Pyreal", Money, 1, 0, Stack: 25000),
        new(0x8000010E, GearKit.PrismaticTaperWcid, "Prismatic Taper", Misc, 22, 100, Stack: 100),
        new(0x8000010F, SilverScarab, "Silver Scarab", 0x4000, 50, 30, Stack: 6),
    ];

    private static SaleContext Book(SaleVerdictTests.Trip trip) => trip.Book with
    {
        Ground = Tethana,
        LeatherKeeps = (guid, wcid) => LeatherSwap.KeepsCopy(LeatherSet.Default!, guid, wcid, [.. Worn.Select(w => w.Wcid)], Pack.Select(p => (p.Guid, p.Wcid))), // the swap's own rule on what she wears
        Component = (_, o) => FociComponents.IsComponent(o.Weenie.WeenieClassId, o.ItemType)
            ? FociComponents.Judge(o.Weenie.WeenieClassId, o.ItemType, true, new Dictionary<uint, int>(), Tethana.Supplies.StockOf(o.Weenie.WeenieClassId) is not null)
            : null,
    };

    private static List<DoraClearLine> Clear(Action<SaleVerdictTests.Trip>? setUp = null)
    {
        var trip = new SaleVerdictTests.Trip();
        foreach (var row in Pack.Where(r => r.Attuned))
        {
            trip.Appraisals[row.Guid] = SaleVerdictTests.Appraised(row.Guid, attuned: 1);
        }

        setUp?.Invoke(trip);
        var book = Book(trip);
        var items = Pack.Select(r =>
        {
            var o = LootRulesTests.Item(r.Type, r.Value, r.Burden, r.Guid, r.Name, r.Wcid);
            return new DoraPackItem(r.Guid, r.Wcid, r.Name, r.Stack, r.Burden, r.Attuned, SaleVerdict.Of(r.Guid, o, false, book));
        });
        var blocked = DoraBuild.KitBlocked(Tethana, Worn, Plan.Outfit.Select(p => p.Wcid).ToHashSet(), _ => null);
        return DoraBuild.ClearOf(items, DoraBuild.BuildLines(Plan, Tethana), blocked);
    }

    public static TheoryData<string, bool, string> Cases() => new()
    {
        { "Academy Coat", true, "gear-loot" },
        { "Pathwarden Sollerets", false, DoraBuild.BuildLineRule }, // her outfit: the robe covers their parts, and they are attuned
        { "Leather Boots", false, "gear-leather-set" }, // the leather swap is still to come while she wears the Pathwarden Robe
        { "Dho War Master Robe", true, DoraBuild.KitUnwearableRule },
        { "Training Wand", true, "gear-loot" }, // her gear rules do not need it here; one they need stays (below)
        { "Bread", false, "unsellable-class" },
        { "Ust", true, "tinkering-tool" },
        { "Oil of Rendering", false, "academy-oil" },
        { "Letter From Home", true, "scrolls" },
        { "Calling Stone", false, "value-zero-attuned" },
        { "Pathwarden Token", false, "value-zero-attuned" },
        { "Facility Hub Portal Gem", false, "travel-gem" },
        { "Pyreal", false, DoraBuild.BuildLineRule },
        { "Prismatic Taper", false, DoraBuild.BuildLineRule },
        { "Silver Scarab", false, DoraBuild.BuildLineRule }, // a buff-pass need
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void Each_item_of_her_live_pack_goes_or_stays_by_the_pack_rules_and_her_builds_lines(string name, bool goes, string rule)
    {
        var line = Assert.Single(Clear(), l => l.Item.Name == name);

        Assert.Equal((goes, rule), (line.Goes, line.Rule));
    }

    [Fact]
    public void What_goes_lightens_her_pack_enough_for_the_live_supply_fit()
    {
        var lines = Clear();
        var gone = lines.Where(l => l.Goes).Sum(l => l.Item.Burden);

        // The live failure line: the burden line 90% = 8775, held outside the supplies 5373, the supplies 3697 just clear of their trip lines.
        Assert.Equal(600 + 200 + 50 + 10 + 5, gone);
        Assert.True(8775 - (5373 - gone) >= 3697);
        var wandKept = Clear(t => t.CasterNeeds[0x80000105] = "the floor's spare").Where(l => l.Goes).Sum(l => l.Item.Burden);
        Assert.Equal(gone - 50, wandKept); // a Training Wand her gear rules keep stays, and the rest still fits
        Assert.True(8775 - (5373 - wandKept) >= 3697);
    }

    [Fact]
    public void An_attuned_or_unappraised_drop_follows_the_rules_and_a_worn_kit_piece_is_blocked_only_by_a_piece_that_does_not_come_off()
    {
        // Unappraised, the Calling Stone reads as no value and no rule: the table drops it. The scenario appraises every item before its drop and asks again (the town trip's drop pass does the same).
        var unappraised = Clear(t => t.Appraisals.Remove(0x8000010A));
        Assert.Equal((true, "value-zero-drop"), Assert.Single(unappraised, l => l.Item.Name == "Calling Stone") is var stone ? (stone.Goes, stone.Rule) : default);

        var outfit = Plan.Outfit.Select(p => p.Wcid).ToHashSet();
        var blocked = DoraBuild.KitBlocked(Tethana, Worn, outfit, _ => null);
        Assert.Contains("Pathwarden Robe", Assert.Single(blocked, b => b.Key == DhoRobe).Value, StringComparison.Ordinal);
        Assert.Empty(DoraBuild.KitBlocked(Tethana, [new PathwardenWear.WornPiece(0x80000009, 13218, "Academy Coat", 0x200, 0x400)], outfit, _ => null)); // her creation coat comes off
        Assert.Empty(DoraBuild.KitBlocked(Tethana, [new PathwardenWear.WornPiece(0x80000004, DhoRobe, "Dho War Master Robe", 0x7F00, 0x13F00)], outfit, _ => null)); // worn: nothing to grant
        Assert.Single(DoraBuild.KitBlocked(Tethana, Worn, outfit, w => w == DhoRobe ? (0x80000104u, 0x13F00u, 0x7F00u) : null)); // a held copy's own coverage

        var attunedKit = DoraBuild.ClearOf([new DoraPackItem(0x80000104, DhoRobe, "Dho War Master Robe", 1, 200, true, default)], DoraBuild.BuildLines(Plan, Tethana), blocked);
        Assert.False(Assert.Single(attunedKit).Goes); // ACE refuses the drop of an attuned piece
        var pinned = new SaleAnswer(PackClass.Quest, PackRuleBook.Of("order-protected").Verdict, SaleStep.OrderKept);
        var pinnedKit = DoraBuild.ClearOf([new DoraPackItem(0x80000104, DhoRobe, "Dho War Master Robe", 1, 200, false, pinned)], DoraBuild.BuildLines(Plan, Tethana), blocked);
        Assert.Equal((false, "order-protected"), (Assert.Single(pinnedKit).Goes, pinnedKit[0].Rule)); // a pin or a standing keep holds it
    }

    [Fact]
    public void Her_pack_is_read_and_cleared_before_her_supply_fit_and_a_blocked_kit_piece_is_not_granted()
    {
        var plan = Plan with { Items = [new DoraGrant(DhoRobe, 1, "the kit's robe"), .. Plan.Items] };
        DoraHeld[] held = [.. Plan.Outfit.Select((p, i) => new DoraHeld(0x80000001 + (uint)i, p.Wcid, 1, 1, 1)), new DoraHeld(0x8000010F, SilverScarab, 6, 0, 0)]; // her outfit worn and her need held
        var her = new DoraSnapshot(40, 0, 0, 0, DoraBuild.Default.Start.ToDictionary(), new Dictionary<(MageStatKind, uint), DoraStat>(), [], 0, held, KitBlocked: new Dictionary<uint, string>());
        var xp = StandInStatsTests.SyntheticTable();

        Assert.Equal((DoraStepKind.Spawn, DhoRobe), Next(her));
        var blocked = her with { KitBlocked = new Dictionary<uint, string> { [DhoRobe] = "blocked" } };
        Assert.Equal(DoraStepKind.Sort, Next(blocked).Kind); // the robe is skipped; the supplies wait for her pack's read

        var lines = Clear();
        var step = DoraBuildSteps.Next(plan, xp, blocked with { Clear = [.. lines.Where(l => l.Goes)] }, played: true);
        Assert.Equal((DoraStepKind.Clear, 0x80000101u, 13218u), (step.Kind, step.Item, step.Id));
        Assert.Equal((DoraStepKind.Budget, 0u), Next(blocked with { Clear = [] }));

        (DoraStepKind Kind, uint Id) Next(DoraSnapshot s) => DoraBuildSteps.Next(plan, xp, s, played: true) is var n ? (n.Kind, n.Id) : default;
    }
}
