using Lifestone.Data.Dat;
using Lifestone.Data.Terrain;
using Lifestone.Data.World.Cells;

namespace Lifestone.Client.Session.Grounds;

/// <summary>
/// The way-in search's surface rule read from the dats (<see cref="AutoGround.WayIn"/>'s <c>surface</c>): an indoor cell is on the surface when the cell portals join it to the entry cell of a door of a building of its
/// landblock's dat record (<see cref="LandblockStatics.Buildings"/>, retail's <c>CBldPortal</c>). A landblock can hold a building and a dungeon both: 0xB5F0's building 0x01003D00 joins 36 cells to its door 0xB5F00100,
/// and the 706 cells of its dungeon (the Eastern Aerlinthe Island portals' 0xB5F0010E and 0xB5F00116, 81 m under the land) are joined to no door, so no walk on the land reaches them.
/// </summary>
public sealed class BuildingCells(DatSet dats)
{
    private readonly Dictionary<uint, HashSet<uint>> _byLandblock = [];

    /// <summary>True when <paramref name="cell"/> is an indoor cell joined to a building's door (an outdoor cell is not asked here).</summary>
    public bool Contains(uint cell)
    {
        var landblock = cell >> 16;
        if (!_byLandblock.TryGetValue(landblock, out var cells))
        {
            _byLandblock[landblock] = cells = Read(dats, landblock);
        }

        return cells.Contains(cell);
    }

    /// <summary>
    /// The rooms of the building that holds <paramref name="cell"/>: the indoor cells the cell portals join to that building's doors (<see cref="LandblockStatics.Buildings"/>), the doors' own cells included; empty when no
    /// building's rooms hold it. 0x64D5's building 0x01002A1B (the Mammet Foundry Portal's at Stonehold) holds 0x64D50130 to 0x64D50132.
    /// </summary>
    /// <param name="dats">The dats.</param>
    /// <param name="cell">An indoor cell.</param>
    public static HashSet<uint> BuildingOf(DatSet dats, uint cell)
    {
        ArgumentNullException.ThrowIfNull(dats);
        var coord = new LandblockCoord((byte)(cell >> 24), (byte)((cell >> 16) & 0xFF));
        if (LandblockStatics.Read(dats, coord) is not { Buildings.Count: > 0 } statics)
        {
            return [];
        }

        var adjacency = LandblockCellSet.Load(new CellStructureLibrary(dats), coord).PortalAdjacency();
        foreach (var building in statics.Buildings)
        {
            var joined = new HashSet<uint>();
            var open = new Queue<uint>(building.Portals.Select(p => p.OtherCellId));
            while (open.TryDequeue(out var at))
            {
                if (joined.Add(at))
                {
                    foreach (var next in adjacency.GetValueOrDefault(at) ?? [])
                    {
                        open.Enqueue(next);
                    }
                }
            }

            if (joined.Contains(cell))
            {
                return joined;
            }
        }

        return [];
    }

    /// <summary>The indoor cells of <paramref name="landblock"/> joined to a building's door, the doors' own cells included.</summary>
    public static HashSet<uint> Read(DatSet dats, uint landblock)
    {
        ArgumentNullException.ThrowIfNull(dats);
        var coord = new LandblockCoord((byte)(landblock >> 8), (byte)(landblock & 0xFF));
        var joined = new HashSet<uint>();
        if (LandblockStatics.Read(dats, coord) is not { Buildings.Count: > 0 } statics)
        {
            return joined;
        }

        var adjacency = LandblockCellSet.Load(new CellStructureLibrary(dats), coord).PortalAdjacency();
        var open = new Queue<uint>(statics.Buildings.SelectMany(b => b.Portals).Select(p => p.OtherCellId));
        while (open.TryDequeue(out var at))
        {
            if (joined.Add(at))
            {
                foreach (var next in adjacency.GetValueOrDefault(at) ?? [])
                {
                    open.Enqueue(next);
                }
            }
        }

        return joined;
    }
}
