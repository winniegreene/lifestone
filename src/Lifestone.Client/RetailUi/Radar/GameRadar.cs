using System.Runtime.InteropServices;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Rendering;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;
using Lifestone.Data.World;

namespace Lifestone.Client.RetailUi.Radar;

// 11.4186 addresses. Cited at 11.6096 in the comments below because this file was re-expressed against the 11.6096 symbol-table pin; the same
// functions in 11.4186 (the decompile symbols) are at: gmRadarUI::UseTime 0x004D98A0, ::UpdateCompassTokens 0x004D9060, ::DrawObjects 0x004D9380,
// ::AddObject 0x004D9A00, ::PostInit 0x004D9D30, ::DrawChildren 0x004D9720, ::MoveTo 0x004D81A0, ::UpdateCoordinates 0x004D8C80, ::UpdateLockedStatus 0x004D7680,
// ::ListenToElementMessage 0x004D75B0, ::gmRadarUI 0x004D87A0; CPlayerSystem::GetRadarRadius 0x0055D880.
/// <summary>One blip the radar shows: where, what shape, in which colour, and whether it is the selected object's.</summary>
/// <param name="Guid">The object.</param>
/// <param name="X">The pixel's x in the radar window.</param>
/// <param name="Y">The pixel's y in the radar window.</param>
/// <param name="Shape">The shape.</param>
/// <param name="Argb">The colour drawn, after the intensity (0xAARRGGBB).</param>
/// <param name="Selected">True when the blip also gets the selection mark.</param>
public readonly record struct RadarBlip(uint Guid, int X, int Y, RadarBlipShape Shape, uint Argb, bool Selected);

/// <summary>
/// The in-game radar (<c>gmRadarUI</c>, window 0x100006D2; docs/retail-ui.md section 21.4). Every <see cref="UpdateInterval"/> seconds (<c>UseTime</c>, 11.6096 0x004DA500: the next update is the
/// time plus the double at 0x007BEA58, 0.025) it takes the range from the player's cell (75 m outdoors, 25 m indoors; <c>CPlayerSystem::GetRadarRadius</c> 0x0055E5A0), turns the four
/// compass tokens round their ring to the player's heading (<c>UpdateCompassTokens</c> 0x004D9CC0) and collects the blips (<c>DrawObjects</c> 0x004D9FE0 over the tracked objects of
/// <c>AddObject</c> 0x004DA660); the element then draws them over its children and puts the player's bright green marker at the centre.
/// </summary>
/// <remarks>
/// <para>
/// Retail marks the radar dirty on every update; this one only when a blip, the heading or the selection changed, which paints the same pixels. Each update also names the blip under the mouse
/// (<see cref="ObjectUnderMouse"/>, the radar's tooltip), writes the player's coordinates into the text strip (<see cref="CoordinatesOnRadar"/>) and shows the lock button; a click on a named blip
/// selects it and a click on the lock button raises <see cref="LockClicked"/> (<see cref="Screens.GameWindowLocks"/> toggles the UI lock and calls <see cref="UpdateLockedStatus"/>). The radar takes
/// the mouse (<c>PostInit</c>'s <c>SetMouseVisible</c>), so a click on it never reaches the world. docs/retail-ui.md section 21.4.
/// </para>
/// <para>Not built (named TODO): <c>g4-radar-look</c> (a changed look, <c>UpdateRadarLook</c>, is read from the object each update here).</para>
/// </remarks>
public sealed class GameRadar : IUiElementListener
{
    /// <summary>The seconds between updates (the double added to <c>m_ttNextUpdateTime</c>; D55 read, docs/research/retail-addresses-m2.md section 1.6).</summary>
    public const double UpdateInterval = 0.025;

    /// <summary>The radar's drag button (<c>m_pDragButton</c>: hidden by <c>PostInit</c>, shown by <see cref="UpdateLockedStatus"/> while the UI is not locked).</summary>
    public const uint DragButtonId = 0x100006A3;

    /// <summary>The radar's lock button (<c>m_pLockUIButton</c>).</summary>
    public const uint LockButtonId = 0x10000619;

    /// <summary>The lock button's state while the UI is locked (<c>UpdateLockedStatus</c>; image 0x060074B7 in the end-of-retail layout).</summary>
    public const uint LockedState = 0x10000063;

    /// <summary>The lock button's state while it is not (image 0x060074B8).</summary>
    public const uint UnlockedState = 0x10000064;

    private readonly UiElementManager _manager;
    private readonly IGameSessionView _session;
    private readonly List<RadarBlip> _blips = [];
    private readonly List<RadarBlip> _next = [];
    private readonly UiElement?[] _tokens = new UiElement?[4]; // north, east, south, west
    private readonly double[] _magnitudes = new double[4];
    private readonly Action<int> _onChurnCandidate;
    private (uint Guid, string? Name, string? Plural, int Stack, uint Flags, uint Material, string Text) _lastName; // the last name built, reused while its fields hold
    private double _nextUpdate;
    private float _playerHeading;
    private bool _drawn;
    private uint _tooltipGuid;
    private string? _tooltipName;
    private bool _coordsWritten;
    private double _curX;
    private double _curY;
    private bool? _coordsVisible;

    /// <summary>The radar of <paramref name="window"/> (0x100006D2), or an inert one when the window is missing.</summary>
    public GameRadar(UiElementManager manager, IGameSessionView session, UiElement? window)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(session);
        _manager = manager;
        _onChurnCandidate = ChurnCandidate;
        _session = session;
        Window = window;
        PlayerProvider = () => session.State.Self.Position;
        if (window is null)
        {
            return;
        }

        // gmRadarUI::PostInit (11.6096 0x004DA990).
        if (window.InqProperty(UiPropertyIds.RadarCenterPoint, out var centre) && centre is UiStructProperty members
            && members.Members.TryGetValue(UiPropertyIds.RadarX, out var cx) && cx is UiIntegerProperty x
            && members.Members.TryGetValue(UiPropertyIds.RadarY, out var cy) && cy is UiIntegerProperty y)
        {
            CentreX = x.Value;
            CentreY = y.Value;
        }

        if (window.TryGetIntegerProperty(UiPropertyIds.RadarRadius, out var radius))
        {
            Radius = radius;
        }

        window.SetMouseVisible(true); // PostInit's slot-68 call (UIElement::SetMouseVisible 0x00461F10): a click anywhere on the radar is the radar's
        LockButton = window.GetChildRecursive(LockButtonId);
        DragButton = window.GetChildRecursive(DragButtonId);
        DragButton?.SetVisible(false);
        CoordinatesContainer = window.TryGetEnumProperty(UiPropertyIds.RadarCoordinatesContainer, out var containerId) ? window.GetChildRecursive(containerId) : null;
        CoordinatesText = TextField(window, UiPropertyIds.RadarCombinedCoordsField);
        XCoordinateText = TextField(window, UiPropertyIds.RadarXCoordField);
        YCoordinateText = TextField(window, UiPropertyIds.RadarYCoordField);
        window.RegisterForElementMessages(this); // the radar's own and its children's messages (the lock button's click included)
        ReadOnlySpan<uint> tokenProperties = [UiPropertyIds.RadarNorthToken, UiPropertyIds.RadarEastToken, UiPropertyIds.RadarSouthToken, UiPropertyIds.RadarWestToken];
        for (var i = 0; i < tokenProperties.Length; i++)
        {
            if (window.TryGetEnumProperty(tokenProperties[i], out var id) && window.GetChildRecursive(id) is { } token)
            {
                _tokens[i] = token;
                var box = token.Box; // the distance from the radar's centre to the token's centre (each token keeps its own orbit)
                var dx = CentreX - ((box.X0 + box.X1) * 0.5);
                var dy = CentreY - ((box.Y0 + box.Y1) * 0.5);
                _magnitudes[i] = Math.Sqrt((dy * dy) + (dx * dx));
            }
        }

        if (window is UiRadarElement element)
        {
            element.Painter = Draw;
        }
        else
        {
            manager.LogOnce("radar:class", LogSeverity.Warning, $"gmRadarUI: the radar window {window.ElementId:X8} is not the radar element class; it shows no blips (TODO(g4-radar-class))");
        }
    }

    /// <summary>The radar window, or null.</summary>
    public UiElement? Window { get; }

    /// <summary>The lock button 0x10000619, or null when the layout lacks it.</summary>
    public UiElement? LockButton { get; }

    /// <summary>The drag button 0x100006A3 (the radar's move handle), or null.</summary>
    public UiElement? DragButton { get; }

    /// <summary>The combined coordinates text (property 0x10000036; element 0x1000003E in the end-of-retail layout), or null.</summary>
    public UiTextElement? CoordinatesText { get; }

    /// <summary>The coordinates' container (property 0x10000035; absent from the end-of-retail layout), or null.</summary>
    public UiElement? CoordinatesContainer { get; }

    /// <summary>The east-west text (property 0x10000037; absent from the end-of-retail layout), or null.</summary>
    public UiTextElement? XCoordinateText { get; }

    /// <summary>The north-south text (property 0x10000038; absent from the end-of-retail layout), or null.</summary>
    public UiTextElement? YCoordinateText { get; }

    /// <summary>The object whose blip is under the mouse (<c>m_iidObjectUnderMouse</c>), 0 for none.</summary>
    public uint ObjectUnderMouse { get; private set; }

    /// <summary>Selects an object (<c>ACCWeenieObject::SetSelectedObject</c> 0x0058D110); the shell's wiring gives the play mode's selection. Null: a click on a blip selects nothing.</summary>
    public Action<uint>? SelectRequester { get; set; }

    /// <summary>The option <c>CoordinatesOnRadar</c> (<c>PlayerModule::CoordinatesOnRadar</c> 0x005D40C0); null while not wired, and then the strip is left as the layout made it.</summary>
    public Func<bool>? CoordinatesOnRadar { get; set; }

    /// <summary>The lock look last applied by <see cref="UpdateLockedStatus"/>: true locked, false unlocked, null before the first.</summary>
    public bool? LockedLook { get; private set; }

    /// <summary>Raised by a click on the lock button (<c>ListenToElementMessage</c>: <c>PlayerModule::SetLockUI(!LockUI)</c> follows).</summary>
    public event Action? LockClicked;

    /// <summary>Raised after each update that ran (the UI lock polls the option here).</summary>
    public event Action? Updated;

    /// <summary>The radar's radius in pixels (property 0x1000002D).</summary>
    public int Radius { get; }

    /// <summary>The centre's x in the window (property 0x1000002E's member 0x1000002F).</summary>
    public int CentreX { get; }

    /// <summary>The centre's y in the window.</summary>
    public int CentreY { get; }

    /// <summary>The range in metres the last update used (<c>m_fRadarRange</c>); 75 until the first update (the constructor's <c>RADAR_OUTDOOR_RADIUS</c>).</summary>
    public double Range { get; private set; } = RadarRules.OutdoorRange;

    /// <summary>The blips the last update found, in the order the session lists the objects.</summary>
    public IReadOnlyList<RadarBlip> Blips => _blips;

    /// <summary>The player's heading, in degrees, the compass tokens were last placed for (<c>m_fPlayerHeading</c>).</summary>
    public float PlayerHeading => _playerHeading;

    /// <summary>How many updates ran (the timer firing with a player present).</summary>
    public int Updates { get; private set; }

    /// <summary>The time (the UI clock, seconds) the next update is due (<c>m_ttNextUpdateTime</c>).</summary>
    public double NextUpdateTime => _nextUpdate;

    /// <summary>True when the client's radar is blanked (<c>ClientUISystem::m_bRadarBlank</c>): no blip is drawn, the player's marker still is.</summary>
    public bool Blank { get; set; }

    /// <summary>The fellowship and the allegiance (none in M2).</summary>
    public IRadarRelations Relations { get; set; } = IRadarRelations.None;

    /// <summary>The player's position: the session's last server position unless the host gives the live one (the local physics body).</summary>
    public Func<CellFrame?> PlayerProvider { get; set; }

    /// <summary>The selected object's id, 0 for none (<c>ACCWeenieObject::selectedID</c>); the play mode gives its <c>ObjectSelection</c>.</summary>
    public Func<uint>? SelectedProvider { get; set; }

    /// <summary>
    /// <c>gmRadarUI::UseTime</c>: when the clock has reached the next update time and the player exists, sets the range, turns the compass tokens, collects the blips and repaints the radar if
    /// anything changed; the next update is the time plus <see cref="UpdateInterval"/> (not the old due time plus it).
    /// </summary>
    /// <returns>True when an update ran.</returns>
    public bool Update()
    {
        if (Window is null)
        {
            return false;
        }

        var now = _manager.Now;
        if (now < _nextUpdate)
        {
            return false;
        }

        _nextUpdate = now + UpdateInterval;
        if (PlayerProvider() is not { } player)
        {
            return false;
        }

        Updates++;
        Range = RadarRules.RangeFor(player);
        UpdateCompassTokens(player);
        Collect(player, SelectedProvider?.Invoke() ?? 0);
        if (!_drawn || !_blips.SequenceEqual(_next))
        {
            _blips.Clear();
            _blips.AddRange(_next);
            _drawn = true;
            Window.MakeRootDirtyHere();
        }

        UpdateUnderMouse();
        if (_session.State.Self.Qualities.IsKnown)
        {
            // UseTime runs only with the player description: UpdateCoordinates, then the lock button shows.
            if (CoordinatesOnRadar is { } option)
            {
                UpdateCoordinates(player, option());
            }

            LockButton?.SetVisible(true);
        }

        Updated?.Invoke();
        return true;
    }

    /// <summary>
    /// <c>gmRadarUI::UpdateLockedStatus</c> (0x004D82E0): locked, the lock button takes <see cref="LockedState"/> and the drag button hides; unlocked, <see cref="UnlockedState"/> and the drag
    /// button shows.
    /// </summary>
    public void UpdateLockedStatus(bool locked)
    {
        LockButton?.SetState(locked ? LockedState : UnlockedState);
        DragButton?.SetVisible(!locked);
        LockedLook = locked;
    }

    /// <summary>
    /// <c>gmRadarUI::ListenToElementMessage</c> (0x004D8210): a click (any button) on the lock button raises <see cref="LockClicked"/>; a click on the radar itself selects the object under the
    /// mouse, when there is one (an empty part of the radar neither selects nor clears). A press of the lock button released off it gets the lock's look back (retail leaves the pressed state,
    /// which has no image, until the lock next changes: <see cref="UiRetailGlitches.RadarLockPress"/>).
    /// </summary>
    public UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (message.MessageId == UiMessageIds.Click)
        {
            if (message.ElementId == LockButtonId)
            {
                LockClicked?.Invoke();
            }
            else if (ReferenceEquals(message.Element, Window) && ObjectUnderMouse != 0)
            {
                SelectRequester?.Invoke(ObjectUnderMouse);
            }
        }
        else if (message.MessageId == UiMessageIds.MouseUp && message.ElementId == LockButtonId && LockButton is { IsMouseOverTop: false } && LockedLook is { } locked
                 && (_manager.Services.RetailGlitches & UiRetailGlitches.RadarLockPress) == 0)
        {
            UpdateLockedStatus(locked);
        }

        return UiListenResult.Default;
    }

    private static UiTextElement? TextField(UiElement window, uint property) =>
        window.TryGetEnumProperty(property, out var id) && window.GetChildRecursive(id) is UiTextElement text ? text : null;

    /// <summary>
    /// <c>DrawObjects</c>' pick (0x004D9FE0): the blip nearest the mouse within 6 pixels names the radar's tooltip (<c>GetObjectNameWide</c> with <c>NAME_APPROPRIATE</c>) and switches its
    /// tooltips on; none clears both. Lifestone sets the final pick's name once, and only when it changed (<see cref="UiRetailGlitches.RadarTooltipChurn"/>: every improving candidate's, every
    /// update), and picks nothing while the radar is blank (<see cref="UiRetailGlitches.RadarBlankPick"/>: the hidden blips are picked).
    /// </summary>
    private void UpdateUnderMouse()
    {
        var window = Window!;
        var glitches = _manager.Services.RetailGlitches;
        var churn = (glitches & UiRetailGlitches.RadarTooltipChurn) != 0;
        var (mx, my) = _manager.Input.MousePosition;
        var box = window.ScreenBox;
        var blips = CollectionsMarshal.AsSpan(_blips);
        int best;
        if (Blank && (glitches & UiRetailGlitches.RadarBlankPick) == 0)
        {
            best = -1;
        }
        else if (churn)
        {
            best = RadarRules.UnderMouse(blips, mx - box.X0, my - box.Y0, _onChurnCandidate);
        }
        else
        {
            best = RadarRules.UnderMouse(blips, mx - box.X0, my - box.Y0);
        }

        var guid = best >= 0 ? _blips[best].Guid : 0u;
        ObjectUnderMouse = guid;
        if (guid == 0)
        {
            if (_tooltipGuid != 0 || _tooltipName is not null)
            {
                _tooltipGuid = 0;
                _tooltipName = null;
                window.SetBoolProperty(UiPropertyIds.ElementTooltipsOn, false);
                window.SetTooltip(null); // UIElement::ClearTooltip 0x004626C0
            }

            return;
        }

        if (churn)
        {
            return; // ChurnCandidate set each candidate's name, the pick's last
        }

        var name = NameOf(guid);
        if (guid != _tooltipGuid || name != _tooltipName)
        {
            ApplyTooltip(guid, name);
        }
    }

    private void ChurnCandidate(int index)
    {
        var guid = _blips[index].Guid;
        var name = NameOf(guid);
        _tooltipGuid = guid;
        if (_tooltipName != name)
        {
            ApplyTooltip(guid, name); // an unchanged text does nothing (UIElement::SetTooltip 0x004618A0): the churn is two names taking turns
        }
    }

    private void ApplyTooltip(uint guid, string name)
    {
        var window = Window!;
        _tooltipGuid = guid;
        _tooltipName = name;
        window.SetTooltip(UiStringRef.FromPlainText(name));
        if (!window.TooltipsOn)
        {
            window.SetBoolProperty(UiPropertyIds.ElementTooltipsOn, true); // UIElement::MouseHover 0x00462600 opens a tooltip only with this bit
        }
    }

    private string NameOf(uint guid)
    {
        if (!_session.State.Objects.TryGet(guid, out var obj))
        {
            return string.Empty;
        }

        var fields = obj.ItemFields();
        var material = obj.MaterialOf();
        var last = _lastName;
        if (last.Text is not null && last.Guid == guid && ReferenceEquals(last.Name, obj.Name) && ReferenceEquals(last.Plural, fields.PluralName) && last.Stack == fields.StackSize
            && last.Flags == obj.DescriptionFlags && last.Material == material)
        {
            return last.Text;
        }

        var text = RetailObjectName.Build(obj.Name, fields.PluralName, fields.StackSize, material, obj.DescriptionFlags, RetailNameType.Appropriate, _manager.Services.MaterialName);
        _lastName = (guid, obj.Name, fields.PluralName, fields.StackSize, obj.DescriptionFlags, material, text);
        return text;
    }

    /// <summary>
    /// <c>gmRadarUI::UpdateCoordinates</c> (0x004D98E0): with the option on and the player outdoors (<c>CPlayerSystem::InqPlayerCoords</c>, <see cref="JournalRules.TryGetMapLocation"/>), the
    /// texts are rewritten when the coordinates differ from the last written and the fields show; otherwise they hide. Retail's last written pair starts at 0.0, 0.0, so a first cell reading
    /// exactly that leaves the strip empty; Lifestone writes the first always (<see cref="UiRetailGlitches.RadarCoordinatesCache"/> restores retail's).
    /// </summary>
    private void UpdateCoordinates(in CellFrame player, bool option)
    {
        var visible = false;
        if (option && JournalRules.TryGetMapLocation(player.CellId, out var x, out var y))
        {
            visible = true;
            var retail = (_manager.Services.RetailGlitches & UiRetailGlitches.RadarCoordinatesCache) != 0;
            if (x != _curX || y != _curY || (!retail && !_coordsWritten))
            {
                _curX = x;
                _curY = y;
                _coordsWritten = true;
                CoordinatesText?.SetText(RadarRules.CoordinatesText(x, y));
                YCoordinateText?.SetText(RadarRules.NorthSouthText(y));
                XCoordinateText?.SetText(RadarRules.EastWestText(x));
            }
        }

        if (_coordsVisible != visible)
        {
            _coordsVisible = visible;
            CoordinatesContainer?.SetVisible(visible);
            CoordinatesText?.SetVisible(visible);
            XCoordinateText?.SetVisible(visible);
            YCoordinateText?.SetVisible(visible);
        }
    }

    /// <summary>
    /// <c>gmRadarUI::UpdateCompassTokens</c> (0x004D9CC0): when the heading changed, each token goes to its place on its ring: the angle is the heading in radians plus 180 degrees for north,
    /// 90 for east, 0 for south and 270 for west; the token's centre is (sin * orbit + centre x, cos * orbit + centre y) with y down, so north sits at the top while the player faces north.
    /// </summary>
    private void UpdateCompassTokens(in CellFrame player)
    {
        var heading = (float)player.HeadingDegrees;
        if (heading == _playerHeading)
        {
            return;
        }

        _playerHeading = heading;
        var radians = heading * 0.017453292;
        ReadOnlySpan<double> offsets = [Math.PI, 1.5707964, 0.0, 4.712389]; // north, east, south, west
        for (var i = 0; i < _tokens.Length; i++)
        {
            if (_tokens[i] is not { } token)
            {
                continue;
            }

            var angle = radians + offsets[i];
            var x = (Math.Sin(angle) * _magnitudes[i]) + CentreX - (token.Box.Width * 0.5);
            var y = (Math.Cos(angle) * _magnitudes[i]) + CentreY - (token.Box.Height * 0.5);
            token.MoveTo((int)x, (int)y);
        }
    }

    // gmRadarUI::AddObject and DrawObjects: an object is tracked when it is not the player, has a description that is not hidden from the UI, a radar behaviour of 2, 3 or 4 and a shape; it is drawn when
    // it has a position, is inside the range less one metre and lands on the radar.
    private void Collect(in CellFrame player, uint selected)
    {
        _next.Clear();
        var objects = _session.State.Objects;
        var selfGuid = _session.State.Self.Guid;
        objects.TryGet(selfGuid, out var self);
        foreach (var obj in objects.All)
        {
            if (obj.IsSelf || obj.Guid == selfGuid || obj.Position is not { } position || obj.Parent is not null)
            {
                continue;
            }

            var weenie = new RadarObjectDesc(obj.DescriptionFlags, obj.ItemType, obj.RadarBlipColor, obj.RadarBehavior);
            if (RadarRules.IsUiHidden(weenie) || !RadarRules.IsShowable(weenie))
            {
                continue;
            }

            var shape = RadarRules.ShapeOf(obj.Guid, weenie, self is null ? null : new RadarObjectDesc(self.DescriptionFlags, self.ItemType, self.RadarBlipColor, self.RadarBehavior), Relations);
            if (shape == RadarBlipShape.Undefined)
            {
                continue;
            }

            var local = RadarRules.ToPlayerSpace(player, position);
            if (!RadarRules.TryPlace(local, Range, Radius, CentreX, CentreY, out var x, out var y))
            {
                continue;
            }

            var color = RadarRules.Scaled(RadarRules.ColorOf(obj.Guid, weenie, Relations), RadarRules.IntensityOf(local.Z));
            _next.Add(new RadarBlip(obj.Guid, x, y, shape, color.ToColor32(), obj.Guid == selected));
        }
    }

    // gmRadarUI::DrawChildren's part after UIRegion::DrawChildren (0x004DA380): the blips (DrawObjects, DrawBlip), then the player's marker in bright green.
    private void Draw(IUiPainter painter, UiBox self, UiBox clip, ReadOnlySpan<UiBox> dirty)
    {
        if (!Blank)
        {
            foreach (var blip in _blips)
            {
                foreach (var (dx, dy) in RadarShapes.OffsetsOf(blip.Shape))
                {
                    Plot(painter, self, clip, dirty, blip.X + dx, blip.Y + dy, blip.Argb);
                }

                if (blip.Selected)
                {
                    foreach (var (dx, dy) in RadarShapes.SelectedOffsets)
                    {
                        Plot(painter, self, clip, dirty, blip.X + dx, blip.Y + dy, blip.Argb);
                    }
                }
            }
        }

        var marker = RadarPalette.BrightGreen.ToColor32();
        foreach (var (dx, dy) in RadarShapes.PlayerOffsets)
        {
            Plot(painter, self, clip, dirty, CentreX + dx, CentreY + dy, marker);
        }
    }

    private static void Plot(IUiPainter painter, UiBox self, UiBox clip, ReadOnlySpan<UiBox> dirty, int x, int y, uint argb)
    {
        var px = self.X0 + x;
        var py = self.Y0 + y;
        if (px < clip.X0 || px > clip.X1 || py < clip.Y0 || py > clip.Y1)
        {
            return;
        }

        foreach (var piece in dirty)
        {
            if (px >= piece.X0 && px <= piece.X1 && py >= piece.Y0 && py <= piece.Y1)
            {
                painter.Fill(new UiBox(px, py, px, py), argb);
                return;
            }
        }
    }
}
