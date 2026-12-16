using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Data.Dat;
using Lifestone.Data.Motion;
using Lifestone.Data.World.Cells;

namespace Lifestone.WorldWalk;

/// <summary>
/// The tours verb (docs/dungeon-maps.md, "The walk on the picture"): a ground's dungeon map from a maps run's folder drawn with the ground's walk over it
/// (<see cref="GroundWalkPicture"/>), one <c>&lt;ground key&gt;.svg</c> each. It draws every dungeon ground of the catalogue into <c>--tours-out</c>, or with
/// <c>--tours-ground</c> the generated grounds that names, each beside its profile. The maps run's files are only read.
/// </summary>
internal static class TourRun
{
    /// <summary>One ground to draw.</summary>
    /// <param name="Ground">The profile.</param>
    /// <param name="OutDir">Where its picture goes.</param>
    /// <param name="Generated">How a generated ground stands, for its name on the picture; null for a ground of the catalogue.</param>
    /// <param name="Cuts">What a generated ground's pack rule cut, or null.</param>
    /// <param name="Notes">What of its files could not be read, each by name.</param>
    private sealed record Job(HuntingGround Ground, string OutDir, string? Generated, IReadOnlyList<MapWalkCut>? Cuts, IReadOnlyList<string> Notes);

    public static int Run(WorldWalkOptions options)
    {
        if ((options.ToursOut is null && options.ToursGround is null) || !File.Exists(Path.Combine(options.Out, "index.json")))
        {
            Console.Error.WriteLine("tours needs --out=DIR (a maps run's folder, with its index.json) and --tours-out=DIR (where the pictures go) or --tours-ground=PATH (the generated grounds to draw, each beside its profile)");
            return 2;
        }

        var failed = 0;
        IReadOnlyList<Job> jobs;
        if (options.ToursGround is { } given)
        {
            jobs = Generated(given, options.ToursOut, ref failed);
            if (jobs.Count == 0 && failed == 0)
            {
                Console.Error.WriteLine($"--tours-ground: '{given}' is no profile file, no ground's folder (<key>/<key>.json) and no folder of them");
                return 2;
            }
        }
        else
        {
            jobs = [.. GroundCatalog.All.Where(g => g.Kind == GroundKind.Dungeon).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new Job(g, options.ToursOut!, null, null, []))];
        }

        (float Flight, float Speed)? body = null;
        if (options.Kills is not null)
        {
            // Her Run and Jump skills as the fight simulator read them: the flight of her running jump and her run speed decide which jumps are a way.
            using var kills = JsonDocument.Parse(File.ReadAllText(options.Kills));
            var weenie = new OfflinePlayerWeenie(kills.RootElement.GetProperty("run_skill").GetInt32(), kills.RootElement.GetProperty("jump_skill").GetInt32());
            if (weenie.TryGetRunRate(out var rate) && JumpReach.FlightMetres(weenie) is { } flight)
            {
                body = (flight, MotionInterpreter.RunAnimSpeed * rate);
            }
        }

        var byLandblock = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        using (var index = JsonDocument.Parse(File.ReadAllText(Path.Combine(options.Out, "index.json"))))
        {
            foreach (var row in index.RootElement.EnumerateArray())
            {
                var landblock = row.GetProperty("landblock").GetString() ?? string.Empty;
                (byLandblock.TryGetValue(landblock, out var list) ? list : byLandblock[landblock] = []).Add(row.GetProperty("id").GetString() ?? string.Empty);
            }
        }

        using var dats = DatSet.Open(options.DatDir);
        var structures = new CellStructureLibrary(dats);
        foreach (var job in jobs)
        {
            var ground = job.Ground;
            var landblock = ground.Landblocks.Single().ToString("X4", CultureInfo.InvariantCulture);
            var map = byLandblock.GetValueOrDefault(landblock, []).Select(id => Read(Path.Combine(options.Out, id + ".json"))).FirstOrDefault(m => m is not null && m.Rooms.Any(r => r.Cell == ground.Arrival.Cell));
            if (map is null)
            {
                Console.Error.WriteLine($"{ground.Key}: no map of the folder holds its arrival cell 0x{ground.Arrival.Cell:X8} (landblock {landblock}): not drawn");
                failed++;
                continue;
            }

            var all = LandblockCellSet.Load(structures, GroundRooms.CoordOf(ground));
            var (graph, legGraph) = (GroundRooms.GraphOf(all, ground), GroundRooms.LegGraphOf(all, ground));
            if (body is { } b)
            {
                foreach (var g in new[] { graph, legGraph })
                {
                    g.PlateSpeedMetresPerSecond = b.Speed;
                    g.JumpReachMetres = b.Flight;
                }
            }

            var walk = GroundWalkPicture.Of(ground, graph, legGraph, job.Cuts);
            walk = walk with { Notes = [.. walk.Notes, .. job.Notes] };
            if (job.Generated is { } stands)
            {
                walk = walk with { Name = $"{ground.Name} ({ground.Key}, generated: {stands})" };
            }

            if (body is null)
            {
                walk = walk with { Notes = [.. walk.Notes, "no --kills file: her Run and Jump are not known, so every pit's jump is taken as made and no jump over a plate is"] };
            }

            Directory.CreateDirectory(job.OutDir);
            var file = Path.Combine(job.OutDir, ground.Key + ".svg");
            File.WriteAllText(file, DungeonMapPicture.Svg(map, walk));
            var cut = string.Empty;
            if (walk.Cuts is { } cuts)
            {
                var walked = walk.CutCellsOnTheTour;
                cut = $", {cuts.Count(c => c.Kind == MapWalkKind.Tour)} tour cells cut ({(walked.Count == 0 ? "none" : string.Join(", ", walked.Select(c => $"0x{c:X8}")))} on the tour's legs), {(walk.Stops.Any(s => s.Kind == MapWalkKind.Hold) ? "a hold spot" : cuts.Any(c => c.Kind == MapWalkKind.Hold) ? "its hold spot cut" : "no hold spot")}";
            }

            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{ground.Key}: map {map.Header.Key}, {walk.Stops.Count(s => s.Kind == MapWalkKind.Tour)} tour stops, {walk.TourInMetres:0} m in from the arrival, {walk.TourRoundMetres:0} m a round{cut}, {walk.Notes.Count} not drawn{(ground.Plates is null ? string.Empty : $", {graph.AllPlateJumps().Count} jumps over its plates are a way")} -> {file}"));
            foreach (var note in walk.Notes)
            {
                Console.WriteLine("  not drawn: " + note);
            }
        }

        return failed == 0 ? 0 : 1;
    }

    /// <summary>
    /// The generated grounds <paramref name="given"/> names: a profile file, a ground's folder (<c>&lt;key&gt;/&lt;key&gt;.json</c>), or a folder of such folders, the layout
    /// <c>--autopilot-grounds-dir</c> reads. Each picture goes to <paramref name="toursOut"/>, or beside its profile. A profile the catalogue's loader refuses is named and counted, not drawn.
    /// </summary>
    private static List<Job> Generated(string given, string? toursOut, ref int failed)
    {
        static string ProfileIn(string dir) => Path.Combine(dir, Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir))) + ".json");
        var files = new List<string>();
        if (File.Exists(given))
        {
            files.Add(given);
        }
        else if (Directory.Exists(given))
        {
            files.AddRange(File.Exists(ProfileIn(given)) ? [ProfileIn(given)] : Directory.EnumerateDirectories(given).Order(StringComparer.Ordinal).Select(ProfileIn).Where(File.Exists));
        }

        var jobs = new List<Job>();
        foreach (var file in files)
        {
            var key = Path.GetFileNameWithoutExtension(file);
            var dir = Path.GetDirectoryName(Path.GetFullPath(file))!;
            var profile = File.ReadAllText(file);
            string? Beside(string extension) => Path.Combine(dir, key + extension) is var path && File.Exists(path) ? File.ReadAllText(path) : null;
            HuntingGround ground;
            try
            {
                ground = GroundCatalog.Parse(key + ".json", profile);
            }
            catch (GroundProfileException e)
            {
                Console.Error.WriteLine($"{key}: the catalog refuses the profile: {e.Message}: not drawn");
                failed++;
                continue;
            }

            var notes = new List<string>();
            IReadOnlyList<MapWalkCut>? cuts = null;
            if (Beside(".cuts.json") is not { } cutsJson)
            {
                notes.Add($"the pack rule's cuts: no {key}.cuts.json beside the profile");
            }
            else
            {
                try
                {
                    cuts = GeneratedGrounds.ReadCuts(cutsJson);
                }
                catch (Exception e) when (e is JsonException or FormatException or InvalidOperationException or NullReferenceException)
                {
                    notes.Add($"the pack rule's cuts: {key}.cuts.json does not read ({e.Message})");
                }
            }

            var refused = GeneratedGrounds.Check(key, profile, Beside(".proof.json"), out var taken) ?? (taken is null ? null : GroundSwitches.Defaults.Refusal(taken)); // the tool runs with none of the switches a proof may ask for
            Console.WriteLine(refused is null ? $"{key}: its proof stands" : $"{key}: refused: {refused}");
            jobs.Add(new Job(ground, toursOut ?? dir, refused is null ? "its proof stands" : $"refused, see {key}.proof.json", cuts, notes));
        }

        return jobs;
    }

    private static DungeonMap? Read(string file)
    {
        if (!File.Exists(file))
        {
            return null;
        }

        using var read = File.OpenRead(file);
        return DungeonMapJson.Read(read);
    }
}
