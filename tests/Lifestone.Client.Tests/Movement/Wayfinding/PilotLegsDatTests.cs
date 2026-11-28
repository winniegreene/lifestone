using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World.Cells;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// The pilot's jump and drop legs on the dats (docs/wayfinding.md, "Jump and drop legs"): each leg's keys planned on the ghost of her body and played on it, every step where the plan put it, on recorded cells of the Lady
/// Aerfalle quest's dungeons. The legs' points are the dungeon maps' ways (the maps run of 2026-11-28, cache/dungeon-fit/maps/8066cab90597): run-up, brink and landing of a pit; a drop's start inside the doorway and where the
/// map's body came to rest. Her Run 322 and Jump 352 are Qwinnie's at level 80 with her buffs (cache/dungeon-fit/runs/Qwinnie/346b81521fec/kills.json, run_skill and jump_skill). Skipped without the dats.
/// </summary>
public sealed class PilotLegsDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const int HerRun = 322, HerJump = 352;

    /// <summary>Crater Caves' pit to the Pyreal Forge Bellows (7411, in 0x019A010E): the map's way 0x019A010C to 0x019A010E, need 10.92 m.</summary>
    private static readonly PilotLeg BellowsJump = new(PilotLegKind.RunningJump, "crater pit", 0x019A010C, new(150f, -81f, -78f), 0x019A010E, new(150f, -96.5f, -78f))
    {
        Brink = new Vector3(150f, -85f, -78f),
        NeedMetres = 10.915556f,
    };

    /// <summary>The Lower Reservoir's 18 m drop, 0x02ED0153 to the ledge 0x02ED0115 (the map's drop way, 17.95 m).</summary>
    private static readonly PilotLeg LedgeDrop = new(PilotLegKind.Drop, "reservoir shaft", 0x02ED0153, new(35.7f, -10f, -101.995f), 0x02ED0115, new(33.8f, -10f, -119.947f));

    private OfflineWalker Walker(ushort landblock, int run, int jump)
    {
        var geometry = new PhysicsGeometryLibrary(fixture.Dats);
        var builder = new LandblockCollisionBuilder(fixture.Dats, geometry, new CellStructureLibrary(fixture.Dats));
        var physics = new PhysicsWorld();
        physics.Attach(builder.Build(new LandblockCoord((byte)(landblock >> 8), (byte)(landblock & 0xFF))));
        var walker = OfflineWalker.Create(fixture.Dats, physics, NullLogSink.Instance, new OfflinePlayerWeenie(run, jump), geometry);
        physics.UseTime(0.0);
        return walker;
    }

    private LegProof Prove(PilotLeg leg, int run = HerRun, int jump = HerJump)
    {
        var clock = 0.0;
        var proof = PilotLegs.Prove(Walker((ushort)(leg.FromCell >> 16), run, jump), leg, ref clock);
        output.WriteLine(proof.Line);
        return proof;
    }

    /// <summary>
    /// A gap jumped: her running jump over Crater Caves' pit lands in the bellows' room, every step of the body where the ghost's plan put it. Her full bar flies 21.31 m over a gap that needs 10.92, past the far room, so the
    /// plan lets go earlier on the bar; the release is at the brink.
    /// </summary>
    [RequiresDatsFact]
    public void A_gap_is_jumped_on_the_plan_made_on_her_ghost()
    {
        var proof = Prove(BellowsJump);
        Assert.True(proof.Walked, proof.Why);
        Assert.Equal(0, proof.Differences);
        Assert.Equal(0x019A010Eu, proof.EndCell);
        Assert.True(proof.FlightMetres > 10f, $"flight {proof.FlightMetres:0.00} m");
        Assert.InRange(proof.Bar, 0.3f, 1f);
        Assert.Equal(0.0, proof.FallDamage);
        Assert.Contains(proof.Plan, s => s.Keys.Jump);
        Assert.Contains(proof.Plan, s => s.Keys.Forward && s.Keys.Run);
    }

    /// <summary>She starts facing away from the pit: the plan begins with a turn in place on the ghost, and the jump still lands.</summary>
    [RequiresDatsFact]
    public void A_leg_begun_facing_away_turns_in_place_first()
    {
        var proof = Prove(BellowsJump with { Facing = new Vector2(0f, 1f) });
        Assert.True(proof.Walked, proof.Why);
        Assert.Equal(0, proof.Differences);
        Assert.Contains(proof.Plan.TakeWhile(s => !s.Keys.Forward), s => s.Keys.Turn != 0);
    }

    /// <summary>A gap too wide: the same pit for a body with Run 23 and Jump 98 (a full-bar flight of 5.88 m, <c>JumpReach</c>) is refused before a key, with both numbers.</summary>
    [RequiresDatsFact]
    public void A_gap_too_wide_for_her_is_refused_with_its_numbers()
    {
        var proof = Prove(BellowsJump, run: 23, jump: 98);
        Assert.False(proof.Walked);
        Assert.StartsWith("leg-reach:", proof.Why, StringComparison.Ordinal);
        Assert.Contains("10.92 m", proof.Why, StringComparison.Ordinal);
        Assert.Contains("5.88 m", proof.Why, StringComparison.Ordinal);
        Assert.Empty(proof.Plan);
    }

    /// <summary>
    /// A drop with its falling damage counted: the 18 m drop onto the Lower Reservoir's ledge is a hop off the brink whose fall the body ends on the ledge; her landing speed past ACE's 15.75 m/s does damage
    /// (Player.HandleFallingDamage), counted from the body's own speed.
    /// </summary>
    [RequiresDatsFact]
    public void A_drop_lands_on_the_ledge_and_counts_its_falling_damage()
    {
        var proof = Prove(LedgeDrop);
        Assert.True(proof.Walked, proof.Why);
        Assert.Equal(0x02ED0115u, proof.EndCell);
        Assert.Equal(0, proof.Differences);
        Assert.True(proof.LandingSpeed > 15.75f, $"landing {proof.LandingSpeed:0.00} m/s");
        Assert.Equal(FallingDamage.AtSpeed(proof.LandingSpeed), proof.FallDamage, 6);
        Assert.InRange(proof.FallDamage, 1.0, 264.0 / 2);
    }

    /// <summary>A one-way drop is not climbed back: from the Reservoir's lower room 0x02EE0101 to the doorway 6 m above it (0x02EE0103) no hop comes to rest up there, and the leg is refused by name.</summary>
    [RequiresDatsFact]
    public void A_one_way_drop_is_not_climbed_back()
    {
        var down = Prove(new PilotLeg(PilotLegKind.Drop, "reservoir down", 0x02EE0103, new(170f, -134.75f, -71.995f), 0x02EE0101, new(170f, -133.3f, -77.995f)));
        Assert.True(down.Walked, down.Why);
        var back = Prove(new PilotLeg(PilotLegKind.Drop, "reservoir back up", 0x02EE0101, new(170f, -133.3f, -77.995f), 0x02EE0103, new(170f, -134.75f, -71.995f)) { Level = true });
        Assert.False(back.Walked);
        Assert.StartsWith("leg-no-landing:", back.Why, StringComparison.Ordinal);
    }

    /// <summary>
    /// Tenkarrdun Foundry's trap corridor (z -66, x 20): a body stands in 0x0116018E to y -70.5 and again in 0x0116018F from y -79.5, over a hole into the hall 5.9 m below (the stand scan of 2026-11-28). Her running jump from
    /// the corridor lands past it in 0x0116018F, the way to the Smithing Golem.
    /// </summary>
    [RequiresDatsFact]
    public void The_Foundrys_trap_corridor_is_jumped()
    {
        var proof = Prove(new PilotLeg(PilotLegKind.Drop, "trap corridor", 0x0116018E, new(20f, -69f, -66f), 0x0116018F, new(20f, -81.5f, -66f)) { Level = true });
        Assert.True(proof.Walked, proof.Why);
        Assert.Equal(0x0116018Fu, proof.EndCell);
        Assert.True(proof.FlightMetres > 9f, $"flight {proof.FlightMetres:0.00} m");
    }
}
