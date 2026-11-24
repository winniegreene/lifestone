using System.Numerics;
using Lifestone.Client.Avatars;

namespace Lifestone.Client.Tests.Avatars;

/// <summary>
/// The barber's local effects at Apply on an avatar (<see cref="AvatarSet.BarberLocalEffects"/>; <c>gmBarberUI::ListenToElementMessage</c>, 11.6096 0x004DFEF0): the particles destroyed
/// (<c>CPhysicsObj::destroy_particle_manager</c> 0x00511820), the Setup's script played by id, and the motion table logged as not swapped. The held orb of the held-item rig stands in for an object
/// with a scripted emitter (a Setup from the rig, no creature in any fight).
/// </summary>
public sealed class BarberLocalEffectsTests
{
    private const uint Holder = 7;
    private const uint Orb = 9;
    private static readonly AvatarViewer Viewer = new(AvatarRig.At(new Vector3(32, 28, 2)));

    [Fact]
    public void Apply_destroys_the_emitters_plays_the_script_and_names_the_motion_table_it_cannot_swap()
    {
        var log = new RecordingLogSink();
        var set = new AvatarSet(HeldItemRig.Sources(), log);
        set.Create(AvatarRig.HumanAt(Holder, new Vector3(30, 30, 0)) with { SetupId = HeldItemRig.Human }, now: 0);
        set.Create(new AvatarCreate { Guid = Orb, SetupId = HeldItemRig.OrbSetup, ParentGuid = Holder, ParentLocation = 1, PhysicsState = AvatarStateBits.LightingOn }, now: 0);
        var orb = set.All.Single(a => a.Guid == Orb).Body;
        for (var i = 1; i <= 10; i++)
        {
            set.Advance(i / 30.0, Viewer, long.MaxValue);
        }

        Assert.Equal(1, orb.Effects.Particles.Count); // the Setup's default script made its emitter

        Assert.Equal(AvatarApply.Applied, set.BarberLocalEffects(Orb, 0, destroyParticles: true, scriptId: 0)); // no flame, no crown: no script
        Assert.Equal(0, orb.Effects.Particles.Count);
        Assert.False(orb.EmittersStopped); // still in the world: a later script may make emitters again

        Assert.Equal(AvatarApply.Applied, set.BarberLocalEffects(Orb, 0, destroyParticles: true, scriptId: orb.Setup.DefaultScriptId)); // the Setup's script: the emitter comes back
        for (var i = 11; i <= 20; i++)
        {
            set.Advance(i / 30.0, Viewer, long.MaxValue);
        }

        Assert.Equal(1, orb.Effects.Particles.Count);

        Assert.Equal(AvatarApply.Applied, set.BarberLocalEffects(Orb, 0x0900020Bu, destroyParticles: false, scriptId: 0)); // an Empyrean's float table (ACE's EmpyreanMaleFloatMotionDID)
        Assert.Equal(1, orb.Effects.Particles.Count);
        Assert.Contains(log.Lines, static l => l.Contains("TODO(barber-player-motion-table)", StringComparison.Ordinal));

        Assert.Equal(AvatarApply.UnknownObject, set.BarberLocalEffects(0x50000077, 0, destroyParticles: true, scriptId: 0));
    }
}
