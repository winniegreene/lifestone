using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Travel;
using Lifestone.Data.World.Cells;

namespace Lifestone.Client.Session.Grounds;

/// <summary>The place a generated ground holds at: the dungeon maps' best spot for the character (<c>SpotRanking</c>), with the ranking's own line as its source.</summary>
/// <param name="Cell">The room.</param>
/// <param name="Point">The point, landblock-local.</param>
/// <param name="XpPerHour">The ranking's experience an hour standing there.</param>
/// <param name="Source">The ranking's reason line and the run it came from.</param>
public sealed record AutoSpot(uint Cell, Vector3 Point, double XpPerHour, string Source);

/// <summary>The character's numbers against one creature kind, from the fight simulator's kills file.</summary>
/// <param name="Wcid">The kind.</param>
/// <param name="DeathAlone">The share of fights not won against one of it, or null when the simulator has no numbers for it.</param>
/// <param name="DeathBar">The bar the run judged by.</param>
/// <param name="Spell">The bolt the simulator's fastest kill casts.</param>
public sealed record AutoKind(uint Wcid, double? DeathAlone, double DeathBar, string? Spell)
{
    /// <summary>Her mean seconds a kill with that bolt, resisted and fizzled casts counted, or null.</summary>
    public double? SecondsPerKill { get; init; }
}

/// <summary>One hop of a way in: the walk from where the last hop put her to a portal, and the portal.</summary>
/// <param name="From">The cell she starts the walk in.</param>
/// <param name="Portal">The portal she takes.</param>
/// <param name="WalkMetres">The straight line from her start to the portal, in metres: a hint, the walk itself is planned on the dats.</param>
public sealed record AutoHop(uint From, MapPortal Portal, double WalkMetres)
{
    /// <summary>The point she starts the walk at, in <see cref="From"/>'s landblock.</summary>
    public Vector3 FromPoint { get; init; }

    /// <summary>The guid of the portal that put her at <see cref="From"/>, or 0 for the start: with <see cref="Portal"/>'s guid it names the walk to the walk proof.</summary>
    public uint FromPortal { get; init; }

    /// <summary>True when the walk is inside a dungeon's landblock, not on the surface.</summary>
    public bool InDungeon { get; init; }

    /// <summary>The walk through another dungeon's rooms, with its judgement, or null: a surface walk, or one in a landblock the travel file has a place in (the town network, the hubs).</summary>
    public AutoCrossing? Crossing { get; init; }
}

/// <summary>A walk of a way in through another dungeon's rooms, and how it was judged (<see cref="AutoGround.WayIn"/>).</summary>
/// <param name="Landblock">The dungeon's landblock.</param>
/// <param name="Dungeon">The map the walk was judged on (its key), or null when no map holds both ends.</param>
/// <param name="Metres">The straight line, in metres: the search's cost.</param>
/// <param name="Judged">True when the map and her numbers judged the walk one she survives; false when nothing could judge it.</param>
/// <param name="Why">The judgement in a line: the map's walk and what it could not read, or why the walk is not judged.</param>
/// <param name="Refused">Why she is not judged to survive the walk, or null: a refused walk is no hop of a chain.</param>
public sealed record AutoCrossing(ushort Landblock, string? Dungeon, double Metres, bool Judged, string Why, string? Refused = null)
{
    /// <summary>True when the rooms are the dungeon's own (its arrival's landblock, or a part of its map) entered by another of its portals: judged as any crossing, and no other dungeon the ground is reached through.</summary>
    public bool Own { get; init; }
}

/// <summary>A walk of the chain taken that she is judged not to survive, and no chain goes round it: a figure to show with the route, never a reason to refuse it.</summary>
/// <param name="Kind">crossing (a walk through another dungeon, <c>SpotRanking.Crossing</c>) or creatures (a surface walk near a group she loses to, <see cref="WayInCreatures.JudgeWalk"/>).</param>
/// <param name="FromPortal">The portal that put her at the walk's start, or 0 for the start; with <paramref name="ToPortal"/> it names the walk.</param>
/// <param name="ToPortal">The portal the walk goes to.</param>
/// <param name="Text">The judge's own line: what she meets and her chance of dying.</param>
public sealed record AutoRisk(string Kind, uint FromPortal, uint ToPortal, string Text);

/// <summary>A way from a start to a dungeon's arrival: a chain of portals the search found, or the travel file's own routes to the entry portal, or the reason there is neither.</summary>
/// <param name="Hops">The searched chain's hops in order; empty when the search found none.</param>
/// <param name="Refusal">Why there is no way in, a named TODO, or null.</param>
/// <param name="Shut">The entry portals her level or quests do not pass, each with its gate.</param>
public sealed record AutoRoute(IReadOnlyList<AutoHop> Hops, string? Refusal, IReadOnlyList<string> Shut)
{
    /// <summary>The routes of one ground of the travel file, in the file's order, taken when the search found no chain: each runs to the entry portal, or has no leg and is the recall to a tie on it. Empty otherwise.</summary>
    public IReadOnlyList<TravelRoute> Taken { get; init; } = [];

    /// <summary>The key of the travel file's ground <see cref="Taken"/> came from, or null.</summary>
    public string? TakenFrom { get; init; }

    /// <summary>The entry portal the runs of <see cref="Taken"/> end at, or null.</summary>
    public MapPortal? TakenEntry { get; init; }

    /// <summary>True when the chain was found by the long search: no chain has every walk within <see cref="AutoGround.WayInWalkCapMetres"/>.</summary>
    public bool Long { get; init; }

    /// <summary>The entry portal the way in ends at, or null when there is no way in.</summary>
    public MapPortal? Entry => Hops.Count > 0 ? Hops[^1].Portal : TakenEntry;

    /// <summary>The chain's walks through other dungeons, in order (<see cref="AutoCrossing.Own"/> left out): a ground reached by any is for questing, not one to pick for levelling by default.</summary>
    public IReadOnlyList<AutoCrossing> Crossings => [.. Hops.Select(h => h.Crossing).OfType<AutoCrossing>().Where(c => !c.Own)];

    /// <summary>The walks of the chain that she is not judged to survive and no chain goes round, in the chain's order. Empty for a chain with none: the search prefers a chain with none, and takes the fewest when every chain has some.</summary>
    public IReadOnlyList<AutoRisk> Risks { get; init; } = [];

    /// <summary>The walks through other dungeons the search judged she does not survive and went round, each a line naming the walk and why.</summary>
    public IReadOnlyList<string> CrossingsRefused { get; init; } = [];

    /// <summary>The surface walks the land graph joins no way for, each a line naming the walk and why; the chain goes round them.</summary>
    public IReadOnlyList<string> LandRefused { get; init; } = [];

    /// <summary>The surface walks whose route enters the wake of a group she loses to (<see cref="WayInCreatures.JudgeWalk"/>), each a line naming the walk and the groups, that the search went round.</summary>
    public IReadOnlyList<string> CreaturesRefused { get; init; } = [];

    /// <summary>True when the search judged each surface walk by the creatures near its route (<see cref="AutoGround.WayIn"/>'s <c>creatures</c>).</summary>
    public bool CreaturesJudged { get; init; }
}

/// <summary>What a generated ground is built from.</summary>
/// <param name="Key">The profile's key.</param>
/// <param name="All">Every cell of the landblock.</param>
/// <param name="Cells">The draft's dats part, with the pits' jumps.</param>
/// <param name="World">The draft's SQL part, town half included when the home is known.</param>
public sealed record AutoGroundInputs(string Key, LandblockCellSet All, DraftCells Cells, DraftWorld World)
{
    /// <summary>Her settings file's taper figures the ground's taper line is made from (<see cref="Contracts.TaperFigures.Defaults"/> when the caller reads no file).</summary>
    public Contracts.TaperFigures Taper { get; init; } = Contracts.TaperFigures.Defaults;

    /// <summary>The dungeon's map, or null when none was built: the hazards and the hold spot's check read it.</summary>
    public DungeonMap? Map { get; init; }

    /// <summary>The cells of a landblock by a cell of it, for an entry portal that stands indoors (<see cref="AutoGround.StandingEntryFront"/>), or null: the draft's front is kept.</summary>
    public Func<uint, LandblockCellSet>? CellsOf { get; init; }

    /// <summary>The nav tile of a landblock by its id, for an entry portal that stands outdoors (<see cref="AutoGround.StandingOutdoorEntryFront"/>), or null: the draft's front is kept.</summary>
    public Func<uint, Lifestone.Client.Movement.Wayfinding.NavTile?>? TileOf { get; init; }

    /// <summary>The pits a running jump crosses (<c>PitFinder</c>, each with a flight it needs), empty for none.</summary>
    public IReadOnlyList<PitJump> Jumps { get; init; } = [];

    /// <summary>The cells only a crossing walked over a floorless cell reaches (the maps' need-0 ways), which a profile cannot name: they are left out of the storeys.</summary>
    public IReadOnlyList<uint> PastWalkedCrossings { get; init; } = [];

    /// <summary>The ranking's spots for the character, best first, or empty when no ranking was read: the hold spot is the first that is a walkable cell outside the no-go set.</summary>
    public IReadOnlyList<AutoSpot> Spots { get; init; } = [];

    /// <summary>The ranking's best spot, or null when no ranking was read.</summary>
    public AutoSpot? Spot => Spots.Count > 0 ? Spots[0] : null;

    /// <summary>Why the draft is of a part of the dungeon's map past its arrival's (<see cref="AutoGround.GroundPart"/>), or null for the arrival's part.</summary>
    public string? PartWhy { get; init; }

    /// <summary>The way in's walks through other dungeons (<see cref="AutoRoute.Crossings"/>): with any, the profile's <c>reached_through</c> names them.</summary>
    public IReadOnlyList<AutoCrossing> ReachedThrough { get; init; } = [];

    /// <summary>Her numbers by kind, or null when no kills file was read (the roles are then the draft's).</summary>
    public IReadOnlyDictionary<uint, AutoKind>? Kinds { get; init; }

    /// <summary>
    /// Her numbers as the ranking reads them, or null: with them and the map, a tour cell whose packs she is not judged to survive is cut. From the simulator they are the run's kills and packs files; with
    /// <see cref="Rated"/> they are the rating's (<c>RatedSpotHer.Of</c>), whose pack verdicts are <c>GroupRating</c>'s: a fight it calls lost counts as certain death.
    /// </summary>
    public SpotHer? Her { get; init; }

    /// <summary>
    /// True when <see cref="Her"/> is the rating's and no simulator file was read (<c>tools\auto-ground.ps1 -Rating</c>): the targets are then the kinds that do not lower her experience an hour
    /// (<see cref="Rating.RatedTargets"/>), and <see cref="Kinds"/> is not read for the roles.
    /// </summary>
    public bool Rated { get; init; }

    /// <summary>The character's kit sections, as a profile writes them, or null: without them the ground is refused by name.</summary>
    public JsonObject? Kit { get; init; }

    /// <summary>Where the kit came from, for the sources.</summary>
    public string? KitSource { get; init; }

    /// <summary>Her sheet and the spell table, or null: with them and her numbers by kind, the kit's element and its Prismatic Taper line are derived for the dungeon (<see cref="AutoKit"/>); without them the kit is copied whole.</summary>
    public AutoKitHer? KitHer { get; init; }

    /// <summary>
    /// The arrival cell when the portal's destination row names a stale one: the first cell of the landblock, in id order, that holds the destination point (<c>LandblockCellSet.Contains</c>), as ACE lands her
    /// (WorldObject.AdjustDungeonCells, WorldObjects/WorldObject.cs:745-763 @95ef426d). Null: the row's.
    /// </summary>
    public uint? ArrivalCell { get; init; }

    /// <summary>The walk between two rooms in metres over the room graph with its jumps (<c>GroundTour.RoomMetres</c>), or null: the tour then orders its cells by the straight line.</summary>
    public Func<uint, uint, double>? WalkMetres { get; init; }

    /// <summary>A placed object's footprint in metres from its Setup and scale (<c>DatSpotWorld.FootprintOf</c>), or null when the dats give none.</summary>
    public Func<uint, float, float?>? FootprintOf { get; init; }

    /// <summary>The objects the server places on the dungeon's landblock (<c>MapWorld.Placed</c>), or empty: a door it places locked shuts its doorway to her (<see cref="AutoGround.ShutDoors"/>).</summary>
    public IReadOnlyList<PlacedObject> Placed { get; init; } = [];

    /// <summary>A door Setup's extent in metres by its id (<see cref="DoorCrossings.SetupExtents"/>), or null: each door then takes <see cref="DoorCrossings.UnknownRadiusMetres"/>, named.</summary>
    public Func<uint, float?>? DoorExtentOf { get; init; }

    /// <summary>What a pressure plate's touch does (<c>MapWorld.PlateFacts</c>), or null: a plate in a walkable cell then refuses the ground by name.</summary>
    public Func<MapObject, MapPlateFacts>? PlateFactsOf { get; init; }

    /// <summary>True under <c>--exit-portal-cells=clearance</c> (<see cref="ExitPortalCells"/>): an exit portal's cell stays walkable and the walk keeps off the portal by its clearance.</summary>
    public bool ExitPortalCellsByClearance { get; init; }

    /// <summary>The buff bot's portal the profile names as its way in (<see cref="KojiWayIn"/>), or null: no <c>way_in</c> is written.</summary>
    public Lifestone.ServerTools.BuffBotPortalSide? KojiPortal { get; init; }
}

/// <summary>A door the server places locked, and the doorway it shuts to her: the two cells it joins.</summary>
/// <param name="Door">The door.</param>
/// <param name="A">The cell whose portal the door stands in.</param>
/// <param name="B">The cell beyond that portal.</param>
public sealed record ShutDoor(PlacedObject Door, uint A, uint B)
{
    /// <summary>The door in a line, for the sources and the notes.</summary>
    public string Label => $"the locked door 0x{Door.Guid:X8} '{Door.Name}' (wcid {Door.Wcid}) between 0x{A:X8} and 0x{B:X8}";
}

/// <summary>A generated ground.</summary>
/// <param name="Key">The profile's key.</param>
/// <param name="Json">The profile's text, in the hand profiles' shape.</param>
/// <param name="Refusals">The named TODOs that keep the ground from being used; empty when it loads.</param>
/// <param name="Notes">What was derived with a limit worth knowing, each a named TODO that does not stop the ground.</param>
public sealed record AutoGroundResult(string Key, string Json, IReadOnlyList<string> Refusals, IReadOnlyList<string> Notes)
{
    /// <summary>The tour cells the pack rule cut and the ranked hold spot it dropped, each with its reason: what the ground's picture draws as cut (docs/dungeon-maps.md, "The walk on the picture").</summary>
    public IReadOnlyList<MapWalkCut> Cuts { get; init; } = [];
}

/// <summary>
/// A hunting ground worked out from the dats, the world SQL, the dungeon map and the character's fight numbers, with no hand mapping (docs/session.md section 217). It fills the fields <see cref="GroundDraft"/> leaves
/// as <see cref="GroundDraft.HandSet"/>, and names every field it cannot derive as a TODO that refuses the ground.
/// </summary>
public static class AutoGround
{
    /// <summary>The runner's stop rules every dungeon profile but the den's two carries (stop within 1 m, dwell 0.25 s, a leg at most 90 s). They are the walk's settings, not game facts.</summary>
    public const double StopWithinMetres = 1.0, StopDwellSeconds = 0.25, LegSeconds = 90;

    /// <summary>Her body's radius in metres: the player Setup's sphere, as the profiles' avoid boxes take it (tusker-armory.json, sources.no_go).</summary>
    public const float BodyRadiusMetres = 0.48f;

    /// <summary>The room the walk leaves beside a hazard past her body, in metres: the Barracks' rule (tusker-armory.json, avoid_regions).</summary>
    public const float HazardSpareMetres = 0.4f;

    /// <summary>The avoid box's half height in metres: the Barracks' rule.</summary>
    public const float HazardHalfHeightMetres = 2f;

    /// <summary>The longest outdoor walk between two portals of the way-in search's short chain, in metres. A search setting: the Armory's approach is 345 m (tusker-armory.json, approach). <see cref="WayInRunCapMetres"/> is the long chain's.</summary>
    public const double WayInWalkCapMetres = 400;

    /// <summary>The kit sections a profile must carry, and the ones it may.</summary>
    public static readonly IReadOnlyList<string> KitRequired = ["home", "vendors", "spell_plan", "components", "supplies"], KitOptional = ["town_stock", "fight", "loot", "learn", "wants_known"];

    private static string Hex(uint v) => $"0x{v:X8}";

    private static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>Generates the ground.</summary>
    public static AutoGroundResult Generate(AutoGroundInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var (cells, world, map) = (inputs.Cells, inputs.World, inputs.Map);
        var refusals = new List<string>();
        var notes = new List<string>();
        var root = JsonNode.Parse(GroundDraft.Json(inputs.Key, inputs.All, cells, world))!.AsObject();
        var sources = root["sources"]!.AsObject();
        var walkable = cells.Walkable.ToHashSet();

        // The name: the entry portal's own, else the map's (its first entry portal's).
        var name = world.Town?.Entry.Name ?? map?.Header.Name;
        if (name is null)
        {
            refusals.Add("TODO(auto-ground-name): no entry portal and no map names the dungeon");
        }
        else
        {
            root["name"] = name;
        }

        if (inputs.ArrivalCell is { } stands && stands != cells.Arrival)
        {
            throw new ArgumentException($"the draft's cells start at {Hex(cells.Arrival)}, not at the arrival {Hex(stands)}", nameof(inputs));
        }

        if (world.Arrival is { } row && row.Cell != cells.Arrival)
        {
            sources["arrival"] = $"the pinned world SQL: weenie {row.Wcid}'s Destination (PositionType 2) names cell {Hex(row.Cell)}, a stale id: the first cell in id order that holds its point is {Hex(cells.Arrival)} (the dats, LandblockCellSet.Contains), where ACE lands her (WorldObject.AdjustDungeonCells, WorldObjects/WorldObject.cs:745-763 @95ef426d), so the arrival is {Hex(cells.Arrival)} at the row's point";
        }

        var walk = root["walk"]!.AsObject();
        walk["stop_within_m"] = StopWithinMetres;
        walk["stop_dwell_s"] = StopDwellSeconds;
        walk["leg_s"] = LegSeconds;
        sources["walk"] = $"the draft's doorway lean {N(cells.DoorwayLean)}; the leg's stop rules are the runner's own (AutoGround.StopWithinMetres, StopDwellSeconds, LegSeconds), the dungeons' common ones";

        if (inputs.PartWhy is { } part)
        {
            notes.Add(part);
        }

        if (inputs.PastWalkedCrossings.Count > 0)
        {
            notes.Add($"TODO(auto-ground-walked-crossings): {inputs.PastWalkedCrossings.Count} cell(s) are reached only by walking across a floorless cell whose floor another cell holds ({string.Join(", ", inputs.PastWalkedCrossings.Take(6).Select(Hex))}); a profile has no field for such a way, so they are on no storey");
        }

        // A creature standing in a cell that is on no storey stands on a walkway whose floor another cell holds: the profile's galleries section names those cells, and it is not derived.
        if (map?.Slots.Where(s => s.StandsIn is { } stood && stood >> 16 == cells.Landblock && !walkable.Contains(stood)).Select(s => s.StandsIn!.Value).Distinct().Order().ToArray() is { Length: > 0 } walkways)
        {
            refusals.Add($"TODO(auto-ground-galleries): {walkways.Length} cell(s) a creature stands in are on no storey ({string.Join(", ", walkways.Take(6).Select(Hex))}): floorless cells over a floor another cell holds; the profile's galleries section is not derived, so the walk has no way over them");
        }

        var (closed, behindDoor) = Hazards(inputs, root, sources, walkable, refusals, notes);
        Jumps(inputs, root);
        Targets(inputs, root, sources, notes);

        if (root["level_band"]!["min"]!.GetValueKind() == JsonValueKind.String)
        {
            refusals.Add("TODO(auto-ground-no-target): no creature of the dungeon is a target with a level, so there is no level band");
        }

        if (root["entry"]!.GetValueKind() == JsonValueKind.String)
        {
            refusals.Add("TODO(auto-ground-entry): the entry portal has no placed instance in the draft's town half (GroundDraft.World with the home landblock)");
        }
        else if (root["entry"] is JsonObject entrySection)
        {
            if (inputs.CellsOf is { } cellsOf)
            {
                StandingEntryFront(entrySection, cellsOf, notes);
            }

            if (inputs.TileOf is { } tileOf)
            {
                StandingOutdoorEntryFront(entrySection, tileOf, notes, refusals);
            }
        }

        if (root["portal"] is JsonValue portalMarker && portalMarker.GetValueKind() == JsonValueKind.String)
        {
            root["portal"] = null;
            sources["portal"] = "none: no entry portal instance was drafted (TODO(auto-ground-entry))";
        }
        else if (root["portal"] is JsonObject)
        {
            notes.Add("TODO(m6-ground-live-facts): the entry portal can be tied; the tie and the recall are not measured live");
        }

        Kit(inputs, root, sources, refusals, notes);
        var held = HoldSpot(inputs, root, sources, walkable, closed, notes);

        // The tour: the cells of the target slots that are walkable and not no-go, by the draft's rule; with a jump, ordered by the walk so a round crosses each pit once each way.
        var noGo = CellsOf(root["no_go"]).ToHashSet();
        var targetKinds = root["targets"]!.AsArray().Where(t => t!["role"]!.GetValue<string>() == "target").Select(t => t!["wcid"]!.GetValue<uint>()).ToHashSet();
        var cutByPack = PackCuts(inputs, world.Slots.Where(s => targetKinds.Contains(s.Wcid) && walkable.Contains(s.Cell) && !noGo.Contains(s.Cell)).Select(s => s.Cell).Distinct().Order(), targetKinds);
        var (hunted, keptCuts, tourRisks) = TourCells([.. world.Slots.Where(s => targetKinds.Contains(s.Wcid) && walkable.Contains(s.Cell) && !noGo.Contains(s.Cell)).Select(s => s.Cell)], cutByPack);
        cutByPack = keptCuts;
        notes.AddRange(tourRisks);
        var cuts = new List<MapWalkCut>();
        foreach (var (cell, why) in cutByPack)
        {
            notes.Add($"tour cut {Hex(cell)}: {why}");
            cuts.Add(new MapWalkCut(MapWalkKind.Tour, cell, null, why));
        }

        if (inputs.Her is null || map is null)
        {
            notes.Add("TODO(auto-ground-pack-cut): no map or no fight numbers were read, so no tour cell was judged by the packs she meets there");
        }
        else
        {
            notes.Add("TODO(auto-ground-leg-packs): the packs are judged where she stops, by the ranking's own rules; the packs a leg between two stops walks past are judged only on the ranking's walk in");
            if (held is { } spot && PackCuts(inputs, [spot.Cell], targetKinds).TryGetValue(spot.Cell, out var spotWhy))
            {
                root["hold_spots"] = new JsonArray();
                sources["hold_spots"] = $"none: the ranked spot {Hex(spot.Cell)} is cut: {spotWhy}";
                notes.Add($"hold spot cut {Hex(spot.Cell)}: {spotWhy}");
                cuts.Add(new MapWalkCut(MapWalkKind.Hold, spot.Cell, spot.Point, spotWhy));
            }
        }

        foreach (var behind in world.Slots.Where(s => targetKinds.Contains(s.Wcid) && behindDoor.ContainsKey(s.Cell)).Select(s => s.Cell).Distinct().Order().GroupBy(c => behindDoor[c]))
        {
            notes.Add($"tour stops left out behind {behind.Key}: {string.Join(", ", behind.Select(Hex))}");
        }

        var byWalk = inputs.Jumps.Count > 0 && inputs.WalkMetres is not null;
        var tour = GroundDraft.FirstTour(inputs.All, cells.Storeys, cells.Arrival, hunted, byWalk ? inputs.WalkMetres : null);
        root["tour"] = new JsonArray([.. tour.Select(c => (JsonNode)Hex(c))]);
        KitDerived(inputs, root, sources, notes, world.Slots.Where(s => targetKinds.Contains(s.Wcid) && walkable.Contains(s.Cell) && !noGo.Contains(s.Cell) && !cutByPack.ContainsKey(s.Cell)).GroupBy(s => s.Wcid).ToDictionary(g => g.Key, g => g.Count()));
        var standing = world.Slots.Count(s => targetKinds.Contains(s.Wcid)) - hunted.Length;
        sources["tour"] = $"the draft's first tour (GroundDraft.FirstTour): the {tour.Count} cells of the {hunted.Length} target slots in walkable cells outside the no-go set{(cutByPack.Count == 0 ? string.Empty : $" and outside the {cutByPack.Count} cell(s) cut for the packs she meets there (AutoGround.PackCuts, by the ranking's own rules: {string.Join(", ", cutByPack.Keys.Select(Hex))})")}, storey by storey from the highest z down, from the arrival, each next cell the nearest by {(byWalk ? "the walk over the room graph with its jumps (GroundTour.RoomMetres)" : "the straight line")}; {standing} target slot(s) stand where the walk does not go; no leg is walked by a body until the ground's own layout test runs (TODO(auto-ground-body-run))";
        if (tour.Count == 0)
        {
            refusals.Add("TODO(auto-ground-no-target): no target slot stands in a walkable cell outside the no-go set, so there is no tour");
        }

        notes.Add("TODO(auto-ground-body-run): the tour's legs are planned on the room graph but not yet run by a body on the dats");

        foreach (var g in root["respawn"]!["generators"]!.AsArray())
        {
            foreach (var field in new[] { "delay_s", "tick_s" })
            {
                if (g![field]!.GetValueKind() == JsonValueKind.String)
                {
                    refusals.Add($"TODO(ground-draft-tick): generator {g["guid"]} has no {field} in the world SQL");
                }
            }
        }

        // A marker left inside a source text is a limit the text already names, not a field to fill: only a field that is the marker itself refuses the load.
        foreach (var owner in new[] { sources, root["entry"] as JsonObject, root["exit"] as JsonObject })
        {
            foreach (var (field, value) in owner?.ToArray() ?? [])
            {
                if (value is JsonValue v && v.TryGetValue<string>(out var text) && text.Contains(GroundDraft.HandSet, StringComparison.Ordinal) && (owner == sources || field == "source"))
                {
                    owner![field] = text.Replace(GroundDraft.HandSet, "not derived", StringComparison.Ordinal);
                }
            }
        }

        if (inputs.ReachedThrough.Count > 0)
        {
            // A dungeon reached through others is generated for questing; a picker leaves it out of levelling by default (docs/session.md section 217.1).
            root["reached_through"] = new JsonObject
            {
                ["dungeons"] = new JsonArray([.. inputs.ReachedThrough.Select(c =>
                {
                    var dungeon = new JsonObject { ["landblock"] = $"0x{c.Landblock:X4}" };
                    if (c.Dungeon is { } mapKey)
                    {
                        dungeon["map"] = mapKey;
                    }

                    dungeon["metres"] = Math.Round(c.Metres, 1);
                    dungeon["judged"] = c.Judged;
                    return (JsonNode)dungeon;
                })]),
                ["source"] = "the way in's walks through other dungeons (AutoGround.WayIn, AutoRoute.Crossings): straight metres, and whether the map and her numbers judged each one she survives (SpotRanking.Crossing). For questing, not picked for levelling by default",
            };
        }

        KojiWayIn.Write(root, inputs.KojiPortal);
        var json = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";
        return new AutoGroundResult(inputs.Key, json, refusals, notes) { Cuts = cuts };
    }

    /// <summary>
    /// The profile's <c>plates</c> section from the pressure plates standing in walkable cells: the walks keep off each plate's wall and jump where one blocks the way, as on a hand profile (<c>GroundRooms.GraphOf</c>,
    /// <see cref="PlateKeepOff"/>, <see cref="PlateJumps"/>), and the spells are what the run's witness listens for after a jump (<c>PlateSpellWitness</c>). What a plate's touch casts is read from the world SQL as ACE runs
    /// it (<c>MapWorld.PlateFacts</c>). Null, with a named refusal, when no plate facts were read, or the section cannot hold the plates: more than one weenie (it holds one name, one Setup and one list of spells), no Setup,
    /// or a scale other than 1 (the walls read the Setup's shape unscaled, <see cref="HuntingGround.KeptPlatesOf"/>).
    /// </summary>
    private static JsonObject? Plates(AutoGroundInputs inputs, MapObject[] plates, List<string> refusals, List<string> notes)
    {
        var cells = string.Join(", ", plates.Select(p => Hex(p.Cell)).Distinct().Take(6));
        if (inputs.PlateFactsOf is not { } factsOf)
        {
            refusals.Add($"TODO(auto-ground-plates): {plates.Length} pressure plate(s) stand in walkable cells ({cells}); no plate facts were read (the host gives no MapWorld.PlateFacts), so the profile's plates section is not derived");
            return null;
        }

        var kinds = plates.GroupBy(p => p.Wcid).ToArray();
        if (kinds.Length > 1)
        {
            refusals.Add($"TODO(auto-ground-plates-kinds): {plates.Length} pressure plate(s) of {kinds.Length} weenies stand in walkable cells ({string.Join("; ", kinds.Select(k => $"wcid {k.Key} '{k.First().Name}' Setup 0x{k.First().Setup:X8} in {string.Join(", ", k.Select(p => Hex(p.Cell)).Distinct().Take(4))}"))}); the profile's plates section holds one weenie, one Setup and one list of spells");
            return null;
        }

        var first = plates[0];
        if (first.Setup == 0 || first.Setup >> 24 != 0x02)
        {
            refusals.Add($"TODO(auto-ground-plates): the pressure plates of wcid {first.Wcid} '{first.Name}' in {cells} have no Setup (weenie_properties_d_i_d type 1), so their walls have no shape");
            return null;
        }

        if (MathF.Abs(first.Scale - 1f) > 1e-4f)
        {
            refusals.Add($"TODO(auto-ground-plates-scale): the pressure plates of wcid {first.Wcid} '{first.Name}' in {cells} have DefaultScale {N(first.Scale)}; the profile's plates section takes the Setup's shape unscaled (HuntingGround.KeptPlatesOf)");
            return null;
        }

        var facts = plates.Select(p => (Plate: p, Facts: factsOf(p))).ToArray();
        var casts = facts.SelectMany(f => f.Facts.Casts).ToArray();
        var other = facts.SelectMany(f => f.Facts.Activates).Distinct().ToArray();
        var reset = facts.Select(f => f.Facts.ResetSeconds).FirstOrDefault(r => r is not null);
        var spells = new JsonArray([.. casts.DistinctBy(c => c.Spell).Select(c => (JsonNode)Spell(c))]);
        var points = new JsonArray([.. plates.OrderBy(p => p.Guid).Select(p => (JsonNode)new JsonObject { ["guid"] = Hex(p.Guid), ["cell"] = Hex(p.Cell), ["point"] = Point(p.Point) })]);
        var does = PlateHarm(casts);
        var source = $"the pinned world SQL: the landblock_instance rows of weenie {first.Wcid} '{first.Name}' (WeenieType 24 PressurePlate) in walkable cells, {plates.Length} of them ({string.Join(", ", plates.Select(p => Hex(p.Guid)))}); " +
            $"setup: its Setup (weenie_properties_d_i_d type 1), whose shape the walls read from the dats (PlateKeepOff.ShapeOf). What a touch does, as ACE runs it (MapWorld.PlateFacts; PressurePlate.OnActivate, PressurePlate.cs:58-94: a player only, at most once in 2 s{(reset is { } pr ? $", not within its ResetInterval {N(pr)} s" : string.Empty)}; " +
            $"WorldObject.OnActivate, WorldObject_Use.cs:71-140, then its link parent): {does}{(other.Length == 0 ? string.Empty : "; it also works " + string.Join("; ", other))}. The walks keep off each plate's wall (its shape, her body and her stop) and jump where one blocks the way (GroundRooms.GraphOf, PlateKeepOff, PlateJumps)";
        notes.Add($"plates: {plates.Length} pressure plate(s) of wcid {first.Wcid} '{first.Name}' in walkable cells ({cells}) are the profile's plates section: the walks keep off them. A touch {does}");
        return new JsonObject
        {
            ["wcid"] = first.Wcid,
            ["name"] = first.Name,
            ["setup"] = $"0x{first.Setup:X8}",
            ["spells"] = spells,
            ["points"] = points,
            ["source"] = source,
        };
    }

    /// <summary>A spell of the plates section: its id and name, and its caster's ItemSpellcraft and ResetInterval when the world SQL holds them (<see cref="GroundPlateSpell"/>).</summary>
    private static JsonObject Spell(MapPlateCast c)
    {
        var spell = new JsonObject { ["id"] = c.Spell, ["name"] = c.Name };
        if (c.Spellcraft is { } sc)
        {
            spell["spellcraft"] = sc;
        }

        if (c.ResetSeconds is { } r)
        {
            spell["reset_s"] = r;
        }

        return spell;
    }

    /// <summary>What the casts of a plate's touch do to her, in a line: each caster and spell with its damage, the skill she resists it against and its reset; "casts no spell on her" for none.</summary>
    /// <param name="casts">The casts (<c>MapWorld.PlateFacts</c>).</param>
    public static string PlateHarm(IEnumerable<MapPlateCast> casts)
    {
        ArgumentNullException.ThrowIfNull(casts);
        static string Damage(MapPlateCast c) => c.BaseIntensity is { } least && c.Variance is { } over && least > 0 ? $", {least} to {least + over} damage before her resistances (SpellProperties.MinDamage, MaxDamage)" : string.Empty;
        var harm = casts.GroupBy(c => (c.ByWcid, c.Spell)).Select(g =>
        {
            var c = g.First();
            var by = string.Join(", ", g.Select(x => Hex(x.By)).Distinct());
            return $"'{c.ByName}' (wcid {c.ByWcid}; {by}) casts {c.Name} {c.Spell} by {c.How}{Damage(c)}, resisted against its ItemSpellcraft {(c.Spellcraft is { } sc ? sc.ToString(CultureInfo.InvariantCulture) : "none")}, {(c.ResetSeconds is { } r ? $"again no sooner than {N(r)} s (its ResetInterval)" : "with no ResetInterval")}";
        }).ToArray();
        return harm.Length == 0 ? "casts no spell on her" : string.Join("; ", harm);
    }

    /// <summary>
    /// The no-go cells and the hazards. No-go: the exits' cells (the draft's) and the walkable cells the arrival reaches only through them or through a doorway a locked door shuts (<see cref="ShutDoors"/>). A lever
    /// nothing links to (a trap's switch) or a hot spot standing in a walkable cell becomes an avoid box, its half width the object's footprint, her body and the spare. The pressure plates in walkable cells are the
    /// profile's <c>plates</c> section (<see cref="Plates"/>). Returns why each no-go cell is closed, and the locked door each cell behind one is behind.
    /// </summary>
    private static (Dictionary<uint, string> Closed, Dictionary<uint, string> BehindDoor) Hazards(AutoGroundInputs inputs, JsonObject root, JsonObject sources, HashSet<uint> walkable, List<string> refusals, List<string> notes)
    {
        var exits = ExitPortalCells.Closed(inputs.World, inputs.ExitPortalCellsByClearance);
        var hazardText = "no map was read, so no trap, plate or hot spot was looked for (TODO(auto-ground-hazards))";
        if (inputs.Map is { } map)
        {
            var objects = (map.Objects ?? []).Where(o => walkable.Contains(o.Cell)).ToArray();
            // One box an object; boxes of one landblock too close for her body to pass between (her width and the spare) are one wall.
            var made = new List<(Vector3 Min, Vector3 Max, List<MapObject> Of, List<string> Why)>();
            foreach (var o in objects.Where(o => o.Kind == "hotspot" || (o.Kind == "lever" && o.Links.Count == 0)))
            {
                var footprint = o.Setup != 0 ? inputs.FootprintOf?.Invoke(o.Setup, o.Scale) : null;
                if (footprint is null)
                {
                    notes.Add($"TODO(auto-ground-hazard-shape): {o.Kind} {Hex(o.Guid)} '{o.Name}' has no footprint from its Setup 0x{o.Setup:X8}; its box takes her body and the spare alone");
                }

                var half = MathF.Ceiling(((footprint ?? 0f) + BodyRadiusMetres + HazardSpareMetres) * 10f) / 10f;
                var why = $"landblock_instance guid {Hex(o.Guid)}, weenie {o.Wcid} '{o.Name}' ({(o.Kind == "hotspot" ? "WeenieType 13 HotSpot" : "WeenieType 26 Switch with no landblock_instance_link row")}), at ({N(o.Point.X)}, {N(o.Point.Y)}, {N(o.Point.Z)}), footprint {(footprint is { } f ? N(f) + " m (its Setup's shape, DatSpotWorld.FootprintOf)" : "not read")}";
                made.Add((new Vector3(o.Point.X - half, o.Point.Y - half, o.Point.Z - HazardHalfHeightMetres), new Vector3(o.Point.X + half, o.Point.Y + half, o.Point.Z + HazardHalfHeightMetres), [o], [why]));
            }

            var pass = (2 * BodyRadiusMetres) + HazardSpareMetres;
            for (var merged = true; merged;)
            {
                merged = false;
                for (var i = 0; i < made.Count && !merged; i++)
                {
                    for (var j = i + 1; j < made.Count && !merged; j++)
                    {
                        var (a, b) = (made[i], made[j]);
                        static float Gap(float aMin, float aMax, float bMin, float bMax) => MathF.Max(0, MathF.Max(aMin - bMax, bMin - aMax));
                        if (a.Of[0].Cell >> 16 == b.Of[0].Cell >> 16 && Gap(a.Min.X, a.Max.X, b.Min.X, b.Max.X) < pass && Gap(a.Min.Y, a.Max.Y, b.Min.Y, b.Max.Y) < pass && Gap(a.Min.Z, a.Max.Z, b.Min.Z, b.Max.Z) <= 0)
                        {
                            made[i] = (Vector3.Min(a.Min, b.Min), Vector3.Max(a.Max, b.Max), [.. a.Of, .. b.Of], [.. a.Why, .. b.Why]);
                            made.RemoveAt(j);
                            merged = true;
                        }
                    }
                }
            }

            var boxes = new JsonArray();
            foreach (var (min, max, of, why) in made)
            {
                var kind = of.All(o => o.Kind == "hotspot") ? "hot spot" : "trap";
                var where = string.Join(" and ", of.Select(o => Hex(o.Cell)).Distinct());
                boxes.Add(new JsonObject
                {
                    ["name"] = of.Count == 1 ? $"the {kind} in {where}" : $"the {of.Count} {kind}s in {where}",
                    ["landblock"] = $"0x{of[0].Cell >> 16:X4}",
                    ["min"] = Point(min),
                    ["max"] = Point(max),
                    ["source"] = $"the pinned world SQL: {string.Join("; ", why)}; each box is the footprint plus her body {N(BodyRadiusMetres)} m and {N(HazardSpareMetres)} m to spare, rounded up to 0.1 m, and {N(HazardHalfHeightMetres)} m in z{(of.Count == 1 ? string.Empty : $"; boxes nearer than her width and the spare ({N(pass)} m) are one wall")}",
                });
            }

            if (boxes.Count > 0)
            {
                root["avoid_regions"] = boxes;
            }

            var plates = objects.Where(o => o.Kind == "plate").ToArray();
            if (plates.Length > 0 && Plates(inputs, plates, refusals, notes) is { } section)
            {
                root["plates"] = section;
            }

            var levers = objects.Count(o => o.Kind == "lever" && o.Links.Count > 0);
            var doors = objects.Count(o => o.Kind == "door");
            if (levers > 0)
            {
                notes.Add($"TODO(auto-ground-levers): {levers} linked lever(s) and {doors} door(s) stand in walkable cells; what a lever opens is not modelled, so a room behind a door only a lever opens may be counted as reached");
            }

            hazardText = $"the map's objects in walkable cells: {boxes.Count} avoid box(es) (an unlinked lever is a trap's switch, a hot spot hurts while she stands in it), {plates.Length} pressure plate(s), {levers} linked lever(s), {doors} door(s)";
        }
        else
        {
            notes.Add("TODO(auto-ground-hazards): no map was read, so the hazards were not looked for");
        }

        // A walkable cell the no-go cells cut off from the arrival is no-go too: the walk cannot reach it without crossing one. So is one it reaches only through a doorway a locked door shuts.
        var (arrival, lean) = (inputs.Cells.Arrival, inputs.Cells.DoorwayLean);
        var shut = ShutDoors(inputs.All, lean, inputs.Placed, inputs.DoorExtentOf, notes);
        var cut = exits.Count == 0 ? [] : GroundDraft.CutOff(inputs.All, arrival, lean, walkable, exits.Contains, inputs.Jumps);
        var behindDoor = new Dictionary<uint, string>();
        if (shut.Count > 0)
        {
            var byExits = cut.ToHashSet();
            foreach (var door in shut)
            {
                var behind = GroundDraft.CutOff(inputs.All, arrival, lean, walkable, exits.Contains, inputs.Jumps, shut: [(door.A, door.B)]).Where(c => !byExits.Contains(c)).ToArray();
                foreach (var c in behind)
                {
                    behindDoor.TryAdd(c, door.Label);
                }

                notes.Add($"{door.Label} in 0x{door.Door.At.CellId:X8}: ACE places it locked (PropertyBool Locked 3 or DefaultLocked 35, PlacedObjects.DoorOf; Door.SetEphemeralValues) and the ground's walk opens no lock and carries no key (NavRunner ends at it, door-locked); ACE opens it to a player behind it (Door.ActOnUse), but the tour walks each doorway both ways, so it is shut. {(behind.Length == 0 ? "No walkable cell is behind it alone" : $"{behind.Length} walkable cell(s) behind it are no-go: {string.Join(", ", behind.Select(Hex))}")}");
            }

            var withDoors = GroundDraft.CutOff(inputs.All, arrival, lean, walkable, exits.Contains, inputs.Jumps, shut: [.. shut.Select(d => (d.A, d.B))]);
            foreach (var c in withDoors.Where(c => !byExits.Contains(c) && !behindDoor.ContainsKey(c)))
            {
                behindDoor[c] = $"the locked doors {string.Join(", ", shut.Select(d => $"0x{d.Door.Guid:X8}"))} together";
            }

            cut = withDoors;
        }

        if (cut.Count > 0 || inputs.ExitPortalCellsByClearance)
        {
            root["no_go"] = new JsonArray([.. exits.Concat(cut).Distinct().Order().Select(c => (JsonNode)Hex(c))]);
        }

        var exitText = (exits.Count == 0 ? "none" : string.Join(", ", exits.Select(Hex)))
            + (inputs.ExitPortalCellsByClearance ? $"; under {ExitPortalCells.Option}={ExitPortalCells.ClearanceValue} the exit portals' own cells ({string.Join(", ", inputs.World.Exits.Select(e => Hex(e.Cell)).Distinct().Order())}) stay walkable, and the walk keeps off each portal by the pilot's portal clearance (PortalKeepOff.ClearanceMetres)" : string.Empty);
        var byDoors = cut.Where(behindDoor.ContainsKey).ToArray();
        var byExitCells = cut.Where(c => !behindDoor.ContainsKey(c)).ToArray();
        sources["no_go"] = $"the pinned world SQL: the exit portals' cells and the cells of creatures whose emote is an exit ({exitText})"
            + (byExitCells.Length == 0 ? string.Empty : $", and the {byExitCells.Length} walkable cell(s) they cut off from the arrival (GroundDraft.CutOff: {string.Join(", ", byExitCells.Select(Hex))})")
            + (byDoors.Length == 0 ? string.Empty : $", and the {byDoors.Length} walkable cell(s) the arrival reaches only through a doorway a door the server places locked shuts (AutoGround.ShutDoors, the landblock_instance rows' weenies: {string.Join("; ", shut.Select(d => d.Label))}): {string.Join(", ", byDoors.Select(Hex))}")
            + $"; {hazardText}";
        var closed = new Dictionary<uint, string>();
        foreach (var c in exits)
        {
            closed[c] = "an exit's cell";
        }

        foreach (var c in cut)
        {
            closed.TryAdd(c, behindDoor.TryGetValue(c, out var door) ? $"behind {door}" : "cut off from the arrival by the exits' cells");
        }

        return (closed, behindDoor);
    }

    /// <summary>
    /// The doorways shut to her: each door of <paramref name="placed"/> the server places locked (PropertyBool Locked 3 or DefaultLocked 35, <see cref="PlacedObjects.DoorOf"/>) and not standing open (DefaultOpen 34), matched
    /// to the room portal it stands in by the live walk's own rule (<see cref="DoorCrossings.Map(IReadOnlyList{NavDoor}, RoomGraph?, NavMap?, bool)"/>: the nearest doorway sill within the door's extent). The ground's walk
    /// opens no lock and carries no key (<c>NavRunner</c> ends at a locked door it meets from the front, <c>door-locked</c>). A locked door in no doorway is named and shuts nothing.
    /// </summary>
    /// <param name="all">Every cell of the landblock.</param>
    /// <param name="doorwayLean">The ground's doorway lean.</param>
    /// <param name="placed">The server's placed objects of the landblock.</param>
    /// <param name="extentOf">A door Setup's extent by its id, or null.</param>
    /// <param name="notes">Where a door that shuts nothing, and a missing extent, are named.</param>
    internal static IReadOnlyList<ShutDoor> ShutDoors(LandblockCellSet all, float doorwayLean, IEnumerable<PlacedObject> placed, Func<uint, float?>? extentOf, List<string> notes)
    {
        ArgumentNullException.ThrowIfNull(all);
        ArgumentNullException.ThrowIfNull(placed);
        ArgumentNullException.ThrowIfNull(notes);
        var locked = placed.Where(o => o.Door is { Locked: true, DefaultOpen: false } && all.GetCell(o.At.CellId) is not null).ToArray();
        if (locked.Length == 0)
        {
            return [];
        }

        if (extentOf is null)
        {
            notes.Add($"TODO(auto-ground-door-extent): no door extent was read from the dats, so each locked door's extent is {N(DoorCrossings.UnknownRadiusMetres)} m (DoorCrossings.UnknownRadiusMetres)");
        }

        var graph = new RoomGraph(all, doorwayLean);
        var doors = locked.Select(o => new NavDoor(o.Guid, o.At, extentOf?.Invoke(o.SetupId) is { } r and > 0f ? r * o.Scale : DoorCrossings.UnknownRadiusMetres, Open: false, Locked: true, Unusable: !o.Door!.Usable, Name: o.Name, UseRadius: o.Door.UseRadius)).ToArray();
        var crossings = DoorCrossings.Map(doors, graph, null);
        var shut = new List<ShutDoor>();
        foreach (var o in locked)
        {
            var crossing = crossings.FirstOrDefault(c => c.Door.Guid == o.Guid);
            var cell = crossing is null ? null : all.GetCell(crossing.CellId);
            uint? beyond = null;
            foreach (var p in cell?.Portals ?? [])
            {
                if (!p.LeadsOutside && all.GetCell(p.OtherCellId) is not null && graph.Planner.DoorwayOf(cell!, p) is { } d && Vector3.Distance(new Vector3(d.Centre.X, d.Centre.Y, d.Sill), crossing!.Sill) < 0.01f)
                {
                    beyond = p.OtherCellId; // the sill DoorCrossings.Map matched: the same doorway it reads
                    break;
                }
            }

            if (cell is null || beyond is not { } other)
            {
                notes.Add($"TODO(auto-ground-locked-door-way): the locked door 0x{o.Guid:X8} '{o.Name}' (wcid {o.Wcid}) in 0x{o.At.CellId:X8} stands in no room doorway within its extent (DoorCrossings.Map), so it shuts no way of the ground");
                continue;
            }

            shut.Add(new ShutDoor(o, cell.Id, other));
        }

        return shut;
    }

    private static void Jumps(AutoGroundInputs inputs, JsonObject root)
    {
        if (inputs.Jumps.Count == 0)
        {
            return;
        }

        var jumps = new JsonArray();
        foreach (var j in inputs.Jumps)
        {
            JsonObject Side(PitJumpSide s) => new() { ["cell"] = Hex(s.Cell), ["brink"] = Point(s.Brink), ["run_up"] = Point(s.RunUp), ["landing"] = Point(s.Landing) };
            jumps.Add(new JsonObject
            {
                ["name"] = j.Name,
                ["pit_cell"] = Hex(j.PitCell),
                ["gap_m"] = Math.Round(j.GapMetres, 2),
                ["need_m"] = Math.Round(j.NeedMetres, 2),
                ["sides"] = new JsonArray(Side(j.A), Side(j.B)),
                ["source"] = $"the dats (PitFinder.Find): the floorless cell {Hex(j.PitCell)} between two doorways at one height, {N(j.GapMetres)} m brink to brink; the flight it needs, {N(j.NeedMetres)} m, is the room graph's own (measured by the runner's jump where the graph is the maps': docs/dungeon-maps.md, Pits); kept because the walk reaches cells by it that it reaches no other way",
            });
        }

        root["jumps"] = jumps;
    }

    /// <summary>
    /// The targets: each creature the slots hold, its numbers by reference to the bestiary. With her numbers, a kind is a target when the simulator has numbers for it and she survives one alone at the run's bar, else
    /// avoided; without them the roles are the draft's.
    /// </summary>
    private static void Targets(AutoGroundInputs inputs, JsonObject root, JsonObject sources, List<string> notes)
    {
        var world = inputs.World;
        var roles = new List<string>();
        var levels = new List<int>();
        var rated = RatedRoles(inputs);
        foreach (var t in root["targets"]!.AsArray().Select(t => t!.AsObject()))
        {
            var wcid = t["wcid"]!.GetValue<uint>();
            var role = GroundDraft.ProposedRole(world, wcid) == GroundRole.Target ? "target" : "avoid";
            var why = role == "avoid" ? "an exit by emote" : "the draft's";
            if (role == "target" && rated is not null)
            {
                (role, why) = rated.TryGetValue(wcid, out var r) ? (r.Target ? "target" : "avoid", r.Why) : ("avoid", "the rating has no numbers for it");
            }
            else if (role == "target" && inputs.Kinds is { } kinds)
            {
                if (!kinds.TryGetValue(wcid, out var k) || k.DeathAlone is null)
                {
                    (role, why) = ("avoid", "the simulator has no numbers for it");
                }
                else if (k.DeathAlone > k.DeathBar)
                {
                    (role, why) = ("avoid", $"one alone is not won in {N(k.DeathAlone.Value * 100)}% of fights, over the bar {N(k.DeathBar * 100)}%");
                }
                else
                {
                    why = $"one alone is not won in {N(k.DeathAlone.Value * 100)}% of fights, within the bar {N(k.DeathBar * 100)}%";
                }
            }

            t["role"] = role;
            roles.Add($"{wcid} {t["name"]} {role} ({why})");
            if (role == "target" && t["level"] is JsonValue lv && lv.GetValueKind() == JsonValueKind.Number)
            {
                levels.Add(lv.GetValue<int>());
            }

            if (Creatures.Bestiary.TableFactsOf(wcid) is { } facts)
            {
                var moved = new JsonArray();
                if (facts.MaxHealth >= 1)
                {
                    moved.Add("max_health");
                    t.Remove("max_health");
                }

                if (facts.MagicDefence >= 1)
                {
                    moved.Add("magic_defence");
                    t.Remove("magic_defence");
                }

                if (facts.Xp >= 1)
                {
                    moved.Add("xp");
                }

                if (facts.ResistHealthDrain is >= 0 and <= 10)
                {
                    moved.Add("resist_health_drain");
                }

                if (moved.Count > 0)
                {
                    t["from_bestiary"] = moved;
                }
            }
        }

        if (levels.Count > 0)
        {
            root["level_band"] = new JsonObject { ["min"] = levels.Min(), ["max"] = levels.Max() };
            sources["level_band"] = $"the targets' levels only (GroundDraft.LevelBandOf over the roles below): {levels.Min()} to {levels.Max()}";
        }

        sources["targets"] = $"the pinned world SQL: every slot's weenie with its Name and Level; max_health, magic_defence, xp and resist_health_drain by reference to the bestiary's tables; the roles{(rated is not null ? " are the rating's (RatedTargets over RatedSpotHer: no simulator file)" : inputs.Kinds is null ? " are the draft's (no kills file was read)" : " are her numbers' (fight-sim kills)")}: {string.Join("; ", roles)}. Not derived: an opener, a kill-first role, d_val, d_var and swing_s (TODO(auto-ground-attack-facts))";
        notes.Add("TODO(auto-ground-attack-facts): no target carries d_val, d_var, an opener or a kill-first role; the fight line reads the bestiary's numbers alone");
    }

    /// <summary>The roles by the rating, or null without it: each kind's slots, her rated kill of it, and the slots' mean delay as the respawn cycle.</summary>
    private static IReadOnlyDictionary<uint, (bool Target, string Why)>? RatedRoles(AutoGroundInputs inputs)
    {
        if (!inputs.Rated || inputs.Her is not { } her)
        {
            return null;
        }

        var world = inputs.World;
        var delays = world.Slots.Select(s => world.Generators.FirstOrDefault(g => g.Guid == s.Generator)?.DelaySeconds).OfType<double>().ToArray();
        var kinds = Rating.RatedTargets.KindsOf(world.Slots.Select(s => s.Wcid), her);
        return Rating.RatedTargets.Choose(kinds, delays.Length > 0 ? delays.Average() : 0, SpotPace.MeasuredLive.StandSecondsPerKill, her.DeathBar);
    }

    private static void Kit(AutoGroundInputs inputs, JsonObject root, JsonObject sources, List<string> refusals, List<string> notes)
    {
        if (inputs.Kit is not { } kit)
        {
            refusals.Add("TODO(auto-ground-kit): the home, the vendors, the spell plan, the components and the supplies are the character's, and no kit was given; each is still the draft's marker");
            return;
        }

        foreach (var section in KitRequired.Concat(KitOptional))
        {
            if (kit[section] is { } value)
            {
                root[section] = value.DeepClone();
                if (sources.ContainsKey(section))
                {
                    sources[section] = $"the character's kit, not this dungeon's facts: {inputs.KitSource}";
                }
            }
            else if (KitRequired.Contains(section))
            {
                refusals.Add($"TODO(auto-ground-kit): the kit has no {section}");
            }
        }

        var dropped = DropAccountOnly(root["supplies"]?["stock"] as JsonArray) + DropAccountOnly(root["components"] as JsonArray);
        if (dropped > 0)
        {
            notes.Add($"kit: {dropped} account formula line(s) and row(s) of the kit are not copied: with a school's focus ACE casts the foci formula (SpellFormula.cs:385, GetCurrentFormula), and she buys only Prismatic Tapers and scarabs (the owner, 2026-12-01, M6 D148)");
        }
    }

    /// <summary>Removes every line of <paramref name="lines"/> whose weenie is the account formula's alone (<see cref="Mage.FociComponents.IsAccountOnly"/>), and returns how many went.</summary>
    private static int DropAccountOnly(JsonArray? lines)
    {
        if (lines is null)
        {
            return 0;
        }

        var gone = lines.Where(l => Mage.FociComponents.IsAccountOnly(l!["wcid"]!.GetValue<uint>())).ToArray();
        foreach (var line in gone)
        {
            lines.Remove(line);
        }

        return gone.Length;
    }

    /// <summary>
    /// The kit's facts of the dungeon (docs/session.md section 217.1, "The kit"): the plan's family, its uncapped level and its foci formula's component rows from her fastest kills and her book, and the Prismatic
    /// Taper's line, with the burn of hunting it. The purse's coin is written as 0. Everything else of the kit stays as copied, and the note names it.
    /// </summary>
    /// <param name="inputs">The generator's inputs.</param>
    /// <param name="root">The profile being written.</param>
    /// <param name="sources">Its sources.</param>
    /// <param name="notes">Receives each derived figure and what is still copied.</param>
    /// <param name="hunted">The target slots the tour reaches, by kind.</param>
    private static void KitDerived(AutoGroundInputs inputs, JsonObject root, JsonObject sources, List<string> notes, IReadOnlyDictionary<uint, int> hunted)
    {
        if (inputs.Kit is null)
        {
            return;
        }

        var copied = new List<string>
        {
            "home", "vendors", "the plan's level bands", "every stock line but the Prismatic Taper's (the scarabs and the drinks)",
            "burden_trip_percent", "the purse's notes", "town_stock", "fight (its pull_aggro_metres is a fact of the kit ground's creatures)", "loot", "learn", "wants_known",
        };
        // The profile's coin is only what a build grants (GearKit.KitPlan.For), and a climber is never granted anything; at run time her purse is her coin and the face of her trade notes (LogisticsCounters).
        if (root["supplies"]?["purse"] is JsonObject purse)
        {
            notes.Add($"kit purse: coin 0 (copied: {purse["coin"]}): the profile's coin is only a build's grant (GearKit.KitPlan.For) and a climber is granted nothing; at run time her purse is the coin she holds and the face of her trade notes (LogisticsCounters), so no figure is sized here");
            purse["coin"] = 0;
        }

        if (inputs.KitHer is not { } her || inputs.Kinds is not { } kinds || root["spell_plan"] is not JsonArray { Count: > 0 } plan)
        {
            notes.Add($"TODO(auto-ground-kit): the kit is copied whole ({inputs.KitSource}): no sheet of hers, no kills file or no plan row was read, so neither its element nor its counts are this dungeon's");
            return;
        }

        var names = root["targets"]!.AsArray().ToDictionary(t => t!["wcid"]!.GetValue<uint>(), t => t!["name"]!.GetValue<string>());
        AutoKitKind KindOf(uint wcid, int slots) =>
            new(wcid, names.GetValueOrDefault(wcid) ?? inputs.Map?.Slots.FirstOrDefault(s => s.Wcid == wcid)?.Name ?? wcid.ToString(CultureInfo.InvariantCulture), slots, kinds.GetValueOrDefault(wcid)?.Spell, kinds.GetValueOrDefault(wcid)?.SecondsPerKill);

        // The element: the plan's family, and the foci formula's rows of its bolt at each level the plan names.
        var levels = plan.Select(r => r!["spell_level"]!.GetValue<int>()).Distinct().Order().ToArray();
        var copiedFamily = plan[0]!["family"]!.GetValue<string>();
        var hunts = hunted.OrderBy(h => h.Key).Select(h => KindOf(h.Key, h.Value)).ToArray();
        var element = AutoKit.Element(hunts, her, copiedFamily, levels[^1]);
        if (element.Element is { } chosen)
        {
            var family = Mage.SpellPlan.BoltLineNames[chosen];
            foreach (var row in plan)
            {
                row!["family"] = family;
            }

            // No bolt cap: where no live cap governs, the row's level caps the fight (FightScenario.PlanCap), so every row names at least the highest level of the line her book casts at her plan chance.
            var ids = Mage.WarSpellData.BoltLineIds[chosen];
            var top = Scenarios.Journey.WarBoltPick.TopLevel(ids, Scenarios.FightScenario.Levels, id => her.Book.Contains(id) ? her.Spells.GetValueOrDefault(id) : null, her.WarMagic, her.CastChance) + 1;

            var raisedRows = plan.Where(r => r!["spell_level"]!.GetValue<int>() < top).ToArray();
            foreach (var row in raisedRows)
            {
                row!["spell_level"] = top;
            }

            levels = [.. plan.Select(r => r!["spell_level"]!.GetValue<int>()).Distinct().Order()];
            var capped = $"; no bolt cap: the highest level of {family} her book casts at her plan chance {N(her.CastChance)} on War Magic {her.WarMagic} is {top}{(raisedRows.Length == 0 ? ", and no copied row names less" : $", so {raisedRows.Length} copied row(s) that named less name it (FightScenario.PlanCap caps a fight with no live cap at the row's level)")}";
            notes.Add($"kit element: {element.Text}{capped}");
            sources["spell_plan"] = $"the family is derived for this dungeon (AutoKit.Element): {element.Text}{capped}. The level bands are copied: {inputs.KitSource}";

            var rows = new JsonArray();
            levels = [.. levels.Union((root["components"] as JsonArray ?? []).Select(c => c!["spell_level"]!.GetValue<int>())).Order()];
            var lines = (root["supplies"]?["stock"] as JsonArray ?? []).Concat(root["town_stock"] as JsonArray ?? []).Select(l => l!["wcid"]!.GetValue<uint>()).ToHashSet();
            string? gap = null;
            foreach (var level in levels)
            {
                if (level < 1 || level > ids.Count || !her.Spells.TryGetValue(ids[level - 1], out var bolt))
                {
                    gap = $"the SpellTable holds no level {level} of {family}";
                    break;
                }

                foreach (var (component, n) in Mage.GearKit.FociFormulaCounts(bolt.Formula).OrderBy(c => c.Key))
                {
                    if (!Lifestone.Data.Magic.ComponentWeenies.TryGetByComponent(component, out var weenie) || !lines.Contains(weenie.Wcid))
                    {
                        gap = $"{bolt.Name}'s foci formula burns component {component}, which is no line of the kit's stock or town stock";
                        break;
                    }

                    rows.Add(new JsonObject { ["wcid"] = weenie.Wcid, ["name"] = weenie.Name, ["spell_level"] = level, ["per_cast"] = n });
                }

                if (gap is not null)
                {
                    break;
                }
            }

            if (gap is null)
            {
                var same = JsonNode.DeepEquals(rows, root["components"]);
                root["components"] = rows;
                sources["components"] = $"the foci formula's rows are derived (GearKit.FociFormulaCounts over the dats' formula of {family} at each level the plan names: the level's scarab and the Prismatic Tapers){(same ? ", and are the copied ones" : string.Empty)}; the account formula's rows are not copied (she buys only Prismatic Tapers and scarabs): {inputs.KitSource}";
            }
            else
            {
                copied.Insert(3, $"the foci formula's component rows ({gap})");
            }
        }
        else
        {
            notes.Add($"TODO(auto-ground-kit-element): the plan's family {copiedFamily} is copied: {element.Text}");
            copied.Insert(2, "the plan's family");
            copied.Insert(3, "the foci formula's component rows");
        }

        // The counts: the Prismatic Taper's line is the owner's, the burn of the ranking's kills an hour says how long it lasts.
        var taperLine = (root["supplies"]?["stock"] as JsonArray)?.FirstOrDefault(l => l!["wcid"]!.GetValue<uint>() == Mage.GearKit.PrismaticTaperWcid)?.AsObject();
        var why = "the kit has no Prismatic Taper line";
        AutoKitBurn? burn = null;
        AutoKitUse? taper = null;
        if (taperLine is not null && KitRate(inputs, out why) is { } rate)
        {
            burn = AutoKit.Burn([.. rate.Slots.OrderBy(r => r.Key).Select(r => KindOf(r.Key, r.Value))], her, rate, out why, AutoKit.LiveOtherCastsPerKill);
            if (burn is not null && !burn.Uses.TryGetValue(Mage.GearKit.PrismaticTaperWcid, out taper))
            {
                why = "no bolt of hers burns a Prismatic Taper";
            }
        }

        if (taperLine is not null && burn is not null && taper is not null)
        {
            var bot = AutoKit.Bot(her, Lifestone.ServerTools.BuffBotWire.Default.Lines, LadderLoader.WarMage.PlanBuffChance);
            var (keep, trip, stop) = AutoKit.TaperLine(taper.SlotsACast, inputs.Taper);
            var after = AutoKit.TaperLine(taper.SlotsACast, inputs.Taper, selfBuffed: true);
            var was = $"{taperLine["keep"]}, {taperLine["trip_under"]}, {taperLine["stop_under"]}";
            (taperLine["keep"], taperLine["trip_under"], taperLine["stop_under"]) = (keep, trip, stop);
            string Lasts(int kept) => taper.MeanPerHour > 0 ? $"{N((kept - trip) / taper.MeanPerHour)} hours" : "not known";
            var counts = $"Prismatic Taper keep {keep}, trip_under {trip}, stop_under {stop} (copied: {was}): the owner's line while she works with the buff bot (2026-11-27, AutoKit.TaperLine; her settings file's taper_keep_with_bot and taper_trip_under); the stop line one over the {taper.SlotsACast} a cast needs. For information: this dungeon's casts burn a mean of {N(taper.MeanPerHour)} tapers an hour, so the {keep - trip} over the trip line last {Lasts(keep)}";
            var standing = bot is null ? "her standing against the cut-over is not read (TODO(auto-ground-kit-bot): the bot's spells were not read from the SpellTable)" : $"the cut-over ({N(100 * AutoKit.CutOverShare)}% of the bot's lines cast on herself at level VII): her book and her skills as saved cast {bot.Hers} of the {bot.Lines} at the buff cycle's chance {N(LadderLoader.WarMage.PlanBuffChance)}{(bot.Missing.Count == 0 ? string.Empty : $" (not {string.Join(", ", bot.Missing)})")}, {N(100.0 * bot.Hers / bot.Lines)}%: {(bot.CutOver ? "she is past it" : "she is short of it")}";
            notes.Add($"TODO(auto-ground-kit-cut-over): {standing}. After it the owner's line is keep {after.Keep}, trip_under {after.TripUnder}, stop_under {after.StopUnder}, which lasts {Lasts(after.Keep)} here. It is not switched on: the line written is the one with the bot, because the run time has no rule yet that stays out past the bot's buffs");
            notes.Add($"kit burn: {burn.Text}");
            notes.Add($"kit counts: {counts}");
            notes.Add("TODO(auto-ground-kit-tour-rate): the kills an hour are the ranking's for the dungeon (its best spot or its round); the ground's own tour, as the bot walks it, is not priced");

            // The scarabs her bolts burn keep their copied lines: a keep of theirs is a stack and the run-time scarab rules' (ScarabStock, BuffBotFee), not a burn's. How long each lasts is said.
            var stocked = (root["supplies"]!["stock"] as JsonArray ?? []).Concat(root["town_stock"] as JsonArray ?? []).ToArray();
            foreach (var use in burn.Uses.Values.Where(u => u.Wcid != taper.Wcid).OrderBy(u => u.Wcid))
            {
                var line = stocked.FirstOrDefault(l => l!["wcid"]!.GetValue<uint>() == use.Wcid);
                notes.Add(line is null
                    ? $"kit counts: {use.Name}: her casts burn a mean of {N(use.MeanPerHour)} an hour and the kit has no line of it"
                    : $"kit counts: {use.Name} keep {line["keep"]}, trip_under {line["trip_under"]} (copied, not sized by the burn): her casts burn a mean of {N(use.MeanPerHour)} an hour, so the keep lasts {N(line["keep"]!.GetValue<int>() / use.MeanPerHour)} hours");
            }

            sources["supplies"] = $"the owner's taper line and this dungeon's burn (AutoKit.TaperLine, AutoKit.Burn): {counts}; the purse's coin is 0, a build's grant alone. The burn: {burn.Text}. Everything else is copied: {inputs.KitSource}";
        }
        else
        {
            if (taperLine is not null)
            {
                (taperLine["keep"], taperLine["trip_under"]) = (inputs.Taper.KeepWithBot, Math.Max(inputs.Taper.TripUnder, taperLine["stop_under"]!.GetValue<int>()));
            }

            notes.Add($"TODO(auto-ground-kit-counts): {(taperLine is null ? "the Prismatic Taper's line is copied" : $"the Prismatic Taper's keep {inputs.Taper.KeepWithBot} and trip line are the owner's (her settings file's taper_keep_with_bot and taper_trip_under)")}; its stop line is copied, and how long the keep lasts here is not known: {why}");
            copied.Add("the Prismatic Taper's stop line");
        }

        notes.Add($"TODO(auto-ground-kit): still copied, not this dungeon's ({inputs.KitSource}): {string.Join("; ", copied)}");
    }

    /// <summary>
    /// The kills an hour the supplies are sized on: the ranking's own figure for the dungeon, worked out again on the run's map and numbers at the live pace, as the spots verb ranks (<c>SpotRanking.Rank</c>,
    /// <c>SpotPace.MeasuredLive</c>): the higher paying of the best spot and the round, as dungeon-fit lists a dungeon. Null with <paramref name="why"/> when there is none.
    /// </summary>
    private static AutoKitRate? KitRate(AutoGroundInputs inputs, out string why)
    {
        why = string.Empty;
        if (inputs.Map is not { } map || inputs.Her is not { } her)
        {
            why = "no map or no fight numbers were read, so the ranking gives no kills an hour";
            return null;
        }

        var ranked = SpotRanking.Rank(map, her with { Pace = SpotPace.MeasuredLive }, 1, null, out var tour);
        if (ranked.BestSpots is not { Count: > 0 } spots)
        {
            why = "the ranking scores no spot of the dungeon for her, so it gives no kills an hour";
            return null;
        }

        static string Xp(double v) => v.ToString("N0", CultureInfo.InvariantCulture);
        Dictionary<uint, int> ByKind(IEnumerable<int> hits) => hits.GroupBy(id => map.Slots[id].Wcid).ToDictionary(g => g.Key, g => g.Count());
        var spot = spots[0];
        var filed = inputs.Spot is { } file && Math.Abs(file.XpPerHour - spot.XpPerHour) >= 1 ? $"; the run's own file gives its best spot {Xp(file.XpPerHour)}, ranked by the rules of its day" : string.Empty;
        const string How = "SpotRanking.Rank on the run's map and numbers at the live pace (SpotPace.MeasuredLive), the higher paying of the best spot and the round";
        if (tour is not null && tour.XpPerHour > spot.XpPerHour)
        {
            return new AutoKitRate(tour.KillsPerHour, ByKind(tour.Stops.SelectMany(s => s.Hits)), $"{How}: the round, {tour.Stops.Count} stops over {tour.Slots} slots, {Xp(tour.XpPerHour)} XP an hour against the best spot's {Xp(spot.XpPerHour)}{filed}");
        }

        var xp = spot.Hits.Sum(id => her.Kills.TryGetValue(map.Slots[id].Wcid, out var kill) ? kill.Xp : 0);
        if (spot.Hits.Count == 0 || xp <= 0)
        {
            why = "the ranking's best spot hits no slot with experience, so it gives no kills an hour";
            return null;
        }

        return new AutoKitRate(spot.XpPerHour * spot.Hits.Count / xp, ByKind(spot.Hits), $"{How}: the best spot, {spot.Hits.Count} slots in line, {Xp(spot.XpPerHour)} XP an hour over the slots' mean experience a kill{filed}");
    }

    /// <summary>
    /// The part of a dungeon its ground is drafted on. A draft holds the rooms one arrival reaches over doorways in one landblock, and the map's other parts are reached only through the dungeon's inner portals
    /// (<see cref="DungeonMap.Parts"/>), so a ground spans one part. It is the part whose walkable cells hold the ranking's best spot that any part holds, and the way in ends at that part's arrival.
    /// </summary>
    /// <param name="map">The dungeon's map.</param>
    /// <param name="spots">The ranking's spots, best first.</param>
    /// <param name="arrival">The arrival named for the dungeon: a cell of its first part.</param>
    /// <param name="walkableOf">A part's walkable cells from the dats (<see cref="GroundDraft.Cells"/> from the part's arrival); each part is asked once at most.</param>
    /// <returns>The part and the spot that chose it, or null for the part of <paramref name="arrival"/>: no spot is held by another part.</returns>
    public static (MapPart Part, AutoSpot By, int Rank)? GroundPart(DungeonMap map, IReadOnlyList<AutoSpot> spots, uint arrival, Func<MapPart, IReadOnlyCollection<uint>> walkableOf)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(spots);
        ArgumentNullException.ThrowIfNull(walkableOf);
        if (map.Parts.Count < 2 || spots.Count == 0)
        {
            return null;
        }

        var walkable = new Dictionary<MapPart, IReadOnlyCollection<uint>>();
        IReadOnlyCollection<uint> Of(MapPart p) => walkable.TryGetValue(p, out var c) ? c : walkable[p] = walkableOf(p);
        var own = map.Parts.FirstOrDefault(p => p.Arrival == arrival) ?? map.Parts.FirstOrDefault(p => p.Landblock == arrival >> 16 && Of(p).Contains(arrival)) ?? map.Parts[0];
        for (var i = 0; i < spots.Count; i++)
        {
            if (Of(own).Contains(spots[i].Cell))
            {
                return null;
            }

            if (map.Parts.FirstOrDefault(p => p != own && p.Landblock == spots[i].Cell >> 16 && Of(p).Contains(spots[i].Cell)) is { } other)
            {
                return (other, spots[i], i + 1);
            }
        }

        return null;
    }

    /// <summary>
    /// The hold spot: the ranking's best spot that is a walkable cell outside the no-go set, the spots before it passed over by name; none when no ranked spot is. Returns the spot taken, or null.
    /// </summary>
    private static AutoSpot? HoldSpot(AutoGroundInputs inputs, JsonObject root, JsonObject sources, HashSet<uint> walkable, IReadOnlyDictionary<uint, string> closed, List<string> notes)
    {
        root["hold_spots"] = new JsonArray();
        if (inputs.Spots.Count == 0)
        {
            sources["hold_spots"] = "none: no ranking was read, so the ground walks its tour (TODO(auto-ground-spot))";
            notes.Add("TODO(auto-ground-spot): no ranked spot was read; the ground has no hold spot and walks its tour");
            return null;
        }

        var noGo = CellsOf(root["no_go"]).ToHashSet();
        var passed = new List<string>();
        for (var i = 0; i < inputs.Spots.Count; i++)
        {
            var spot = inputs.Spots[i];
            var why = !walkable.Contains(spot.Cell) ? "on no storey of the draft"
                : noGo.Contains(spot.Cell) ? $"no-go: {closed.GetValueOrDefault(spot.Cell, "a cell of the no-go set")}"
                : null;
            if (why is not null)
            {
                passed.Add($"rank {i + 1} {Hex(spot.Cell)} is {why}");
                continue;
            }

            root["hold_spots"] = new JsonArray(new JsonObject { ["cell"] = Hex(spot.Cell), ["point"] = Point(spot.Point) });
            sources["hold_spots"] = passed.Count == 0
                ? $"the dungeon maps' best spot for her, rank 1: {spot.Source}"
                : $"the dungeon maps' best spot for her outside the no-go set, rank {i + 1} (passed over: {string.Join("; ", passed)}): {spot.Source}";
            if (passed.Count > 0)
            {
                notes.Add($"hold spot rank {i + 1} {Hex(spot.Cell)}; passed over: {string.Join("; ", passed)}");
            }

            return spot;
        }

        sources["hold_spots"] = $"none: no spot of the ranking's {inputs.Spots.Count} is a walkable cell outside the no-go set ({string.Join("; ", passed)}) (TODO(auto-ground-spot-cell)); {inputs.Spots[0].Source}";
        notes.Add($"TODO(auto-ground-spot-cell): no ranked spot is a walkable cell outside the no-go set, so the ground has no hold spot: {string.Join("; ", passed)}");
        return null;
    }

    /// <summary>
    /// The tour's cells: the slots' cells the packs do not cut. When every cell with a target is cut she can still stand in them, so the tour keeps them all and each cut becomes a note naming what she meets: her chance of
    /// dying is a figure on the ground, never a reason for it to have no tour. A ground with no target slot at all keeps no cell, and the caller refuses it.
    /// </summary>
    /// <param name="slotCells">The cell of each target slot in a walkable cell outside the no-go set.</param>
    /// <param name="cutByPack">The cells <see cref="PackCuts"/> cut, with the reason.</param>
    internal static (uint[] Hunted, IReadOnlyDictionary<uint, string> Cut, IReadOnlyList<string> Risks) TourCells(IReadOnlyList<uint> slotCells, IReadOnlyDictionary<uint, string> cutByPack)
    {
        var free = slotCells.Where(c => !cutByPack.ContainsKey(c)).ToArray();
        if (free.Length > 0 || cutByPack.Count == 0)
        {
            return (free, cutByPack, []);
        }

        return ([.. slotCells], new Dictionary<uint, string>(), [.. cutByPack.Select(c => $"tour risk {Hex(c.Key)}: {c.Value}; every cell with a target is cut for such a pack, so the tour keeps it")]);
    }

    /// <summary>
    /// The cells a walked tour may not stop in, each with the reason, judged at every place of the room the map holds (its candidates) by the ranking's own rules (<c>SpotRanking.Score</c>). A cell is cut when the
    /// creatures that notice her standing there, with the friends they alert, are a pack she is not judged to survive; when her walk in meets one; when a bolt at a target in a clear line within her reach brings one
    /// (the ranking leaves that shot out for its bursts); or when the map holds no place in the room, so nothing was judged. Empty without the map or her numbers.
    /// </summary>
    internal static IReadOnlyDictionary<uint, string> PackCuts(AutoGroundInputs inputs, IEnumerable<uint> cells, IReadOnlySet<uint> targetKinds)
    {
        var cut = new SortedDictionary<uint, string>();
        if (inputs.Map is not { } map || inputs.Her is not { } her)
        {
            return cut;
        }

        var places = map.Candidates.ToLookup(c => c.Cell);
        foreach (var cell in cells)
        {
            if (!places[cell].Any())
            {
                cut[cell] = "the map holds no place in the room, so no pack was judged there";
                continue;
            }

            foreach (var place in places[cell])
            {
                var unsafeShots = new List<int>();
                var spot = SpotRanking.Score(map, her, place, unsafeShots);
                var at = $"({N(place.Point.X)}, {N(place.Point.Y)}, {N(place.Point.Z)})";
                if (!spot.Survives)
                {
                    cut[cell] = $"at {at}: {spot.Reason}";
                    break;
                }

                var risky = unsafeShots.Select(id => map.Slots[id]).Where(s => targetKinds.Contains(s.Wcid)).ToArray();
                if (risky.Length > 0)
                {
                    cut[cell] = $"at {at}: a bolt at {risky.Length} of the {place.Lines.Count(l => l.Clear)} creatures in a clear line brings a pack she is not judged to survive ({string.Join(", ", risky.GroupBy(s => s.Name).Select(g => $"{g.Count()} {g.Key}"))}; SpotRanking.Score, the shot's bursts)";
                    break;
                }
            }
        }

        return cut;
    }

    /// <summary>The folder name a generated ground's inputs make: the first 12 hex digits of the SHA-256 over the named parts (the dungeon-fit run's key, the maps' key, her level, the generator's code), as dungeon-fit keys its cache.</summary>
    public static string CacheKey(IReadOnlyDictionary<string, string> parts) =>
        GeneratedGrounds.Sha256(string.Join("\n", parts.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={p.Value}")))[..12].ToLowerInvariant();

    /// <summary>
    /// The way in and the way out as the travel file writes them (<see cref="GeneratedGrounds.MergeTravel"/>): a hop that is an edge of <paramref name="known"/> between the places she stands in and is put in is named by its key; any other becomes a new edge
    /// between those places (new places where the file has none, and one of two landblocks where the next portal stands in another landblock than her drop); the last hop is the route's run to the entry portal. Routes taken from the travel file (<see cref="AutoRoute.Taken"/>) are written as the file holds them, each naming the
    /// route it was taken from. The way home is Lifestone Recall when her book holds it, as the rung change goes home (<c>RungRoute</c>: the recall when it is known and castable, else the exit and the file's way home); without it the
    /// way home is the file's own from where the profile's exit puts her, and with none known the ground is refused by name.
    /// </summary>
    /// <param name="key">The ground's key.</param>
    /// <param name="route">The way in (<see cref="WayIn"/>).</param>
    /// <param name="known">The travel file read so far.</param>
    /// <param name="exitDestination">The cell the profile's exit portal puts her in, or null when she leaves by recall.</param>
    /// <param name="level">Her level.</param>
    /// <param name="refusals">Receives the named reasons the overlay cannot be used.</param>
    /// <param name="knowsLifestoneRecall">Her book holds Lifestone Recall (spell 1635, <c>RecallHome.LifestoneRecallSpell</c>): a missing way home by portals is then a note.</param>
    /// <param name="notes">Receives how she goes home and what a sheet cannot tell about it. Null: not wanted.</param>
    /// <param name="cellsOf">The cells of a landblock by a cell of it, for an indoor portal with no front point a body stands at (<see cref="NoFrontStands"/>): its edge's facing is null. Null: every edge has the row's facing.</param>
    public static JsonObject TravelOverlay(string key, AutoRoute route, TravelRoutes known, uint? exitDestination, int level, ICollection<string> refusals, bool knowsLifestoneRecall = false, ICollection<string>? notes = null,
        Func<uint, LandblockCellSet>? cellsOf = null)
    {
        ArgumentNullException.ThrowIfNull(route);
        ArgumentNullException.ThrowIfNull(known);
        ArgumentNullException.ThrowIfNull(refusals);
        var (places, edges, steps) = (new JsonArray(), new JsonArray(), new JsonArray());
        var overlay = new JsonObject { ["places"] = places, ["edges"] = edges, ["ways_home"] = new JsonArray(), ["grounds"] = new JsonObject() };
        if (route.Taken.Count > 0)
        {
            overlay["grounds"]![key] = new JsonObject { ["routes"] = new JsonArray([.. route.Taken.Select(r => (JsonNode)TakenRoute(r, route.TakenFrom!))]) };
        }
        else if (route.Hops.Count == 0)
        {
            refusals.Add(route.Refusal ?? "TODO(auto-ground-way-in): no way in was found");
            return overlay;
        }

        // A place of the travel file is a set of landblocks, and an edge's portal stands in a landblock of the place the edge leaves (TravelRoutes.Parse; the hop reads the place's landblocks for where the body may start, PortalHopLeg).
        // A hop's drop is therefore the file's place of its landblock, or a new place of that landblock alone; and when the next portal stands in another landblock than that place holds (a long chain's walk), a new place of
        // the two landblocks, the drop's and the portal's, which the hop before it is written to lead to.
        var made = new HashSet<string>(StringComparer.Ordinal);
        string PlaceOf(uint cell, uint? next, string name)
        {
            var landblock = (ushort)(cell >> 16);
            var nextLandblock = (ushort)((next ?? cell) >> 16);
            var held = known.PlaceAt(landblock);
            if (held is not null && held.Landblocks.Contains(nextLandblock))
            {
                return held.Key;
            }

            var joint = held is not null || nextLandblock != landblock;
            var placeKey = joint ? $"auto-{landblock:x4}-{nextLandblock:x4}" : $"auto-{landblock:x4}";
            if (made.Add(placeKey))
            {
                places.Add(new JsonObject
                {
                    ["key"] = placeKey,
                    ["name"] = joint ? $"landblocks 0x{landblock:X4} and 0x{nextLandblock:X4} ({name}, and the walk to the next portal)" : $"landblock 0x{landblock:X4} ({name})",
                    ["landblocks"] = joint && nextLandblock != landblock ? new JsonArray($"0x{landblock:X4}", $"0x{nextLandblock:X4}") : new JsonArray($"0x{landblock:X4}"),
                    ["source"] = $"AutoGround.TravelOverlay: the landblock of a portal of the way in to '{key}'{(joint ? ", with the landblock of the portal the walk from its drop ends at" : string.Empty)}",
                });
            }

            return placeKey;
        }

        static JsonObject Facing(Quaternion q) => new() { ["w"] = Math.Round(q.W, 6), ["x"] = Math.Round(q.X, 6), ["y"] = Math.Round(q.Y, 6), ["z"] = Math.Round(q.Z, 6) };
        var here = known.StartPlace;
        for (var i = 0; i < route.Hops.Count; i++)
        {
            var hop = route.Hops[i];
            var p = hop.Portal;
            if (p.Facing is not { } facing)
            {
                refusals.Add($"TODO(auto-ground-way-in): portal {Hex(p.Guid)} '{p.Name}' was read with no facing");
                return overlay;
            }

            if (i == route.Hops.Count - 1)
            {
                overlay["grounds"]![key] = new JsonObject
                {
                    ["routes"] = new JsonArray(new JsonObject
                    {
                        ["key"] = "auto-way-in",
                        ["start"] = known.StartPlace,
                        ["steps"] = steps,
                        ["run"] = new JsonObject
                        {
                            ["to"] = new JsonObject { ["wcid"] = p.Wcid, ["name"] = p.Name, ["guid"] = Hex(p.Guid), ["cell"] = Hex(p.Cell), ["origin"] = Point(p.Point), ["facing"] = Facing(facing) },
                            ["metres"] = hop.WalkMetres,
                            ["source"] = $"AutoGround.WayIn: the straight line from where the last hop puts her ({Hex(hop.From)}) to the entry portal's landblock_instance row (guid {Hex(p.Guid)}, weenie {p.Wcid}); a hint: the run is planned at run time from the profile's entry front point; facing: the row's angles",
                        },
                        ["note"] = route.Long
                            ? $"generated: no chain with walks of at most {N(WayInWalkCapMetres)} m; the fewest metres walked with walks of at most {N(WayInRunCapMetres)} m, then the fewest portals (AutoGround.WayIn). {(route.CreaturesJudged ? "The outdoor creatures near each surface walk were judged (WayInCreatures)" : "The creatures on the way are not judged (TODO(auto-ground-approach))")}"
                            : "generated: the fewest portals from the start, then the fewest that are not already edges of the travel file, then the fewest metres (AutoGround.WayIn)",
                    }),
                };
                break;
            }

            if (i == 0 && known.PlaceOf(here) is { } start && !start.Landblocks.Contains((ushort)(p.Cell >> 16)))
            {
                refusals.Add($"TODO(auto-ground-way-in-start): the way in's first portal {Hex(p.Guid)} '{p.Name}' stands in landblock 0x{p.Cell >> 16:X4}, outside the start place '{here}' of {TravelRoutes.FileName}: a route's first edge leaves its start place, and the overlay adds no landblock to a place of the file");
                return overlay;
            }

            // The hop after this one is an edge when it is not the entry: the run to the entry is no edge, and leaves no place.
            var to = PlaceOf(p.Destination, i + 1 < route.Hops.Count - 1 ? route.Hops[i + 1].Portal.Cell : null, p.Name);
            var edge = known.Edges.FirstOrDefault(e => e.Guid == p.Guid && e.From == here && e.To == to);
            var plain = (known.PlaceAt((ushort)(p.Cell >> 16))?.Key ?? $"auto-{p.Cell >> 16:x4}") == here && (known.PlaceAt((ushort)(p.Destination >> 16))?.Key ?? $"auto-{p.Destination >> 16:x4}") == to;
            var edgeKey = edge?.Key ?? $"auto-{DungeonSplit.Slug(p.Name)}-{p.Guid:x8}{(plain ? string.Empty : $"-{here}-{to}")}";
            if (edge is null && !edges.Any(e => e!["key"]!.GetValue<string>() == edgeKey))
            {
                // An indoor portal with no front point a body stands at is walked to itself and taken by touch, the hop's rule for a portal with no facing (TravelLeg.FirstFront).
                var forward = new PortalFacing(facing.W, facing.X, facing.Y, facing.Z).Forward;
                var past = cellsOf is not null && forward is { } f && !Outdoor(p.Cell) && NoFrontStands(p.Name, p.Cell, p.Point, f, hop.From, hop.FromPoint, cellsOf(p.Cell));
                var edgeNode = new JsonObject
                {
                    ["key"] = edgeKey, ["name"] = p.Name, ["from"] = here, ["to"] = to, ["wcid"] = p.Wcid, ["guid"] = Hex(p.Guid), ["cell"] = Hex(p.Cell),
                    ["origin"] = Point(p.Point), ["facing"] = Facing(facing), ["dest_cell"] = Hex(p.Destination), ["dest_origin"] = Point(p.DestinationPoint), ["min_level"] = p.MinLevel, ["max_level"] = p.MaxLevel is > 0 ? p.MaxLevel : null,
                    ["bitmask"] = p.Bitmask ?? 1, // no PortalBitmask row: ACE reads Unrestricted, 0x01 (Portal_Properties.cs:10, ACE.Entity/Enum/PortalBitmask.cs:10 @95ef426d)
                    ["source"] = $"AutoGround.TravelOverlay from MapWorld.Portals: landblock_instance guid {Hex(p.Guid)} (weenie_Class_Id {p.Wcid}, {p.Name}): cell, origin and facing; weenie_properties_position object_Id {p.Wcid} position_Type 2: destination; weenie_properties_int types 86 MinLevel, 87 MaxLevel, 111 PortalBitmask (an absent row is no limit)"
                        + (past ? string.Create(CultureInfo.InvariantCulture, $"; the facing is null: a body stands at neither front point, 3 m along the row's facing (w {facing.W:0.######}, z {facing.Z:0.######}) nor 3 m toward her start in {Hex(hop.From)}, so the hop walks to the portal itself and is taken by touch (AutoGround.NoFrontStands)") : string.Empty),
                };
                if (past)
                {
                    edgeNode["facing"] = null;
                }

                edges.Add(edgeNode);
            }

            steps.Add(new JsonObject { ["edge"] = edgeKey, ["walk_m"] = hop.WalkMetres });
            here = to;
        }

        // ACE casts Lifestone Recall from anywhere: HandleCastSpell_PortalRecall refuses it only with no lifestone linked, for an Olthoi player and under the PK timer (WorldObjects/WorldObject_Magic.cs @95ef426d); no portal's or
        // dungeon's NoRecall is read for it (Portal.NoRecall is read for a portal recall alone).
        var byPortals = exitDestination is { } lands ? known.WayHomeFrom($"0x{lands >> 16:X4}", level) : null;
        if (knowsLifestoneRecall)
        {
            notes?.Add("home by Lifestone Recall (spell 1635, in her book)"
                + (byPortals is { Outcome: not TravelOutcome.Admitted } ? $"; the travel file has no way home by portals from where the exit puts her ({Hex(exitDestination!.Value)}: {byPortals.Stop}), so a run where the recall cannot be cast stops there by name" : string.Empty));
            notes?.Add("TODO(auto-ground-recall-ready): a sheet does not tell whether a lifestone is linked (ACE refuses the recall with none: HandleCastSpell_PortalRecall, YouMustLinkToLifestoneToRecall) nor whether the pack holds the cast's components; the run reads both before it casts (RecallReadiness)");
        }
        else if (byPortals is { Outcome: not TravelOutcome.Admitted })
        {
            refusals.Add($"TODO(auto-ground-way-home): the exit puts her in {Hex(exitDestination!.Value)}, and the travel file has no way home from there she passes ({byPortals.Stop}); her book holds no Lifestone Recall (spell 1635)");
        }

        return overlay;
    }

    /// <summary>A route of the travel file as the file writes one, for another ground's key: the same key, start, steps, run and via points, with the route it was taken from named in the run's source and the note.</summary>
    private static JsonObject TakenRoute(TravelRoute r, string from)
    {
        var taken = $"taken from route '{r.Key}' of the ground '{from}' in {TravelRoutes.FileName}";
        var json = new JsonObject
        {
            ["key"] = r.Key,
            ["start"] = r.Start,
            ["steps"] = new JsonArray([.. r.Steps.Select(s => (JsonNode)new JsonObject { ["edge"] = s.Edge.Key, ["walk_m"] = s.WalkMetres })]),
            ["run"] = null,
            ["note"] = (r.Run is null
                ? $"{taken}: no travel leg, the recall to a tie on the entry portal, which the profile's portal section names (AutoGround.WayIn)"
                : $"{taken}, whose run ends at this dungeon's entry portal (AutoGround.WayIn)") + (r.Note is null ? string.Empty : ": " + r.Note),
        };
        if (r.Run is { } run)
        {
            var to = new JsonObject { ["wcid"] = run.EntryWcid, ["name"] = run.EntryName, ["guid"] = Hex(run.EntryGuid), ["cell"] = Hex(run.EntryCell), ["origin"] = Point(run.EntryOrigin) };
            if (run.EntryFacing is { } f)
            {
                to["facing"] = new JsonObject { ["w"] = f.W, ["x"] = f.X, ["y"] = f.Y, ["z"] = f.Z };
            }

            var written = new JsonObject { ["to"] = to, ["metres"] = run.Metres, ["source"] = $"{taken}: {run.Source}" };
            if (run.Via is { } via)
            {
                written["via"] = new JsonObject
                {
                    ["below_level"] = via.BelowLevel,
                    ["points"] = new JsonArray([.. via.Points.Select(p => (JsonNode)new JsonObject { ["cell"] = Hex(p.Cell), ["origin"] = Point(p.Origin), ["why"] = p.Why })]),
                    ["source"] = via.Source,
                };
            }

            json["run"] = written;
        }

        return json;
    }

    private static JsonObject Point(Vector3 p) => new() { ["x"] = Math.Round(p.X, 4), ["y"] = Math.Round(p.Y, 4), ["z"] = Math.Round(p.Z, 4) };

    /// <summary>
    /// The longest walk between two portals the long way-in search takes, in metres. A search setting: the longest run a hand route makes is 3,450.5 m (travel-routes.json, tusker-temple-20-40, by-neydisa-castle, run.metres), and the way-in
    /// walk proof judges every walk taken (docs/session.md section 217.4).
    /// </summary>
    public const double WayInRunCapMetres = 3500;

    /// <summary>The spacing of the points along a walk's straight line whose landblocks <see cref="WayInNotes"/> names, in metres: an outdoor cell's side (a landblock is 8 by 8 cells of 24 m).</summary>
    private const float CellMetres = 24f;

    /// <summary>A point in global metres: the landblock's index times 192 plus the local point. Meaningful between outdoor cells only.</summary>
    private static Vector2 Global(uint cell, Vector3 p) => new(((cell >> 24) * 192f) + p.X, (((cell >> 16) & 0xFF) * 192f) + p.Y);

    private static bool Outdoor(uint cell) => !DungeonSplit.IsRoom(cell);

    /// <summary>
    /// The entry's front where a body stands, for an entry portal indoors. The draft's front is 3 m along the portal's facing (<see cref="GroundDraft.FrontOf"/>), the hand profiles' tie point; in the dungeon-entrance caves the
    /// portal faces its room's back wall, so that point lies at or past the wall (Desert Mine 0xA0790102: the front at y 150.6, the room's floor ending at y 149.0), and the rung change's run to it (<c>RungRoute.Out</c>'s
    /// <c>entry-front</c>) is refused by the route check before a step. The front stays when a body stands there: a room holds it unmoved (the hop's own <c>TravelLeg.FrontRoomIn</c>, which keeps it off the portal's touch) and a floor
    /// lies within the step-up under it and under each point the body's radius (<see cref="Lifestone.Client.Movement.Wayfinding.PortalKeepOff.BodyRadiusMetres"/>) to its four sides. Else it is the same point on the portal's other side, when a
    /// body stands there; else the draft's stays, named (<c>TODO(auto-ground-entry-front)</c>). Not retail: Lifestone's own.
    /// </summary>
    internal static void StandingEntryFront(JsonObject entry, Func<uint, LandblockCellSet> cellsOf, List<string> notes)
    {
        var cell = Convert.ToUInt32(entry["front_cell"]!.GetValue<string>(), 16);
        if (Outdoor(cell))
        {
            return;
        }

        static Vector3 P(JsonNode n) => new((float)n["x"]!.GetValue<double>(), (float)n["y"]!.GetValue<double>(), (float)n["z"]!.GetValue<double>());
        var front = P(entry["front_point"]!);
        var origin = P(entry["origin"]!);
        var cells = cellsOf(cell);
        var planner = new CellRoutePlanner(cells);
        bool Stands(Vector3 p, out uint holds)
        {
            holds = 0;
            if (Lifestone.Client.Session.Scenarios.Journey.TravelLeg.FrontRoomIn(cells, cell, p, origin) is not { Moved: 0f } room)
            {
                return false;
            }

            holds = room.Cell;
            var r = Lifestone.Client.Movement.Wayfinding.PortalKeepOff.BodyRadiusMetres;
            var lift = new Vector3(0f, 0f, 0.5f);
            foreach (var side in new[] { Vector3.Zero, new Vector3(r, 0f, 0f), new Vector3(-r, 0f, 0f), new Vector3(0f, r, 0f), new Vector3(0f, -r, 0f) })
            {
                if (cells.FindCell(p + side + lift, room.Cell) is not { } c || planner.RoomFloorUnder(c.Id, p + side + lift) is not { } z || MathF.Abs(z - p.Z) > CellRoutePlanner.StepUpMetres)
                {
                    return false;
                }
            }

            return true;
        }

        if (Stands(front, out _))
        {
            return;
        }

        var other = new Vector3((2f * origin.X) - front.X, (2f * origin.Y) - front.Y, front.Z);
        if (Stands(other, out var otherCell))
        {
            entry["front_cell"] = Hex(otherCell);
            entry["front_point"] = new JsonObject { ["x"] = Math.Round(other.X, 3), ["y"] = Math.Round(other.Y, 3), ["z"] = Math.Round(other.Z, 3) };
            entry["source"] = entry["source"]!.GetValue<string>() + string.Create(CultureInfo.InvariantCulture, $"; the front is the portal's other side, ({other.X:0.###}, {other.Y:0.###}, {other.Z:0.###}) in {Hex(otherCell)}: a body stands nowhere at the facing side's ({front.X:0.###}, {front.Y:0.###}) in {Hex(cell)} (AutoGround.StandingEntryFront)");
            return;
        }

        notes.Add(string.Create(CultureInfo.InvariantCulture, $"TODO(auto-ground-entry-front): a body stands at neither side of the entry portal: ({front.X:0.###}, {front.Y:0.###}) in {Hex(cell)} and ({other.X:0.###}, {other.Y:0.###}); the draft's front is kept"));
    }

    /// <summary>
    /// True when a body stands at neither front point of an indoor portal's hop: the facing side's (<c>TravelLeg.FrontOf</c>, 3 m along the facing) and the approach side's (3 m toward where she starts the walk, in a straight
    /// line) are both in no room of the landblock within the hop's snap, clear of the portal's own reach (<c>TravelLeg.FrontRoomIn</c>). The hop then fails by name before a step (<c>front-in-no-room</c>, <c>front-wall</c>).
    /// It happens where the portal stands in a dead-end room shorter than the front's 3 m and the rooms come in from another side than the straight line to her: the Olthoi Tunnel portal 0x77F8F014 at (83.92, 21.12) faces
    /// north in 0x7F8F0123, entered from the south, with her start to the north-east; the Lower Corridor portal 0x75E4506D at (134.25, -129.88) faces west in 0x5E450101, entered from the east, with her start to the west.
    /// Not retail: Lifestone's own.
    /// </summary>
    /// <param name="name">The portal's name.</param>
    /// <param name="cell">Its cell.</param>
    /// <param name="origin">Its point, landblock-local.</param>
    /// <param name="forward">The unit vector it faces (<see cref="PortalFacing.Forward"/>).</param>
    /// <param name="fromCell">The cell she starts the walk in.</param>
    /// <param name="from">Her start, in that cell's landblock.</param>
    /// <param name="cells">The cells of the portal's landblock.</param>
    internal static bool NoFrontStands(string name, uint cell, Vector3 origin, Vector2 forward, uint fromCell, Vector3 from, LandblockCellSet cells)
    {
        var portal = new Lifestone.Client.Session.Scenarios.Journey.RungPortal("front", name, 0, 0, cell, origin, 0, null, null, [], forward);
        var start = new Lifestone.Data.World.CellFrame(fromCell, new Lifestone.Data.Animation.AcFrame(from, Quaternion.Identity));
        foreach (var side in new[] { portal, portal with { Facing = null } })
        {
            var (frontCell, at, _) = Lifestone.Client.Session.Scenarios.Journey.TravelLeg.FrontOf(side, cell, start);
            if (Lifestone.Client.Session.Scenarios.Journey.TravelLeg.FrontRoomIn(cells, frontCell, at, origin) is not null)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The step the outdoor entry front is turned round its portal by, in degrees (<see cref="StandingOutdoorEntryFront"/>), as the hop turns its own (<c>TravelLeg.FrontTurnDegrees</c>). Not retail: Lifestone's own.</summary>
    private const float EntryFrontTurnDegrees = 15f;

    /// <summary>
    /// The entry's front where a walk can end, for an entry portal outdoors. The draft's front is 3 m along the portal's facing (<see cref="GroundDraft.FrontOf"/>), and the planner refuses a point goal on a node the tile blocks
    /// (<c>goal-blocked</c>): the Blighted Desolation Moarsman Tunnels portal 0x741DD002 stands in the water 3 m east of a building and faces it, so its front (67, 60) lies under the building's footprint. The front stays when its
    /// node of the landblock's tile is open. Else it is the same distance on the portal's other side, then turned round the portal <see cref="EntryFrontTurnDegrees"/> at a time either way from the facing side, the first whose node
    /// is open; with none the draft's stays, named (<c>TODO(auto-ground-entry-front)</c>).
    /// When no open node lies within the hop's use range of the portal (<c>DenTravelStation.PortalRangeMetres</c>, the seek's object goal), no walk the planner makes reaches it, and the ground is refused by name
    /// (<c>TODO(auto-ground-entry-off-the-land)</c>): the Tainted Grotto portal 0x7BE69004 stands on a platform 2 m over the land, 5.2 m from the nearest open node. The same name refuses a portal whose open nodes in range all lie
    /// a storey or more under or over it (<c>PortalUseReach</c>): the Crystal Mine Extreme portal 0x775D7007 stands 79.9 m over the land, with open land under it. Not retail: Lifestone's own.
    /// </summary>
    internal static void StandingOutdoorEntryFront(JsonObject entry, Func<uint, Lifestone.Client.Movement.Wayfinding.NavTile?> tileOf, List<string> notes, List<string> refusals)
    {
        var cell = Convert.ToUInt32(entry["front_cell"]!.GetValue<string>(), 16);
        var portalCell = Convert.ToUInt32(entry["cell"]!.GetValue<string>(), 16);
        if (!Outdoor(cell) || !Outdoor(portalCell) || tileOf(cell & 0xFFFF0000u) is not { } tile)
        {
            return;
        }

        static Vector3 P(JsonNode n) => new((float)n["x"]!.GetValue<double>(), (float)n["y"]!.GetValue<double>(), (float)n["z"]!.GetValue<double>());
        var front = P(entry["front_point"]!);
        var origin = P(entry["origin"]!);
        bool Open(float x, float y)
        {
            var (nx, ny) = Lifestone.Client.Movement.Wayfinding.NavTile.NodeAt(new Vector2(x, y));
            return x >= 0f && y >= 0f && Lifestone.Client.Movement.Wayfinding.NavTile.InBounds(nx, ny) && tile.IsWalkable(nx, ny);
        }

        // The seek's rule (PathPlanner's object goal): an open node whose centre lies within the range of the portal.
        var range = (float)Lifestone.Client.Session.Scenarios.Journey.DenTravelStation.PortalRangeMetres;
        var (ox, oy) = Lifestone.Client.Movement.Wayfinding.NavTile.NodeAt(new Vector2(origin.X, origin.Y));
        var (nearest, nearestOnLevel, landZ) = (float.MaxValue, float.MaxValue, float.NaN);
        for (var y = oy - 12; y <= oy + 12; y++)
        {
            for (var x = ox - 12; x <= ox + 12; x++)
            {
                if (!Lifestone.Client.Movement.Wayfinding.NavTile.InBounds(x, y) || !tile.IsWalkable(x, y))
                {
                    continue;
                }

                var apart = Vector2.Distance(Lifestone.Client.Movement.Wayfinding.NavTile.NodeCentre(x, y), new Vector2(origin.X, origin.Y));
                var z = tile.NodePoint(x, y).Z;
                if (apart < nearest)
                {
                    (nearest, landZ) = (apart, z);
                }

                if (!Lifestone.Client.Movement.Wayfinding.PortalUseReach.OffHerLevel(z, origin.Z))
                {
                    nearestOnLevel = MathF.Min(nearestOnLevel, apart);
                }
            }
        }

        var size = Lifestone.Client.Movement.Wayfinding.NavTile.Size;
        var byTheEdge = origin.X < range || origin.Y < range || origin.X > size - range || origin.Y > size - range; // the next landblock's nodes are in range, and this tile does not hold them
        if (nearest > range && !byTheEdge)
        {
            refusals.Add(string.Create(CultureInfo.InvariantCulture, $"TODO(auto-ground-entry-off-the-land): the entry portal at ({origin.X:0.###}, {origin.Y:0.###}, {origin.Z:0.###}) in {Hex(portalCell)} stands {(nearest == float.MaxValue ? "over 12" : nearest.ToString("0.0", CultureInfo.InvariantCulture))} m from the nearest node of the landblock's tile a walk plans on (a building's or a static's footprint), outside the hop's use range of {range:0.#} m: no walk the planner makes reaches it"));
            return;
        }

        // The nodes in range are open, and all of them a storey or more under or over the portal: a portal in the air, or on a top the tile does not block. The land is one surface, so the next landblock's nodes are no nearer in height.
        if (nearest <= range && nearestOnLevel > range)
        {
            var over = Lifestone.Client.Movement.Wayfinding.PortalUseReach.Over(landZ, origin.Z);
            refusals.Add(string.Create(CultureInfo.InvariantCulture, $"TODO(auto-ground-entry-off-the-land): the entry portal at ({origin.X:0.###}, {origin.Y:0.###}, {origin.Z:0.###}) in {Hex(portalCell)} stands {MathF.Abs(over):0.0} m {(over > 0f ? "over" : "under")} the land a walk plans on (the nearest open node of the landblock's tile, {nearest:0.0} m from it, is at z {landZ:0.0}), and no open node within the hop's use range of {range:0.#} m is within {Lifestone.Client.Movement.Wayfinding.PortalKeepOff.StoreyMetres:0.#} m of its height: the server counts the height in its use reach (ACE Position.CylinderDistance), so no walk on the land reaches it"));
            return;
        }

        if (Open(front.X, front.Y))
        {
            return;
        }

        var first = MathF.Atan2(front.Y - origin.Y, front.X - origin.X);
        var metres = Vector2.Distance(new Vector2(front.X, front.Y), new Vector2(origin.X, origin.Y));
        var turns = new List<float> { 180f };
        for (var k = 1; k * EntryFrontTurnDegrees < 180f; k++)
        {
            turns.Add(k * EntryFrontTurnDegrees);
            turns.Add(-k * EntryFrontTurnDegrees);
        }

        foreach (var turn in turns)
        {
            var a = first + (turn * MathF.PI / 180f);
            var p = new Vector3(origin.X + (metres * MathF.Cos(a)), origin.Y + (metres * MathF.Sin(a)), front.Z);
            if (!Open(p.X, p.Y))
            {
                continue;
            }

            var held = GroundDraft.OutdoorCell(cell & 0xFFFF0000u, p);
            entry["front_cell"] = Hex(held);
            entry["front_point"] = new JsonObject { ["x"] = Math.Round(p.X, 3), ["y"] = Math.Round(p.Y, 3), ["z"] = Math.Round(p.Z, 3) };
            entry["source"] = entry["source"]!.GetValue<string>() + string.Create(CultureInfo.InvariantCulture, $"; the front is turned {turn:0} degrees round the portal, ({p.X:0.###}, {p.Y:0.###}, {p.Z:0.###}) in {Hex(held)}: the tile blocks the node of the facing side's ({front.X:0.###}, {front.Y:0.###}), and a walk ends on no blocked node (AutoGround.StandingOutdoorEntryFront)");
            return;
        }

        notes.Add(string.Create(CultureInfo.InvariantCulture, $"TODO(auto-ground-entry-front): the tile blocks every point {metres:0.#} m round the entry portal at ({origin.X:0.###}, {origin.Y:0.###}) in {Hex(portalCell)}; the draft's front is kept"));
    }

    /// <summary>
    /// The way in: a chain of placed portals from a start to a portal whose destination is the dungeon's arrival. A walk between two hops is taken on the surface (a building's indoor cell on a surface landblock counts), and within one
    /// landblock when an end is in a dungeon. A portal her level or her quests do not pass is not taken. Three ways are looked for, in this order, and the first found is the way in:
    /// <list type="number">
    /// <item>The short chain: every surface walk at most <see cref="WayInWalkCapMetres"/>; fewest portals first, then the fewest that are not already edges of the travel file, then the fewest metres walked.</item>
    /// <item>The travel file's own: when a ground of <paramref name="known"/> has a route whose run ends at an entry portal she passes (the same guid, weenie, landblock and point), that ground's routes
    /// (<see cref="AutoRoute.Taken"/>): each route with such a run that her level passes, and a route with no leg when the entry can be tied.</item>
    /// <item>The long chain (<see cref="AutoRoute.Long"/>): every surface walk at most <see cref="WayInRunCapMetres"/>; the fewest metres walked first, then the fewest portals, then the fewest that are not edges of the travel file.
    /// Every metre between two hops is counted, a walk inside a dungeon's too: each is ground the walk proof must cross and creatures stand on, and a portal costs her nothing.</item>
    /// </list>
    /// A walk inside a dungeon in a landblock that is no place of <paramref name="known"/> crosses another dungeon (<see cref="AutoHop.Crossing"/>). Either chain may take one; <paramref name="crossing"/> judges each a chain takes, and one
    /// she is not judged to survive is taken out and the chain searched again (<c>TODO(auto-ground-crossing-pack)</c>), so the way goes round it while a way round exists. When every chain has one, the chain with the fewest is the way in
    /// and each such walk is an <see cref="AutoRisk"/> on the route: her chance of dying is a figure, never a reason to refuse the way in.
    /// A found chain is a hint: the walk proof judges it, and a walk it refuses is handed back in <paramref name="refusedWalks"/> for the next-best chain.
    /// </summary>
    /// <param name="portals">Every placed portal with its gates (<c>MapWorld.Portals</c>).</param>
    /// <param name="startCell">Where she starts (her home's lifestone).</param>
    /// <param name="startPoint">Its point.</param>
    /// <param name="arrival">The dungeon's arrival cell.</param>
    /// <param name="level">Her level.</param>
    /// <param name="quests">The quest flags she holds.</param>
    /// <param name="proven">The portals that are already edges of the travel file (their guids). Null: none.</param>
    /// <param name="known">The travel file, whose routes to the entry portal are taken when the short search finds no chain, and whose places tell a hub from another dungeon. Null: no route is looked for, and no walk is a crossing.</param>
    /// <param name="surface">True for an indoor cell joined to a building's door (<see cref="BuildingCells"/>): a building's, in the surface's frame; a dungeon's cell is not, even on a landblock with a building or an outdoor portal. Null: every cell of a landblock with a portal or a portal's destination outdoors is surface.</param>
    /// <param name="refusedWalks">The walks the walk proof refused, each from a portal's drop (its guid; 0 for the start) to a portal (its guid): no chain takes one. Null: none.</param>
    /// <param name="crossing">Judges a walk through another dungeon (the hop, its <see cref="AutoHop.Crossing"/> with the landblock and metres): the map's walk by the ranking's rules, or why it is not judged. Null: every crossing is unjudged.</param>
    /// <param name="reachesOutside">True for an indoor cell whose rooms, joined by their portals, reach a way out a standing human fits through: a building's, or a cave mouth's. An indoor cell for which it is false is a dungeon's own room, though it stand in a
    /// surface landblock (0x23840100, 'Ancient Lighthouse Portal': four cells, and no human fits through their one portal outside), so a walk to it is no surface walk. Null: every indoor cell of a surface landblock is a building's.</param>
    /// <param name="landRefuses">Why the land joins no way on foot for a chain's surface walk (the land graph's components of its two ends, docs/wayfinding.md, "The land graph"), or null when it joins one or cannot say. A walk it refuses is
    /// taken out and the chain searched again (<c>TODO(auto-ground-way-in-land)</c>), as a crossing she does not survive is. Null: no walk is judged by the land.</param>
    /// <param name="creatures">Why a chain's surface walk is refused for the creatures near its route (<see cref="WayInCreatures.JudgeWalk"/>, <c>TODO(auto-ground-way-in-creatures)</c>), or null when none closes it. A walk it
    /// refuses is gone round while a way round exists, and taken as a risk when none does (crossing's rule). Null: no walk is judged by its creatures.</param>
    public static AutoRoute WayIn(IReadOnlyList<MapPortal> portals, uint startCell, Vector3 startPoint, uint arrival, int level, IReadOnlySet<string> quests, IReadOnlySet<uint>? proven = null, TravelRoutes? known = null, Func<uint, bool>? surface = null,
        IReadOnlySet<(uint From, uint To)>? refusedWalks = null, Func<AutoHop, AutoCrossing>? crossing = null, Func<uint, bool>? reachesOutside = null, Func<AutoHop, string?>? landRefuses = null, Func<AutoHop, string?>? creatures = null)
    {
        ArgumentNullException.ThrowIfNull(portals);
        ArgumentNullException.ThrowIfNull(quests);
        bool Passes(MapPortal p) => (p.MinLevel is not { } min || level >= min) && (p.MaxLevel is not { } max || max <= 0 || level <= max) && (p.Quest is null || quests.Contains(p.Quest));
        var entries = portals.Where(p => p.Destination == arrival).ToArray();
        var shut = entries.Where(p => !Passes(p)).Select(p => $"{Hex(p.Guid)} '{p.Name}' in {Hex(p.Cell)}: level {p.MinLevel?.ToString(CultureInfo.InvariantCulture) ?? "-"} to {p.MaxLevel?.ToString(CultureInfo.InvariantCulture) ?? "-"}, quest {p.Quest ?? "none"}").ToArray();
        if (entries.Length == 0)
        {
            return new AutoRoute([], $"TODO(auto-ground-way-in): no placed portal's destination is {Hex(arrival)}", shut);
        }

        // With the dats' rule an indoor cell is on the surface when it is a building's (placed in the landblock's own frame, so the straight line to it is a walk's hint), and a dungeon's cell is not, whatever else its landblock holds.
        // Without it, a landblock with a portal or an arrival in an outdoor cell is a piece of the surface, every cell of it.
        var outdoors = portals.Where(p => Outdoor(p.Cell)).Select(p => p.Cell >> 16).Concat(portals.Where(p => Outdoor(p.Destination)).Select(p => p.Destination >> 16)).ToHashSet();
        var built = new Dictionary<uint, bool>();
        bool OnSurface(uint cell)
        {
            if (Outdoor(cell))
            {
                return true;
            }

            if (reachesOutside is not null && !reachesOutside(cell))
            {
                return false; // a dungeon's own room in a surface landblock: reached through the dungeon, never on foot from the land
            }

            if (surface is null)
            {
                return outdoors.Contains(cell >> 16);
            }

            if (!built.TryGetValue(cell, out var has))
            {
                built[cell] = has = surface(cell);
            }

            return has;
        }

        // A walk inside a dungeon stays in one landblock. In a landblock the travel file has no place in (the town network and the hubs are places), it crosses another dungeon's rooms: a crossing, judged by
        // crossing once a chain takes it. Its straight line counts in the metres as a surface walk's does: creatures stand there too, and a walk the proof must cross is no cheaper underground.
        (double Metres, bool InDungeon, bool Crossing)? Walk(uint fromCell, Vector3 from, MapPortal to, double cap)
        {
            if (OnSurface(fromCell) && OnSurface(to.Cell))
            {
                var metres = Vector2.Distance(Global(fromCell, from), Global(to.Cell, to.Point));
                return metres <= cap ? (metres, false, false) : null;
            }

            // A place's goal (WayTo) is where the walk ends, not a way through another dungeon: the walk to it inside its own dungeon is no crossing, whatever the travel file holds.
            return fromCell >> 16 == to.Cell >> 16 ? (Vector3.Distance(from, to.Point), true, to.Guid != PlaceGoal && known is not null && known.PlaceAt((ushort)(fromCell >> 16)) is null) : null;
        }

        // The crossings judged so far, by the walk's two guids, and the ones she is not judged to survive: no chain takes those.
        var judged = new Dictionary<(uint From, uint To), AutoCrossing>();
        var unsafeWalks = new HashSet<(uint From, uint To)>();
        var refusedLines = new Dictionary<(uint From, uint To), string>();
        var landLines = new List<string>();
        var creatureLines = new Dictionary<(uint From, uint To), string>();
        AutoRoute? risky = null; // the chain with the fewest walks she is not judged to survive, kept while a chain with none is looked for

        // Dijkstra over where a hop puts her. The cost is (portals taken, portals new to the travel file, metres walked), compared in that order for the short chain and metres first for the long one.
        var open = portals.Where(Passes).ToArray();
        var byGuid = portals.ToDictionary(p => p.Guid);
        AutoRoute? Chain(double cap, bool metresFirst)
        {
            (double, double, double) Key((int Hops, int New, double Metres) c) => metresFirst ? (c.Metres, c.Hops, c.New) : (c.Hops, c.New, c.Metres);
            var best = new Dictionary<uint, (int Hops, int New, double Metres)>(); // by the portal's guid: the cheapest way to have taken it
            var came = new Dictionary<uint, (uint? Prev, uint From, Vector3 FromPoint, double Walk, bool InDungeon, bool Crossing)>();
            var queue = new PriorityQueue<MapPortal?, (double, double, double, uint)>();
            queue.Enqueue(null, (0, 0, 0, 0));
            var done = new HashSet<uint>();
            MapPortal? goal = null;
            while (queue.TryDequeue(out var at, out _))
            {
                if (at is not null && !done.Add(at.Guid))
                {
                    continue;
                }

                if (at is not null && at.Destination == arrival)
                {
                    goal = at;
                    break;
                }

                var (cell, point) = at is null ? (startCell, startPoint) : (at.Destination, at.DestinationPoint);
                var cost = at is null ? (Hops: 0, New: 0, Metres: 0.0) : best[at.Guid];
                foreach (var next in open)
                {
                    if (done.Contains(next.Guid) || Walk(cell, point, next, cap) is not { } walk || (refusedWalks is not null && refusedWalks.Contains((at?.Guid ?? 0, next.Guid))) || unsafeWalks.Contains((at?.Guid ?? 0, next.Guid)))
                    {
                        continue;
                    }

                    // The entry itself is new on every chain, so it is not counted.
                    var to = (Hops: cost.Hops + 1, New: cost.New + (next.Destination == arrival || proven is null || proven.Contains(next.Guid) ? 0 : 1), Metres: cost.Metres + walk.Metres);
                    if (!best.TryGetValue(next.Guid, out var had) || Key(to).CompareTo(Key(had)) < 0)
                    {
                        best[next.Guid] = to;
                        came[next.Guid] = (at?.Guid, cell, point, walk.Metres, walk.InDungeon, walk.Crossing);
                        var key = Key(to);
                        queue.Enqueue(next, (key.Item1, key.Item2, key.Item3, next.Guid));
                    }
                }
            }

            if (goal is null)
            {
                return null;
            }

            var hops = new List<AutoHop>();
            for (uint? g = goal.Guid; g is { } guid; g = came[guid].Prev)
            {
                hops.Add(new AutoHop(came[guid].From, byGuid[guid], Math.Round(came[guid].Walk, 1)) { FromPoint = came[guid].FromPoint, FromPortal = came[guid].Prev ?? 0, InDungeon = came[guid].InDungeon });
                if (came[guid].Crossing)
                {
                    hops[^1] = hops[^1] with { Crossing = new AutoCrossing((ushort)(came[guid].From >> 16), null, hops[^1].WalkMetres, false, string.Empty) { Own = came[guid].From >> 16 == arrival >> 16 } };
                }
            }

            hops.Reverse();
            return new AutoRoute(hops, null, shut) { Long = metresFirst };
        }

        // A chain's walks are judged once it takes them. A walk the land joins no way for is a wall: she cannot get through, and the search runs again without it. A walk she is not judged to survive is no wall: the search goes round it
        // while a way round exists, and when every chain has one, the chain with the fewest is the way in and each such walk is a figure on the route (AutoRoute.Risks). Each pass takes out one walk more, so it ends.
        AutoRoute? Judged(double cap, bool metresFirst)
        {
            while (Chain(cap, metresFirst) is { } found)
            {
                var hops = found.Hops.ToList();
                var blocked = false;
                var risks = new List<AutoRisk>();
                for (var i = 0; i < hops.Count && !blocked; i++)
                {
                    var walk = (hops[i].FromPortal, hops[i].Portal.Guid);
                    if (!hops[i].InDungeon && landRefuses?.Invoke(hops[i]) is { } unjoined)
                    {
                        unsafeWalks.Add(walk);
                        landLines.Add($"TODO(auto-ground-way-in-land): the walk of {N(hops[i].WalkMetres)} m (straight) on the surface from {Hex(hops[i].From)} to '{hops[i].Portal.Name}' {Hex(hops[i].Portal.Guid)}: {unjoined}");
                        blocked = true;
                        continue;
                    }

                    if (!hops[i].InDungeon && creatures?.Invoke(hops[i]) is { } deadly)
                    {
                        risks.Add(new AutoRisk("creatures", walk.FromPortal, walk.Guid, deadly));
                        continue;
                    }

                    if (hops[i].Crossing is null)
                    {
                        continue;
                    }

                    if (!judged.TryGetValue(walk, out var verdict))
                    {
                        judged[walk] = verdict = crossing?.Invoke(hops[i]) ?? hops[i].Crossing! with { Why = "no map and no fight numbers were given to judge it" };
                    }

                    hops[i] = hops[i] with { Crossing = verdict };
                    if (verdict.Refused is { } why)
                    {
                        risks.Add(new AutoRisk("crossing", walk.FromPortal, walk.Guid, $"TODO(auto-ground-crossing-pack): the walk of {N(hops[i].WalkMetres)} m (straight) through the dungeon 0x{verdict.Landblock:X4}{(verdict.Dungeon is { } k ? $" ({k})" : string.Empty)} from {Hex(hops[i].From)} to '{hops[i].Portal.Name}' {Hex(hops[i].Portal.Guid)}: {why}"));
                    }
                }

                if (blocked)
                {
                    continue;
                }

                if (risks.Count == 0)
                {
                    return found with { Hops = hops, CrossingsRefused = [.. refusedLines.Values], LandRefused = [.. landLines], CreaturesRefused = [.. creatureLines.Values], CreaturesJudged = creatures is not null };
                }

                // The chain takes a walk she is not judged to survive: it is kept when it takes fewer than the best so far, and the walks are taken out so the search looks for a way round.
                if (risky is null || risks.Count < risky.Risks.Count)
                {
                    risky = found with { Hops = hops, Risks = risks, CreaturesJudged = creatures is not null };
                }

                foreach (var risk in risks)
                {
                    unsafeWalks.Add((risk.FromPortal, risk.ToPortal));
                    (risk.Kind == "crossing" ? refusedLines : creatureLines)[(risk.FromPortal, risk.ToPortal)] = risk.Text;
                }
            }

            return null;
        }

        if (Judged(WayInWalkCapMetres, metresFirst: false) is { } near)
        {
            return near;
        }

        var refusal = $"TODO(auto-ground-way-in): no chain of portals she passes leads from {Hex(startCell)} to {Hex(arrival)} with outdoor walks of at most {N(WayInWalkCapMetres)} m";
        var tried = "none";
        if (known is not null)
        {
            // The row's point to the centimetre. The travel file stores an outdoor row's cell as the landblock alone, so the cell's low word is not compared.
            static bool EndsAt(TravelRun run, MapPortal p) => run.EntryGuid == p.Guid && run.EntryWcid == p.Wcid && run.EntryCell >> 16 == p.Cell >> 16 && Vector3.Distance(run.EntryOrigin, p.Point) <= 0.01f;
            var passed = entries.Where(Passes).ToArray();
            foreach (var ground in known.GroundKeys.Order(StringComparer.Ordinal))
            {
                var routes = known.RoutesFor(ground);
                if (passed.FirstOrDefault(p => routes.Any(r => r.Run is { } run && EndsAt(run, p))) is not { } entry)
                {
                    continue;
                }

                // A route with no leg is the recall to a tie on the ground's portal. The generated profile names that portal only when it can be tied: GroundDraft writes no tie record for a NoRecall portal.
                var tieable = ((entry.Bitmask ?? 0) & GroundDraft.NoRecallBit) == 0;
                var taken = routes.Where(r => r.Run is { } run ? EndsAt(run, entry) && r.Admits(level, entry.MinLevel, entry.MaxLevel is > 0 ? entry.MaxLevel : null) : r.Steps.Count == 0 && tieable).ToArray();
                if (taken.Any(r => r.Run is not null))
                {
                    return new AutoRoute([], null, shut) { Taken = taken, TakenFrom = ground, TakenEntry = entry };
                }
            }

            tried = passed.Length == 0 ? "none" : string.Join(", ", passed.Select(p => Hex(p.Guid)));
        }

        if (Judged(WayInRunCapMetres, metresFirst: true) is { } far)
        {
            return far;
        }

        // Every chain meets a walk she is not judged to survive: the chain with the fewest is the way in, and what she meets is a figure on the route, not a reason to refuse it.
        if (risky is not null)
        {
            var taken = risky.Risks.Select(r => (r.FromPortal, r.ToPortal)).ToHashSet();
            return risky with
            {
                CrossingsRefused = [.. refusedLines.Where(p => !taken.Contains(p.Key)).Select(p => p.Value)],
                LandRefused = [.. landLines],
                CreaturesRefused = [.. creatureLines.Where(p => !taken.Contains(p.Key)).Select(p => p.Value)],
            };
        }

        refusal += $", and none with walks of at most {N(WayInRunCapMetres)} m{(refusedWalks is { Count: > 0 } ? $" outside the {refusedWalks.Count} walk(s) the walk proof refused" : string.Empty)}{(landLines.Count > 0 ? $" and the {landLines.Count} surface walk(s) the land graph joins no way for ({string.Join("; ", landLines)})" : string.Empty)}";
        return new AutoRoute([], known is null
            ? refusal
            : $"{refusal}; and no route of {TravelRoutes.FileName} that her level passes runs to an entry portal she passes ({tried}). TODO(auto-ground-way-in-tie): a route of the file with no leg, the recall to a tie she holds, names no portal, so it is matched to no dungeon, and no walk proves that the tie can be made", shut);
    }

    /// <summary>The guid <see cref="WayTo"/> gives the goal it walks to: no placed object has it.</summary>
    public const uint PlaceGoal = 0xFFFFFFFF;

    /// <summary>
    /// The way to a point that no portal puts her at (a quest's place, docs/session.md section 217.8): <see cref="WayIn"/> to a goal of guid <see cref="PlaceGoal"/> standing at the point, so the chain's last hop is the walk from
    /// the last portal's drop to it. The walk to the goal follows the way-in's rules for a walk between two portals, except that it may end inside a dungeon that is no place of <paramref name="known"/>.
    /// </summary>
    /// <param name="portals">Every placed portal with its gates (<c>MapWorld.Portals</c>).</param>
    /// <param name="startCell">Where she starts.</param>
    /// <param name="startPoint">Its point.</param>
    /// <param name="goalCell">The goal's cell.</param>
    /// <param name="goalPoint">The goal's point.</param>
    /// <param name="name">What the goal is, for the lines.</param>
    /// <param name="level">Her level.</param>
    /// <param name="quests">The quest flags she holds.</param>
    /// <param name="proven">The portals that are already edges of the travel file. Null: none.</param>
    /// <param name="known">The travel file. Null: none.</param>
    /// <param name="surface">As <see cref="WayIn"/>'s.</param>
    /// <param name="refusedWalks">As <see cref="WayIn"/>'s.</param>
    public static AutoRoute WayTo(IReadOnlyList<MapPortal> portals, uint startCell, Vector3 startPoint, uint goalCell, Vector3 goalPoint, string name, int level, IReadOnlySet<string> quests, IReadOnlySet<uint>? proven = null,
        TravelRoutes? known = null, Func<uint, bool>? surface = null, IReadOnlySet<(uint From, uint To)>? refusedWalks = null)
    {
        ArgumentNullException.ThrowIfNull(portals);
        var goal = new MapPortal(PlaceGoal, 0, name, goalCell, goalPoint, PlaceGoal, goalPoint, null, null, null);
        var route = WayIn([.. portals, goal], startCell, startPoint, PlaceGoal, level, quests, proven, known, surface, refusedWalks);
        return route.Refusal is { } refusal ? route with { Refusal = refusal.Replace(Hex(PlaceGoal), $"{Hex(goalCell)} ({name})", StringComparison.Ordinal) } : route;
    }

    /// <summary>
    /// What the way in costs and what is not judged about it, for the ground's <c>.txt</c>: each walk's metres and the landblocks its straight line crosses, whether the entry can be tied, and, for a long chain or a run of the travel file over
    /// <see cref="WayInWalkCapMetres"/>, the note that no danger on the way is judged (<c>TODO(auto-ground-approach)</c>). Notes, not refusals.
    /// </summary>
    public static IReadOnlyList<string> WayInNotes(AutoRoute route)
    {
        ArgumentNullException.ThrowIfNull(route);
        var notes = new List<string>();
        var (run, inside, n) = (0.0, 0.0, 0);
        var crossed = new List<uint>();
        var dungeons = new List<uint>();
        foreach (var hop in route.Hops)
        {
            n++;
            if (hop.InDungeon)
            {
                inside += hop.WalkMetres;
                if (!dungeons.Contains(hop.From >> 16))
                {
                    dungeons.Add(hop.From >> 16);
                }

                notes.Add(hop.Crossing is { } c
                    ? $"{(c.Judged ? string.Empty : "TODO(auto-ground-approach-dungeon): ")}way in, walk {n}: {N(hop.WalkMetres)} m (straight) through {(c.Own ? "the dungeon's own rooms, entered by another of its portals" : "another dungeon")}, landblock 0x{c.Landblock:X4}{(c.Dungeon is { } k ? $" (map {k})" : string.Empty)}, to '{hop.Portal.Name}' {Hex(hop.Portal.Guid)}: {(c.Judged ? "judged by the ranking's rules (SpotRanking.Crossing)" : "not judged")}: {c.Why}"
                    : $"way in, walk {n}: {N(hop.WalkMetres)} m (straight) inside the dungeon landblock 0x{hop.From >> 16:X4} to '{hop.Portal.Name}' {Hex(hop.Portal.Guid)}");
                continue;
            }

            // The landblocks under the straight line, one point a cell's side: a hint, as the metres are. The walk itself is planned on the dats.
            var (a, b) = (Global(hop.From, hop.FromPoint), Global(hop.Portal.Cell, hop.Portal.Point));
            var over = new List<uint>();
            var steps = Math.Max(1, (int)Math.Ceiling(Vector2.Distance(a, b) / CellMetres));
            for (var i = 0; i <= steps; i++)
            {
                var at = Vector2.Lerp(a, b, (float)i / steps);
                var landblock = ((uint)Math.Clamp((int)MathF.Floor(at.X / 192f), 0, 255) << 8) | (uint)Math.Clamp((int)MathF.Floor(at.Y / 192f), 0, 255);
                if (!over.Contains(landblock))
                {
                    over.Add(landblock);
                }
            }

            run += hop.WalkMetres;
            crossed.AddRange(over.Where(l => !crossed.Contains(l)));
            notes.Add($"way in, walk {n}: {N(hop.WalkMetres)} m (straight) on the surface to '{hop.Portal.Name}' {Hex(hop.Portal.Guid)}, over the landblock(s) {string.Join(", ", over.Select(l => $"0x{l:X4}"))}");
        }

        notes.AddRange(route.CrossingsRefused.Select(r => $"{r}; the way in goes round it"));
        notes.AddRange(route.LandRefused.Select(r => $"{r}; the way in goes round it"));
        notes.AddRange(route.CreaturesRefused.Select(r => $"{r}; the way in goes round it"));
        notes.AddRange(route.Risks.Select(r => $"way in risk: {r.Text}; no chain goes round it, so the way in takes it: her chance of dying is a figure on the route, not a reason to refuse it"));
        if (route.Crossings.Count > 0)
        {
            notes.Add($"the way in is reached through {route.Crossings.Select(c => c.Landblock).Distinct().Count()} other dungeon(s) ({string.Join(", ", route.Crossings.Select(c => $"0x{c.Landblock:X4}").Distinct())}): the profile's reached_through says so: a ground for questing, not one to pick for levelling by default. Nothing reads the field yet");
        }

        foreach (var taken in route.Taken.Where(r => r.Run is not null))
        {
            run = Math.Max(run, taken.Run!.Metres);
            notes.Add($"way in, route '{taken.Key}' of {TravelRoutes.FileName}: its run is {N(taken.Run.Metres)} m (straight, the file's run.metres)");
        }

        if (route.Entry is { } entry)
        {
            var bits = entry.Bitmask is { } b ? $"PortalBitmask 0x{b:X} (PropertyInt 111)" : "no PortalBitmask row (PropertyInt 111: ACE reads Unrestricted, 0x01, Portal_Properties.cs:10 @95ef426d)";
            var tieable = ((entry.Bitmask ?? 0) & GroundDraft.NoRecallBit) == 0;
            notes.Add(tieable
                ? $"the entry {Hex(entry.Guid)} '{entry.Name}' can be tied: {bits}, no NoRecall bit (0x20). ACE refuses a tie on Portal.NoTie, which is NoRecall (Portal_Properties.cs:14-16; WorldObject_Magic.cs HandleCastSpell_PortalLink), and a recall on Portal.NoRecall (HandleCastSpell_PortalRecall), each after the portal's own use requirements. With Primary Portal Tie and Primary Portal Recall in her book the rung change ties it on the first run and recalls to it after (RungRoute)"
                : $"the entry {Hex(entry.Guid)} '{entry.Name}' cannot be tied: {bits}, which carries NoRecall (0x20): ACE's Portal.NoTie (Portal_Properties.cs:14-16; WorldObject_Magic.cs HandleCastSpell_PortalLink refuses the tie, HandleCastSpell_PortalRecall the recall). Every trip is the whole way in");
        }

        if (route.Long || route.Taken.Any(r => r.Run is { Metres: > WayInWalkCapMetres }))
        {
            notes.Add($"TODO(auto-ground-approach): the way in runs {N(Math.Round(run, 1))} m on the surface{(crossed.Count > 0 ? $" over {crossed.Count} landblock(s) ({string.Join(", ", crossed.Select(l => $"0x{l:X4}"))})" : string.Empty)}"
                + (inside > 0 ? $" and {N(Math.Round(inside, 1))} m inside the dungeon landblock(s) {string.Join(", ", dungeons.Select(l => $"0x{l:X4}"))}" : string.Empty)
                + (route.CreaturesJudged
                    ? ". The outdoor creatures near each surface walk's route were judged by the rating (WayInCreatures: the way-in creatures lines), and the walk proof judges the body's path against the closed discs; the hand profiles' approach section (the crossing's cost) is not derived"
                    : ". The creatures on that way are not judged: the hand profiles' approach section (the crossing's cost) is not derived, and the walk proof meets no creature"));
        }

        return notes;
    }

    /// <summary>One section's difference between a hand profile and a generated one.</summary>
    /// <param name="Section">The top-level field.</param>
    /// <param name="Verdict">same, differs, hand-only or generated-only.</param>
    /// <param name="Detail">What differs, in a line.</param>
    public sealed record SectionDiff(string Section, string Verdict, string Detail);

    /// <summary>
    /// Compares a hand profile with a generated one, section by section. Numbers are compared to four decimals, the no-go cells, the storeys' cells and the respawn rows as sets (their order and a range's spelling carry
    /// nothing); the tour's order counts. <c>sources</c> is left out: its text is the derivation's own.
    /// </summary>
    public static IReadOnlyList<SectionDiff> Diff(string handJson, string generatedJson)
    {
        var hand = Rounded(JsonNode.Parse(handJson))!.AsObject();
        var made = Rounded(JsonNode.Parse(generatedJson))!.AsObject();
        var diffs = new List<SectionDiff>();
        foreach (var section in hand.Select(p => p.Key).Union(made.Select(p => p.Key)).Where(s => s != "sources").Order(StringComparer.Ordinal))
        {
            var (h, m) = (hand[section], made[section]);
            if (!hand.ContainsKey(section))
            {
                diffs.Add(new SectionDiff(section, "generated-only", Short(m)));
            }
            else if (!made.ContainsKey(section))
            {
                diffs.Add(new SectionDiff(section, "hand-only", Short(h)));
            }
            else if (JsonNode.DeepEquals(h, m))
            {
                diffs.Add(new SectionDiff(section, "same", string.Empty));
            }
            else
            {
                var detail = Describe(section, h, m);
                var sameSet = detail == "the source text only" || (section is "no_go" or "storeys" or "respawn" && !detail.Contains("hand-only", StringComparison.Ordinal) && !detail.Contains("hand ", StringComparison.Ordinal));
                diffs.Add(new SectionDiff(section, sameSet ? "same" : "differs", detail));
            }
        }

        return diffs;
    }

    private static JsonNode? Rounded(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject o:
                foreach (var (k, v) in o.ToArray())
                {
                    o[k] = Rounded(v?.DeepClone());
                }

                return o;
            case JsonArray a:
                for (var i = 0; i < a.Count; i++)
                {
                    a[i] = Rounded(a[i]?.DeepClone());
                }

                return a;
            case JsonValue v when v.GetValueKind() == JsonValueKind.Number:
                return JsonValue.Create(Math.Round(v.GetValue<double>(), 4));
            default:
                return node;
        }
    }

    private static string Short(JsonNode? n)
    {
        var text = n?.ToJsonString() ?? "null";
        return text.Length <= 160 ? text : text[..160] + "...";
    }

    private static IEnumerable<uint> CellsOf(JsonNode? n)
    {
        foreach (var e in n as JsonArray ?? [])
        {
            if (e is JsonValue v && v.TryGetValue<string>(out var s))
            {
                var parts = s.Split('-');
                var from = Convert.ToUInt32(parts[0], 16);
                var to = parts.Length == 2 ? Convert.ToUInt32(parts[1], 16) : from;
                for (var c = from; c <= to; c++)
                {
                    yield return c;
                }
            }
        }
    }

    private static string SetDiff<T>(IEnumerable<T> hand, IEnumerable<T> made, Func<T, string> show, string what)
    {
        var (h, m) = (hand.ToHashSet(), made.ToHashSet());
        var handOnly = h.Except(m).ToArray();
        var madeOnly = m.Except(h).ToArray();
        if (handOnly.Length == 0 && madeOnly.Length == 0)
        {
            return $"the same {h.Count} {what}, in another order or spelling";
        }

        static string Some(IEnumerable<string> items) => string.Join(", ", items.Take(8));
        return $"{h.Intersect(m).Count()} {what} shared; {handOnly.Length} hand-only{(handOnly.Length > 0 ? " (" + Some(handOnly.Select(show)) + ")" : string.Empty)}; {madeOnly.Length} generated-only{(madeOnly.Length > 0 ? " (" + Some(madeOnly.Select(show)) + ")" : string.Empty)}";
    }

    private static string Describe(string section, JsonNode? h, JsonNode? m)
    {
        switch (section)
        {
            case "no_go":
            case "tour":
                return SetDiff(CellsOf(h), CellsOf(m), Hex, "cells") + (section == "tour" ? $"; hand {(h as JsonArray)?.Count} stops, generated {(m as JsonArray)?.Count}" : string.Empty);
            case "storeys":
                return SetDiff((h as JsonArray ?? []).SelectMany(s => CellsOf(s!["cells"])), (m as JsonArray ?? []).SelectMany(s => CellsOf(s!["cells"])), Hex, "cells") + ((h as JsonArray)?.Count == (m as JsonArray)?.Count ? string.Empty : $"; hand {(h as JsonArray)?.Count} storeys, generated {(m as JsonArray)?.Count}");
            case "targets":
            {
                static string Key(JsonNode? t) => $"{t!["wcid"]} {t["name"]?.GetValue<string>()}: {t["role"]?.GetValue<string>()}";
                var keys = SetDiff((h as JsonArray ?? []).Select(Key), (m as JsonArray ?? []).Select(Key), s => s, "kinds with their roles");
                // Field by field over the kinds both hold: which fields only one side writes, and which both write with another value.
                var byWcid = (m as JsonArray ?? []).ToDictionary(t => t!["wcid"]!.GetValue<double>(), t => t!.AsObject());
                var (handOnly, madeOnly, other) = (new SortedSet<string>(StringComparer.Ordinal), new SortedSet<string>(StringComparer.Ordinal), new SortedSet<string>(StringComparer.Ordinal));
                foreach (var ht in (h as JsonArray ?? []).Select(t => t!.AsObject()).Where(t => byWcid.ContainsKey(t["wcid"]!.GetValue<double>())))
                {
                    var mt = byWcid[ht["wcid"]!.GetValue<double>()];
                    foreach (var field in ht.Select(p => p.Key).Union(mt.Select(p => p.Key)).Where(k => k != "attack_source"))
                    {
                        _ = !mt.ContainsKey(field) ? handOnly.Add(field) : !ht.ContainsKey(field) ? madeOnly.Add(field) : !JsonNode.DeepEquals(ht[field], mt[field]) && other.Add(field);
                    }
                }

                return $"{keys}; fields hand-only: {string.Join(", ", handOnly)}; generated-only: {string.Join(", ", madeOnly)}; another value: {string.Join(", ", other)}";
            }

            case "respawn":
            {
                static string G(JsonNode? g) => $"{g!["guid"]?.GetValue<string>()} delay {g["delay_s"]} tick {g["tick_s"]}";
                static string S(JsonNode? s) => $"{s!["generator"]?.GetValue<string>()} {s["cell"]?.GetValue<string>()} {s["wcid"]}";
                return "generators: " + SetDiff((h?["generators"] as JsonArray ?? []).Select(G), (m?["generators"] as JsonArray ?? []).Select(G), s => s, "generators")
                    + "; slots: " + SetDiff((h?["slots"] as JsonArray ?? []).Select(S), (m?["slots"] as JsonArray ?? []).Select(S), s => s, "slots");
            }

            case "avoid_regions":
            case "hold_spots":
            case "jumps":
                return $"hand {Short(h)} | generated {Short(m)}";
            default:
                if (h is JsonObject ho && m is JsonObject mo)
                {
                    var fields = ho.Select(p => p.Key).Union(mo.Select(p => p.Key)).Where(k => k != "source" && !JsonNode.DeepEquals(ho[k], mo[k])).ToArray();
                    return fields.Length == 0
                        ? "the source text only"
                        : string.Join("; ", fields.Select(k => $"{k}: hand {Short(ho[k])} | generated {Short(mo[k])}"));
                }

                return $"hand {Short(h)} | generated {Short(m)}";
        }
    }
}
