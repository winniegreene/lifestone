using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Session.Grounds;

/// <summary>So many creatures of one weenie class in a group on the way in.</summary>
/// <param name="Wcid">The weenie class id.</param>
/// <param name="Count">How many at most stand at once.</param>
public readonly record struct WayInKind(uint Wcid, int Count);

/// <summary>One group that may stand at an outdoor spot: its kinds, the chance it stands there when she passes, how far from the spot its creatures stand, and how the rows give it.</summary>
/// <param name="Kinds">The kinds, each with the most of it at once.</param>
/// <param name="Presence">The chance the group stands there when she passes (1 for a group the generator always fills).</param>
/// <param name="SpreadMetres">How far from the spot its creatures stand: the generator's scatter radius, or a Specific row's offset.</param>
/// <param name="Why">The rows that give it.</param>
public sealed record WayInGroup(IReadOnlyList<WayInKind> Kinds, double Presence, double SpreadMetres, string Why)
{
    /// <summary>The kinds as one key, "wcid x count" by weenie class: the rating's cache key.</summary>
    public string Key => string.Join(",", Kinds.OrderBy(k => k.Wcid).Select(k => string.Create(CultureInfo.InvariantCulture, $"{k.Wcid}x{k.Count}")));
}

/// <summary>An outdoor spot a generator stands at, with the groups it may keep there.</summary>
/// <param name="Source">The row that places it.</param>
/// <param name="Landblock">The landblock, 0xXXYY.</param>
/// <param name="Global">The spot in global metres (the landblock's index times 192 plus the local point).</param>
/// <param name="Groups">The groups it may keep there.</param>
public sealed record WayInSpot(string Source, ushort Landblock, Vector2 Global, IReadOnlyList<WayInGroup> Groups);

/// <summary>Her rating of one group.</summary>
/// <param name="Won">The rating's verdict is not a loss.</param>
/// <param name="Death">The death chance the ranking reads of the fight (<c>RatedSpotHer.Death</c>).</param>
/// <param name="WakeMetres">The widest wake of its kinds (<c>Incoming.WakeMetres</c>).</param>
/// <param name="Why">The rating's reason.</param>
public readonly record struct WayInRating(bool Won, double Death, double WakeMetres, string Why);

/// <summary>A group at a spot with her rating of it, the chance it kills her there (its presence times the fight's death chance) and the disc a walk keeps out of when that chance is over the bar.</summary>
/// <param name="Spot">The spot.</param>
/// <param name="Group">The group.</param>
/// <param name="Rating">Her rating of it, or null when a kind has no numbers.</param>
/// <param name="Risk">The group's presence times the fight's death chance; 0 when not rated.</param>
/// <param name="RadiusMetres">The disc round the spot: the wake and the spread, both bodies' radii (<see cref="NavCreatures.AggroRadius(float, float)"/>) and <see cref="WayInCreatures.MarginMetres"/>.</param>
/// <param name="Closes">The risk is over the death bar: a walk must not enter the disc.</param>
public sealed record WayInDisc(WayInSpot Spot, WayInGroup Group, WayInRating? Rating, double Risk, double RadiusMetres, bool Closes)
{
    /// <summary>The group and its verdict in a line.</summary>
    public string Line => WayInCreatures.GroupText(Group) + string.Create(CultureInfo.InvariantCulture, $" at {Spot.Source}, landblock 0x{Spot.Landblock:X4}: ")
        + (Rating is not { } r
            ? $"not rated ({Group.Why})"
            : string.Create(CultureInfo.InvariantCulture, $"{(r.Won ? "she wins" : "she loses")} ({r.Why}); death {100 * r.Death:0.#}%, stands there {100 * Group.Presence:0.##}% ({Group.Why}), risk {100 * Risk:0.##}%{(Closes ? $", over the bar: its disc of {RadiusMetres:0.#} m (wake {r.WakeMetres:0.#} m, spread {Group.SpreadMetres:0.#} m) is closed" : string.Empty)}"));
}

/// <summary>A disc a walk keeps out of, as the walk proof reads it back from the ground's <c>.creatures.json</c>.</summary>
/// <param name="Centre">The spot, global metres.</param>
/// <param name="RadiusMetres">The disc's radius.</param>
/// <param name="Line">What it is and why it is closed.</param>
public readonly record struct WayInClosed(Vector2 Centre, double RadiusMetres, string Line);

/// <summary>How a walk's route passes one closed disc.</summary>
/// <param name="Disc">The disc.</param>
/// <param name="Metres">The route's least distance from its centre.</param>
public readonly record struct WayInPass(WayInClosed Disc, double Metres)
{
    /// <summary>The route comes within the disc.</summary>
    public bool Enters => Metres < Disc.RadiusMetres;
}

/// <summary>
/// The outdoor creatures of a generated ground's way in (docs/session.md section 217.1, "Creatures on the way in"): the groups the world's outdoor generators may keep near each surface walk, rated on her sheet, and the
/// discs she must not enter. A source is a row of the <c>encounter</c> table (ACE spawns its generator at the cell's corner, <c>Landblock.SpawnEncounters</c>) or an outdoor <c>landblock_instance</c> row of a generator weenie;
/// either keeps what its profile rows make (<c>WorldObject_Generators.SelectAProfile</c>). Not retail: Lifestone's own.
/// </summary>
public static class WayInCreatures
{
    /// <summary>
    /// The metres added to a disc past the wake, the spread and the bodies. A setting, not a game number: her walk's line and a creature's step off its spawn are not modelled, and the walk proof judges the body's own path
    /// against the same disc.
    /// </summary>
    public const double MarginMetres = 10;

    /// <summary>How far past a closed disc's edge a walk's lines still name it, in metres: a setting for the notes, not a judge.</summary>
    public const double NearMetres = 50;

    /// <summary>How deep a generator's profile rows that make generators are followed: a setting, the dungeon draft's own (<c>GroundDraft.NestedDepth</c>).</summary>
    private const int NestedDepth = 4;

    /// <summary>PropertyInt MaxGeneratedObjects (ACE.Entity/Enum/Properties/PropertyInt.cs:81 @95ef426d): the most a generator keeps at once.</summary>
    internal const int MaxGeneratedObjectsProperty = 81;

    /// <summary>PropertyFloat GeneratorRadius (ACE.Entity/Enum/Properties/PropertyFloat.cs:43 @95ef426d): how far round it a generator's Scatter row puts what it makes (<c>GeneratorProfile.Spawn_Scatter</c>).</summary>
    internal const int GeneratorRadiusProperty = 43;

    /// <summary>The first pass over the world SQL dump: every table but <c>landblock_instance</c>, which comes before the generators' rows in the dump and is read by <see cref="InstanceTables"/>.</summary>
    internal static IReadOnlyDictionary<string, Func<SqlRow, bool>> FirstTables() => new Dictionary<string, Func<SqlRow, bool>>(StringComparer.Ordinal)
    {
        ["encounter"] = _ => true,
        ["landblock_instance_link"] = _ => true,
        ["weenie"] = r => r.L("type") == GroundDraft.CreatureType,
        ["weenie_properties_generator"] = _ => true,
        ["weenie_properties_int"] = r => r.L("type") == MaxGeneratedObjectsProperty,
        ["weenie_properties_float"] = r => r.L("type") == GeneratorRadiusProperty,
    };

    /// <summary>The second pass: the outdoor <c>landblock_instance</c> rows of a generator weenie, and the rows a link makes a generator's child.</summary>
    /// <param name="first">The first pass's tables.</param>
    internal static IReadOnlyDictionary<string, Func<SqlRow, bool>> InstanceTables(IReadOnlyDictionary<string, SqlTable> first)
    {
        var generators = Rows(first, "weenie_properties_generator").Select(r => (uint)r.L("object_Id")).ToHashSet();
        var children = Rows(first, "landblock_instance_link").Select(r => (uint)r.L("child_GUID")).ToHashSet();
        return new Dictionary<string, Func<SqlRow, bool>>(StringComparer.Ordinal)
        {
            ["landblock_instance"] = r => Outdoor((uint)r.L("obj_Cell_Id")) && (generators.Contains((uint)r.L("weenie_Class_Id")) || children.Contains((uint)r.L("guid"))),
        };
    }

    private static IEnumerable<SqlRow> Rows(IReadOnlyDictionary<string, SqlTable> tables, string table) => tables.TryGetValue(table, out var t) ? t.View() : [];

    private static bool Outdoor(uint cell) => (cell & 0xFFFF) < 0x100;

    /// <summary>A point in global metres: the landblock's index times 192 plus the local point. Meaningful for an outdoor cell or a building's.</summary>
    public static Vector2 Global(uint cell, Vector3 point) => new(((cell >> 24) * 192f) + point.X, (((cell >> 16) & 0xFF) * 192f) + point.Y);

    /// <summary>
    /// Every outdoor spot of the two passes' tables, by landblock: each encounter row's generator at its cell's corner (<see cref="TravelDangerCell.Global"/>), and each outdoor placed generator at its row's origin. A placed
    /// generator with links keeps its linked creatures, each at its own row's point, as one group always there; any other keeps what its profile rows make (<see cref="GeneratorRules"/>).
    /// </summary>
    /// <param name="tables">The first pass's tables with the second's <c>landblock_instance</c>.</param>
    internal static IReadOnlyDictionary<ushort, List<WayInSpot>> Spots(IReadOnlyDictionary<string, SqlTable> tables)
    {
        var rules = new GeneratorRules(tables);
        var spots = new Dictionary<ushort, List<WayInSpot>>();
        void Add(WayInSpot spot)
        {
            if (spot.Groups.Count > 0)
            {
                (spots.TryGetValue(spot.Landblock, out var list) ? list : spots[spot.Landblock] = []).Add(spot);
            }
        }

        foreach (var e in Rows(tables, "encounter"))
        {
            var cell = new TravelDangerCell((ushort)e.L("landblock"), (int)e.L("cell_X"), (int)e.L("cell_Y"));
            var wcid = (uint)e.L("weenie_Class_Id");
            Add(new WayInSpot(string.Create(CultureInfo.InvariantCulture, $"the encounter at cell ({cell.CellX}, {cell.CellY}) (generator wcid {wcid})"), cell.Landblock, cell.Global, rules.GroupsOf(wcid)));
        }

        var instances = Rows(tables, "landblock_instance").ToDictionary(r => (uint)r.L("guid"));
        var links = Rows(tables, "landblock_instance_link").GroupBy(r => (uint)r.L("parent_GUID")).ToDictionary(g => g.Key, g => g.Select(r => (uint)r.L("child_GUID")).ToArray());
        foreach (var g in instances.Values.Where(r => rules.IsGenerator((uint)r.L("weenie_Class_Id"))).OrderBy(r => r.L("guid")))
        {
            var (guid, wcid, cell) = ((uint)g.L("guid"), (uint)g.L("weenie_Class_Id"), (uint)g.L("obj_Cell_Id"));
            var at = Global(cell, new Vector3((float)g.F("origin_X"), (float)g.F("origin_Y"), 0));
            var source = string.Create(CultureInfo.InvariantCulture, $"the placed generator 0x{guid:X8} (wcid {wcid})");
            if (links.TryGetValue(guid, out var children))
            {
                // ACE spawns a linked generator's children where their rows stand, in place of its profile rows' own spawns (GroundDraft.World reads them so).
                var kids = children.Where(instances.ContainsKey).Select(c => instances[c]).ToArray();
                var kinds = kids.GroupBy(c => (uint)c.L("weenie_Class_Id")).Select(k => new WayInKind(k.Key, k.Count())).ToArray();
                var spread = kids.Select(c => (double)Vector2.Distance(at, Global((uint)c.L("obj_Cell_Id"), new Vector3((float)c.F("origin_X"), (float)c.F("origin_Y"), 0)))).DefaultIfEmpty(0).Max();
                Add(new WayInSpot(source, (ushort)(cell >> 16), at, kinds.Length == 0 ? [] : [new WayInGroup(kinds, 1, spread, $"its {kids.Length} linked creature(s), always kept")]));
                continue;
            }

            Add(new WayInSpot(source, (ushort)(cell >> 16), at, rules.GroupsOf(wcid)));
        }

        return spots;
    }

    /// <summary>
    /// A generator weenie's profile rows as groups, cached by weenie (<c>WorldObject_Generators.SelectAProfile</c>, <c>GetAdjustedProbability</c>, <c>GetSpawnObjectsForProfile</c> @95ef426d). A row of Probability -1 is filled
    /// whenever the generator is under its MaxGeneratedObjects; the others are a pick, each row's share the rise of its Probability over the row before (from 0 again after a fall) over the picks' total. The groups:
    /// the always-filled creatures alone; with each picked kind (its rows' counts together, at most the slots the always-filled leave), standing when at least one of those slots picks it; and with each group of a
    /// generator a row makes, its chance times the row's. A creature that is a generator too (the Raider Juggernaut, wcid 36836, keeps a Dire Champion Lugian: its own profile row in the pinned dump) is a kind, alone and with
    /// each group it keeps. The safe side: a kind's count is the most at once, with the chance of one.
    /// </summary>
    private sealed class GeneratorRules(IReadOnlyDictionary<string, SqlTable> tables)
    {
        private readonly Dictionary<uint, SqlRow[]> _profiles = Rows(tables, "weenie_properties_generator").GroupBy(r => (uint)r.L("object_Id")).ToDictionary(g => g.Key, g => g.OrderBy(r => r.L("id")).ToArray());
        private readonly Dictionary<uint, int> _caps = Rows(tables, "weenie_properties_int").Where(r => r.L("type") == MaxGeneratedObjectsProperty).GroupBy(r => (uint)r.L("object_Id")).ToDictionary(g => g.Key, g => (int)g.First().L("value"));
        private readonly Dictionary<uint, double> _radius = Rows(tables, "weenie_properties_float").Where(r => r.L("type") == GeneratorRadiusProperty).GroupBy(r => (uint)r.L("object_Id")).ToDictionary(g => g.Key, g => g.First().F("value"));
        private readonly HashSet<uint> _creatures = Rows(tables, "weenie").Where(r => r.L("type") == GroundDraft.CreatureType).Select(r => (uint)r.L("class_Id")).ToHashSet();
        private readonly Dictionary<uint, IReadOnlyList<WayInGroup>> _groups = [];

        public bool IsGenerator(uint wcid) => _profiles.ContainsKey(wcid);

        public IReadOnlyList<WayInGroup> GroupsOf(uint wcid) => Groups(wcid, 1, [wcid]);

        private IReadOnlyList<WayInGroup> Groups(uint generator, int depth, List<uint> chain)
        {
            if (_groups.TryGetValue(generator, out var known))
            {
                return known;
            }

            if (!_profiles.TryGetValue(generator, out var all))
            {
                return [];
            }

            var rows = all.Where(r => r.L("weenie_Class_Id") != 0 && (r.L("where_Create") & GroundDraft.NotStandingLocations) == 0).ToArray();
            var cap = _caps.TryGetValue(generator, out var c) && c > 0 ? c : int.MaxValue;
            var radius = _radius.GetValueOrDefault(generator);

            // The pick rows' shares: GetAdjustedProbability's rise over the row before, counted over every row of the profile list in order.
            var widths = new Dictionary<SqlRow, double>();
            var last = 0.0;
            foreach (var r in all)
            {
                var p = r.F("probability", -1);
                if (p < 0)
                {
                    continue;
                }

                last = last > p ? 0 : last;
                widths[r] = p - last;
                last = p;
            }

            var total = widths.Values.Sum(); // every row's, a loot row's too, as GetTotalProbability counts them
            // max_Create -1: as many as the generator's cap allows (GetSpawnObjectsForProfile); with no cap, one, named in the docs' open list
            int Count(SqlRow r) => r.L("max_Create") is var m && m < 0 ? (cap == int.MaxValue ? 1 : cap) : (int)Math.Clamp(m, 1, 1000);
            double Spread(SqlRow r) => (r.L("where_Create") & GroundDraft.SpecificLocation) != 0 && (r.IsNull("obj_Cell_Id") || r.L("obj_Cell_Id") == 0)
                ? new Vector2((float)r.F("origin_X"), (float)r.F("origin_Y")).Length()
                : (r.L("where_Create") & GroundDraft.ScatterLocation) != 0 ? radius : 0;

            var made = new List<WayInGroup>();
            var always = new Dictionary<uint, int>();
            var alwaysSpread = 0.0;
            var left = cap;
            var nested = new List<(SqlRow Row, double Chance, int Times, bool Self)>(); // Self: the row's creature stands beside what it keeps, and the base does not hold it
            foreach (var r in rows.Where(r => r.F("probability", -1) < 0))
            {
                var wcid = (uint)r.L("weenie_Class_Id");
                var n = Math.Min(Count(r), left);
                if (n <= 0)
                {
                    continue;
                }

                left -= n;
                if (_profiles.ContainsKey(wcid))
                {
                    nested.Add((r, 1, n, false));
                    if (!_creatures.Contains(wcid))
                    {
                        continue;
                    }
                }

                always[wcid] = always.GetValueOrDefault(wcid) + n;
                alwaysSpread = Math.Max(alwaysSpread, Spread(r));
            }

            var baseKinds = always.Select(k => new WayInKind(k.Key, k.Value)).ToArray();
            if (baseKinds.Length > 0)
            {
                made.Add(new WayInGroup(baseKinds, 1, alwaysSpread, string.Create(CultureInfo.InvariantCulture, $"generator wcid {generator}'s rows of Probability -1, always filled")));
            }

            // The slots the always-filled rows leave are picked one at a time; a kind stands when at least one of them picks it.
            var slots = cap == int.MaxValue ? (int)Math.Min(1000, rows.Where(widths.ContainsKey).Sum(r => (long)Count(r))) : left;
            if (slots > 0 && total > 0)
            {
                foreach (var pick in rows.Where(r => widths.TryGetValue(r, out var w) && w > 0).GroupBy(r => (uint)r.L("weenie_Class_Id")))
                {
                    var share = pick.Sum(r => widths[r]) / total;
                    var chance = 1 - Math.Pow(1 - share, slots);
                    var n = Math.Min(pick.Sum(Count), slots);
                    if (_profiles.ContainsKey(pick.Key))
                    {
                        nested.Add((pick.First(), chance, n, _creatures.Contains(pick.Key)));
                        if (!_creatures.Contains(pick.Key))
                        {
                            continue;
                        }
                    }

                    made.Add(new WayInGroup([.. With(baseKinds, new WayInKind(pick.Key, n))], chance, Math.Max(alwaysSpread, pick.Max(Spread)),
                        string.Create(CultureInfo.InvariantCulture, $"generator wcid {generator} picks wcid {pick.Key} at a share of {100 * share:0.###}% in each of {slots} slot(s), up to {n} at once")));
                }
            }

            foreach (var (row, chance, times, self) in nested)
            {
                var inner = (uint)row.L("weenie_Class_Id");
                if (depth >= NestedDepth || chain.Contains(inner))
                {
                    continue; // deeper than the draft follows, or a loop: the draft's own rule (TODO(ground-draft-nested-deep))
                }

                foreach (var g in Groups(inner, depth + 1, [.. chain, inner]))
                {
                    var kinds = g.Kinds.Aggregate(self ? With(baseKinds, new WayInKind(inner, times)) : baseKinds, (acc, k) => With(acc, k with { Count = k.Count * times }));
                    made.Add(new WayInGroup([.. kinds], chance * g.Presence, Math.Max(alwaysSpread, Spread(row) + g.SpreadMetres),
                        string.Create(CultureInfo.InvariantCulture, $"generator wcid {generator} makes {times} of {(_creatures.Contains(inner) ? "the creature" : "the generator")} wcid {inner}{(chance < 1 ? $" at a chance of {100 * chance:0.###}%" : string.Empty)}, which keeps: {g.Why}")));
                }
            }

            return _groups[generator] = made;
        }

        private static IEnumerable<WayInKind> With(IEnumerable<WayInKind> kinds, WayInKind add)
        {
            var list = kinds.ToList();
            var at = list.FindIndex(k => k.Wcid == add.Wcid);
            if (at < 0)
            {
                list.Add(add);
            }
            else
            {
                list[at] = list[at] with { Count = list[at].Count + add.Count };
            }

            return list;
        }
    }

    /// <summary>A group's kinds in words: "2 x Raider Juggernaut (wcid 36836)", by the bestiary's names.</summary>
    public static string GroupText(WayInGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        return string.Join(" and ", group.Kinds.Select(k => string.Create(CultureInfo.InvariantCulture, $"{k.Count} x {Bestiary.Find(k.Wcid)?.Identity.Name ?? "?"} (wcid {k.Wcid})")));
    }

    /// <summary>
    /// The groups of <paramref name="spots"/> rated on her, each rating asked once a group's kinds: a group closes its disc when its presence times the fight's death chance with her heals (<see cref="WayInRating.Death"/>, the
    /// simulator's measure) is over <paramref name="deathBar"/>, the bar the way in's crossings are judged by (<c>GroundPickRule.DeathBar</c>, 1 %). The no-heal race's won or lost does not close one.
    /// </summary>
    /// <param name="spots">The spots.</param>
    /// <param name="rate">Her rating of a group's kinds, or null when one has no numbers.</param>
    /// <param name="deathBar">The bar.</param>
    /// <param name="cache">The ratings asked so far, by <see cref="WayInGroup.Key"/>; kept between calls.</param>
    public static IEnumerable<WayInDisc> Rate(IEnumerable<WayInSpot> spots, Func<IReadOnlyList<WayInKind>, WayInRating?> rate, double deathBar, IDictionary<string, WayInRating?> cache)
    {
        ArgumentNullException.ThrowIfNull(spots);
        ArgumentNullException.ThrowIfNull(rate);
        ArgumentNullException.ThrowIfNull(cache);
        foreach (var spot in spots)
        {
            foreach (var group in spot.Groups)
            {
                if (!cache.TryGetValue(group.Key, out var rating))
                {
                    cache[group.Key] = rating = rate(group.Kinds);
                }

                var risk = rating is { } r ? group.Presence * r.Death : 0;
                var radius = rating is { } w ? NavCreatures.AggroRadius((float)(w.WakeMetres + group.SpreadMetres)) + MarginMetres : 0;
                yield return new WayInDisc(spot, group, rating, risk, radius, rating is not null && risk > deathBar);
            }
        }
    }

    /// <summary>The least distance from <paramref name="point"/> to the line through <paramref name="line"/>'s points in order; a line of one point is that point.</summary>
    public static double Distance(Vector2 point, IReadOnlyList<Vector2> line)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (line.Count == 0)
        {
            return double.PositiveInfinity;
        }

        var best = (double)Vector2.Distance(point, line[0]);
        for (var i = 1; i < line.Count; i++)
        {
            var (a, b) = (line[i - 1], line[i]);
            var ab = b - a;
            var t = ab.LengthSquared() == 0 ? 0 : Math.Clamp(Vector2.Dot(point - a, ab) / ab.LengthSquared(), 0, 1);
            best = Math.Min(best, Vector2.Distance(point, a + (t * ab)));
        }

        return best;
    }

    /// <summary>The landblocks a line comes within one landblock of: the ones whose spots a walk along it is judged by. A disc wider than a landblock (192 m) is named by <see cref="JudgeWalk"/>.</summary>
    public static IReadOnlySet<ushort> LandblocksNear(IReadOnlyList<Vector2> line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var near = new HashSet<ushort>();
        for (var i = 0; i < line.Count; i++)
        {
            var (a, b) = (line[i], line[Math.Min(i + 1, line.Count - 1)]);
            var steps = Math.Max(1, (int)Math.Ceiling(Vector2.Distance(a, b) / 24f));
            for (var s = 0; s <= steps; s++)
            {
                var at = Vector2.Lerp(a, b, (float)s / steps);
                var (x, y) = ((int)MathF.Floor(at.X / 192f), (int)MathF.Floor(at.Y / 192f));
                for (var dx = -1; dx <= 1; dx++)
                {
                    for (var dy = -1; dy <= 1; dy++)
                    {
                        if (x + dx is >= 0 and <= 255 && y + dy is >= 0 and <= 255)
                        {
                            near.Add((ushort)(((x + dx) << 8) | (y + dy)));
                        }
                    }
                }
            }
        }

        return near;
    }

    /// <summary>
    /// A surface walk judged against the groups near its route: the closed discs within <see cref="NearMetres"/> of their edge, each with the route's least distance; the refusal when the route enters one, naming each group
    /// (<c>TODO(auto-ground-way-in-creatures)</c>).
    /// </summary>
    /// <param name="walk">The walk, for the lines: its metres, ends and portal.</param>
    /// <param name="line">The route, global metres.</param>
    /// <param name="route">How the route was made, for the lines.</param>
    /// <param name="discs">The rated groups of the spots within a landblock of the route (<see cref="LandblocksNear"/>).</param>
    public static WayInWalk JudgeWalk(string walk, IReadOnlyList<Vector2> line, string route, IReadOnlyList<WayInDisc> discs)
    {
        ArgumentNullException.ThrowIfNull(discs);
        var closed = discs.Where(d => d.Closes).Select(d => (Disc: d, Metres: Distance(d.Spot.Global, line))).Where(p => p.Metres < p.Disc.RadiusMetres + NearMetres).OrderBy(p => p.Metres).ToArray();
        var lines = closed.Select(p => string.Create(CultureInfo.InvariantCulture, $"{(p.Metres < p.Disc.RadiusMetres ? "ENTERS" : "clear of")} {p.Disc.Line}; the route passes {p.Metres:0.#} m from it")).ToList();
        var unrated = discs.Where(d => d.Rating is null).Select(d => d.Group.Key).Distinct().Count();
        var wide = discs.Where(d => d.RadiusMetres > 192).Select(d => d.Group.Key).Distinct().ToArray();
        var summary = string.Create(CultureInfo.InvariantCulture, $"{walk}: its route ({route}) passes {discs.Select(d => d.Spot).Distinct().Count()} spot(s) of outdoor creatures within a landblock, {discs.Count} group(s) that may stand there; {discs.Count(d => d.Closes)} close their disc, {closed.Count(p => p.Metres < p.Disc.RadiusMetres)} of them on the route")
            + (unrated > 0 ? string.Create(CultureInfo.InvariantCulture, $"; TODO(auto-ground-way-in-creatures-unrated): {unrated} group(s) have a kind with no numbers and close nothing") : string.Empty)
            + (wide.Length > 0 ? $"; TODO(auto-ground-way-in-creatures-wide): the disc of {string.Join(", ", wide)} is wider than a landblock, and only the spots within one of the route are judged" : string.Empty);
        var entered = closed.Where(p => p.Metres < p.Disc.RadiusMetres).ToArray();
        var refusal = entered.Length == 0 ? null
            : string.Create(CultureInfo.InvariantCulture, $"TODO(auto-ground-way-in-creatures): {walk}: its route ({route}) enters the wake of {entered.Length} group(s) she loses to: {string.Join("; ", entered.Take(4).Select(p => $"{GroupText(p.Disc.Group)}, landblock 0x{p.Disc.Spot.Landblock:X4}, death {100 * p.Disc.Rating!.Value.Death:0.#}%, stands there {100 * p.Disc.Group.Presence:0.##}%, {p.Metres:0} m from the route"))}{(entered.Length > 4 ? $" and {entered.Length - 4} more" : string.Empty)}");
        return new WayInWalk([summary, .. lines], refusal, [.. discs.Where(d => d.Closes)]);
    }

    /// <summary>
    /// The walk searched round the groups near it, by the walks' own planner over <paramref name="map"/> (docs/session.md section 200.6): each closed disc a wall, as a live walk's creature she cannot beat is
    /// (<see cref="WalkAwareness.WallFor"/>), and each other rated disc a cost. The route in global metres, or null with the planner's reason when no plan keeps out of every wall.
    /// </summary>
    /// <param name="map">The tiles of the landblocks round the walk.</param>
    /// <param name="from">Her start.</param>
    /// <param name="goal">The portal she walks to, as an object goal within its use range.</param>
    /// <param name="discs">The rated groups near the walk (<see cref="Rate"/>).</param>
    /// <param name="why">The planner's status and reason when there is no route; else its length.</param>
    public static IReadOnlyList<Vector2>? Search(NavMap map, NavPoint from, NavGoal goal, IReadOnlyList<WayInDisc> discs, out string why)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(goal);
        ArgumentNullException.ThrowIfNull(discs);
        var planner = new PathPlanner(map) { Creatures = new NavCreatures() };
        planner.Creatures.Set(discs.Where(d => d.Rating is not null && d.RadiusMetres > 0).Select((d, i) => d.Closes
            ? Wall((uint)i + 1, d.Spot.Global, d.RadiusMetres)
            : new NavCreature((uint)i + 1, d.Spot.Global, (float)d.RadiusMetres)));
        var plan = planner.Plan(from, goal);
        if (plan.Status != NavStatus.Found || plan.Route is not { } route)
        {
            why = string.Create(CultureInfo.InvariantCulture, $"no plan keeps out of the {discs.Count(d => d.Closes)} closed disc(s): {plan.Status}{(plan.Reason is { } reason ? " " + reason : string.Empty)}");
            return null;
        }

        var line = route.Vertices.Select(v => v.Global).ToList();
        why = string.Create(CultureInfo.InvariantCulture, $"the planner's search round the closed discs, {route.ArcLength:0.#} m; {ClosestPasses(line, discs)}");
        return line;
    }

    /// <summary>
    /// A closed disc as the walks' planner keeps out of it: a wall of its radius and <see cref="WalkAwareness.WallMarginMetres"/>, as a live walk's creature she cannot beat is (<see cref="WalkAwareness.WallFor"/>), at
    /// <see cref="WalkAwareness.AvoidWeight"/>. The one wall of the generator's search (<see cref="Search"/>) and of the walk proof's body (<see cref="WayInWalls"/>), so the route the generator accepts round a disc is the
    /// route the body plans, and <see cref="FirstEntered"/> checks it against the disc itself.
    /// </summary>
    /// <param name="id">The wall's id on the creature layer: not a game object's.</param>
    /// <param name="centre">The disc's centre, global metres.</param>
    /// <param name="radiusMetres">The disc's radius.</param>
    public static NavCreature Wall(uint id, Vector2 centre, double radiusMetres) =>
        new(id, centre, (float)radiusMetres, Weight: WalkAwareness.AvoidWeight, Wall: (float)radiusMetres + WalkAwareness.WallMarginMetres);

    /// <summary>For each kind of the closed discs, the nearest the route comes to the edge of one of its discs, in metres outside it, nearest first.</summary>
    /// <param name="route">The route, global metres.</param>
    /// <param name="discs">The rated groups.</param>
    public static string ClosestPasses(IReadOnlyList<Vector2> route, IEnumerable<WayInDisc> discs)
    {
        ArgumentNullException.ThrowIfNull(route);
        ArgumentNullException.ThrowIfNull(discs);
        var nearest = new Dictionary<uint, double>();
        foreach (var d in discs.Where(d => d.Closes))
        {
            var clear = Enumerable.Range(0, Math.Max(0, route.Count - 1)).Select(i => (double)SegmentDistance(d.Spot.Global, route[i], route[i + 1])).DefaultIfEmpty(double.PositiveInfinity).Min() - d.RadiusMetres;
            foreach (var k in d.Group.Kinds)
            {
                nearest[k.Wcid] = Math.Min(nearest.GetValueOrDefault(k.Wcid, double.PositiveInfinity), clear);
            }
        }

        return nearest.Count == 0
            ? "no closed disc near it"
            : "closest pass outside each closed kind's discs: " + string.Join(", ", nearest.OrderBy(p => p.Value).Select(p => string.Create(CultureInfo.InvariantCulture, $"{Bestiary.Find(p.Key)?.Identity.Name ?? "?"} (wcid {p.Key}) {p.Value:0.0} m")));
    }

    private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var t = ab.LengthSquared() > 0f ? Math.Clamp(Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0f, 1f) : 0f;
        return Vector2.Distance(p, a + (t * ab));
    }

    /// <summary>The closed discs as the ground's <c>.creatures.json</c> holds them, for the walk proof (<see cref="ReadClosed"/>).</summary>
    public static string ClosedJson(IEnumerable<WayInDisc> discs, double deathBar)
    {
        ArgumentNullException.ThrowIfNull(discs);
        var list = new JsonArray([.. discs.Where(d => d.Closes).DistinctBy(d => (d.Spot.Global, d.Group.Key)).Select(d => (JsonNode)new JsonObject
        {
            ["x"] = Math.Round(d.Spot.Global.X, 3),
            ["y"] = Math.Round(d.Spot.Global.Y, 3),
            ["radius"] = Math.Round(d.RadiusMetres, 3),
            ["line"] = d.Line,
        })]);
        return new JsonObject
        {
            ["death_bar"] = deathBar,
            ["source"] = "AutoGroundRunTests with LIFESTONE_AUTO_GROUND_WAY_IN_CREATURES: the closed discs of the groups near the way in's surface walks (WayInCreatures)",
            ["closed"] = list,
        }.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";
    }

    /// <summary>The closed discs of a ground's <c>.creatures.json</c> (<see cref="ClosedJson"/>).</summary>
    /// <exception cref="JsonException">The text is not one.</exception>
    public static IReadOnlyList<WayInClosed> ReadClosed(string json)
    {
        var root = JsonNode.Parse(json)?["closed"]?.AsArray() ?? throw new JsonException("no 'closed' array: not a .creatures.json");
        return [.. root.Select(n => new WayInClosed(new Vector2(n!["x"]!.GetValue<float>(), n["y"]!.GetValue<float>()), n["radius"]!.GetValue<double>(), n["line"]!.GetValue<string>()))];
    }

    /// <summary>The first closed disc a body's path enters: the path's points in global metres, judged in order. Null when it enters none.</summary>
    /// <param name="path">The body's points, global metres.</param>
    /// <param name="closed">The closed discs.</param>
    public static WayInPass? FirstEntered(IEnumerable<Vector2> path, IReadOnlyList<WayInClosed> closed)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(closed);
        foreach (var p in path)
        {
            foreach (var d in closed)
            {
                if (Vector2.Distance(p, d.Centre) < d.RadiusMetres)
                {
                    return new WayInPass(d, Vector2.Distance(p, d.Centre));
                }
            }
        }

        return null;
    }
}

/// <summary>
/// The closed discs of a ground's way in as a walk's creature layer (<see cref="INavCreatureFeed"/>): each a wall (<see cref="WayInCreatures.Wall"/>), so the walk proof's body plans round them as the generator's search did.
/// Every disc is given whatever the distance: the search knew them all from the start, and a plan that met one only at the runner's look would not be the route the search judged.
/// </summary>
/// <param name="closed">The closed discs (<see cref="WayInCreatures.ReadClosed"/>).</param>
public sealed class WayInWalls(IReadOnlyList<WayInClosed> closed) : INavCreatureFeed
{
    /// <inheritdoc/>
    public void Fill(Vector2 from, float maxMetres, List<NavCreature> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        into.Clear();
        for (var i = 0; i < closed.Count; i++)
        {
            into.Add(WayInCreatures.Wall((uint)i + 1, closed[i].Centre, closed[i].RadiusMetres));
        }
    }
}

/// <summary>A surface walk of the way in judged against the creatures near its route (<see cref="WayInCreatures.JudgeWalk"/>).</summary>
/// <param name="Lines">The summary, then each closed disc near the route, for the ground's text.</param>
/// <param name="Refusal">The named refusal when the route enters a closed disc, or null.</param>
/// <param name="Closed">Every closed disc of the spots judged, near the route or not: the walk proof judges the body's own path against them.</param>
public sealed record WayInWalk(IReadOnlyList<string> Lines, string? Refusal, IReadOnlyList<WayInDisc> Closed);
