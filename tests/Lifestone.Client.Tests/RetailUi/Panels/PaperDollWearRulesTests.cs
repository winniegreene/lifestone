using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Selection;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Tests.Session;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// Retail's wear legality on the paperdoll (retail-gap slice S16): <c>CPlayerSystem::AutoWearIsLegal</c> (11.6096 0x0055FCB0) with synthetic clothing priorities (the stand-in sends none, so these verdicts are proven here only),
/// and retail's item name rule <c>ACCWeenieObject::GetObjectName</c> (0x0058F510) the wear lines and the slot tooltips use.
/// </summary>
public sealed class PaperDollWearRulesTests
{
    private const uint Player = ReducerHarness.PlayerGuid;
    private const uint Shirt = 0x80000301;
    private const uint Robe = 0x80000302;
    private const uint Cap = 0x80000303;
    private const uint Ring = 0x80000304;
    private const uint Tunic = 0x80000305;
    private const uint Wand = 0x80000306;
    private uint _event;

    private static CreateObjectMsg Item(uint guid, string name, uint valid, uint? priority)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: name);
        return basis with { Weenie = basis.Weenie with { ItemType = 0x4, ContainerId = Player, ValidLocations = valid, Priority = priority } };
    }

    private ReducerHarness World()
    {
        var h = new ReducerHarness();
        h.EnterWorld();
        foreach (var (guid, name, valid, priority) in new (uint, string, uint, uint?)[]
                 {
                     (Shirt, "Shirt", 0x2 | 0x8 | 0x10, 0x8), // chest, upper arm, lower arm wear: priority 8 (shirt layer)
                     (Robe, "Robe", 0x2 | 0x8 | 0x10 | 0x4, 0x8), // overlaps the shirt's priority
                     (Cap, "Cap", 0x1, 0x4000),
                     (Ring, "Ring", 0x40000 | 0x80000, null),
                     (Tunic, "Tunic", 0x2, null), // no priority: never conflicts
                     (Wand, "Wand", 0x01000000, null),
                 })
        {
            h.Reducer.OnCreateObject(h.Context, Item(guid, name, valid, priority), isUpdate: false);
        }

        return h;
    }

    private void Wear(ReducerHarness h, uint item, uint location) =>
        h.Reducer.OnWieldObject(h.Context, new GameEventHeader(Player, ++_event, 0x0023), new WieldObjectEvent(item, location));

    [Fact]
    public void An_item_without_an_overlapping_priority_is_legal_even_when_it_is_worn_already()
    {
        var h = World();
        Assert.Equal(WearVerdict.Legal, PaperDollWearRules.AutoWearIsLegal(h.State, Shirt, out var blocker));
        Assert.Equal(0u, blocker);
        Wear(h, Tunic, 0x2);
        Assert.Equal(WearVerdict.Legal, PaperDollWearRules.AutoWearIsLegal(h.State, Tunic, out _)); // worn, priority 0: legal (retail asks the server again)
        Assert.Equal(WearVerdict.Legal, PaperDollWearRules.AutoWearIsLegal(h.State, Shirt, out _)); // the tunic sends no priority
    }

    [Fact]
    public void A_weapon_or_a_ring_is_not_wearable_on_the_body_even_when_worn()
    {
        var h = World();
        Wear(h, Ring, 0x80000);
        Assert.Equal(WearVerdict.NotWearable, PaperDollWearRules.AutoWearIsLegal(h.State, Ring, out _)); // "You can't put that item there", not "already worn"
        Assert.Equal(WearVerdict.NotWearable, PaperDollWearRules.AutoWearIsLegal(h.State, Wand, out _));
        Assert.Equal(WearVerdict.NotWearable, PaperDollWearRules.AutoWearIsLegal(h.State, 0x7FFFFFFF, out _)); // no such object
        Assert.Null(PaperDollWearRules.Notice(WearVerdict.NotWearable, "Ring"));
    }

    [Fact]
    public void A_worn_item_with_an_overlapping_priority_is_blocked_by_itself_and_another_names_the_item_that_covers_it()
    {
        var h = World();
        Wear(h, Shirt, 0x2 | 0x8 | 0x10);
        Assert.Equal(WearVerdict.BlockedBySelf, PaperDollWearRules.AutoWearIsLegal(h.State, Shirt, out var blocker));
        Assert.Equal(Shirt, blocker);
        Assert.Equal("The Shirt is already being worn", PaperDollWearRules.Notice(WearVerdict.BlockedBySelf, "Shirt"));

        Assert.Equal(WearVerdict.Covered, PaperDollWearRules.AutoWearIsLegal(h.State, Robe, out blocker));
        Assert.Equal(Shirt, blocker);
        Assert.Equal("You must remove your Shirt to wear that", PaperDollWearRules.Notice(WearVerdict.Covered, "Shirt"));

        Assert.Equal(WearVerdict.Legal, PaperDollWearRules.AutoWearIsLegal(h.State, Cap, out _)); // its own priority overlaps nothing worn
    }

    [Fact]
    public void An_overlap_with_no_worn_item_at_the_items_locations_is_refused_without_a_word()
    {
        var h = World();
        Wear(h, Shirt, 0x2 | 0x8 | 0x10);
        var other = Item(0x80000310, "Leggings", 0x40 | 0x200, 0x8); // the shirt's priority, but pants and chest-armour locations the shirt does not hold
        h.Reducer.OnCreateObject(h.Context, other, isUpdate: false);
        Assert.Equal(WearVerdict.RefusedSilently, PaperDollWearRules.AutoWearIsLegal(h.State, other.Guid, out var blocker));
        Assert.Equal(0u, blocker);
        Assert.Null(PaperDollWearRules.Notice(WearVerdict.RefusedSilently, null));
    }
}
