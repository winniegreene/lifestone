using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Session.Scenarios;

/// <summary>What a character file's character cannot hold (<see cref="DoraItemCheck"/>), with the retail SkillTable's formulas and hand-made items. The growth, the plan and the build ask it (<see cref="DoraGrowDatTests"/>).</summary>
public sealed class DoraItemCheckDatTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint Sword = 11, LightWeapons = 45;

    /// <summary>Level 40 with Strength 190 and Coordination 140, so Heavy Weapons is 110 + 10 + 153 = 273, and Light Weapons, untrained, is 110.</summary>
    private static DoraCopySheet Sheet(params CharacterItem[] items) => new("Source", 0x50000123, 40, 23_000_000, 0, 0)
    {
        Attributes = [.. CharacterBuild.AttributeNames.Select(a => new DoraCopyStat(a.Id, 100, a.Id == MageTemplate.Strength ? 90 : a.Id == MageTemplate.Coordination ? 40 : 0, 0))],
        Vitals = [new(MageTemplate.MaxHealth, 0, 0, 0), new(MageTemplate.MaxStamina, 0, 0, 0), new(MageTemplate.MaxMana, 0, 0, 0)],
        Skills = [new(FighterTemplate.HeavyWeapons, 10, 153, 0, HeadlessCharacter.SpecializedSkill), new(LightWeapons, 0, 0, 0, 1), new(MageTemplate.CreatureEnchantment, 0, 0, 0, 1)],
        Items = items,
    };

    private static CharacterItem Item(CharacterItemPlace place, bool pack, params (ushort Id, int Value)[] ints) =>
        new(1, 501, 6, "Blade", place, 0, place == CharacterItemPlace.Worn ? 0x100000u : 0, pack, 0, [.. ints.Select(i => new ItemRow(ItemRowKind.Int, i.Id, Whole: i.Value))]);

    private string Answer(DoraCopySheet sheet)
    {
        try
        {
            return string.Join('\n', DoraItemCheck.Check(sheet, SkillTableData.Load(fixture.Dats)));
        }
        catch (ArgumentException refused)
        {
            return "REFUSED " + refused.Message;
        }
    }

    /// <summary>
    /// ACE's wield requirements (<c>Player.CheckWieldRequirement</c>, Player_Inventory.cs:2126-2229) one kind a row: a base value, a level and a training it lacks are refused with the need and the value; a value with the buffs in it is
    /// open; a kind no built character meets is refused as unread. A weapon of a retired skill reads the highest of the three melee skills.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(2, FighterTemplate.HeavyWeapons, 273, "")]
    [InlineData(2, FighterTemplate.HeavyWeapons, 325, "REFUSED Source at level 40 cannot hold the file's items: Blade (501), worn at 0x100000: wield: skill 44 base 273 < 325 (")]
    [InlineData(2, Sword, 273, "")]
    [InlineData(2, Sword, 274, "REFUSED Source at level 40 cannot hold the file's items: Blade (501), worn at 0x100000: wield: skill 11 base 273 < 274 (")]
    [InlineData(2, LightWeapons, 200, "REFUSED Source at level 40 cannot hold the file's items: Blade (501), worn at 0x100000: wield: skill 45 base 110 < 200 (")]
    [InlineData(4, MageTemplate.Strength, 200, "REFUSED Source at level 40 cannot hold the file's items: Blade (501), worn at 0x100000: wield: Strength (base) 190 < 200 (")]
    [InlineData(7, 0, 40, "")]
    [InlineData(7, 0, 41, "REFUSED Source at level 40 cannot hold the file's items: Blade (501), worn at 0x100000: wield: level 40 < 41 (")]
    [InlineData(8, MageTemplate.CreatureEnchantment, 2, "REFUSED Source at level 40 cannot hold the file's items: Blade (501), worn at 0x100000: wield: skill 31 class 1 < 2 (")]
    [InlineData(9, 287, 1, "REFUSED Source at level 40 cannot hold the file's items: Blade (501), worn at 0x100000: a wield requirement of type 9 (skill 287, 1) this code does not read")]
    [InlineData(1, FighterTemplate.HeavyWeapons, 273, "")]
    [InlineData(1, FighterTemplate.HeavyWeapons, 280, "TODO(dora-wield-buffed): Blade (501), worn at 0x100000: wield: skill 44 current 273 < 280 (")]
    [InlineData(3, MageTemplate.Strength, 200, "TODO(dora-wield-buffed): Blade (501), worn at 0x100000: wield: Strength (current) 190 < 200 (")]
    public void A_worn_piece_is_judged_by_the_sheet(int kind, uint skill, int need, string answer)
    {
        var said = Answer(Sheet(Item(CharacterItemPlace.Worn, false, (158, kind), (159, (int)skill), (160, need))));
        Assert.True(answer.Length == 0 ? said.Length == 0 : said.StartsWith(answer, StringComparison.Ordinal), said);
        Assert.Empty(Answer(Sheet(Item(CharacterItemPlace.Main, false, (158, kind), (159, (int)skill), (160, need))))); // in the pack it asks nothing
    }

    /// <summary>A second requirement is a refusal where the first is open, every piece it cannot hold is named, and a piece made for another heritage is none for the one the build creates.</summary>
    [RequiresDatsFact]
    public void Every_piece_that_cannot_be_worn_is_named()
    {
        var said = Answer(Sheet(
            Item(CharacterItemPlace.Worn, false, (158, 1), (159, 44), (160, 280), (270, 2), (271, 44), (272, 325)),
            Item(CharacterItemPlace.Worn, false, (324, 5)) with { Name = "Coat", Wcid = 502, Slot = 0x1E00 }));
        Assert.StartsWith("REFUSED Source at level 40 cannot hold the file's items: Blade (501), worn at 0x100000: wield: skill 44 base 273 < 325 (", said, StringComparison.Ordinal);
        Assert.EndsWith("; Coat (502), worn at 0x1E00: made for heritage 5, and the build creates heritage 1", said, StringComparison.Ordinal);
        Assert.Contains("(skill 44 is Heavy Weapons)", said, StringComparison.Ordinal);
    }

    /// <summary>The main pack's 102 slots (ItemsCapacity, PropertyInt 6 of weenie 1): a side pack and a focus take none, and a character that wears something needs one of them while its worn pieces are built.</summary>
    [RequiresDatsTheory]
    [InlineData(102, false, "")]
    [InlineData(103, false, "REFUSED Source at level 40 cannot hold the file's items: the main pack: 103 loose items, and it holds 102")]
    [InlineData(101, true, "")]
    [InlineData(102, true, "REFUSED Source at level 40 cannot hold the file's items: the main pack: 102 loose items, and it holds 101 (102 slots, one kept for the pieces to be worn, which are built in the pack)")]
    public void The_main_pack_has_to_hold_the_loose_items(int loose, bool worn, string answer) =>
        Assert.Equal(answer, Answer(Sheet([
            .. Enumerable.Repeat(Item(CharacterItemPlace.Main, false), loose), .. Enumerable.Repeat(Item(CharacterItemPlace.Main, true), 3), .. Enumerable.Repeat(Item(CharacterItemPlace.Main, false) with { Rows = [new(ItemRowKind.Bool, 81, 1)] }, 4), .. Enumerable.Repeat(Item(CharacterItemPlace.Pack, false), 24),
            .. Enumerable.Repeat(Item(CharacterItemPlace.Worn, false), worn ? 1 : 0)])));
}
