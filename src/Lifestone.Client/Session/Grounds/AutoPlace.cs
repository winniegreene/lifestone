using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Session.Grounds;

/// <summary>One goal of a quest place: what stands there, its cell and its point.</summary>
public sealed record AutoPlaceGoal(string Name, uint Cell, Vector3 Point);

/// <summary>
/// A quest place: a travel-only overlay with no hunting profile, made from the same way-in search as a generated ground (<see cref="AutoGround.WayTo"/>), so that a quest's go step finds the place's landblock in a travel place
/// (docs/session.md section 217.8). The overlay holds places and edges only, never a ground's routes, so nothing can hunt it.
/// </summary>
public static class AutoPlace
{
    /// <summary>The overlay's <c>kind</c>: a place, not a ground.</summary>
    public const string Kind = "place";

    private static string Hex(uint v) => $"0x{v:X8}";

    private static JsonObject Point(Vector3 p) => new() { ["x"] = Math.Round(p.X, 4), ["y"] = Math.Round(p.Y, 4), ["z"] = Math.Round(p.Z, 4) };

    /// <summary>
    /// The place's overlay. Each portal of the way is an edge: the file's own when one joins the same two places, else a new one. Where she stands before a portal is the place that holds her landblock: the travel file's when it
    /// also holds the portal's landblock; a generated place (<paramref name="generated"/>, or one this overlay makes) is extended by the landblock it lacks (<c>extends</c>); otherwise a new place. The last drop's place is
    /// named <paramref name="key"/> and holds every goal's landblock. A way with no portal is a place of her start's landblock and the goals'; where a place of the hand file holds the start, it is a place of the goals' landblocks
    /// alone and a walk-only join to it (<see cref="Join"/>).
    /// </summary>
    /// <param name="key">The place's key.</param>
    /// <param name="name">The place's name.</param>
    /// <param name="route">The way to the first goal (<see cref="AutoGround.WayTo"/>).</param>
    /// <param name="goals">The goals in walk order; the first is the one the route ends at.</param>
    /// <param name="start">Where the way starts.</param>
    /// <param name="known">The travel file, with the places generated before this one merged in.</param>
    /// <param name="generated">The keys of <paramref name="known"/>'s places that come from generated overlays, not the hand file.</param>
    /// <param name="refusals">Receives the named reasons the overlay cannot be used.</param>
    public static JsonObject Overlay(string key, string name, AutoRoute route, IReadOnlyList<AutoPlaceGoal> goals, (uint Cell, Vector3 Point) start, TravelRoutes known, IReadOnlySet<string> generated, ICollection<string> refusals)
    {
        ArgumentNullException.ThrowIfNull(route);
        ArgumentNullException.ThrowIfNull(goals);
        ArgumentNullException.ThrowIfNull(known);
        ArgumentNullException.ThrowIfNull(generated);
        ArgumentNullException.ThrowIfNull(refusals);
        var (places, edges, extends) = (new JsonArray(), new JsonArray(), new JsonObject());
        var overlay = new JsonObject
        {
            ["kind"] = Kind,
            ["key"] = key,
            ["name"] = name,
            ["start"] = new JsonObject { ["cell"] = Hex(start.Cell), ["point"] = Point(start.Point) },
            ["goals"] = new JsonArray([.. goals.Select(g => (JsonNode)new JsonObject { ["name"] = g.Name, ["cell"] = Hex(g.Cell), ["point"] = Point(g.Point) })]),
            ["places"] = places,
            ["edges"] = edges,
            ["extends"] = extends,
            ["ways_home"] = new JsonArray(),
        };
        if (goals.Count == 0)
        {
            refusals.Add("TODO(auto-place-goal): the place names no goal");
            return overlay;
        }

        var goalBlocks = goals.Select(g => (ushort)(g.Cell >> 16)).Distinct().ToArray();
        if (known.PlaceAt(goalBlocks[0]) is { } already)
        {
            refusals.Add($"the travel file's place '{already.Key}' already holds landblock 0x{goalBlocks[0]:X4}{(generated.Contains(already.Key) ? " (a generated place)" : " (the hand file wins)")}: nothing to make");
            return overlay;
        }

        if (route.Hops.Count == 0 || route.Hops[^1].Portal.Guid != AutoGround.PlaceGoal)
        {
            refusals.Add(route.Refusal ?? "TODO(auto-ground-way-in): no way to the place was found");
            return overlay;
        }

        var hops = route.Hops.Take(route.Hops.Count - 1).ToArray();
        if (hops.Any(h => h.Portal.Facing is null))
        {
            var p = hops.First(h => h.Portal.Facing is null).Portal;
            refusals.Add($"TODO(auto-ground-way-in): portal {Hex(p.Guid)} '{p.Name}' was read with no facing");
            return overlay;
        }

        // The places this overlay makes, by key, and the landblocks it adds to generated places.
        var made = new Dictionary<string, (List<ushort> Landblocks, string Name, string Source)>(StringComparer.Ordinal);
        var added = new Dictionary<string, List<ushort>>(StringComparer.Ordinal);
        string? MadeAt(ushort landblock) => made.FirstOrDefault(m => m.Value.Landblocks.Contains(landblock)).Key;
        bool Holds(string place, ushort landblock) =>
            (made.TryGetValue(place, out var m) && m.Landblocks.Contains(landblock)) || (known.PlaceOf(place)?.Landblocks.Contains(landblock) ?? false) || (added.TryGetValue(place, out var a) && a.Contains(landblock));

        // The place she stands in at a landblock, holding the landblocks she walks to from there.
        string? Stand(ushort landblock, IReadOnlyList<ushort> also, string? newKey, string newName, string why)
        {
            var held = known.PlaceAt(landblock)?.Key ?? MadeAt(landblock);
            if (held is not null)
            {
                var lacks = also.Where(l => !Holds(held, l)).ToArray();
                if (lacks.Length == 0)
                {
                    return held;
                }

                if (made.TryGetValue(held, out var own))
                {
                    own.Landblocks.AddRange(lacks.Where(l => !own.Landblocks.Contains(l)));
                    return held;
                }

                if (generated.Contains(held))
                {
                    var list = added.TryGetValue(held, out var have) ? have : added[held] = [];
                    list.AddRange(lacks.Where(l => !list.Contains(l)));
                    return held;
                }

                // A place of the hand file holds her landblock and not the next: the hand file gets no landblock, and a new place of both is written, as a ground's overlay does (AutoGround.TravelOverlay).
                if (newKey is not null)
                {
                    return null;
                }
            }

            var key2 = newKey ?? $"auto-{landblock:x4}{string.Concat(also.Where(l => l != landblock).Select(l => $"-{l:x4}"))}";
            if (!made.ContainsKey(key2))
            {
                made[key2] = ([landblock, .. also.Where(l => l != landblock).Distinct()], newName, why);
            }

            return key2;
        }

        var startBlock = (ushort)(start.Cell >> 16);
        var here = Stand(startBlock, hops.Length > 0 ? [(ushort)(hops[0].Portal.Cell >> 16)] : goalBlocks, hops.Length == 0 ? key : null, hops.Length == 0 ? name : $"landblock 0x{startBlock:X4} (where the way to '{key}' starts)",
            $"AutoPlace.Overlay: the landblock of the way's start ({Hex(start.Cell)}){(hops.Length == 0 ? " and of the goals, reached by a walk alone" : ", with the landblock of its first portal")}");
        if (here is null)
        {
            // A walk alone from a place of the hand file: the hand file gets no landblock, so the goals are a new place and a walk-only join leads to it ("Joins").
            var hand = known.PlaceAt(startBlock)!.Key;
            places.Add(new JsonObject
            {
                ["key"] = key, ["name"] = name, ["landblocks"] = new JsonArray([.. goalBlocks.Where(l => known.PlaceAt(l) is null).Select(l => (JsonNode)$"0x{l:X4}")]),
                ["source"] = $"AutoPlace.Overlay: the landblocks of the goals, a walk with no portal from the hand file's place '{hand}'",
            });
            edges.Add(new JsonObject
            {
                ["key"] = $"join-{hand}-{key}", ["kind"] = TravelEdge.WalkKind, ["name"] = $"the walk to {name}", ["from"] = hand, ["to"] = key, ["cell"] = Hex(start.Cell), ["origin"] = Point(start.Point),
                ["dest_cell"] = Hex(goals[0].Cell), ["dest_origin"] = Point(goals[0].Point),
                ["source"] = $"AutoPlace.Overlay: a walk on the land from {Hex(start.Cell)} in '{hand}' to '{goals[0].Name}' {Hex(goals[0].Cell)}, with no portal; proved by the place proof's walk ({key}.walk.txt)",
            });
            overlay["where"] = key;
            return overlay;
        }

        for (var i = 0; i < hops.Length; i++)
        {
            var p = hops[i].Portal;
            var drop = (ushort)(p.Destination >> 16);
            var last = i == hops.Length - 1;
            var also = last ? goalBlocks : [(ushort)(hops[i + 1].Portal.Cell >> 16)];
            var to = Stand(drop, also, last ? key : null, last ? name : $"landblock 0x{drop:X4} ({p.Name}'s drop)",
                last ? $"AutoPlace.Overlay: the landblock of the way's last drop ({Hex(p.Destination)}) and of the goals" : $"AutoPlace.Overlay: the landblock of {p.Name}'s drop ({Hex(p.Destination)}), with the landblock of the next portal");
            if (to is null)
            {
                // The hand file's place holds the drop and not the goals: a new place of the drop and the goals, keyed by the place's own key.
                to = key;
                if (!made.ContainsKey(key))
                {
                    made[key] = ([drop, .. also.Where(l => l != drop).Distinct()], name, $"AutoPlace.Overlay: the landblock of the way's last drop ({Hex(p.Destination)}) and of the goals");
                }
            }

            if (to == here)
            {
                // TownNetworkTrip plans hops between places and none inside one: a run would walk straight at the goal, a walk the search had to leave by this portal.
                refusals.Add($"TODO(auto-place-inner-portal): '{p.Name}' {Hex(p.Guid)} stands in the place '{here}' and drops her in it ({Hex(p.Destination)}): a trip plans no hop inside a place, so the way to the goal through it is not one a run takes");
                return overlay;
            }

            var facing = p.Facing!.Value;
            var edge = known.Edges.FirstOrDefault(e => e.Guid == p.Guid && e.From == here && e.To == to);
            var edgeKey = edge?.Key ?? $"auto-{DungeonSplit.Slug(p.Name)}-{p.Guid:x8}-{here}-{to}";
            if (edge is null && !edges.Any(e => e!["key"]!.GetValue<string>() == edgeKey))
            {
                edges.Add(new JsonObject
                {
                    ["key"] = edgeKey, ["name"] = p.Name, ["from"] = here, ["to"] = to, ["wcid"] = p.Wcid, ["guid"] = Hex(p.Guid), ["cell"] = Hex(p.Cell),
                    ["origin"] = Point(p.Point), ["facing"] = new JsonObject { ["w"] = Math.Round(facing.W, 6), ["x"] = Math.Round(facing.X, 6), ["y"] = Math.Round(facing.Y, 6), ["z"] = Math.Round(facing.Z, 6) },
                    ["dest_cell"] = Hex(p.Destination), ["dest_origin"] = Point(p.DestinationPoint), ["min_level"] = p.MinLevel, ["max_level"] = p.MaxLevel is > 0 ? p.MaxLevel : null,
                    ["bitmask"] = p.Bitmask ?? 1, // no PortalBitmask row: ACE reads Unrestricted, 0x01 (Portal_Properties.cs:10 @95ef426d)
                    ["source"] = $"AutoPlace.Overlay from MapWorld.Portals: landblock_instance guid {Hex(p.Guid)} (weenie_Class_Id {p.Wcid}, {p.Name}): cell, origin and facing; weenie_properties_position object_Id {p.Wcid} position_Type 2: destination; weenie_properties_int types 86 MinLevel, 87 MaxLevel, 111 PortalBitmask (an absent row is no limit)",
                });
            }

            here = to;
        }

        foreach (var (placeKey, (landblocks, placeName, source)) in made)
        {
            places.Add(new JsonObject { ["key"] = placeKey, ["name"] = placeName, ["landblocks"] = new JsonArray([.. landblocks.Select(l => (JsonNode)$"0x{l:X4}")]), ["source"] = source });
        }

        foreach (var (placeKey, landblocks) in added)
        {
            extends[placeKey] = new JsonArray([.. landblocks.Select(l => (JsonNode)$"0x{l:X4}")]);
        }

        overlay["where"] = here;
        return overlay;
    }

    /// <summary>
    /// A walk-only join of two places (docs/session.md section 217.8, "Joins"): an overlay with one edge of kind walk and no place, from the place that holds <paramref name="start"/>'s landblock to the place that holds
    /// <paramref name="end"/>'s, whose hop walks to <paramref name="end"/>. It is used only once its walk proof stands, the same proof as a place's. Refused by name when either point is in no place, both are in one, or an edge
    /// already joins the two (the hand file's wins).
    /// </summary>
    /// <param name="key">The join's key.</param>
    /// <param name="name">The join's name.</param>
    /// <param name="start">Where the proof's walk starts, in the From place.</param>
    /// <param name="end">The point the hop walks to, in the To place.</param>
    /// <param name="goals">The proof's goals after the trip, in walk order; empty: the join's end.</param>
    /// <param name="known">The travel file, with the places generated before this one merged in.</param>
    /// <param name="generated">The keys of <paramref name="known"/>'s places that come from generated overlays.</param>
    /// <param name="refusals">Receives the named reasons the overlay cannot be used.</param>
    public static JsonObject Join(string key, string name, (uint Cell, Vector3 Point) start, AutoPlaceGoal end, IReadOnlyList<AutoPlaceGoal> goals, TravelRoutes known, IReadOnlySet<string> generated, ICollection<string> refusals)
    {
        ArgumentNullException.ThrowIfNull(end);
        ArgumentNullException.ThrowIfNull(goals);
        ArgumentNullException.ThrowIfNull(known);
        ArgumentNullException.ThrowIfNull(generated);
        ArgumentNullException.ThrowIfNull(refusals);
        var edges = new JsonArray();
        var walkGoals = goals.Count > 0 ? goals : [end];
        var overlay = new JsonObject
        {
            ["kind"] = Kind,
            ["key"] = key,
            ["name"] = name,
            ["start"] = new JsonObject { ["cell"] = Hex(start.Cell), ["point"] = Point(start.Point) },
            ["goals"] = new JsonArray([.. walkGoals.Select(g => (JsonNode)new JsonObject { ["name"] = g.Name, ["cell"] = Hex(g.Cell), ["point"] = Point(g.Point) })]),
            ["places"] = new JsonArray(),
            ["edges"] = edges,
            ["extends"] = new JsonObject(),
            ["ways_home"] = new JsonArray(),
        };
        var from = known.PlaceAt((ushort)(start.Cell >> 16));
        var to = known.PlaceAt((ushort)(end.Cell >> 16));
        if (from is null || to is null)
        {
            refusals.Add($"TODO(auto-place-join): {(from is null ? $"the start's landblock 0x{start.Cell >> 16:X4}" : $"the end's landblock 0x{end.Cell >> 16:X4}")} is in no place of the travel file: a join joins two places made before it");
            return overlay;
        }

        if (from.Key == to.Key)
        {
            refusals.Add($"the start 0x{start.Cell:X8} and the end 0x{end.Cell:X8} are both in the place '{from.Key}': nothing to join");
            return overlay;
        }

        if (known.Edges.FirstOrDefault(e => e.From == from.Key && e.To == to.Key) is { } joined)
        {
            refusals.Add($"the edge '{joined.Key}' already leads from '{from.Key}' to '{to.Key}'{(generated.Contains(from.Key) && generated.Contains(to.Key) ? string.Empty : " (the hand file wins)")}: nothing to join");
            return overlay;
        }

        edges.Add(new JsonObject
        {
            ["key"] = key, ["kind"] = TravelEdge.WalkKind, ["name"] = name, ["from"] = from.Key, ["to"] = to.Key, ["cell"] = Hex(start.Cell), ["origin"] = Point(start.Point),
            ["dest_cell"] = Hex(end.Cell), ["dest_origin"] = Point(end.Point),
            ["source"] = $"AutoPlace.Join: a walk on the land from {Hex(start.Cell)} in '{from.Key}' to '{end.Name}' {Hex(end.Cell)} in '{to.Key}', with no portal; proved by its place proof's walk ({key}.walk.txt)",
        });
        overlay["where"] = to.Key;
        return overlay;
    }

    /// <summary>What the way costs, for the place's <c>.txt</c>: each walk's metres, and, past the short chain's cap, the note that the crossing's creatures are not judged (<c>TODO(auto-ground-approach)</c>).</summary>
    public static IReadOnlyList<string> Notes(AutoRoute route, IReadOnlyList<AutoPlaceGoal> goals)
    {
        ArgumentNullException.ThrowIfNull(route);
        ArgumentNullException.ThrowIfNull(goals);
        var notes = AutoGround.WayInNotes(route).Where(n => !n.StartsWith("the entry ", StringComparison.Ordinal)).ToList();
        for (var i = 1; i < goals.Count; i++)
        {
            notes.Add(string.Create(CultureInfo.InvariantCulture, $"then walk {Vector2.Distance(Global(goals[i - 1]), Global(goals[i])):0.#} m (straight) from '{goals[i - 1].Name}' to '{goals[i].Name}'"));
        }

        notes.Add("TODO(auto-place-way-home): the overlay writes no way home by portals; a trip to the place needs Lifestone Recall in her book (TownNetworkTrip.Judge: no-way-back without it)");
        return notes;
    }

    private static Vector2 Global(AutoPlaceGoal g) => new(((g.Cell >> 24) * 192f) + g.Point.X, (((g.Cell >> 16) & 0xFF) * 192f) + g.Point.Y);
}
