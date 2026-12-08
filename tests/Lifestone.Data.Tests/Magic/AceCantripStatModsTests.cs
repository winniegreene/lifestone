using Lifestone.Data.Magic;

namespace Lifestone.Data.Tests.Magic;

/// <summary>
/// The cantrip extract's values (<see cref="AceCantripStatMods"/>): each row's <c>stat_Mod_Val</c> as the world's spell table holds it, read with the SELECT the file's <c>_source</c> names. The rows below are that SELECT's output.
/// </summary>
public sealed class AceCantripStatModsTests
{
    public static TheoryData<uint, string, uint, uint, double> Rows => new()
    {
        // War Magic Aptitude: a skill row (0x9010: skill, one stat, additive), key 34 War Magic
        { 2569, "Minor War Magic Aptitude", 0x9010, 34, 5 },
        { 2534, "Major War Magic Aptitude", 0x9010, 34, 15 },
        { 4715, "Epic War Magic Aptitude", 0x9010, 34, 25 },
        { 6075, "Legendary War Magic Aptitude", 0x9010, 34, 35 },

        // Armor: body armour (0xA080: body armour value, several stats, additive), no key
        { 2578, "Minor Armor", 0xA080, 0, 20 },
        { 2571, "Major Armor", 0xA080, 0, 40 },
        { 4911, "Epic Armor", 0xA080, 0, 60 },
        { 6102, "Legendary Armor", 0xA080, 0, 80 },

        // a ward: a float row (0x5008: float, one stat, multiplicative) on PropertyFloat ResistCold 68, the factor as stored
        { 2619, "Minor Frost Ward", 0x5008, 68, 0.9 },
        { 2612, "Major Frost Ward", 0x5008, 68, 0.85 },
        { 4676, "Epic Frost Ward", 0x5008, 68, 0.8 },
        { 6083, "Legendary Frost Ward", 0x5008, 68, 0.75 },

        // an attribute row (0x9001: attribute, one stat, additive), key 5 Focus
        { 2574, "Major Focus", 0x9001, 5, 15 },
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void A_cantrip_reads_its_type_key_and_value_as_the_world_table_holds_them(uint id, string name, uint type, uint key, double value)
    {
        Assert.Equal(new CantripStatMod(id, name, type, key, value), AceCantripStatMods.Of(id));
    }

    [Fact]
    public void Every_row_of_the_extract_holds_a_value()
    {
        Assert.Equal(310, AceCantripStatMods.ById.Count);
        Assert.All(AceCantripStatMods.ById.Values, r => Assert.True(r.Value != 0, r.Name)); // no row of the SELECT reads 0
    }

    [Fact]
    public void A_row_without_a_value_is_refused_by_name()
    {
        var e = Assert.Throws<InvalidDataException>(() => AceCantripStatMods.Parse("""{"spells": [{"id": 1, "name": "Minor Nothing", "type": 36880, "key": 34}]}"""));
        Assert.Contains("spell 1 has no value", e.Message, StringComparison.Ordinal);
    }
}
