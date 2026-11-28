using System.Numerics;
using Lifestone.Client.Avatars;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Effects;
using Lifestone.Client.RetailUi.CharacterCreation;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Appearance;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The paperdoll's 3D figure, engine-agnostic (M3 2.2 slice b4, docs/milestones/m3-plan.md section 4.6): the player's own body in the viewport 0x100001D5 of page 7, as retail's <c>gmPaperDollUI</c> shows it. The
/// Godot layer draws it (<c>CharGenViewportBinder</c>, through <see cref="ICreatureView"/>, with creature mode's light: the 0.3 ambient and one distant light of intensity 2 towards (0.3, 1.9, 0.65), which
/// <c>gmPaperDollUI::PostInit</c> 0x004A56D0 sets as CharGen's view does).
/// </summary>
/// <remarks>
/// <para>
/// <b>Retail.</b> <c>RedressCreature</c> (11.6096 0x004A3F30) makes the viewport's object from the player's physics object (<c>CPhysicsObj::makeObject</c>: its Setup, motion and script tables), turns it to heading
/// 191.3679, holds the paper-doll animation (UIASSET 0x10000005, the human heritages' rest pose) at frame 1 and, for every redress, applies the player's visual description
/// (<c>SmartBox::get_player_visualdesc</c>) with <c>DoObjDescChangesFromDefault</c>; it runs at <c>PostInit</c> and on <c>RecvNotice_PlayerObjDescChanged</c> (0x004A46C0). <c>PostInit</c> puts the camera at
/// (0.12, -2.4, 0.88) looking along +Y (direction 0); <c>UpdateForRace</c> (0x004A4240, on <c>RecvNotice_PlayerDescReceived</c> 0x004A4750 and global message 11, <c>ListenToGlobalMessage</c> 0x004A5020, with the player's
/// HeritageGroup, int property 0xBC; not on the quality change, <c>OnQualityChanged</c> 0x004A4800 runs only <c>UpdateAetheria</c>) moves it by heritage: 6 and 7 to (0.12, -3.0, 0.88); 9 to (0.12, -3.4, 0.88); 8 to (0.12, -3.4, 1.0); the Olthoi, 12 and 13, to (0.12, -3.4, 0.88) and to their own animation
/// (UIASSET 0x10000011 and 0x10000013, which <see cref="PreviewAnimations.Resolve"/> gives as the rest). The other heritages (Aluvian, Gharu'ndim, Sho, Viamontian and the rest) keep <c>PostInit</c>'s camera.
/// </para>
/// <para>
/// <b>Lifestone.</b> The figure is rebuilt by <see cref="Update"/>, which the page calls when it is shown and something marked it stale (the player's ObjDescEvent, an item worn or taken off, a PlayerDescription): never per frame, and
/// never while the page is hidden. A new Setup or heritage makes a new <see cref="CreaturePreview"/>; any other change re-applies the appearance to the one there is. The figure holds its pose (frame 1 of the
/// rest animation at 0 fps), so nothing steps it. The player's ObjScale is copied when a preview is made (closes <c>TODO(m3-paperdoll-scale)</c>): as in retail, a later scale change is not followed until the figure is
/// made again. So is its translucency (<see cref="Translucency"/>).
/// </para>
/// <para>
/// <b>The view</b> (retail-gap slice S16): sharp (<see cref="SharpMode"/>, <c>PostInit</c> calls <c>CreatureMode::UseSharpMode</c>) at creature mode's own π/4 field of view (<see cref="CreatureModeRules"/>), and the
/// selection light of the parts (<see cref="SetPartLighting"/>, <see cref="RestoreLighting"/>; <see cref="PaperDollPartLighting"/>).
/// </para>
/// </remarks>
public sealed class PaperDollFigure : ICreatureView
{
    /// <summary><c>RedressCreature</c> (0x004A3F30): <c>CPhysicsObj::set_heading(191.3679, 1)</c>, degrees.</summary>
    public const float FigureHeading = 191.3679f;

    /// <summary>The HeritageGroup int property (0xBC) <c>UpdateForRace</c> reads from the player's qualities.</summary>
    public const uint HeritageGroupProperty = 0xBC;

    /// <summary><c>gmPaperDollUI::PostInit</c> (0x004A56D0): the camera before any heritage moved it.</summary>
    public static readonly Vector3 DefaultCamera = new(0.12f, -2.4f, 0.88f);

    private readonly Cg3DViewData _data;
    private readonly IGameSessionView _session;
    private readonly ILogSink _log;
    private CreaturePreview? _preview;
    private int _version;
    private int _heritage = -1;
    private bool _problemLogged;
    private (bool On, float Luminosity, float Diffuse)[] _partLight = [];

    /// <summary>A figure of the session's player over the avatar data of <paramref name="data"/>; empty until <see cref="Update"/>.</summary>
    public PaperDollFigure(Cg3DViewData data, IGameSessionView session, ILogSink log)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(log);
        _data = data;
        _session = session;
        _log = log;
        CameraPosition = DefaultCamera;
    }

    /// <summary>How many times the figure was made or re-dressed (a test counts rebuilds).</summary>
    public int Builds { get; private set; }

    /// <summary>The heritage the camera was set for (the player's HeritageGroup), or -1 before the first build.</summary>
    public int Heritage => _heritage;

    /// <inheritdoc/>
    public CreaturePreview? Preview => _preview;

    /// <inheritdoc/>
    public Vector3 CameraPosition { get; private set; }

    /// <inheritdoc/>
    public Vector3 CameraDirection => Vector3.Zero;

    /// <inheritdoc/>
    public int Version => _version + (_preview?.PoseVersion ?? 0);

    /// <inheritdoc/>
    public ReadOnlySpan<PartDraw> BackdropDraws => default;

    /// <inheritdoc/>
    public uint BackdropSetupId => 0;

    /// <summary>The paperdoll's view is sharp: <c>gmPaperDollUI::PostInit</c> (11.6096 0x004A56D0) calls <c>CreatureMode::UseSharpMode</c>.</summary>
    public bool SharpMode => true;

    /// <summary>
    /// The player's translucency, copied when the figure is made: <c>CPhysicsObj::makeObject</c> (11.6096 0x00514FB0) runs <c>CPhysicsObj::MorphToExistingObject</c> (0x00510580), which takes the player's original
    /// translucency (the physics description's) and, when it is not 0, sets it on every part. A redress keeps it, as it keeps the scale.
    /// </summary>
    public float Translucency { get; private set; }

    /// <summary>The paperdoll holds frame 1 of its rest animation (<c>RedressCreature</c> 0x004A3F30, <c>UpdateForRace</c> 0x004A4240: start frame 1, framerate 0).</summary>
    public const int HeldFrame = 1;

    /// <inheritdoc/>
    public bool TryGetPartLighting(int part, out float luminosity, out float diffuse)
    {
        if (part >= 0 && part < _partLight.Length && _partLight[part].On)
        {
            (_, luminosity, diffuse) = _partLight[part];
            return true;
        }

        luminosity = 0f;
        diffuse = 1f;
        return false;
    }

    /// <summary>
    /// <c>gmPaperDollUI::ApplyPartSelectionLighting</c> (11.6096 0x004A4010): the parts of <paramref name="mask"/> (<see cref="PaperDollPartLighting.PartsOf"/>; every part for
    /// <see cref="PaperDollPartLighting.WholeBody"/>) draw with emissive <paramref name="luminosity"/> and diffuse <paramref name="diffuse"/> (<c>CPhysicsPart::SetLighting</c> 0x0050EED0). A part index past the Setup's
    /// count is skipped (<c>CPartArray::SetPartLightingInternal</c>, 11.4186 0x005184D0).
    /// </summary>
    public void SetPartLighting(uint mask, float luminosity, float diffuse)
    {
        if (mask == PaperDollPartLighting.WholeBody)
        {
            Array.Fill(_partLight, (true, luminosity, diffuse));
        }
        else
        {
            Span<int> parts = stackalloc int[PaperDollPartLighting.MaxParts];
            var n = PaperDollPartLighting.PartsOf(mask, parts);
            for (var i = 0; i < n; i++)
            {
                if (parts[i] < _partLight.Length)
                {
                    _partLight[parts[i]] = (true, luminosity, diffuse);
                }
            }
        }

        _version++;
    }

    /// <summary><c>CPhysicsObj::RestoreLighting</c> (11.6096 0x00512580): every part draws with its own material again.</summary>
    public void RestoreLighting()
    {
        Array.Clear(_partLight);
        _version++;
    }

    /// <summary>
    /// <c>UpdateForRace</c> (0x004A4240): the camera for <paramref name="heritage"/>; <see cref="DefaultCamera"/> (<c>PostInit</c>'s) for a heritage the function has no case for.
    /// </summary>
    public static Vector3 CameraFor(int heritage) => heritage switch
    {
        6 or 7 => new Vector3(0.12f, -3.0f, 0.88f),
        9 or 12 or 13 => new Vector3(0.12f, -3.4f, 0.88f),
        8 => new Vector3(0.12f, -3.4f, 1.0f),
        _ => DefaultCamera,
    };

    /// <summary>
    /// <c>RedressCreature</c> (0x004A3F30) and <c>UpdateForRace</c> (0x004A4240): makes the figure from the player's object as it is now, or re-dresses the one there is. Returns false (loud once, the
    /// figure then stays as it was) when the player has no object or no Setup yet.
    /// </summary>
    /// <param name="now">The runtime's clock in seconds.</param>
    public bool Update(double now)
    {
        var state = _session.State;
        if (!state.Objects.TryGet(state.Self.Guid, out var player))
        {
            return Problem("the player's object is not in the table yet");
        }

        var fields = player.FigureFields();
        if (fields.SetupId == 0)
        {
            return Problem("the player's CreateObject carried no Setup");
        }

        var heritage = state.Self.Qualities.TryGetInt(HeritageGroupProperty, out var value) ? value : 0;
        var composition = new CharGenComposition(fields.SetupId, fields.MotionTableId, fields.ScriptTableId, fields.ObjDesc, 0, AppearanceResult.Success);
        try
        {
            var animations = PreviewAnimations.Resolve(_data.Maps, heritage);
            if (_preview is null || _heritage != heritage || _preview.Animations.Animation != animations.Animation || _preview.Animations.Rest != animations.Rest)
            {
                _preview = CreaturePreview.Create(_data.Sources, composition, animations, now);
                _preview.SetObjectScale(fields.Scale); // CPartArray::MorphToExistingObject (0x00519870): the player's scale, copied once, when the object is made
                Translucency = fields.Translucency;
                _preview.SetHeading(FigureHeading);
                _preview.StopAnimation(HeldFrame); // set_sequence_animation(m_didAnimation, interrupt 1, start frame 1, framerate 0)
                _partLight = new (bool, float, float)[_preview.Setup.Parts.Count];
            }
            else
            {
                var setup = _preview.Setup.Id;
                _preview.SetAppearance(composition, now);
                if (_preview.Setup.Id != setup)
                {
                    _preview.SetHeading(FigureHeading);
                    _preview.StopAnimation(HeldFrame);
                    _partLight = new (bool, float, float)[_preview.Setup.Parts.Count];
                }
            }
        }
        catch (InvalidDataException ex)
        {
            _preview = null;
            _version++;
            return Problem($"the figure could not be made: {ex.Message}");
        }

        _heritage = heritage;
        MotionTableId = fields.MotionTableId != 0 ? fields.MotionTableId : _preview.Setup.DefaultMotionTableId;
        CameraPosition = CameraFor(heritage);
        if (!_preview.Result.AllApplied && !_problemLogged)
        {
            _problemLogged = true;
            Say(LogSeverity.Warning, $"the paperdoll's figure did not apply every appearance change (retail ignores this too): {string.Join("; ", _preview.Result.Problems)}");
        }

        Builds++;
        _version++;
        return true;
    }

    /// <summary>The motion table of the player's object as last built: the CreateObject's, or the Setup's default when it sent none; 0 before the first build.</summary>
    public uint MotionTableId { get; private set; }

    /// <summary>
    /// Holds <paramref name="pose"/> in place of the rest pose (<see cref="CreaturePreview.HoldAnimation"/>): the gear page's doll picture (<see cref="DollStance"/>). False when the figure is not built. The next rebuild of the
    /// figure holds the rest pose again.
    /// </summary>
    public bool HoldPose(DollPose pose)
    {
        if (_preview is null)
        {
            return false;
        }

        _preview.HoldAnimation(pose.Animation, pose.Frame);
        _version++;
        return true;
    }

    private bool Problem(string message)
    {
        if (!_problemLogged)
        {
            _problemLogged = true;
            Say(LogSeverity.Warning, $"TODO(m3-paperdoll-figure-data): the paperdoll's figure shows nothing: {message}");
        }

        return false;
    }

    private void Say(LogSeverity severity, string message)
    {
        if (_log.IsEnabled(severity))
        {
            _log.Write(severity, "retailui", message, []);
        }
    }
}
