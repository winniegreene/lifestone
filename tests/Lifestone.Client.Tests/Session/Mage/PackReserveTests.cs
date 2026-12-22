using DatReaderWriter.Enums;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Tests.Session.Fighter;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The slots kept free hold under a long hunt (docs/autopilot-rules.md, "Slots kept free"; docs/session.md section 145.5). Live, run-fresh-m6r16 2026-12-13: 62 wearables looted between the town visit's outfit search (11:28:21Z)
/// and 13:54Z were all held as outfit-held (74 pieces, 0 droppable), so the reserve could not be made whole and the wanted item meant the full-pack trip. Table tests that draw nothing.
/// </summary>
public sealed class PackReserveTests
{
    private const uint Armor = 0x2, Jewelry = 0x8, Misc = 0x80, Gem = 0x800, Component = 0x1000;
    private const uint Planned = 0x8C0E0001, RingDear = 0x8C0E0002, RingCheap = 0x8C0E0003, Ruby = 0x8C0E0004, Breast = 0x8C0E0005;
    private const string PlannedWhy = "kept: the outfit score wears it for the Caster Grounds";
    private const string UnweighedWhy = "kept: the outfit search before this sale did not have it (not appraised when the search began); the next search before a sale does";
    private const int Capacity = 1500;

    private static GameState Pack(params (uint Guid, uint Wcid, uint Type, uint Value, ushort Burden, string Name)[] items)
    {
        var r = new WorldActionRig();
        foreach (var i in items)
        {
            var o = LootRulesTests.Item(i.Type, i.Value, i.Burden, i.Guid, i.Name, i.Wcid);
            r.H.R.Reducer.OnCreateObject(r.H.R.Context, o.Created with { Weenie = o.Created.Weenie with { Header = o.Created.Weenie.Header | WeenieHeaderFlags.Container, ContainerId = WorldActionRig.Player, MaterialType = i.Guid == RingCheap ? 34u : null, Workmanship = i.Guid == RingCheap ? 6f : null } }, isUpdate: false);
        }

        r.H.Describe(new PlayerDescriptionMsg { Inventory = [.. items.Select(i => new ContentDesc(i.Guid, 0))] });
        r.PrivateInt(PlayerInventory.EncumbranceProperty, 1000);
        foreach (var i in items.Where(i => i.Type is Armor or Jewelry))
        {
            r.H.State.Appraisals.Add(KeepAsideRuleTests.Answer(i.Guid), 0);
        }

        return r.H.State;
    }

    private static GameState PackAtTheReserve() => Pack(
        (Planned, 9401, Jewelry, 900, 15, "Ring"), // a piece a planned outfit wears
        (RingDear, 9402, Jewelry, 3486, 15, "Ring"), // looted since the last search: no outfit weighs it
        (RingCheap, 9403, Jewelry, 120, 15, "Ring"),
        (Ruby, 9404, Gem, 2829, 5, "Red Jade")); // plain sell loot

    private static SaleContext HeldBook(SaleContext book) => book with
    {
        OutfitHolds = g => g == Planned ? PlannedWhy : null,
        OutfitUnweighed = g => g is RingDear or RingCheap ? UnweighedWhy : null,
    };

    [Fact]
    public void A_piece_held_only_for_the_next_outfit_search_is_sell_loot_the_fights_room_may_drop_and_a_planned_one_is_not()
    {
        var state = PackAtTheReserve();
        var ground = GroundCatalog.Get("tusker-barracks");
        var census = new Dictionary<string, int>(StringComparer.Ordinal);

        var loot = CantripRoom.SellLoot(state, HeldBook(CantripRoomTests.Book(state, ground, new KeepAsideRule(KeepAsideRule.ClimberDefault), new Dictionary<uint, Lifestone.Data.Magic.SpellInfo>())), census);

        Assert.Equal([RingDear, RingCheap, Ruby], loot.Select(l => l.Guid).Order().Where(g => g != Planned));
        Assert.DoesNotContain(loot, l => l.Guid == Planned); // a piece in a planned outfit is kept
        Assert.Equal(CantripRoom.UnweighedRule, loot.Single(l => l.Guid == RingCheap).Rule);
        Assert.Equal(2, census["sell loot, an outfit piece no search has weighed"]);
        Assert.Equal(1, census["pack rule outfit-held (keep)"]); // the planned ring
    }

    [Fact]
    public void An_unweighed_peridot_is_protected_even_while_waiting_for_an_Ust()
    {
        var state = PackAtTheReserve();
        var book = HeldBook(SaleContext.For(state, GroundCatalog.Get("tusker-barracks"), "Qwinnie", new Dictionary<uint, Lifestone.Data.Magic.SpellInfo>()));
        var goals = SalvageGoals.For(state);
        goals.State(SalvageMode.On, new Dictionary<uint, SalvageWant> { [34] = new(1, 5) });
        var census = new Dictionary<string, int>(StringComparer.Ordinal);
        Assert.DoesNotContain(CantripRoom.SellLoot(state, book, census), item => item.Guid == RingCheap);
        Assert.Equal(2, census["pack rule outfit-held (keep)"]);
        Assert.DoesNotContain("ready for salvage", census.Keys);
        Assert.Contains(CantripRoom.SellLoot(state, book), item => item.Guid == RingDear);
        goals.State(SalvageMode.Report, goals.Wants);
        Assert.Contains(CantripRoom.SellLoot(state, book), item => item.Guid == RingCheap);
    }

    [Fact]
    public void The_stations_room_for_a_refused_pick_up_reads_the_same_rule()
    {
        var state = PackAtTheReserve();
        var ground = GroundCatalog.Get("tusker-barracks");

        var loot = CantripRoom.SellLoot(state, HeldBook(SaleContext.For(state, ground, "Amy", new Dictionary<uint, Lifestone.Data.Magic.SpellInfo>())));

        Assert.Contains(loot, l => l.Guid == RingCheap);
        Assert.DoesNotContain(loot, l => l.Guid == Planned);
        Assert.Equal(RingCheap, MageLootRules.SlotDrops(loot, 0, 1)[0].Guid); // the lowest value goes
    }

    [Fact]
    public void A_wanted_item_at_the_reserve_is_taken_and_the_lowest_piece_dropped_with_no_trip_and_a_pea_is_left()
    {
        var state = PackAtTheReserve();
        var ground = GroundCatalog.Get("tusker-barracks");
        var loot = CantripRoom.SellLoot(state, HeldBook(CantripRoomTests.Book(state, ground, new KeepAsideRule(KeepAsideRule.ClimberDefault), new Dictionary<uint, Lifestone.Data.Magic.SpellInfo>())));
        var mote = new MageLootItem(1, "Pyreal Mote", Misc, 10, 1, KeepAside: MageLootRules.QuestWantPrefix + "6353"); // max stack 1: it needs a slot
        var pea = new MageLootItem(2, "Iron Pea", Component, 2500, 10);
        var rules = new MageLootRules(new MageLootThresholds { SlotsKeptFree = 3 });

        var plan = rules.Plan("Corpse of Nubilous Golem", "Amy", [mote, pea], 0, Capacity, freeSlots: 3, sellLoot: loot);

        Assert.Equal([1u], plan.Kept); // the wanted item may use the reserve; the pea, plain sell loot, does not
        Assert.Equal(MageLootVerdict.Slots, plan.VerdictOf(2));
        Assert.Equal([RingCheap], plan.Drops.Select(d => d.Loot.Guid)); // one slot back, the lowest value
        Assert.All(plan.Drops, d => Assert.True(d.Reserve));
        Assert.Empty(plan.Shorts);
        Assert.DoesNotContain(plan.RoomLines(), l => l.StartsWith("loot: NO ROOM", StringComparison.Ordinal));
    }
}
