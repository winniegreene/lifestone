using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Data.Dat;
using Lifestone.Data.Terrain;
using Lifestone.Data.World.Cells;

namespace Lifestone.WorldWalk;

/// <summary>
/// The route check (<c>spots --route=FILE</c>, docs/dungeon-fit.md, "Routes"): a quest's legs, each judged for her: the way there over the world's portals (<see cref="AutoGround.WayIn"/>, with the portals an NPC or a death summons),
/// the walk inside each dungeon map to its goals and its exit (<see cref="SpotRanking.Route"/>), and the fights the legs name (<see cref="SpotRanking.Judge"/>). Writes <c>route.md</c>, <c>route.json</c> and <c>packs.txt</c> (the
/// mixed packs to fight) to <c>--route-out</c>. Reads the maps run, her kills and packs files, the world SQL and, with <c>--dat-dir</c> or the dats where the game finds them, each landblock's buildings (<see cref="LandblockStatics"/>):
/// a building's cell is on the land, as the way-in search takes it (<c>AutoGround.WayIn</c>'s <c>surface</c>). No database.
/// </summary>
internal static class SpotRouteRun
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static readonly HashSet<uint> EmptyLand = [];

    public static int Run(WorldWalkOptions options)
    {
        if (options.Kills is null || options.WorldSql is null || options.RouteOut is null)
        {
            Console.Error.WriteLine("spots --route needs --kills=FILE, --world-sql=ZIP, --route-out=DIR and --out=DIR (a maps run's folder)");
            return 2;
        }

        var her = SpotHer.FromJson(File.ReadAllText(options.Kills));
        if (options.Packs is not null)
        {
            her = her with { PackDeaths = SpotHer.PacksFromJson(File.ReadAllText(options.Packs)) };
        }

        her = her with { Level = options.Level ?? her.Level, Quests = options.Quests ?? her.Quests };
        var legsFile = JsonNode.Parse(File.ReadAllText(options.Route!))!.AsObject();
        if (legsFile["route"] is JsonObject inQuest)
        {
            legsFile = inQuest; // a quest file (Session/Quests/quests/<key>.json) carries its leg list as its route, so the route and the steps live in one file
        }

        var legs = legsFile["legs"]!.AsArray().Select(l => l!.AsObject()).ToArray();
        var pick = new RouteLockpick(options.Lockpick, options.PickBonus, options.LockTries, her.DeathBar); // the packs' own bar (the kills file's death_bar): a door she fails to open is held to it

        // The world: every placed portal, and the facts a door and a summoned portal need.
        MapWorld world;
        using (var zip = File.OpenRead(options.WorldSql))
        {
            world = MapWorld.Read(zip, Path.GetFileName(options.WorldSql));
        }

        var facts = Facts.Read(options.WorldSql, legs.Select(l => l["dungeon"]?.GetValue<string>()).OfType<string>().Select(h => ushort.Parse(h, NumberStyles.HexNumber, Inv)).ToHashSet(),
            (legsFile["summoned"]?.AsArray() ?? []).Select(s => s!["wcid"]!.GetValue<uint>()).ToHashSet());
        var portals = world.Portals.ToList();

        // The world's events from the event table's states at world start, switched in the leg list's order by each step's "starts" and "stops" (docs/dungeon-fit.md, "Routes").
        var events = new RouteEvents(facts.Events);
        var named = legs.SelectMany(l => new JsonNode?[] { l }.Concat(l["goals"]?.AsArray() ?? []).Concat(l["fights"]?.AsArray() ?? []))
            .SelectMany(n => Names(n?["needs"]).Concat(Names(n?["starts"])).Concat(Names(n?["stops"]))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string? Unmet(JsonNode? step) => Names(step?["needs"]).Where(e => !events.IsOn(e)).ToArray() is { Length: > 0 } off
            ? $"needs the event{(off.Length > 1 ? "s" : string.Empty)} {string.Join(", ", off)} on, and at this step of the route {(off.Length > 1 ? "they are" : "it is")} off (no step before it starts {(off.Length > 1 ? "them" : "it")})"
            : null;
        string? Switch(JsonNode? step)
        {
            var parts = new List<string>();
            foreach (var (verb, list, act) in new (string, IReadOnlyList<string>, Func<string, bool>)[] { ("starts", Names(step?["starts"]), events.Start), ("stops", Names(step?["stops"]), events.Stop) })
            {
                if (list.Count > 0)
                {
                    var refused = list.Where(e => !act(e)).ToArray();
                    parts.Add($"{verb} {string.Join(", ", list)}{(refused.Length > 0 ? $" (TODO(route-events): the event table holds {string.Join(", ", refused)} not at all or disabled, and ACE refuses the switch)" : string.Empty)}");
                }
            }

            return parts.Count > 0 ? string.Join("; ", parts) : null;
        }

        string World(DungeonMap? map)
        {
            var mine = named.Concat(map?.Generators.Select(g => facts.GeneratorEvents.GetValueOrDefault(g.Wcid)).OfType<string>() ?? []).Where(e => e.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();
            var on = mine.Where(events.IsOn).ToArray();
            var off = mine.Where(e => !events.IsOn(e)).ToArray();
            return $"on: {(on.Length > 0 ? string.Join(", ", on) : "none")}; off: {(off.Length > 0 ? string.Join(", ", off) : "none")}";
        }

        // An indoor cell joined to a building's door is on the land, such as the Aerlinthe Reservoir Portal's 0xB5EA0102, and a dungeon's cell is not (AutoGround.WayIn's surface rule, BuildingCells). Without the dats only a
        // landblock with a portal or an arrival outdoors is land, and a walk to a building's portal there is not found: named once.
        using var dats = DatSet.Exists(options.DatDir) ? DatSet.Open(options.DatDir) : null;
        Func<uint, bool>? surface = dats is null ? null : new BuildingCells(dats).Contains;
        if (dats is null)
        {
            Console.Error.WriteLine("route: TODO(route-buildings): no dats, so a building's cell on a landblock with nothing outdoors is taken for a dungeon's (pass --dat-dir)");
        }

        // A trap's spell: the dats' SpellTable for its flags (beneficial, resistable), ACE's spell row for its numbers; her sheet for her side.
        var spellTable = dats is null ? null : Lifestone.Data.Magic.SpellTableData.Load(dats);
        var me = SheetOf(options.Sheet, her);

        // Her body and a lever's for ACE's use check (her Setup is the human body's, OfflineWalker.HumanSetupId); a plate's wall as the maps' builder kept the walk off it: its footprint, her radius and the plate body's
        // stop (DungeonMapBuilder.WithWalls, DatSpotWorld.PlatesOf).
        RouteReach? reach = null;
        if (dats is { } datSet && Lifestone.Data.Physics.Objects.PhysicsSetup.Load(datSet, Lifestone.Client.Movement.OfflineWalker.HumanSetupId) is { } human)
        {
            // The plate body's run speed (DungeonMapBuilder.PlateBodyRunSkill), as WithWalls sets the graph's PlateSpeedMetresPerSecond.
            var plateBody = new Lifestone.Client.Movement.OfflinePlayerWeenie(DungeonMapBuilder.PlateBodyRunSkill, DungeonMapBuilder.PlateBodyJumpSkill);
            var plateStop = plateBody.TryGetRunRate(out var plateRate)
                ? PlateKeepOff.StopAt(Lifestone.Data.Motion.MotionInterpreter.RunAnimSpeed * plateRate)
                : throw new InvalidOperationException($"the plate body (Run {DungeonMapBuilder.PlateBodyRunSkill}) has no run rate");
            var plateShapes = new Dictionary<uint, float>();
            float? PlateWall(MapObject plate)
            {
                if (!plateShapes.TryGetValue(plate.Setup, out var shape))
                {
                    try
                    {
                        shape = plate.Setup == 0 ? 0f : PlateKeepOff.ShapeOf(datSet, plate.Setup).ShapeMetres;
                    }
                    catch (Exception e) when (e is NotSupportedException or InvalidDataException)
                    {
                        shape = 0f; // TODO(m6-plate-shape): as the maps' builder, her radius alone
                    }

                    plateShapes[plate.Setup] = shape;
                }

                return PlateKeepOff.TouchOf(new KeptPlate(plate.Name, plate.Cell, plate.Point, shape * plate.Scale, 0f)) + plateStop;
            }

            reach = new RouteReach(human.Radius, human.Height, o =>
                facts.Setups.TryGetValue(o.Wcid, out var setup) && Lifestone.Data.Physics.Objects.PhysicsSetup.Load(datSet, setup) is { } lever
                    ? ((float)(lever.Radius * facts.Floats.GetValueOrDefault((o.Wcid, 39), 1.0)), (float)facts.Floats.GetValueOrDefault((o.Wcid, 54), 0.6))
                    : null, PlateWall);
        }

        // Her body on each way that is no walk (a jump, a drop, a step, a leap): planned on its ghost and played on it in the landblock's physics, with her Run and Jump (docs/dungeon-fit.md, "Routes").
        MapWayLegs? body = null;
        if (dats is not null && her.RunSkill is { } runSkill && her.JumpSkill is { } jumpSkill)
        {
            var geometry = new Lifestone.Data.Physics.Geometry.PhysicsGeometryLibrary(dats);
            var builder = new Lifestone.Data.Physics.World.LandblockCollisionBuilder(dats, geometry, new CellStructureLibrary(dats));
            body = new MapWayLegs(dats, geometry, new Lifestone.Data.Animation.DatAnimationSource(dats), c => builder.Build(c), runSkill, jumpSkill);
        }
        else if (dats is not null)
        {
            Console.Error.WriteLine("route: TODO(route-jumps): the kills file holds no run_skill and jump_skill, so her body does not walk the jumps and drops");
        }
        foreach (var s in legsFile["summoned"]?.AsArray() ?? [])
        {
            var wcid = s!["wcid"]!.GetValue<uint>();
            var at = Point(s["point"]!);
            if (!facts.Destinations.TryGetValue(wcid, out var to))
            {
                Console.Error.WriteLine($"route: TODO(route-summoned): portal weenie {wcid} has no destination in the world SQL");
                continue;
            }

            portals.Add(new MapPortal(0xF0000000u | wcid, wcid, facts.Names.GetValueOrDefault(wcid, "(no name)"), GroundDraft.OutdoorCell(Cell(s["cell"]!), at), at, GroundDraft.OutdoorCell(to.Cell, to.Point), to.Point,
                facts.Ints.GetValueOrDefault((wcid, 86)), facts.Ints.GetValueOrDefault((wcid, 87)), null));
        }

        var maps = Directory.GetFiles(options.Out, "*.json").Where(f => Path.GetFileName(f) is not ("index.json" or "spots.json" or "best-spots.json"))
            .Select(f => (File: f, Head: ReadHead(f))).Where(m => m.Head is not null).ToArray();
        var asked = new HashSet<string>(StringComparer.Ordinal);
        var md = new StringBuilder();
        var json = new JsonArray();
        (uint Cell, Vector3 Point)? last = legsFile["start"] is { } st ? (Cell(st["cell"]!), Point(st["point"]!)) : null;
        var gates = new List<(int Min, string Why)>();
        var hardest = (Resist: 0, Door: (RouteDoor?)null);
        md.AppendLine(Inv, $"# Route: {legsFile["quest"]} for {her.Character} (level {her.Level})");
        md.AppendLine();
        md.AppendLine(Inv, $"Leg list: {options.Route} (its facts: {legsFile["source"]}). Packs judged by {her.Source}; a pack is safe at most 1 fight in 100 not won. Locks: her Lockpick {(pick.Skill is { } sk ? sk.ToString(Inv) : "untrained")}, a pick of {pick.PickBonus:+0;-0;0}, {pick.Tries} tries a door, a door she fails to open at most {pick.Bar:P0} of the time (docs/dungeon-fit.md, \"Routes\").");
        md.AppendLine();
        var overall = new List<(string Leg, string Verdict)>();
        foreach (var leg in legs)
        {
            var name = leg["name"]!.GetValue<string>();
            var legNode = new JsonObject { ["name"] = name };
            var verdicts = new List<string>();
            md.AppendLine(Inv, $"## {name}");
            md.AppendLine();
            if (leg["note"] is { } note)
            {
                md.AppendLine(Inv, $"{note.GetValue<string>()}");
                md.AppendLine();
            }

            // Getting there.
            // The map whose arrival is in the leg's landblock; else one with a part there (a lower level behind an inner portal: the Lower Reservoir is a part of the Reservoir's map).
            var legBlock = leg["dungeon"] is { } d ? ushort.Parse(d.GetValue<string>(), NumberStyles.HexNumber, Inv) : (ushort?)null;
            var map = legBlock is { } lbk
                ? maps.Where(m => m.Head!.Value.Landblock == lbk).OrderByDescending(m => m.Head!.Value.Rooms).Select(m => m.File).FirstOrDefault()
                    ?? maps.Where(m => m.Head!.Value.Parts.Contains(lbk)).Select(m => m.File).FirstOrDefault()
                : null;
            DungeonMap? dungeon = null;
            if (map is not null)
            {
                using var read = File.OpenRead(map);
                dungeon = DungeonMapJson.Read(read);
            }

            // The leg's steps in order, each with the world as it stands there: the spawns of generators whose event is off at that step do not stand, an unmet need blocks it, and its switches apply after it.
            md.AppendLine(Inv, $"World events at the leg's start: {World(dungeon)}.");
            md.AppendLine();
            legNode["events_at_start"] = World(dungeon);
            var gens = dungeon?.Generators.Select(g => (g.Guid, (string?)facts.GeneratorEvents.GetValueOrDefault(g.Wcid), facts.Ints.TryGetValue((g.Wcid, 145), out var endd) ? endd : (int?)null)).ToArray() ?? [];
            IReadOnlySet<uint>? AbsentNow() => events.Absent(gens) is { Count: > 0 } a ? a : null;
            var steps = new List<(RouteGoal Goal, string? Unmet, string? Switch)>();
            foreach (var g in leg["goals"]?.AsArray() ?? [])
            {
                var goal = new RouteGoal(g!["name"]!.GetValue<string>(), Cell(g["cell"]!), g["point"] is { } p ? Point(p) : null, Absent: AbsentNow());
                var unmet = Unmet(g);
                steps.Add((goal, unmet, Switch(g)));
            }

            if (leg["exit"]?.GetValue<bool>() == true)
            {
                steps.Add((new RouteGoal("the way out", 0, null, Exit: true, Absent: AbsentNow()), null, null));
            }

            if (leg["travel"] is JsonObject travel)
            {
                var (verdict, lines, end, legGate) = Travel(travel, dungeon, last, portals, her, options.TravelFile, surface);
                verdicts.Add(verdict);
                md.AppendLine(Inv, $"**Getting there: {verdict}.**");
                foreach (var line in lines)
                {
                    md.AppendLine(Inv, $"- {line}");
                }

                md.AppendLine();
                legNode["travel"] = new JsonObject { ["verdict"] = verdict, ["lines"] = new JsonArray([.. lines.Select(l => (JsonNode)l!)]) };
                if (legGate is { } g)
                {
                    gates.Add((g, name));
                }

                last = end ?? last;
            }

            // Inside.
            if (leg["dungeon"] is { } lb)
            {
                var inside = new JsonArray();
                if (dungeon is null)
                {
                    var why = $"TODO(route-no-map): no dungeon map of landblock 0x{lb.GetValue<string>()}: no placed portal leads in{(leg["no_map"] is { } nm ? $" ({nm.GetValue<string>()})" : string.Empty)}, so the maps hold none; its walk is not known yet";
                    verdicts.Add(SpotRanking.NotKnownYet);
                    md.AppendLine(Inv, $"**Inside: {SpotRanking.NotKnownYet}.** {why}.");
                    inside.Add(why);
                }
                else if (dungeon.Rooms.Count == 0)
                {
                    var why = $"TODO(maps-empty-dungeon): the map {dungeon.Header.Key} holds no rooms: its arrival 0x{dungeon.Header.Arrival:X8} reaches none in the maps run (why is not known yet)";
                    verdicts.Add(SpotRanking.NotKnownYet);
                    md.AppendLine(Inv, $"**Inside: {SpotRanking.NotKnownYet}.** {why}.");
                    inside.Add(why);
                }
                else
                {
                    var doors = Doors(dungeon, facts);
                    var goals = steps.Select(s => s.Goal).ToList();

                    (uint, Vector3)? start = leg["start"] is { } s ? (Cell(s["cell"]!), Point(s["point"]!)) : null;
                    if (start is null && dungeon.Header.Landblock != legBlock && dungeon.Parts.FirstOrDefault(pt => pt.Landblock == legBlock) is { } part)
                    {
                        // The leg walks a part of a larger map: from where its inner portal puts her.
                        start = (part.Arrival, dungeon.Inner.FirstOrDefault(p => p.Destination == part.Arrival)?.DestinationPoint ?? Vector3.Zero);
                        md.AppendLine(Inv, $"The map {dungeon.Header.Key} holds landblock 0x{legBlock:X4} as a part; the walk starts at its arrival 0x{part.Arrival:X8}.");
                        md.AppendLine();
                    }
                    var judged = SpotRanking.Route(dungeon, her, doors, pick, goals, start, asked, body is null ? null : w => body.Prove(w), Traps(dungeon, facts, doors, spellTable), me, reach)
                        .Select((v, i) => steps[i].Unmet is { } unmet ? v with { Verdict = SpotRanking.Blocked, Notes = [unmet, .. v.Notes] } : v).ToArray();
                    md.AppendLine(Inv, $"**Inside {dungeon.Header.Name} ({dungeon.Header.Key}, {dungeon.Rooms.Count} rooms; {doors.Count} doors, {doors.Count(x => x.Locked)} of them locked):**");
                    for (var i = 0; i < judged.Length; i++)
                    {
                        var v = judged[i];
                        verdicts.Add(v.Verdict);
                        md.AppendLine(Inv, $"- {v.Goal.Name}{(v.Goal.Exit ? string.Empty : $" (0x{v.Goal.Cell:X8})")}: **{v.Verdict}**{(v.Metres is { } m ? $", {m:0} m walked over {v.Rooms.Count} rooms" : string.Empty)}.");
                        foreach (var n in v.Notes)
                        {
                            md.AppendLine(Inv, $"  - {n}");
                        }

                        if (steps[i].Switch is { } sw)
                        {
                            md.AppendLine(Inv, $"  - her step here {sw}");
                        }

                        foreach (var door in v.Doors.Where(x => x.Locked && x.ResistLockpick is { } r && r < 9999))
                        {
                            if (door.ResistLockpick!.Value > hardest.Resist)
                            {
                                hardest = (door.ResistLockpick.Value, door);
                            }
                        }

                        inside.Add(new JsonObject
                        {
                            ["goal"] = v.Goal.Name,
                            ["cell"] = v.Goal.Exit ? null : $"0x{v.Goal.Cell:X8}",
                            ["verdict"] = v.Verdict,
                            ["metres"] = v.Metres,
                            ["rooms"] = new JsonArray([.. v.Rooms.Select(r => (JsonNode)$"0x{r:X8}"!)]),
                            ["notes"] = new JsonArray([.. v.Notes.Select(n => (JsonNode)n!)]),
                            ["doors"] = new JsonArray([.. v.Doors.Select(x => (JsonNode)new JsonObject { ["guid"] = $"0x{x.Guid:X8}", ["wcid"] = x.Wcid, ["name"] = x.Name, ["locked"] = x.Locked, ["resist_lockpick"] = x.ResistLockpick, ["usable"] = x.Usable, ["levers"] = x.Links.Count(l => l.Kind == "lever"), ["plates"] = x.Links.Count(l => l.Kind == "plate") })]),
                        });
                    }

                    if (dungeon.Exits.Count > 0 && leg["exit"]?.GetValue<bool>() == true && judged.LastOrDefault() is { Metres: not null })
                    {
                        var exit = dungeon.Exits.First();
                        last = (exit.Destination, exit.DestinationPoint);
                    }
                }

                if (dungeon is null || dungeon.Rooms.Count == 0)
                {
                    foreach (var (goal, unmet, sw) in steps.Where(s => s.Unmet is not null || s.Switch is not null))
                    {
                        md.AppendLine(Inv, $"- {goal.Name}: {(unmet is not null ? $"{unmet}; " : string.Empty)}{(sw is not null ? $"her step here {sw}" : string.Empty)}");
                        if (unmet is not null)
                        {
                            verdicts.Add(SpotRanking.Blocked);
                        }
                    }
                }

                md.AppendLine();
                legNode["inside"] = inside;
            }

            // The fights the leg names.
            if (leg["fights"]?.AsArray() is { Count: > 0 } fights)
            {
                md.AppendLine("**Fights:**");
                var fightNodes = new JsonArray();
                foreach (var f in fights)
                {
                    var pack = Pack(f!["pack"]!.GetValue<string>());
                    var why = SpotRanking.Judge(pack, her, asked);
                    var verdict = why is null ? SpotRanking.Passes : why.Contains("not yet fought", StringComparison.Ordinal) || why.Contains("no numbers", StringComparison.Ordinal) || asked.Contains(SpotRanking.PackKey(pack)) ? SpotRanking.NotKnownYet : SpotRanking.Blocked;
                    if (why is null && pack.Distinct().Count() > 1 && !her.PackDeaths.ContainsKey(SpotRanking.PackKey(pack)))
                    {
                        verdict = SpotRanking.NotKnownYet; // the share rule's verdict; the simulator's own fight decides (fight-sim packs, the next round)
                        why = "judged by the share rule only: fight-sim packs is to fight it";
                    }

                    if (Unmet(f) is { } unmet)
                    {
                        (verdict, why) = (SpotRanking.Blocked, why is null ? unmet : $"{unmet}; {why}");
                    }

                    var fightSwitch = Switch(f);

                    verdicts.Add(verdict);
                    var kinds = string.Join(", ", pack.GroupBy(w => w).Select(g => her.Kills.TryGetValue(g.Key, out var k)
                        ? string.Create(Inv, $"{g.Count()} {k.Name} ({g.Key}; deaths alone at 1 to {k.Death.Count}: {string.Join(" ", k.Death.Select(x => x.ToString("P1", Inv)))})")
                        : string.Create(Inv, $"{g.Count()} of {g.Key} (no numbers)")));
                    var death = her.PackDeaths.TryGetValue(SpotRanking.PackKey(pack), out var pd) ? string.Create(Inv, $"; the simulator's fight: {pd:P1} not won") : string.Empty;
                    md.AppendLine(Inv, $"- {f["name"]!.GetValue<string>()}: **{verdict}**{(why is null ? string.Empty : $" ({why})")}. The pack {SpotRanking.PackKey(pack)}: {kinds}{death}.");
                    if (f["note"] is { } fn)
                    {
                        md.AppendLine(Inv, $"  - {fn.GetValue<string>()}");
                    }

                    if (fightSwitch is not null)
                    {
                        md.AppendLine(Inv, $"  - this fight {fightSwitch}");
                    }

                    fightNodes.Add(new JsonObject { ["name"] = f["name"]!.GetValue<string>(), ["pack"] = SpotRanking.PackKey(pack), ["verdict"] = verdict, ["why"] = why });
                }

                md.AppendLine();
                legNode["fights"] = fightNodes;
            }

            if (Switch(leg) is { } legSwitch)
            {
                md.AppendLine(Inv, $"**Then:** the leg's end {legSwitch}.");
                md.AppendLine();
                legNode["switches"] = legSwitch;
            }

            if (leg["end"] is { } endAt)
            {
                last = (Cell(endAt["cell"]!), Point(endAt["point"]!));
            }

            var legVerdict = verdicts.Contains(SpotRanking.Blocked) ? SpotRanking.Blocked : verdicts.Contains(SpotRanking.NotKnownYet) ? SpotRanking.NotKnownYet : verdicts.Contains(SpotRanking.PassesWithStops) ? SpotRanking.PassesWithStops : SpotRanking.Passes;
            legNode["verdict"] = legVerdict;
            overall.Add((name, legVerdict));
            json.Add(legNode);
        }

        md.AppendLine("## Verdicts");
        md.AppendLine();
        md.AppendLine("| Leg | Verdict |");
        md.AppendLine("|---|---|");
        foreach (var (leg, verdict) in overall)
        {
            md.AppendLine(Inv, $"| {leg} | {verdict} |");
        }

        md.AppendLine();
        var gate = gates.Count > 0 ? gates.Max(g => g.Min) : 0;
        md.AppendLine(Inv, $"- The portals on her way need level {gate} at least ({(gates.Count > 0 ? string.Join("; ", gates.Where(g => g.Min > 0).Select(g => $"{g.Why}: {g.Min}")) : "no gate")}); a way found at another level may differ (-Level).");
        md.AppendLine(Inv, $"- The hardest lock on her walks: {(hardest.Door is { } hd ? $"{hd.Name} ({hd.Wcid}, 0x{hd.Guid:X8}), ResistLockpick {hardest.Resist}: Lockpick {pick.Needs(hardest.Resist)} opens it within {pick.Tries} tries {1 - pick.Bar:P0} of the time" : "none (no locked door on a walk she takes or is stopped at)")}.");
        md.AppendLine(Inv, $"- Every leg passes: {(overall.All(o => o.Verdict is SpotRanking.Passes or SpotRanking.PassesWithStops) ? "yes" : "no")}.");
        Directory.CreateDirectory(options.RouteOut);
        File.WriteAllText(Path.Combine(options.RouteOut, "route.md"), md.ToString());
        File.WriteAllText(Path.Combine(options.RouteOut, "route.json"), new JsonObject
        {
            ["character"] = her.Character,
            ["level"] = her.Level,
            ["lockpick"] = pick.Skill,
            ["portal_gate_level"] = gate,
            ["hardest_lock"] = hardest.Door is null ? null : hardest.Resist,
            ["legs"] = json,
        }.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.WriteAllLines(Path.Combine(options.RouteOut, "packs.txt"), asked.Order(StringComparer.Ordinal));
        foreach (var (leg, verdict) in overall)
        {
            Console.WriteLine($"route: {leg}: {verdict}");
        }

        Console.WriteLine($"route: {asked.Count} mixed packs to fight; report {Path.Combine(options.RouteOut, "route.md")}");
        return 0;
    }

    /// <summary>The way to a leg's place: the travel file's proven route, or the chain of portals she passes from where the last leg left her.</summary>
    private static (string Verdict, List<string> Lines, (uint, Vector3)? End, int? Gate) Travel(JsonObject travel, DungeonMap? dungeon, (uint Cell, Vector3 Point)? last, IReadOnlyList<MapPortal> portals, SpotHer her, string? travelFile, Func<uint, bool>? surface)
    {
        var lines = new List<string>();
        if (travel["travel_file"] is { } key)
        {
            var routes = travelFile is not null && File.Exists(travelFile) ? JsonNode.Parse(File.ReadAllText(travelFile)) : null;
            var found = routes?.AsObject().Select(p => p.Value).OfType<JsonObject>().Select(o => o[key.GetValue<string>()]).FirstOrDefault(n => n is not null);
            if (found is null)
            {
                lines.Add($"TODO(route-travel-file): the travel file has no dungeon '{key.GetValue<string>()}'");
                return (SpotRanking.NotKnownYet, lines, null, null);
            }

            foreach (var r in found["routes"]?.AsArray() ?? [])
            {
                lines.Add(string.Create(Inv, $"the travel file walks it: route '{r!["key"]}' from '{r["start"]}', {r["steps"]?.AsArray().Count ?? 0} portal steps, then a run of {r["run"]?["metres"]} m to {r["run"]?["to"]?["name"]}"));
            }

            var entries = dungeon?.Entries ?? [];
            var gate = entries.Select(e => e.MinLevel ?? 0).DefaultIfEmpty(0).Min();
            lines.Add(dungeon is null ? "its entry portal's level limits: no map" : string.Create(Inv, $"its entry portals: {string.Join("; ", entries.Select(e => $"{e.Name} (wcid {e.Wcid}) level {e.MinLevel ?? 0}{(e.MaxLevel is { } x and > 0 ? $" to {x}" : "+")}"))}"));
            var opens = entries.Any(e => (e.MinLevel ?? 0) <= her.Level && (e.MaxLevel is null or 0 || her.Level <= e.MaxLevel));
            return (opens ? SpotRanking.Passes : SpotRanking.Blocked, lines, null, gate);
        }

        var from = travel["from"] is JsonObject f ? (Cell(f["cell"]!), Point(f["point"]!)) : last;
        if (from is not { } here)
        {
            lines.Add("TODO(route-travel-start): the leg names no start and no leg before it ends anywhere known");
            return (SpotRanking.NotKnownYet, lines, null, null);
        }

        // The stops in order: the via places, then the leg's own goal (a place, an arrival, or the dungeon's arrival).
        var stops = (travel["via"]?.AsArray() ?? []).Select(v => v!.AsObject()).ToList();
        if (travel["to"] is JsonObject to)
        {
            stops.Add(to);
        }
        else if (dungeon is not null)
        {
            stops.Add(new JsonObject { ["arrival"] = $"0x{dungeon.Header.Arrival:X8}" });
        }
        else
        {
            lines.Add("TODO(route-travel-goal): the leg names no place and no dungeon map to go to");
            return (SpotRanking.NotKnownYet, lines, null, null);
        }

        var verdict = SpotRanking.Passes;
        var gateLevel = 0;
        var land = portals.Where(p => Surface(p.Cell, EmptyLand)).Select(p => p.Cell >> 16).Concat(portals.Where(p => Surface(p.Destination, EmptyLand)).Select(p => p.Destination >> 16)).ToHashSet();
        lines.Add(string.Create(Inv, $"from 0x{here.Cell:X8} ({here.Point.X:0.#}, {here.Point.Y:0.#}, {here.Point.Z:0.#}), at level {her.Level}"));
        const uint Goal = 0xFFFFFFFF;
        foreach (var stop in stops)
        {
            AutoRoute route;
            (uint Cell, Vector3 Point) end;
            (uint Cell, Vector3 Point)? door; // where the last walk ends: the place, or the portal into the arrival
            var all = portals;
            if (stop["arrival"] is { } arrival)
            {
                var cell = Cell(arrival);
                route = AutoGround.WayIn(all, here.Cell, here.Point, cell, her.Level, her.Quests ?? new HashSet<string>(), surface: surface);
                var into = all.Where(p => p.Destination == cell).ToArray();
                end = (cell, into.FirstOrDefault()?.DestinationPoint ?? default);
                door = into.Length > 0 ? (into[0].Cell, into[0].Point) : null;
            }
            else
            {
                var at = Point(stop["point"]!);
                var cell = GroundDraft.OutdoorCell(Cell(stop["cell"]!), at);
                all = [.. portals, new MapPortal(Goal, 0, $"the place ({stop["name"]?.GetValue<string>() ?? "goal"})", cell, at, Goal, at, null, null, null)];
                route = AutoGround.WayIn(all, here.Cell, here.Point, Goal, her.Level, her.Quests ?? new HashSet<string>(), surface: surface);
                end = (cell, at);
                door = end;
            }

            var label = stop["name"]?.GetValue<string>() ?? stop["arrival"]?.GetValue<string>() ?? "the goal";
            if (route.Refusal is { } refusal)
            {
                lines.Add(refusal);
                lines.AddRange(route.Shut.Select(s => "shut to her: " + s));

                // A walk over the land longer than the way-in's cap is not planned: named, and the next stop starts where it ends.
                if (door is { } d && Surface(here.Cell, land, surface) && Surface(d.Cell, land, surface))
                {
                    var metres = Vector2.Distance(Global(here.Cell, here.Point), Global(d.Cell, d.Point));
                    lines.Add(string.Create(Inv, $"TODO(route-long-walk): to {label}: a walk over the land of {metres:0} m in a straight line from 0x{here.Cell:X8} to 0x{d.Cell:X8}, longer than the way-in's cap of {AutoGround.WayInWalkCapMetres:0} m (AutoGround.WayIn); no portal chain shortens it, and the walk over the land is not planned"));
                    verdict = verdict == SpotRanking.Blocked ? verdict : SpotRanking.NotKnownYet;
                }
                else
                {
                    verdict = SpotRanking.Blocked;
                }

                here = end;
                continue;
            }

            foreach (var hop in route.Hops.Reverse())
            {
                var p = hop.Portal;
                if (p.Guid == Goal)
                {
                    lines.Add(string.Create(Inv, $"walk {hop.WalkMetres:0} m to {label} (a straight line, AutoGround.WayIn's hint)"));
                    continue;
                }

                gateLevel = Math.Max(gateLevel, p.MinLevel ?? 0);
                var summoned = (p.Guid & 0xF0000000u) == 0xF0000000u;
                lines.Add(string.Create(Inv, $"walk {hop.WalkMetres:0} m, then {(summoned ? "the summoned " : string.Empty)}{p.Name} (wcid {p.Wcid}{(summoned ? string.Empty : $", guid 0x{p.Guid:X8}")}) in 0x{p.Cell:X8} to 0x{p.Destination:X8}; level {p.MinLevel ?? 0}{(p.MaxLevel is { } x and > 0 ? $" to {x}" : "+")}"));
            }

            here = end;
        }

        return (verdict, lines, here, gateLevel);
    }

    /// <summary>Whether a cell is on the land, where global metres are meaningful: an outdoor cell (low word under 0x0100), or a building's cell in a landblock with a portal or an arrival outdoors or with a building in its dat record (AutoGround.WayIn's own rule).</summary>
    private static bool Surface(uint cell, IReadOnlySet<uint> land, Func<uint, bool>? built = null) => (cell & 0xFFFF) < 0x0100 || (built is null ? land.Contains(cell >> 16) : built(cell));

    /// <summary>A point in global metres: the landblock's index times 192 plus the local point (AutoGround's own measure).</summary>
    private static Vector2 Global(uint cell, Vector3 p) => new(((cell >> 24) * 192f) + p.X, (((cell >> 16) & 0xFF) * 192f) + p.Y);

    /// <summary>The map's doors with their weenies' lock and use, their rows' headings, and the levers and plates linked to them.</summary>
    private static List<RouteDoor> Doors(DungeonMap map, Facts facts)
    {
        var objects = map.Objects ?? [];
        var byGuid = objects.ToDictionary(o => o.Guid);
        var doors = new List<RouteDoor>();
        foreach (var o in objects.Where(o => o.Kind == "door"))
        {
            var heading = facts.Facing.TryGetValue(o.Guid, out var q) ? Vector3.Transform(Vector3.UnitY, q) with { Z = 0 } : Vector3.Zero;
            heading = heading.LengthSquared() > 1e-6f ? Vector3.Normalize(heading) : Vector3.Zero;
            doors.Add(new RouteDoor(o.Guid, o.Wcid, o.Name, o.Cell, o.Point, heading,
                facts.Locked.Contains(o.Wcid),
                facts.Ints.TryGetValue((o.Wcid, 38), out var resist) ? resist : null,
                facts.LockCodes.GetValueOrDefault(o.Wcid),
                !(facts.Ints.TryGetValue((o.Wcid, 16), out var usable) && usable == 1),
                facts.Resets.TryGetValue(o.Wcid, out var reset) ? reset : 30.0,
                [.. o.Links.Select(g => byGuid.TryGetValue(g, out var linked) ? linked : OutOfMap(g)).OfType<MapObject>()]));
        }

        return doors;

        // A lever or plate linked to the door whose cell the map holds no object of (its cell no room of the map): kept, so the route names where it stands.
        MapObject? OutOfMap(uint guid) => facts.Placed.TryGetValue(guid, out var row) && facts.Types.GetValueOrDefault(row.Wcid) is var type and (24 or 26)
            ? new MapObject(type == 24 ? "plate" : "lever", guid, row.Wcid, type == 24 ? "Pressure Plate" : "Lever", row.Cell, row.Point, [])
            : null;
    }

    private static (ushort Landblock, int Rooms, ushort[] Parts)? ReadHead(string file)
    {
        // The header and the parts are at the file's start: read enough to find them without parsing the whole map.
        using var stream = File.OpenRead(file);
        var buffer = new byte[Math.Min(64 * 1024, (int)stream.Length)];
        var read = stream.Read(buffer, 0, buffer.Length);
        var text = Encoding.UTF8.GetString(buffer, 0, read);
        var lb = System.Text.RegularExpressions.Regex.Match(text, "\"landblock\":(\\d+)");
        var rooms = System.Text.RegularExpressions.Regex.Match(text, "\"parts\":\\[\\{[^}]*\"rooms\":(\\d+)");
        var partsAt = text.IndexOf("\"parts\":[", StringComparison.Ordinal);
        var partsEnd = partsAt < 0 ? -1 : text.IndexOf(']', partsAt);
        ushort[] parts = partsEnd < 0 ? [] : [.. System.Text.RegularExpressions.Regex.Matches(text[partsAt..partsEnd], "\"landblock\":(\\d+)").Select(m => (ushort)int.Parse(m.Groups[1].Value, Inv))];
        return lb.Success ? ((ushort)int.Parse(lb.Groups[1].Value, Inv), rooms.Success ? int.Parse(rooms.Groups[1].Value, Inv) : 0, parts) : null;
    }

    private static uint[] Pack(string key) =>
        [.. key.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).SelectMany(p => p.Split('x') is [var w, var n] ? Enumerable.Repeat(uint.Parse(w, Inv), int.Parse(n, Inv)) : [uint.Parse(p, Inv)])];

    private static string[] Names(JsonNode? list) => list is JsonArray a ? [.. a.Select(x => x!.GetValue<string>())] : [];

    private static uint Cell(JsonNode node) => uint.Parse(node.GetValue<string>().Replace("0x", string.Empty, StringComparison.OrdinalIgnoreCase), NumberStyles.HexNumber, Inv);

    private static Vector3 Point(JsonNode node) => node.AsArray() is var a ? new Vector3(a[0]!.GetValue<float>(), a[1]!.GetValue<float>(), a[2]!.GetValue<float>()) : default;

    /// <summary>The world SQL's facts a route reads: doors' locks and use, rows' facings, and summoned portals' destinations and level limits.</summary>
    private sealed class Facts
    {
        public Dictionary<(uint Wcid, int Type), int> Ints { get; } = [];

        public HashSet<uint> Locked { get; } = [];

        public Dictionary<uint, string> LockCodes { get; } = [];

        public Dictionary<uint, double> Resets { get; } = [];

        public Dictionary<uint, Quaternion> Facing { get; } = [];

        public Dictionary<uint, (uint Cell, Vector3 Point)> Destinations { get; } = [];

        public Dictionary<uint, string> Names { get; } = [];

        /// <summary>Each weenie's PropertyString GeneratorEvent 34.</summary>
        public Dictionary<uint, string> GeneratorEvents { get; } = [];

        /// <summary>The event table: each event's state at world start.</summary>
        public Dictionary<string, int> Events { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Each weenie's PropertyFloat DefaultScale 39 and UseRadius 54 (and ResetInterval 11).</summary>
        public Dictionary<(uint Wcid, int Type), double> Floats { get; } = [];

        /// <summary>Each weenie's PropertyDataId Setup 1.</summary>
        public Dictionary<uint, uint> Setups { get; } = [];

        /// <summary>Each weenie's PropertyDataId SpellDID 28.</summary>
        public Dictionary<uint, uint> SpellDids { get; } = [];

        /// <summary>Each weenie's generator profiles (weenie_properties_generator): the creature made and its max_Create.</summary>
        public Dictionary<uint, List<(uint Wcid, int Max)>> Profiles { get; } = [];

        /// <summary>The placed rows of the legs' landblocks: weenie, cell and point by guid.</summary>
        public Dictionary<uint, (uint Wcid, uint Cell, Vector3 Point)> Placed { get; } = [];

        /// <summary>The weenie type of each creature (10), pressure plate (24) and switch (26).</summary>
        public Dictionary<uint, int> Types { get; } = [];

        /// <summary>The creature weenies (weenie type 10, Creature).</summary>
        public HashSet<uint> Creatures { get; } = [];

        /// <summary>The spell rows (ACE's <c>spell</c> table) a trap's cost reads.</summary>
        public Dictionary<uint, SpellRow> Spells { get; } = [];

        /// <summary>
        /// One pass over the dump: the rows of <paramref name="landblocks"/> (their facings), PropertyInt 16 ItemUseable, 38 ResistLockpick, 86 MinLevel, 87 MaxLevel, 145 GeneratorEndDestructionType, PropertyBool 3 Locked,
        /// PropertyString 12 LockCode, 34 GeneratorEvent, PropertyFloat 11 ResetInterval (ACE.Entity/Enum/Properties @95ef426d), the event table, and <paramref name="summoned"/>'s destinations (position type 2) and names.
        /// </summary>
        public static Facts Read(string zipPath, IReadOnlySet<ushort> landblocks, IReadOnlySet<uint> summoned)
        {
            using var zip = File.OpenRead(zipPath);
            var tables = WorldSqlDump.ReadZip(zip, new Dictionary<string, Func<SqlRow, bool>>(StringComparer.Ordinal)
            {
                ["landblock_instance"] = r => landblocks.Contains((ushort)((uint)r.L("obj_Cell_Id") >> 16)),
                ["weenie_properties_int"] = r => r.L("type") is 16 or 38 or 81 or 83 or 86 or 87 or 106 or 145,
                ["weenie_properties_d_i_d"] = r => r.L("type") is 1 or 28,
                ["weenie_properties_generator"] = _ => true,
                ["weenie"] = r => r.L("type") is 10 or 24 or 26,
                ["spell"] = _ => true,
                ["weenie_properties_bool"] = r => r.L("type") == 3,
                ["weenie_properties_string"] = r => r.L("type") is 12 or 34 || (r.L("type") == 1 && summoned.Contains((uint)r.L("object_Id"))),
                ["event"] = _ => true,
                ["weenie_properties_float"] = r => r.L("type") is 11 or 39 or 54,
                ["weenie_properties_position"] = r => r.L("position_Type") == 2 && summoned.Contains((uint)r.L("object_Id")),
            });
            IEnumerable<SqlRow> Rows(string t) => tables.TryGetValue(t, out var table) ? table.View() : [];
            var facts = new Facts();
            foreach (var r in Rows("weenie_properties_int"))
            {
                facts.Ints[((uint)r.L("object_Id"), (int)r.L("type"))] = (int)r.L("value");
            }

            foreach (var r in Rows("weenie_properties_bool"))
            {
                // A bit(1) value is dumped as one raw byte in quotes: 0x01 true, '\0' false.
                if (r.Raw("value") switch { long l => l != 0, string s => s.Length > 0 && s[0] != '\0' && s != "0", _ => false })
                {
                    facts.Locked.Add((uint)r.L("object_Id"));
                }
            }

            foreach (var r in Rows("weenie_properties_string"))
            {
                (r.L("type") switch { 12 => facts.LockCodes, 34 => facts.GeneratorEvents, _ => facts.Names })[(uint)r.L("object_Id")] = r.S("value") ?? string.Empty;
            }

            foreach (var r in Rows("event"))
            {
                facts.Events[r.S("name") ?? string.Empty] = (int)r.L("state");
            }

            foreach (var r in Rows("weenie_properties_float"))
            {
                facts.Floats[((uint)r.L("object_Id"), (int)r.L("type"))] = r.F("value");
                if (r.L("type") == 11)
                {
                    facts.Resets[(uint)r.L("object_Id")] = r.F("value");
                }
            }

            foreach (var r in Rows("landblock_instance"))
            {
                facts.Facing[(uint)r.L("guid")] = new Quaternion((float)r.F("angles_X"), (float)r.F("angles_Y"), (float)r.F("angles_Z"), (float)r.F("angles_W", 1));
                facts.Placed[(uint)r.L("guid")] = ((uint)r.L("weenie_Class_Id"), (uint)r.L("obj_Cell_Id"), new Vector3((float)r.F("origin_X"), (float)r.F("origin_Y"), (float)r.F("origin_Z")));
            }

            foreach (var r in Rows("weenie_properties_position"))
            {
                facts.Destinations[(uint)r.L("object_Id")] = ((uint)r.L("obj_Cell_Id"), new Vector3((float)r.F("origin_X"), (float)r.F("origin_Y"), (float)r.F("origin_Z")));
            }

            foreach (var r in Rows("weenie_properties_d_i_d"))
            {
                (r.L("type") == 1 ? facts.Setups : facts.SpellDids)[(uint)r.L("object_Id")] = (uint)r.L("value");
            }

            foreach (var r in Rows("weenie_properties_generator"))
            {
                var owner = (uint)r.L("object_Id");
                if (!facts.Profiles.TryGetValue(owner, out var list))
                {
                    facts.Profiles[owner] = list = [];
                }

                list.Add(((uint)r.L("weenie_Class_Id"), (int)r.L("max_Create", 1)));
            }

            foreach (var r in Rows("weenie"))
            {
                facts.Types[(uint)r.L("class_Id")] = (int)r.L("type");
                if (r.L("type") == 10)
                {
                    facts.Creatures.Add((uint)r.L("class_Id"));
                }
            }

            foreach (var r in Rows("spell"))
            {
                int? Maybe(string c) => r.IsNull(c) ? null : (int)r.L(c);
                facts.Spells[(uint)r.L("id")] = new SpellRow(r.S("name") ?? "(no name)", Maybe("base_Intensity") ?? 0, Maybe("variance") ?? 0, Maybe("num_Projectiles") ?? 0, Maybe("boost"), Maybe("damage_Type") ?? 0,
                    Maybe("number"), Maybe("max_Power") ?? 0, Maybe("align") ?? 0);
            }

            return facts;
        }
    }

    /// <summary>The columns of ACE's spell row a trap's cost reads.</summary>
    private sealed record SpellRow(string Name, int BaseIntensity, int Variance, int Projectiles, int? Boost, int DamageType, int? Number, int MaxPower, int Align);

    /// <summary>
    /// What each trap plate of <paramref name="map"/> fires (a plate that opens no door): the objects linked under it (each the parent of the plate's link, ACE PressurePlate.SetLinkProperties makes it the plate's ActivationTarget) and the
    /// plate's own generator, each read by its ActivationResponse (PropertyInt 83: CastSpell 0x1000 with its SpellDID, Generate 0x10000 with its profiles, at most MaxGeneratedObjects 81).
    /// </summary>
    private static Dictionary<uint, RouteTrap> Traps(DungeonMap map, Facts facts, IReadOnlyList<RouteDoor> doors, Lifestone.Data.Magic.SpellTableData? table)
    {
        var objects = map.Objects ?? [];
        var doorPlates = doors.SelectMany(d => d.Links).Select(l => l.Guid).ToHashSet();
        var traps = new Dictionary<uint, RouteTrap>();
        foreach (var plate in objects.Where(o => o.Kind == "plate" && !doorPlates.Contains(o.Guid)))
        {
            var fires = new List<TrapFire>();
            foreach (var o in objects.Where(o => o.Guid != plate.Guid && o.Links.Contains(plate.Guid)).Prepend(plate))
            {
                var response = facts.Ints.GetValueOrDefault((o.Wcid, 83));
                TrapSpell? spell = null;
                IReadOnlyList<uint>? spawns = null;
                if ((response & 0x1000) != 0 && facts.SpellDids.TryGetValue(o.Wcid, out var id) && facts.Spells.TryGetValue(id, out var row))
                {
                    var info = table?.Spells.GetValueOrDefault(id);
                    spell = new TrapSpell(id, info?.Name ?? row.Name, info is not null && info.Flags.HasFlag(Lifestone.Data.Magic.SpellFlags.Beneficial), info is null || info.Flags.HasFlag(Lifestone.Data.Magic.SpellFlags.Resistable),
                        row.Projectiles, row.BaseIntensity + row.Variance, row.Boost, row.DamageType, row.Number, row.Align, row.MaxPower);
                }

                if ((response & 0x10000) != 0 && facts.Profiles.TryGetValue(o.Wcid, out var profiles))
                {
                    var made = profiles.Where(p => facts.Creatures.Contains(p.Wcid)).SelectMany(p => Enumerable.Repeat(p.Wcid, Math.Max(1, p.Max)));
                    spawns = facts.Ints.TryGetValue((o.Wcid, 81), out var most) && most > 0 ? [.. made.Take(most)] : [.. made];
                }

                if (o == plate && spell is null && spawns is null)
                {
                    continue; // the plate only passes the step on to what is linked under it
                }

                fires.Add(new TrapFire(o.Guid, o.Wcid, o.Name, spell, facts.Ints.GetValueOrDefault((o.Wcid, 106)), spawns));
            }

            traps[plate.Guid] = new RouteTrap(plate, fires);
        }

        return traps;
    }

    /// <summary>Her figures a trap's cost reads, from her sheet (the simulator's <c>her</c>): Magic Defense and vitals with and without her enchantments, and her enchantments' spells, in her book or not.</summary>
    private static TrapHer? SheetOf(string? path, SpotHer her)
    {
        if (path is null || !File.Exists(path))
        {
            Console.Error.WriteLine("route: TODO(route-trap-sheet): no sheet of hers (--sheet), so no trap plate's cost to her is judged");
            return null;
        }

        var sheet = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        JsonObject? Named(string list, string name) => (sheet[list]?.AsArray() ?? []).OfType<JsonObject>().FirstOrDefault(n => string.Equals(n["name"]?.GetValue<string>(), name, StringComparison.OrdinalIgnoreCase));
        var md = Named("skills", "MagicDefense");
        var health = Named("vitals", "health");
        var mana = Named("vitals", "mana");
        var book = (sheet["spells"]?.AsArray() ?? []).Select(s => s!.GetValue<uint>()).ToHashSet();
        var buffs = (sheet["enchantments"]?.AsArray() ?? []).OfType<JsonObject>().Select(e => e["spell"]!.GetValue<uint>()).Distinct().ToArray();
        var rest = her.Kills.Values.Select(k => k.ManaPerSecond).OfType<double>().Where(r => r > 0).DefaultIfEmpty(0).Min();
        return new TrapHer(md?["current"]?.GetValue<int>() ?? 0, md?["base"]?.GetValue<int>() ?? 0, health?["max"]?.GetValue<double>() ?? her.MaxHealth ?? 0, health?["base"]?.GetValue<double>() ?? 0,
            mana?["max"]?.GetValue<double>() ?? 0, buffs.Count(book.Contains), buffs.Count(b => !book.Contains(b)), rest > 0 ? rest : null);
    }
}
