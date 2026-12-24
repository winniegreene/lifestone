using System.Globalization;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Mage;

/// <summary>One place of the side column: a side pack or a focus, in the column's order.</summary>
/// <param name="Guid">The pack's or the focus's object id.</param>
/// <param name="Name">Its name, for the log.</param>
/// <param name="Focus">True for a focus (ACE ContainerType 2), false for a side pack (type 1).</param>
public readonly record struct ColumnEntry(uint Guid, string Name, bool Focus);

/// <summary>A move the column's order plans: the entry is put back into the player at <paramref name="Placement"/>.</summary>
/// <param name="Guid">The pack or the focus.</param>
/// <param name="Name">Its name.</param>
/// <param name="Placement">The place in the side column it goes to, 0 the top.</param>
/// <param name="Why">Why it goes there.</param>
public readonly record struct ColumnMove(uint Guid, string Name, int Placement, string Why)
{
    /// <summary>The move as the log prints it: <c>packs: column: move '&lt;name&gt;' 0x&lt;guid&gt; to place &lt;n&gt; (&lt;why&gt;)</c>, the place counted from 1.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"packs: column: move '{Name}' 0x{Guid:X8} to place {Placement + 1} ({Why})");
}

/// <summary>The assigned packs in display order. Zero means the role has no side pack.</summary>
public readonly record struct ColumnOrder(uint Kit, uint Components, uint Review);

/// <summary>
/// The order of the side column as ruled (docs/autopilot-rules.md, section "The side column"): the foci at the top, then the side packs, and the pack that holds her major-cantrip pieces (<see cref="PackJob.Review"/>) lowest.
/// The kit and components packs follow the foci. Unassigned packs stay in their relative order. Pure over the column as the read model lists it.
/// </summary>
/// <remarks>
/// ACE keeps one order for the containers and the foci together: every item with <c>UseBackpackSlot</c> has a <c>PlacementPosition</c> in that one list (Container.cs 176-181 and 513-570 @95ef426d). A put into the player's own
/// side column at a placement is a self-contained move (<c>Player.HandleActionPutItemInContainer</c>, Player_Inventory.cs 1145ff): <c>TryRemoveFromInventory</c> shifts every later entry up by one (Container.cs 649-660), then
/// <c>TryAddToInventory</c> sets the entry's placement and shifts every entry at or after it down by one (Container.cs 564-570), and GameEvent 0x0022 carries the new placement. <see cref="Apply"/> is that rule.
/// </remarks>
public static class SideColumn
{
    /// <summary>The side column now, in its order (<see cref="PlayerInventory.SidePacks"/>: the packs and the foci in one list).</summary>
    /// <param name="state">The session's read model.</param>
    public static List<ColumnEntry> Read(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var side = state.Self.Inventory.SidePacks;
        var list = new List<ColumnEntry>(side.Count);
        foreach (var entry in side)
        {
            var name = state.Objects.TryGet(entry.Guid, out var o) ? o.Name : entry.ContainerType == 2 ? "focus" : "pack";
            list.Add(new ColumnEntry(entry.Guid, name, entry.ContainerType == 2));
        }

        return list;
    }

    /// <summary>The column as ruled: foci, kit, components, unassigned packs, review.</summary>
    /// <param name="column">The column now.</param>
    /// <param name="order">The assigned side packs.</param>
    public static List<ColumnEntry> Target(IReadOnlyList<ColumnEntry> column, ColumnOrder order)
    {
        ArgumentNullException.ThrowIfNull(column);
        return [.. column.OrderBy(e => e.Focus ? 0 : e.Guid == order.Kit ? 1 : e.Guid == order.Components ? 2 : e.Guid == order.Review ? 4 : 3)];
    }

    /// <summary>True when the column is as ruled.</summary>
    /// <param name="column">The column now.</param>
    /// <param name="order">The assigned side packs.</param>
    public static bool InOrder(IReadOnlyList<ColumnEntry> column, ColumnOrder order) => column.SequenceEqual(Target(column, order));

    /// <summary>
    /// The fewest moves that put the column in order: the longest run of entries already in the target's order stays (the first such run, top first), and each other entry, in the target's order, is put right after the
    /// entry that comes before it in the target (the top for the first). Applying them in order by ACE's rule (<see cref="Apply"/>) gives <see cref="Target"/>. Empty when the column is in order.
    /// </summary>
    /// <param name="column">The column now.</param>
    /// <param name="order">The assigned side packs.</param>
    public static List<ColumnMove> Plan(IReadOnlyList<ColumnEntry> column, ColumnOrder order)
    {
        ArgumentNullException.ThrowIfNull(column);
        var target = Target(column, order);
        var stays = LongestInOrder(column, target);
        var now = column.ToList();
        var moves = new List<ColumnMove>();
        for (var i = 0; i < target.Count; i++)
        {
            var e = target[i];
            if (stays.Contains(e.Guid))
            {
                continue;
            }

            var place = i == 0 ? 0 : now.Where(x => x.Guid != e.Guid).ToList().FindIndex(x => x.Guid == target[i - 1].Guid) + 1;
            var why = e.Focus ? "a focus: the foci head the column" : e.Guid == order.Review ? "the pack of her major-cantrip pieces: lowest"
                : e.Guid == order.Kit ? "kit below the foci" : e.Guid == order.Components ? "components and trade notes below the kit" : "a pack: below the foci";
            var move = new ColumnMove(e.Guid, e.Name, place, why);
            moves.Add(move);
            now = Apply(now, move);
        }

        return moves;
    }

    /// <summary>The entries of the longest subsequence of <paramref name="column"/> that is already in <paramref name="target"/>'s order; of equal ones, the first to end.</summary>
    private static HashSet<uint> LongestInOrder(IReadOnlyList<ColumnEntry> column, List<ColumnEntry> target)
    {
        var n = column.Count;
        var rank = new int[n];
        var length = new int[n];
        var before = new int[n];
        var best = -1;
        for (var i = 0; i < n; i++)
        {
            rank[i] = target.FindIndex(t => t.Guid == column[i].Guid);
            (length[i], before[i]) = (1, -1);
            for (var j = 0; j < i; j++)
            {
                if (rank[j] < rank[i] && length[j] + 1 > length[i])
                {
                    (length[i], before[i]) = (length[j] + 1, j);
                }
            }

            if (best < 0 || length[i] > length[best])
            {
                best = i;
            }
        }

        var stays = new HashSet<uint>();
        for (var i = best; i >= 0; i = before[i])
        {
            stays.Add(column[i].Guid);
        }

        return stays;
    }

    /// <summary>The column after <paramref name="move"/> by ACE's rule (see the class remarks); an entry not in the column leaves it unchanged.</summary>
    /// <param name="column">The column before.</param>
    /// <param name="move">The move.</param>
    public static List<ColumnEntry> Apply(IReadOnlyList<ColumnEntry> column, ColumnMove move)
    {
        ArgumentNullException.ThrowIfNull(column);
        var list = column.ToList();
        var at = list.FindIndex(e => e.Guid == move.Guid);
        if (at < 0)
        {
            return list;
        }

        var entry = list[at];
        list.RemoveAt(at);
        list.Insert(Math.Clamp(move.Placement, 0, list.Count), entry);
        return list;
    }

    /// <summary>The column in one log phrase: <c>focus 'Foci of Strife', pack 'Pack', ...</c>, top first.</summary>
    /// <param name="column">The column.</param>
    public static string Words(IReadOnlyList<ColumnEntry> column)
    {
        ArgumentNullException.ThrowIfNull(column);
        return column.Count == 0 ? "empty" : string.Join(", ", column.Select(e => string.Create(CultureInfo.InvariantCulture, $"{(e.Focus ? "focus" : "pack")} '{e.Name}' 0x{e.Guid:X8}")));
    }
}
