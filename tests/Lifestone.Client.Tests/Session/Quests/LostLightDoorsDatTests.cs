using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;

namespace Lifestone.Client.Tests.Session.Quests;

/// <summary>The locked doors of the Sword of Lost Light in the plan of a walk: shut without their key, a way with it, and open from behind (docs/wayfinding.md, "Doors she holds the key of").</summary>
public sealed class LostLightDoorsDatTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    /// <summary>His Run and Jump under the bot's round at level 22, the first of the quest's band (<see cref="LostLightWalkDatTests"/>).</summary>
    private const int Run = 166, Jump = 240;

    private const uint Small = 1421, Odd = 1422, Rusty = 1423, Old = 1424, Plain = 1425, Strange = 1426, Carved = 2617, SmallCarved = 2618, Silvery = 3610;

    private static readonly uint[] Outer = [Small, Odd, Rusty, Old, Plain, Strange];

    private static JourneyLegPlanner? _planner; // one for the class: it keeps each dungeon's legs, which take seconds to work out

    private static IReadOnlyDictionary<uint, LockedDoor> Doors => QuestCatalog.LockedDoors(CharacterRole.Fighter);

    /// <summary>To the chest or the creature that has what a step takes, from its dungeon's landing: with every key of the way there is one, and with any one of them lacking there is none.</summary>
    [RequiresDatsTheory]
    [InlineData(2617, new uint[0])]
    [InlineData(2618, new uint[] { Carved })]
    [InlineData(3610, new uint[] { Carved, SmallCarved })]
    [InlineData(24598, new uint[] { Small, Odd, Rusty, Old, Plain, Strange, Silvery })]
    public void A_walk_needs_each_key_of_its_doors(int taken, uint[] keys)
    {
        var step = QuestCatalog.Get("sword-of-lost-light").Steps.First(s => s.Item?.Wcid == taken);
        var place = QuestCatalog.Get("sword-of-lost-light").Steps[step.Index - 1].Place!;

        Assert.True(Reaches(place, keys));
        Assert.All(keys, key => Assert.False(Reaches(place, [.. keys.Where(k => k != key)]), $"without {key}"));
    }

    /// <summary>
    /// The planks over the Carved Cave's shaft, both ways: his body lands across them from the jump's start and from as far beside it as the walk to it may end, at a beginner's Run and at each of the band's. The far doorway is low: a bar
    /// that fills from the first step strikes the wall over it from some of these places, and the late key does not.
    /// </summary>
    [RequiresDatsFact]
    public void The_jump_over_the_shaft_lands_from_beside_its_start()
    {
        var geometry = new PhysicsGeometryLibrary(fixture.Dats);
        var animations = new DatAnimationSource(fixture.Dats);
        var cave = new LandblockCollisionBuilder(fixture.Dats, geometry).Build(new LandblockCoord(0x01, 0x8F));
        var search = new DungeonLegs(fixture.Dats) { SillJumps = true };
        foreach (var (run, jump) in new[] { (60, 40), (Run, Jump), (206, 260), (250, 280), (297, 303) })
        {
            var jumps = search.For(0x018F, run, jump, out _).Where(l => l.LateCharge).ToArray();
            Assert.Equal([(0x018F0227u, 0x018F0235u), (0x018F0235u, 0x018F0227u)], jumps.Select(l => (l.FromCell, l.ToCell)).Order());
            foreach (var leg in jumps)
            {
                var (ahead, aside) = (new Vector3(leg.Direction, 0f), new Vector3(-leg.Direction.Y, leg.Direction.X, 0f));
                float[] beside = [-PilotLegs.ApproachMetres, 0f, PilotLegs.ApproachMetres];
                Assert.All(beside.SelectMany(a => beside.Select(b => leg.Start + (ahead * a) + (aside * b))), start =>
                {
                    var proof = MapWayLegs.ProveFresh(fixture.Dats, geometry, animations, cave, new OfflinePlayerWeenie(run, jump), leg with { Start = start });
                    Assert.True(proof.Walked, $"Run {run}, Jump {jump} from {start}: {proof.Line}");
                });
            }
        }
    }

    /// <summary>
    /// The turn at the jump's start rests up to 3 degrees off its line, and from some places the run-up then strikes a jamb of the doorway. Planned again a little nearer or farther along the line, one of them lands from every
    /// rest: nine places round each sill jump's start and two beside the shaft where a walk has ended, faced every 15 degrees, at the skills of the quest's first level and of level 41 under the bot's round.
    /// </summary>
    [RequiresDatsTheory]
    [Trait("Tier", "Exhaustive")]
    [InlineData(Run, Jump)]
    [InlineData(249, 347)]
    public void The_jump_over_the_shaft_is_planned_from_wherever_he_rests(int run, int jump)
    {
        var geometry = new PhysicsGeometryLibrary(fixture.Dats);
        var animations = new DatAnimationSource(fixture.Dats);
        var cave = new LandblockCollisionBuilder(fixture.Dats, geometry).Build(new LandblockCoord(0x01, 0x8F));
        var weenie = new OfflinePlayerWeenie(run, jump);
        var options = new MovementOptions { RunByDefault = true };
        var (tried, again) = (0, 0);
        foreach (var leg in new DungeonLegs(fixture.Dats) { SillJumps = true }.For(0x018F, run, jump, out _).Where(l => l.LateCharge))
        {
            var (ahead, aside) = (new Vector3(leg.Direction, 0f), new Vector3(-leg.Direction.Y, leg.Direction.X, 0f));
            List<Vector3> rests = [.. from a in new[] { -1f, 0f, 1f } from b in new[] { -1f, 0f, 1f } select leg.Start + (ahead * a) + (aside * b)];
            if (leg.FromCell == 0x018F0227u)
            {
                rests.AddRange([new Vector3(22.661f, -16.653f, 0.005f), new Vector3(23.436f, -18.54f, 0.005f)]);
            }

            foreach (var rest in rests)
            {
                for (var facing = 0; facing < 360; facing += 15)
                {
                    var physics = new PhysicsWorld();
                    physics.Attach(cave);
                    var walker = OfflineWalker.Create(fixture.Dats, physics, NullLogSink.Instance, weenie, geometry, animations, options: options);
                    physics.UseTime(0.0);
                    if (!walker.Place(new CellFrame(leg.FromCell, new AcFrame(rest, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, facing * MathF.PI / 180f)))))
                    {
                        continue;
                    }

                    GhostBody Ghost() => new(walker.World, walker.Controller, walker.Weenie);
                    var trunk = Ghost();
                    trunk.CopyFrom(walker.Controller);
                    var plan = PilotLegs.PlanWhereSheStands(Ghost, trunk, leg, null);
                    Assert.True(plan.Refused is null, $"0x{leg.FromCell:X8} {rest} facing {facing}: {plan.Refused}");
                    tried++;
                    again += plan.Leg.Start == leg.Start ? 0 : 1;
                }
            }
        }

        Assert.True(tried > 0 && again > 0, $"{tried} rests planned, {again} of them from another start");
    }

    /// <summary>
    /// A door that shuts behind him opens again for one who comes from inside, whatever its lock (ACE Door.cs <c>ActOnUse</c>): from the Guardian's room to the portal to the surface before its door he needs no key, and back he does.
    /// </summary>
    [RequiresDatsFact]
    public void A_door_that_shuts_behind_him_keeps_him_nowhere()
    {
        var guardian = QuestCatalog.Get("sword-of-lost-light").Steps[^2].Place!;
        var (surface, at) = (0x01CE012Cu, new Vector3(50, -110, -18)); // SELECT obj_Cell_Id, origin FROM landblock_instance WHERE guid = 0x701CE014 (weenie 1431, Surface)

        Assert.True(Reaches(guardian.Cell, guardian.Point!.Value, surface, at, []));
        Assert.False(Reaches(surface, at, guardian.Cell, guardian.Point.Value, []));
        Assert.True(Reaches(surface, at, guardian.Cell, guardian.Point.Value, [Silvery]));
    }

    /// <summary>The live read: the keys in his packs, and the doors he sees standing open or unlocked.</summary>
    [RequiresDatsFact]
    public void The_plan_reads_his_keys_and_the_doors_in_sight()
    {
        var rig = new QuestRig(level: 35);
        rig.Session.State.Policy = Policies.Swordsman();
        var landing = TravelRoutes.For(CharacterRole.Fighter).Edge("into-carved-cave");
        var planner = new JourneyLegPlanner(fixture.Dats);
        var source = planner.SourceFor(landing.DestCell, landing.DestCell, new NavMap());
        string Barred() => planner.ShutLockedDoors(source, rig.Session)!;

        var all = Doors.Values.Count(d => d.At.CellId >> 16 == landing.DestCell >> 16);
        Assert.Contains($": {all} without their key", Barred(), StringComparison.Ordinal);
        rig.PackItem(0x80008000, Carved, "Carved Key");
        Assert.Contains($": {all - Doors.Values.Count(d => d.Key?.Wcid == Carved)} without their key", Barred(), StringComparison.Ordinal);

        rig.Session.State.Policy = Policies.Climber();
        Assert.Null(planner.ShutLockedDoors(source, rig.Session));
    }

    private bool Reaches(QuestPlace place, uint[] keys)
    {
        var landing = TravelRoutes.For(CharacterRole.Fighter).Edges.First(e => e.DestCell >> 16 == place.Cell >> 16 && e.Key.StartsWith("into-", StringComparison.Ordinal));
        return Reaches(landing.DestCell, landing.DestOrigin, place.Cell, place.Point!.Value, keys);
    }

    private bool Reaches(uint from, Vector3 at, uint to, Vector3 point, uint[] keys)
    {
        var planner = _planner ??= new JourneyLegPlanner(fixture.Dats);
        var source = planner.SourceFor(from, to, new NavMap());
        JourneyLegPlanner.CrossBesideFurniture(source, CharacterRole.Fighter);
        Assert.NotNull(planner.GiveDungeonLegs(source, from, to, () => (Run, Jump), new RecordingLogSink(), "walk", sillJumps: CharacterRole.Fighter.JumpsSills)); // the drops and the jump of the way, as the live walk is given them
        Assert.NotNull(planner.ShutLockedDoors(source, Doors, k => keys.Contains(k.Wcid), _ => false));
        var path = source.Plan(new CellFrame(from, new AcFrame(at, Quaternion.Identity)), NavGoal.ToPoint(new NavPoint(to & 0xFFFF0000u, point), to), new NavScars());
        return path.Status == NavPathStatus.Found;
    }
}
