using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Lifestone.Data.Dat;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.Primitives;

namespace Lifestone.RetailOracle;

/// <summary>
/// The client's world, built by the client's own unpackers from the user's dats (docs/retail-oracle.md, "The world"). Every data object the client
/// asks for goes through <c>DBObj::Get</c> (11.6096 0x00415430), which calls slot 0 of the global <c>DBCache::s_pCache</c>'s (0x00837BAC) interface
/// at +4: <c>BlockingGet(2, QualifiedDataID*)</c>. The oracle sets that global to a cache of its own whose slot 0 answers from <see cref="DatSet"/>:
/// it calls the type's own allocator and then its own unpacker on the record's bytes. Every other slot is a trap that names itself.
/// </summary>
internal static unsafe class ClientWorld
{
    private const uint CacheGlobal = 0x00837BAC;
    private const uint ReadArchiveConstructor = 0x004F7A90; // TransientArchive::TransientArchive(tagUnpacking, void *addr, unsigned size)
    private const int ArchiveError = 0x8; // Archive::m_hrError
    private const int DbObjLinks = 0x24; // DBObj::m_numLinks (DBObj::Release 0x00415400)

    private static readonly Dictionary<ulong, nint> Loaded = [];
    private static readonly List<string> SlotNames = [];
    private static RetailImage? _image;
    private static DatSet? _dats;
    private static nint _stubs;
    private static int _stubUsed;

    /// <summary>Every request the client made, in order (type, id), for the report.</summary>
    public static List<(uint Type, uint Id)> Requests { get; } = [];

    public static DatSet Dats => _dats ?? throw new InvalidOperationException("the world is not installed");

    public static void Install(RetailImage image, string clientPath)
    {
        _image = image;
        _dats = DatSet.Open(Path.GetDirectoryName(clientPath));
        _stubs = RetailImage.AllocateCode(4096);
        // The cache object is zeroed and as large as the client's: DBCache::IsRunTime (0x00413A70) reads its byte at +0x128, which must answer
        // false. Its callers only build render meshes and textures when it is true (CEnvCell::UnPack's mesh 0x0052E48A, CGfxObj::InitLoad and
        // the Render* types: 36 callers, none physical), and the oracle has no device.
        var cache = (byte*)NativeMemory.AllocZeroed(0x400);
        var vtable = (nint*)NativeMemory.AllocZeroed(32 * (nuint)sizeof(nint));
        vtable[0] = (nint)(delegate* unmanaged[Thiscall]<nint, int, uint*, nint>)&BlockingGet;
        for (var slot = 1; slot < 32; slot++)
        {
            vtable[slot] = Trap($"DBCache interface slot {slot}");
        }

        *(nint*)(cache + 4) = (nint)vtable;
        *(nint*)image.At(CacheGlobal) = (nint)cache;

        // The client's map of data types (which id range is which type, which types carry a category), as gmCLCache::Init (0x0058B870) makes it
        // at start-up: a 4-byte object whose only field is its vtable (0x007E437C), handed to MasterDBMap::Init (0x0041C220), which keeps it in
        // 0x00837C68 and runs its own initialiser (vtable slot 0). CPhysicsObj::InitPartArrayObject asks it a data id's type
        // (MasterDBMap::DivineType 0x0041C280), and DBObj::Serialize whether a type is categorized.
        var map = (nint*)NativeMemory.AllocZeroed(16);
        *map = image.At(0x007E437C);
        Crash.Doing = "MasterDBMap::Init";
        if (((delegate* unmanaged[Cdecl]<nint*, byte>)image.At(0x0041C220))(map) == 0)
        {
            throw new InvalidOperationException("the client's MasterDBMap::Init refused its own map");
        }

        // The object maintainer (its lost-cell and object tables), as SmartBox::InitInternal (0x00455290) installs the one its
        // ClientObjMaintSystem holds: a CObjectMaint made by the client's own constructor (0x005090A0), given to CObjCell::SetObjectMaintainer
        // (0x0052B980, global 0x008456EC) and CPhysicsObj::SetObjectMaintainer (0x0050FF80, global 0x00844D64). Entering the world reads it
        // (CPhysicsObj::prepare_to_enter_world 0x00512A70 asks it to drop the object from its lost cell).
        var maintainer = (byte*)NativeMemory.AllocZeroed(0x400);
        Crash.Doing = "CObjectMaint::CObjectMaint";
        ((delegate* unmanaged[Thiscall]<byte*, void>)image.At(0x005090A0))(maintainer);
        ((delegate* unmanaged[Cdecl]<byte*, void>)image.At(0x0052B980))(maintainer);
        ((delegate* unmanaged[Cdecl]<byte*, void>)image.At(0x0050FF80))(maintainer);

        // CPhysicsPart::DetermineBasePal (0x0050E750) asks each of the part's surfaces for its palette and, when none has one, keeps the default
        // palette id (0x00844C6C) at +0xC8. The world builds no surfaces (they only draw), so the part keeps the default: mov eax, [default];
        // mov [ecx+0xC8], eax; ret.
        var defaultPalette = (uint)image.At(0x00844C6C);
        Patch(image, 0x0050E750,
            [0xA1, (byte)defaultPalette, (byte)(defaultPalette >> 8), (byte)(defaultPalette >> 16), (byte)(defaultPalette >> 24), 0x89, 0x81, 0xC8, 0x00, 0x00, 0x00, 0xC3],
            "CPhysicsPart::DetermineBasePal -> the default palette (no surfaces in the world)");

        // CObjCell::add_static_to_global_lights (0x0052BF60) hands a cell's lit statics to Render::add_static_light (0x0054DFF0), which needs the
        // renderer; lights only draw. CEnvCell::flush_cells calls it after each cell's init_static_objects: ret.
        Patch(image, 0x0052BF60, [0xC3], "CObjCell::add_static_to_global_lights -> nothing (lights only draw)");
        Crash.Doing = "starting";
    }

    /// <summary>Every patch the world made to the oracle's own copy of the client's code (never to the file), for the report.</summary>
    public static List<string> Patches { get; } = [];

    private static void Patch(RetailImage image, uint linked, ReadOnlySpan<byte> code, string what)
    {
        code.CopyTo(new Span<byte>((void*)image.At(linked), code.Length));
        Patches.Add($"0x{linked:X8}: {what}");
    }

    /// <summary>The client's object for <paramref name="id"/>, unpacked by its own code (cached, never released).</summary>
    /// <param name="id">The data id.</param>
    /// <param name="dbType">The client's data type from its request (1 land block, 3 environment cell, ...); 0 for a portal object asked by the oracle.</param>
    public static nint Get(uint id, uint dbType = 0)
    {
        var cell = dbType is 1 or 2 or 3;
        var key = ((cell ? 1UL : 0UL) << 32) | id;
        if (Loaded.TryGetValue(key, out var have))
        {
            return have;
        }

        var image = _image ?? throw new InvalidOperationException("the world is not installed");
        if (id == 0)
        {
            return 0; // "no object", as the client's own cache answers
        }

        if (!cell && (id >> 24) is 0x04 or 0x05 or 0x06 or 0x08 or 0x0F or 0x20 or 0x32 or 0x33 or 0x34)
        {
            // What things are drawn or played with: palettes (0x04), textures (0x05, 0x06), surfaces (0x08), palette sets (0x0F), sound tables
            // (0x20), particle emitters (0x32), physics scripts and their tables (0x33, 0x34). The collision code never reads one; the world answers
            // no object, and the verbs' own comparisons show nothing physical needed it.
            Loaded[key] = 0;
            return 0;
        }

        var kind = KindOf(id, cell);
        var bytes = kind.Cell ? Dats.TryGetCellBytes(id) : Dats.TryGetPortalBytes(id);
        if (bytes is null)
        {
            Loaded[key] = 0;
            return 0;
        }

        var previous = Crash.Doing;
        Crash.Doing = $"unpacking 0x{id:X8} ({kind.Name})";
        // As the client's own loader: the type's allocator, then a read archive over the record and the object's own Serialize (DBObj vtable slot 7:
        // CGfxObj::Serialize 0x005356B0, or SerializeUsingPackDBObj::Serialize 0x004F80D0, which reads the id and hands the rest to the type's UnPack).
        var obj = ((delegate* unmanaged[Cdecl]<nint>)image.At(kind.Allocator))();
        var buffer = (byte*)NativeMemory.Alloc((nuint)bytes.Length);
        bytes.CopyTo(new Span<byte>(buffer, bytes.Length));
        var archive = (byte*)NativeMemory.AllocZeroed(0x40);
        _ = ((delegate* unmanaged[Thiscall]<byte*, int, byte*, uint, nint>)image.At(ReadArchiveConstructor))(archive, 0, buffer, (uint)bytes.Length);
        var serialize = (*(nint**)obj)[SerializeSlot];
        ((delegate* unmanaged[Thiscall]<nint, byte*, void>)serialize)(obj, archive);
        var error = *(int*)(archive + ArchiveError);
        if (error != 0)
        {
            throw new InvalidDataException($"the client's archive reported 0x{error:X8} unpacking 0x{id:X8} ({kind.Name})");
        }

        // Then, for a land block, its own InitLoad (DBObj vtable slot 9), as the client's loader runs it after the unpack: it fetches the block's
        // CLandBlockInfo (CLandBlock::InitLoad, data type 2). A GfxObj's InitLoad builds its render mesh (it faults with no device) and is left out.
        var initLoad = (*(nint**)obj)[InitLoadSlot];
        if (kind.Name == "LandBlock" && ((delegate* unmanaged[Thiscall]<nint, byte>)initLoad)(obj) == 0)
        {
            throw new InvalidDataException($"the client's InitLoad refused 0x{id:X8} ({kind.Name})");
        }

        *(int*)(obj + DbObjLinks) = 1 << 24; // never released
        Loaded[key] = obj;
        Crash.Doing = previous;
        return obj;
    }

    private const int SerializeSlot = 7; // DBObj's vtable: Serialize (CGfxObj 0x007CA418 slot 7; CEnvCell 0x007C9A60 and CSetup 0x007C8948 too)
    private const int InitLoadSlot = 9; // and InitLoad (CGfxObj::InitLoad at slot 9 of 0x007CA418)

    /// <summary>The kind of a requested id and its allocator (11.6096), from the id itself: the cell file's land blocks, their infos and the
    /// environment cells; the portal file's GfxObjs, setups and environments.</summary>
    private static (string Name, bool Cell, uint Allocator) KindOf(uint id, bool cell)
    {
        if (cell)
        {
            return (id & 0xFFFF) switch
            {
                0xFFFF => ("LandBlock", true, 0x004F7A70),
                0xFFFE => ("LandBlockInfo", true, 0x004F7A50),
                >= 0x0100 => ("EnvCell", true, 0x004F7AF0),
                _ => throw new NotSupportedException($"TODO(retail-oracle-world): the client asked the cell file for 0x{id:X8}, a kind the world does not unpack yet"),
            };
        }

        if ((id >> 24) is 0x01)
        {
            return ("GfxObj", false, 0x004F7B10);
        }

        if ((id >> 24) is 0x02)
        {
            return ("Setup", false, 0x004F7B50);
        }

        if ((id >> 24) is 0x0D)
        {
            return ("Environment", false, 0x004F7C00);
        }

        if ((id >> 24) is 0x13)
        {
            return ("RegionDesc", false, 0x004F7DE0);
        }

        if ((id >> 24) is 0x12)
        {
            return ("Scene", false, 0x004F7DC0);
        }

        if ((id >> 24) is 0x11)
        {
            return ("GfxObjDegradeInfo", false, 0x004F7DA0);
        }

        if ((id >> 24) is 0x03)
        {
            return ("Animation", false, 0x004F7B30);
        }

        if ((id >> 24) is 0x09)
        {
            return ("MotionTable", false, 0x004FA280); // CMotionTable::Allocator
        }

        throw new NotSupportedException($"TODO(retail-oracle-world): the client asked for 0x{id:X8}, a kind the world does not unpack yet");
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvThiscall)])]
    private static nint BlockingGet(nint self, int mode, uint* qualified)
    {
        try
        {
            Requests.Add((qualified[0], qualified[1]));
            return Get(qualified[1], qualified[0]);
        }
        catch (Exception e)
        {
            Console.Out.Flush();
            Console.Error.WriteLine($"the world could not answer the client's request for 0x{qualified[1]:X8} (type {qualified[0]}): {e.Message}");
            Environment.Exit(3);
            return 0;
        }
    }

    private static nint Trap(string name)
    {
        var index = SlotNames.Count;
        SlotNames.Add(name);
        var at = _stubs + _stubUsed;
        _stubUsed += 16;
        var code = new Span<byte>((void*)at, 16);
        code.Fill(0xCC);
        code[0] = 0x68;
        BinaryPrimitives.WriteInt32LittleEndian(code[1..], index);
        code[5] = 0xB8;
        BinaryPrimitives.WriteUInt32LittleEndian(code[6..], (uint)(nint)(delegate* unmanaged[Cdecl]<int, void>)&OnTrap);
        code[10] = 0xFF;
        code[11] = 0xD0;
        return at;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnTrap(int index)
    {
        Console.Out.Flush();
        Console.Error.WriteLine($"the client called {SlotNames[index]} of the oracle's data cache while {Crash.Doing} (TODO(retail-oracle-world))");
        Environment.Exit(3);
    }
}

/// <summary>The world verbs: the client's own unpacked objects against Lifestone's decode of the same records.</summary>
internal static unsafe partial class Program
{
    private static readonly (string Name, Func<RetailImage, Options, int> Run)[] WorldVerbs =
    [
        ("gfxobj", GfxObjs),
        ("world-load", WorldLoad),
        ("make-object", MakeObject),
    ];

    private const uint MakeObjectByData = 0x00514470; // CPhysicsObj::makeObject(data_did, object_iid, bDynamic), cdecl

    /// <summary>
    /// A probe: the landscape around <c>--cell</c>, then the client's own <c>CPhysicsObj::makeObject</c> on the first objects of the centre block's
    /// CLandBlockInfo (its object ids, read at +0x3C), reporting each result and the data the client fetched for it.
    /// </summary>
    private static int MakeObject(RetailImage image, Options o)
    {
        var tally = new Tally("make-object");
        LoadLandscape(image, o.Cell, 1);
        var centre = (byte*)((delegate* unmanaged[Thiscall]<byte*, uint, nint>)image.At(GetLandblock))(_landscape, (o.Cell & 0xFFFF0000) | 1);
        var lbi = *(byte**)(centre + 0x100);
        var count = *(int*)(lbi + 0x38);
        var ids = *(uint**)(lbi + 0x3C);
        for (var k = 0; k < Math.Min(count, 5); k++)
        {
            var before = ClientWorld.Requests.Count;
            Crash.Doing = $"CPhysicsObj::makeObject(0x{ids[k]:X8})";
            var made = ((delegate* unmanaged[Cdecl]<uint, uint, int, nint>)image.At(MakeObjectByData))(ids[k], 0, 0);
            var asked = string.Join(", ", ClientWorld.Requests.Skip(before).Select(q => $"{q.Type}:0x{q.Id:X8}"));
            Console.WriteLine($"  makeObject(0x{ids[k]:X8}) = 0x{made:X8}; fetched {ClientWorld.Requests.Count - before}: {asked}");
            tally.Add(made != 0, () => $"makeObject(0x{ids[k]:X8}) made nothing");
        }

        return tally.Report();
    }

    // LScape (LScape::LScape 0x00505DD0): mid_radius (0), mid_width (4), land_blocks (8), loaded_cell_id (0x10); the global CObjCell::landscape.
    private const uint LandscapeGlobal = 0x008456F0;
    private const uint CurrentRegionGlobal = 0x0084247C;
    private const uint UpdateBlock = 0x00506E00; // LScape::update_block(cell_id, x_shift, y_shift, refresh)
    private const uint GrabVisibleCells = 0x00505920; // LScape::grab_visible_cells: buildings, visible cells, static and dynamic objects
    private const uint GetLandcell = 0x00506970; // LScape::get_landcell(cell_id)
    private const uint GetLandblock = 0x005068A0; // LScape::get_landblock(cell_id); CLandBlock: side_cell_count (0x48), lbi (0x100), num_static_objects (0x104)

    private static byte* _landscape;

    /// <summary>
    /// The client's landscape around <paramref name="cell"/>, built by its own code: a landscape of radius <paramref name="radius"/> (the rendering
    /// parts of LScape::LScape, the sky, left out), set as <c>CObjCell::landscape</c>, then <c>LScape::update_block</c> (the land blocks, each
    /// generated and given its land cells) and <c>LScape::grab_visible_cells</c> (buildings, visible environment cells, static objects).
    /// </summary>
    public static void LoadLandscape(RetailImage image, uint cell, int radius)
    {
        // The current region (CRegionDesc::current_region 0x0084247C), which the land block generator reads for its terrain, water and scenes. The
        // client's CRegionDesc::SetRegion (0x004FF370) finds it through an enum map built at start-up; the oracle builds the region object itself.
        Crash.Doing = "the region 0x13000000";
        *(nint*)image.At(CurrentRegionGlobal) = ClientWorld.Get(0x13000000);
        _landscape = (byte*)NativeMemory.AllocZeroed(0x80);
        *(int*)_landscape = radius;
        *(int*)(_landscape + 4) = (2 * radius) + 1;
        *(nint*)image.At(LandscapeGlobal) = (nint)_landscape;
        Crash.Doing = $"LScape::update_block around 0x{cell:X8}";
        ((delegate* unmanaged[Thiscall]<byte*, uint, int, int, int, void>)image.At(UpdateBlock))(_landscape, cell, 0, 0, 1);
        *(uint*)(_landscape + 0x10) = cell & 0xFFFF0000 | 0xFFFF;
        Crash.Doing = "LScape::grab_visible_cells";
        ((delegate* unmanaged[Thiscall]<byte*, void>)image.At(GrabVisibleCells))(_landscape);

        // As CellManager::ChangePosition (0x00455AD0) follows it: CEnvCell::flush_cells (0x0052EB50) gives the cells now in view, the buildings'
        // among them, their static objects.
        Crash.Doing = "CEnvCell::flush_cells after the landscape";
        ((delegate* unmanaged[Cdecl]<void>)image.At(0x0052EB50))();
        Crash.Doing = "the loaded landscape";
    }

    /// <summary>The client's land cell for <paramref name="cellId"/> from its own landscape, or 0.</summary>
    public static nint LandCell(RetailImage image, uint cellId) => ((delegate* unmanaged[Thiscall]<byte*, uint, nint>)image.At(GetLandcell))(_landscape, cellId);

    /// <summary>Loads the client's landscape around <c>--cell</c> and reports what its own code built: the requests by kind, the land cells found.</summary>
    private static int WorldLoad(RetailImage image, Options o)
    {
        var tally = new Tally("world-load");
        LoadLandscape(image, o.Cell, 1);
        foreach (var group in ClientWorld.Requests.GroupBy(q => q.Type).OrderBy(g => g.Key))
        {
            Console.WriteLine($"  requests of type {group.Key}: {group.Count()} (first 0x{group.First().Id:X8})");
        }

        var block = o.Cell & 0xFFFF0000;
        var centre = (byte*)((delegate* unmanaged[Thiscall]<byte*, uint, nint>)image.At(GetLandblock))(_landscape, block | 1);
        if (centre is not null)
        {
            var lbi = *(byte**)(centre + 0x100);
            Console.WriteLine($"  centre block: side cells {*(int*)(centre + 0x48)}, info {(lbi is null ? "none" : $"{*(int*)(lbi + 0x38)} objects")}, static objects {*(int*)(centre + 0x104)}");
        }

        for (uint c = 1; c <= 64; c++)
        {
            var found = LandCell(image, block | c);
            tally.Add(found != 0, () => $"land cell 0x{block | c:X8} not found in the client's landscape");
        }

        return tally.Report();
    }

    // CGfxObj (0xB8 bytes; CGfxObj::Serialize 0x005356B0): the physics polygon count (0x64) and array (0x68, CPolygon 48 bytes each).
    private const int GfxPhysicsCount = 0x64;
    private const int GfxPhysicsPolygons = 0x68;

    /// <summary>
    /// Every GfxObj with physics polygons (or the first <c>--samples</c> of them): the client's unpacked polygons against Lifestone's
    /// (<see cref="PhysicsGeometryLibrary.DecodeGfxObj"/>): the count, and each polygon's id, sides type, corners and plane, bit for bit.
    /// </summary>
    private static int GfxObjs(RetailImage image, Options o)
    {
        var tally = new Tally("gfxobj");
        var ids = ClientWorld.Dats.GetAllPortalIds<DatReaderWriter.DBObjs.GfxObj>();
        var done = 0;
        foreach (var id in ids)
        {
            if (done >= o.Samples)
            {
                break;
            }

            var bytes = ClientWorld.Dats.TryGetPortalBytes(id);
            var ours = bytes is null ? null : PhysicsGeometryLibrary.DecodeGfxObj(id, bytes);
            if (ours is null)
            {
                continue;
            }

            done++;
            Crash.Doing = $"comparing GfxObj 0x{id:X8}";
            var theirs = (byte*)ClientWorld.Get(id);
            var count = *(int*)(theirs + GfxPhysicsCount);
            var polygons = *(NativePolygon.Layout**)(theirs + GfxPhysicsPolygons);
            var differences = new List<string>();
            if (count != ours.Polygons.Count)
            {
                differences.Add($"polygons retail {count} ours {ours.Polygons.Count}");
            }
            else
            {
                var byId = ours.Polygons.ToDictionary(p => p.PolyId);
                for (var k = 0; k < count && differences.Count < 3; k++)
                {
                    var p = polygons + k;
                    if (!byId.TryGetValue(p->PolyId, out var q))
                    {
                        differences.Add($"retail polygon id {p->PolyId} has no Lifestone polygon");
                        continue;
                    }

                    if (p->NumPts != q.NumPoints || p->SidesType != q.SidesType || !SameP(p->Plane, q.Plane))
                    {
                        differences.Add($"polygon {p->PolyId}: retail {p->NumPts} corners sides {p->SidesType} plane {P(p->Plane)} ours {q.NumPoints} sides {q.SidesType} plane {P(q.Plane)}");
                        continue;
                    }

                    for (var v = 0; v < p->NumPts; v++)
                    {
                        if (!SameV(*p->Vertices[v], q.Vertices[v]))
                        {
                            differences.Add($"polygon {p->PolyId} corner {v}: retail {V(*p->Vertices[v])} ours {V(q.Vertices[v])}");
                            break;
                        }
                    }
                }
            }

            tally.Add(differences.Count == 0, () => $"GfxObj 0x{id:X8}: {string.Join("; ", differences)}");
        }

        Console.WriteLine($"  the client asked the data cache for {ClientWorld.Requests.Count} objects while unpacking");
        return tally.Report();
    }
}
