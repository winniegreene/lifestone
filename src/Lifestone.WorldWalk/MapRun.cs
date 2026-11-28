using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.Versioning;
using System.Text.Json;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics.Objects;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;

namespace Lifestone.WorldWalk;

/// <summary>
/// The dungeon maps (M7 head start, docs/dungeon-maps.md): every dungeon of the world as one file the bot can read. Three phases: the rooms each portal destination reaches, landblock by landblock on the walking
/// threads; the split into dungeons (<see cref="DungeonSplit"/>); then each dungeon's map (<see cref="DungeonMapBuilder.Build"/>), written as <c>&lt;key&gt;.json</c> in the run's folder and recorded by key, so a stopped
/// run resumes. <c>index.json</c>, the catalogue, is written from the record at the end. Rooms are joined at the buildings' doorway lean, as the rooms verb joins them.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class MapRun
{
    public static int Run(WorldWalkOptions options, RunStore store, MachineLimits limits, WalkContext context)
    {
        if (options.WorldSql is null)
        {
            store.Note("maps needs --world-sql=ZIP");
            return 2;
        }

        var clock = Stopwatch.StartNew();
        MapWorld world;
        using (var zip = File.OpenRead(options.WorldSql))
        {
            world = MapWorld.Read(zip, Path.GetFileName(options.WorldSql));
        }

        var only = options.Landblocks?.Select(Census.IdOf).ToHashSet(StringComparer.Ordinal);
        bool Wanted(uint cell) => only is null || only.Contains(((cell >> 16) & 0xFFFF).ToString("X4", CultureInfo.InvariantCulture));
        var portals = world.Portals.Where(p => !DungeonSplit.IsRoom(p.Destination) || Wanted(p.Destination)).ToArray();
        var summoned = world.Summoned.Where(p => DungeonSplit.IsRoom(p.Destination) && Wanted(p.Destination)).ToArray();
        var placedCells = portals.Select(p => p.Destination).Where(DungeonSplit.IsRoom).ToHashSet();
        var byLandblock = portals.Concat(summoned).Select(p => p.Destination).Where(DungeonSplit.IsRoom).Distinct().GroupBy(c => (ushort)(c >> 16)).OrderBy(g => g.Key).ToArray();
        // Where each destination puts a body (RoomDrops.Arrival): the row's cell need not hold the point's floor.
        var arrivalPoints = portals.Concat(summoned).Where(p => DungeonSplit.IsRoom(p.Destination)).GroupBy(p => p.Destination).ToDictionary(g => g.Key, g => (IReadOnlyList<Vector3>)[.. g.Select(p => p.DestinationPoint).Distinct()]);
        store.Note(string.Create(CultureInfo.InvariantCulture, $"maps: world SQL {world.Source} read in {clock.Elapsed.TotalSeconds:F0} s: {world.Portals.Count} placed portals, {world.Summoned.Count} placed nowhere that a weenie links ({summoned.Length} into a room), {byLandblock.Length} landblocks with a destination in a room"));

        // Her body and the bolt the lines are swept with (phase A's walker and phase C's facts read them). The bolt lines are swept with the widest bolt the fight casts (WarSpellData.BoltLineIds, each spell's projectile Setup times its scale), so a line clear for it is clear for every bolt.
        var bolt = DatSpotWorld.WidestBolt(context.Dats, context.Geometry);
        var player = DatSpotWorld.PlayerBody(context.Dats, context.Geometry);
        if (player is null || bolt is null)
        {
            store.Note("maps: TODO(maps-no-setup): the human Setup or every bolt's Setup does not load; the spot facts are left out");
        }
        else
        {
            store.Note(string.Create(CultureInfo.InvariantCulture, $"maps: bolt lines swept at radius {bolt.Value.Sphere.Radius:0.###} m (the widest of the fight's bolt lines)"));
        }

        // Phase A: the rooms each destination reaches, landblock by landblock (each landblock's destinations in id order, as the split takes them).
        var reach = new ConcurrentDictionary<uint, IReadOnlySet<uint>>();
        var (pitDirections, pitUnlanded, pitTrials, pitJumps) = (0, 0, 0, 0);
        var pitMisses = new ConcurrentDictionary<JumpTrialOutcome, int>();
        var pitLines = new ConcurrentBag<string>();
        RunThreads(options.Threads, limits, byLandblock.Length, i =>
        {
            var group = byLandblock[i];
            try
            {
                var host = new DatSpotWorld(context.Dats, context.Geometry, context.Animations, context.Structures, coord => context.Store.Get(coord), player ?? default, bolt ?? default) { ArrivalPoints = arrivalPoints, Clock = TimeProvider.System };
                var graph = host.GraphOf(group.Key);
                Interlocked.Add(ref pitDirections, host.PitDirections);
                Interlocked.Add(ref pitUnlanded, host.PitDirectionsUnlanded);
                Interlocked.Add(ref pitTrials, host.PitTrials);
                Interlocked.Add(ref pitJumps, graph.Jumps.Count);
                foreach (var (outcome, count) in host.PitMisses)
                {
                    pitMisses.AddOrUpdate(outcome, count, (_, had) => had + count);
                }

                foreach (var line in host.PitLines)
                {
                    pitLines.Add(line);
                }

                var drops = host.DropsOf(group.Key);
                var covered = new HashSet<uint>();
                foreach (var cell in group.OrderBy(c => placedCells.Contains(c) ? 0 : 1).ThenBy(c => c)) // the placed portals' destinations first, as the split takes them
                {
                    if (covered.Contains(cell))
                    {
                        continue;
                    }

                    var reached = DungeonMapBuilder.Reached(graph, cell, drops);
                    reach[cell] = reached;
                    covered.UnionWith(reached);
                }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                store.Note($"maps: landblock {group.Key:X4} threw {e.GetType().Name} while its rooms were reached: {e.Message}; its destinations stand alone");
            }
        });

        store.Note(string.Create(CultureInfo.InvariantCulture, $"maps: pits measured by the runner's jump: {pitDirections} directions, {pitUnlanded} with no landing ({string.Join(", ", pitMisses.OrderBy(m => m.Key).Select(m => $"{m.Key} {m.Value}"))}); {pitJumps} pits kept as jumps; {pitTrials} jumps tried, at {clock.Elapsed.TotalMinutes:F1} min"));
        File.WriteAllLines(Path.Combine(store.Folder, "pits.tsv"), ["pit	from	to	gap_m	square	outcome	shortest_landing_m	run_up_m	runs", .. pitLines.Order(StringComparer.Ordinal)]); // every measured jump direction
        var plans = DungeonSplit.Split(portals, cell => reach.TryGetValue(cell, out var reached) ? reached : new HashSet<uint> { cell }, summoned);
        store.Note(string.Create(CultureInfo.InvariantCulture, $"maps: {plans.Count} dungeons ({plans.Count(p => p.Parts.Count > 1)} of more than one part) at {clock.Elapsed.TotalMinutes:F1} min"));

        // Phase C: each dungeon's map, with its spot facts.
        var failures = 0;
        var (waysTried, waysStopped, waysUnsure, waysNotPlaced, waysClosed, dungeonsClosed) = (0, 0, 0, 0, 0, 0);
        var (jumpTargets, jumpsTried, jumpsLanded, jumpMs, jumpWays) = (0, 0, 0, 0L, 0);
        var closedLines = new ConcurrentBag<string>();
        var wayLines = new ConcurrentBag<string>();
        var kinds = new ConcurrentDictionary<uint, byte>();
        RunThreads(options.Threads, limits, plans.Count, i =>
        {
            var plan = plans[i];
            if (store.IsDone(plan.Key))
            {
                // A resumed run: the written map's creature kinds still go in the list.
                var written = Path.Combine(store.Folder, plan.Key + ".json");
                if (File.Exists(written))
                {
                    using var read = File.OpenRead(written);
                    foreach (var slot in DungeonMapJson.Read(read).Slots)
                    {
                        kinds.TryAdd(slot.Wcid, 0);
                    }
                }

                return;
            }

            var start = Stopwatch.GetTimestamp();
            try
            {
                var host = new DatSpotWorld(context.Dats, context.Geometry, context.Animations, context.Structures, coord => context.Store.Get(coord), player ?? default, bolt ?? default) { ArrivalPoints = arrivalPoints, Clock = TimeProvider.System };
                var map = DungeonMapBuilder.Build(plan, host.GraphOf, world.Draft, world.Source, host.StandOf, world.ObjectsIn, host.DropsOf, host.BodyCellOf, host.PlatesOf, host.WalksOf);
                Interlocked.Add(ref waysTried, host.WaysTried);
                Interlocked.Add(ref waysStopped, host.WaysStopped);
                Interlocked.Add(ref waysUnsure, host.WaysUnsure);
                Interlocked.Add(ref waysNotPlaced, host.WaysNotPlaced);
                Interlocked.Add(ref jumpTargets, host.JumpTargets);
                Interlocked.Add(ref jumpsTried, host.JumpsTried);
                Interlocked.Add(ref jumpsLanded, host.JumpsLanded);
                Interlocked.Add(ref jumpMs, host.JumpSearchMilliseconds);
                Interlocked.Add(ref jumpWays, map.Ways.Count(w => w.Kind is MapWayLegs.RunningJumpKind or MapWayLegs.StandingJumpKind));
                foreach (var line in host.WayLines)
                {
                    wayLines.Add(plan.Key + "\t" + line);
                }

                var walled = map.Closed.Where(c => c.Cause == RoomWayCheck.Cause).ToArray();
                Interlocked.Add(ref waysClosed, walled.Length);
                Interlocked.Add(ref dungeonsClosed, walled.Length > 0 ? 1 : 0);
                foreach (var c in walled)
                {
                    closedLines.Add(string.Create(CultureInfo.InvariantCulture, $"{plan.Key}\t0x{c.From:X8}\t0x{c.To:X8}\t{c.Centre?.X:0.00}\t{c.Centre?.Y:0.00}\t{c.Centre?.Z:0.00}"));
                }

                if (player is not null && bolt is not null)
                {
                    map = SpotFacts.With(map, host);
                }
                using (var file = File.Create(Path.Combine(store.Folder, plan.Key + ".json")))
                {
                    DungeonMapJson.Write(map, file);
                }

                if (map.Slots.Count > 0)
                {
                    File.WriteAllText(Path.Combine(store.Folder, plan.Key + ".svg"), DungeonMapPicture.Svg(map)); // the picture, for a dungeon with spawns
                }

                foreach (var slot in map.Slots)
                {
                    kinds.TryAdd(slot.Wcid, 0);
                }

                store.Record(plan.Key, Summary(map), new { id = plan.Key, ms = Math.Round(Stopwatch.GetElapsedTime(start).TotalMilliseconds, 1) });
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Interlocked.Increment(ref failures);
                store.Record(plan.Key, new { id = plan.Key, error = e.GetType().Name, message = e.Message }, new { id = plan.Key });
                store.Note($"{plan.Key} threw {e.GetType().Name}: {e.Message}");
            }
        });

        // The ways the maps close (RoomWayCheck: a body is stopped on them both ways), and every way the stepped body was stopped on, by dungeon. A resumed run lists only the dungeons it built itself.
        File.WriteAllLines(Path.Combine(store.Folder, "ways-closed.tsv"), ["dungeon\tfrom\tto\tstart_x\tstart_y\tstart_z", .. closedLines.Order(StringComparer.Ordinal)]);
        File.WriteAllLines(Path.Combine(store.Folder, "ways-stopped.tsv"), ["dungeon\tanswer\tkind\tfrom\tto\tstopped_x\tstopped_y\tstopped_z", .. wayLines.Order(StringComparer.Ordinal)]);
        store.Note(string.Create(CultureInfo.InvariantCulture, $"maps: ways walked by a body: {waysTried}; {waysClosed} closed by the collision in {dungeonsClosed} dungeons (stopped both ways); {waysStopped - waysClosed} stopped one way only and {waysUnsure} where a body-wide sweep passes, left open; {waysNotPlaced} with no body placed before them, left open"));
        store.Note(string.Create(CultureInfo.InvariantCulture, $"maps: jumps up and across (DatSpotWorld.JumpsFrom, the reach body Run {DatSpotWorld.ReachBodyRunSkill} and Jump {DatSpotWorld.ReachBodyJumpSkill}): {jumpTargets} targets, {jumpsTried} jumps proved, {jumpsLanded} landed; {jumpWays} ways in the maps; {jumpMs / 1000.0:F1} s of the threads' time"));
        WriteIndex(store.Folder);
        File.WriteAllLines(Path.Combine(store.Folder, "wcids.txt"), kinds.Keys.Order().Select(w => w.ToString(CultureInfo.InvariantCulture))); // fight-sim kills --wcid-list
        store.Note(string.Create(CultureInfo.InvariantCulture, $"maps ended: {store.DoneCount} of {plans.Count} in {clock.Elapsed.TotalMinutes:F1} min, {failures} threw"));
        return 0;
    }

    /// <summary>A landblock's room graph at the buildings' lean (the rooms verb's).</summary>
    private static RoomGraph GraphOf(WalkContext context, ushort landblock) =>
        new(LandblockCellSet.Load(context.Structures, new LandblockCoord((byte)(landblock >> 8), (byte)(landblock & 0xFF))), RoomGraph.BuildingDoorwayLean);

    /// <summary>The record's line for a map: its counts, its creatures' levels and its notes' count.</summary>
    private static object Summary(DungeonMap map)
    {
        var levels = map.Slots.Where(s => s.Level is not null).Select(s => s.Level!.Value).ToArray();
        return new
        {
            id = map.Header.Key,
            name = map.Header.Name,
            landblock = map.Header.Landblock.ToString("X4", CultureInfo.InvariantCulture),
            arrival = map.Header.Arrival.ToString("X8", CultureInfo.InvariantCulture),
            parts = map.Parts.Count,
            rooms = map.Rooms.Count,
            stood = map.Rooms.Count(r => r.Stand is not null),
            ways = map.Ways.Count,
            closed = map.Closed.Count,
            closed_by_collision = map.Closed.Count(c => c.Cause == RoomWayCheck.Cause),
            entries = map.Entries.Count,
            exits = map.Exits.Count,
            inner = map.Inner.Count,
            generators = map.Generators.Count,
            candidates = map.Candidates.Count,
            slots = map.Slots.Count,
            scattered = map.Slots.Count(s => s.Scattered),
            level_min = levels.Length > 0 ? levels.Min() : (int?)null,
            level_max = levels.Length > 0 ? levels.Max() : (int?)null,
            min_entry_level = map.Entries.Select(e => e.MinLevel).Where(l => l is not null).Min(),
            quest = map.Entries.Count > 0 && map.Entries.All(e => e.Quest is not null),
            creatures = map.Slots.GroupBy(s => s.Name, StringComparer.Ordinal).OrderByDescending(g => g.Count()).Take(5).Select(g => $"{g.Count()}x {g.Key}").ToArray(),
            notes = map.Notes.Count,
        };
    }

    /// <summary>The catalogue: every recorded map's line, in key order, as one JSON array (<c>index.json</c>).</summary>
    private static void WriteIndex(string folder)
    {
        // The run store holds the record open while the run lives: read it shared.
        var text = new List<string>();
        using (var reader = new StreamReader(new FileStream(Path.Combine(folder, "results.jsonl"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite)))
        {
            while (reader.ReadLine() is { } line)
            {
                text.Add(line);
            }
        }

        var lines = text.Where(l => l.Length > 0).Select(l => JsonDocument.Parse(l)).Where(d => !d.RootElement.TryGetProperty("error", out _)).ToArray();
        using var file = File.Create(Path.Combine(folder, "index.json"));
        using var writer = new Utf8JsonWriter(file, new JsonWriterOptions { Indented = true });
        writer.WriteStartArray();
        foreach (var doc in lines.OrderBy(d => d.RootElement.GetProperty("id").GetString(), StringComparer.Ordinal))
        {
            doc.RootElement.WriteTo(writer);
            doc.Dispose();
        }

        writer.WriteEndArray();
    }

    /// <summary>Runs <paramref name="count"/> items on the walking threads, each taking the next item; the machine limits gate every item.</summary>
    private static void RunThreads(int threads, MachineLimits limits, int count, Action<int> work)
    {
        var next = -1;
        void Loop()
        {
            while (true)
            {
                limits.Gate();
                var at = Interlocked.Increment(ref next);
                if (at >= count)
                {
                    return;
                }

                work(at);
            }
        }

        var running = Enumerable.Range(0, threads).Select(i => new Thread(Loop, 16 * 1024 * 1024) { IsBackground = true, Name = "maps-" + i }).ToArray();
        foreach (var thread in running)
        {
            thread.Start();
        }

        foreach (var thread in running)
        {
            thread.Join();
        }
    }
}
