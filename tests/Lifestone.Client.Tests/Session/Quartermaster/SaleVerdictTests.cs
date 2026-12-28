using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Tests.Session.Fighter;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Quartermaster;

/// <summary>
/// M6 16 E5c: the one keep, sell or drop verdict (<see cref="SaleVerdict.Of"/>) over a hand-made context: every row of the table decides an item made for it, the rows stand in the trip's order (the sale's rows, the table, the
/// guards), and asking writes nothing. Whole trips over a mixed pack are in <c>ResupplyStationTests.SaleVerdict.cs</c>.
/// </summary>
public sealed class SaleVerdictTests
{
    [Theory]
    [InlineData(40100u, 20, 1)]
    [InlineData(40101u, 1, 1)]
    [InlineData(40102u, 10, 10)]
    [InlineData(40432u, 1, 1)]
    public void Crystalline_shards_are_kept_until_Ando_can_accept_a_complete_set(uint wcid, int limit, int units)
    {
        var book = new Trip().Book;
        var shard = Item(2, wcid, "Crystalline Shard", Gem, 0);
        Assert.Equal("quest-item", SaleVerdict.Of(2, shard, false, book).Rule);
        Assert.False(SaleVerdict.WillSell(2, shard, false, book));
        Assert.Equal(limit, CrystallineCrag.Limit(wcid));
        Assert.False(CrystallineCrag.CanRedeem(wcid, units - 1));
        Assert.True(CrystallineCrag.CanRedeem(wcid, units));
        Assert.False(CrystallineCrag.PaidReply(wcid, "I have enough of these crystals for now."));
    }

    [Fact]
    public void Monroe_stipends_stay_in_the_pack_even_without_a_keep_order()
    {
        var book = new Trip().Book;
        var item = Item(2, 46423, "Stipend", Misc, 1);
        Assert.Equal(PackAction.Keep, SaleVerdict.Of(2, item, false, book).Action);
        Assert.Equal(PackAction.Keep, SaleVerdict.Of(2, item, true, book).Action);
        Assert.False(SaleVerdict.WillSell(2, item, false, book));
    }

    [Fact]
    public void A_Gem_of_Knowledge_is_protected_without_a_keep_order_even_after_a_restart()
    {
        var book = new Trip().Book;
        var gem = Item(2, 43185, "Gem of Knowledge", Gem, 20);
        Assert.Equal("quest-item", SaleVerdict.Of(2, gem, false, book).Rule);
        Assert.Equal(PackAction.Keep, SaleVerdict.Of(2, gem, true, book).Action);
        Assert.False(SaleVerdict.WillSell(2, gem, false, book));
    }

    [Fact]
    public void Combat_cloak_review_resolves_a_keep_rule_even_when_appraising_a_different_drop()
    {
        var trip = new Trip();
        var cloak = Item(2, 44850, "Chevron Cloak", 4, 10000);
        var book = trip.Book with { CombatCloak = o => o.Guid == cloak.Guid };
        Assert.Equal("combat-cloak", SaleVerdict.Of(2, cloak, false, book).Rule);
        trip.Salvage[2] = (SalvageGoals.HeldRow, "material");
        Assert.Equal(PackAction.Keep, SaleVerdict.Of(2, cloak, true, book).Action);
        Assert.False(SaleVerdict.WillSell(2, cloak, false, book));
    }

    [Fact]
    public void A_fire_spare_survives_sale_and_immediate_salvage_and_a_gear_claim_wins_first()
    {
        var trip = new Trip();
        var item = Item(2, 29262, "Fire Sceptre", Caster, 500);
        var book = trip.Book with { FireReserve = o => o.Guid == 2 };
        SaleAnswer Read(SaleContext context) => SaleVerdict.Of(2, item, false, context);
        Assert.Equal(PackAction.Sell, Read(trip.Book).Action);
        Assert.Equal("fire-reserve", Read(book).Rule);
        trip.Salvage[2] = (SalvageGoals.HeldRow, "material");
        Assert.Equal(SalvageGoals.HeldRow, Read(trip.Book).Rule);
        Assert.Equal("fire-reserve", Read(book).Rule);
        Assert.Equal(PackAction.Keep, Read(book).Action);
        trip.CasterNeeds[2] = "next upgrade";
        Assert.Equal("gear-caster-kept", Read(book).Rule);
    }

    [Fact]
    public void An_armor_release_goes_to_Wren_before_the_vendor_or_Ust_but_never_overrides_Qwinnie()
    {
        var trip = new Trip();
        var hat = Item(55, 9055, "Helmet", Armor, 500);
        trip.WorkArmor.Add(55);
        trip.Memory.KeptAside.Add(55);
        trip.Salvage[55] = (SalvageGoals.HeldRow, "material");
        var book = trip.Book with { GearKeep = _ => new GearKeepAnswer(false, "outclassed") };
        Assert.Equal("work-armor", SaleVerdict.Of(55, hat, true, book).Rule);
        Assert.True(WrenArmor.Spare(55, hat, book));
        Assert.False(WrenArmor.Spare(55, hat, book with { GearKeep = _ => new GearKeepAnswer(true, "upgrade") }));
        Assert.False(WrenArmor.Spare(55, hat, book with { OutfitUnweighed = _ => "review" }));
        trip.Pins.Add(55);
        Assert.False(WrenArmor.Spare(55, hat, book));
        Assert.Equal("order-protected", SaleVerdict.Of(55, hat, false, book).Rule);
    }

    private const uint Melee = 0x1, Armor = 0x2, Clothing = 0x4, Jewelry = 0x8, Money = 0x40, Misc = 0x80, Container = 0x200, Gem = 0x800, Writable = 0x2000, Caster = 0x8000, Note = 0x40000, Stone = 0x80000;
    private const uint MajorFocus = 2574;
    private const uint SilverPea = 8331, LeadScarab = 691, CopperScarab = 686, PinkTaper = 1649, LockpickLine = 515;

    /// <summary>The den's ground (its kit lists a robe, gauntlets, a wand and a pack; its purse three notes) with one stock line that is neither a component nor a drink, which no profile has today.</summary>
    private static readonly HuntingGround Den = WithStock(GroundCatalog.Get("black-spawn-den-aluvian"));

    private static HuntingGround WithStock(HuntingGround ground) =>
        ground with { Supplies = ground.Supplies with { Stock = [.. ground.Supplies.Stock, new StockLine(LockpickLine, "Superb Lockpick", 5, 2, 0)] } };

    /// <summary>What a test says of the trip; <see cref="Book"/> is the verdict's context over it.</summary>
    internal sealed class Trip
    {
        public Dictionary<uint, Appraisal> Appraisals { get; } = [];

        public HashSet<uint> WorkArmor { get; } = [];
        public HashSet<uint> CombatCloaks { get; } = [];

        public HashSet<uint> FireSpares { get; } = [];

        public Dictionary<uint, string> CasterNeeds { get; } = [];

        /// <summary>What the hands of a role that swings need, by guid with why (<see cref="SaleContext.HandsNeed"/>).</summary>
        public Dictionary<uint, string> HandsNeeds { get; } = [];

        public HashSet<uint> StonesKept { get; } = [];

        public HashSet<uint> FloorCasters { get; } = [];

        public HashSet<uint> Surplus { get; } = [];

        public HashSet<uint> Leather { get; } = [];

        /// <summary>The rows her salvage keeps, by guid, as <see cref="SalvageGoals.Keeps"/> answers them.</summary>
        public Dictionary<uint, (string Rule, string Why)> Salvage { get; } = [];

        /// <summary>The pieces the armour rule saves for a set, by guid, with why.</summary>
        public Dictionary<uint, string> ArmourSaved { get; } = [];

        /// <summary>The pieces the outfit score's keep holds, by guid, with why (<see cref="SaleContext.OutfitHolds"/>).</summary>
        public Dictionary<uint, string> OutfitHeld { get; } = [];

        /// <summary>The standing keeps' reasons by weenie class, as <see cref="OrderKeeps.ReasonOf"/> answers them.</summary>
        public Dictionary<uint, string> Keeps { get; } = [];

        /// <summary>The owner's pins by guid, as <see cref="Wardrobe.IsPinned"/> answers them.</summary>
        public HashSet<uint> Pins { get; } = [];

        public Dictionary<uint, string> Scrolls { get; } = [];

        public SaleMemory Memory { get; } = new();

        public PackMemory Packs { get; } = new();

        /// <summary>Every focus held and a book that burns the Lead Scarab: a pea, a Copper Scarab and a Pink Taper are sold.</summary>
        public bool AllFoci { get; set; } = true;

        public bool KitsInUse { get; set; }

        /// <summary>The kits and the drinks of a role's own lines, and whether they do without each.</summary>
        public Dictionary<uint, (RemedyKind Kind, bool Over)> Remedies { get; } = [];

        public SaleContext Book => new()
        {
            Ground = Den,
            Appraisal = g => Appraisals.GetValueOrDefault(g),
            KeepAside = new KeepAsideRule(KeepAsideRule.ClimberDefault),
            SpellName = id => id == MajorFocus ? "Major Focus" : null,
            Cantrips = UsefulCantripTests.Qwinnie,
            CasterNeed = g => CasterNeeds.GetValueOrDefault(g),
            HandsNeed = g => HandsNeeds.GetValueOrDefault(g),
            FireReserve = o => FireSpares.Contains(o.Guid),
            WorkArmor = o => WorkArmor.Contains(o.Guid),
            CombatCloak = o => CombatCloaks.Contains(o.Guid),
            StoneKept = StonesKept.Contains,
            FloorCaster = FloorCasters.Contains,
            QuestItems = ResupplyRun.QuestItemWcids,
            ScrollKeep = o => Scrolls.GetValueOrDefault(o.Guid),
            Memory = Memory,
            Packs = Packs,
            LeatherKeeps = (_, wcid) => Leather.Contains(wcid),
            DrinkSurplus = Surplus.Contains,
            KitsInUse = KitsInUse,
            Remedy = (g, _) => Remedies.TryGetValue(g, out var own) ? own : null,
            ArmourSetSaves = g => ArmourSaved.GetValueOrDefault(g),
            OutfitHolds = g => OutfitHeld.GetValueOrDefault(g),
            OrderKept = w => Keeps.GetValueOrDefault(w),
            OrderPinned = Pins.Contains,
            SalvageKeeps = o => Salvage.TryGetValue(o.Guid, out var kept) ? kept : null,
            Component = (_, o) => FociComponents.Judge(o.Weenie.WeenieClassId, o.ItemType, AllFoci, new Dictionary<uint, int> { [LeadScarab] = 1 }, Den.Supplies.StockOf(o.Weenie.WeenieClassId) is not null),
        };
    }

    internal static WorldObject Item(uint guid, uint wcid, string name, uint type, uint value, bool worn = false, uint flags = 0)
    {
        var o = LootRulesTests.Item(type, value, 10, guid, name, wcid, descriptionFlags: flags);
        return worn ? new WorldObject(o.Created with { Weenie = o.Created.Weenie with { Header = o.Created.Weenie.Header | WeenieHeaderFlags.Wielder, WielderId = 0x50000001 } }, isSelf: false, createdAt: 0) : o;
    }

    private static WorldObject Rare(WorldObject o) => new(o.Created with { Weenie = o.Created.Weenie with { IconUnderlayId = RareItems.Underlay } }, isSelf: false, createdAt: 0);

    internal static Appraisal Appraised(uint guid, int attuned = 0, bool? retained = null, params uint[] spells) => new(
        new IdentifyResponseMsg(
            guid,
            IdentifyResponseFlags.IntStatsTable | IdentifyResponseFlags.BoolStatsTable | IdentifyResponseFlags.SpellBook,
            true,
            attuned > 0 ? ImmutableDictionary<uint, int>.Empty.Add(114, attuned) : ImmutableDictionary<uint, int>.Empty,
            ImmutableDictionary<uint, long>.Empty,
            retained is { } bit ? ImmutableDictionary<uint, bool>.Empty.Add(91, bit) : ImmutableDictionary<uint, bool>.Empty,
            ImmutableDictionary<uint, double>.Empty,
            ImmutableDictionary<uint, string>.Empty,
            ImmutableDictionary<uint, uint>.Empty,
            [.. spells],
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null),
        1,
        0);

    /// <summary>One item made for one row: how the trip stands, the item, whether it lies in a side pack, and the answer.</summary>
    private sealed record Case(string Rule, PackAction Action, SaleStep Step, Func<Trip, WorldObject> Make, bool InSidePack = false, string? Detail = null);

    private static readonly uint QuestWcid = ResupplyRun.QuestItemWcids.First();

    private static readonly Case[] Cases =
    [
        // part 1: the sale's rows, in their order
        new("side-pack-held", PackAction.Keep, SaleStep.SidePack, _ => Item(1, 9001, "Ruby", Gem, 500), InSidePack: true),
        new("order-protected", PackAction.Keep, SaleStep.OrderKept, t => { t.Keeps[2394] = "keep 2394 (3) by o1"; return Item(52, 2394, "Black Garnet", Gem, 373); }, Detail: "kept by an order: keep 2394 (3) by o1"), // the table would sell it as a trade good
        new("order-protected", PackAction.Keep, SaleStep.OrderKept, _ => Rare(Item(53, 30233, "Zefir's Crystal", Gem, 0)), Detail: "kept by an order: a rare find"), // no value: the table would drop it
        new("gear-caster-kept", PackAction.Keep, SaleStep.KeptAside, t => { t.CasterNeeds[2] = "the floor's spare"; return Item(2, 2472, "Wand", Caster, 200); }, Detail: "her gear rules need it: the floor's spare"),
        new("gear-hands-kept", PackAction.Keep, SaleStep.Hands, t => { t.HandsNeeds[74] = "the best weapon it may wield"; return Item(74, 3828, "Flaming Khanjar", Melee, 2740); }, Detail: "the best weapon it may wield"), // the table would sell it as loot
        new("work-armor", PackAction.Keep, SaleStep.KeptAside, t => { t.WorkArmor.Add(55); return Item(55, 9055, "Helmet", Armor, 240); }),
        new("fire-reserve", PackAction.Keep, SaleStep.KeptAside, t => { t.FireSpares.Add(54); return Item(54, 29262, "Fire Sceptre", Caster, 500); }),
        new("kept-aside-match", PackAction.Keep, SaleStep.KeptAside, t => { t.Appraisals[3] = Appraised(3, spells: MajorFocus); return Item(3, 9003, "Ring of Focus", Jewelry, 700); }),
        new("quest-item", PackAction.Keep, SaleStep.KeptAside, _ => Item(4, QuestWcid, "Quest Thing", Misc, 100), Detail: "quest item: a hunt-until, expected or done item of a quest file"),
        new("combat-cloak", PackAction.Keep, SaleStep.KeptAside, t => { t.CombatCloaks.Add(56); return Item(56, 44850, "Chevron Cloak", 4, 10000); }),
        new("scrolls-kept", PackAction.Keep, SaleStep.KeptAside, t => { t.Scrolls[5] = "her book can use it"; return Item(5, 9005, "Scroll of Infernae", Writable, 2000); }, Detail: "her book can use it"),
        new("gear-review", PackAction.Keep, SaleStep.KeptAside, t => { t.Packs.WearReview.Add(6); return Item(6, 9006, "Covenant Sollerets", Armor, 9000); }, Detail: "the wear pick keeps it for the next visit's review (pack rule gear-review)"),
        new("kept-aside-noted", PackAction.Keep, SaleStep.KeptAside, t => { t.Memory.KeptAside.Add(7); return Item(7, 9007, "Odd Find", Misc, 300); }, Detail: "noted by the loot step"),
        new("armour-set-saved", PackAction.Keep, SaleStep.KeptAside, t => { t.ArmourSaved[61] = "saved for a full set"; return Item(61, 9061, "Cantrip Girth", Armor, 900); }, Detail: "saved for a full set"),
        new("outfit-held", PackAction.Keep, SaleStep.KeptAside, t => { t.OutfitHeld[62] = "kept: the outfit score wears it"; return Item(62, 9062, "Necklace", Jewelry, 900); }, Detail: "kept: the outfit score wears it"),
        new("mana-stones", PackAction.Keep, SaleStep.StoneKept, t => { t.StonesKept.Add(8); return Item(8, 2436, "Greater Mana Stone", Stone, 5000); }),
        new("gear-rotation", PackAction.Keep, SaleStep.Rotation, t => { t.Packs.Rotation.Add(9); return Item(9, 9009, "Old Helm", Armor, 800); }),
        new("gear-leather-set", PackAction.Keep, SaleStep.Leather, t => { t.Leather.Add(115); return Item(10, 115, "Leather Boots", Clothing, 1100); }),
        new("drinks-surplus", PackAction.Sell, SaleStep.DrinkSurplus, t => { t.Surplus.Add(11); return Item(11, 27319, "Health Tincture", Misc, 6500); }),
        new("drinks-in-use", PackAction.Keep, SaleStep.DrinkKept, _ => Item(12, 27319, "Health Tincture", Misc, 6500)),
        new("healing-kits-over", PackAction.Sell, SaleStep.DrinkSurplus, t => { t.Remedies[74] = (RemedyKind.Kit, true); return Item(74, 628, "Handy Healing Kit", Misc, 10); }),
        new("healing-kits-in-use", PackAction.Keep, SaleStep.DrinkKept, t => { t.Remedies[75] = (RemedyKind.Kit, false); return Item(75, 629, "Adept Healing Kit", Misc, 50); }),
        new("healing-kits-in-use", PackAction.Keep, SaleStep.DrinkKept, t => { t.Remedies[76] = (RemedyKind.Kit, true); return Item(76, 13233, "Healing Kit", Misc, 0); }), // no value, so no vendor takes it
        new("drinks-surplus", PackAction.Sell, SaleStep.DrinkSurplus, t => { t.Remedies[77] = (RemedyKind.Stamina, true); return Item(77, 27326, "Stamina Tincture", Misc, 100); }),
        new("drinks-in-use", PackAction.Keep, SaleStep.DrinkKept, t => { t.Remedies[78] = (RemedyKind.Stamina, false); return Item(78, 27326, "Stamina Tincture", Misc, 100); }),
        new(FociComponents.RuleBurned, PackAction.Keep, SaleStep.ComponentKept, _ => Item(13, LeadScarab, "Lead Scarab", FociComponents.ComponentType, 10)),
        new(FociComponents.RuleStocked, PackAction.Keep, SaleStep.ComponentKept, _ => Item(14, CopperScarab, "Copper Scarab", FociComponents.ComponentType, 10)), // the den's stock lists it; her book does not burn it here
        new(FociComponents.RuleFociMissing, PackAction.Keep, SaleStep.ComponentKept, t => { t.AllFoci = false; return Item(15, SilverPea, "Silver Pea", FociComponents.ComponentType, 25000); }),
        new(FociComponents.RuleUnknown, PackAction.Keep, SaleStep.ComponentKept, _ => Item(16, 99_016, "Strange Component", FociComponents.ComponentType, 10)),
        new("dropped-before", PackAction.Keep, SaleStep.Dropped, t => { t.Memory.Dropped.Add(17); return Item(17, 9017, "Refused Twice", Misc, 40); }),
        new("supplies-stock", PackAction.Keep, SaleStep.Supplies, _ => Item(18, LockpickLine, "Superb Lockpick", 0x4000, 1200)),
        new("supplies-kit", PackAction.Keep, SaleStep.Supplies, _ => Item(19, 5851, "Faran Robe with Hood", Clothing, 900)),
        new("money-notes", PackAction.Keep, SaleStep.Supplies, _ => Item(20, 2625, "Trade Note (10,000)", Note, 10_000)),
        new("foci-held", PackAction.Keep, SaleStep.Supplies, _ => Item(21, 15271, "Foci of Strife", Misc, 500)),
        new("money-coin", PackAction.Keep, SaleStep.Supplies, _ => Item(22, 273, "Pyreal", Money, 25_000)),
        new("containers-in-use", PackAction.Keep, SaleStep.Supplies, _ => Item(23, 9023, "Sack", Container, 65)),

        // part 2: the table's rows
        new("gear-worn", PackAction.Keep, SaleStep.Unsellable, _ => Item(24, 9024, "Worn Shirt", Clothing, 100, worn: true), Detail: "worn"),
        new("travel-gem", PackAction.Keep, SaleStep.Table, _ => Item(25, 99_025, "Facility Hub Portal Gem", Gem, 10)),
        new(FociComponents.RulePea, PackAction.Sell, SaleStep.Table, _ => Item(26, SilverPea, "Silver Pea", FociComponents.ComponentType, 25000)),
        new(FociComponents.RuleScarabUnused, PackAction.Sell, SaleStep.Table, _ => Item(27, 689, "Iron Scarab", FociComponents.ComponentType, 10)),
        new(FociComponents.RuleAccountOnly, PackAction.Sell, SaleStep.Table, _ => Item(28, PinkTaper, "Pink Taper", FociComponents.ComponentType, 10)),
        new("self-buff-gem", PackAction.Keep, SaleStep.Unsellable, _ => Item(29, 31000, "Blackmoor's Favor", Gem, 0), Detail: "value 0"),
        new("value-zero-attuned", PackAction.Keep, SaleStep.Unsellable, t => { t.Appraisals[30] = Appraised(30, attuned: 1); return Item(30, 9030, "Bound Token", Misc, 0); }, Detail: "value 0"),
        new("value-zero-gear", PackAction.Keep, SaleStep.Unsellable, _ => Item(31, 9031, "Pathwarden Sash", Clothing, 0), Detail: "value 0"),
        new("value-zero-drop", PackAction.Drop, SaleStep.Unsellable, _ => Item(32, 9032, "Broken Trinket", Misc, 0), Detail: "value 0"),
        new("academy-oil", PackAction.Keep, SaleStep.Unsellable, _ => Item(50, 12711, "Oil of Rendering", Misc, 0), Detail: "value 0"), // M6 sprint (m6-drop-refused): kept aside for the Training Wand; ACE refuses its drop
        new("healing-kits-in-use", PackAction.Keep, SaleStep.Table, t => { t.KitsInUse = true; return Item(73, 628, "Handy Healing Kit", Misc, 10); }),
        new("healing-kits", PackAction.Sell, SaleStep.Table, _ => Item(33, 630, "Gifted Healing Kit", Misc, 120)),
        new("healing-kits", PackAction.Sell, SaleStep.Table, _ => Item(34, 629, "Adept Healing Kit", Misc, 50), InSidePack: true), // one of the three kinds the sale reads in a side pack
        new("essences", PackAction.Sell, SaleStep.Table, _ => Item(35, 49422, "Acid Spectre Essence (80)", Misc, 5000)),
        new("mana-stones-shed", PackAction.Sell, SaleStep.Table, _ => Item(36, 2436, "Greater Mana Stone", Stone, 5000)), // the keep does not hold it
        new("tinkering-tool", PackAction.Drop, SaleStep.Table, _ => Item(37, 20646, "Ust", 0x20000000, 10)),
        new("tinkering-salvage", PackAction.Sell, SaleStep.Table, _ => Item(38, 9038, "Salvaged Iron", 0x40000000, 30)),
        new("scrolls", PackAction.Sell, SaleStep.Table, _ => Item(39, 9039, "Scroll of Dual Wield Mastery Self VI", Writable, 1000)),
        new("gear-loot", PackAction.Sell, SaleStep.Table, _ => Item(40, 3828, "Flaming Khanjar", Melee, 2740)),
        new("gear-loot", PackAction.Sell, SaleStep.Table, _ => Item(41, 9041, "Sceptre", Caster, 5658)), // a caster her gear rules do not need: loot
        new("trade-goods", PackAction.Sell, SaleStep.Table, _ => Item(42, 2394, "Black Garnet", Gem, 373)),
        new("unknown", PackAction.Keep, SaleStep.Table, _ => Item(43, 99_043, "Strange Thing", 0x80000000, 50)),

        // part 3: the guards on a row that would sell
        new("value-zero-kept", PackAction.Keep, SaleStep.Unsellable, _ => Item(44, SilverPea, "Silver Pea", FociComponents.ComponentType, 0), Detail: "value 0"),
        new("attuned-kept", PackAction.Keep, SaleStep.Unsellable, t => { t.Appraisals[45] = Appraised(45, attuned: 1); return Item(45, 9045, "Attuned Cap", Clothing, 50); }, Detail: "attuned"),
        new("retained-kept", PackAction.Keep, SaleStep.Unsellable, t => { t.Appraisals[46] = Appraised(46, retained: true); return Item(46, 9046, "Retained Glove", Clothing, 40); }, Detail: "retained"),
        new("retained-kept", PackAction.Keep, SaleStep.Unsellable, _ => Item(47, 9047, "Retained Ring", Jewelry, 40, flags: VendorStock.RetainedFlag), Detail: "retained"),
        new("gear-caster-kept", PackAction.Keep, SaleStep.Unsellable, t => { t.FloorCasters.Add(48); return Item(48, 9048, "Odd Baton", Melee, 300); }, Detail: "floor caster"), // the last guard: a piece the caster verdicts keep that is no caster by type
        new("unsellable-class", PackAction.Keep, SaleStep.Unsellable, _ => Item(49, VendorStock.BreadWcid, "Bread", 0x20, 5), Detail: "unsellable class"), // M6 16 E5c2: ACE refuses the class whatever the mask

        // part 4 (M6 sprint, m6-drop-refused): a drop row's guard: an item its appraisal reads attuned is never offered to ACE's drop, which refuses it
        new("attuned-no-drop", PackAction.Keep, SaleStep.Unsellable, t => { t.Appraisals[51] = Appraised(51, attuned: 1); return Item(51, 20646, "Ust", 0x20000000, 10); }, Detail: "attuned"),

        // part 5: salvage on (docs/autopilot-rules.md, "Gear and supplies"): the Ust and the bags before the table; an item to salvage in place of its sale
        new("salvage-ust", PackAction.Keep, SaleStep.Salvage, t => { t.Salvage[70] = ("salvage-ust", "salvage is on"); return Item(70, 20646, "Ust", 0x20000000, 10); }, Detail: "salvage is on"),
        new("salvage-bag", PackAction.Keep, SaleStep.Salvage, t => { t.Salvage[71] = ("salvage-bag", "Peridot salvage"); return Item(71, 21066, "Salvage (40)", 0x40000000, 30); }, Detail: "Peridot salvage"),
        new(SalvageGoals.HeldRow, PackAction.Keep, SaleStep.Salvage, t => { t.Salvage[72] = (SalvageGoals.HeldRow, "Steel to salvage"); return Item(72, 9072, "Steel Breastplate", Armor, 900); }, Detail: "Steel to salvage"),
    ];

    /// <summary>D11: the sale and the drain read the bool or the bit; the vendor clause and salvage read the bit alone. A null bool is no appraisal at all.</summary>
    [Theory]
    [InlineData(false, null, false)]
    [InlineData(true, null, true)]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    public void Retained_is_one_reading(bool bit, bool? retainedBool, bool withAppraisal)
    {
        var trip = new Trip();
        var item = Item(90, 9090, "Cap", Clothing, 50, flags: bit ? VendorStock.RetainedFlag : 0);
        Appraisal? appraised = retainedBool is null ? null : Appraised(90, retained: retainedBool);
        if (appraised is not null)
        {
            trip.Appraisals[90] = appraised;
        }

        Assert.Equal(withAppraisal, VendorStock.Retained(item, appraised));
        Assert.Equal(bit, VendorStock.Retained(item, null));
        Assert.Equal(withAppraisal ? "retained" : null, SaleVerdict.Unsellable(90, item, trip.Book));
        Assert.Equal(bit ? SaleRefusal.Retained : SaleRefusal.None, VendorStock.UnsellableClause(item));

        var bag = new WorldObject(item.Created with { Weenie = item.Created.Weenie with { Header = item.Created.Weenie.Header | WeenieHeaderFlags.MaterialType, MaterialType = 75 } }, isSelf: false, createdAt: 0);
        Assert.Equal(!bit, SalvageRules.IsSuitable(bag, 0, false));
    }

    public static TheoryData<int> CaseIndexes() => [.. Enumerable.Range(0, Cases.Length)];

    [Theory]
    [MemberData(nameof(CaseIndexes))]
    public void Each_row_of_the_table_decides_the_item_made_for_it(int index)
    {
        var c = Cases[index];
        var trip = new Trip();
        var item = c.Make(trip);

        var answer = SaleVerdict.Of(item.Guid, item, c.InSidePack, trip.Book);

        Assert.Equal((c.Rule, c.Action, c.Step), (answer.Rule, answer.Action, answer.Step));
        if (c.Detail is not null)
        {
            Assert.Equal(c.Detail, answer.Detail);
        }

        var known = PackRuleBook.Rules.FirstOrDefault(r => r.Name == c.Rule);
        Assert.Equal(known?.Class ?? PackClass.Components, answer.Class); // a components row is the components rule's own
    }

    [Fact]
    public void The_cases_hold_an_item_for_every_row_of_the_table_but_the_spare_pack_the_sale_never_reaches()
    {
        string[] components = [FociComponents.RuleBurned, FociComponents.RuleStocked, FociComponents.RuleAccountOnly, FociComponents.RuleScarabUnused, FociComponents.RulePea, FociComponents.RuleFociMissing, FociComponents.RuleUnknown];
        var rows = PackRuleBook.Rules.Select(r => r.Name).Concat(components).Where(r => r != "containers-spare").Order(StringComparer.Ordinal);

        Assert.Equal(rows, Cases.Select(c => c.Rule).Distinct().Order(StringComparer.Ordinal));

        // the standing keep's row is a keep of the quest class, and its case is in the table
        Assert.Equal((PackClass.Quest, PackAction.Keep), (PackRuleBook.Of("order-protected").Class, PackRuleBook.Of("order-protected").Action));
        Assert.Contains(Cases, c => c.Rule == "order-protected");

        // the two rows the cases leave out, by name: the sale keeps every container before the table is asked (it passes no "spare" fact), and an unread spellbook keeps every component
        var trip = new Trip();
        Assert.Equal("containers-in-use", SaleVerdict.Of(60, Item(60, 9060, "Sack", Container, 65), false, trip.Book).Rule);
        Assert.Equal(PackAction.Sell, PackRuleBook.Of("containers-spare").Action);
        var unread = trip.Book with { Component = (_, o) => FociComponents.Judge(o.Weenie.WeenieClassId, o.ItemType, true, new Dictionary<uint, int>()) };
        var pea = SaleVerdict.Of(61, Item(61, SilverPea, "Silver Pea", FociComponents.ComponentType, 25000), false, unread);
        Assert.Equal((FociComponents.RuleBookUnread, SaleStep.ComponentKept), (pea.Rule, pea.Step));
    }

    [Fact]
    public void A_pinned_piece_she_does_not_wear_is_held_from_the_sale_by_its_guid_in_the_keeps_row_and_its_twin_is_not()
    {
        // docs/instructions.md section 4, "Pins and keeps": a pin is the owner's word that the piece is wanted, so a pinned piece not worn is no loot. Every guid and wcid is a test argument.
        var trip = new Trip();
        var caster = Item(140, 9140, "Sceptre", Caster, 5658);
        var loot = Item(141, 3828, "Flaming Khanjar", Melee, 2740);
        var twin = Item(142, 3828, "Flaming Khanjar", Melee, 2740);
        var inSide = Item(143, 9143, "Ruby", Gem, 500);
        Assert.Equal(["gear-loot", "gear-loot"], new[] { caster, loot }.Select(o => SaleVerdict.Of(o.Guid, o, false, trip.Book).Rule)); // today's rows with no pin

        trip.Pins.UnionWith([140, 141, 143]);
        foreach (var o in new[] { caster, loot })
        {
            var kept = SaleVerdict.Of(o.Guid, o, false, trip.Book);
            Assert.Equal(("order-protected", PackAction.Keep, SaleStep.OrderKept), (kept.Rule, kept.Action, kept.Step));
            Assert.Equal(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"kept by an order: pin 0x{o.Guid:X8}"), kept.Detail);
            Assert.False(SaleVerdict.WillSell(o.Guid, o, false, trip.Book));
        }

        Assert.Equal("gear-loot", SaleVerdict.Of(142, twin, false, trip.Book).Rule); // a pin names one piece, not its weenie
        Assert.Equal("side-pack-held", SaleVerdict.Of(143, inSide, true, trip.Book).Rule); // the side pack's row first
    }

    [Fact]
    public void A_standing_keep_keeps_every_kind_it_names_straight_after_the_side_pack_row_and_with_none_every_answer_is_todays()
    {
        // docs/instructions.md section 4, "Pins and keeps": the order-protected row stands after side-pack-held and before every other row. Every wcid, guid and reason is a test argument.
        var trip = new Trip();
        var loot = Item(130, 3828, "Flaming Khanjar", Melee, 2740);
        var caster = Item(131, 9131, "Sceptre", Caster, 5658);
        var drink = Item(132, 27319, "Health Tincture", Misc, 6500);
        var stock = Item(133, LockpickLine, "Superb Lockpick", 0x4000, 1200);
        var inSide = Item(134, 9134, "Ruby", Gem, 500);
        trip.Surplus.Add(132); // the budget cut the drink's stack

        var before = new[] { loot, caster, drink, stock }.Select(o => SaleVerdict.Of(o.Guid, o, false, trip.Book).Rule).ToList();
        var sideBefore = SaleVerdict.Of(134, inSide, true, trip.Book).Rule;
        Assert.Equal(["gear-loot", "gear-loot", "drinks-surplus", "supplies-stock"], before); // today's rows with no keep
        Assert.Equal("side-pack-held", sideBefore);

        foreach (var o in new[] { loot, caster, drink, stock, inSide })
        {
            trip.Keeps[o.Weenie.WeenieClassId] = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"keep {o.Weenie.WeenieClassId} (1) by o1");
        }

        foreach (var o in new[] { loot, caster, drink, stock })
        {
            var kept = SaleVerdict.Of(o.Guid, o, false, trip.Book);
            Assert.Equal(("order-protected", PackAction.Keep, SaleStep.OrderKept), (kept.Rule, kept.Action, kept.Step));
            Assert.Equal(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"kept by an order: keep {o.Weenie.WeenieClassId} (1) by o1"), kept.Detail);
            Assert.False(SaleVerdict.WillSell(o.Guid, o, false, trip.Book));
        }

        Assert.Equal("side-pack-held", SaleVerdict.Of(134, inSide, true, trip.Book).Rule); // the side pack's row first
        var other = Item(135, 2394, "Black Garnet", Gem, 373);
        Assert.Equal(("trade-goods", PackAction.Sell), (SaleVerdict.Of(135, other, false, trip.Book).Rule, SaleVerdict.Of(135, other, false, trip.Book).Action)); // a weenie no keep names: today's row
    }

    [Fact]
    public void A_caster_asks_the_caster_rule_alone_of_the_kept_aside_rows()
    {
        var trip = new Trip();
        trip.Appraisals[70] = Appraised(70, spells: MajorFocus); // the keep-aside rule would match a ring with it
        trip.Memory.KeptAside.Add(70); // the loot step noted it
        trip.Packs.Rotation.Add(70); // and the self-equip took it off
        trip.Packs.WearReview.Add(70);

        var loot = SaleVerdict.Of(70, Item(70, 9070, "Fire Sceptre", Caster, 7519), false, trip.Book);
        trip.CasterNeeds[70] = "the best for fire";
        var kept = SaleVerdict.Of(70, Item(70, 9070, "Fire Sceptre", Caster, 7519), false, trip.Book);

        Assert.Equal(("gear-review", SaleStep.Table), (loot.Rule, loot.Step)); // none of the sale's keeps stand on a caster; the table's own review row does (the wear pick's memory)
        trip.Packs.WearReview.Remove(70);
        var sold = SaleVerdict.Of(70, Item(70, 9070, "Fire Sceptre", Caster, 7519), false, trip.Book with { CasterNeed = _ => null });
        Assert.Equal(("gear-loot", PackAction.Sell), (sold.Rule, sold.Action));
        Assert.Equal(("gear-caster-kept", "her gear rules need it: the best for fire"), (kept.Rule, kept.Detail));
    }

    [Fact]
    public void The_sales_rows_stand_before_the_table_and_the_guards_only_on_a_row_that_would_sell()
    {
        var trip = new Trip();

        // kept aside beats everything after it: a noted find that is also a stock line, a drink, dropped before
        trip.Memory.KeptAside.Add(80);
        trip.Memory.Dropped.Add(80);
        Assert.Equal("kept-aside-noted", SaleVerdict.Of(80, Item(80, 27319, "Health Tincture", Misc, 6500), false, trip.Book).Rule);

        // a surplus drink on which a guard stands is kept as a drink in use
        trip.Surplus.Add(81);
        trip.Appraisals[81] = Appraised(81, retained: true);
        var drink = SaleVerdict.Of(81, Item(81, 27319, "Health Tincture", Misc, 6500), false, trip.Book);
        Assert.Equal(("drinks-in-use", SaleStep.DrinkKept), (drink.Rule, drink.Step));

        // a component the rule keeps is its own row even when dropped before; one it sells that was dropped before is not offered
        trip.Memory.Dropped.Add(82);
        trip.Memory.Dropped.Add(83);
        Assert.Equal(FociComponents.RuleBurned, SaleVerdict.Of(82, Item(82, LeadScarab, "Lead Scarab", FociComponents.ComponentType, 10), false, trip.Book).Rule);
        var droppedPea = SaleVerdict.Of(83, Item(83, SilverPea, "Silver Pea", FociComponents.ComponentType, 25000), false, trip.Book);
        Assert.Equal(("dropped-before", true), (droppedPea.Rule, droppedPea.IsComponent));

        // a component the rule sells is not caught by the supplies rows (they ask only what is no component): one that is a kit line is sold by the components rule, one that is a container by type is kept by the table's own container row
        var kitPea = SaleVerdict.Of(84, Item(84, SilverPea, "Silver Pea", FociComponents.ComponentType, 25000), false, trip.Book with { Ground = Den with { Supplies = Den.Supplies with { Kit = [new KitLine(SilverPea, "Silver Pea", KitSlot.Pack)] } } });
        Assert.Equal((FociComponents.RulePea, PackAction.Sell), (kitPea.Rule, kitPea.Action));
        var boxPea = SaleVerdict.Of(84, Item(84, SilverPea, "Silver Pea", FociComponents.ComponentType | Container, 25000), false, trip.Book);
        Assert.Equal(("containers-in-use", SaleStep.Table), (boxPea.Rule, boxPea.Step));

        // an attuned piece on a keep row keeps that row's name and action; the guard's word is the detail. On a drop row it is kept by the drop's guard (M6 sprint, m6-drop-refused: ACE refuses an attuned item's drop)
        trip.Appraisals[85] = Appraised(85, attuned: 1);
        var tool = SaleVerdict.Of(85, Item(85, 20646, "Ust", 0x20000000, 10), false, trip.Book);
        Assert.Equal(("attuned-no-drop", PackAction.Keep, SaleStep.Unsellable, "attuned"), (tool.Rule, tool.Action, tool.Step, tool.Detail));

        // the guards' order: worn, no value, attuned, retained, the gear rules' caster
        trip.Appraisals[86] = Appraised(86, attuned: 1, retained: true);
        trip.FloorCasters.Add(86);
        Assert.Equal("attuned", SaleVerdict.Unsellable(86, Item(86, 9086, "Cap", Clothing, 50), trip.Book));
        Assert.Equal("value 0", SaleVerdict.Unsellable(86, Item(86, 9086, "Cap", Clothing, 0), trip.Book));
        Assert.Equal("worn", SaleVerdict.Unsellable(86, Item(86, 9086, "Cap", Clothing, 0, worn: true), trip.Book));
        trip.Appraisals[87] = Appraised(87, retained: true);
        trip.FloorCasters.Add(87);
        Assert.Equal("retained", SaleVerdict.Unsellable(87, Item(87, 9087, "Cap", Clothing, 50), trip.Book));
    }

    [Fact]
    public void M6_16_E5c2_a_class_ACE_refuses_is_kept_by_its_own_guard_for_every_asker_but_the_trips_own_list()
    {
        var trip = new Trip();
        var bread = Item(110, VendorStock.BreadWcid, "Bread", 0x20, 5); // Food, inside the shopkeeper's mask: the table's row would sell it
        var arrows = Item(111, VendorStock.ArrowWcid, "Arrow", 0x100, 40);

        Assert.Equal(("unsellable-class", PackAction.Keep), (SaleVerdict.Of(110, bread, false, trip.Book).Rule, SaleVerdict.Of(110, bread, false, trip.Book).Action));
        Assert.Equal("unsellable-class", SaleVerdict.Of(111, arrows, false, trip.Book).Rule);
        Assert.False(SaleVerdict.WillSell(110, bread, false, trip.Book)); // no sale value: the trip trigger's estimate and the audit's gate

        // the town trip's own list offers them (Q11 keeps this: ACE refuses them, and two trips' refusals drop them, SaleMemory.Dropped)
        var trips = trip.Book with { OffersRefusedClasses = true };
        Assert.Equal(("trade-goods", PackAction.Sell), (SaleVerdict.Of(110, bread, false, trips).Rule, SaleVerdict.Of(110, bread, false, trips).Action));
        Assert.Equal(("gear-loot", PackAction.Sell), (SaleVerdict.Of(111, arrows, false, trips).Rule, SaleVerdict.Of(111, arrows, false, trips).Action));

        // the guard stands after retained and before the gear rules' caster
        trip.Appraisals[112] = Appraised(112, retained: true);
        Assert.Equal("retained", SaleVerdict.Unsellable(112, Item(112, VendorStock.BreadWcid, "Bread", 0x20, 5), trip.Book));
        trip.FloorCasters.Add(113);
        Assert.Equal("unsellable class", SaleVerdict.Unsellable(113, Item(113, VendorStock.BreadWcid, "Bread", 0x20, 5), trip.Book));
        Assert.True(VendorStock.UnsellableClass(VendorStock.BreadWcid) && VendorStock.UnsellableClass(VendorStock.ArrowWcid) && !VendorStock.UnsellableClass(2394));
    }

    [Fact]
    public void M6_16_E5c2_what_a_sale_will_sell_is_a_sell_verdict_on_a_type_a_buyer_of_the_ground_takes()
    {
        var trip = new Trip();
        var garnet = Item(120, 2394, "Black Garnet", Gem, 373);
        var kit = Item(121, 630, "Gifted Healing Kit", 0x10000000, 120); // a healing kit by name, of a type no vendor of the den buys

        Assert.True(SaleVerdict.WillSell(120, garnet, false, trip.Book));
        Assert.Equal(PackAction.Sell, SaleVerdict.Of(121, kit, false, trip.Book).Action); // the row sells it
        Assert.Equal(0u, kit.ItemType & Den.SellableItemTypes);
        Assert.False(SaleVerdict.WillSell(121, kit, false, trip.Book)); // and no buyer's mask takes it: the sale walks to no one for it
        trip.Packs.Rotation.Add(122);
        Assert.False(SaleVerdict.WillSell(122, Item(122, 9122, "Old Helm", Armor, 800), false, trip.Book)); // a keep is no sale
    }

    [Fact]
    public void A_stone_the_keep_does_not_hold_is_shed_and_sold_and_asking_writes_no_memory()
    {
        var trip = new Trip();
        trip.StonesKept.Add(90);
        var book = trip.Book;

        var kept = SaleVerdict.Of(90, Item(90, 2436, "Greater Mana Stone", Stone, 5000), false, book);
        var shed = SaleVerdict.Of(91, Item(91, 2436, "Greater Mana Stone", Stone, 5000), false, book);
        var noted = SaleVerdict.Of(92, Item(92, 9092, "Plain Ring", Jewelry, 500), false, book);
        var caster = SaleVerdict.Of(93, Item(93, 9093, "Sceptre", Caster, 200), false, book);

        Assert.Equal(("mana-stones", "mana-stones-shed", "gear-loot", "gear-loot"), (kept.Rule, shed.Rule, noted.Rule, caster.Rule));
        Assert.Empty(trip.Packs.Shed); // the trip notes a shed stone in the layout's memory; the verdict does not
        Assert.Empty(trip.Memory.KeptAside);
        Assert.Empty(trip.Memory.Dropped);
        Assert.Empty(trip.Packs.Rotation);
        Assert.Empty(trip.Packs.WearReview);
    }

    [Fact]
    public void The_three_kinds_the_sale_reads_in_a_side_pack_are_the_components_the_healing_kits_and_the_essences()
    {
        Assert.True(SaleVerdict.SoldFromSidePack(Item(100, SilverPea, "Silver Pea", FociComponents.ComponentType, 25000)));
        Assert.True(SaleVerdict.SoldFromSidePack(Item(101, 630, "Gifted Healing Kit", Misc, 120)));
        Assert.True(SaleVerdict.SoldFromSidePack(Item(102, 49422, "Acid Spectre Essence (80)", Misc, 5000)));
        Assert.False(SaleVerdict.SoldFromSidePack(Item(103, 2394, "Black Garnet", Gem, 373)));
        Assert.False(SaleVerdict.SoldFromSidePack(Item(104, 9104, "Old Helm", Armor, 800)));
    }

    [Fact]
    public void The_Armory_trip_sells_all_five_looted_picks_and_only_holds_Excellent_during_Lady_Aerfalle()
    {
        const uint pickType = 0x4000;
        var picks = new[]
        {
            Item(1, 514, "Excellent Lockpick", pickType, 750),
            Item(2, 514, "Excellent Lockpick", pickType, 750),
            Item(3, 512, "Good Lockpick", pickType, 500),
            Item(4, 512, "Good Lockpick", pickType, 500),
            Item(5, 545, "Reliable Lockpick", pickType, 400),
        };
        var holds = QuestUseHolds.For(new GameState());
        var book = new Trip().Book with { Ground = GroundCatalog.Get("tusker-armory") };
        SaleAnswer Read(WorldObject pick) => SaleVerdict.Of(pick.Guid, pick, false, book with { QuestItems = holds.Over(ResupplyRun.QuestItemWcids) });

        Assert.All(picks, p => Assert.Equal(PackAction.Sell, Read(p).Action)); // before the first publish
        holds.Publish(QuestMaterials.Of(QuestCatalog.All));
        Assert.All(picks, p => Assert.Equal("trade-goods", Read(p).Rule));
        Assert.Equal("quest-item", Read(Item(6, 511, "Crude Lockpick", pickType, 50)).Rule); // the villa

        holds.Publish(QuestMaterials.Of(QuestCatalog.All, "lady-aerfalle-easy"));
        Assert.All(picks.Take(2), p => Assert.Equal("quest-item", Read(p).Rule));
        Assert.All(picks.Skip(2), p => Assert.Equal(PackAction.Sell, Read(p).Action));
        holds.Publish(QuestMaterials.Of(QuestCatalog.All));
        Assert.All(picks, p => Assert.Equal(PackAction.Sell, Read(p).Action));
    }

    [Theory]
    [InlineData("unread", "quest-item", PackAction.Keep, "quest material: the quest lubziklan-stolen-goods uses it (which quests she may still run is not read yet, so every quest file's are kept)")]
    [InlineData("may still run", "quest-item", PackAction.Keep, "quest material: the quest lubziklan-stolen-goods, which she may still run, uses it")]
    [InlineData("done for good", "value-zero-drop", PackAction.Drop, "value 0")]
    public void A_quests_pick_up_item_of_no_value_is_kept_while_its_errand_can_use_it_and_dropped_at_home_after(string quests, string rule, PackAction action, string detail)
    {
        var state = new GameState();
        var holds = QuestUseHolds.For(state);
        var errand = QuestCatalog.All.Single(q => q.Key == "lubziklan-stolen-goods");
        if (quests != "unread")
        {
            holds.Publish(QuestMaterials.Of(quests == "may still run" ? [errand] : []));
        }

        var trip = new Trip();
        var pan = Item(40, 30543, "Cove Apple Baking Pan", Misc, 0); // the errand's pick-up and give item; ACE gives it no Value
        var answer = SaleVerdict.Of(pan.Guid, pan, false, trip.Book with { QuestItems = holds.Over(ResupplyRun.QuestItemWcids) });

        Assert.DoesNotContain(30543u, ResupplyRun.QuestItemWcids); // no hunt-until, expected or done item of a quest file: the materials alone keep it
        Assert.Equal((rule, action, detail), (answer.Rule, answer.Action, answer.Detail));
    }
}
