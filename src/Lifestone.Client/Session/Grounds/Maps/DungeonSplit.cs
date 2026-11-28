using System.Globalization;
using System.Text;

namespace Lifestone.Client.Session.Grounds.Maps;

/// <summary>One part of a dungeon: the cells one arrival reaches in one landblock, and the portals whose destinations lie in them.</summary>
/// <param name="Landblock">The landblock, the high word.</param>
/// <param name="Arrival">The arrival cell: of the part's portal destinations, the one most portals lead to, the lowest cell of equals.</param>
/// <param name="Cells">Every cell the arrival reaches (rooms and the floorless cells walked through).</param>
/// <param name="Into">The portals whose destination is one of <see cref="Cells"/>.</param>
public sealed record DungeonPartPlan(ushort Landblock, uint Arrival, IReadOnlySet<uint> Cells, IReadOnlyList<MapPortal> Into);

/// <summary>A dungeon the split found: its parts (the first is where its own entries arrive), its name and key, and the portals in, out and within it.</summary>
/// <param name="Key">The file key: the name as a slug and the arrival's landblock (<c>tusker-burrow-5748</c>), with the arrival's cell when two dungeons would share it.</param>
/// <param name="Name">The name of its entry portals (the most common, the first by guid of equals).</param>
/// <param name="Parts">Its parts, the first holding the arrival.</param>
/// <param name="Entries">The portals from outside the dungeon whose destination is in it.</param>
/// <param name="Exits">The portals in it whose destination is outside it.</param>
/// <param name="Inner">The portals in it whose destination is in it.</param>
public sealed record DungeonPlan(string Key, string Name, IReadOnlyList<DungeonPartPlan> Parts, IReadOnlyList<MapPortal> Entries, IReadOnlyList<MapPortal> Exits, IReadOnlyList<MapPortal> Inner)
{
    /// <summary>The first part's arrival.</summary>
    public uint Arrival => Parts[0].Arrival;

    /// <summary>Whether <paramref name="cell"/> is one of the dungeon's cells.</summary>
    /// <param name="cell">A full cell id.</param>
    public bool Holds(uint cell) => Parts.Any(p => p.Cells.Contains(cell));
}

/// <summary>
/// Splits the world's rooms into dungeons (M7 head start, docs/dungeon-maps.md): a dungeon is what a player reaches from where portals put them. Every portal destination in a room (a cell with a low word of 0x0100 or
/// more) starts a part: the cells it reaches over the room graph (the host's <c>reach</c>, <see cref="DungeonMapBuilder.Reached"/>), joined with every other destination those cells hold. A part whose every portal in
/// comes from inside one other part is a part of that part's dungeon (a dungeon's lower level behind a portal); every other part starts a dungeon of its own. The dats join no room to another landblock's (the world
/// walk's rooms run: no doorway crosses a landblock), so parts in two landblocks are joined only by portals.
/// </summary>
public static class DungeonSplit
{
    /// <summary>Whether a full cell id is a room's (an EnvCell: <see cref="Lifestone.Data.World.LandDefs.IsEnvCell"/>).</summary>
    /// <param name="cell">The cell.</param>
    public static bool IsRoom(uint cell) => Lifestone.Data.World.LandDefs.IsEnvCell(cell);

    /// <summary>Splits the destinations of <paramref name="portals"/> into dungeons.</summary>
    /// <param name="portals">Every placed portal with a destination.</param>
    /// <param name="reach">The cells a destination cell reaches in its landblock (the arrival included); called once a part.</param>
    /// <param name="summoned">Portals placed nowhere (<see cref="MapPortal.SummonedBy"/>). One starts a part only where no placed portal's part reaches: the dungeons the placed portals split stay as they are, and
    /// such a part is a dungeon of its own, its summoned portals its entries.</param>
    /// <returns>The dungeons, by key.</returns>
    public static IReadOnlyList<DungeonPlan> Split(IReadOnlyList<MapPortal> portals, Func<uint, IReadOnlySet<uint>> reach, IReadOnlyList<MapPortal>? summoned = null)
    {
        ArgumentNullException.ThrowIfNull(portals);
        ArgumentNullException.ThrowIfNull(reach);
        summoned ??= [];

        // The parts: each landblock's destinations in id order, a new part for a destination no earlier part reaches. The graph's ways need not run both ways (a jump, a drop, a stair one side accepts), so a later
        // destination's reach can meet an earlier part's cells: the two are one part (a union of their cells), so no cell is in two parts.
        var parts = new List<(ushort Landblock, HashSet<uint> Cells)?>();
        var partOf = new Dictionary<uint, int>();
        foreach (var cell in portals.Select(p => p.Destination).Where(IsRoom).Distinct().Order())
        {
            if (partOf.ContainsKey(cell))
            {
                continue;
            }

            var cells = new HashSet<uint>(reach(cell)) { cell }; // a destination the graph cannot leave is a part of one cell
            var index = parts.Count;
            foreach (var met in cells.Where(partOf.ContainsKey).Select(c => partOf[c]).Distinct().ToArray())
            {
                cells.UnionWith(parts[met]!.Value.Cells);
                parts[met] = null;
            }

            parts.Add(((ushort)(cell >> 16), cells));
            foreach (var reached in cells)
            {
                partOf[reached] = index;
            }
        }

        // The summoned destinations, after every placed one: a part that meets only summoned parts merges with them; one that meets a placed portal's part is left to that part.
        var bySummons = new HashSet<int>();
        foreach (var cell in summoned.Select(p => p.Destination).Where(IsRoom).Distinct().Order())
        {
            if (partOf.ContainsKey(cell))
            {
                continue;
            }

            var cells = new HashSet<uint>(reach(cell)) { cell };
            var met = cells.Where(partOf.ContainsKey).Select(c => partOf[c]).Distinct().ToArray();
            if (met.Any(m => !bySummons.Contains(m)))
            {
                continue;
            }

            var index = parts.Count;
            foreach (var m in met)
            {
                cells.UnionWith(parts[m]!.Value.Cells);
                parts[m] = null;
            }

            parts.Add(((ushort)(cell >> 16), cells));
            bySummons.Add(index);
            foreach (var reached in cells)
            {
                partOf[reached] = index;
            }
        }

        // Keep the parts left after the merges, renumbered.
        var kept = parts.Select((p, i) => (p, i)).Where(x => x.p is not null).Select(x => x.i).ToArray();
        var renumber = kept.Select((old, i) => (old, i)).ToDictionary(x => x.old, x => x.i);
        foreach (var cell in partOf.Keys.ToArray())
        {
            partOf[cell] = renumber[partOf[cell]];
        }

        var live = kept.Select(i => parts[i]!.Value).ToArray();

        int? PartAt(uint cell) => partOf.TryGetValue(cell, out var i) ? i : null;
        var into = new List<MapPortal>[live.Length];
        for (var i = 0; i < live.Length; i++)
        {
            into[i] = [];
        }

        foreach (var portal in portals.OrderBy(p => p.Guid))
        {
            if (PartAt(portal.Destination) is { } i)
            {
                into[i].Add(portal);
            }
        }

        var summonedParts = bySummons.Where(renumber.ContainsKey).Select(i => renumber[i]).ToHashSet();
        foreach (var portal in summoned.OrderBy(p => p.Wcid))
        {
            if (PartAt(portal.Destination) is { } i && summonedParts.Contains(i))
            {
                into[i].Add(portal);
            }
        }

        // A part whose every portal in comes from one other part belongs to that part's dungeon; follow the chain to a part with a way in from outside (a cycle of parts with none starts at its lowest part).
        int? Parent(int i)
        {
            var from = into[i].Select(p => PartAt(p.Cell)).Distinct().ToArray();
            return from is [{ } only] && only != i ? only : null;
        }

        int Root(int i)
        {
            var chain = new List<int> { i };
            while (Parent(i) is { } up && !chain.Contains(up))
            {
                chain.Add(up);
                i = up;
            }

            // A chain that runs into a cycle of parts with no way in from outside starts at the cycle's lowest part (the cycle alone, not the parts that lead into it).
            return Parent(i) is { } loop && chain.Contains(loop) ? chain.Skip(chain.IndexOf(loop)).Min() : i;
        }

        var dungeons = new List<DungeonPlan>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in Enumerable.Range(0, live.Length).GroupBy(Root).OrderBy(g => g.Key))
        {
            var members = new[] { group.Key }.Concat(group.Where(i => i != group.Key).Order()).ToArray();
            var inDungeon = members.ToHashSet();
            bool Inside(uint cell) => PartAt(cell) is { } i && inDungeon.Contains(i);
            var planParts = members.Select(i => new DungeonPartPlan(live[i].Landblock, ArrivalOf(into[i]), live[i].Cells, into[i])).ToArray();
            var entries = members.SelectMany(i => into[i]).Where(p => !Inside(p.Cell)).OrderBy(p => p.Guid).ToArray();
            var placed = portals.Where(p => Inside(p.Cell)).OrderBy(p => p.Guid).ToArray();
            var name = NameOf(entries.Length > 0 ? entries : into[group.Key]);
            var arrival = planParts[0].Arrival;
            var key = $"{Slug(name)}-{arrival >> 16:x4}";
            if (!keys.Add(key))
            {
                key = $"{key}-{arrival & 0xFFFF:x4}";
                keys.Add(key);
            }

            dungeons.Add(new DungeonPlan(key, name, planParts, entries, [.. placed.Where(p => !Inside(p.Destination))], [.. placed.Where(p => Inside(p.Destination))]));
        }

        return dungeons;
    }

    /// <summary>A file key's name part: lower-case letters and digits, words joined by one hyphen (<c>Tusker Burrow Portal</c> to <c>tusker-burrow-portal</c>).</summary>
    /// <param name="name">The name.</param>
    public static string Slug(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var slug = new StringBuilder(name.Length);
        foreach (var c in name.ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                slug.Append(c);
            }
            else if (slug.Length > 0 && slug[^1] != '-')
            {
                slug.Append('-');
            }
        }

        var text = slug.ToString().Trim('-');
        return text.Length > 0 ? text : "unnamed";
    }

    private static uint ArrivalOf(IReadOnlyList<MapPortal> into) =>
        into.Where(p => IsRoom(p.Destination)).GroupBy(p => p.Destination).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().Key;

    private static string NameOf(IReadOnlyList<MapPortal> portals) =>
        portals.Count == 0 ? "(no portal)" : portals.GroupBy(p => p.Name, StringComparer.Ordinal).OrderByDescending(g => g.Count()).ThenBy(g => g.Min(p => p.Guid)).First().Key;

    /// <summary>A cell id as the files write it in prose.</summary>
    /// <param name="cell">The cell.</param>
    internal static string Hex(uint cell) => "0x" + cell.ToString("X8", CultureInfo.InvariantCulture);
}
