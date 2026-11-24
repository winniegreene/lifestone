using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The salvage window's texts: the result lines of <c>ClientUISystem::Handle_Inventory__Recv_SalvageOperationsResultData</c> (11.6096 0x005663C0)
/// with <c>GenerateMaterialsSalvagedString</c> (0x005660A0), <c>GenerateNonSuitablesString</c> (0x00566220) and <c>AppraisalSystem::SkillToString</c> (0x005B5AE0).
/// </summary>
public sealed class SalvageTextTests
{
    private static readonly Func<uint, string?> Names = static m => m switch { 75 => "Oak", 53 => "Armoredillo Hide", 21 => "Gold", _ => null };

    private static SalvageResults Of(uint skill, int aug, uint[] notSalvageable, params (uint Material, double Workmanship, uint Units)[] results) =>
        new(skill, [.. notSalvageable], [.. results.Select(static r => new SalvageResultLine(r.Material, r.Workmanship, r.Units))], aug, 0);

    [Fact]
    public void One_two_and_three_materials_take_retail_s_separators()
    {
        Assert.Equal(["You obtain 12 Oak (ws 8.00) using your knowledge of Salvaging."], SalvageText.ResultLines(Of(40, 0, [], (75, 8, 12)), Names, static _ => null));
        Assert.Equal("12 Oak (ws 8.00) and 3 Armoredillo Hide (ws 7.50)", SalvageText.Materials(Of(40, 0, [], (75, 8, 12), (53, 7.5, 3)), Names));
        Assert.Equal("12 Oak (ws 8.00), 3 Armoredillo Hide (ws 7.50) and 1 Gold (ws 1.25)", SalvageText.Materials(Of(40, 0, [], (75, 8, 12), (53, 7.5, 3), (21, 1.25, 1)), Names));
    }

    [Fact]
    public void An_unnamed_material_is_Unknown_and_the_workmanship_has_two_places_in_the_invariant_culture()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            Assert.Equal("4 Unknown (ws 6.13)", SalvageText.Materials(Of(40, 0, [], (99, 6.125000001, 4)), Names));
            Assert.Equal("4 Oak (ws 0.12)", SalvageText.Materials(Of(40, 0, [], (75, 0.125, 4)), Names)); // 0.125 is exact in binary: .NET's F2 takes the even neighbour; the tie rule of retail's C runtime is not read (TODO(salvage-ws-tie) in notes)
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void The_aug_sentence_follows_the_skill()
    {
        Assert.Equal(
            ["You obtain 12 Oak (ws 8.00) using your knowledge of Salvaging. Your augmentation has given you a return bonus of 50%!"],
            SalvageText.ResultLines(Of(40, 50, [], (75, 8, 12)), Names, static _ => null));
    }

    [Fact]
    public void The_not_suitable_line_names_the_known_objects_only()
    {
        Func<uint, string?> objects = static g => g switch { 1 => "Axe", 2 => "Mace", _ => null };

        Assert.Equal([" The following were not suitable for salvaging: Axe, Mace."], SalvageText.ResultLines(Of(40, 0, [1, 3, 2]), Names, objects));
        Assert.Empty(SalvageText.ResultLines(Of(40, 0, [3]), Names, objects)); // retail adds an empty string; Lifestone adds nothing
        Assert.Equal(["Salvaging Failed!"], SalvageText.ResultLines(Of(40, 0, []), Names, objects));
    }

    [Fact]
    public void Every_skill_word_is_the_decompile_s_and_others_are_empty()
    {
        var expected = new Dictionary<uint, string>
        {
            [0x01] = "Axe", [0x02] = "Bow", [0x03] = "Crossbow", [0x04] = "Dagger", [0x05] = "Mace", [0x06] = "Melee Defense", [0x07] = "Missile Defense", [0x08] = "Sling",
            [0x09] = "Spear", [0x0A] = "Staff", [0x0B] = "Sword", [0x0C] = "Thrown Weapon", [0x0D] = "Unarmed Combat", [0x0E] = "Arcane Lore", [0x0F] = "Magic Defense",
            [0x10] = "Mana Conversion", [0x11] = "Spellcraft", [0x12] = "Item Tinkering", [0x13] = "Person Appraisal", [0x14] = "Deception", [0x15] = "Healing", [0x16] = "Jump",
            [0x17] = "Lockpick", [0x18] = "Run", [0x19] = "Awareness", [0x1A] = "Armor Repair", [0x1B] = "Creature Appraisal", [0x1C] = "Weapon Tinkering",
            [0x1D] = "Armor Tinkering", [0x1E] = "Magic Item Tinkering", [0x1F] = "Creature Enchantment", [0x20] = "Item Enchantment", [0x21] = "Life Magic",
            [0x22] = "War Magic", [0x23] = "Leadership", [0x24] = "Loyalty", [0x25] = "Fletching", [0x26] = "Alchemy", [0x27] = "Cooking", [0x28] = "Salvaging",
            [0x29] = "Two Handed Combat", [0x2A] = "Gearcraft", [0x2B] = "Void Magic", [0x2C] = "Heavy Weapons", [0x2D] = "Light Weapons", [0x2E] = "Finesse Weapons",
            [0x2F] = "Missile Weapons", [0x31] = "Dual Wield", [0x32] = "Recklessness", [0x33] = "Sneak Attack", [0x34] = "Dirty Fighting", [0x35] = "Challenge", [0x36] = "Summoning",
        };

        for (uint s = 0; s <= 0x40; s++)
        {
            Assert.Equal(expected.GetValueOrDefault(s, string.Empty), SalvageText.SkillWord(s));
        }

        Assert.Equal("You obtain 2 Oak (ws 8.00) using your knowledge of .", SalvageText.ResultLines(Of(0x30, 0, [], (75, 8, 2)), Names, static _ => null)[0]);
    }

    [Fact]
    public void The_window_lines_and_the_lock_lines_take_the_name()
    {
        Assert.Equal("Adding contents of Backpack", SalvageText.AddingContents("Backpack"));
        Assert.Equal("You are trading the Axe, it cannot be dropped", TradeLockText.For(TradeLockText.DropFormat, "Axe"));
        Assert.Equal("The Axe is being traded", TradeLockText.For(TradeLockText.MoveFormat, "Axe"));
        Assert.Equal("You can't use the Axe on an item you are trading", TradeLockText.For(TradeLockText.TargetFormat, "Axe"));
        Assert.Equal("You cannot use the Axe because you are trading it", TradeLockText.For(TradeLockText.UseFormat, "Axe"));
        Assert.Equal("You cannot merge items while they are being traded.", TradeLockText.Merge);
        Assert.Empty(Of(40, 0, []).NotSalvageable);
    }
}
