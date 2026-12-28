using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Rating;

namespace Lifestone.WorldWalk;

/// <summary>
/// The spots verb (M7 head start, docs/dungeon-maps.md): ranks every dungeon map of a maps run's folder for her (<see cref="SpotRanking"/>), from the fight simulator's numbers (<c>fight-sim kills</c>, the <c>--kills</c> file),
/// writing each map back with its best spots, and <c>spots.json</c>: every dungeon by its best spot's experience an hour. It reads no dats and runs again whenever her numbers change, with no conversion.
/// </summary>
internal static class SpotRun
{
    public static int Run(WorldWalkOptions options)
    {
        if (options.Kills is null && options.RatingSheet is null)
        {
            Console.Error.WriteLine("spots needs --kills=FILE (fight-sim kills), or --rating-sheet=FILE (her sheet.json, rated) with --dat-dir=DIR, and --out=DIR (a maps run's folder)");
            return 2;
        }

        if (options.RatingSheet is not null && (options.Kills is not null || options.Packs is not null || options.Route is not null))
        {
            Console.Error.WriteLine("spots --rating-sheet takes her numbers from the rating: give no --kills, --packs or --route with it");
            return 2;
        }

        if (options.SessionSheet is not null && (options.Kills is null || options.RatingSheet is not null || options.Route is not null || options.RatedKillsOut is not null))
        {
            Console.Error.WriteLine("spots --session-sheet needs healed --kills and --dat-dir, without --rating-sheet, --rated-kills-out or --route");
            return 2;
        }

        if (options.Route is not null)
        {
            return SpotRouteRun.Run(options);
        }

        var clock = Stopwatch.StartNew();
        var her = options.RatingSheet is { } rating ? SpotRated.Her(options, rating) : SpotHer.FromJson(File.ReadAllText(options.Kills!));
        if (her is null)
        {
            return 2;
        }

        if (options.Packs is not null)
        {
            her = her with { PackDeaths = SpotHer.PacksFromJson(File.ReadAllText(options.Packs)) };
        }

        if (options.SessionSheet is { } source)
        {
            var rated = SpotRated.Her(options, source);
            if (rated is null)
            {
                return 2;
            }

            her = RatedSpotHer.ForSimulation(her, rated);
        }

        if (options.Level is { } level)
        {
            her = her with { Level = level }; // dungeon-fit: the portals' level limits at that level; her fight numbers are the file's
        }

        if (options.Quests is { } quests)
        {
            her = her with { Quests = quests }; // dungeon-fit: her portal quests as her sheet holds them now
        }

        // What a kill costs her beyond its casting and recovery: the measure of one who fights as she does unless the caller gives its own (--pace).
        her = her with { Pace = options.Pace ?? her.LivePace };
        her = her with { ReachRule = options.PackReach };

        // The doors (docs/dungeon-fit.md, "Doors"): her Lockpick and pick as given, her keys from her sheet, held to the packs' bar.
        SpotDoorFacts? doorFacts = null;
        if (options.WorldSql is { } sql)
        {
            using var zip = File.OpenRead(sql);
            doorFacts = SpotDoorFacts.Read(zip);
        }

        var pick = new RouteLockpick(options.Lockpick, options.PickBonus, options.LockTries, her.DeathBar);
        var keys = SpotDoorFacts.Keys(options.Sheet is { } sheet && File.Exists(sheet) ? File.ReadAllText(sheet) : null);
        var shutDungeons = new ConcurrentBag<(string Key, bool Pays)>();

        // dungeon-fit (docs/dungeon-fit.md): with --spots-out the ranking goes to that folder and the maps run is only read, so one maps run serves every character and two characters can be ranked at once.
        var target = options.SpotsOut ?? options.Out;
        Directory.CreateDirectory(target);
        var asked = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);
        var files = Directory.GetFiles(options.Out, "*.json").Where(f => Path.GetFileName(f) is not ("index.json" or "spots.json" or "best-spots.json")).Order(StringComparer.Ordinal).ToArray();
        var rows = new ConcurrentBag<(bool Open, double Xp, double Best, object Row)>();
        var bests = new ConcurrentBag<(bool Open, double Xp, double Best, string Key, object Row)>();
        var failures = new ConcurrentBag<string>();
        Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = options.Threads }, file =>
        {
            try
            {
                DungeonMap map;
                using (var read = File.OpenRead(file))
                {
                    map = DungeonMapJson.Read(read);
                }

                var mine = new List<string>();
                var shut = doorFacts is null ? null : SpotRanking.ShutDoors(map, doorFacts.Doors(map), pick, keys);
                var hunter = (options.RatingSheet is not null || options.SessionSheet is not null) && GroundCatalog.TryGet(map.Header.Key) is { } ground
                    ? RatedTargets.ForMap(ground, map, her) : her;
                map = SpotRanking.Rank(map, hunter, 10, mine, out var tour, shut);
                foreach (var key in mine)
                {
                    asked.TryAdd(key, 0);
                }
                var best = map.BestSpots.FirstOrDefault();
                var closed = ClosedToHer(map, her.Level, her.Quests);
                var pays = Math.Max(best?.XpPerHour ?? 0, tour?.XpPerHour ?? 0); // what the bot makes of the dungeon: its best spot held, or its round walked
                var behind = shut is { Slots.Count: > 0 } || shut is { Cells.Count: > 0 } ? shut : null;
                if (behind is not null)
                {
                    shutDungeons.Add((map.Header.Key, pays > 0));
                }

                // dungeon-fit: the kinds a spot fights, by weenie (a name can stand for several: four Burun Ruuk Seer weenies), most slots first, so the report can read her numbers on each.
                var slotById = map.Slots.ToDictionary(s => s.Id);
                object[] KindsOf(MapSpot spot) => [.. spot.Hits.Where(slotById.ContainsKey).Select(id => slotById[id]).GroupBy(s => s.Wcid)
                    .OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => (object)new { wcid = g.Key, name = g.First().Name, slots = g.Count() })];
                if (options.SpotsOut is null)
                {
                    var temp = file + ".tmp";
                    using (var write = File.Create(temp))
                    {
                        DungeonMapJson.Write(map, write);
                    }

                    File.Move(temp, file, overwrite: true);
                    if (map.Slots.Count > 0)
                    {
                        File.WriteAllText(Path.ChangeExtension(file, ".svg"), DungeonMapPicture.Svg(map)); // the picture again, with the ranked spots
                    }
                }
                else if (closed is null && best is { XpPerHour: > 0 } && options.SvgTop > 0)
                {
                    // An open dungeon that pays: its picture with her spots, kept below if it is among the best SvgTop.
                    File.WriteAllText(Path.Combine(target, Path.GetFileNameWithoutExtension(file) + ".svg"), DungeonMapPicture.Svg(map));
                }

                if (map.BestSpots.Count > 0)
                {
                    bests.Add((closed is null, best!.XpPerHour, pays, map.Header.Key, new
                    {
                        id = map.Header.Key,
                        name = map.Header.Name,
                        open_to_her = closed is null,
                        why_closed = closed,
                        tour = tour is null ? null : new
                        {
                            xp_per_hour = tour.XpPerHour,
                            kills_per_hour = tour.KillsPerHour,
                            slots = tour.Slots,
                            walk_metres = tour.WalkMetres,
                            round_seconds = tour.RoundSeconds,
                            reason = tour.Reason,
                            stops = tour.Stops.Select(t => new
                            {
                                cell = t.Cell.ToString("X8", CultureInfo.InvariantCulture),
                                point = new[] { MathF.Round(t.Point.X, 2), MathF.Round(t.Point.Y, 2), MathF.Round(t.Point.Z, 2) },
                                slots = t.Hits.Count,
                                leg_metres = t.LegMetres,
                            }),
                        },
                        spots = map.BestSpots.Select(s => new
                        {
                            rank = s.Rank,
                            cell = s.Cell.ToString("X8", CultureInfo.InvariantCulture),
                            point = new[] { MathF.Round(s.Point.X, 2), MathF.Round(s.Point.Y, 2), MathF.Round(s.Point.Z, 2) },
                            xp_per_hour = s.XpPerHour,
                            survives = s.Survives,
                            walk_metres = s.WalkMetres,
                            kinds = KindsOf(s),
                            reason = s.Reason,
                        }),
                    }));
                }

                rows.Add((closed is null, best?.XpPerHour ?? 0, pays, new
                {
                    id = map.Header.Key,
                    open_to_her = closed is null,
                    why_closed = closed,
                    name = map.Header.Name,
                    landblock = map.Header.Landblock.ToString("X4", CultureInfo.InvariantCulture),
                    xp_per_hour = best?.XpPerHour ?? 0,
                    tour_xp_per_hour = tour?.XpPerHour ?? 0,
                    tour_kills_per_hour = tour?.KillsPerHour ?? 0,
                    tour_stops = tour?.Stops.Count ?? 0,
                    tour_slots = tour?.Slots ?? 0,
                    tour_walk_metres = tour?.WalkMetres ?? 0,
                    tour_round_seconds = tour?.RoundSeconds ?? 0,
                    tour_reason = tour?.Reason,
                    spots = map.BestSpots.Count,
                    cell = best?.Cell.ToString("X8", CultureInfo.InvariantCulture),
                    point = best is null ? null : new[] { MathF.Round(best.Point.X, 2), MathF.Round(best.Point.Y, 2), MathF.Round(best.Point.Z, 2) },
                    min_entry_level = map.Entries.Select(e => e.MinLevel).Where(l => l is not null).Min(),
                    max_entry_level = map.Entries.Select(e => e.MaxLevel).Where(l => l is not null).Max(),
                    quest = map.Entries.Count > 0 && map.Entries.All(e => e.Quest is not null),
                    kinds = best is null ? Array.Empty<object>() : KindsOf(best),
                    reason = best?.Reason,
                    behind_doors = behind is null ? null : new
                    {
                        cells = behind.Cells.Count,
                        doors = behind.Doors.Select(g => new { guid = $"0x{g.Door.Guid:X8}", wcid = g.Door.Wcid, cell = g.Door.Cell.ToString("X8", CultureInfo.InvariantCulture), how = g.How }),
                        kinds = map.Slots.Where(s => behind.Slots.Contains(s.Id)).GroupBy(s => s.Wcid).OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
                            .Select(g => new { wcid = g.Key, name = g.First().Name, slots = g.Count() }),
                    },
                }));
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                failures.Add($"{Path.GetFileName(file)}: {e.GetType().Name}: {e.Message}");
            }
        });

        using (var file = File.Create(Path.Combine(target, "spots.json")))
        using (var writer = new Utf8JsonWriter(file, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("character", her.Character);
            writer.WriteNumber("level", her.Level);
            writer.WriteString("source", her.Source);
            writer.WritePropertyName("dungeons");
            JsonSerializer.Serialize(writer, rows.OrderByDescending(r => r.Open).ThenByDescending(r => r.Best).ThenByDescending(r => r.Xp).Select(r => r.Row).ToArray());
            writer.WriteEndObject();
        }

        if (options.SpotsOut is not null)
        {
            // Every dungeon's ranked spots (up to ten, best first), open ones first; and only the best SvgTop open pictures kept.
            File.WriteAllText(Path.Combine(target, "best-spots.json"), JsonSerializer.Serialize(new { character = her.Character, level = her.Level, source = her.Source, dungeons = bests.OrderByDescending(b => b.Open).ThenByDescending(b => b.Best).ThenByDescending(b => b.Xp).ThenBy(b => b.Key, StringComparer.Ordinal).Select(b => b.Row) }, new JsonSerializerOptions { WriteIndented = true }));
            var keep = bests.Where(b => b.Open && b.Xp > 0).OrderByDescending(b => b.Best).ThenByDescending(b => b.Xp).ThenBy(b => b.Key, StringComparer.Ordinal).Take(options.SvgTop).Select(b => b.Key + ".svg").ToHashSet(StringComparer.Ordinal);
            foreach (var svg in Directory.GetFiles(target, "*.svg").Where(f => !keep.Contains(Path.GetFileName(f))))
            {
                File.Delete(svg);
            }
        }

        // The mixed packs the share rule judged, for fight-sim packs (--pack-list); the next run reads its verdicts with --packs.
        File.WriteAllLines(Path.Combine(target, "packs.txt"), asked.Keys.Order(StringComparer.Ordinal));
        foreach (var failure in failures.Order(StringComparer.Ordinal))
        {
            Console.Error.WriteLine(failure);
        }

        // The pack rule's mixes (PackTick.Bursts): every shot's pack is judged whole or by every mix of what the tick brings back at once, unless there are more mixes than MostMixes.
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"spots: shots judged by their whole pack {SpotRanking.BurstsJudged(BurstMixes.Whole):N0}, by every mix of it {SpotRanking.BurstsJudged(BurstMixes.Every):N0}, by the mixes no swap makes harder (more than {PackTick.MostMixes}) {SpotRanking.BurstsJudged(BurstMixes.NoHarderSwap):N0}"));
        if (SpotRanking.BurstsJudged(BurstMixes.Cut) > 0)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"spots: TODO(maps-burst-mixes): {SpotRanking.BurstsJudged(BurstMixes.Cut):N0} shots left out: more than {PackTick.MostMixes} mixes of the pack could come back at once even by the swap rule, so they were not judged and do not count as safe"));
        }

        Console.WriteLine(doorFacts is null
            ? "spots: TODO(dungeon-fit-doors): no --world-sql, so no door's lock is read and every door is walked as open"
            : string.Create(CultureInfo.InvariantCulture, $"spots: doors: {shutDungeons.Count} dungeons have rooms or spawns behind a door she cannot open ({shutDungeons.Count(d => d.Pays)} of them pay); her Lockpick {(pick.Skill is { } sk ? sk.ToString(CultureInfo.InvariantCulture) : "untrained")}, {pick.Tries} tries a lock; keys held {keys.Count}; TODO(dungeon-fit-door-emotes): a door an emote unlocks is not modelled, nor a lever door's reset"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"spots: between kills {her.Pace.StandSecondsPerKill:0.##} s where she stands and {her.Pace.WalkPauseSeconds:0.##} s before each walk of a round; her run {(her.RunMetresPerSecond is { } run ? $"{run:0.00} m/s, {100 * her.Pace.WalkSpeedShare:0}% of it over a routed walk" : "not known: no round is worked out")}"));
        if (options.Pace is null)
        {
            Console.WriteLine("spots: TODO(dungeon-fit-pace-derived): the seconds between kills are those measured live of one who fights as she does (SpotPace.MeasuredLive, SpotPace.MeasuredSwinging), the same for every dungeon; they are not worked out from the loot and ACE's pick-up motions (--pace=STAND,PAUSE,SHARE gives others)");
        }

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"spots: {her.Character} level {her.Level}: {rows.Count} dungeons ranked, {rows.Count(r => r.Xp > 0)} with a spot that pays, {rows.Count(r => r.Xp > 0 && r.Open)} of them open to her, {failures.Count} failed, in {clock.Elapsed.TotalSeconds:F0} s"));
        return failures.IsEmpty ? 0 : 1;
    }

    /// <summary>
    /// Why no way in lets her through, or null when one does: ACE's portal refuses a player under its MinLevel (Portal.cs:166 @95ef426d), over a MaxLevel that is not 0 (Portal.cs:172, under the server property
    /// <c>use_portal_max_level_requirement</c>: ACE's default true, PropertyManager.cs:608, and the bundled shard's own row 1, a read-only SELECT of ace_shard.config_properties_boolean on 2026-11-19), and one without its
    /// QuestRestriction's quest (Portal.cs:246-255; with <paramref name="quests"/>, the quests her numbers say let her through: a way held by one of them is open; without them a quest-held way counts as closed).
    /// A summoned way in (<see cref="MapPortal.SummonedBy"/>) counts as closed: it opens only where and when its caster summons it.
    /// </summary>
    private static string? ClosedToHer(DungeonMap map, int level, IReadOnlySet<string>? quests)
    {
        if (map.Entries.Count == 0)
        {
            return "no portal leads in";
        }

        if (map.Entries.All(e => e.SummonedBy is not null))
        {
            return "its ways in are summoned (by weenie " + string.Join(", ", map.Entries.SelectMany(e => e.SummonedBy!).Distinct().Order()) + ")";
        }

        if (map.Entries.Where(e => e.SummonedBy is null).Any(e => (e.MinLevel ?? 0) <= level && (e.MaxLevel is null or 0 || level <= e.MaxLevel) && (e.Quest is null || quests?.Contains(e.Quest) == true)))
        {
            return null;
        }

        var gates = map.Entries.Select(e => e.Quest is { } q ? $"quest {q}" : $"level {e.MinLevel ?? 0}{(e.MaxLevel is { } max and not 0 ? $" to {max}" : "+")}").Distinct(StringComparer.Ordinal);
        return "the ways in need " + string.Join(" or ", gates);
    }
}
