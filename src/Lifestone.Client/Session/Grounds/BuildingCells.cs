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
