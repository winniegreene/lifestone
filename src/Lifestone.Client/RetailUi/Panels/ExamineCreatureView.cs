using System.Numerics;
using Lifestone.Client.Audio;
using Lifestone.Client.Avatars;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Effects;
using Lifestone.Client.RetailUi.CharacterCreation;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Animation;
using Lifestone.Data.Appearance;
using Lifestone.Data.Effects;
using Lifestone.Data.World;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The examine window's 3D creature (the viewport 0x10000148, <c>BasicCreatureExamineUI::m_pPaperDoll</c>): a copy of the examined object made by <see cref="Build"/> as <c>BasicCreatureExamineUI::Init</c> (11.6096 0x004ABD40) makes it,
/// drawn by the host's binder through <see cref="ICreatureView"/> with creature mode's light and π/4 lens, its particles and sounds through <see cref="ICreatureViewEffects"/> (docs/retail-ui.md section 23, "The re-ask,
/// the creature view and the words").
/// </summary>
/// <remarks>
/// The copy is <c>CPhysicsObj::makeObject(template)</c> (0x00514FB0): the object's Setup in its own default state (<c>InitDefaults</c> 0x005144D0: the Setup's motion table, scripts and sound table, not the object's), morphed into
/// the object as it now looks (<c>MorphToExistingObject</c> 0x00510580: its parts after its ObjDesc, its ObjScale, its original translucency), playing the Setup's default script, turned to <see cref="ExamineViewCamera.Heading"/> and
/// animated each frame (<c>CreatureMode::Render</c> 0x00452A10 calls <c>update_position</c>, with the sound listener moved to the view's camera). The binder draws the copy's translucency through
/// <see cref="ICreatureView.Translucency"/>, as it draws the paperdoll's figure.
/// </remarks>
public sealed class ExamineCreatureView : ICreatureView, ICreatureViewEffects
{
    private static readonly PreviewAnimations NoAnimations = new(0, 0, []);

    private readonly Cg3DViewData _data;
    private readonly ILogSink _log;
    private readonly List<EffectEvent> _events = [];
    private CreaturePreview? _preview;
    private int _version;

    /// <summary>A view over the avatar data of <paramref name="data"/>; empty until <see cref="Build"/>.</summary>
    public ExamineCreatureView(Cg3DViewData data, ILogSink log)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(log);
        _data = data;
        _log = log;
    }

    /// <summary>The object the copy was made of, 0 for none.</summary>
    public uint BuiltGuid { get; private set; }

    /// <summary>The fields the copy was made from.</summary>
    public FigureFields BuiltFields { get; private set; }

    /// <summary>The box <see cref="Build"/> measured (the camera's fit), in the copy's space, at its ObjScale.</summary>
    public Data.Geometry.BoundingBox Box { get; private set; }

    /// <summary>
    /// The copy's translucency (<c>CPhysicsObj::MorphToExistingObject</c>: the object's original translucency, its parts set to it when above 0), 0 for opaque. The binder draws it
    /// (<see cref="ICreatureView.Translucency"/>).
    /// </summary>
    public float Translucency { get; private set; }

    /// <inheritdoc/>
    public CreaturePreview? Preview => _preview;

    /// <inheritdoc/>
    public EffectObject? Effects => _preview?.Effects;

    /// <inheritdoc/>
    public Vector3 CameraPosition { get; private set; }

    /// <inheritdoc/>
    public Vector3 CameraDirection => Vector3.Zero; // CreatureMode::SetCameraDirection (0x00453770) with (0,0,0): looking along +Y

    /// <inheritdoc/>
    public int Version => _version + (_preview?.PoseVersion ?? 0);

    /// <inheritdoc/>
    public ReadOnlySpan<PartDraw> BackdropDraws => default;

    /// <inheritdoc/>
    public uint BackdropSetupId => 0;

    /// <inheritdoc/>
    public float FieldOfViewRadians => ExamineViewCamera.FovRadians;

    /// <summary>
    /// Where the copy's sounds come from: the copy at the view's origin heard from the camera (<c>CreatureMode::Render</c> moves <c>SoundManager</c>'s listener to the view's frame, cell 0, while it updates the copy, 11.6096
    /// 0x00452A10); <see cref="SoundOrigin.Between"/> applies retail's distance and bearing.
    /// </summary>
    public SoundOrigin SoundOrigin => _preview is { } preview
        ? SoundOrigin.Between(new CellFrame(0, new AcFrame(CameraPosition, Quaternion.Identity)), new CellFrame(0, preview.Frame))
        : SoundOrigin.Center;

    /// <summary>The copy's sound table (the Setup's default, <c>InitDefaults</c>), 0 for none.</summary>
    public uint SoundTableId => _preview?.Setup.DefaultSoundTableId ?? 0;

    /// <summary>True when a copy of <paramref name="guid"/> as <paramref name="fields"/> describes it differs from the one built: another object, Setup or appearance.</summary>
    public bool NeedsRebuild(uint guid, in FigureFields fields) =>
        _preview is null || guid != BuiltGuid || fields.SetupId != BuiltFields.SetupId || !string.Equals(fields.ObjDesc?.CacheKey, BuiltFields.ObjDesc?.CacheKey, StringComparison.Ordinal)
        || fields.Scale != BuiltFields.Scale || fields.Translucency != BuiltFields.Translucency;

    /// <summary>
    /// <c>BasicCreatureExamineUI::Init</c>: the old copy goes (<c>CreatureMode::RemoveAllObjects</c> 0x00454490), the new one is made from <paramref name="obj"/>, scaled, turned, measured and framed for a viewport of
    /// <paramref name="width"/> by <paramref name="height"/>. False (the view empty, as retail's for an object it has no physics object for) when the object has no Setup or the Setup does not load.
    /// </summary>
    public bool Build(WorldObject obj, double now, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(obj);
        var fields = obj.FigureFields();
        Clear();
        BuiltGuid = obj.Guid;
        BuiltFields = fields;
        if (fields.SetupId == 0)
        {
            Say(LogSeverity.Info, $"examine view: 0x{obj.Guid:X8} carried no Setup; the view stays empty");
            return false;
        }

        try
        {
            _preview = CreaturePreview.Create(_data.Sources, new CharGenComposition(fields.SetupId, 0, fields.ScriptTableId, fields.ObjDesc, 0, AppearanceResult.Success), NoAnimations, now);
        }
        catch (InvalidDataException ex)
        {
            Say(LogSeverity.Warning, $"examine view: the copy of 0x{obj.Guid:X8} could not be made ({ex.Message}); the view stays empty");
            _version++;
            return false;
        }

        if (fields.Scale > 0f && fields.Scale != 1f)
        {
            _preview.SetObjectScale(fields.Scale); // CPartArray::MorphToExistingObject (0x00519870) copies the scale; GetBoundingBox then measures the scaled parts
        }

        Translucency = fields.Translucency > 0f ? fields.Translucency : 0f;
        _preview.SetHeading(ExamineViewCamera.Heading);
        Box = ExamineViewCamera.Measure(_preview.Draws, _data.Sources.VertexBounds);
        CameraPosition = ExamineViewCamera.Fit(Box, width, height);
        _version++;
        return true;
    }

    /// <summary><c>CreatureMode::Render</c>'s <c>update_position</c>: the copy's animation, its hooks and its particles step to <paramref name="now"/>.</summary>
    public void Advance(double now) => _preview?.Advance(now);

    /// <inheritdoc/>
    public int PlaySounds(ISoundSink? sink)
    {
        if (_preview is not { } preview || preview.Effects.PendingEvents.Count == 0)
        {
            return 0;
        }

        if (sink is null)
        {
            preview.Effects.DiscardEvents();
            return 0;
        }

        _events.Clear();
        preview.Effects.DrainEvents(_events);
        var origin = SoundOrigin;
        var table = SoundTableId;
        var played = 0;
        for (var i = 0; i < _events.Count; i++)
        {
            played += SoundHookRouter.Route(_events[i], origin, sink, table) ? 1 : 0;
        }

        _events.Clear();
        return played;
    }

    /// <summary><c>CreatureMode::RemoveAllObjects</c>: the view empties.</summary>
    public void Clear()
    {
        if (_preview is not null)
        {
            _preview = null;
            _version++;
        }

        BuiltGuid = 0;
        Translucency = 0f;
    }

    private void Say(LogSeverity severity, string message)
    {
        if (_log.IsEnabled(severity))
        {
            _log.Write(severity, "retailui", message, []);
        }
    }
}
