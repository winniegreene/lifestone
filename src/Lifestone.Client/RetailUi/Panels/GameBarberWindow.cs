using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.PortalSpace;
using Lifestone.Client.RetailUi.CharacterCreation;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Rendering;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The barber window (<c>gmBarberUI</c>, class 0x1000004A, element 0x10000598 under the world view <c>gmSmartBoxUI</c>): the server's StartBarber (GameEvent 0x0075) opens it on
/// the player's own face, the player picks hair, eyes, nose, mouth, their colours and the skin shade on character creation's spinners and colour wheel, a 3D head turns in
/// its viewport, and Apply sends FinishBarber (GameAction 0x0311). Cancel sends nothing. docs/retail-ui.md section 23.22 owns the walk-through.
/// </summary>
/// <remarks>
/// Re-expressed from <c>gmBarberUI</c> (11.6096): <c>RecvNotice_StartBarberNotice</c> 0x004E1B50 and <c>InitializePage</c> 0x004E0CD0 (<see cref="Open"/>), <c>SetupParts</c>
/// 0x004DF880, <c>SetSelection</c> 0x004DFA80, <c>SetColor</c> 0x004DF7D0, <c>SetShade</c> 0x004DF060, <c>DoColorSpots</c> 0x004DF2D0, <c>DoGradDisk</c> 0x004DF510, <c>Rotate</c>
/// 0x004DF1B0, <c>DoRotation</c> 0x004DF0E0 and <c>ListenToElementMessage</c> 0x004DFEF0. The rules and constants are <see cref="BarberRules"/>'s.
/// </remarks>
public sealed class GameBarberWindow : UiField
{
    /// <summary>The retail class id (<c>gmBarberUI::Register</c>, 11.6096 0x004DF290).</summary>
    public const uint RetailClassId = 0x1000004A;

    /// <summary>The window's element id in the gameplay layout.</summary>
    public const uint WindowId = 0x10000598;

    /// <summary>The face spinners: hair, eyes, nose, mouth, skin.</summary>
    public const uint HairSpinnerId = 0x1000059E, EyesSpinnerId = 0x1000059F, NoseSpinnerId = 0x100005A0, MouthSpinnerId = 0x100005A1, SkinSpinnerId = 0x100005A2;

    /// <summary>The group of the face spinners.</summary>
    public const uint FaceChoicesId = 0x1000059D;

    /// <summary>The 3D viewport.</summary>
    public const uint ViewportId = 0x1000059B;

    /// <summary>gmSmartBoxUI's world viewport, the window's sibling (TODO(barber-zorder)).</summary>
    public const uint WorldViewportId = 0x10000436;

    /// <summary>The turn buttons.</summary>
    public const uint RotateClockId = 0x100005A4, RotateCounterClockId = 0x100005A5;

    /// <summary>Apply (Finish) and Cancel.</summary>
    public const uint ApplyId = 0x100005A6, CancelId = 0x100005A7;

    /// <summary>The three option checkboxes; only the first ever shows.</summary>
    public const uint Option1Id = 0x100005C9, Option2Id = 0x100005CA, Option3Id = 0x100005CB;

    /// <summary>The colour spots on the wheel.</summary>
    public const int SpotCount = CharGenAppearancePage.SpotCount;

    private static readonly uint[] SpinnerIds = [HairSpinnerId, EyesSpinnerId, NoseSpinnerId, MouthSpinnerId, SkinSpinnerId];

    private readonly UiButton?[] _spinners = new UiButton?[SpinnerIds.Length];
    private readonly CharGenPartChoice[] _choices = [.. Enumerable.Range(0, SpinnerIds.Length).Select(_ => new CharGenPartChoice())];
    private readonly UiButton?[] _bullets = new UiButton?[SpotCount];
    private readonly UiElement?[] _pointers = new UiElement?[SpotCount];
    private readonly (byte R, byte G, byte B)?[] _spotColors = new (byte, byte, byte)?[SpotCount];
    private readonly UiButton?[] _options = new UiButton?[3];
    private UiLoginContext? _context;
    private IDisposable[] _subscriptions = [];
    private UiElement? _gradCircle;
    private UiScrollbar? _shadeScroll;
    private UiButton? _rotateClock;
    private UiButton? _rotateCounterClock;
    private UiButton? _apply;
    private UiButton? _cancel;
    private CharGenState? _state;
    private Cg3DViewModel? _view;
    private IDisposable? _attachment;
    private CharGenGender? _sex;
    private uint _heritage;
    private uint _gender;
    private UiButton? _currentSelection;
    private CharGenAppearancePart _part = CharGenAppearancePart.Hair;
    private int _color = -1;
    private bool _rotating;
    private int _rotateDirection;
    private double _lastRotateTime = -1.0;
    private float _heading = BarberRules.Heading;
    private bool _imagesPending;
    private bool _frameRegistered;
    private int _openedHairStyle;

    /// <summary>The window of <paramref name="init"/>.</summary>
    public GameBarberWindow(in UiElementInit init)
        : base(init)
    {
    }

    /// <summary>The window's own character (heritage, gender and the face being chosen), or null before the first open.</summary>
    public CharGenState? Character => _state;

    /// <summary>The session the window was handed, or null before <see cref="Attach"/>.</summary>
    internal UiLoginContext? Context => _context;

    /// <summary>The 3D head, or null when the host gave no view data.</summary>
    public Cg3DViewModel? View => _view;

    /// <summary>The part selected (<c>m_eCurPart</c>).</summary>
    public CharGenAppearancePart CurrentPart => _part;

    /// <summary>The colour spot chosen for the part (<c>m_iCurColor</c>), or -1.</summary>
    public int CurrentColor => _color;

    /// <summary>The figure's heading, in degrees.</summary>
    public float Heading => _heading;

    /// <summary>True while the figure turns.</summary>
    public bool IsRotating => _rotating;

    /// <summary>Whether the option row shows.</summary>
    public bool OptionShown => _options[0]?.Visible == true;

    /// <summary>Whether the option row is checked (button state 6, as retail reads it).</summary>
    public bool OptionChecked => _options[0]?.State == UiStateIds.Highlight;

    /// <summary>The option row's button.</summary>
    public UiButton? Option(int index) => _options[index];

    /// <summary>Apply.</summary>
    public UiButton? ApplyButton => _apply;

    /// <summary>Cancel.</summary>
    public UiButton? CancelButton => _cancel;

    /// <summary>The clockwise turn button.</summary>
    public UiButton? RotateClockButton => _rotateClock;

    /// <summary>The counter-clockwise turn button.</summary>
    public UiButton? RotateCounterClockButton => _rotateCounterClock;

    /// <summary>The shade slider.</summary>
    public UiScrollbar? ShadeScroll => _shadeScroll;

    /// <summary>The disk under the slider.</summary>
    public UiElement? GradCircle => _gradCircle;

    /// <summary>What the window holds for <paramref name="part"/> (hair to skin).</summary>
    public CharGenPartChoice Choice(CharGenAppearancePart part) => _choices[(int)part - 1];

    /// <summary>The spinner of <paramref name="part"/> (hair to skin).</summary>
    public UiButton? Spinner(CharGenAppearancePart part) => _spinners[(int)part - 1];

    /// <summary>The left (<see cref="CharGenAppearancePage.LeftArrowId"/>) or right arrow of <paramref name="part"/>'s spinner.</summary>
    public UiButton? Arrow(CharGenAppearancePart part, uint arrowId) => Spinner(part)?.GetChildRecursive(arrowId) as UiButton;

    /// <summary>Colour spot <paramref name="index"/>.</summary>
    public UiButton? Bullet(int index) => _bullets[index];

    /// <summary>The ring that marks colour spot <paramref name="index"/>.</summary>
    public UiElement? Pointer(int index) => _pointers[index];

    /// <summary>The colour spot <paramref name="index"/> shows, or null.</summary>
    public (byte R, byte G, byte B)? SpotColor(int index) => _spotColors[index];

    /// <summary>The last words Apply composed and sent, or null.</summary>
    public BarberIds? LastFinish { get; private set; }

    /// <summary>The last FinishBarber Apply asked for, or null.</summary>
    public ActionHandle? LastFinishHandle { get; private set; }

    /// <summary>The local effects of the last Apply (what retail does to the player before it sends).</summary>
    public BarberApply? LastApply { get; private set; }

    /// <summary>How many Applies handed their local effects to <see cref="LocalEffects"/>.</summary>
    public int LocalEffectsApplied { get; private set; }

    /// <summary>How many times the window opened.</summary>
    public int Opens { get; private set; }

    private bool RetailPreview => (Manager.Services.RetailGlitches & UiRetailGlitches.BarberPreviewSetup) != 0;

    private Cg3DViewData? Data => _context?.CharGen?.View3D;

    /// <summary><c>gmBarberUI::PostInit</c> (11.6096 0x004DEF70): the parts are found by id, the window hides (the layout hides it too) and the frame message is registered (the turn runs whether or not the window shows).</summary>
    protected internal override void PostInit()
    {
        base.PostInit();
        for (var i = 0; i < SpinnerIds.Length; i++)
        {
            _spinners[i] = GetChildRecursive(SpinnerIds[i]) as UiButton;
        }

        for (var i = 0; i < SpotCount; i++)
        {
            _bullets[i] = GetChildRecursive(CharGenAppearancePage.FirstBulletId + (uint)i) as UiButton;
            _pointers[i] = GetChildRecursive(CharGenAppearancePage.FirstPointerId + (uint)i);
        }

        _gradCircle = GetChildRecursive(CharGenAppearancePage.GradCircleId);
        _shadeScroll = GetChildRecursive(CharGenAppearancePage.ShadeScrollId) as UiScrollbar;
        _rotateClock = GetChildRecursive(RotateClockId) as UiButton;
        _rotateCounterClock = GetChildRecursive(RotateCounterClockId) as UiButton;
        _apply = GetChildRecursive(ApplyId) as UiButton;
        _cancel = GetChildRecursive(CancelId) as UiButton;
        _options[0] = GetChildRecursive(Option1Id) as UiButton;
        _options[1] = GetChildRecursive(Option2Id) as UiButton;
        _options[2] = GetChildRecursive(Option3Id) as UiButton;
        SetVisible(false);
        if (!_frameRegistered)
        {
            _frameRegistered = true;
            Manager.RegisterForGlobalMessage(this, UiGlobalMessageIds.Frame);
        }
    }

    /// <summary>Hands the window the session: it opens on <see cref="BarberStarted"/> (and at once when the session holds a StartBarber no FinishBarber answered) and redraws its head on the player's ObjDesc.</summary>
    public void Attach(UiLoginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        foreach (var earlier in _subscriptions)
        {
            earlier.Dispose();
        }

        var events = context.Session.Events;
        _subscriptions =
        [
            events.Subscribe<BarberStarted>(OnStarted),
            events.Subscribe<ObjectDescChanged>(OnObjectDesc),
        ];
        var missing = SpinnerIds.Where((id, i) => _spinners[i] is null).Select(static id => $"0x{id:X8}")
            .Concat(_shadeScroll is null ? ["0x10000321"] : [])
            .Concat(_apply is null ? ["0x100005A6"] : [])
            .Concat(_cancel is null ? ["0x100005A7"] : [])
            .Concat(_options[0] is null ? ["0x100005C9"] : [])
            .Concat(GetChildRecursive(ViewportId) is UiViewport ? [] : ["0x1000059B"])
            .ToArray();
        if (missing.Length > 0)
        {
            Manager.Services.Log.Error(UiElementManager.Category, $"gmBarberUI: the window lacks {string.Join(", ", missing)}; those parts do nothing (TODO(barber-layout))");
        }

        if (context.Session.State.BarberStart is { Finished: false } start)
        {
            Open(start.Appearance);
        }
    }

    /// <summary>
    /// <c>gmBarberUI::RecvNotice_StartBarberNotice</c> with <c>InitializePage</c>: a random CharGen outfit with no hat on the player's heritage and gender, every index and
    /// colour recovered from the server's ids, the heritage's controls and option row, the camera and heading reset, then the window shows. False, with an error, when it
    /// cannot open (no CharGen data, or the player's heritage and gender are not known yet).
    /// </summary>
    public bool Open(in BarberIds ids)
    {
        if (_context is not { } context)
        {
            return false;
        }

        var log = Manager.Services.Log;
        if (context.CharGen is not { } charGen)
        {
            log.Error(UiElementManager.Category, "gmBarberUI: the host gave no CharGen data (UiLoginContext.CharGen); the barber window cannot open (TODO(barber-no-chargen))");
            return false;
        }

        var qualities = context.Session.State.Self.Qualities;
        if (!qualities.TryGetInt(113, out var gender) || !qualities.TryGetInt(188, out var heritage))
        {
            log.Error(UiElementManager.Category, "gmBarberUI: a StartBarber came before the player description gave the gender (int 113) and heritage (int 188); retail would open a broken window, Lifestone does not open it (TODO(barber-player-unknown))");
            return false;
        }

        if (!charGen.Catalog.Data.TryGetHeritage((uint)heritage, out var hg) || !hg.TryGetGender((uint)gender, out var sex))
        {
            log.Error(UiElementManager.Category, $"gmBarberUI: CharGen has no heritage {heritage} gender {gender}; the barber window cannot open (TODO(barber-player-unknown))");
            return false;
        }

        _heritage = (uint)heritage;
        _gender = (uint)gender;
        _sex = sex;
        _state ??= new CharGenState(charGen.Catalog, charGen.NewRandom());
        _state.RandomizeCharacter(hasThroneOfDestiny: true);
        _state.SetHeadgearStyle(-1);
        _state.SetGender(_gender);
        _state.SetHeritageGroup(_heritage);
        Ghost(CharGenAppearancePart.Skin, true);
        AttachView(charGen);
        if (_view is not null)
        {
            _view.AlternateSetupId = 0;
            _view.SetPlayerHeading(BarberRules.Heading);
            _view.SetCamera(BarberRules.Camera(_heritage), Vector3.Zero);
        }

        _heading = BarberRules.Heading;
        if (BarberRules.IsRestricted(_heritage))
        {
            Spinner(CharGenAppearancePart.Nose)?.SetVisible(false);
            Spinner(CharGenAppearancePart.Mouth)?.SetVisible(false);
            var (hair, eyes, skin) = BarberRules.SpinnerTokens(_heritage);
            Spinner(CharGenAppearancePart.Hair)?.SetStringInfoWithFont(Pregame(hair), 0, 1);
            Spinner(CharGenAppearancePart.Eyes)?.SetStringInfoWithFont(Pregame(eyes), 0, 1);
            Ghost(CharGenAppearancePart.Eyes, true);
            Spinner(CharGenAppearancePart.Skin)?.MoveTo(0, BarberRules.SkinSpinnerRestrictedY);
            Spinner(CharGenAppearancePart.Skin)?.SetStringInfoWithFont(Pregame(skin), 0, 1);
        }

        SetupParts();
        Recover(ids);
        _openedHairStyle = _state.HairStyle;
        ShowOptions(ids);
        _view?.Update(Manager.Now);
        SetVisible(true);
        if (Parent is { } parent)
        {
            var moved = parent.GetChild(WorldViewportId) is { } viewport && parent.MoveChildAfter(this, viewport);
            Manager.LogOnce(
                "barber:zorder",
                LogSeverity.Warning,
                moved
                    ? "gmBarberUI: the gameplay layout puts the barber window (z 1) behind gmSmartBoxUI's world viewport 0x10000436 (z 0), whose hit test would take every click; how retail's clicks reach the window is unread, so Lifestone moves it just in front of the viewport when it opens, and the z-0 siblings after the viewport (the notices among them) still draw over it (TODO(barber-zorder))"
                    : "gmBarberUI: the world viewport 0x10000436 is not a child of the window's parent, so the window keeps its place in the draw order (TODO(barber-zorder))");
        }

        Opens++;
        log.Info(UiElementManager.Category, $"gmBarberUI: opened for heritage {_heritage} gender {_gender} on {ids}: hair {_state.HairStyle} eyes {_state.EyesStrip} nose {_state.NoseStrip} mouth {_state.MouthStrip} hair colour {_state.HairColor} shade {_state.HairShade:0.###} skin shade {_state.SkinShade:0.###} eye colour {_state.EyeColor}");
        return true;
    }

    /// <summary>Hides the window; nothing is sent (Cancel, and Apply after it sends). The server keeps the barber open until a FinishBarber or the next login.</summary>
    public void Hide() => SetVisible(false);

    /// <summary>
    /// <c>gmBarberUI::SetupParts</c>: the styles and colours each face part has for the heritage and gender, and the state's current choice. The skin has no styles.
    /// </summary>
    public void SetupParts()
    {
        var sx = _sex;
        var state = _state!;
        Set(CharGenAppearancePart.Hair, sx?.HairStyles.Count ?? 0, state.HairStyle, sx?.HairColors.Count ?? 0, state.HairColor);
        Set(CharGenAppearancePart.Eyes, sx?.EyeStrips.Count ?? 0, state.EyesStrip, sx?.EyeColors.Count ?? 0, state.EyeColor);
        Set(CharGenAppearancePart.Nose, sx?.NoseStrips.Count ?? 0, state.NoseStrip, 0, -1);
        Set(CharGenAppearancePart.Mouth, sx?.MouthStrips.Count ?? 0, state.MouthStrip, 0, -1);
        Set(CharGenAppearancePart.Skin, 0, 0, 0, -1);
    }

    private void Set(CharGenAppearancePart part, int styles, int current, int colors, int color)
    {
        var choice = Choice(part);
        choice.NumChoices = styles;
        choice.CurrentChoice = current;
        choice.NumColors = colors;
        choice.CurrentColor = color;
    }

    /// <summary><c>InitializePage</c>'s lookups: each index from the server's ids (clamped into its list), then the hair colour and shade, the skin shade and the eye colour.</summary>
    private void Recover(in BarberIds ids)
    {
        var sex = _sex!;
        var state = _state!;
        var skipped = new List<string>();
        var second = BarberRules.IsSkeleton(ids.SetupId);
        var bald = ids.HeadTexture == CharGenAppearanceIds.BaldTexture;
        Take(CharGenAppearancePart.Hair, CharGenAppearanceIds.HairIndexFromId(sex, ids.HeadObject, bald, skipped));
        Take(CharGenAppearancePart.Eyes, CharGenAppearanceIds.EyeStripIndexFromId(sex, ids.EyesTexture, second, bald, skipped));
        Take(CharGenAppearancePart.Nose, CharGenAppearanceIds.NoseStripIndexFromId(sex, ids.NoseTexture, second, skipped));
        Take(CharGenAppearancePart.Mouth, CharGenAppearanceIds.MouthStripIndexFromId(sex, ids.MouthTexture, second, skipped));
        if (skipped.Count > 0)
        {
            Manager.LogOnce("barber:lookup-null", LogSeverity.Error, $"gmBarberUI: the lookups skipped entries retail would crash on: {string.Join("; ", skipped.Distinct())} (TODO(barber-hair-lookup-null))");
        }

        SetSelection(CharGenAppearancePart.Hair);
        var (color, shade) = CharGenAppearanceIds.HairColorFromId(sex, ids.HairPalette, PalSet);
        state.SetHairColor(color);
        state.SetHairShade(shade);
        SetColor(color);
        SetShade(shade);
        var skin = CharGenAppearanceIds.SkinShadeFromId(sex, ids.SkinPalette, PalSet);
        if (skin > 1.0)
        {
            Manager.Services.Log.Error(UiElementManager.Category, $"gmBarberUI: the server's skin palette 0x{ids.SkinPalette:X8} is not in the skin PalSet 0x{sex.SkinPalSetId:X8}; the shade is {skin:0.###}, as retail's, so Apply would send skin palette 0, which ACE refuses (TODO(barber-skin-miss); not reachable with characters ACE made, PlayerFactory.cs 92)");
        }

        state.SetSkinShade(skin);
        state.SetEyeColor(CharGenAppearanceIds.EyeColorFromId(sex, ids.EyesPalette));
        if (Data is null)
        {
            Manager.LogOnce("barber:no-view", LogSeverity.Warning, "gmBarberUI: placeholder: the host gave no CharGen view data (CharGenSetup.View3D): no head, no colour swatches, the colours and shades cannot be recovered and Apply cannot compose (TODO(barber-no-view))");
        }
    }

    private void Take(CharGenAppearancePart part, int index)
    {
        var choice = Choice(part);
        var count = choice.NumChoices;
        choice.CurrentChoice = index >= count ? 0 : index < 0 ? count - 1 : index;
        Write(part, choice.CurrentChoice);
        SetSelection(part);
    }

    private void Write(CharGenAppearancePart part, int index)
    {
        var state = _state!;
        switch (part)
        {
            case CharGenAppearancePart.Hair:
                state.HairStyle = index;
                break;
            case CharGenAppearancePart.Eyes:
                state.EyesStrip = index;
                break;
            case CharGenAppearancePart.Nose:
                state.NoseStrip = index;
                break;
            case CharGenAppearancePart.Mouth:
                state.MouthStrip = index;
                break;
        }
    }

    /// <summary>The option row: options 2 and 3 always hide; option 1 shows for heritages 9, 11, 5 and 10 with its label and checked state, the view's alternate Setup pinned for 11, 5 and 10; Apply and Cancel move below it.</summary>
    private void ShowOptions(in BarberIds ids)
    {
        _options[1]?.SetVisible(false);
        _options[2]?.SetVisible(false);
        var has = BarberRules.HasOption(_heritage);
        if (_options[0] is { } option)
        {
            option.SetVisible(has);
            if (has && BarberRules.OptionToken(_heritage) is { } token)
            {
                if (Manager.Services.Strings is { } strings && strings.TryReference(BarberRules.OptionTableEnum, token, out var reference))
                {
                    option.SetStringInfoWithFont(reference, 0, 1);
                }
                else
                {
                    Manager.LogOnce("barber:option-label", LogSeverity.Warning, $"gmBarberUI: the string {token} does not resolve; the option row keeps no label (TODO(barber-layout))");
                }

                option.SetState(BarberRules.OptionChecked(_heritage, ids.SetupId, ids.Option1) ? UiStateIds.Highlight : UiStateIds.Normal);
            }
        }

        if (has && BarberRules.PinsAlternateSetup(_heritage) && _view is not null)
        {
            _view.AlternateSetupId = ids.SetupId;
        }

        var (ax, ay) = BarberRules.ApplyPlace(has);
        var (cx, cy) = BarberRules.CancelPlace(has);
        _apply?.MoveTo(ax, ay);
        _cancel?.MoveTo(cx, cy);
    }

    private void AttachView(CharGenSetup charGen)
    {
        if (_view is not null || charGen.View3D is not { } data)
        {
            return;
        }

        _view = new Cg3DViewModel(_state!, data, Manager.Services.Log) { KeepsMadePose = true }; // gmBarberUI never starts or stops the view's animation
        _attachment = charGen.ViewHost?.Attach(ViewportId, _view);
        if (_attachment is null)
        {
            Manager.LogOnce("barber:no-host", LogSeverity.Warning, "gmBarberUI: placeholder: the host draws no 3D view (CharGenSetup.ViewHost); the viewport stays empty (TODO(barber-no-view))");
        }
    }

    private IReadOnlyList<uint>? PalSet(uint id) => Data is { } data && data.Dats.GetPalSet(id) is { } set ? [.. set.Palettes.Select(static p => (uint)p)] : null;

    private static UiStringRef Pregame(string token) => new(StringHash.Tokenize(token), GmUiFlow.PregameTableId);

    private void Ghost(CharGenAppearancePart part, bool ghosted)
    {
        Arrow(part, CharGenAppearancePage.LeftArrowId)?.SetBoolProperty(UiPropertyIds.ButtonGhosted, ghosted);
        Arrow(part, CharGenAppearancePage.RightArrowId)?.SetBoolProperty(UiPropertyIds.ButtonGhosted, ghosted);
    }

    // ---------------------------------------------------------------- Selection, colour and shade

    /// <summary>
    /// <c>gmBarberUI::SetSelection</c>: <paramref name="part"/>'s spinner is highlighted (the previous one back to normal), the wheel shows its colours (hair: the hair-colour PalSets;
    /// eyes: the eye colours; nose, mouth and skin: the one skin swatch), the slider shows its shade (the eyes have none) and its current colour is set.
    /// </summary>
    public void SetSelection(CharGenAppearancePart part)
    {
        var state = _state!;
        var sx = _sex;
        var data = Data;
        _part = part;
        for (var i = 0; i < SpotCount; i++)
        {
            _bullets[i]?.SetVisible(true);
            _pointers[i]?.SetVisible(false);
            _spotColors[i] = null;
        }

        _currentSelection?.SetState(UiStateIds.Normal);
        var palSets = new List<uint>();
        int current;
        double shade;
        int entry;
        switch (part)
        {
            case CharGenAppearancePart.Hair:
                palSets.AddRange(sx?.HairColors ?? []);
                current = state.HairColor == -1 ? 0 : state.HairColor;
                shade = state.HairShade;
                entry = BarberRules.HairSampleEntry;
                break;
            case CharGenAppearancePart.Eyes:
                palSets.AddRange(sx?.EyeColors ?? []);
                current = state.EyeColor;
                shade = 0.5;
                entry = BarberRules.EyeSampleEntry;
                break;
            default:
                palSets.Add(sx?.SkinPalSetId ?? 0);
                current = 0;
                shade = state.SkinShade;
                entry = BarberRules.SkinSampleEntry;
                break;
        }

        var count = Math.Min(palSets.Count, SpotCount);
        if (data is not null)
        {
            for (var i = 0; i < count; i++)
            {
                _spotColors[i] = part == CharGenAppearancePart.Eyes ? data.ColorFromPalette(palSets[i], entry) : Average(data, palSets[i], entry);
            }
        }

        _color = current;
        Choice(part).NumColors = count;
        _currentSelection = Spinner(part);
        _currentSelection?.SetState(UiStateIds.Highlight);
        DoColorSpots();
        if (part == CharGenAppearancePart.Eyes)
        {
            DoGradDisk(true);
            _shadeScroll?.SetVisible(false);
        }
        else
        {
            DoGradDisk(false);
            _shadeScroll?.SetVisible(true);
            SetShade(shade);
        }

        SetColor(current);
    }

    /// <summary>The colour of palette entry <paramref name="entry"/> averaged over a PalSet's palettes (integer division, as the appearance page's), or null.</summary>
    private static (byte R, byte G, byte B)? Average(Cg3DViewData data, uint palSetId, int entry)
    {
        var palettes = data.PalSetPalettes(palSetId);
        if (palettes.Count == 0)
        {
            return null;
        }

        int r = 0, g = 0, b = 0;
        foreach (var palette in palettes)
        {
            if (data.ColorFromPalette(palette, entry) is { } c)
            {
                r += c.R;
                g += c.G;
                b += c.B;
            }
        }

        return ((byte)(r / palettes.Count), (byte)(g / palettes.Count), (byte)(b / palettes.Count));
    }

    /// <summary><c>gmBarberUI::SetColor</c>: spot <paramref name="color"/>'s ring shows, the hair or eyes take the colour (the skin swatch writes nothing), the disk is redrawn and, when the window shows, the head.</summary>
    public void SetColor(int color)
    {
        if (_color is >= 0 and < SpotCount)
        {
            _pointers[_color]?.SetVisible(false);
        }

        if (color is >= 0 and < SpotCount)
        {
            _pointers[color]?.SetVisible(true);
        }

        _color = color;
        switch (_part)
        {
            case CharGenAppearancePart.Hair:
                _state!.SetHairColor(color);
                break;
            case CharGenAppearancePart.Eyes:
                _state!.SetEyeColor(color);
                break;
        }

        DoGradDisk(_part == CharGenAppearancePart.Eyes);
        if (Visible)
        {
            _view?.Update(Manager.Now);
        }
    }

    /// <summary><c>gmBarberUI::SetShade</c>: the slider moves to <paramref name="shade"/> and the hair (hair) or the skin (nose, mouth, skin) takes it; the head is redrawn when the window shows.</summary>
    public void SetShade(double shade)
    {
        _shadeScroll?.SetFloatProperty(UiPropertyIds.ScrollbarPosition, (float)shade);
        switch (_part)
        {
            case CharGenAppearancePart.Hair:
                _state!.SetHairShade(shade);
                break;
            case CharGenAppearancePart.Nose:
            case CharGenAppearancePart.Mouth:
            case CharGenAppearancePart.Skin:
                _state!.SetSkinShade(shade);
                break;
        }

        Choice(_part).Shade = shade;
        if (Visible)
        {
            _view?.Update(Manager.Now);
        }
    }

    private void DoColorSpots()
    {
        var data = Data;
        var images = Manager.Services.Images;
        _imagesPending = false;
        if (data is null || images is null || !Fetch(images, data, UiAssetIds.ColorBullet, out var blank) || !Fetch(images, data, UiAssetIds.ColorEmpty, out var cap))
        {
            return;
        }

        var count = Choice(_part).NumColors;
        for (var i = 0; i < SpotCount; i++)
        {
            if (_bullets[i] is not { } bullet)
            {
                continue;
            }

            if (i < count && _spotColors[i] is { } c)
            {
                bullet.SetGeneratedImage(CharGenSwatches.ReplaceBlack(blank!, c.R, c.G, c.B));
            }
            else
            {
                bullet.SetGeneratedImage(CharGenSwatches.Copy(cap!));
            }
        }
    }

    private void DoGradDisk(bool usePlug)
    {
        var data = Data;
        var images = Manager.Services.Images;
        if (data is null || images is null || _gradCircle is null || !Fetch(images, data, usePlug ? UiAssetIds.GradientPlug : UiAssetIds.ColorRing, out var source))
        {
            return;
        }

        if (usePlug)
        {
            _gradCircle.SetGeneratedImage(CharGenSwatches.Copy(source!));
            return;
        }

        // Retail reads the wheel entry of the current colour even when there is none (-1), outside its table; the disk stays uncoloured (character creation's fix).
        if (_color is < 0 or >= SpotCount || _spotColors[_color] is not { } c)
        {
            Manager.LogOnce("barber:disk-no-color", LogSeverity.Warning, "TODO(retailui-chargen-view): the barber's shade disk is drawn for no colour; retail reads outside its wheel table there, so the disk is left uncoloured");
            _gradCircle.SetGeneratedImage(CharGenSwatches.Multiply(source!, 255, 255, 255));
            return;
        }

        _gradCircle.SetGeneratedImage(CharGenSwatches.Multiply(source!, c.R, c.G, c.B));
    }

    private bool Fetch(IUiImageSource images, Cg3DViewData data, uint assetEnum, out UiImage? image)
    {
        image = null;
        var did = data.UiAssetDid(assetEnum);
        if (did == 0)
        {
            Manager.LogOnce($"barber:asset:{assetEnum:X8}", LogSeverity.Error, $"gmBarberUI: the UIASSET enum 0x{assetEnum:X8} names no image; the colour wheel keeps the layout's art (placeholder)");
            return false;
        }

        switch (images.TryGetImage(did, out image))
        {
            case UiImageLookup.Ready:
                return true;
            case UiImageLookup.Pending:
                _imagesPending = true;
                return false;
            default:
                Manager.LogOnce($"barber:asset:{assetEnum:X8}", LogSeverity.Error, $"gmBarberUI: the colour wheel's image 0x{did:X8} does not decode; the wheel keeps the layout's art (placeholder)");
                return false;
        }
    }

    // ---------------------------------------------------------------- Steps, turns, option, Apply

    /// <summary>
    /// A spinner's click (<paramref name="delta"/> 0: the index kept in range) or an arrow's (one step, wrapping): the state takes the index and the part is selected. After a
    /// hair change the view's alternate Setup follows the style (Lifestone's fix of the stale preview; <see cref="UiRetailGlitches.BarberPreviewSetup"/> restores retail's).
    /// </summary>
    public void Step(CharGenAppearancePart part, int delta)
    {
        if (_state is null)
        {
            return;
        }

        var choice = Choice(part);
        var current = choice.CurrentChoice + delta;
        current = current >= choice.NumChoices ? 0 : current < 0 ? choice.NumChoices - 1 : current;
        choice.CurrentChoice = current;
        Write(part, current);
        if (part == CharGenAppearancePart.Hair && !RetailPreview && BarberRules.PinsAlternateSetup(_heritage) && _view is not null)
        {
            var preview = BarberRules.PreviewSetup(_heritage, _gender, _state.GetSetupId(), OptionChecked);
            if (preview != 0)
            {
                _view.AlternateSetupId = preview;
            }
        }

        SetSelection(part);
    }

    /// <summary><c>gmBarberUI::Rotate</c>: the same direction again stops the turn; otherwise the other button is released and the figure turns (1 clockwise, 2 counter-clockwise).</summary>
    public void Rotate(int direction)
    {
        if (_rotating && direction == _rotateDirection)
        {
            _rotating = false;
            return;
        }

        (direction == 1 ? _rotateCounterClock : _rotateClock)?.SetState(UiStateIds.Normal);
        _rotateDirection = direction;
        _lastRotateTime = -1.0;
        _rotating = true;
    }

    /// <summary><c>gmBarberUI::DoRotation</c>: the heading moves by the time since the last frame over the 3 s of a whole turn, wrapped to 0-360.</summary>
    public void DoRotation(double now)
    {
        if (_lastRotateTime < 0.0)
        {
            _lastRotateTime = now;
        }

        var delta = (float)((now - _lastRotateTime) / BarberRules.TurnSeconds * 360.0);
        _heading = _rotateDirection == 1 ? _heading + delta : _heading - delta;
        if (_heading < 0f)
        {
            _heading += 360f;
        }

        if (_heading > 360f)
        {
            _heading -= 360f;
        }

        _lastRotateTime = now;
        _view?.SetPlayerHeading(_heading);
    }

    /// <summary>The option's click (its toggle has flipped already): the view takes the option's Setup (<see cref="BarberRules.PreviewSetup"/>) and is redrawn.</summary>
    public void ToggleOption()
    {
        if (_state is null)
        {
            return;
        }

        var setup = BarberRules.PreviewSetup(_heritage, _gender, _state.GetSetupId(), OptionChecked);
        if (setup != 0 && _view is not null)
        {
            _view.AlternateSetupId = setup;
            _view.Update(Manager.Now);
        }
    }

    /// <summary>
    /// The world's half of Apply's local effects (the play mode sets it to <c>AvatarSet.BarberLocalEffects</c> on the player): the Empyrean motion table, or the particles destroyed and the Setup's script
    /// played. Null: nothing is done, logged once as an error.
    /// </summary>
    public Action<BarberApply>? LocalEffects { get; set; }

    /// <summary>
    /// Apply: retail's local effects first (<see cref="LocalEffects"/>, when <see cref="BarberApply"/> names any: an Empyrean's motion table, or an Undead's, Umbraen's or Penumbraen's particles and
    /// script), then the sixteen words <see cref="BarberRules.Compose"/> makes from the window's choices go out as FinishBarber, and the window hides.
    /// </summary>
    public ActionHandle? Finish()
    {
        if (_context is not { } context || _state is null || _sex is null)
        {
            return null;
        }

        var log = Manager.Services.Log;
        var composed = BarberRules.Compose(_sex, _heritage, _state.ToLook(), _state.GetSetupId(), OptionChecked, PalSet, out var ids, out var apply);
        LastApply = apply;
        if (apply.DestroyParticles || apply.MotionTableId != 0)
        {
            if (LocalEffects is { } effects)
            {
                effects(apply);
                LocalEffectsApplied++;
            }
            else
            {
                Manager.LogOnce("barber:no-effects", LogSeverity.Error, "gmBarberUI: no world is attached to the window, so Apply's local effects (the motion table, the particles and the script) are not done (TODO(barber-no-world))");
            }
        }

        if (BarberRules.IsRestricted(_heritage) && _state.HairStyle != _openedHairStyle)
        {
            Manager.LogOnce(
                "barber:body-style",
                LogSeverity.Warning,
                $"gmBarberUI: placeholder: heritage {_heritage} picked body style {_state.HairStyle} (opened on {_openedHairStyle}); ACE keeps the body style, as it draws it from PropertyInt Hairstyle, which a FinishBarber never changes (WorldObject_Networking.cs 984-1000), so the new style shows only in this preview; a server fix needs a patch of HandleActionFinishBarber, which the server mod does not make (it patches nothing), and the Gear Knights' style is not on the wire at all (head object 0) (TODO(barber-body-style))");
        }

        ActionHandle? handle = null;
        if (composed)
        {
            LastFinish = ids;
            handle = context.Session.Actions.FinishBarber(ids, ActionSource.Ui);
            LastFinishHandle = handle;
            log.Info(UiElementManager.Category, $"gmBarberUI: Apply sends FinishBarber {ids}: {handle.Summary}");
        }
        else
        {
            log.Error(UiElementManager.Category, "gmBarberUI: Apply could not compose the appearance ids (a PalSet or a list entry is missing); nothing is sent, as in retail (TODO(barber-no-view))");
        }

        Hide();
        return handle;
    }

    /// <summary>Each frame (global message 3): the turn moves on whether or not the window shows, images still decoding are drawn, and the head is stepped.</summary>
    protected internal override void ListenToGlobalMessage(uint messageId, int data)
    {
        base.ListenToGlobalMessage(messageId, data);
        if (messageId != UiGlobalMessageIds.Frame)
        {
            return;
        }

        if (_rotating)
        {
            DoRotation(Manager.Now);
        }

        if (_imagesPending && _state is not null)
        {
            DoColorSpots();
            DoGradDisk(_part == CharGenAppearancePart.Eyes);
        }

        if (Visible)
        {
            _view?.Advance(Manager.Now);
        }
    }

    /// <summary><c>gmBarberUI::ListenToElementMessage</c>: the spinners, arrows, spots, slider, turn buttons, option, Apply and Cancel.</summary>
    protected internal override UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (message.MessageId == UiMessageIds.ScrollbarPosition && message.ElementId == CharGenAppearancePage.ShadeScrollId && _state is not null)
        {
            SetShade(Math.Clamp(message.Param1 * 0.001, 0.0, 1.0));
            return base.ListenToElementMessage(message);
        }

        if (message.MessageId != UiMessageIds.ButtonClick || _state is null)
        {
            return base.ListenToElementMessage(message);
        }

        var id = message.ElementId;
        switch (id)
        {
            case RotateClockId:
                Rotate(1);
                break;
            case RotateCounterClockId:
                Rotate(2);
                break;
            case Option1Id:
                ToggleOption();
                break;
            case ApplyId:
                Finish();
                break;
            case CancelId:
                Manager.Services.Log.Info(UiElementManager.Category, "gmBarberUI: Cancel: the window hides and nothing is sent (the server keeps the barber open until a FinishBarber or the next login)");
                Hide();
                break;
            case CharGenAppearancePage.LeftArrowId:
            case CharGenAppearancePage.RightArrowId:
                // Only the hair, eyes, nose and mouth spinners' arrows act; the skin's do nothing.
                if (PartOfSpinner(message.Element.Parent?.ElementId ?? 0) is { } arrowPart && arrowPart != CharGenAppearancePart.Skin)
                {
                    Step(arrowPart, id == CharGenAppearancePage.LeftArrowId ? -1 : 1);
                }

                break;
            default:
                if (PartOfSpinner(id) is { } spinnerPart)
                {
                    if (spinnerPart == CharGenAppearancePart.Skin)
                    {
                        SetSelection(spinnerPart); // the skin's index is clamped but never written
                    }
                    else
                    {
                        Step(spinnerPart, 0);
                    }
                }
                else if (id >= CharGenAppearancePage.FirstBulletId && id < CharGenAppearancePage.FirstBulletId + SpotCount)
                {
                    var spot = (int)(id - CharGenAppearancePage.FirstBulletId);
                    if (spot < Choice(_part).NumColors)
                    {
                        SetColor(spot);
                    }
                }

                break;
        }

        return base.ListenToElementMessage(message);
    }

    private static CharGenAppearancePart? PartOfSpinner(uint elementId)
    {
        var index = Array.IndexOf(SpinnerIds, elementId);
        return index < 0 ? null : (CharGenAppearancePart)(index + 1);
    }

    private void OnStarted(in BarberStarted started) => Open(started.Appearance);

    private void OnObjectDesc(in ObjectDescChanged changed)
    {
        if (Visible && _context is { } context && changed.Guid == context.Session.State.Self.Guid)
        {
            _view?.Update(Manager.Now); // gmBarberUI::RecvNotice_PlayerObjDescChanged (11.6096 0x004DF040)
        }
    }

    /// <inheritdoc/>
    protected internal override void OnDeleting()
    {
        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        _subscriptions = [];
        if (_frameRegistered)
        {
            _frameRegistered = false;
            Manager.UnregisterForGlobalMessage(this, UiGlobalMessageIds.Frame);
        }

        _attachment?.Dispose();
        _attachment = null;
        base.OnDeleting();
    }
}
