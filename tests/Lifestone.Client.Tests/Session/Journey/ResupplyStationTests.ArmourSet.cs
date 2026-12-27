using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Autopilot;
using DatReaderWriter.Enums;
using Lifestone.Data.Magic;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The town visit's part of the owner's armour rule (<c>ResupplyStation.ArmourSet.cs</c>) over the scripted floor home: the climber in the Pathwarden Robe and gauntlets holds a full suit of cantrip armour in her pack. One piece
/// alone never takes the robe off (it is kept for a whole set); the whole-set search finds the suit, the robe and gauntlets come off and the suit goes on as one act, and the check after reads every piece worn and no part bare.
/// A piece ACE refuses undoes the swap: the robe goes back on.
/// </summary>
public sealed partial class ResupplyStationTests
{
    private const uint MinorFocusSpell = 2581, MinorWillpowerSpell = 2584, MinorEnduranceSpell = 2580, MinorStrengthSpell = 2583, MinorQuicknessSpell = 2582;

    /// <summary>The suit: each piece's EquipMask and ClothingPriority (ACE's), and one cantrip each, named Major (a kept piece needs a Major or better, the owner's ruling of 2026-11-28; the ids are the cantrip extract's Minor rows).</summary>
    private static List<uint> OwnSuit(FloorHome f)
    {
        var suit = new (string Name, uint Valid, uint Coverage, uint Spell)[]
        {
            ("Cantrip Coat", 0x200 | 0x400 | 0x800 | 0x1000, 0x3C00, MinorFocusSpell),
            ("Cantrip Leggings", 0x2000 | 0x4000, 0x300, MinorWillpowerSpell),
            ("Cantrip Helm", 0x1, 0x4000, MinorEnduranceSpell),
            ("Cantrip Gloves", 0x20, 0x8000, MinorStrengthSpell),
            ("Cantrip Boots", 0x100, 0x10000, MinorQuicknessSpell),
        };
        var guids = new List<uint>();
        foreach (var (name, valid, coverage, spell) in suit)
        {
            var g = f.Home.OwnPiece(name, 9300, valid, coverage);
            f.Spells[g] = [spell];
            f.Ints[g] = new() { [28] = 100, [107] = 1_000, [108] = 1_000 };
            guids.Add(g);
        }

        f.Ints[f.Robe] = new() { [28] = 50, [107] = 1_000, [108] = 1_000 }; // the robe's own armour: a part it covers is never left bare
        f.Home.Vendor.R.Raw(AceM3Writers.PublicUpdatePropertyInt(200, f.Robe, 4, 0x17F00)); // its ClothingPriority, as ACE sends it (the sprint's log: 0x17F00)
        return guids;
    }

    /// <summary>The spell table's rows the suit's cantrips are named by (the world database's names for the extract's ids).</summary>
    private static Dictionary<uint, SpellInfo> SuitSpells() => new[] { (MinorFocusSpell, "Major Focus"), (MinorWillpowerSpell, "Major Willpower"), (MinorEnduranceSpell, "Major Endurance"), (MinorStrengthSpell, "Major Strength"), (MinorQuicknessSpell, "Major Quickness") }
        .ToDictionary(s => s.Item1, s => WorldActionRig.Spell(s.Item1, SpellType.Enchantment) with { Name = s.Item2 });

    [Fact]
    public void A_full_suit_of_cantrip_armour_in_her_pack_goes_on_in_the_robes_place_as_one_swap()
    {
        var f = new FloorHome(gauntlets: false);
        f.OwnSpareWand();
        var suit = OwnSuit(f);
        var run = f.Home.Start(new ResupplyOptions(true, () => [], Gear: true), SuitSpells());

        Assert.Equal(ScenarioStatus.Succeeded, f.Run(run));

        var all = string.Join("\n", f.Home.Lines.Where(l => l.Contains("armour set", StringComparison.Ordinal) || l.Contains("Helm", StringComparison.Ordinal) || l.Contains("Boots", StringComparison.Ordinal)));
        Assert.True(run.ArmourSet == "worn", all);
        Assert.True(f.Home.Logged("but it would leave her body unarmoured where it covers"), all); // the single-piece judge never takes it off alone: a Major piece's great-cantrips branch holds it
        Assert.True(f.Home.Logged("armour set: wear: "), all);
        Assert.True(f.Home.Logged("armour set: swap done: check after: every one of the 5 pieces is worn and no part of the body is bare"), all);
        Assert.All(suit, g => Assert.Equal(InventoryPlaceKind.Equipped, f.Inventory.Find(g).Kind));
        Assert.NotEqual(InventoryPlaceKind.Equipped, f.Inventory.Find(f.Robe).Kind);
        Assert.True(f.Inventory.Contains(f.Robe)); // in the pack, for its return to its giver
        Assert.Equal(0u, GearFloor.BareParts(SelfEquipJudge.Worn(f.Home.Vendor.State)));
        Assert.Equal(ArmourSetKind.None, ArmourSetMemory.For(f.Home.Vendor.State).Plan.Kind); // done: the trip's later stops have nothing to fetch
        Assert.Contains(ArmourSetMemory.For(f.Home.Vendor.State).TakeEvents(), e => e == new ArmourStoreEvent(ArmourStoreEventKind.SetWorn, 5));
    }

    [Fact]
    public void A_piece_ACE_refuses_undoes_the_swap_and_the_robe_is_worn_again()
    {
        var f = new FloorHome(gauntlets: false);
        f.OwnSpareWand();
        var suit = OwnSuit(f);
        f.RefuseOnly.Add(suit[4]); // the boots' wield refused: the feet would be bare
        var run = f.Home.Start(new ResupplyOptions(true, () => [], Gear: true), SuitSpells());

        f.Run(run);

        var all = string.Join("\n", f.Home.Lines.Where(l => l.Contains("armour set", StringComparison.Ordinal)));
        Assert.True(run.ArmourSet == "failed", all);
        Assert.True(f.Home.Logged("armour set: swap: recovery=armour-set-undo: 'Cantrip Boots' would not go on"), all);
        Assert.Equal(f.Robe, f.Inventory.EquippedAt(0x7F00)); // never left bare
        Assert.DoesNotContain(SelfEquipJudge.Worn(f.Home.Vendor.State), w => w.Name is "Cantrip Coat" or "Cantrip Leggings" or "Cantrip Helm" or "Cantrip Boots");
    }

    /// <summary>The two villas of one landblock: the visit counts the owned house's unread chests, and what was seen in the neighbour's changes nothing.</summary>
    [Theory]
    [InlineData(1423u, 1422u)]
    [InlineData(1422u, 1423u)]
    public void The_armour_set_says_which_of_the_owned_houses_chests_are_unread(uint owned, uint neighbour)
    {
        var f = new FloorHome(gauntlets: false);
        f.OwnSpareWand();
        OwnSuit(f);
        var state = f.Home.Vendor.State;
        VillaRig.Owned(f.Home.Vendor, f.Home.Vendor.H.R.Clock.Time.GetUtcNow(), VillaFacts.Houses.Single(h => h.HouseId == owned));
        var chests = VillaChestMemory.For(state);
        foreach (var chest in VillaFacts.Houses.Single(h => h.HouseId == neighbour).Chests)
        {
            chests.Saw(chest.Guid, []);
        }

        chests.Saw(VillaFacts.Houses.Single(h => h.HouseId == owned).Chests[0].Guid, []);

        Assert.Equal(ScenarioStatus.Succeeded, f.Run(f.Home.Start(new ResupplyOptions(true, () => [], Gear: true), SuitSpells())));

        Assert.True(f.Home.Logged("TODO(m6-armour-villa-unread): 1 of the villa's 2 chests are unread this session"), string.Join("\n", f.Home.Lines.Where(l => l.Contains("armour set", StringComparison.Ordinal))));
    }
}
