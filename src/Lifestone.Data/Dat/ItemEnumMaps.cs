using System.Collections.Frozen;
using DatReaderWriter.DBObjs;

namespace Lifestone.Data.Dat;

/// <summary>
/// The client's material names and component packs: two DualEnumIDMaps (record type 0x28) of the master map's group 0x10000001, the one reader of both (docs/retail-ui.md, "Using one item on another").
/// Enum 1 is the material names: <c>MaterialTypeEnumMapper::MaterialTypeToString</c> (11.6096 0x005CE450) reads it with <c>DBObj::GetByEnum(1, 0x10000001, 0x28)</c> and <c>EnumIDMap::GetName</c>, then
/// makes each "_" a space. Enum 5 is the component packs: <c>ACCWeenieObject::IsComponentPack</c> (0x00589230) reads it with <c>DBObj::GetByEnum(5, 0x10000001, 0x28)</c> and looks the object's
/// weenie class up in the map's id-to-enum table.
/// </summary>
/// <remarks>
/// <para><b>The id-to-enum table.</b> A DualEnumIDMap adds a table keyed by data id to an EnumIDMap; <c>DualEnumIDMap::InitLoad</c> (11.4186 0x00415EE0) fills it from both enum-to-id tables, the client's and
/// the internal one, so a weenie class is a component pack when it is a value, not a key, of either. The end-of-retail dats resolve enum 5 to 0x27000003, the map of the five schools to their foci
/// (the same record <c>SpellComponentTable::SchoolOfMagic2WCID</c> reads as enum 4). Its entry for enum 0 maps to data id 0, retail's INVALID_DID; that entry is not taken, because no object has weenie
/// class 0 and an object whose description carried none reads 0 here.</para>
/// <para><b>The names.</b> <c>EnumIDMap::GetName</c> (11.6096 0x00415C90) reads the client's name table first, then the internal one; a found entry ends the search, so an empty client name hides the internal one and reads as empty.</para>
/// <para>Built once over the dats and read from any thread. A map that does not resolve leaves <see cref="MaterialsResolved"/> or <see cref="ComponentPacksResolved"/> false: the UI's lookup logs its named
/// TODO (<c>TODO(material-name)</c>, <c>TODO(target-use-component-packs)</c>), never a guess.</para>
/// </remarks>
public sealed class ItemEnumMaps
{
    /// <summary>The master map's group the two maps sit in (<c>DBObj::GetByEnum</c>'s group argument, 0x10000001).</summary>
    public static readonly EnumGroup Group = new(0x10000001);

    /// <summary>The group's enum of the material-name map.</summary>
    public const uint MaterialEnum = 1;

    /// <summary>The group's enum of the component-pack map.</summary>
    public const uint ComponentPackEnum = 5;

    private readonly FrozenDictionary<uint, string> _materials;
    private readonly FrozenSet<uint> _packs;
    private readonly FrozenDictionary<uint, uint> _schoolPacks;

    private ItemEnumMaps(FrozenDictionary<uint, string> materials, bool materialsResolved, FrozenSet<uint> packs, bool packsResolved, FrozenDictionary<uint, uint>? schoolPacks = null)
    {
        _materials = materials;
        _packs = packs;
        _schoolPacks = schoolPacks ?? FrozenDictionary<uint, uint>.Empty;
        MaterialsResolved = materialsResolved;
        ComponentPacksResolved = packsResolved;
    }

    /// <summary>An instance with neither map (no dats): every lookup misses and both <c>Resolved</c> flags are false.</summary>
    public static ItemEnumMaps Empty { get; } = new(FrozenDictionary<uint, string>.Empty, false, FrozenSet<uint>.Empty, false);

    /// <summary>True when the material-name map resolved.</summary>
    public bool MaterialsResolved { get; }

    /// <summary>True when the component-pack map resolved.</summary>
    public bool ComponentPacksResolved { get; }

    /// <summary>The number of material names.</summary>
    public int MaterialCount => _materials.Count;

    /// <summary>The number of component-pack weenie classes.</summary>
    public int ComponentPackCount => _packs.Count;

    /// <summary>The component packs' weenie classes, in no order.</summary>
    public IReadOnlyCollection<uint> ComponentPacks => _packs;

    /// <summary>Reads both maps from <paramref name="dats"/>' portal dat.</summary>
    public static ItemEnumMaps Load(DatSet dats)
    {
        ArgumentNullException.ThrowIfNull(dats);
        return From(Read(dats, MaterialEnum), Read(dats, ComponentPackEnum));
    }

    /// <summary>A synthetic instance (tests).</summary>
    public static ItemEnumMaps Of(IReadOnlyDictionary<uint, string> materials, IEnumerable<uint> componentPacks)
    {
        ArgumentNullException.ThrowIfNull(materials);
        ArgumentNullException.ThrowIfNull(componentPacks);
        return new ItemEnumMaps(materials.ToFrozenDictionary(), true, componentPacks.ToFrozenSet(), true);
    }

    /// <summary>The maps over two records (null: that map did not resolve); <see cref="Load"/>'s reading, open to tests with synthetic records.</summary>
    internal static ItemEnumMaps From(DualEnumIDMap? materials, DualEnumIDMap? packs)
    {
        var names = new Dictionary<uint, string>();
        if (materials is not null)
        {
            // EnumIDMap::GetName: the client's table wins over the internal one.
            foreach (var (key, value) in materials.ServerEnumToName)
            {
                Name(names, key, value.Value);
            }

            foreach (var (key, value) in materials.ClientEnumToName)
            {
                Name(names, key, value.Value);
            }
        }

        var packSet = packs is null
            ? FrozenSet<uint>.Empty
            : packs.ClientEnumToID.Values.Concat(packs.ServerEnumToID.Values).Where(static did => did != 0).ToFrozenSet();
        var schoolPacks = new Dictionary<uint, uint>();
        if (packs is not null)
        {
            // EnumIDMap::EnumToDID (11.6096 0x00415C10): the client's table wins over the internal one.
            foreach (var (key, did) in packs.ServerEnumToID)
            {
                schoolPacks[key] = did;
            }

            foreach (var (key, did) in packs.ClientEnumToID)
            {
                schoolPacks[key] = did;
            }
        }

        return new ItemEnumMaps(names.ToFrozenDictionary(), materials is not null, packSet, packs is not null, schoolPacks.ToFrozenDictionary());
    }

    /// <summary><c>MaterialTypeToString</c>: the material's name with each "_" read as " " (empty when the map holds an empty name), or null when the map lacks it.</summary>
    public string? MaterialName(uint materialType) => _materials.TryGetValue(materialType, out var name) ? name : null;

    /// <summary>
    /// <c>SpellComponentTable::SchoolOfMagic2WCID</c> (11.6096 0x005BD2C0): the weenie class of school <paramref name="school"/>'s magic pack, its focus (1 War, 2 Life, 3 Item, 4 Creature, 5 Void), from the same record as the
    /// component packs; 0 when the map does not name it.
    /// </summary>
    public uint SchoolFocus(uint school) => _schoolPacks.TryGetValue(school, out var did) ? did : 0u;

    /// <summary><c>IsComponentPack</c>: true when <paramref name="weenieClassId"/> is a data id the component-pack map names (see the remarks).</summary>
    public bool IsComponentPack(uint weenieClassId) => _packs.Contains(weenieClassId);

    private static void Name(Dictionary<uint, string> names, uint key, string? value) => names[key] = (value ?? string.Empty).Replace('_', ' ');

    private static DualEnumIDMap? Read(DatSet dats, uint enumValue) =>
        dats.EnumMaps.TryResolve(Group, enumValue, out var did) && dats.TryGetPortal<DualEnumIDMap>(did, out var map) ? map : null;
}
