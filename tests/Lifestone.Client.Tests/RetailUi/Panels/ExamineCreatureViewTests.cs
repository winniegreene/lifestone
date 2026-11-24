using System.Numerics;
using Lifestone.Client.Audio;
using Lifestone.Client.RetailUi.CharacterCreation;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Animation;
using Lifestone.Data.Models;
using Lifestone.Data.Tests;
using Lifestone.Data.Textures;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The examine window's copy over the user's dats (<see cref="ExamineCreatureView"/>, <c>BasicCreatureExamineUI::Init</c> 11.6096 0x004ABD40 over <c>CPhysicsObj::makeObject(template)</c> 0x00514FB0): the copy keeps the
/// object's ObjScale and translucency (<c>MorphToExistingObject</c> 0x00510580), plays its Setup's default script, and its hook sounds come from where it stands relative to the camera (<c>CreatureMode::Render</c> 0x00452A10).
/// The human is Setup 0x02000001; the Healer's Heart orb, Setup 0x020009AD, carries a default script with an emitter (<c>HeldItemTests</c>).
/// </summary>
public sealed class ExamineCreatureViewTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint Human = 0x02000001;
    private const uint HealersHeart = 0x020009AD;

    private readonly Lazy<Cg3DViewData> _data = new(() => Cg3DViewData.FromDats(fixture.Dats, new TextureLoader(fixture.Dats), new GfxObjMeshCache(fixture.Dats)));

    private static WorldObject Object(uint setup, float? scale = null, float? translucency = null)
    {
        var created = ReducerHarness.Create(0x80000601, ReducerHarness.Stamps(), ReducerHarness.Position(0x860201AD), name: "Copy");
        return new WorldObject(created with { Physics = created.Physics with { SetupId = setup, Scale = scale, Translucency = translucency } }, isSelf: false, createdAt: 0);
    }

    private ExamineCreatureView Built(WorldObject obj, RecordingLogSink? log = null)
    {
        var view = new ExamineCreatureView(_data.Value, log ?? new RecordingLogSink());
        Assert.True(view.Build(obj, 0.0, 120, 160));
        return view;
    }

    [RequiresDatsFact]
    public void The_copy_is_drawn_at_the_objects_scale_and_the_camera_fit_keeps_retails_framing()
    {
        var plain = Built(Object(Human));
        var twice = Built(Object(Human, scale: 2f));
        Assert.Equal(1f, plain.Preview!.ObjectScale);
        Assert.Equal(2f, twice.Preview!.ObjectScale); // CPartArray::MorphToExistingObject copies the scale
        Assert.Equal(plain.Box.Size.Z * 2f, twice.Box.Size.Z, 3); // GetBoundingBox measures the scaled parts
        Assert.Equal(plain.CameraPosition * 2f, twice.CameraPosition); // the box starts at the origin, so the fit moves the camera with it: the same picture, a figure twice the size
        Assert.True(twice.NeedsRebuild(twice.BuiltGuid, Object(Human, scale: 3f).FigureFields())); // a new scale makes a new copy
    }

    [RequiresDatsFact]
    public void The_copy_keeps_the_objects_translucency_for_the_binder_to_draw()
    {
        var log = new RecordingLogSink();
        var view = Built(Object(Human, translucency: 0.5f), log);
        Assert.Equal(0.5f, view.Translucency); // MorphToExistingObject: the object's original translucency
        Assert.Equal(0.5f, ((ICreatureView)view).Translucency); // the binder reads the copy's own value, not the interface's opaque default
        Assert.DoesNotContain(log.Lines, static l => l.Contains("TODO(", StringComparison.Ordinal));
        Assert.Equal(0f, Built(Object(Human)).Translucency);
    }

    [RequiresDatsFact]
    public void The_copy_plays_its_setups_default_script_whose_particles_the_host_draws()
    {
        var setup = _data.Value.Sources.GetSetup(HealersHeart)!;
        Assert.NotEqual(0u, setup.DefaultScriptId);
        ICreatureViewEffects view = Built(Object(HealersHeart));
        Assert.Contains(view.Effects!.Scripts.Queue, q => q.ScriptId == setup.DefaultScriptId); // makeObject(template) plays the default script
        var copy = (ExamineCreatureView)view;
        for (var t = 1; t <= 30; t++)
        {
            copy.Advance(t / 30.0); // CreatureMode::Render's update_position, one 30 Hz step a frame
        }

        Assert.True(view.Effects!.Particles.Count > 0); // the script's emitter runs: the binder draws its particles in the view
    }

    [RequiresDatsFact]
    public void The_copys_hook_sounds_are_heard_from_the_camera_and_dropped_while_the_view_hides()
    {
        var view = Built(Object(Human));
        var sink = new RecordingSink();

        view.Effects!.QueueAnimHook(new SoundHook(AnimHookDirection.Both, 0x0A000005));
        view.Effects.QueueAnimHook(new SoundTableHook(AnimHookDirection.Both, 0x17));
        view.Advance(0.1);
        Assert.Equal(2, view.PlaySounds(sink)); // two sound hooks routed
        Assert.Equal([0x0A000005u], sink.Waves.Select(static w => w.Id));
        Assert.Equal(view.Preview!.Setup.DefaultSoundTableId, view.SoundTableId); // the copy's own sound table (InitDefaults), not the object's: the human Setup names none
        Assert.Equal(0u, view.SoundTableId);
        Assert.Empty(sink.Tables); // so a SoundTable hook on the copy plays nothing, as on retail's
        var origin = sink.Waves[0].Origin;
        Assert.Equal(view.CameraPosition.Length(), origin.Distance, 3); // the copy stands at the view's origin, the listener at the camera
        var bearing = ((origin.BearingDegrees % 360f) + 360f) % 360f;
        var expected = (float)((450.0 - (Math.Atan2(view.CameraPosition.Y, view.CameraPosition.X) * 180.0 / Math.PI)) % 360.0); // Position::heading of the copy-to-camera offset, the camera's own heading 0
        Assert.Equal(expected, bearing, 3);
        Assert.InRange(bearing, 179f, 181f); // nearly straight ahead: the camera sits behind the box's centre, a hair off the copy's origin
        Assert.Equal(0, view.PlaySounds(sink)); // drained

        view.Effects.QueueAnimHook(new SoundHook(AnimHookDirection.Both, 0x0A000005));
        view.Advance(0.2);
        Assert.Equal(0, view.PlaySounds(null)); // hidden: CreatureMode::Render does not run
        Assert.Empty(view.Effects.PendingEvents);
        Assert.Single(sink.Waves);
    }

    private sealed class RecordingSink : ISoundSink
    {
        public List<(uint Id, SoundOrigin Origin)> Waves { get; } = [];

        public List<(uint Table, uint Type, SoundOrigin Origin)> Tables { get; } = [];

        public void PlayFromCenter(uint soundTableId, uint soundType) => Tables.Add((soundTableId, soundType, SoundOrigin.Center));

        public void PlayWave(uint waveId, float priority, float probability, float volume, SoundOrigin origin) => Waves.Add((waveId, origin));

        public void PlayFromTable(uint tableId, uint soundType, SoundOrigin origin, float volume) => Tables.Add((tableId, soundType, origin));
    }
}
