using System.Numerics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Radar;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;
using Lifestone.Data.World;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Radar;

/// <summary>
/// The radar under the mouse, its coordinates and its lock button over the real shell (docs/retail-ui.md section 21.4; <c>gmRadarUI::DrawObjects</c>, <c>UpdateCoordinates</c>,
/// <c>ListenToElementMessage</c>, <c>UpdateLockedStatus</c>, <c>MoveTo</c>): the tooltip of the blip nearest the mouse, the click that selects it, the coordinates strip by the option and the cell,
/// the lock button's states and the radar kept inside the screen; each fixed glitch and its flag.
/// </summary>
public sealed class GameRadarMouseTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint PlayerGuid = 0x50000001;
    private const uint NearGuid = 0x80000A11;
    private const uint FarGuid = 0x80000A12;
    private const uint Outdoor = 0xA9B40001;
    private const uint Indoor = 0x860201AD;

    private static readonly InboundContext Context = new(0, MessageQueue.SmartBox, 0);

    private static CreateObjectMsg Make(uint guid, uint cell, Vector3 origin, uint flags, string name)
    {
        var physics = new PhysicsDesc
        {
            Flags = PhysicsDescFlags.CSetup | PhysicsDescFlags.Position,
            State = PhysicsState.Gravity | PhysicsState.EdgeSlide,
            Position = new AcPosition(cell, origin, Quaternion.Identity),
            SetupId = StandInVisit.HumanSetup,
            Timestamps = new PhysicsTimestamps(1, 1, 1, 1, 1, 1, 1, 1, 1),
        };
        var weenie = new WeenieDesc
        {
            Header = WeenieHeaderFlags.RadarBehavior,
            Name = name,
            WeenieClassId = 2,
            IconId = 0x06000001,
            ItemType = 0x10,
            ObjectDescriptionFlags = flags,
            RadarBehavior = 4,
        };
        return new CreateObjectMsg(guid, Lifestone.Net.Types.ModelData.Empty, physics, weenie);
    }

    private (LoginRig Rig, GamePlayScreen Screen, IInboundMessageHandler Handler) EnterWorld(uint cell, UiRetailGlitches glitches = UiRetailGlitches.None, bool describe = false, uint options1 = StandInPlayerStats.AceDefaultOptions1)
    {
        IInboundMessageHandler? handler = null;
        var rig = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, glitches: glitches, liveGame: true);
        rig.Run(2.5);
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        var screen = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        handler!.OnPlayerCreate(Context, new PlayerCreateMsg(PlayerGuid));
        handler.OnCreateObject(Context, Make(PlayerGuid, cell, new Vector3(100f, 100f, 50f), RadarRules.PlayerBit, "Tester"), false);
        if (describe)
        {
            Describe(handler, options1);
        }

        rig.Run(0.5); // the staged wiring and a few radar updates
        return (rig, screen, handler);
    }

    private static void Describe(IInboundMessageHandler handler, uint options1, uint options2 = PlayerOptionTable.DefaultWord2) =>
        handler.OnPlayerDescription(Context, new GameEventHeader(1, 1, 0x0013), new PlayerDescriptionMsg { Options1 = options1, Options2 = options2 });

    private static void Place(IInboundMessageHandler handler, uint guid, float dx, string name, uint flags = RadarRules.PortalBit, uint cell = Outdoor) =>
        handler.OnCreateObject(Context, Make(guid, cell, new Vector3(100f + dx, 100f, 50f), flags, name), false);

    // The mouse at (x, y) in the radar's own pixels.
    private static void MouseAt(LoginRig rig, GamePlayScreen screen, int x, int y)
    {
        var box = screen.Radar!.ScreenBox;
        rig.Manager.Input.MouseMove(box.X0 + x, box.Y0 + y);
    }

    private static void Click(LoginRig rig, UiMouseButton button = UiMouseButton.Left)
    {
        rig.Manager.Input.MouseButton(button, down: true);
        rig.Frame();
        rig.Manager.Input.MouseButton(button, down: false);
        rig.Frame();
    }

    private static RadarBlip BlipOf(GameRadar radar, uint guid) => radar.Blips.Single(b => b.Guid == guid);

    // ------------------------------------------------------------------ the lock button's states (decides the 8.5 glitch)

    [RequiresLocalDatsFact]
    public void The_lock_button_has_only_the_pressed_and_the_two_lock_states_and_no_normal_state()
    {
        var (rig, screen, _) = EnterWorld(Outdoor);
        using var _ = rig;
        var radar = screen.RadarUi!;
        var button = Assert.IsAssignableFrom<UiElement>(radar.LockButton);
        Assert.Equal(GameRadar.LockButtonId, button.ElementId);
        // The resolved desc (base 0x1000047F of layout 0x21000040 merged): no Normal (1), so a release over the button leaves the lock's state, and a release off it leaves the pressed one.
        Assert.Equal([UiStateIds.NormalPressed, GameRadar.LockedState, GameRadar.UnlockedState], button.Desc.States.Keys.Order().ToArray());
        Assert.Equal(0u, button.State); // no media until the description: the button shows nothing
        Assert.NotNull(radar.DragButton);
        Assert.False(radar.DragButton!.Visible);
        Assert.Null(radar.LockedLook);
    }

    // ------------------------------------------------------------------ the mouse

    [RequiresLocalDatsFact]
    public void The_radar_takes_the_mouse_so_an_empty_part_of_it_is_the_radars_not_the_worlds()
    {
        var (rig, screen, _) = EnterWorld(Outdoor);
        using var _ = rig;
        Assert.True(screen.Radar!.IsMouseVisible);
        var box = screen.Radar.ScreenBox;
        Assert.Same(screen.Radar, rig.Manager.HitTest(box.X0 + 20, box.Y0 + 100));
    }

    [RequiresLocalDatsFact]
    public void The_blip_within_six_pixels_of_the_mouse_names_the_radars_tooltip_and_the_tooltip_opens_and_goes()
    {
        var (rig, screen, handler) = EnterWorld(Outdoor);
        using var _ = rig;
        Place(handler, NearGuid, -3.3f, "Portal to Somewhere");
        rig.Run(0.1);
        var radar = screen.RadarUi!;
        var blip = BlipOf(radar, NearGuid);

        MouseAt(rig, screen, blip.X + 3, blip.Y); // d2 9
        rig.Run(0.1);
        Assert.Equal(NearGuid, radar.ObjectUnderMouse);
        Assert.Equal(UiStringRef.FromPlainText("Portal to Somewhere"), screen.Radar!.TooltipText);
        Assert.True(screen.Radar.TooltipsOn);
        rig.Run(0.4); // past the hover delay
        Assert.Same(screen.Radar, rig.Manager.Input.TooltipOwner);
        Assert.NotNull(rig.Manager.Input.TooltipElement);

        MouseAt(rig, screen, blip.X + 7, blip.Y); // d2 49
        rig.Run(0.1);
        Assert.Equal(0u, radar.ObjectUnderMouse);
        Assert.Null(screen.Radar.TooltipText);
        Assert.False(screen.Radar.TooltipsOn);
        Assert.Null(rig.Manager.Input.TooltipElement); // the radar's tooltip closed (the router keeps its last owner)
    }

    [RequiresLocalDatsFact]
    public void A_blip_that_comes_under_a_resting_mouse_opens_the_tooltip_with_no_mouse_move()
    {
        var (rig, screen, handler) = EnterWorld(Outdoor);
        using var _ = rig;
        MouseAt(rig, screen, 56, 60);
        rig.Run(0.4); // the hover starts on an empty radar and opens nothing (tooltips off)
        Assert.Null(rig.Manager.Input.TooltipElement);

        Place(handler, NearGuid, -3.3f, "Statue"); // (57, 60): d2 1
        rig.Run(0.1);
        Assert.Equal(NearGuid, screen.RadarUi!.ObjectUnderMouse);
        rig.Run(0.1);
        Assert.Same(screen.Radar, rig.Manager.Input.TooltipOwner);
    }

    [RequiresLocalDatsFact]
    public void The_nearest_of_two_blips_names_the_tooltip_once_so_the_open_tooltip_is_not_remade()
    {
        var (rig, screen, handler) = EnterWorld(Outdoor);
        using var _ = rig;
        Place(handler, FarGuid, -3.3f, "Far Thing"); // (57, 60), created first
        Place(handler, NearGuid, -6.3f, "Near Thing"); // (55, 60)
        rig.Run(0.1);
        MouseAt(rig, screen, 54, 60); // far d2 9, near d2 1
        rig.Run(0.5);
        Assert.Equal(NearGuid, screen.RadarUi!.ObjectUnderMouse);
        Assert.Equal(UiStringRef.FromPlainText("Near Thing"), screen.Radar!.TooltipText);
        Assert.Same(screen.Radar, rig.Manager.Input.TooltipOwner);
        var open = rig.Manager.Input.TooltipElement;
        Assert.NotNull(open);
        rig.Run(1.0); // 40 radar updates
        Assert.Same(open, rig.Manager.Input.TooltipElement); // the same tooltip: its 10 s run as every tooltip's
    }

    [RequiresLocalDatsFact]
    public void With_the_retail_flag_two_blips_under_the_mouse_remake_the_tooltip_every_update()
    {
        var (rig, screen, handler) = EnterWorld(Outdoor, UiRetailGlitches.RadarTooltipChurn);
        using var _ = rig;
        Place(handler, FarGuid, -3.3f, "Far Thing");
        Place(handler, NearGuid, -6.3f, "Near Thing");
        rig.Run(0.1);
        MouseAt(rig, screen, 54, 60);
        rig.Run(0.5);
        Assert.Equal(UiStringRef.FromPlainText("Near Thing"), screen.Radar!.TooltipText); // the near name either way
        var open = rig.Manager.Input.TooltipElement;
        Assert.NotNull(open);
        rig.Run(0.1);
        Assert.Same(screen.Radar, rig.Manager.Input.TooltipOwner);
        Assert.NotNull(rig.Manager.Input.TooltipElement);
        Assert.NotSame(open, rig.Manager.Input.TooltipElement); // closed and reopened by each update's far-then-near names (ResetTooltip), so its time starts over
    }

    [RequiresLocalDatsFact]
    public void A_click_on_a_named_blip_selects_it_with_any_button_and_a_click_on_an_empty_part_selects_nothing()
    {
        var (rig, screen, handler) = EnterWorld(Outdoor);
        using var _ = rig;
        Place(handler, NearGuid, -3.3f, "Statue");
        rig.Run(0.1);
        var radar = screen.RadarUi!;
        var selected = new List<uint>();
        radar.SelectRequester = selected.Add;
        var blip = BlipOf(radar, NearGuid);

        MouseAt(rig, screen, 20, 100);
        rig.Run(0.1);
        Click(rig);
        Assert.Empty(selected);

        MouseAt(rig, screen, blip.X, blip.Y);
        rig.Run(0.1);
        Click(rig);
        Click(rig, UiMouseButton.Right);
        Assert.Equal([NearGuid, NearGuid], selected);
    }

    [RequiresLocalDatsFact]
    public void A_blank_radar_names_and_selects_nothing_and_the_retail_flag_picks_the_hidden_blips()
    {
        foreach (var retail in new[] { false, true })
        {
            var (rig, screen, handler) = EnterWorld(Outdoor, retail ? UiRetailGlitches.RadarBlankPick : UiRetailGlitches.None);
            using var _ = rig;
            var radar = screen.RadarUi!;
            radar.Blank = true;
            Place(handler, NearGuid, -3.3f, "Statue");
            rig.Run(0.1);
            var selected = new List<uint>();
            radar.SelectRequester = selected.Add;
            var blip = BlipOf(radar, NearGuid);
            MouseAt(rig, screen, blip.X, blip.Y);
            rig.Run(0.1);
            Click(rig);
            Assert.Equal(retail ? NearGuid : 0u, radar.ObjectUnderMouse);
            Assert.Equal(retail ? UiStringRef.FromPlainText("Statue") : null, screen.Radar!.TooltipText);
            Assert.Equal(retail ? [NearGuid] : [], selected);
        }
    }

    // ------------------------------------------------------------------ the coordinates

    [RequiresLocalDatsFact]
    public void Before_the_description_the_strip_is_as_the_layout_made_it_and_after_it_shows_the_players_coordinates()
    {
        var (rig, screen, handler) = EnterWorld(Outdoor);
        using var _ = rig;
        var radar = screen.RadarUi!;
        var text = Assert.IsAssignableFrom<UiElement>(radar.CoordinatesText);
        Assert.Equal(0x1000003Eu, text.ElementId);
        Assert.Null(radar.CoordinatesContainer); // absent from the end-of-retail layout
        Assert.Null(radar.XCoordinateText);
        Assert.Null(radar.YCoordinateText);
        Assert.True(text.Visible);
        Assert.Equal(string.Empty, radar.CoordinatesText!.Text);

        Describe(handler, StandInPlayerStats.AceDefaultOptions1); // ACE's default word 1 has CoordinatesOnRadar
        rig.Run(0.1);
        Assert.True(JournalRules.TryGetMapLocation(Outdoor, out var x, out var y));
        Assert.Equal(RadarRules.CoordinatesText(x, y), radar.CoordinatesText.Text);
        Assert.True(text.Visible);
    }

    [RequiresLocalDatsFact]
    public void The_strip_hides_indoors_and_with_the_option_off_and_is_untouched_with_no_option_wired()
    {
        var (rig, screen, _) = EnterWorld(Indoor, describe: true);
        using (rig)
        {
            Assert.False(screen.RadarUi!.CoordinatesText!.Visible);
        }

        var (rig2, screen2, _) = EnterWorld(Outdoor, describe: true, options1: StandInPlayerStats.AceDefaultOptions1 & ~PlayerOptionTable.CoordinatesOnRadar.Mask);
        using (rig2)
        {
            Assert.False(screen2.RadarUi!.CoordinatesText!.Visible);
        }

        var (rig3, screen3, handler3) = EnterWorld(Outdoor);
        using (rig3)
        {
            screen3.RadarUi!.CoordinatesOnRadar = null;
            Describe(handler3, StandInPlayerStats.AceDefaultOptions1);
            rig3.Run(0.1);
            Assert.True(screen3.RadarUi.CoordinatesText!.Visible);
            Assert.Equal(string.Empty, screen3.RadarUi.CoordinatesText.Text);
        }
    }

    [RequiresLocalDatsFact]
    public void A_first_cell_at_exactly_zero_writes_zero_and_the_retail_flag_leaves_the_strip_empty()
    {
        var zero = LandDefs.LandCoordToCellId(1019, 1019);
        Assert.True(JournalRules.TryGetMapLocation(zero, out var x, out var y));
        Assert.Equal((0.0, 0.0), (x, y));
        foreach (var retail in new[] { false, true })
        {
            var (rig, screen, _) = EnterWorld(zero, retail ? UiRetailGlitches.RadarCoordinatesCache : UiRetailGlitches.None, describe: true);
            using var _ = rig;
            Assert.True(screen.RadarUi!.CoordinatesText!.Visible);
            Assert.Equal(retail ? string.Empty : "0.0,0.0", screen.RadarUi.CoordinatesText.Text);
        }
    }

    // ------------------------------------------------------------------ the lock button and the place

    [RequiresLocalDatsFact]
    public void A_click_on_the_lock_button_raises_the_lock_click_with_any_button_and_selects_nothing()
    {
        var (rig, screen, _) = EnterWorld(Outdoor);
        using var _ = rig;
        var radar = screen.RadarUi!;
        var clicks = 0;
        var selected = new List<uint>();
        radar.LockClicked += () => clicks++;
        radar.SelectRequester = selected.Add;
        MouseAt(rig, screen, 19, 19);
        rig.Run(0.1);
        Assert.Same(radar.LockButton, rig.Manager.HitTest(rig.Manager.Input.MousePosition.X, rig.Manager.Input.MousePosition.Y));
        Click(rig);
        Click(rig, UiMouseButton.Right);
        Assert.Equal(2, clicks);
        Assert.Empty(selected);
    }

    [RequiresLocalDatsFact]
    public void The_radar_is_kept_inside_the_screen_when_moved()
    {
        var (rig, screen, _) = EnterWorld(Outdoor);
        using var _ = rig;
        var radar = screen.Radar!;
        var parent = radar.Parent!;
        var was = (radar.Box.X0, radar.Box.Y0);
        radar.MoveTo(100_000, 100_000);
        Assert.Equal((parent.Box.Width - radar.Box.Width, parent.Box.Height - radar.Box.Height), (radar.Box.X0, radar.Box.Y0));
        radar.MoveTo(-40, -40);
        Assert.Equal((0, 0), (radar.Box.X0, radar.Box.Y0));
        radar.MoveTo(was.X0, was.Y0);
    }
}
