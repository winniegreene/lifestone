using Godot;
using Lifestone.Client.Audio;
using Lifestone.Client.Avatars;
using Lifestone.Client.Effects;
using Lifestone.Client.RetailUi.CharacterCreation;
using Lifestone.Client.Rendering;
using Lifestone.Data.Effects;
using Lifestone.Game.Core;
using Lifestone.Game.CreatureMode;
using Lifestone.Game.Render;
using Lifestone.Game.Render.Particles;
using Lifestone.Game.SpellViewer;
using AcVector3 = System.Numerics.Vector3;

namespace Lifestone.Game.RetailUi;

/// <summary>
/// Character creation's 3D character in a viewport element's hole (docs/retail-ui.md §20): the avatars track's <see cref="CreaturePreview"/> of a
/// <see cref="Cg3DViewModel"/> drawn into the portal track's <see cref="CreatureModeView"/>, whose texture the <see cref="RetailViewportHost"/> shows in the
/// hole. The view's own world holds one node per part of the character (and of the heritage's backdrop), a camera at the model's position, and creature
/// mode's light: one distant light of intensity 2 and the 0.3 ambient (<see cref="Cg3DViewModel.LightDirection"/>).
/// </summary>
/// <remarks>
/// <para><b>One binder, two pages.</b> It draws any <see cref="ICreatureView"/>: character creation's <see cref="Cg3DViewModel"/> and the paperdoll's figure (M3 2.2 b4, viewport 0x100001D5), so both share the code.</para>
/// <para><b>What it draws.</b> Each frame the model's version is compared with the one last drawn; when it changed (a choice, the camera, the heading, a
/// step of the pose) every part is posed again from <see cref="CreaturePreview.Draws"/> through <see cref="AcToGodot"/>, and a part whose GfxObj or whose
/// dress (<see cref="Lifestone.Data.Appearance.PartAppearance.VariantKey"/>: its texture swaps and its modified palette) changed gets the mesh of that
/// variant from an <see cref="ActorMeshLibrary"/> built for creature-mode lighting; the variants no part uses any more are released.</para>
/// <para><b>Effects.</b> A model that plays effects (<see cref="ICreatureViewEffects"/>: the examine window's copy) has its default script's particles drawn in the view and its hook sounds played through
/// <see cref="Sound"/> each frame the hole shows (<c>CreatureMode::Render</c>, 11.6096 0x00452A10); character creation and the paperdoll play none here.</para>
/// <para><b>Cost.</b> The view renders only while its hole shows (<see cref="CreatureModeView.Active"/>), at the hole's size in window pixels. Two binders
/// exist (the appearance page's and the summary page's); only the visible page's hole is bound as visible. In the game the paperdoll's view and the examine
/// window's (viewport 0x10000148) may draw in the same frame, and both write creature mode's shared light globals, so their lights must stay the same: retail's
/// <c>BasicCreatureExamineUI::Init</c> (11.6096 0x004ABD40) sets the CharGen light the paperdoll uses (2.0 along (0.3, 1.9, 0.65)).</para>
/// <para><b>The light's sign.</b> The CharGen light vector is (0.3, 1.9, 0.65); portal space's is (0.3, -1.9, 0.65) and is read as pointing towards the
/// light (<c>TODO(portal)</c> in <see cref="CreatureModeLighting"/>). Read the same way, the CharGen light would stand behind the character, whose front
/// faces the camera at -Y; retail's lights are D3D lights, whose direction is the way the light travels, so the CharGen vector is taken to travel along
/// +Y, lighting the figure's front (<c>TODO(retailui-chargen-light)</c>: unverified against retail; one constant, <see cref="LightTravelsAlongVector"/>).</para>
/// </remarks>
public sealed partial class CharGenViewportBinder : Node, IUiViewportSource
{
    /// <summary>True when the light vector is the direction the light travels (D3D's reading), so the direction towards the light is its negation.</summary>
    public const bool LightTravelsAlongVector = true;

    /// <summary>The near plane of the view's camera, in metres.</summary>
    public const float Near = 0.1f;

    /// <summary>Blended twins built per frame (as the player's view builds them: a part's mesh costs about a quarter of a millisecond).</summary>
    private const int FadeBuildsPerFrame = 4;

    private readonly GameServices _services;
    private readonly ICreatureView _model;
    private readonly string _label;
    private CreatureModeView _view = null!;
    private ActorMeshLibrary _meshes = null!;
    private MeshInstance3D[] _parts = [];
    private string?[] _partKeys = [];
    private ArrayMesh?[] _partMeshes = [];
    private uint _partsSetup;
    private MeshInstance3D[] _backdropParts = [];
    private uint _backdropSetup;
    private readonly HashSet<string> _keep = [];
    private int _lastVersion = -1;
    private bool _visible;
    private int _redraws;
    private bool _lightLogged;
    private ParticleMeshLibrary? _particleMeshes;
    private ParticleRenderer? _particles;
    private readonly EffectObject[] _effectsList = new EffectObject[1];

    /// <summary>A binder for <paramref name="model"/> (character creation's <see cref="Cg3DViewModel"/>, the paperdoll's <c>PaperDollFigure</c>); <paramref name="label"/> names it in logs (the page it serves).</summary>
    public CharGenViewportBinder(GameServices services, ICreatureView model, string label)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(model);
        _services = services;
        _model = model;
        _label = label;
        Name = $"CharGenViewport_{label}";
    }

    /// <summary>The off-screen view.</summary>
    public CreatureModeView View => _view;

    /// <summary>True: the view clears to transparent, not creature mode's black (the steer desk's doll picture, which the gear page lays over the panel's own background).</summary>
    public bool Transparent { get; init; }

    /// <summary>How many times the parts were posed again (checks).</summary>
    public int Redraws => _redraws;

    /// <summary>The game thread's time in every pose so far (the parts' meshes built and placed), in milliseconds: the steer desk's doll picture reports it.</summary>
    public double PoseMilliseconds { get; private set; }

    /// <summary>The part nodes of the character (checks).</summary>
    public IReadOnlyList<MeshInstance3D> Parts => _parts;

    /// <summary>The part nodes of the backdrop (checks).</summary>
    public IReadOnlyList<MeshInstance3D> BackdropParts => _backdropParts;

    /// <summary>True while the hole shows.</summary>
    public bool Visible => _visible;

    /// <inheritdoc/>
    public Texture2D? Texture => _view?.GetTexture();

    /// <inheritdoc/>
    public override void _Ready()
    {
        _view = CreatureModeView.Create($"CharGenView_{_label}", new Vector2I(2, 2), _services.GetViewport().Msaa3D);
        if (Transparent)
        {
            _view.TransparentBg = true;
            _view.Environment.BackgroundColor = new Color(0f, 0f, 0f, 0f);
        }

        AddChild(_view);
        _meshes = new ActorMeshLibrary(_services, SurfaceLighting.CreatureMode, fadeTwins: true); // a translucent figure draws its parts' blended twins (ICreatureView.Translucency)
        var towardLight = CreatureModeLighting.FromAc(LightTravelsAlongVector ? -Cg3DViewModel.LightDirection : Cg3DViewModel.LightDirection);
        _view.SetLights(new Vector3(Cg3DViewModel.Ambient.X, Cg3DViewModel.Ambient.Y, Cg3DViewModel.Ambient.Z), towardLight, Vector3.One * CreaturePreview.LightIntensity);
        if (!_lightLogged)
        {
            _lightLogged = true;
            Log.Warn("retailui", "TODO(retailui-chargen-light): the CharGen light vector (0.3, 1.9, 0.65) is read as the direction the light travels (D3D), so it lights the figure's front; unverified against retail", ("toward_light", towardLight));
        }

        SetLens();
    }

    /// <inheritdoc/>
    public void Bound(Rect2I windowRect, bool visible)
    {
        _visible = visible && windowRect.Size.X > 0 && windowRect.Size.Y > 0;
        if (_view is null)
        {
            return;
        }

        if (windowRect.Size.X > 0 && windowRect.Size.Y > 0)
        {
            var size = new Vector2I(Math.Max(windowRect.Size.X, 2), Math.Max(windowRect.Size.Y, 2));
            if (_view.Size != size)
            {
                _view.Size = size;
            }
        }

        _view.Active = _visible;
        _lastVersion = -1;
    }

    /// <summary>
    /// The camera's lens: the model's vertical field of view (<see cref="ICreatureView.FieldOfViewRadians"/>, creature mode's own π/4 from <c>CreatureMode::CreatureMode</c> 11.6096 0x00454430; retail-gap slice S16).
    /// Before S16 it was the game's <c>--fov</c> (60 by default), which drew the paperdoll's and character creation's figures tan 30° / tan 22.5° = 1.39 times too small; only portal space uses the SmartBox's field of view.
    /// </summary>
    private void SetLens() =>
        _view.SetLens(CameraLens.Perspective(_model.FieldOfViewRadians * 180f / MathF.PI, Near));

    /// <summary>The field of view the lens was set to, in degrees (checks).</summary>
    public float LensDegrees => _model.FieldOfViewRadians * 180f / MathF.PI;

    /// <summary>The mip LOD bias every node of this view draws at: <see cref="CreatureModeRules.SharpMipBias"/> for a sharp model (<c>CreatureMode::UseSharpMode</c>), else 0 (checks).</summary>
    public float MipBias => _model.SharpMode ? CreatureModeRules.SharpMipBias : 0f;

    private static readonly StringName MipBiasParameter = SurfaceLightingCode.CreatureMipBias;
    private static readonly StringName PartLightOnParameter = SurfaceLightingCode.CreaturePartLightOn;
    private static readonly StringName PartLuminosityParameter = SurfaceLightingCode.CreaturePartLuminosity;
    private static readonly StringName PartDiffuseParameter = SurfaceLightingCode.CreaturePartDiffuse;
    private static readonly StringName PartMaterialParameter = SurfaceLightingCode.CreaturePartMaterial;
    private static readonly StringName PartAlphaParameter = SurfaceLightingCode.CreaturePartAlpha;

    /// <summary>
    /// The view's translucency on part <paramref name="part"/>'s node (<see cref="ICreatureView.Translucency"/>, <see cref="PartTranslucencyRules"/>): between 0 and 1 the node draws the mesh's blended twin with the part
    /// material's alpha 1 − t in place of the surface's; otherwise the mesh itself, with no part material.
    /// </summary>
    private void ApplyPartTranslucency(MeshInstance3D node, ArrayMesh? mesh, float translucency)
    {
        if (PartTranslucencyRules.HasPartMaterial(translucency) && _meshes.FadeOf(mesh) is { } twin)
        {
            if (node.Mesh != twin)
            {
                node.Mesh = twin;
            }

            node.SetInstanceShaderParameter(PartMaterialParameter, 1f);
            node.SetInstanceShaderParameter(PartAlphaParameter, PartTranslucencyRules.MaterialAlpha(translucency));
            return;
        }

        if (node.Mesh != mesh)
        {
            node.Mesh = mesh;
        }

        node.SetInstanceShaderParameter(PartMaterialParameter, 0f);
    }

    /// <summary>The part material's alpha part <paramref name="part"/>'s node draws with now (1 − t), or NaN when it draws with its surfaces' own alpha or there is no such part (checks).</summary>
    public float NodePartAlpha(int part) =>
        part < 0 || part >= _parts.Length || (float)_parts[part].GetInstanceShaderParameter(PartMaterialParameter) < 0.5f ? float.NaN : (float)_parts[part].GetInstanceShaderParameter(PartAlphaParameter);

    /// <summary>
    /// The part's per-node shader values (retail-gap slice S16): the view's sharp-mode bias and the model's selection light of the part (<see cref="ICreatureView.TryGetPartLighting"/>; the paperdoll's
    /// <c>gmPaperDollUI::ApplyPartSelectionLighting</c> 0x004A4010), or the part's own material when it has none.
    /// </summary>
    private void ApplyPartShading(MeshInstance3D node, int part)
    {
        node.SetInstanceShaderParameter(MipBiasParameter, MipBias);
        if (_model.TryGetPartLighting(part, out var luminosity, out var diffuse))
        {
            node.SetInstanceShaderParameter(PartLightOnParameter, 1f);
            node.SetInstanceShaderParameter(PartLuminosityParameter, luminosity);
            node.SetInstanceShaderParameter(PartDiffuseParameter, diffuse);
        }
        else
        {
            node.SetInstanceShaderParameter(PartLightOnParameter, 0f);
        }
    }

    /// <summary>The selection light part <paramref name="part"/>'s node draws with now, or false when it draws with its own material (checks).</summary>
    public bool TryGetNodeLighting(int part, out float luminosity, out float diffuse)
    {
        luminosity = 0f;
        diffuse = 1f;
        if (part < 0 || part >= _parts.Length || (float)_parts[part].GetInstanceShaderParameter(PartLightOnParameter) < 0.5f)
        {
            return false;
        }

        luminosity = (float)_parts[part].GetInstanceShaderParameter(PartLuminosityParameter);
        diffuse = (float)_parts[part].GetInstanceShaderParameter(PartDiffuseParameter);
        return true;
    }

    /// <summary>The mip LOD bias part <paramref name="part"/>'s node draws at (checks), or NaN for no such part.</summary>
    public float NodeMipBias(int part) => part < 0 || part >= _parts.Length ? float.NaN : (float)_parts[part].GetInstanceShaderParameter(MipBiasParameter);

    /// <summary>Finds the game's sound player, or null for silence: a model with effects (<see cref="ICreatureViewEffects"/>) plays its hook sounds through it while the hole shows.</summary>
    public Func<ISoundSink?>? Sound { get; init; }

    /// <summary>The particle batches drawn in the view (checks), or null while the model has shown no particle.</summary>
    public ParticleRenderer? Particles => _particles;

    /// <summary>How many hook sounds the model's copy played through <see cref="Sound"/> (checks).</summary>
    public int SoundsPlayed { get; private set; }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        if (_model is ICreatureViewEffects effects && _view is not null)
        {
            DrawEffects(effects); // every frame: particles move and hooks fire without a pose change
        }

        if (!_visible || _view is null)
        {
            return;
        }

        if (_meshes.FadesPending)
        {
            _meshes.PumpFades(FadeBuildsPerFrame); // the parts' blended twins, a few a frame after their meshes, so none waits queued with its geometry
        }

        if (_model.Version == _lastVersion)
        {
            return;
        }

        _lastVersion = _model.Version;
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        Pose();
        PoseMilliseconds += System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }

    /// <summary>Poses the camera, the character and the backdrop from the model.</summary>
    private void Pose()
    {
        _redraws++;
        var camera = _view.Camera;
        camera.Position = AcToGodot.Position(_model.CameraPosition);
        var direction = _model.CameraDirection;
        camera.Basis = new Basis(AcToGodot.CameraRotation(direction.Z, direction.X, direction.Y));
        var keep = _keep;
        keep.Clear();
        if (_model.Preview is { } preview)
        {
            if (_partsSetup != preview.Setup.Id || _parts.Length != preview.Draws.Length)
            {
                ReplaceParts(preview.Draws.Length, preview.Setup.Id);
            }

            var draws = preview.Draws;
            var translucency = _model.Translucency;
            for (var i = 0; i < draws.Length; i++)
            {
                var draw = draws[i];
                var node = _parts[i];
                if (draw.GfxObjId == 0 || PartTranslucencyRules.IsHidden(translucency))
                {
                    node.Visible = false; // no GfxObj, or a translucency of 1: CPhysicsPart::SetTranslucency hides the part
                    continue;
                }

                var appearance = preview.Parts[i];
                var key = _meshes.VariantKey(draw.GfxObjId, appearance);
                keep.Add(key);
                if (_partKeys[i] != key)
                {
                    _partKeys[i] = key;
                    _partMeshes[i] = _meshes.Get(draw.GfxObjId, appearance);
                }

                ApplyPartTranslucency(node, _partMeshes[i], translucency);
                node.Transform = AcToGodot.Transform(draw.Frame.Origin, draw.Frame.Orientation, draw.Scale);
                node.Visible = node.Mesh is not null;
                ApplyPartShading(node, i);
            }
        }

        PoseBackdrop(keep);
        _meshes.ReleaseVariantsExcept(keep);
        ForgetReleasedParts(keep);
    }

    // A part not drawn by this pose (no preview yet, as when the examine view opens before its answer, or a hidden part) gives up its mesh: a released variant's materials are unbound
    // (RenderResourceCaches.OnMeshIdle), so a later pose with the same key would draw it with no material. That pose gets a fresh mesh through _meshes.Get.
    private void ForgetReleasedParts(HashSet<string> keep)
    {
        for (var i = 0; i < _partKeys.Length; i++)
        {
            if (_partKeys[i] is { } key && !keep.Contains(key))
            {
                _partKeys[i] = null;
                _partMeshes[i] = null;
                _parts[i].Mesh = null;
                _parts[i].Visible = false;
            }
        }
    }

    private void PoseBackdrop(HashSet<string> keep)
    {
        var draws = _model.BackdropDraws;
        if (_backdropSetup != _model.BackdropSetupId || _backdropParts.Length != draws.Length)
        {
            foreach (var node in _backdropParts)
            {
                node.QueueFree();
            }

            _backdropSetup = _model.BackdropSetupId;
            _backdropParts = new MeshInstance3D[draws.Length];
            for (var i = 0; i < draws.Length; i++)
            {
                _backdropParts[i] = new MeshInstance3D
                {
                    Name = $"Backdrop{i:D2}_0x{draws[i].GfxObjId:X8}",
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    GIMode = GeometryInstance3D.GIModeEnum.Disabled,
                };
                _view.Objects.AddChild(_backdropParts[i]);
            }
        }

        for (var i = 0; i < draws.Length; i++)
        {
            var draw = draws[i];
            var node = _backdropParts[i];
            node.Mesh ??= _meshes.Get(draw.GfxObjId);
            node.Transform = AcToGodot.Transform(draw.Frame.Origin, draw.Frame.Orientation, draw.Scale);
            node.Visible = node.Mesh is not null;
            node.SetInstanceShaderParameter(MipBiasParameter, MipBias); // the backdrop is drawn by the same sharp view
        }
    }

    /// <summary>The character is a different object (a new body, or another heritage): its part nodes are made again.</summary>
    private void ReplaceParts(int count, uint setupId)
    {
        foreach (var node in _parts)
        {
            node.QueueFree();
        }

        _partsSetup = setupId;
        _parts = new MeshInstance3D[count];
        _partKeys = new string?[count];
        _partMeshes = new ArrayMesh?[count];
        for (var i = 0; i < count; i++)
        {
            _parts[i] = new MeshInstance3D
            {
                Name = $"Part{i:D2}",
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                GIMode = GeometryInstance3D.GIModeEnum.Disabled,
                Visible = false,
            };
            _view.Objects.AddChild(_parts[i]);
        }
    }

    /// <summary>
    /// <c>CreatureMode::Render</c> (11.6096 0x00452A10) for a copy that plays effects: while the hole shows, its live particles are drawn in the view (the spell viewer's <see cref="ParticleRenderer"/>, made at the first
    /// particle) and the sounds its hooks asked for are played from where it stands relative to the camera; hidden, the sounds are dropped and the particles hidden, as retail renders nothing then.
    /// </summary>
    private void DrawEffects(ICreatureViewEffects effects)
    {
        if (!_visible || effects.Effects is not { } fx)
        {
            effects.PlaySounds(null);
            _particles?.HideAll();
            return;
        }

        SoundsPlayed += effects.PlaySounds(Sound?.Invoke());
        if (_particles is null)
        {
            if (fx.Particles.Count == 0 || _services.Dats is not { } dats)
            {
                return;
            }

            _particleMeshes = new ParticleMeshLibrary(dats, _services.GfxObjMeshes, _services.Render, _services.Workers);
            _particles = new ParticleRenderer { Name = "Particles" };
            _view.Objects.AddChild(_particles);
            _particles.Initialize(_particleMeshes);
            Log.Warn("retailui", "TODO(examine-view-particle-light): the creature view's particles take the object lighting rule (the world's sun and ambient globals), not creature mode's light; particles are drawn with the Object or CellObject rule only (ParticleShaders)", ("view", _label));
        }

        _effectsList[0] = fx;
        _particles.UpdateParticles(_effectsList, _model.CameraPosition);
    }

    /// <inheritdoc/>
    public override void _ExitTree()
    {
        _meshes?.Dispose();
        _particles?.ReleaseBatches();
        _particleMeshes?.Dispose();
    }
}
