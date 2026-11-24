using DatReaderWriter.DBObjs;
using Lifestone.Data.Dat;
using Xunit.Abstractions;

namespace Lifestone.Data.Tests.Dat;

/// <summary>
/// The client's material names and component packs (<see cref="ItemEnumMaps"/>): the DualEnumIDMaps of enums 1 and 5 in the master map's group 0x10000001 (<c>MaterialTypeToString</c> 11.6096 0x005CE450,
/// <c>IsComponentPack</c> 0x00589230). Synthetic records for the table order, the underscore rule and the id-to-enum reading; the user's dats for the names and the packs. The material numbers are ACE's
/// <c>MaterialType</c> (ACE.Entity/Enum/MaterialType.cs); the packs are the five foci, ACE's weenies 15268 to 15271 and 43173 ("pack...essence", a read-only SELECT of ace_world.weenie); weenie class 1 is
/// ACE's "human", which every character is (CharacterHandler.cs 86-110).
/// </summary>
public sealed class ItemEnumMapsTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    [RequiresDatsFact]
    public void Both_maps_resolve_through_the_master_map_to_their_dual_maps()
    {
        Assert.True(fixture.Dats.EnumMaps.TryResolve(ItemEnumMaps.Group, ItemEnumMaps.MaterialEnum, out var materials));
        Assert.True(fixture.Dats.EnumMaps.TryResolve(ItemEnumMaps.Group, ItemEnumMaps.ComponentPackEnum, out var packs));
        Assert.True(fixture.Dats.TryGetPortal<DualEnumIDMap>(materials, out _), $"0x{materials:X8} is not a DualEnumIDMap");
        Assert.True(fixture.Dats.TryGetPortal<DualEnumIDMap>(packs, out _), $"0x{packs:X8} is not a DualEnumIDMap");
        Assert.Equal(0x27000000u, materials); // the record ACE's RecipeManager reads as the material names
        Assert.Equal(0x27000003u, packs); // the school-to-focus map, which SchoolOfMagic2WCID reads as enum 4

        var maps = ItemEnumMaps.Load(fixture.Dats);
        Assert.True(maps.MaterialsResolved);
        Assert.True(maps.ComponentPacksResolved);
        output.WriteLine($"materials={maps.MaterialCount} packs={string.Join(',', maps.ComponentPacks.Order())}");
        Assert.DoesNotContain(Enumerable.Range(0, 0x60).Select(i => maps.MaterialName((uint)i)).OfType<string>(), static n => n.Contains('_'));
    }

    [RequiresDatsFact]
    public void The_dats_material_map_holds_no_empty_name_in_either_table()
    {
        // An empty client name would hide the internal one (EnumIDMap::GetName, 11.6096 0x00415C90) and retail would write an empty word and a space before the object's name; the user's dats hold none.
        Assert.True(fixture.Dats.EnumMaps.TryResolve(ItemEnumMaps.Group, ItemEnumMaps.MaterialEnum, out var did));
        Assert.True(fixture.Dats.TryGetPortal<DualEnumIDMap>(did, out var map));
        Assert.NotEmpty(map.ClientEnumToName);
        Assert.DoesNotContain(map.ClientEnumToName, static e => string.IsNullOrEmpty(e.Value.Value));
        Assert.DoesNotContain(map.ServerEnumToName, static e => string.IsNullOrEmpty(e.Value.Value));
        output.WriteLine($"client names={map.ClientEnumToName.Count} internal names={map.ServerEnumToName.Count}");
    }

    [RequiresDatsTheory]
    [InlineData(0x01u, "Ceramic")]
    [InlineData(0x0Fu, "Black Garnet")] // an '_' in the dat
    [InlineData(0x35u, "Armoredillo Hide")]
    [InlineData(0x3Cu, "Gold")]
    [InlineData(0x4Bu, "Oak")]
    [InlineData(0x00u, "Undef")] // the dat names 0 too; GetObjectName and the salvage window never ask for it
    [InlineData(0x4Eu, null)] // past the last material
    [InlineData(0xFFFFu, null)]
    public void The_dats_name_the_materials_as_ace_does(uint material, string? expected) => Assert.Equal(expected, ItemEnumMaps.Load(fixture.Dats).MaterialName(material));

    [RequiresDatsTheory]
    [InlineData(15268u, true)] // Foci of Enchantment
    [InlineData(15269u, true)] // Foci of Artifice
    [InlineData(15270u, true)] // Foci of Verdancy
    [InlineData(15271u, true)] // Foci of Strife
    [InlineData(43173u, true)] // Foci of Shadow
    [InlineData(0u, false)] // the Undef entry maps to data id 0, which no object has
    [InlineData(1u, false)] // a character: the map's enums 1 to 5 are keys, not weenie classes
    [InlineData(2u, false)]
    [InlineData(5u, false)]
    [InlineData(628u, false)] // the Handy Healing Kit
    public void A_component_pack_is_a_weenie_class_the_map_names_as_a_data_id(uint weenieClass, bool pack)
    {
        var maps = ItemEnumMaps.Load(fixture.Dats);
        Assert.Equal(pack, maps.IsComponentPack(weenieClass));
        Assert.Equal(5, maps.ComponentPackCount);
    }

    [Fact]
    public void The_client_names_come_before_the_internal_ones_and_the_packs_are_the_values_of_both_id_tables()
    {
        var materials = new DualEnumIDMap();
        materials.ClientEnumToName[75] = "Oak";
        materials.ServerEnumToName[75] = "Not_Oak";
        materials.ServerEnumToName[53] = "Armoredillo_Hide";
        materials.ClientEnumToName[9] = string.Empty;
        materials.ServerEnumToName[9] = "Hidden";
        var packs = new DualEnumIDMap();
        packs.ClientEnumToID[0] = 0;
        packs.ClientEnumToID[1] = 15271;
        packs.ServerEnumToID[2] = 43173;
        packs.ServerEnumToID[1] = 99999;
        var maps = ItemEnumMaps.From(materials, packs);

        // SpellComponentTable::SchoolOfMagic2WCID over EnumIDMap::EnumToDID (11.6096 0x00415C10): the client's table wins, the internal one fills the rest.
        Assert.Equal(15271u, maps.SchoolFocus(1));
        Assert.Equal(43173u, maps.SchoolFocus(2));
        Assert.Equal(0u, maps.SchoolFocus(3));

        Assert.Equal("Oak", maps.MaterialName(75));
        Assert.Equal("Armoredillo Hide", maps.MaterialName(53));
        Assert.Equal(string.Empty, maps.MaterialName(9)); // EnumIDMap::GetName (11.6096 0x00415C90): a found client entry ends the search, empty or not
        Assert.Null(maps.MaterialName(99));
        Assert.True(maps.IsComponentPack(15271));
        Assert.True(maps.IsComponentPack(43173)); // the internal table feeds the id-to-enum table too (DualEnumIDMap::InitLoad)
        Assert.False(maps.IsComponentPack(1)); // an enum is not a weenie class
        Assert.False(maps.IsComponentPack(0)); // INVALID_DID
        Assert.Equal(3, maps.ComponentPackCount); // 15271, 43173 and the internal table's 99999
    }

    [Fact]
    public void Empty_misses_everything_and_says_so()
    {
        Assert.False(ItemEnumMaps.Empty.MaterialsResolved);
        Assert.False(ItemEnumMaps.Empty.ComponentPacksResolved);
        Assert.Null(ItemEnumMaps.Empty.MaterialName(1));
        Assert.False(ItemEnumMaps.Empty.IsComponentPack(1));
        var unresolved = ItemEnumMaps.From(null, null);
        Assert.False(unresolved.MaterialsResolved);
        Assert.False(unresolved.ComponentPacksResolved);
        var synthetic = ItemEnumMaps.Of(new Dictionary<uint, string> { [3] = "Copper" }, [44u]);
        Assert.Equal("Copper", synthetic.MaterialName(3));
        Assert.True(synthetic.IsComponentPack(44));
    }
}
