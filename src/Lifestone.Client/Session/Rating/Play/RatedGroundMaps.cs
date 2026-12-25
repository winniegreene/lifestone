using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using System.Text;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.World.Cells;

namespace Lifestone.Client.Session.Rating;

/// <summary>Where the rating in play keeps its files. This library reads and writes no file: a host gives the folder (the game: its user data and the steer folder).</summary>
public interface IRatingStore
{
    /// <summary>The text kept under <paramref name="name"/>, or null when there is none.</summary>
    string? Read(string name);

    /// <summary>Keeps <paramref name="text"/> under <paramref name="name"/>, in place of what was there.</summary>
    void Write(string name, string text);
}

/// <summary>A ground's map for the ground rating, or why there is none.</summary>
/// <param name="Map">The map with its spot facts, or null.</param>
/// <param name="Line">What happened, for the log: read from the user data, built with its time, or the named reason for none.</param>
/// <param name="Built">True when this call built it from the dats.</param>
/// <param name="Milliseconds">The build's or the read's time, 0 when untimed.</param>
public sealed record GroundMapRead(DungeonMap? Map, string Line, bool Built, double Milliseconds);

/// <summary>
/// The dungeon maps the ground rating reads in play (docs/rating.md, "In play"): one a dungeon ground the game knows, built by the converter's own code (<see cref="DungeonMapBuilder"/>, <see cref="SpotFacts"/>,
/// <see cref="DatSpotWorld"/>) from the player's dats and the ground's profile, and kept in the store the host gives (the app's user data). No world SQL and no file of the repository's cache is read.
/// One call at a time; made for the thinking thread, never the game's.
/// </summary>
/// <param name="dats">The player's dats.</param>
/// <param name="store">Where the maps are kept, or null to keep none.</param>
/// <param name="clock">Times a build for its log line; null leaves it untimed.</param>
public sealed class RatedGroundMaps(DatSet dats, IRatingStore? store, TimeProvider? clock = null)
{
    /// <summary>A profile's slot names its cell alone, so the map stands the slot at its room's middle (<c>RoomGraph.RoomFrame</c>); the offline maps read each slot's own point from the world SQL.</summary>
    public const string SlotPointTodo = "TODO(rating-map-slot-points): a profile's slot names its cell alone; each slot stands at its room's middle";

    /// <summary>A profile places no doors, levers or pressure plates, so the map's ways are the room graph's alone.</summary>
    public const string ObjectsTodo = "TODO(rating-map-objects): a profile places no doors, levers or plates; the map's ways are the room graph's";

    public const string OutdoorTodo = "outdoor circuit: the rating uses the stops and expected encounter yield";

    /// <summary>True for a ground with no dungeon map to rate: an outdoor ground, or one whose arrival is not in a room.</summary>
    public static bool Unmapped(HuntingGround ground)
    {
        ArgumentNullException.ThrowIfNull(ground);
        return ground.Outdoor is not null || !DungeonSplit.IsRoom(ground.Arrival.Cell);
    }

    public const string NoSlotsTodo = "TODO(rating-map-no-slots): the profile lists no generator slot, so the map would hold no creature";

    private readonly object _gate = new();
    private readonly ConcurrentDictionary<string, GroundMapRead> _known = new(StringComparer.Ordinal);
    private PhysicsGeometryLibrary? _geometry;
    private CellStructureLibrary? _structures;
    private DatAnimationSource? _animations;
    private LandblockCollisionBuilder? _collision;

    /// <summary>What a ground's map is made from, as one text: a change to any of it is another file.</summary>
    public static string KeyText(HuntingGround ground, string datsKey)
    {
        ArgumentNullException.ThrowIfNull(ground);
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"map-version {DungeonMapJson.Version}; dats {datsKey}; {ground.Key}; arrival {ground.Arrival.Cell:X8} {ground.Arrival.Origin}; ");
        text.Append(CultureInfo.InvariantCulture, $"entry {ground.Entry?.Guid:X8} {ground.Entry?.MinLevel} {ground.Entry?.MaxLevel}; exit {ground.Exit?.Cell:X8} {ground.Exit?.Origin}; ");
        foreach (var g in ground.Respawn.Generators)
        {
            text.Append(CultureInfo.InvariantCulture, $"g {g.Guid:X8} {g.Cell:X8} {g.DelaySeconds} {g.TickSeconds}; ");
        }

        foreach (var s in ground.Respawn.Slots)
        {
            text.Append(CultureInfo.InvariantCulture, $"s {s.Generator:X8} {s.Cell:X8} {s.Wcid}; ");
        }

        if (ground.ProfileVersion is { } version)
        {
            text.Append(version);
        }

        return text.ToString();
    }

    /// <summary>The name a ground's map is kept under.</summary>
    public string FileOf(HuntingGround ground) => ground.Key + "-" + GeneratedGrounds.Sha256(KeyText(ground, dats.Iterations.CacheKey))[..16].ToLowerInvariant() + ".json";

    /// <summary>The ground's map: this run's, the folder's, or built now.</summary>
    public GroundMapRead For(HuntingGround ground)
    {
        ArgumentNullException.ThrowIfNull(ground);
        // An outfit evaluation on the navigation worker must not queue
        // behind the background build of a different dungeon. Only builders
        // share the mutable geometry libraries.
        var key = ground.ProfileVersion ?? ground.Key;
        if (!_known.TryGetValue(key, out var known))
        {
            lock (_gate)
            {
                if (!_known.TryGetValue(key, out known))
                {
                    return _known[key] = Make(ground);
                }
            }
        }

        return known with { Built = false, Milliseconds = 0, Line = known.Map is null ? known.Line : $"{ground.Key}: the map of this run" };
    }

    private GroundMapRead Make(HuntingGround ground)
    {
        if (Unmapped(ground))
        {
            return new GroundMapRead(null, $"{ground.Key}: no map: {OutdoorTodo}", false, 0);
        }

        if (ground.Respawn.Slots.Count == 0)
        {
            return new GroundMapRead(null, $"{ground.Key}: no map: {NoSlotsTodo}", false, 0);
        }

        var started = clock?.GetTimestamp();
        double Took() => started is { } s ? clock!.GetElapsedTime(s).TotalMilliseconds : 0;
        var file = FileOf(ground);
        if (store?.Read(file) is { } text)
        {
            try
            {
                var kept = DungeonMapJson.FromJson(text);
                return new GroundMapRead(kept, string.Create(CultureInfo.InvariantCulture, $"{ground.Key}: the map read from the user data in {Took():0} ms ({file})"), false, Took());
            }
            catch (Exception e) when (e is InvalidDataException or System.Text.Json.JsonException)
            {
                // a file cut short or of another version: built again below, and written over
            }
        }

        try
        {
            var map = Build(ground);
            store?.Write(file, DungeonMapJson.ToJson(map));

            var ms = Took();
            return new GroundMapRead(map, string.Create(CultureInfo.InvariantCulture, $"{ground.Key}: the map built from the dats in {ms:0} ms: {map.Rooms.Count} rooms, {map.Slots.Count} slots, {map.Candidates.Count} places{(store is null ? string.Empty : "; kept as " + file)}"), true, ms);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or InvalidDataException or IOException)
        {
            return new GroundMapRead(null, $"{ground.Key}: no map: TODO(rating-map-build): {e.GetType().Name}: {e.Message}", false, Took());
        }
    }

    /// <summary>The map of a dungeon ground from the dats and the profile alone, with its spot facts.</summary>
    public DungeonMap Build(HuntingGround ground)
    {
        ArgumentNullException.ThrowIfNull(ground);
        var landblock = (ushort)(ground.Arrival.Cell >> 16);
        var geometry = _geometry ??= new PhysicsGeometryLibrary(dats);
        var structures = _structures ??= new CellStructureLibrary(dats);
        var animations = _animations ??= new DatAnimationSource(dats);
        var collision = _collision ??= new LandblockCollisionBuilder(dats, geometry, structures);
        var player = DatSpotWorld.PlayerBody(dats, geometry) ?? throw new InvalidOperationException("TODO(maps-no-setup): the human Setup does not load");
        var bolt = DatSpotWorld.WidestBolt(dats, geometry) ?? throw new InvalidOperationException("TODO(maps-no-setup): no bolt's Setup loads");
        var world = new DatSpotWorld(dats, geometry, animations, structures, c => collision.Build(c), player, bolt)
        {
            ArrivalPoints = new Dictionary<uint, IReadOnlyList<Vector3>> { [ground.Arrival.Cell] = [ground.Arrival.Origin] },
        };
        var graph = world.GraphOf(landblock);
        var cells = DungeonMapBuilder.Reached(graph, ground.Arrival.Cell, world.DropsOf(landblock));
        var entry = new MapPortal(ground.Entry?.Guid ?? 0, ground.Entry?.Wcid ?? 0, ground.Name, ground.Entry?.Cell ?? 0, ground.Entry?.Origin ?? default, ground.Arrival.Cell, ground.Arrival.Origin, ground.Entry?.MinLevel, ground.Entry?.MaxLevel, null);
        MapPortal[] exits = ground.Exit is { Kind: GroundExitKind.Portal, Origin: { } exitAt } exit
            ? [new MapPortal(0, exit.Wcid, "exit", exit.Cell, exitAt, exit.Destination, default, null, null, null)]
            : [];
        var plan = new DungeonPlan(ground.Key, ground.Name, [new DungeonPartPlan(landblock, ground.Arrival.Cell, cells, [entry])], [entry], exits, []);

        Vector3 Middle(uint cell) => graph.RoomFrame(cell)?.Origin ?? default;
        var generators = ground.Respawn.Generators.Select(g => new DraftGenerator(g.Guid, 0, g.Cell, g.DelaySeconds, g.TickSeconds) { Point = Middle(g.Cell) }).ToArray();
        var slots = ground.Respawn.Slots.Select(s => new DraftSlot(s.Generator, 0, s.Cell, s.Wcid) { Point = graph.RoomFrame(s.Cell)?.Origin }).ToArray();
        var creatures = slots.Select(s => s.Wcid).Distinct().Order()
            .Select(w => new DraftCreature(w, Bestiary.Find(w)?.Identity.Name ?? "(no name)", Bestiary.Find(w)?.Identity.Level)).ToArray();
        var draft = new DraftWorld(generators, slots, creatures, [], null, []);
        var map = DungeonMapBuilder.Build(plan, world.GraphOf, (_, _) => draft, null, world.StandOf, null, world.DropsOf, world.BodyCellOf, null, world.WalksOf);
        map = map with { Notes = [.. map.Notes, SlotPointTodo, ObjectsTodo] };
        return SpotFacts.With(map, world);
    }
}
