using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Tests.Session.Grounds.Maps;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;
using Lifestone.Tests.Shared;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Quests;

/// <summary>
/// Every way of the Sword of Lost Light walked by his body on the retail dats, among the doors the pinned world SQL places and with the keys the steps before have given him (docs/wayfinding.md, "Doors she holds the key of"): each
/// dungeon from its portal's landing through its steps and out, the same after a death with what he holds, and each portal of the file's own travel from every place a trip meets it. The planner draws each way and his ghost's pilot takes
/// the drops and the jump.
/// </summary>
[Trait("Tier", "Exhaustive")]
public sealed class LostLightWalkDatTests(DatSetFixture fixture, MapWorldFixture sql, ITestOutputHelper output) : IClassFixture<DatSetFixture>, IClassFixture<MapWorldFixture>
{
    /// <summary>
    /// His Run, Jump and health under the bot's round at the levels the quest's band begins and ends with (tools\fight-sim.ps1 her on the build of docs/hazzard.md, <c>--build-buffs bot</c>). Jump is half of his Strength and Coordination
    /// there and the 45 the round adds to it as to Run.
    /// </summary>
    private static readonly IReadOnlyDictionary<int, (int Run, int Jump, int Health)> Sheets = new Dictionary<int, (int, int, int)> { [22] = (166, 240, 115), [59] = (297, 303, 205) };

    /// <summary>How near its goal a walk to a creature or a chest must end, and how near a portal one to it, in metres (<see cref="PortalKeepOff.TouchMetres"/> is the portal's own).</summary>
    private const float AtTheGoalMetres = 1.5f;

    private static readonly ConcurrentDictionary<DatSet, (PhysicsGeometryLibrary Geometry, DatAnimationSource Animations, LandblockCollisionBuilder Builder, CellStructureLibrary Structures)> Shared = new();

    private static Quest Quest => QuestCatalog.Get("sword-of-lost-light");

    private static TravelRoutes Routes => TravelRoutes.For(CharacterRole.Fighter);

    /// <summary>A walk: its goals one after another, each from where the one before ended, and the portal it goes out by.</summary>
    private sealed record Way(string Name, uint From, Vector3 At, IReadOnlyList<(QuestStep Step, IReadOnlySet<uint> Keys)> Goals, TravelEdge? Out, IReadOnlySet<uint> KeysOut);

    /// <summary>Every way at the first level; those of the two dungeons with drops and a jump at the last one too.</summary>
    public static TheoryData<string, int> Names()
    {
        var rows = new TheoryData<string, int>();
        foreach (var name in AllNames())
        {
            rows.Add(name, 22);
            if (name.StartsWith("The Carved Cave", StringComparison.Ordinal) || name.StartsWith("The Halls", StringComparison.Ordinal))
            {
                rows.Add(name, 59);
            }
        }

        return rows;
    }

    internal static IEnumerable<string> AllNames() => Ways().Select(w => w.Name);

    [RequiresDatsTheory]
    [MemberData(nameof(Names))]
    public void His_body_walks_it(string name, int level)
    {
        foreach (var (leg, walk) in Walk(fixture.Dats, sql, name, Sheets[level]))
        {
            output.WriteLine(Line(leg, walk));
            Assert.True(walk.Touched || (walk.State == NavRunState.Arrived && walk.LeftMetres <= AtTheGoalMetres), Line(leg, walk));
            Assert.All(walk.DoorsUnlocked, door => Assert.NotNull(QuestCatalog.LockedDoors(CharacterRole.Fighter)[door].Key));
            Assert.Equal(0, walk.DoorUsesBeyondReach);
        }
    }

    internal static string Line(string leg, OfflineWalkResult walk) => string.Create(CultureInfo.InvariantCulture,
        $"{leg}: {(walk.Touched ? "touched" : walk.State?.ToString() ?? "none")} {walk.WalkedMetres:0} m in {walk.SimSeconds:0} s, rungs {walk.Rungs}, refused {walk.ConfirmFailures}, doors used {walk.DoorsUsed.Count} opened {walk.DoorsOpened} unlocked [{string.Join(" ", walk.DoorsUnlocked.Select(d => d.ToString("X8", CultureInfo.InvariantCulture)))}], left {walk.LeftMetres:0.0} m, end 0x{walk.EndCellId:X8} ({walk.End.Origin.X:0.0},{walk.End.Origin.Y:0.0},{walk.End.Origin.Z:0.0}) {walk.Reason} {string.Join("; ", walk.RefusedWhy)}");

    /// <summary>The walks of the way named <paramref name="name"/>, each from where the one before ended; it stops at the first that does not arrive.</summary>
    internal static IEnumerable<(string Leg, OfflineWalkResult Walk)> Walk(DatSet dats, MapWorldFixture sql, string name, (int Run, int Jump, int Health) sheet)
    {
        var way = Ways().Single(w => w.Name == name);
        var at = Landed(dats, way.From, way.At);
        foreach (var (step, keys) in way.Goals)
        {
            var place = step.Place!;
            var walk = Walk(dats, sql, step.What, at, GoalOf(sql, step, place), null, keys, sheet);
            yield return (step.What, walk);
            if (walk.State != NavRunState.Arrived)
            {
                yield break;
            }

            at = walk.End;
        }

        if (way.Out is { } edge)
        {
            var portal = new NavPoint(edge.Cell & 0xFFFF0000u, edge.Origin);
            yield return (edge.Key, Walk(dats, sql, edge.Key, at, NavGoal.ToPoint(portal, edge.Cell), portal, way.KeysOut, sheet));
        }
    }

    /// <summary>The step's goal as its walk takes it: a chest the world SQL places there is walked up to for its Use, whichever side he comes from; a creature is met at its spawn point.</summary>
    private static NavGoal GoalOf(MapWorldFixture sql, QuestStep step, QuestPlace place)
    {
        var point = new NavPoint(place.Cell & 0xFFFF0000u, place.Point!.Value);
        var placed = sql.World!.Placed((ushort)(place.Cell >> 16)).Where(o => o.Wcid == step.Target?.Wcid).ToArray();
        return placed is [var chest] ? NavGoal.ToObject(chest.Guid, NavMap.FromCellFrame(chest.At), (float)QuestStepLeg.UseRange, needSight: false, place.Cell) : NavGoal.ToPoint(point, place.Cell);
    }

    private static OfflineWalkResult Walk(DatSet dats, MapWorldFixture sql, string name, CellFrame from, NavGoal goal, NavPoint? touch, IReadOnlySet<uint> keys, (int Run, int Jump, int Health) sheet)
    {
        var (geometry, animations, builder, _) = Of(dats);
        var locked = QuestCatalog.LockedDoors(CharacterRole.Fighter);
        var to = JourneyLegPlanner.GoalCellOf(goal);
        var log = new RecordingLogSink();
        return new OfflineWalkRig(dats, geometry, animations, builder.Build, log).Walk(new OfflineWalkRequest(name, from, goal, 900)
        {
            RunSkill = sheet.Run,
            JumpSkill = sheet.Jump,
            PilotHealth = sheet.Health,
            Placed = (sql.World ?? throw new InvalidOperationException("the pinned world SQL is not on this machine")).Placed,
            Keys = door => locked.TryGetValue(door, out var l) && l.Key is { } k && keys.Contains(k.Wcid) ? k.Wcid : null,
            TouchAt = touch,
            JourneyKeepOff = true,
            PathSource = map =>
            {
                var planner = new JourneyLegPlanner(dats);
                var source = planner.SourceFor(from.CellId, to, map);
                JourneyLegPlanner.CrossBesideFurniture(source, CharacterRole.Fighter);
                planner.GiveDungeonLegs(source, from.CellId, to, () => (sheet.Run, sheet.Jump), log, "walk", sillJumps: CharacterRole.Fighter.JumpsSills);
                planner.ShutLockedDoors(source, locked, k => keys.Contains(k.Wcid), _ => false);
                return source;
            },
        });
    }

    private static (PhysicsGeometryLibrary Geometry, DatAnimationSource Animations, LandblockCollisionBuilder Builder, CellStructureLibrary Structures) Of(DatSet dats) => Shared.GetOrAdd(dats, d =>
    {
        var geometry = new PhysicsGeometryLibrary(d);
        return (geometry, new DatAnimationSource(d), new LandblockCollisionBuilder(d, geometry), new CellStructureLibrary(d));
    });

    /// <summary>
    /// Where the server puts him down: the point of the portal's row, in the first cell of the landblock in id order that holds it (<c>WorldObject.AdjustDungeonCells</c>, WorldObjects/WorldObject.cs:745-763 @95ef426d). The rows of the
    /// Shoushi Grotto and the Dungeon Manor name cells that do not.
    /// </summary>
    private static CellFrame Landed(DatSet dats, uint cell, Vector3 at)
    {
        if (LandDefs.IsEnvCell(cell))
        {
            var cells = LandblockCellSet.Load(Of(dats).Structures, new LandblockCoord((byte)(cell >> 24), (byte)(cell >> 16)));
            cell = cells.Ids.Order().FirstOrDefault(id => cells.Contains(cells.GetCell(id)!, at + new Vector3(0f, 0f, 0.05f)), cell);
        }

        return new CellFrame(cell, new AcFrame(at, Quaternion.Identity));
    }

    private static IEnumerable<Way> Ways()
    {
        var steps = Quest.Steps;
        var keys = new HashSet<uint>();
        var visits = new List<(ushort Landblock, List<(QuestStep, IReadOnlySet<uint>)> Goals, IReadOnlySet<uint> Keys)>();
        foreach (var step in steps)
        {
            if (step.Kind == QuestStepKind.PickUp)
            {
                keys.Add(step.Item!.Wcid!.Value);
                visits[^1] = visits[^1] with { Keys = new HashSet<uint>(keys) };
                continue;
            }

            var landblock = (ushort)(step.Place!.Cell >> 16);
            if (visits.Count == 0 || visits[^1].Landblock != landblock)
            {
                visits.Add((landblock, [], new HashSet<uint>(keys)));
            }

            if (visits[^1].Goals.Count == 0 || visits[^1].Goals[^1].Item1.Place!.Cell != step.Place.Cell)
            {
                visits[^1].Goals.Add((step, new HashSet<uint>(keys)));
            }
        }

        // Each dungeon through its steps, then on by the portal the next trip takes; and again from its landing to each later step, as after a death.
        for (var v = 0; v < visits.Count; v++)
        {
            var here = Routes.PlaceAt(visits[v].Landblock)!;
            var into = Routes.Edge("into-" + here.Key);
            var next = v + 1 < visits.Count ? Routes.Edge("into-" + Routes.PlaceAt(visits[v + 1].Landblock)!.Key) : null;
            var exit = next is null ? null : next.From == here.Key ? next : Routes.Edge("out-of-" + here.Key);
            yield return new Way(here.Name, into.DestCell, into.DestOrigin, visits[v].Goals, exit, visits[v].Keys);
            foreach (var goal in visits[v].Goals.Skip(1))
            {
                yield return new Way($"{here.Name}, back to go {goal.Item1.What}", into.DestCell, into.DestOrigin, [goal], null, visits[v].Keys);
            }

            if (exit is not null && visits[v].Goals.Count > 1)
            {
                yield return new Way($"{here.Name}, back to {exit.Name}", into.DestCell, into.DestOrigin, [], exit, visits[v].Keys);
            }
        }

        // The portals of the file's own travel and the ways back to the town network, from every landing that leads to them.
        var own = Routes.Edges.Where(e => TravelRoutes.Default.Edges.All(d => d.Key != e.Key)).ToList();
        var outside = own.Where(e => !LandDefs.IsEnvCell(e.Cell) || Routes.PlaceAt((ushort)(e.Cell >> 16))!.Key is not { } p || !(p.StartsWith("lost-light-", StringComparison.Ordinal) || p is "carved-cave" or "halls-of-the-lost-light"));
        var back = Routes.Edges.Where(e => e.To == "town-network" && own.All(o => o.Key != e.Key) && own.Any(o => o.To == e.From));
        foreach (var edge in outside.Concat(back))
        {
            foreach (var into in Routes.Edges.Where(e => e.To == edge.From && (own.Contains(edge) || own.Contains(e))).DistinctBy(e => (e.DestCell, e.DestOrigin)))
            {
                yield return new Way($"{edge.Key} from {into.Key}", into.DestCell, into.DestOrigin, [], edge, keys);
            }
        }
    }
}
